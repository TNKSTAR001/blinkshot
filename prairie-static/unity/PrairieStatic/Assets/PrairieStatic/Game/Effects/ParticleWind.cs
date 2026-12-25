using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// The air as thousands of light things feel it. Asking the simulation for every leaf would cost more than drawing them, so the wind is kept on a
    /// coarse grid that travels with the camera and is renewed a few nodes a frame. Close to a vortex the grid is far too coarse: there the
    /// vortex itself is asked, which is what makes dust and straw spiral in, rise and fly off exactly as the damage says they should.
    /// </summary>
    public sealed class ParticleWind
    {
        /// <summary>What hangs in the air and how wet it is, for whoever decides to kick something up.</summary>
        public struct Air { public float Dust, Rain, Hail, Turbulence, Temperature, Dewpoint; }

        public const int Side = 13; public const float Cell = 24f;
        const int Levels = 3, AirSide = 5; const float AirCell = 72f, Low = 3f, Middle = 25f, High = 120f;
        const int NodesPerFrame = 26, AirPerFrame = 2, MaxCores = 6;

        struct Node { public int X, Z; public bool Known; public Vector3 Quiet0, Full0, Quiet1, Full1, Quiet2, Full2; }
        struct AirNode { public int X, Z; public bool Known; public Air Air; }

        readonly Node[] _nodes = new Node[Side * Side]; readonly AirNode[] _air = new AirNode[AirSide * AirSide]; readonly VortexState[] _vortices = new VortexState[16];
        readonly Vector4[] _cores = new Vector4[MaxCores]; int _coreCount, _live, _cursor, _airCursor, _x0, _z0, _ax0, _az0; SimContext _sim; double _time;

        /// <summary>Vortices at the time of the last Prepare, in the order the simulation gave them.</summary>
        public VortexState[] Vortices => _vortices;
        public int VortexCount => _live;
        public double Time => _time;

        public void Reset(SimContext sim)
        {
            _sim = sim; _cursor = _airCursor = _coreCount = _live = 0; for (int i = 0; i < _nodes.Length; i++) _nodes[i].Known = false; for (int i = 0; i < _air.Length; i++) _air[i].Known = false;
        }

        /// <summary>Call once a frame, before anything asks for wind.</summary>
        public void Prepare(Vector3 camera, double time)
        {
            _time = time; _live = _coreCount = 0; if (_sim?.Weather == null) return;
            if (_sim.Vortices != null)
            {
                _live = Mathf.Min(_sim.Vortices.GetVortices(time, _vortices), _vortices.Length);
                for (int i = 0; i < _live && _coreCount < MaxCores; i++)
                {
                    ref VortexState v = ref _vortices[i]; if (v.NodeCount == 0 || v.Kind == VortexKind.Subvortex || v.SurfaceContact <= 0f) continue;
                    Vec3 f = v.Foot; float reach = Mathf.Max(3.5f * v.Nodes[0].CoreRadius, 50f) + 30f; _cores[_coreCount++] = new Vector4(f.X, 0f, f.Z, reach * reach);
                }
            }
            _x0 = Mathf.FloorToInt(camera.x / Cell) - Side / 2; _z0 = Mathf.FloorToInt(camera.z / Cell) - Side / 2;
            _ax0 = Mathf.FloorToInt(camera.x / AirCell) - AirSide / 2; _az0 = Mathf.FloorToInt(camera.z / AirCell) - AirSide / 2;
            // Rows that came into reach are filled at once; the rest take turns, so every node is renewed about ten times a second.
            for (int z = 0; z < Side; z++) for (int x = 0; x < Side; x++) { int wx = _x0 + x, wz = _z0 + z; ref Node n = ref _nodes[Slot(wx, Side) + Slot(wz, Side) * Side]; if (!n.Known || n.X != wx || n.Z != wz) Renew(ref n, wx, wz); }
            for (int z = 0; z < AirSide; z++) for (int x = 0; x < AirSide; x++) { int wx = _ax0 + x, wz = _az0 + z; ref AirNode n = ref _air[Slot(wx, AirSide) + Slot(wz, AirSide) * AirSide]; if (!n.Known || n.X != wx || n.Z != wz) Renew(ref n, wx, wz); }
            for (int i = 0; i < NodesPerFrame; i++) { _cursor = (_cursor + 1) % _nodes.Length; ref Node n = ref _nodes[_cursor]; Renew(ref n, n.X, n.Z); }
            for (int i = 0; i < AirPerFrame; i++) { _airCursor = (_airCursor + 1) % _air.Length; ref AirNode n = ref _air[_airCursor]; Renew(ref n, n.X, n.Z); }
        }

        static int Slot(int i, int side) { int m = i % side; return m < 0 ? m + side : m; }

        void Renew(ref Node n, int x, int z)
        {
            n.X = x; n.Z = z; n.Known = true; float wx = x * Cell, wz = z * Cell, g = _sim.Terrain.Height(wx, wz);
            Layer(wx, wz, g, Low, out n.Quiet0, out n.Full0); Layer(wx, wz, g, Middle, out n.Quiet1, out n.Full1); Layer(wx, wz, g, High, out n.Quiet2, out n.Full2);
        }
        void Layer(float x, float z, float ground, float height, out Vector3 quiet, out Vector3 full)
        {
            var p = new Vec3(x, ground + height, z); Vec3 w = _sim.Weather.SampleBackgroundWind(p, height, _time); quiet = new Vector3(w.X, w.Y, w.Z); full = quiet; if (_live == 0) return;
            var inf = VortexInfluence.None; _sim.Vortices.Accumulate(p, height, _time, ref inf); full = quiet * inf.BackgroundWeight + new Vector3(inf.Wind.X, inf.Wind.Y, inf.Wind.Z);
        }
        void Renew(ref AirNode n, int x, int z)
        {
            n.X = x; n.Z = z; n.Known = true; float wx = x * AirCell, wz = z * AirCell; AtmosphereSample s = _sim.Weather.SampleAtmosphere(new Vec3(wx, _sim.Terrain.Height(wx, wz) + 2f, wz), 2f, _time);
            n.Air = new Air { Dust = s.Dust, Rain = s.RainRate, Hail = s.HailRate, Turbulence = s.Turbulence, Temperature = s.Temperature, Dewpoint = s.Dewpoint };
        }

        /// <summary>Wind at a point a given height above the ground. Outside the grid the nearest edge answers.</summary>
        public Vector3 At(Vector3 p, float height)
        {
            for (int i = 0; i < _coreCount; i++)
            {
                float dx = p.x - _cores[i].x, dz = p.z - _cores[i].z; if (dx * dx + dz * dz >= _cores[i].w) continue;
                var inf = VortexInfluence.None; _sim.Vortices.Accumulate(new Vec3(p.x, p.y, p.z), Mathf.Max(0.3f, height), _time, ref inf);
                return Grid(p.x, p.z, height, false) * inf.BackgroundWeight + new Vector3(inf.Wind.X, inf.Wind.Y, inf.Wind.Z);
            }
            return Grid(p.x, p.z, height, true);
        }

        /// <summary>True when the vortex itself answers here, so the caller should ask often.</summary>
        public bool NearCore(Vector3 p) { for (int i = 0; i < _coreCount; i++) { float dx = p.x - _cores[i].x, dz = p.z - _cores[i].z; if (dx * dx + dz * dz < _cores[i].w) return true; } return false; }

        Vector3 Grid(float x, float z, float height, bool full)
        {
            float fx = Mathf.Clamp(x / Cell - _x0, 0f, Side - 1.001f), fz = Mathf.Clamp(z / Cell - _z0, 0f, Side - 1.001f); int ix = (int)fx, iz = (int)fz; fx -= ix; fz -= iz;
            int x0 = Slot(_x0 + ix, Side), x1 = Slot(_x0 + ix + 1, Side), z0 = Slot(_z0 + iz, Side) * Side, z1 = Slot(_z0 + iz + 1, Side) * Side;
            ref Node a = ref _nodes[x0 + z0]; ref Node b = ref _nodes[x1 + z0]; ref Node c = ref _nodes[x0 + z1]; ref Node d = ref _nodes[x1 + z1];
            float wa = (1f - fx) * (1f - fz), wb = fx * (1f - fz), wc = (1f - fx) * fz, wd = fx * fz;
            if (height <= Low)
            {
                // Under the lowest layer the wind falls off toward the ground as over short stubble.
                float s = height < 0.05f ? 0.28f : Mathf.Pow(height / Low, 0.31f); if (s > 1f) s = 1f;
                return full ? Mix(a.Full0, b.Full0, c.Full0, d.Full0, wa * s, wb * s, wc * s, wd * s) : Mix(a.Quiet0, b.Quiet0, c.Quiet0, d.Quiet0, wa * s, wb * s, wc * s, wd * s);
            }
            if (height < Middle)
            {
                float t = (height - Low) / (Middle - Low), u = 1f - t;
                return full ? Mix(a.Full0, b.Full0, c.Full0, d.Full0, wa * u, wb * u, wc * u, wd * u) + Mix(a.Full1, b.Full1, c.Full1, d.Full1, wa * t, wb * t, wc * t, wd * t)
                            : Mix(a.Quiet0, b.Quiet0, c.Quiet0, d.Quiet0, wa * u, wb * u, wc * u, wd * u) + Mix(a.Quiet1, b.Quiet1, c.Quiet1, d.Quiet1, wa * t, wb * t, wc * t, wd * t);
            }
            float k = Mathf.Clamp01((height - Middle) / (High - Middle)), m = 1f - k;
            return full ? Mix(a.Full1, b.Full1, c.Full1, d.Full1, wa * m, wb * m, wc * m, wd * m) + Mix(a.Full2, b.Full2, c.Full2, d.Full2, wa * k, wb * k, wc * k, wd * k)
                        : Mix(a.Quiet1, b.Quiet1, c.Quiet1, d.Quiet1, wa * m, wb * m, wc * m, wd * m) + Mix(a.Quiet2, b.Quiet2, c.Quiet2, d.Quiet2, wa * k, wb * k, wc * k, wd * k);
        }
        static Vector3 Mix(in Vector3 a, in Vector3 b, in Vector3 c, in Vector3 d, float wa, float wb, float wc, float wd) =>
            new Vector3(a.x * wa + b.x * wb + c.x * wc + d.x * wd, a.y * wa + b.y * wb + c.y * wc + d.y * wd, a.z * wa + b.z * wb + c.z * wc + d.z * wd);

        /// <summary>Wind straight from the simulation, for the few places far from the camera where something is about to be raised.</summary>
        public Vector3 Exact(float x, float z, float height)
        {
            if (_sim?.Weather == null) return Vector3.zero; Vec3 w = _sim.Weather.SampleWind(new Vec3(x, _sim.Terrain.Height(x, z) + height, z), height, _time); return new Vector3(w.X, w.Y, w.Z);
        }

        /// <summary>Rain, dust and temperature near the ground around the camera.</summary>
        public Air AirAt(float x, float z)
        {
            int ix = Mathf.Clamp(Mathf.RoundToInt(x / AirCell), _ax0, _ax0 + AirSide - 1), iz = Mathf.Clamp(Mathf.RoundToInt(z / AirCell), _az0, _az0 + AirSide - 1); return _air[Slot(ix, AirSide) + Slot(iz, AirSide) * AirSide].Air;
        }
    }
}
