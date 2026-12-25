using System;
using System.Collections.Generic;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// What the air and the sky are doing to the land, as textures for PrairieWind.hlsl: wind near and far, water and hail on the ground, damage, and the weather at the camera.
    /// Everything is sampled from the simulation in small helpings; nothing here has an opinion of its own.
    /// </summary>
    public sealed class EnvironmentFields : IGameView, IFramePass
    {
        const int NearCells = 128, FarCells = 64, WetCells = 256, WetCore = 64; const float NearCell = 12f, FarCell = 100f, WetCell = 16f;
        /// <summary>Seconds a full round of samples takes.</summary>
        const float NearRound = 1.3f, FarRound = 4f, WetRound = 9f, CoreRound = 1.2f, GustLife = 9f;

        static readonly int SheetOld = Shader.PropertyToID("_SheetOld"), SheetNew = Shader.PropertyToID("_SheetNew"), OldRect = Shader.PropertyToID("_OldRect"), NewRect = Shader.PropertyToID("_NewRect"), PlaceRect = Shader.PropertyToID("_PlaceRect"), Age = Shader.PropertyToID("_Age");

        GameContext _g; WindSheet _near, _far; DamageSheets _damage; Material _compose; MaterialPropertyBlock _nearBlock, _farBlock; RenderTexture _nearNow, _farNow; Texture2D _gust, _ground; double _shown = -1.0; float _owedNear, _owedFar, _owedWet, _owedCore; int _drawn = -1, _frame;
        Color32[] _wet; int _wetCursor, _coreCursor; float _wetX, _wetZ, _nextX, _nextZ; Color32[] _wetNext; bool _wetMoved; float _sinceUpload; readonly HailCover _hail = new HailCover(); Vector4 _here;

        string IGameView.Name => "Environment fields"; string IFramePass.Name => "Wind now"; int IGameView.Order => 10;
        FramePassEvent IFramePass.Event => FramePassEvent.Prepare; int IFramePass.Order => -20;

        /// <summary>Bytes on the graphics card, and how many wind samples and damage tiles were spent, for the cost report.</summary>
        public long Bytes => _near.Bytes + _far.Bytes + _damage.Bytes + NearCells * NearCells * 8L + FarCells * FarCells * 8L + WetCells * WetCells * 4L + 128 * 128 * 4L; public int DamageTiles => _damage.Sent;

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; Vector3 p = Eye(); double now = g.Sim.Time; _near = new WindSheet("wind near", NearCells, NearCell, 14); _far = new WindSheet("wind far", FarCells, FarCell, 3) { Seen = SeenFar };
            _compose = new Material(Shader.Find("PrairieStatic/TerrainWind")) { name = "wind now" }; _nearBlock = new MaterialPropertyBlock(); _farBlock = new MaterialPropertyBlock(); _nearNow = Target("wind near now", NearCells); _farNow = Target("wind far now", FarCells);
            Shader.SetGlobalTexture(PsGlobals.WindNearTex, _nearNow); Shader.SetGlobalTexture(PsGlobals.WindFarTex, _farNow); _gust = GustPattern(); Shader.SetGlobalTexture(PsGlobals.GustTex, _gust); yield return 0.05f;
            _hail.Start(g.Sim, FarCells, FarCell); _far.Restart(now, p.x, p.z); _hail.MoveTo(_far.OriginX, _far.OriginZ, now); while (_hail.CatchUp(400)) yield return 0.1f;
            while (!_far.Fill(g.Sim.Weather, 400, now)) yield return 0.15f; _near.Restart(now, p.x, p.z); int k = 0; while (!_near.Fill(g.Sim.Weather, 400, now)) yield return 0.2f + 0.3f * Mathf.Min(1f, ++k / 45f);
            _wet = new Color32[WetCells * WetCells]; _wetNext = new Color32[WetCells * WetCells]; _ground = new Texture2D(WetCells, WetCells, TextureFormat.RGBA32, false, true) { name = "ground state", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 1 };
            Place(p, out _wetX, out _wetZ); for (int j = 0; j < WetCells; j++) { for (int i = 0; i < WetCells; i++) _wet[j * WetCells + i] = Wet(_wetX, _wetZ, i, j); if ((j & 7) == 7) yield return 0.5f + 0.4f * j / WetCells; }
            Array.Copy(_wet, _wetNext, _wet.Length); _nextX = _wetX; _nextZ = _wetZ; SendWet(); Shader.SetGlobalTexture(PsGlobals.GroundTex, _ground);
            _damage = new DamageSheets(g.Sim.Crops.Map); for (int i = 0; i < 64; i++) { _damage.Update(p.x, p.z, 20); if ((i & 3) == 3) yield return 0.9f + 0.1f * i / 64f; }
            FramePasses.Register(this); Place(now); yield return 1f;
        }
        public void OnEvent(in SimEvent e) { }

        public void Teardown()
        {
            FramePasses.Unregister(this); _near?.Release(); _far?.Release(); _damage?.Release(); foreach (UnityEngine.Object o in new UnityEngine.Object[] { _gust, _ground, _compose }) if (o != null) UnityEngine.Object.Destroy(o);
            foreach (RenderTexture t in new[] { _nearNow, _farNow }) if (t != null) { t.Release(); UnityEngine.Object.Destroy(t); }
        }

        static RenderTexture Target(string name, int size) { var t = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false }; t.Create(); return t; }
        Vector3 Eye() { Vector3 p = _g.View.Position; if (p == Vector3.zero && _g.Sim.Player != null) p = Conv.V(_g.Sim.Player.EyePosition); return p; }

        // ---------------------------------------------------------------- each frame

        public void Frame(in FrameInfo f)
        {
            SimContext sim = _g.Sim; Vector3 p = Eye(); _frame = f.FrameIndex; double now = f.Time;
            // A jump of the clock (review, restart) makes what was sampled worthless: catch up as fast as is decent.
            if (_shown >= 0.0 && (now < _shown - 0.5 || now > _shown + 4.0)) { _near.Restart(now, p.x, p.z); _far.Restart(now, p.x, p.z); _near.Drop(); _far.Drop(); _hail.Forget(now); } _shown = now;
            float dt = Mathf.Max(f.SimDt, f.RealDt * 0.35f), rush = _near.Ready ? 1f : 5f; float round = NearRound;
            _owedNear = Mathf.Min(_owedNear + dt * rush * NearCells * NearCells / round, 900f * rush); if (_near.Idle) _near.Restart(now, p.x, p.z); int n = (int)_owedNear; _owedNear -= n; _near.Fill(sim.Weather, n, now);
            _owedFar = Mathf.Min(_owedFar + dt * rush * FarCells * FarCells / FarRound, 200f * rush); if (_far.Idle) { _far.Restart(now, p.x, p.z); _hail.MoveTo(_far.OriginX, _far.OriginZ, now); } n = (int)_owedFar; _owedFar -= n; _far.Fill(sim.Weather, n, now); _hail.CatchUp(12);
            Water(p, dt); _damage.Update(p.x, p.z, 2); Place(now);
            // The weather on the lens and at the ears.
            AtmosphereSample a = sim.Weather.SampleAtmosphere(Conv.S(p), Mathf.Max(0f, p.y - sim.Terrain.Height(p.x, p.z)), now); var here = new Vector4(a.RainRate, a.HailRate, a.Dust, a.Temperature - a.Dewpoint);
            _here = f.FrameIndex < 2 ? here : Vector4.Lerp(_here, here, Conv.Follow(f.SimDt, 0.35f)); Shader.SetGlobalVector(PsGlobals.LocalWeather, _here);
        }

        /// <summary>Numbers that carry both sheets and the fine gusts to this moment.</summary>
        void Place(double now)
        {
            Show(_near, _nearBlock, NearRound, now, PsGlobals.WindNearRect); Show(_far, _farBlock, FarRound, now, PsGlobals.WindFarRect);
            // Two generations of fine gusts, half a life apart: each is laid down along the wind of its birth, drifts, and fades before it is torn out of shape.
            double turn = now / GustLife; int g0 = (int)Math.Floor(turn), g1 = (int)Math.Floor(turn + 0.5); float p0 = (float)(turn - g0), p1 = (float)(turn + 0.5 - g1); Vector3 eye = Eye();
            if (g0 != _born0) { _born0 = g0; _axis0 = Axis(now); _place0 = new Vector2(eye.x, eye.z) + 97f * new Vector2(SimRandom.Value01((uint)g0, 51u), SimRandom.Value01((uint)g0, 52u)); }
            if (g1 != _born1) { _born1 = g1; _axis1 = Axis(now); _place1 = new Vector2(eye.x, eye.z) + 97f * new Vector2(SimRandom.Value01((uint)g1, 53u), SimRandom.Value01((uint)g1, 54u)); }
            Shader.SetGlobalVector(PsGlobals.GustDrift, new Vector4((p0 - 0.5f) * GustLife, (p1 - 0.5f) * GustLife, Mathf.Sin(p0 * Mathf.PI), Mathf.Sin(p1 * Mathf.PI))); Shader.SetGlobalVector(PsGlobals.GustPlace, new Vector4(_place0.x, _place0.y, _place1.x, _place1.y)); Shader.SetGlobalVector(PsGlobals.GustAxis, new Vector4(_axis0.x, _axis0.y, _axis1.x, _axis1.y));
        }
        int _born0 = int.MinValue, _born1 = int.MinValue; Vector2 _axis0 = Vector2.up, _axis1 = Vector2.up, _place0, _place1;
        Vector2 Axis(double now) { Vector3 p = Eye(); Vec3 w = _g.Sim.Weather.SampleBackgroundWind(new Vec3(p.x, WindSheet.SampleHeight, p.z), WindSheet.SampleHeight, now); var v = new Vector2(w.X, w.Z); return v.sqrMagnitude > 0.01f ? v.normalized : Vector2.up; }

        static void Show(WindSheet s, MaterialPropertyBlock b, float round, double now, int rect)
        {
            float side = s.Size * s.Cell; var place = new Vector4(side, side, 0f, 0f); place.z = -s.NewRect.z / s.NewRect.x; place.w = -s.NewRect.w / s.NewRect.y; float share = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)(now - s.ReadyAt) / (round * 0.9f)));
            b.SetTexture(SheetOld, s.Old); b.SetTexture(SheetNew, s.New); b.SetVector(OldRect, s.OldRect); b.SetVector(NewRect, s.NewRect); b.SetVector(PlaceRect, place); b.SetVector(Age, new Vector4(Mathf.Clamp((float)(now - s.OldTime), 0f, 6f), Mathf.Clamp((float)(now - s.NewTime), 0f, 6f), share, 0f)); Shader.SetGlobalVector(rect, s.NewRect);
        }

        bool IFramePass.Prepare(Camera camera, int width, int height) => _drawn != _frame;
        void IFramePass.Render(CommandBuffer cmd, Camera camera, in FrameTargets targets)
        {
            _drawn = _frame; cmd.SetRenderTarget(_nearNow, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store); cmd.DrawProcedural(Matrix4x4.identity, _compose, 0, MeshTopology.Triangles, 3, 1, _nearBlock);
            cmd.SetRenderTarget(_farNow, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store); cmd.DrawProcedural(Matrix4x4.identity, _compose, 0, MeshTopology.Triangles, 3, 1, _farBlock);
        }

        // ---------------------------------------------------------------- water and hail on the ground

        void SeenFar(int cell, AtmosphereSample a) => _hail.Add(cell, a.HailRate);
        static void Place(Vector3 eye, out float x, out float z) { x = (Mathf.Round(eye.x / 256f) - 8f) * 256f; z = (Mathf.Round(eye.z / 256f) - 8f) * 256f; }

        Color32 Wet(float x0, float z0, int i, int j)
        {
            float x = x0 + (i + 0.5f) * WetCell, z = z0 + (j + 0.5f) * WetCell; IGround ground = _g.Sim.Ground;
            return new Color32(B(ground.Wetness(x, z)), B(ground.SoilMoisture(x, z)), B(ground.WaterDepth(x, z)), B(_hail.Cover(x, z)));
        }
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);

        /// <summary>The square kilometre round the camera is looked over every second or so, the rest of the map in nine. A move of the map waits for a full round and then swaps in one piece.</summary>
        void Water(Vector3 eye, float dt)
        {
            const int all = WetCells * WetCells, core = WetCore * WetCore; _owedWet = Mathf.Min(_owedWet + dt * all / WetRound, 400f); int n = (int)_owedWet; _owedWet -= n;
            for (; n > 0; n--)
            {
                if (_wetCursor == 0) { Place(eye, out _nextX, out _nextZ); _wetMoved = _nextX != _wetX || _nextZ != _wetZ; } int i = _wetCursor % WetCells, j = _wetCursor / WetCells; Color32 c = Wet(_nextX, _nextZ, i, j); if (_wetMoved) _wetNext[_wetCursor] = c; else _wet[_wetCursor] = c;
                if (++_wetCursor == all) { _wetCursor = 0; if (_wetMoved) { Color32[] t = _wet; _wet = _wetNext; _wetNext = t; _wetX = _nextX; _wetZ = _nextZ; _wetMoved = false; _sinceUpload = 1f; } }
            }
            _owedCore = Mathf.Min(_owedCore + dt * core / CoreRound, 160f); n = (int)_owedCore; _owedCore -= n; int ci = Mathf.Clamp(Mathf.RoundToInt((eye.x - _wetX) / WetCell) - WetCore / 2, 0, WetCells - WetCore), cj = Mathf.Clamp(Mathf.RoundToInt((eye.z - _wetZ) / WetCell) - WetCore / 2, 0, WetCells - WetCore);
            for (; n > 0; n--) { _coreCursor = (_coreCursor + 1) % core; int i = ci + _coreCursor % WetCore, j = cj + _coreCursor / WetCore; _wet[j * WetCells + i] = Wet(_wetX, _wetZ, i, j); }
            if ((_sinceUpload += dt) > 0.4f) SendWet();
        }
        void SendWet() { _sinceUpload = 0f; _ground.SetPixels32(_wet); _ground.Apply(false, false); Shader.SetGlobalVector(PsGlobals.GroundRect, PsGlobals.RectToUv(_wetX, _wetZ, WetCells * WetCell, WetCells * WetCell)); }

        // ---------------------------------------------------------------- fine gusts

        /// <summary>
        /// One tile of the gusts that are smaller than a map cell. Over a crop they come as fronts: short along the wind, two or three times as wide across it.
        /// </summary>
        static Texture2D GustPattern()
        {
            const int n = 128; var a = new float[n * n]; var c = new float[n * n]; double sa = 0, sc = 0;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = (float)x / n, v = (float)y / n; a[y * n + x] = Wave(u, v, 7, 3, 1u) + 0.8f * Wave(u, v, 14, 6, 2u) + 0.45f * Wave(u, v, 29, 14, 3u); c[y * n + x] = Wave(u, v, 6, 4, 4u) + 0.7f * Wave(u, v, 13, 9, 5u); sa += a[y * n + x]; sc += c[y * n + x];
            }
            float ma = (float)(sa / a.Length), mc = (float)(sc / c.Length); double va = 0, vc = 0; for (int i = 0; i < a.Length; i++) { va += (a[i] - ma) * (a[i] - ma); vc += (c[i] - mc) * (c[i] - mc); } float ka = 0.4f / (float)Math.Sqrt(va / a.Length), kc = 0.4f / (float)Math.Sqrt(vc / c.Length);
            var px = new Color32[n * n]; for (int i = 0; i < px.Length; i++) px[i] = new Color32(B(0.5f + 0.5f * (a[i] - ma) * ka), B(0.5f + 0.5f * (c[i] - mc) * kc), 0, 255);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "fine gusts", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 1 }; t.SetPixels32(px); t.Apply(true, true); return t;
        }
        static float Wave(float u, float v, int across, int down, uint seed) => GroundMaps.Tiling(u * across, v * down, across, down, seed + 900u);
    }

    /// <summary>
    /// Hail lying on the ground, as a share of it that is white. The simulation keeps no such record, so it is added up here from the hail that has fallen on each cell of the far map; a cell that
    /// comes into the map asks the storm archive what fell there before, which gives the same answer after loading a save or stepping back in time.
    /// </summary>
    sealed class HailCover
    {
        const int Looks = 14; const float Window = 1500f, Melt = 1100f; SimContext _sim; int _size; float _cell, _x0, _z0; float[] _mm, _spare; double[] _seen, _spareSeen; readonly Queue<int> _unknown = new Queue<int>(); double _now;
        public void Start(SimContext sim, int size, float cell) { _sim = sim; _size = size; _cell = cell; _mm = new float[size * size]; _spare = new float[size * size]; _seen = new double[size * size]; _spareSeen = new double[size * size]; _x0 = float.NaN; }
        public void Forget(double now) { _x0 = float.NaN; }

        public void MoveTo(float x0, float z0, double now)
        {
            _now = now; if (x0 == _x0 && z0 == _z0) return; int dx = float.IsNaN(_x0) ? _size : Mathf.RoundToInt((x0 - _x0) / _cell), dz = float.IsNaN(_x0) ? _size : Mathf.RoundToInt((z0 - _z0) / _cell); _unknown.Clear();
            for (int j = 0; j < _size; j++) for (int i = 0; i < _size; i++)
            {
                int o = j * _size + i, si = i + dx, sj = j + dz; bool known = si >= 0 && sj >= 0 && si < _size && sj < _size && _seen[sj * _size + si] >= 0.0; if (known) { _spare[o] = _mm[sj * _size + si]; _spareSeen[o] = _seen[sj * _size + si]; } else { _spare[o] = 0f; _spareSeen[o] = -1.0; _unknown.Enqueue(o); }
            }
            (_mm, _spare) = (_spare, _mm); (_seen, _spareSeen) = (_spareSeen, _seen); _x0 = x0; _z0 = z0;
        }
        /// <summary>Looks up the past of so many cells. False when none is left.</summary>
        public bool CatchUp(int samples)
        {
            for (; samples > 0 && _unknown.Count > 0; samples -= Looks)
            {
                int o = _unknown.Dequeue(); float x = _x0 + (o % _size + 0.5f) * _cell, z = _z0 + (o / _size + 0.5f) * _cell, mm = 0f, span = Mathf.Min(Window, (float)_now), dt = span / Looks;
                for (int k = 0; k < Looks && span > 1f; k++) { double t = _now - span + (k + 0.5f) * dt; mm = mm * Mathf.Exp(-dt / Melt) + _sim.Weather.SampleAtmosphere(new Vec3(x, 2f, z), 2f, t).HailRate * dt / 3600f; } _mm[o] = mm; _seen[o] = _now;
            }
            return _unknown.Count > 0;
        }
        public void Add(int cell, float rate) { double last = _seen[cell]; if (last < 0.0) return; float dt = Mathf.Clamp((float)(_now - last), 0f, 30f); _seen[cell] = _now; _mm[cell] = _mm[cell] * Mathf.Exp(-dt / Melt) + rate * dt / 3600f; }
        /// <summary>Four millimetres of ice (as water) hide the ground.</summary>
        public float Cover(float x, float z)
        {
            float u = (x - _x0) / _cell - 0.5f, v = (z - _z0) / _cell - 0.5f; int i = Mathf.Clamp((int)u, 0, _size - 2), j = Mathf.Clamp((int)v, 0, _size - 2), o = j * _size + i; u = Mathf.Clamp01(u - i); v = Mathf.Clamp01(v - j);
            float mm = Mathf.Lerp(Mathf.Lerp(_mm[o], _mm[o + 1], u), Mathf.Lerp(_mm[o + _size], _mm[o + _size + 1], u), v); return mm < 0.02f ? 0f : 1f - Mathf.Exp(-mm / 1.6f);
        }
    }
}
