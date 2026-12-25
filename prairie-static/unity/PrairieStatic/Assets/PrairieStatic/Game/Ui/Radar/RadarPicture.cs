using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Sweeps as textures, shared by the tablet and the full page. A sweep is copied a slice of rays per frame, so a new scan never costs a visible hitch, and the last few stay for the loop.
    /// </summary>
    public sealed class SweepStore
    {
        sealed class Entry { public RadarScan Scan; public Texture2D Texture; public int Row; public int Used; public float Nyquist; }
        const int Keep = 14, CellsPerFrame = 60000; readonly List<Entry> _all = new List<Entry>(Keep); readonly Queue<Texture2D> _spare = new Queue<Texture2D>(); Color32[] _row; int _clock;
        // Rain on the ground, sampled over a square round the district.
        public const int RainSize = 112; public Texture2D Rain { get; private set; } Color32[] _rain; int _rainAt; public int RainVersion { get; private set; } public byte[] RainBytes { get; private set; } public Rect RainArea { get; private set; } float _rainWait; public bool RainReady { get; private set; }

        /// <summary>The texture of a sweep, or null while it is being copied.</summary>
        public Texture2D Get(RadarScan scan, float nyquist)
        {
            if (scan == null || scan.Rays <= 0 || scan.Gates <= 0) return null; _clock++; for (int i = 0; i < _all.Count; i++) if (_all[i].Scan == scan) { _all[i].Used = _clock; return _all[i].Row >= scan.Rays ? _all[i].Texture : null; }
            if (_all.Count >= Keep) { int old = 0; for (int i = 1; i < _all.Count; i++) if (_all[i].Used < _all[old].Used) old = i; if (_all[old].Texture != null) _spare.Enqueue(_all[old].Texture); _all.RemoveAt(old); }
            _all.Add(new Entry { Scan = scan, Used = _clock, Nyquist = Mathf.Max(1f, nyquist) }); return null;
        }
        public void Step()
        {
            Entry e = null; for (int i = 0; i < _all.Count; i++) if (_all[i].Row < _all[i].Scan.Rays && (e == null || _all[i].Used > e.Used)) e = _all[i]; if (e == null) return; RadarScan s = e.Scan;
            if (e.Texture == null)
            {
                while (_spare.Count > 0 && e.Texture == null) { Texture2D t = _spare.Dequeue(); if (t.width == s.Gates && t.height == s.Rays) e.Texture = t; else Object.Destroy(t); }
                if (e.Texture == null) e.Texture = new Texture2D(s.Gates, s.Rays, TextureFormat.RGBA32, false, true) { name = "Radar sweep", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            int rows = Mathf.Max(1, Mathf.Min(s.Rays - e.Row, CellsPerFrame / s.Gates)), n = rows * s.Gates, from = e.Row * s.Gates; if (_row == null || _row.Length != n) _row = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                int c = from + i; float z = s.Reflectivity != null ? s.Reflectivity[c] : float.NaN; byte r = Palettes.Encode(RadarProduct.Reflectivity, z), g = s.Velocity != null ? Palettes.Encode(RadarProduct.Velocity, s.Velocity[c] / e.Nyquist) : (byte)0, b = s.Correlation != null ? Palettes.Encode(RadarProduct.CorrelationCoefficient, s.Correlation[c]) : (byte)0, a = s.Width != null ? Palettes.Encode(RadarProduct.SpectrumWidth, s.Width[c]) : (byte)0;
                _row[i] = new Color32(r, g, b, a);
            }
            e.Texture.SetPixels32(0, e.Row, s.Gates, rows, _row); e.Row += rows; if (e.Row >= s.Rays) e.Texture.Apply(false, false);
        }

        /// <summary>Refreshes the rain map a few rows per frame; a full pass takes about a second.</summary>
        public void StepRain(IWeather weather, DistrictDef d, float dt)
        {
            if (weather == null || d == null) return; if (Rain == null) { Rain = new Texture2D(RainSize, RainSize, TextureFormat.RGBA32, false, true) { name = "Rain so far", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; _rain = new Color32[RainSize * RainSize]; RainBytes = new byte[RainSize * RainSize]; float cx = (d.Bounds.MinX + d.Bounds.MaxX) * 0.5f, cy = (d.Bounds.MinZ + d.Bounds.MaxZ) * 0.5f, half = Mathf.Max(d.Bounds.MaxX - d.Bounds.MinX, d.Bounds.MaxZ - d.Bounds.MinZ) * 0.5f + 7000f; RainArea = new Rect(cx - half, cy - half, half * 2f, half * 2f); }
            _rainWait -= dt; if (_rainAt == 0 && _rainWait > 0f) return; for (int k = 0; k < 224 && _rainAt < _rain.Length; k++, _rainAt++) { int x = _rainAt % RainSize, y = _rainAt / RainSize; byte v = Palettes.Encode(RadarProduct.RainTotal, weather.RainTotal(RainArea.x + (x + 0.5f) / RainSize * RainArea.width, RainArea.y + (y + 0.5f) / RainSize * RainArea.height)); _rain[_rainAt] = new Color32(v, v, v, 255); RainBytes[_rainAt] = v; }
            if (_rainAt >= _rain.Length) { _rainAt = 0; _rainWait = 4f; Rain.SetPixels32(_rain); Rain.Apply(false, false); RainReady = true; RainVersion++; }
        }
        public void Clear() { for (int i = 0; i < _all.Count; i++) if (_all[i].Texture != null) Object.Destroy(_all[i].Texture); _all.Clear(); while (_spare.Count > 0) Object.Destroy(_spare.Dequeue()); if (Rain != null) { Object.Destroy(Rain); Rain = null; } _rainAt = 0; _rainWait = 0f; RainReady = false; }
    }

    /// <summary>
    /// The same lookup as the shader, on the processor. The tests hold the shader to this picture, and a device whose driver refuses the shader still gets its radar, only slower and softer.
    /// </summary>
    public static class RadarPainter
    {
        public const double EarthRadius = 8494667.0;
        public static void Paint(Color32[] into, int w, int h, in MapFrame frame, float pixelsPerUnit, RadarSiteDef site, RadarScan scan, RadarProduct product, Vec2 motion, Color32[] ink, byte[] rain, int rainSize, Rect rainArea, bool smooth)
        {
            float per = 1f / (frame.Scale * pixelsPerUnit); Vec2 c = frame.Centre - site.Position.XZ; float sin = frame.Sin * per, cos = frame.Cos * per, tilt = (scan != null ? scan.Tilt : 0.5f) * Mathf.Deg2Rad, ct = Mathf.Cos(tilt), st = Mathf.Sin(tilt), n = Mathf.Max(1f, site.Nyquist); int row = (int)product * 256; int taps = smooth ? 4 : 1;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float r = 0f, g = 0f, b = 0f, a = 0f;
                for (int t = 0; t < taps; t++)
                {
                    float px = x + 0.5f - w * 0.5f, py = y + 0.5f - h * 0.5f; if (smooth) { px += t == 0 ? -0.125f : t == 1 ? 0.375f : t == 2 ? -0.375f : 0.125f; py += t == 0 ? -0.375f : t == 1 ? -0.125f : t == 2 ? 0.125f : 0.375f; }
                    float e = cos * px + sin * py + c.X, m = cos * py - sin * px + c.Y; int v = Value(e, m, site, scan, product, motion, n, ct, st, rain, rainSize, rainArea); if (v == 0) continue; Color32 k = ink[row + v]; float o = k.a / 255f; r += k.r * o; g += k.g * o; b += k.b * o; a += o;
                }
                into[y * w + x] = a <= 0f ? default : new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)(a / taps * 255f + 0.5f));
            }
        }
        static int Value(float e, float north, RadarSiteDef site, RadarScan s, RadarProduct p, Vec2 motion, float n, float ct, float st, byte[] rain, int rainSize, Rect area)
        {
            if (p == RadarProduct.RainTotal) { if (rain == null) return 0; float u = (e + site.Position.X - area.x) / area.width * rainSize, v = (north + site.Position.Z - area.y) / area.height * rainSize; int ix = (int)u, iy = (int)v; return u < 0f || v < 0f || ix >= rainSize || iy >= rainSize ? 0 : rain[iy * rainSize + ix]; }
            float ground = Mathf.Sqrt(e * e + north * north), slant = ground / Mathf.Max(0.05f, ct - st * ground / (float)EarthRadius); int gate = Mathf.FloorToInt((slant - s.FirstGate) / s.GateSpacing + 0.5f); if (gate < 0 || gate >= s.Gates) return 0;
            float turn = Mathf.Atan2(e, north) * 0.15915494f; if (turn < 0f) turn += 1f; int ray = Mathf.FloorToInt(turn * s.Rays + 0.5f); if (ray >= s.Rays) ray = 0; int i = ray * s.Gates + gate;
            switch (p)
            {
                case RadarProduct.Reflectivity: return Palettes.Encode(p, s.Reflectivity[i]); case RadarProduct.Velocity: return Palettes.Encode(p, s.Velocity[i] / n); case RadarProduct.CorrelationCoefficient: return Palettes.Encode(p, s.Correlation[i]); case RadarProduct.SpectrumWidth: return Palettes.Encode(p, s.Width[i]);
                default: { float v = s.Velocity[i]; if (float.IsNaN(v)) return 0; float d = Mathf.Max(1f, ground); v -= (e * motion.X + north * motion.Y) / d; v -= 2f * n * Mathf.Floor((v + n) / (2f * n)); return Palettes.Encode(p, v / n); }
            }
        }
    }

    /// <summary>One radar image on screen: draws the sweep into its own texture whenever the view, the product or the sweep changes, and otherwise costs nothing.</summary>
    public sealed class RadarPicture
    {
        static readonly int Scan = Shader.PropertyToID("_RadarScan"), RainTex = Shader.PropertyToID("_RadarRain"), InkTex = Shader.PropertyToID("_RadarInk"), View = Shader.PropertyToID("_RadarView"), Size = Shader.PropertyToID("_RadarSize"), Grid = Shader.PropertyToID("_RadarGrid"), Pick = Shader.PropertyToID("_RadarPick"), Beam = Shader.PropertyToID("_RadarBeam"), Map = Shader.PropertyToID("_RadarMap");
        /// <summary>Tests: draw on the processor even though the shader is there.</summary>
        public static bool ForcePlain;
        Material _material; RenderTexture _target; CommandBuffer _cmd; Texture2D _ink, _plain; RadarPalette _set; bool _haveInk, _noShader; long _key; Color32[] _pixels, _inkPixels; int _w = 8, _h = 8;
        /// <summary>Null until the first picture is drawn.</summary>
        public Texture Output { get; private set; }

        public void Resize(int w, int h) { w = Mathf.Clamp(w, 8, 4096); h = Mathf.Clamp(h, 8, 4096); if (w == _w && h == _h) return; _w = w; _h = h; _key = 0; Drop(); }
        void Drop() { Output = null; if (_target != null) { _target.Release(); Object.Destroy(_target); _target = null; } if (_plain != null) { Object.Destroy(_plain); _plain = null; } }

        /// <summary>frame: map part in units; pixelsPerUnit: canvas scale. Without a sweep (or a finished rain map) the picture is empty.</summary>
        public void Draw(in MapFrame frame, float pixelsPerUnit, RadarSiteDef site, RadarScan scan, Texture2D sweep, RadarProduct product, Vec2 motion, RadarPalette set, SweepStore store)
        {
            bool rain = product == RadarProduct.RainTotal, show = site != null && (rain ? store.Rain != null && store.RainReady : scan != null && sweep != null); if (_target != null && !_target.IsCreated()) _key = 0;
            if (!_haveInk || _set != set || _ink == null) { _ink = Palettes.Bake(set, _ink); _set = set; _haveInk = true; _key = 0; }
            long key = show ? 17 : 5; key = key * 1000003 + Bits(frame.Centre.X); key = key * 1000003 + Bits(frame.Centre.Y); key = key * 1000003 + Bits(frame.Scale); key = key * 1000003 + Bits(frame.Turn); key = key * 1000003 + (int)product; key = key * 1000003 + (scan != null ? scan.Index * 131 + (int)(scan.Tilt * 10f) : 0); if (rain) key = key * 1000003 + store.RainVersion; if (product == RadarProduct.StormRelativeVelocity) key = key * 1000003 + Bits(motion.X) * 7L + Bits(motion.Y); if (key == _key) return; _key = key;
            if (_material == null && !_noShader) { Shader s = ForcePlain ? null : Shader.Find("PrairieStatic/UiRadar"); if (s == null || !s.isSupported) { _noShader = true; if (!ForcePlain) Debug.LogWarning("The radar picture shader is not available; drawing the radar on the processor."); } else { _material = new Material(s) { name = "Radar picture" }; _cmd = new CommandBuffer { name = "Radar picture" }; } }
            if (_noShader) { Plain(frame, pixelsPerUnit, site, scan, product, motion, store, show); return; }
            if (_target == null) _target = new RenderTexture(_w, _h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Radar picture", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false }; if (!_target.IsCreated()) _target.Create();
            _cmd.Clear(); _cmd.SetRenderTarget(_target); _cmd.ClearRenderTarget(false, true, Color.clear);
            if (show)
            {
                float per = 1f / (frame.Scale * pixelsPerUnit); Vec2 c = frame.Centre - site.Position.XZ; _material.SetTexture(InkTex, _ink); _material.SetVector(View, new Vector4(frame.Cos * per, frame.Sin * per, c.X, c.Y)); _material.SetVector(Size, new Vector4(_w, _h, 1f, 0f));
                float tilt = (scan != null ? scan.Tilt : 0.5f) * Mathf.Deg2Rad; _material.SetVector(Beam, new Vector4(Mathf.Cos(tilt), (float)RadarPainter.EarthRadius, Mathf.Sin(tilt), 0f)); if (scan != null) _material.SetVector(Grid, new Vector4(scan.Rays, scan.Gates, scan.FirstGate, Mathf.Max(1f, scan.GateSpacing))); _material.SetVector(Pick, new Vector4((int)product, Mathf.Max(1f, site.Nyquist), motion.X, motion.Y));
                _material.SetTexture(Scan, sweep != null ? sweep : Texture2D.blackTexture); _material.SetTexture(RainTex, store.Rain != null ? store.Rain : Texture2D.blackTexture); if (rain) { Rect a = store.RainArea; _material.SetVector(Map, new Vector4(a.x - site.Position.X, a.y - site.Position.Z, 1f / a.width, 1f / a.height)); }
                _cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
            }
            Graphics.ExecuteCommandBuffer(_cmd); Output = _target;
        }
        void Plain(in MapFrame frame, float pixelsPerUnit, RadarSiteDef site, RadarScan scan, RadarProduct product, Vec2 motion, SweepStore store, bool show)
        {
            if (_plain == null) _plain = new Texture2D(_w, _h, TextureFormat.RGBA32, false, false) { name = "Radar picture", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; if (_pixels == null || _pixels.Length != _w * _h) _pixels = new Color32[_w * _h]; if (show) { _inkPixels = _ink.GetPixels32(); RadarPainter.Paint(_pixels, _w, _h, frame, pixelsPerUnit, site, scan, product, motion, _inkPixels, store.RainBytes, SweepStore.RainSize, store.RainArea, true); } else System.Array.Clear(_pixels, 0, _pixels.Length);
            _plain.SetPixels32(_pixels); _plain.Apply(false, false); Output = _plain;
        }
        static int Bits(float v) => System.BitConverter.SingleToInt32Bits(v);
        public void Release() { Drop(); if (_material != null) Object.Destroy(_material); if (_ink != null) Object.Destroy(_ink); _material = null; _ink = null; _haveInk = false; _cmd?.Release(); _cmd = null; _key = 0; }
    }
}
