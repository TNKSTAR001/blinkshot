using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One building in the world: its seeded strengths, what is still attached, the air it feels and the joints that are letting go. Split by
    /// job: this file holds state and scheduling, Loads turns wind into joint demand, Failure decides what lets go and why, Release hands
    /// loose parts to gravity, Inputs takes impacts, heat, hail, water and people, Save stores what cannot be rebuilt.
    /// </summary>
    internal sealed partial class StructureRuntime
    {
        /// <summary>Wind at the eaves that wakes a building up and lets it go back to sleep, m/s. Nothing sound fails below 25.</summary>
        const float AlertSpeed = 17f, CalmSpeed = 15f;
        /// <summary>Ticks between evaluations: something just broke, strong wind, quiet weather.</summary>
        const int BreakingStride = 3, WindyStride = 6, CalmStride = 60;
        /// <summary>Gusts shorter than this do not load a whole wall at once, s.</summary>
        const float GustLag = 0.3f;

        public readonly StructureModel M; public readonly StructureInstance S; public readonly uint Seed;
        readonly SimContext _ctx; readonly StructureSystem _system; readonly StructureWorkspace _w; readonly ComponentDef[] _parts;

        // ---- strengths: seeded value relative to the median, and the factor set from outside (options, wind lab)
        readonly float[] _asBuilt, _scale;
        /// <summary>Share of a joint's present demand that arrived because other joints let go.</summary>
        readonly float[] _shifted;
        /// <summary>0 none, 1 resting on its support, 2 lifted off it, 3 slipped off for good. Only for failed joints that can rest.</summary>
        readonly byte[] _contact;
        /// <summary>What the frame solver sees: 0 nothing, 1 fastened, 2 resting.</summary>
        readonly byte[] _acting;
        readonly bool[] _present, _open; FrameSolver.Factor _factor; /* share of a panel's edges that lost their neighbour */ readonly float[] _loose; readonly double[][] _leafInverse;

        // ---- air
        readonly Vec3[] _nodeWorld; readonly float[] _nodeHeight, _nodeDrop; readonly Vec3[] _nodeWind; readonly Vec3 _eaveWorld; readonly float _eaveHeight;
        float _density = SimConstants.RhoSurface, _gust3, _shelter = 1f, _peakNode; bool _settled; int _vortex; AtmosphereSample _eave;

        // ---- scheduling
        long _next, _last = -1; bool _awake, _changed; double _quietSince, _lastBreak = -1e9; int _lastBreakEvent;
        readonly int _phase;
        public bool Awake => _awake; public float NodeSpeed => _peakNode; public float Shelter { get => _shelter; set => _shelter = value; } public float Gust3 => _gust3;
        public bool[] Present => _present; public FrameSolver.Factor Factor => _factor;

        public StructureRuntime(StructureSystem system, StructureModel model, StructureInstance instance, uint seed, int phase)
        {
            _system = system; _ctx = system.Context; _w = system.Workspace; M = model; S = instance; Seed = seed; _phase = phase; _parts = instance.Archetype.Components; int n = M.PartCount, m = M.JointCount;
            _asBuilt = new float[m]; _scale = new float[m]; _shifted = new float[m]; _contact = new byte[m]; _acting = new byte[m]; _present = new bool[n]; _open = new bool[n]; _loose = new float[n]; _leafInverse = new double[n][]; _factor = M.Pristine;
            _fallStart = new double[n]; _fallFrom = new Pose3[n]; _fallTo = new Pose3[n]; _fallPivot = new Vec3[n]; _fallTime = new float[n]; _breachEvent = new int[M.RoomCount]; _breachPart = new int[M.RoomCount]; _breachPressure = new float[M.RoomCount]; _breachTime = new double[M.RoomCount]; _jumpEvent = new int[M.RoomCount];
            for (int r = 0; r < M.RoomCount; r++) { _breachPart[r] = -1; _breachTime[r] = -1e9; S.Rooms[r].Temperature = 24f; }
            Vec3[] nodes = M.Nodes; _nodeWorld = new Vec3[nodes.Length]; _nodeHeight = new float[nodes.Length]; _nodeDrop = new float[nodes.Length]; _nodeWind = new Vec3[nodes.Length];
            for (int i = 0; i < nodes.Length; i++) { _nodeWorld[i] = S.Pose.TransformPoint(nodes[i]); _nodeHeight[i] = AboveGround(_nodeWorld[i]); }
            _eaveWorld = S.Pose.TransformPoint(new Vec3(0f, MathF.Max(1f, S.Archetype.EaveHeight), 0f)); _eaveHeight = AboveGround(_eaveWorld);
            Strengths(); for (int i = 0; i < n; i++) { _present[i] = true; S.Components[i].Offset = Pose3.Identity; }
            for (int j = 0; j < m; j++) { _scale[j] = 1f; _acting[j] = 1; S.Connections[j].Integrity = 1f; S.Connections[j].CapacityScale = _asBuilt[j]; }
            S.RemainingComponents = n; _next = phase; S.Powered = true;
        }
        float AboveGround(Vec3 p) => MathF.Max(0.5f, p.Y - (_ctx.Terrain != null ? _ctx.Terrain.Height(p.X, p.Z) : S.Pose.Position.Y));

        /// <summary>
        /// Capacity of every joint relative to its median. Lognormal, with a little of the scatter shared by the whole house (one crew, one lumber
        /// load) and by all joints of a kind (one box of nails). Cut off at 2.5 standard deviations: a grossly defective joint is an option or
        /// prior damage, not luck. Poor condition widens the scatter; workmanship moves everything.
        /// </summary>
        void Strengths()
        {
            const float shared = 0.05f, kind = 0.15f; float own = MathF.Sqrt(1f - shared - kind), a = MathF.Sqrt(shared), b = MathF.Sqrt(kind), house = Normal(Seed, 0x51A7u), widen = 1f + 0.8f * MathX.Saturate(1f - S.Placement.Condition); ConnectionDef[] joints = S.Archetype.Connections;
            for (int j = 0; j < joints.Length; j++)
            {
                float z = own * Normal(Seed, 1000u + (uint)j) + a * house + b * Normal(Seed, 500u + (uint)joints[j].Kind), cov = joints[j].Variability * widen; _asBuilt[j] = S.Placement.Workmanship * MathF.Exp(MathF.Sqrt(MathF.Log(1f + cov * cov)) * MathX.Clamp(z, -2.5f, 2.5f));
            }
        }
        /// <summary>Standard normal deviate from integer keys.</summary>
        static float Normal(uint seed, uint key) { float u = MathF.Max(1e-7f, SimRandom.Value01(seed, key * 2u)), v = SimRandom.Value01(seed, key * 2u + 1u); return MathF.Sqrt(-2f * MathF.Log(u)) * MathF.Cos(MathX.TwoPi * v); }

        /// <summary>Makes the next tick look at this building even in still air.</summary>
        void Wake() { _changed = true; }

        // ------------------------------------------------------------ schedule

        public void Tick(long tick, double time)
        {
            if (_falling > 0) Fall(time); if (tick < _next && !_changed) return;
            float dt = _last < 0 ? SimConstants.TickDt * CalmStride : MathF.Max(1, tick - _last) * SimConstants.TickDt; _last = tick; IWeather weather = _ctx.Weather;
            if (weather == null) { _next = tick + CalmStride; if (_changed) Evaluate(time, MathF.Min(dt, 0.1f), tick); return; }
            _eave = weather.SampleAtmosphere(_eaveWorld, _eaveHeight, time); if (!_eave.Wind.IsFinite) _eave.Wind = Vec3.Zero; float speed = _eave.Wind.XZ.Length; TrackGust(speed, dt, time);
            if (!_awake && !_changed && speed < AlertSpeed && _eave.PressureDeficit < 600f) { if (tick % CalmStride == _phase % CalmStride || dt >= 0.9f) Minute(time, dt); _next = tick + CalmStride; return; }
            if (!_awake) { _awake = true; _quietSince = time; _settled = false; dt = MathF.Min(dt, WindyStride * SimConstants.TickDt); _minute = 0f; }
            _minute += dt; if (_minute >= 1f) { Minute(time, _minute); _minute = 0f; }
            SampleAir(time, dt); Evaluate(time, dt, tick);
            if (_peakNode > CalmSpeed || time - _lastBreak < 1.0) _quietSince = time; if (time - _quietSince > 3.0 && !_changed) { _awake = false; Rest(); }
            _next = tick + (!_awake ? CalmStride : time - _lastBreak < 0.6 ? BreakingStride : WindyStride);
        }
        float _minute;
        /// <summary>Works the building out once at this moment, whatever the schedule says. For tools and tests.</summary>
        public void EvaluateNow(double time, float dt = 0.1f) { if (_ctx.Weather != null) SampleAir(time, dt); Evaluate(time, dt, _last); }

        /// <summary>Leaves numbers that describe strong wind at zero once the wind is gone, so views do not show stale load.</summary>
        void Rest() { for (int i = 0; i < M.PartCount; i++) { S.Components[i].Demand = 0f; S.Components[i].LastForce = Vec3.Zero; } for (int j = 0; j < M.JointCount; j++) S.Connections[j].Demand = 0f; }

        /// <summary>Peak 3 s gust: a first-order filter with half the averaging time as its lag has the same smoothing as a 3 s mean.</summary>
        void TrackGust(float speed, float dt, double time)
        {
            _gust3 = _last < 0 || _gust3 == 0f ? speed : _gust3 + (speed - _gust3) * MathX.Approach(MathF.Min(dt, 1f), 1.5f);
            if (_gust3 > S.PeakGust) { S.PeakGust = _gust3; S.PeakGustTime = time; S.PeakGustVortex = DominantOf(_eave); }
        }
        static int DominantOf(in AtmosphereSample a) => a.DominantVortex != 0 && a.VortexSpeed >= 0.6f * a.Wind.Length ? a.DominantVortex : 0;

        // ------------------------------------------------------------ queries used by the system and the survey

        public Vec3 ToLocal(in Vec3 world) => S.Pose.InverseTransformPoint(world);
        public bool IsPresent(int part) => _present[part];
        /// <summary>Came down here and has stopped moving.</summary>
        public bool Landed(int part) => S.Components[part].Status == ComponentStatus.Collapsed && _fallTime[part] <= 0f;
        /// <summary>Strength of a joint set by options or prior damage, relative to how this kind of house is normally built.</summary>
        public float ScaleOf(int joint) => _scale[joint];

        /// <summary>
        /// Room that protects someone at this point in structure space, -1 when none does. A cellar always does while its floor is overhead;
        /// a room above ground does until much of its shell or the roof over it is open.
        /// </summary>
        public int ShelterRoom(Vec3 p)
        {
            RoomDef[] rooms = S.Archetype.Rooms; int found = -1; float least = float.MaxValue;
            for (int r = 0; r < rooms.Length; r++)
            {
                RoomDef d = rooms[r]; Vec3 q = p - d.Center; if (d.Attic || MathF.Abs(q.X) > d.HalfExtents.X || MathF.Abs(q.Y) > d.HalfExtents.Y + 0.05f || MathF.Abs(q.Z) > d.HalfExtents.Z) continue; float size = d.HalfExtents.X * d.HalfExtents.Y * d.HalfExtents.Z; if (size < least) { least = size; found = r; }
            }
            if (found < 0) return -1; bool below = rooms[found].Basement; float open = 0f, shell = 0f; bool cover = false;
            for (int i = 0; i < M.PartCount; i++)
            {
                ComponentDef c = _parts[i]; if (M.Ground[i]) continue; Vec3 q = p - c.Local.Position; bool over = c.Local.Position.Y > p.Y + 1f && MathF.Abs(q.X) < c.HalfExtents.X + 0.7f && MathF.Abs(q.Z) < c.HalfExtents.Z + 0.7f;
                if (below) { cover |= over && _present[i] && c.Kind == ComponentKind.FloorDeck; continue; }
                cover |= over && _present[i] && (c.Kind == ComponentKind.Ceiling || c.Kind == ComponentKind.Truss || c.Kind == ComponentKind.FloorDeck || c.Kind == ComponentKind.RoofDeck || c.Kind == ComponentKind.MetalRoofPanel || c.Kind == ComponentKind.HeadHouse);
                if (c.Room != found && M.Blueprint.FrontRoom[i] != found || c.Kind == ComponentKind.Furnishing) continue; float area = MathF.Max(c.OpeningArea, c.ExposedArea); shell += area; if (!_present[i]) open += area; else if (_open[i]) open += c.OpeningArea;
            }
            return cover && (below || shell <= 0f || open < 0.35f * shell) ? found : -1;
        }
        /// <summary>Position of a part in the structure frame, including sag and collapse.</summary>
        public Pose3 LocalPose(int part) { Pose3 o = S.Components[part].Offset, l = _parts[part].Local; return new Pose3(l.Position + o.Position, o.Rotation * l.Rotation); }
        public EntityRef PartRef(int part) => new EntityRef(EntityKind.StructureComponent, S.Id, part);
        public EntityRef JointRef(int joint) => new EntityRef(EntityKind.StructureConnection, S.Id, joint);
    }
}
