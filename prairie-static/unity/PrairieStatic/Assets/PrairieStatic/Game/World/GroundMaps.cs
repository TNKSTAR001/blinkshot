using System;
using System.Collections.Generic;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using Land = PrairieStatic.Sim.Terrain;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// The land as textures, for LandCommon.hlsl and the ground meshes. An 8 m lattice covers the district and never changes; a window of 1 m texels follows
    /// the camera and wraps round, so moving one metre costs one row. Everything comes from ITerrain, FieldDef and PadDef: nothing here is a second opinion.
    /// </summary>
    public sealed class GroundMaps
    {
        public const int Window = 512, Node = 512; public const float Step = 8f, FieldStep = 16f;
        /// <summary>How far the drawn ground lies under a road, whose own mesh is on top. Far away the lattice is too coarse for a road, so there it lies deeper.</summary>
        public const float UnderRoad = 0.35f, UnderRoadFar = 0.5f;

        public readonly Rect2 Area; public readonly int Nx, Nz; public readonly RoadNet Roads;
        /// <summary>Elevation at the lattice points, row by row from the south-west, as drawn (without what is taken off under roads).</summary>
        public float[] Elevation;
        readonly ITerrain _terrain; readonly Land _land; readonly DistrictDef _def;
        Texture2D _far, _mask, _yards, _fields, _table, _noise;

        public GroundMaps(DistrictDef def, ITerrain terrain, RoadNet roads)
        {
            _def = def; _terrain = terrain; _land = terrain as Land; Roads = roads; Rect2 b = def.Bounds;
            float x0 = Mathf.Floor(b.MinX / Node) * Node, z0 = Mathf.Floor(b.MinZ / Node) * Node, x1 = Mathf.Ceil(b.MaxX / Node) * Node, z1 = Mathf.Ceil(b.MaxZ / Node) * Node;
            Area = new Rect2(x0, z0, x1, z1); Nx = (int)(Area.Width / Step) + 1; Nz = (int)(Area.Depth / Step) + 1;
        }

        struct Spot { public float Height, Ditch, Draw; public SurfaceType Surface; }
        void LookAt(float x, float z, out Spot s)
        {
            s = default; if (_land != null) { _land.Describe(x, z, out Land.Detail d); s.Height = d.Height; s.Surface = d.Surface; s.Ditch = d.Ditch; s.Draw = d.Draw; }
            else { s.Height = _terrain.Height(x, z); s.Surface = _terrain.Surface(x, z); }
        }

        /// <summary>What the ground is made of where no crop decides it: r ditch bottom, g gravel, b bare earth or silt, a concrete. Gravel and concrete together mean broken rock.</summary>
        internal static void Look(Land land, ITerrain terrain, float x, float z, out float height, out Color32 kind)
        {
            Spot s = default; if (land != null) { land.Describe(x, z, out Land.Detail d); s.Height = d.Height; s.Surface = d.Surface; s.Ditch = d.Ditch; } else { s.Height = terrain.Height(x, z); s.Surface = terrain.Surface(x, z); }
            height = s.Height; kind = Kind(s);
        }
        static Color32 Kind(in Spot s)
        {
            byte ditch = (byte)Mathf.Clamp(s.Ditch * 320f, 0f, 255f);
            switch (s.Surface)
            {
                case SurfaceType.Gravel: case SurfaceType.Asphalt: return new Color32(ditch, 255, 0, 0); // blacktop has its own mesh; what shows beside it is its gravel shoulder
                case SurfaceType.Clay: case SurfaceType.Mud: case SurfaceType.RiverBed: return new Color32(ditch, 0, 255, 0);
                case SurfaceType.Concrete: case SurfaceType.BridgeDeck: case SurfaceType.WoodFloor: case SurfaceType.Metal: return new Color32(ditch, 0, 0, 255);
                case SurfaceType.Rock: return new Color32(ditch, 255, 0, 255);
                default: return new Color32(ditch, 0, 0, 0);
            }
        }

        // ---------------------------------------------------------------- the whole district

        /// <summary>Bakes what never changes. Yields 0..1.</summary>
        public IEnumerator<float> Bake()
        {
            Elevation = new float[Nx * Nz]; var draw = new float[Nx * Nz]; var low = new float[Nx * Nz]; var yards = new Color32[Nx * Nz];
            for (int j = 0; j < Nz; j++)
            {
                for (int i = 0; i < Nx; i++)
                {
                    float x = Area.MinX + i * Step, z = Area.MinZ + j * Step; int o = j * Nx + i; LookAt(x, z, out Spot s); yards[o] = Kind(s); draw[o] = s.Draw; Elevation[o] = s.Height;
                    // From afar a ditch is finer than the lattice and would only make the roadside jagged: level the right of way with the road's edge and take it down under the road.
                    float inside = RoadEdge(x, z, s.Height, out float edge); if (inside <= -13f) continue;
                    float near = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, -13f, inside)); Elevation[o] = Mathf.Lerp(s.Height, Mathf.Min(s.Height + s.Ditch, edge), near); low[o] = UnderRoadFar * near; if (inside > -3f) yards[o] = new Color32(0, 0, 0, 0);
                }
                if ((j & 15) == 15) yield return 0.6f * j / Nz;
            }
            _far = Texture("land height", Nx, Nz, TextureFormat.RGBAHalf, false); var px = new ushort[Nx * Nz * 4];
            for (int j = 0; j < Nz; j++) for (int i = 0; i < Nx; i++)
            {
                int o = j * Nx + i, w = j * Nx + Math.Max(0, i - 1), e = j * Nx + Math.Min(Nx - 1, i + 1), s = Math.Max(0, j - 1) * Nx + i, n = Math.Min(Nz - 1, j + 1) * Nx + i;
                px[o * 4] = Mathf.FloatToHalf(Elevation[o]); px[o * 4 + 1] = Mathf.FloatToHalf((Elevation[e] - Elevation[w]) / ((e - w) * Step)); px[o * 4 + 2] = Mathf.FloatToHalf((Elevation[n] - Elevation[s]) / ((n - s) / Nx * Step)); px[o * 4 + 3] = Mathf.FloatToHalf(low[o]);
            }
            _far.SetPixelData(px, 0); _far.Apply(false, true); yield return 0.66f;
            _yards = Texture("land yards", Nx, Nz, TextureFormat.RGBA32, false); _yards.SetPixels32(yards); _yards.Apply(false, true);
            foreach (float p in Masks(draw)) yield return 0.66f + 0.2f * p;
            Fields(); yield return 0.9f; Noise(); yield return 1f;
            Vector4 half = new Vector4(1f / (Nx * Step), 1f / (Nz * Step), -(Area.MinX - 0.5f * Step) / (Nx * Step), -(Area.MinZ - 0.5f * Step) / (Nz * Step)); // texel centres lie on lattice points
            Shader.SetGlobalTexture(PsGlobals.LandHeightTex, _far); Shader.SetGlobalVector(PsGlobals.LandHeightRect, half); Shader.SetGlobalTexture(PsGlobals.LandMaskTex, _mask); Shader.SetGlobalVector(PsGlobals.LandMaskRect, half); Shader.SetGlobalTexture(PsGlobals.LandYardTex, _yards);
            Shader.SetGlobalTexture(PsGlobals.LandFieldTex, _fields); Shader.SetGlobalTexture(PsGlobals.LandTableTex, _table); Shader.SetGlobalTexture(PsGlobals.LandNoiseTex, _noise);
        }

        /// <summary>Metres inside the nearest shoulder, and the elevation of that shoulder's edge beside the spot.</summary>
        float RoadEdge(float x, float z, float here, out float edge)
        {
            Span<RoadNet.Hit> hits = stackalloc RoadNet.Hit[8]; int n = Roads.Gather(x, z, hits), k = -1; float best = -100f; for (int i = 0; i < n; i++) if (hits[i].Inside > best) { best = hits[i].Inside; k = i; }
            edge = here; if (k < 0) return best; Vec2 c = Roads.Chains[hits[k].Chain].Line.PointAt(hits[k].Station, out Vec2 t), side = t.Perp * Mathf.Sign(hits[k].Lateral); c += side * (hits[k].Half + hits[k].Shoulder * 0.9f); edge = _terrain.Height(c.X, c.Y); return best;
        }

        static Texture2D Texture(string name, int w, int h, TextureFormat f, bool mips, TextureWrapMode wrap = TextureWrapMode.Clamp, FilterMode filter = FilterMode.Bilinear) => new Texture2D(w, h, f, mips, true) { name = name, wrapMode = wrap, filterMode = filter, anisoLevel = 1 };
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);

        /// <summary>Room for a crop, ripeness, bare knobs and wet hollows.</summary>
        IEnumerable<float> Masks(float[] draw)
        {
            // Height against the average of the surroundings: knobs have lost their topsoil and stand thin and pale, hollows stay dark, wet and green.
            float[] mean = Blurred(Elevation, 6), broad = Blurred(Elevation, 22); yield return 0.3f; var px = new Color32[Nx * Nz];
            for (int j = 0; j < Nz; j++)
            {
                for (int i = 0; i < Nx; i++)
                {
                    int o = j * Nx + i; float x = Area.MinX + i * Step, z = Area.MinZ + j * Step, rise = (Elevation[o] - mean[o]) / 0.16f + (Elevation[o] - broad[o]) / 0.9f, patch = 0.55f * SimNoise.Perlin2(x / 210f, z / 210f, 71u) + 0.45f * SimNoise.Perlin2(x / 83f, z / 83f, 72u);
                    float room = Mathf.Min(16f, (0.62f - draw[o]) * 30f); room = Mathf.Min(room, YardRoom(x, z)); if (_land?.River != null && _land.River.Project(x, z, 60f, out var r)) room = Mathf.Min(room, Mathf.Abs(r.Lateral) - _land.River.HalfWidth - 9f);
                    float knob = Mathf.Clamp01(0.30f * rise + 0.55f * patch - 0.12f), wet = Mathf.Clamp01(-0.24f * rise + 0.8f * Mathf.Clamp01(draw[o] * 1.6f) + 0.12f * patch), ripe = Mathf.Clamp01(0.5f + 0.10f * rise + 0.42f * patch - 0.12f * wet + 0.12f * knob);
                    px[o] = new Color32(B(0.5f + room / 32f), B(ripe), B(knob), B(wet));
                }
                if ((j & 31) == 31) yield return 0.3f + 0.7f * j / Nz;
            }
            _mask = Texture("land mask", Nx, Nz, TextureFormat.RGBA32, false); _mask.SetPixels32(px); _mask.Apply(false, true);
        }
        /// <summary>Metres from the mown edge of the nearest yard, negative on it.</summary>
        float YardRoom(float x, float z)
        {
            float best = 16f; foreach (PadDef p in _def.Pads)
            {
                float dx = x - p.Center.X, dz = z - p.Center.Y; if (Mathf.Abs(dx) + Mathf.Abs(dz) > p.HalfSize.X + p.HalfSize.Y + 40f) continue; float s = Mathf.Sin(p.Heading), c = Mathf.Cos(p.Heading), u = Mathf.Abs(dx * c - dz * s) - p.HalfSize.X, v = Mathf.Abs(dx * s + dz * c) - p.HalfSize.Y;
                float outside = new Vector2(Mathf.Max(0f, u), Mathf.Max(0f, v)).magnitude, d = outside > 0f ? outside : Mathf.Max(u, v); best = Mathf.Min(best, d - 3.5f);
            }
            return best;
        }
        float[] Blurred(float[] src, int radius)
        {
            var a = new float[src.Length]; var b = new float[src.Length];
            for (int j = 0; j < Nz; j++) { float sum = 0f; int o = j * Nx; for (int i = -radius; i <= radius; i++) sum += src[o + Mathf.Clamp(i, 0, Nx - 1)]; for (int i = 0; i < Nx; i++) { a[o + i] = sum / (2 * radius + 1); sum += src[o + Math.Min(Nx - 1, i + radius + 1)] - src[o + Math.Max(0, i - radius)]; } }
            for (int i = 0; i < Nx; i++) { float sum = 0f; for (int j = -radius; j <= radius; j++) sum += a[Mathf.Clamp(j, 0, Nz - 1) * Nx + i]; for (int j = 0; j < Nz; j++) { b[j * Nx + i] = sum / (2 * radius + 1); sum += a[Math.Min(Nz - 1, j + radius + 1) * Nx + i] - a[Math.Max(0, j - radius) * Nx + i]; } }
            return b;
        }

        // ---------------------------------------------------------------- fields

        /// <summary>Which fields touch each 16 m cell, and one column of facts per field. The shader compares rectangles, so edges are exact at any distance.</summary>
        void Fields()
        {
            int w = (int)Mathf.Ceil(Area.Width / FieldStep), h = (int)Mathf.Ceil(Area.Depth / FieldStep), n = Mathf.Min(_def.Fields.Length, 254); var px = new Color32[w * h]; var share = new float[w * h * 4]; var ids = new byte[w * h * 4];
            for (int f = 0; f < n; f++)
            {
                Rect2 r = _def.Fields[f].Area; const float pad = 1.5f; int i0 = Cell(r.MinX - pad, Area.MinX, w), i1 = Cell(r.MaxX + pad, Area.MinX, w), j0 = Cell(r.MinZ - pad, Area.MinZ, h), j1 = Cell(r.MaxZ + pad, Area.MinZ, h);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                {
                    float x0 = Area.MinX + i * FieldStep, z0 = Area.MinZ + j * FieldStep, over = Mathf.Max(0.01f, Mathf.Min(r.MaxX, x0 + FieldStep) - Mathf.Max(r.MinX, x0)) * Mathf.Max(0.01f, Mathf.Min(r.MaxZ, z0 + FieldStep) - Mathf.Max(r.MinZ, z0));
                    if (r.MaxX + pad < x0 || r.MinX - pad > x0 + FieldStep || r.MaxZ + pad < z0 || r.MinZ - pad > z0 + FieldStep) continue; int o = (j * w + i) * 4, k = 3; if (over <= share[o + 3]) continue;
                    while (k > 0 && over > share[o + k - 1]) { share[o + k] = share[o + k - 1]; ids[o + k] = ids[o + k - 1]; k--; } share[o + k] = over; ids[o + k] = (byte)(f + 1);
                }
            }
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(ids[i * 4], ids[i * 4 + 1], ids[i * 4 + 2], ids[i * 4 + 3]);
            _fields = Texture("land fields", w, h, TextureFormat.RGBA32, false, TextureWrapMode.Clamp, FilterMode.Point); _fields.SetPixels32(px); _fields.Apply(false, true);
            Shader.SetGlobalVector(PsGlobals.LandFieldRect, new Vector4(1f / FieldStep, 1f / FieldStep, -Area.MinX / FieldStep, -Area.MinZ / FieldStep)); Shader.SetGlobalVector(PsGlobals.LandFieldSize, new Vector4(w, h, n, 0f));

            int columns = Mathf.Max(1, n); var t = new float[columns * 4 * 4];
            for (int f = 0; f < n; f++)
            {
                FieldDef d = _def.Fields[f]; Rect2 r = d.Area; float sin = Mathf.Sin(d.RowHeading), cos = Mathf.Cos(d.RowHeading); uint id = (uint)d.Id * 7919u + 17u; float a = SimRandom.Value01(id, 11u), b = SimRandom.Value01(id, 12u), c = SimRandom.Value01(id, 13u);
                Put(t, columns, f, 0, r.MinX, r.MinZ, r.MaxX, r.MaxZ); Put(t, columns, f, 1, (float)d.Crop, d.Height, sin, cos);
                // Another variety, another sowing date: a little lighter or darker, a little riper or greener.
                float light = 0.93f + 0.14f * a, ripe = (b - 0.5f) * (d.Crop == CropType.WinterWheat ? 0.16f : 0.12f); Put(t, columns, f, 2, light * (1f + ripe * 0.7f), light, light * (1f - ripe * 0.9f), c);
                bool tilled = d.Crop != CropType.Pasture && d.Crop != CropType.Lawn; const float boom = 27.4f; float across0 = Mathf.Min(Mathf.Min(r.MinX * cos - r.MinZ * sin, r.MaxX * cos - r.MinZ * sin), Mathf.Min(r.MinX * cos - r.MaxZ * sin, r.MaxX * cos - r.MaxZ * sin));
                Put(t, columns, f, 3, d.Crop == CropType.Milo ? 0.762f : 0.1905f, tilled && d.Crop != CropType.Fallow ? boom : 0f, -across0, boom * 0.5f);
            }
            _table = Texture("land field table", columns, 4, TextureFormat.RGBAFloat, false, TextureWrapMode.Clamp, FilterMode.Point); _table.SetPixelData(t, 0); _table.Apply(false, true);
        }
        static int Cell(float v, float origin, int count) => Mathf.Clamp((int)Mathf.Floor((v - origin) / FieldStep), 0, count - 1);
        static void Put(float[] t, int columns, int f, int row, float x, float y, float z, float w) { int o = (row * columns + f) * 4; t[o] = x; t[o + 1] = y; t[o + 2] = z; t[o + 3] = w; }

        // ---------------------------------------------------------------- noise

        /// <summary>Four tiling noises, each spread evenly over 0..1: 4, 8, 16 and 32 bumps per tile with two finer octaves on top.</summary>
        void Noise()
        {
            const int n = 256; var v = new float[n * n]; var px = new Color32[n * n]; var sorted = new float[n * n];
            for (int c = 0; c < 4; c++)
            {
                int period = 4 << c; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float s = 0f, amp = 1f; int p = period; for (int o = 0; o < 3; o++) { s += amp * Tiling(x * p / (float)n, y * p / (float)n, p, p, (uint)(c * 7 + o)); amp *= 0.5f; p *= 2; } v[y * n + x] = s; }
                // Even spread: the darkest twentieth is as common as any other, so thresholds in the shaders mean a share of the ground.
                Array.Copy(v, sorted, v.Length); Array.Sort(sorted); for (int i = 0; i < v.Length; i++) { int at = Array.BinarySearch(sorted, v[i]); if (at < 0) at = ~at; byte b = (byte)Mathf.Min(255, at * 256L / v.Length); Color32 k = px[i]; if (c == 0) k.r = b; else if (c == 1) k.g = b; else if (c == 2) k.b = b; else k.a = b; px[i] = k; }
            }
            _noise = Texture("land noise", n, n, TextureFormat.RGBA32, true, TextureWrapMode.Repeat); _noise.SetPixels32(px); _noise.Apply(true, true);
        }
        /// <summary>Gradient noise that repeats after so many bumps each way.</summary>
        internal static float Tiling(float x, float y, int periodX, int periodY, uint seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float u = x - xi, v = y - yi, su = u * u * u * (u * (u * 6f - 15f) + 10f), sv = v * v * v * (v * (v * 6f - 15f) + 10f);
            float a = Slope(xi, yi, u, v), b = Slope(xi + 1, yi, u - 1f, v), c = Slope(xi, yi + 1, u, v - 1f), d = Slope(xi + 1, yi + 1, u - 1f, v - 1f); return Mathf.Lerp(Mathf.Lerp(a, b, su), Mathf.Lerp(c, d, su), sv);
            float Slope(int i, int j, float dx, float dy) { float t = SimRandom.Value01((uint)((i % periodX) + (j % periodY) * 977), seed * 131u + 5u) * Mathf.PI * 2f; return Mathf.Cos(t) * dx + Mathf.Sin(t) * dy; }
        }

        public void Release()
        {
            foreach (Texture2D t in new[] { _far, _mask, _yards, _fields, _table, _noise }) if (t != null) UnityEngine.Object.Destroy(t); _far = _mask = _yards = _fields = _table = _noise = null; Elevation = null;
        }
        /// <summary>Bytes on the graphics card.</summary>
        public long Bytes => (long)Nx * Nz * 16 + (_fields != null ? _fields.width * _fields.height * 4L : 0L) + 256 * 256 * 4 * 4 / 3;

        /// <summary>Drawn elevation far from the camera, between lattice points.</summary>
        public float Lattice(float x, float z)
        {
            float u = Mathf.Clamp((x - Area.MinX) / Step, 0f, Nx - 1.001f), v = Mathf.Clamp((z - Area.MinZ) / Step, 0f, Nz - 1.001f); int i = (int)u, j = (int)v, o = j * Nx + i; u -= i; v -= j;
            return Mathf.Lerp(Mathf.Lerp(Elevation[o], Elevation[o + 1], u), Mathf.Lerp(Elevation[o + Nx], Elevation[o + Nx + 1], u), v);
        }
    }
}
