using System;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PrairieStatic.Game.Effects
{
    /// <summary>The weather a pane is in this frame.</summary>
    public struct GlassWeather
    {
        /// <summary>Wind m/s, rain mm/h, fall speed of its drops m/s, and water thrown at the glass by wheels and other vehicles, mm of depth per second.</summary>
        public Vector3 Wind; public float Rain, Fall, Thrown;
        public double Time;
        /// <summary>Size of one pixel at a distance of one metre, m.</summary>
        public float Pixel;
    }

    /// <summary>
    /// One window seen from inside: its drops, the marks its wipers leave, fog, dirt and cracks. Takes the place of the pane's own material while the camera is behind it and gives it back afterwards.
    /// Everything follows from the vehicle's state and the weather; a jump in time or a loaded save settles the pane into the look such weather gives.
    /// </summary>
    public sealed class GlassPane
    {
        const int Shown = 160, Insects = Shown - GlassDrops.Capacity;
        static int Id(string n) => Shader.PropertyToID(n);
        static readonly int Area = Id("_GlassArea"), Cell = Id("_GlassCell"), Now = Id("_GlassNow"), Run = Id("_GlassRun"), Vent = Id("_GlassVent"), Tint = Id("_GlassTint"), FieldTex = Id("_FieldTex"), DropsMap = Id("_DropsMap"), FlowMap = Id("_FlowMap"), DirtMap = Id("_DirtMap"),
            Fade = Id("_GlassFade"), Track = Id("_GlassTrack"), TrackWide = Id("_GlassTrackWide"), Wiper = Id("_GlassWiper"), Sweep = Id("_GlassSweep"), Wear = Id("_GlassWear"), DropAt = Id("_GlassDrop"), LeanAt = Id("_GlassLean"), Shape = Id("_GlassShape"), Look = Id("_GlassLook"), BaseMap = Id("_BaseMap");
        static readonly int[] Hits = { Id("_Hit0"), Id("_Hit1"), Id("_Hit2"), Id("_Hit3") };

        /// <summary>One blade in metres on the pane; angles in radians, counter-clockwise from +u, unwrapped.</summary>
        sealed class Blade
        {
            public Transform Node; public Vector3 Tip; public Vector2 Pivot; public float Inner, Outer, Rest, Turn, Angle, Drawn, Way, Left, LeftAngle, Low, High; public bool Moves;
        }

        readonly Material _pane, _drops, _field; readonly RenderTexture _memory; readonly GlassDrops _sim = new GlassDrops(); readonly Mesh _quads; readonly GameObject _object; readonly MeshRenderer _dropsOn; readonly bool _ready;
        readonly Vector4[] _at = new Vector4[Shown], _lean = new Vector4[Shown], _track = new Vector4[Shown], _wide = new Vector4[Shown]; int _tracks; Vector4 _fade = Vector4.one; bool _blank;
        Renderer _on; Material _was; GlassShape _shape; VehiclePart _part; Transform _vehicle; Vector3 _outward; readonly Blade[] _blades = { new Blade(), new Blade() }; int _bladeCount; long _step = -1; float _lying, _run, _fogPeak, _warm, _bugSeed;

        public bool On => _on != null;
        /// <summary>Water, dirt, fog or cracks: anything the glass would show.</summary>
        public bool Busy { get; private set; }
        /// <summary>Share of the pane covered by drops, 0..1, and rain that reaches it, mm of depth per second.</summary>
        public float Beaded { get; private set; }
        public float Arriving { get; private set; }
        public GlassDrops Drops => _sim; public GlassShape Surface => _shape; public Texture Memory => _memory;

        public GlassPane(int width, Transform parent, MaterialLibrary materials)
        {
            _pane = Load("PrairieStatic/GlassWaterPane"); _drops = Load("PrairieStatic/GlassWaterDrops"); _field = Load("Hidden/PrairieStatic/GlassWaterField"); _ready = _pane != null && _drops != null && _field != null;
            _memory = new RenderTexture(new RenderTextureDescriptor(width, width / 2, RenderTextureFormat.ARGBHalf, 0) { sRGB = false, useMipMap = false }) { name = "Memory of a pane", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; _memory.Create();
            _object = new GameObject("Drops on glass"); _object.transform.SetParent(parent, false); _object.SetActive(false); _quads = Quads(); _object.AddComponent<MeshFilter>().sharedMesh = _quads; _dropsOn = _object.AddComponent<MeshRenderer>(); _dropsOn.shadowCastingMode = ShadowCastingMode.Off; _dropsOn.receiveShadows = false;
            if (!_ready) return; _dropsOn.sharedMaterial = _drops; _pane.SetTexture(FieldTex, _memory); _pane.SetTexture(DropsMap, materials?.Texture("fx_windshield_drops") ?? Clear(materials)); _pane.SetTexture(FlowMap, materials?.Texture("fx_windshield_rivulets") ?? Clear(materials));
        }
        static Texture Clear(MaterialLibrary m) => m != null ? m.Clear : Texture2D.blackTexture;
        static Material Load(string name) { Shader s = Shader.Find(name); if (s != null) return new Material(s) { name = name, hideFlags = HideFlags.DontSave }; Debug.LogError("Shader " + name + " is missing; windows stay dry."); return null; }
        static Mesh Quads()
        {
            var p = new Vector3[Shown * 4]; var t = new int[Shown * 6]; for (int i = 0; i < Shown; i++) { for (int k = 0; k < 4; k++) p[i * 4 + k] = new Vector3((k & 1) * 2 - 1, (k >> 1) * 2 - 1, i); int a = i * 4, o = i * 6; t[o] = a; t[o + 1] = a + 1; t[o + 2] = a + 2; t[o + 3] = a + 2; t[o + 4] = a + 1; t[o + 5] = a + 3; }
            var m = new Mesh { name = "Drops on glass", hideFlags = HideFlags.DontSave }; m.SetVertices(p); m.SetTriangles(t, 0, false); return m;
        }

        // ------------------------------------------------------------ taking a window over

        /// <summary>Puts this look on a pane. shape is learned from the mesh when null.</summary>
        public void Bind(Renderer pane, VehiclePart part, Transform vehicle, Transform wiperL, Transform wiperR, uint seed, GlassShape shape = null)
        {
            if (pane == _on) return; Release(); if (!_ready || pane == null) return; MeshFilter mesh = pane.GetComponent<MeshFilter>(); _shape = shape ?? GlassShape.From(mesh != null ? mesh.sharedMesh : null); if (_shape == null) return;
            _on = pane; _part = part; _vehicle = vehicle; _was = pane.sharedMaterial; pane.sharedMaterial = _pane; _object.transform.SetParent(pane.transform, false); _object.SetActive(true); Bounds b = mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.bounds : new Bounds(_shape.Place(_shape.Middle), Vector3.one * 2f); b.Expand(0.1f); _quads.bounds = b;
            Texture dirt = _was != null && _was.HasProperty(BaseMap) ? _was.GetTexture(BaseMap) : null; if (dirt != null) { _pane.SetTexture(DirtMap, dirt); _pane.SetTextureScale(DirtMap, new Vector2(1.3f, 1.3f)); }
            Rect a = _shape.Area; const float rim = 0.02f; float sx = 1f / (a.width + rim * 2f), sy = 1f / (a.height + rim * 2f); var area = new Vector4(sx, sy, (rim - a.xMin) * sx, (rim - a.yMin) * sy); _pane.SetVector(Area, area); _field.SetVector(Area, area);
            _pane.SetVector(Cell, new Vector4(1f / _memory.width, 1f / _memory.height, 1.5f, 0f)); _drops.SetVectorArray(Shape, _shape.Surface);
            Vector3 u = _shape.AlongU(_shape.Middle), v = _shape.AlongV(_shape.Middle), n = Vector3.Cross(u, v).normalized, ahead = pane.transform.InverseTransformDirection(vehicle.forward); _outward = Vector3.Dot(n, ahead) * (part == VehiclePart.RearGlass ? -1f : 1f) >= 0f ? n : -n;
            _bladeCount = 0; if (part == VehiclePart.Windshield) { AddBlade(wiperL, new Vector3(-0.505f, 1.262f, 1.262f)); AddBlade(wiperR, new Vector3(0.125f, 1.262f, 1.262f)); }
            _sim.Reset(a, _shape.Left, _shape.Right, seed); _bugSeed = SimRandom.Value01(seed, 5u); _step = -1; _blank = true; _tracks = 0; _fade = Vector4.one; _fogPeak = 0f; _warm = -1f; _lying = 0f;
        }

        /// <summary>Gives the pane its own material back.</summary>
        public void Release()
        {
            if (_on != null && _on.sharedMaterial == _pane) _on.sharedMaterial = _was; _on = null; _was = null; _shape = null; Busy = false; if (_object != null) _object.SetActive(false);
        }

        /// <summary>A blade is measured from its node: the pivot is the node, the tip the vertex farthest from it. Without a node the place given (vehicle space) stands in.</summary>
        void AddBlade(Transform node, Vector3 place)
        {
            Blade b = _blades[_bladeCount]; b.Node = node; b.Moves = false; b.Way = 0f; b.Left = 0f; b.Tip = new Vector3(0.585f, 0f, 0f); float outer = 0f; Transform space = _on.transform;
            if (node != null)
            {
                MeshFilter[] parts = node.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < parts.Length; i++) { Mesh m = parts[i].sharedMesh; if (m == null || !m.isReadable) continue; Vector3[] at = m.vertices; for (int k = 0; k < at.Length; k++) { Vector3 p = node.InverseTransformPoint(parts[i].transform.TransformPoint(at[k])); if (p.sqrMagnitude > outer * outer) { outer = p.magnitude; b.Tip = p; } } }
                place = space.InverseTransformPoint(node.position);
            }
            else place = space.InverseTransformPoint(_vehicle.TransformPoint(place));
            b.Pivot = _shape.On(place); Vector2 tip = _shape.On(node != null ? space.InverseTransformPoint(node.TransformPoint(b.Tip)) : place + _shape.AlongU(b.Pivot).normalized * 0.585f * Mathf.Sign(Vector3.Dot(space.TransformDirection(_shape.AlongU(b.Pivot)), _vehicle.right))) - b.Pivot;
            b.Outer = Mathf.Clamp(tip.magnitude, 0.15f, 1f); b.Inner = b.Outer * 0.15f; b.Rest = b.Angle = b.Drawn = Mathf.Atan2(tip.y, tip.x); b.Low = b.High = b.Angle;
            // Parked it lies along the lower edge; it rises through the vertical and stops short of the other side.
            b.Turn = (Mathf.Cos(b.Rest) >= 0f ? 1f : -1f) * 98f * Mathf.Deg2Rad; _bladeCount++;
        }
        float AngleOf(Blade b, float phase)
        {
            float posed = b.Rest + b.Turn * phase; if (b.Node == null) return posed; Vector2 tip = _shape.On(_on.transform.InverseTransformPoint(b.Node.TransformPoint(b.Tip))) - b.Pivot; float a = Mathf.Atan2(tip.y, tip.x); a += 6.2831853f * Mathf.Round((b.Angle - a) / 6.2831853f);
            if (!b.Moves && Mathf.Abs(a - b.Rest) > 0.04f) b.Moves = true; return b.Moves ? a : posed;
        }

        // ------------------------------------------------------------ frame

        public void Frame(VehicleState v, in GlassWeather w)
        {
            if (_on == null) { Busy = false; return; }
            Transform t = _on.transform; Vector3 along = t.TransformDirection(_shape.AlongU(_shape.Middle)).normalized, up = t.TransformDirection(_shape.AlongV(_shape.Middle)).normalized, outward = t.TransformDirection(_outward), speed = Conv.V(v.Body.Velocity), air = w.Wind - speed; bool front = _part == VehiclePart.Windshield;
            float into = Mathf.Max(0f, -Vector3.Dot(air, outward)), fall = Mathf.Max(w.Fall, 2f), hits = Mathf.Max(0f, -Vector3.Dot(air + Vector3.down * fall, outward)) / fall; Arriving = w.Rain / 3600f * hits * Mathf.Clamp01((outward.y + 0.6f) * 2.5f) + w.Thrown;
            var forces = new GlassForces { Pull = new Vector2(Vector3.Dot(Vector3.down, along), Vector3.Dot(Vector3.down, up)) * 9.81f, Air = new Vector2(Vector3.Dot(air, along), Vector3.Dot(air, up)) * (front ? 1f : 0.35f), Fan = into * 1.3f, Rain = Arriving, Shake = Mathf.Clamp01(speed.magnitude / 32f) };

            long step = (long)Math.Floor(w.Time * 60.0); int n = (int)Math.Min(Math.Max(step - _step, -1), 1000); bool fresh = _step < 0 || n < 0 || n > 30; if (fresh) { n = 0; Settle(v, forces); } _step = step; float dt = n / 60f;
            // Drops pick up where the last frame left them; the blades move evenly between two frames, however long that was.
            for (int k = 0; k < _bladeCount; k++) { Blade b = _blades[k]; b.LeftAngle = AngleOf(b, Mathf.Clamp01(v.WiperPhase)); if (fresh) b.Angle = b.Drawn = b.Low = b.High = b.LeftAngle; }
            for (int s = 0; s < n; s++)
            {
                for (int k = 0; k < _bladeCount; k++)
                {
                    Blade b = _blades[k]; float to = Mathf.Lerp(b.Angle, b.LeftAngle, 1f / (n - s)), way = Mathf.Abs(to - b.Angle) < 1e-4f ? 0f : Mathf.Sign(to - b.Angle);
                    if (b.Way != 0f && way != b.Way) { b.Left = Mathf.Clamp01(_sim.Pushed[k] / 900f); b.Rest = b.Moves ? b.Rest : b.Rest; _sim.Release(k, b.Pivot, b.Inner, b.Outer, b.Angle + 0.006f * b.Way); _turned[k] = b.Angle + 0.004f / b.Outer * b.Way; }
                    if (way != 0f) _sim.Wipe(k, b.Pivot, b.Inner, b.Outer, b.Angle, to); b.Way = way; b.Angle = to; b.Low = Mathf.Min(b.Low, to); b.High = Mathf.Max(b.High, to);
                }
                _sim.Advance(forces);
            }

            // Water that lies here decides how many small drops there are. The state knows it over minutes, the rain of the last seconds adds to it.
            _lying += Arriving * dt; _lying -= _lying * dt * (Arriving > 1e-5f ? 0.02f : 0.045f) * (1f + air.magnitude * 0.12f); _lying = Mathf.Min(_lying, 0.5f); float mine = 1f - Mathf.Exp(-_lying / 0.035f); Beaded = Mathf.Clamp01(Mathf.Max(mine, v.GlassWater * 1.15f)); _run += dt;
            _fade.x *= Mathf.Exp(-dt * (Arriving * 30f + 0.004f)); _fade.y *= Mathf.Exp(-dt / 1.1f); _fade.z *= Mathf.Exp(-dt / 0.45f); _fade.w *= Mathf.Exp(-dt / 700f);

            float fog = Mathf.Clamp01(v.GlassFog), dirt = Mathf.Clamp01(v.GlassDirt * (front ? 1f : 1.5f)), broken = 0f; for (int k = 0; k < 4; k++) { Vector4 hit = _was != null && _was.HasProperty(Hits[k]) ? _was.GetVector(Hits[k]) : Vector4.zero; _pane.SetVector(Hits[k], hit); broken = Mathf.Max(broken, hit.z); }
            // Warm air rises from the vents: the lower part is clear long before the top is.
            bool blowing = v.Controls.Defrost && v.EngineRunning; _fogPeak = Mathf.Max(fog, _warm < 0f && blowing ? Mathf.Max(fog, 0.55f) : _fogPeak - dt * 0.01f); float wanted = blowing && _fogPeak > 0.02f ? Mathf.Clamp01(1f - fog / _fogPeak) : 0f; _warm = _warm < 0f ? wanted : _warm + (wanted - _warm) * Conv.Follow(dt, blowing ? 1.5f : 12f);
            Rect a = _shape.Area; float sheet = Mathf.Clamp01((Arriving - 0.035f) / 0.11f); Vector2 run = new Vector2(forces.Pull.x + forces.Air.x * forces.Air.magnitude * 0.018f, forces.Pull.y + forces.Air.y * forces.Air.magnitude * 0.018f) * 0.045f;
            _pane.SetVector(Now, new Vector4(Beaded, sheet, Mathf.Lerp(fog, _fogPeak, _warm), dirt)); _pane.SetVector(Run, new Vector4(run.x, run.y, forces.Fan * forces.Air.magnitude * 0.0008f, _run % 600f)); _pane.SetVector(Vent, new Vector4(a.center.x, a.yMin, _warm * a.height * 1.35f, 0.5f / Mathf.Max(0.05f, a.width * a.width * 0.25f)));
            _pane.SetVector(Tint, front ? new Vector4(0.62f, 0.80f, 0.78f, a.yMax - 0.10f) : new Vector4(0.34f, 0.35f, 0.36f, a.yMin - 1f));
            Upload(v, dirt, fog, w.Pixel, (float)(w.Time * 60.0 - step)); Busy = Beaded > 0.004f || dirt > 0.01f || fog > 0.01f || broken > 0f || _sim.Count > 0; if (_dropsOn.enabled != Busy) _dropsOn.enabled = Busy;
        }
        readonly float[] _turned = new float[2];

        void Settle(VehicleState v, in GlassForces f)
        {
            _lying = -Mathf.Log(1f - Mathf.Min(v.GlassWater, 0.95f)) * 0.035f + Arriving * 2f; _sim.Settle(f, Mathf.Clamp01(Mathf.Max(v.GlassWater, Arriving * 12f))); _blank = true; _tracks = 0; _fade = Vector4.one; _warm = -1f; _run = 0f;
        }

        /// <summary>Puts the drops, their tracks and the insects into the arrays the shaders read.</summary>
        void Upload(VehicleState v, float dirt, float fog, float pixel, float part)
        {
            int n = _sim.Count; _tracks = 0;
            for (int i = 0; i < GlassDrops.Capacity; i++)
            {
                if (i >= n) { _at[i] = Vector4.zero; continue; } ref GlassDrops.Drop d = ref _sim.Drops[i]; float speed = Mathf.Sqrt(d.Vx * d.Vx + d.Vy * d.Vy), x = d.X + d.Vx * GlassDrops.Step * part, y = d.Y + d.Vy * GlassDrops.Step * part;
                _at[i] = new Vector4(x, y, d.Radius * Mathf.Clamp01(0.45f + d.Age * 6f), d.Seed); Vector2 way = speed > 0.004f ? new Vector2(d.Vx, d.Vy) / speed : Vector2.down; _lean[i] = new Vector4(way.x, way.y, d.Lean, Mathf.Clamp01(d.Age * 12f));
                float dx = d.X - d.FromX, dy = d.Y - d.FromY; if (dx * dx + dy * dy < 4e-8f) continue; _track[_tracks] = new Vector4(d.FromX, d.FromY, d.X, d.Y); _wide[_tracks++] = new Vector4(d.Radius * 0.95f, Mathf.Min(0.9f, d.Radius * 130f), 1f, 0f); d.FromX = d.X; d.FromY = d.Y;
            }
            Rect a = _shape.Area;
            for (int k = 0; k < Insects; k++)
            {
                uint s = (uint)(k * 7 + (int)(_bugSeed * 60000f)); float x = Mathf.Lerp(a.xMin, a.xMax, SimRandom.Value01(s, 1u)), y = Mathf.Lerp(a.yMin, a.yMax, 0.12f + 0.85f * SimRandom.Value01(s, 2u)), seen = Mathf.Clamp01(dirt * 2.2f - k * 0.16f);
                for (int j = 0; j < _bladeCount; j++) { float dx = x - _blades[j].Pivot.x, dy = y - _blades[j].Pivot.y, r = Mathf.Sqrt(dx * dx + dy * dy); if (r > _blades[j].Inner && r < _blades[j].Outer && dy > 0f) seen *= 0.35f; }
                _at[GlassDrops.Capacity + k] = seen > 0.02f ? new Vector4(x, y, -(0.0018f + 0.0032f * SimRandom.Value01(s, 3u)), SimRandom.Value01(s, 4u)) : Vector4.zero; float turn = 6.2831853f * SimRandom.Value01(s, 5u); _lean[GlassDrops.Capacity + k] = new Vector4(Mathf.Cos(turn), Mathf.Sin(turn), SimRandom.Value01(s, 6u), seen);
            }
            _drops.SetVectorArray(DropAt, _at); _drops.SetVectorArray(LeanAt, _lean); _drops.SetVector(Look, new Vector4(pixel * 1.3f, fog * (1f - _warm), 0f, 0f));
        }

        /// <summary>Brings the memory texture up to date. Once per frame, before anything looks at it.</summary>
        public void Draw(CommandBuffer cmd)
        {
            if (_on == null) return; bool still = _fade == Vector4.one && _tracks == 0; for (int k = 0; k < _bladeCount; k++) still &= _blades[k].High - _blades[k].Low < 1e-4f; if (still && !_blank) return;
            cmd.SetRenderTarget(_memory, _blank ? RenderBufferLoadAction.DontCare : RenderBufferLoadAction.Load, RenderBufferStoreAction.Store); if (_blank) cmd.ClearRenderTarget(false, true, Color.clear); _blank = false;
            cmd.SetGlobalVector(Fade, _fade); cmd.DrawProcedural(Matrix4x4.identity, _field, 0, MeshTopology.Triangles, 3); _fade = Vector4.one;
            if (_tracks > 0) { cmd.SetGlobalVectorArray(Track, _track); cmd.SetGlobalVectorArray(TrackWide, _wide); cmd.DrawProcedural(Matrix4x4.identity, _field, 1, MeshTopology.Triangles, _tracks * 6); _tracks = 0; }
            for (int k = 0; k < _bladeCount; k++)
            {
                Blade b = _blades[k]; if (b.High - b.Low < 1e-4f && b.Left <= 0f) continue;
                cmd.SetGlobalVector(Wiper, new Vector4(b.Pivot.x, b.Pivot.y, b.Inner, b.Outer)); cmd.SetGlobalVector(Sweep, new Vector4((b.Low + b.High) * 0.5f, (b.High - b.Low) * 0.5f, b.Way >= 0f ? 1f : -1f, Mathf.Clamp01(_sim.Pushed[k] / 700f) * Mathf.Abs(b.Way)));
                cmd.SetGlobalVector(Wear, new Vector4(0.37f + 0.21f * k, Mathf.Clamp01(Beaded * 0.6f + Arriving * 6f), b.Left, _turned[k])); cmd.DrawProcedural(Matrix4x4.identity, _field, 2, MeshTopology.Triangles, 6); b.Low = b.High = b.Angle; b.Left = 0f;
            }
        }

        public void Dispose()
        {
            Release(); if (_object != null) Object.Destroy(_object); Object.Destroy(_quads); if (_memory != null) { _memory.Release(); Object.Destroy(_memory); } if (_pane != null) Object.Destroy(_pane); if (_drops != null) Object.Destroy(_drops); if (_field != null) Object.Destroy(_field);
        }
    }
}
