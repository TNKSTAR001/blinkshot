// Stand-ins used by module tests. They are honest about being simple: flat ground, scripted wind, no side effects.
using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Tests
{
    public abstract class StubSystem : ISimSystem
    {
        public virtual string Name => GetType().Name;
        public virtual void Init(SimContext ctx) { }
        public virtual void Tick(double time, float dt) { }
        public virtual void Save(SaveNode node) { }
        public virtual void Load(SaveNode node) { }
    }

    /// <summary>Builds a context with every collaborator filled by a stand-in. Replace what the test is about.</summary>
    public static class TestWorld
    {
        public static SimContext Create(ulong seed = 1)
        {
            var d = new DistrictDef
            {
                Id = "test", Name = "Test", Bounds = new Rect2(-5000, -5000, 5000, 5000), GroundMap = new Rect2(-1024, -1024, 1024, 1024),
                Latitude = 37.9f, DayOfYear = 123, SolarNoon = 12.2f
            };
            var ctx = new SimContext
            {
                Scenario = new ScenarioDef { Id = "test", DistrictId = "test", Seed = seed, StartClock = 18.0 * 3600 + 34 * 60 }, District = d, Events = new EventLog(),
                Terrain = new FlatTerrain(), Collision = new StubCollision(), Ground = new StubGround(), Roads = new StubRoads(), Weather = new StubWeather(), Vortices = new StubVortices(),
                Crops = new StubCrops(), Vehicles = new StubVehicles(), Player = new StubPlayer(), Structures = new StubStructures(), Debris = new StubDebris(), Power = new StubPower(),
                Lightning = new StubLightning(), Fire = new StubFire(), Radar = new StubRadar(), Instruments = new StubInstruments(), Photos = new StubPhotos(), Comms = new StubComms(),
                Residents = new StubResidents(), Mission = new StubMission(), Recorder = new StubRecorder()
            };
            ((StubCollision)ctx.Collision).Terrain = ctx.Terrain;
            return ctx;
        }
        /// <summary>Advances the clock and ticks the given systems in order.</summary>
        public static void Run(SimContext ctx, double seconds, params ISimSystem[] systems) => Run(ctx, seconds, null, systems);
        public static void Run(SimContext ctx, double seconds, Action eachTick, params ISimSystem[] systems)
        {
            int n = (int)Math.Round(seconds * SimConstants.TickRate); var log = ctx.Events as EventLog;
            for (int i = 0; i < n; i++)
            {
                ctx.Tick++; ctx.Time = ctx.Tick / (double)SimConstants.TickRate; if (log != null) { log.CurrentTick = ctx.Tick; log.CurrentTime = ctx.Time; }
                foreach (var s in systems) s.Tick(ctx.Time, SimConstants.TickDt); eachTick?.Invoke();
            }
        }
    }

    public sealed class FlatTerrain : ITerrain
    {
        public float Elevation; public SurfaceType Type = SurfaceType.Grass; public Func<float, float, float> HeightFunc; public Func<float, float, SurfaceType> SurfaceFunc; public float Z0 = 0.03f;
        public float Height(float x, float z) => HeightFunc != null ? HeightFunc(x, z) : Elevation;
        public Vec3 Normal(float x, float z)
        {
            if (HeightFunc == null) return Vec3.Up; const float e = 0.25f;
            return new Vec3(Height(x - e, z) - Height(x + e, z), 2 * e, Height(x, z - e) - Height(x, z + e)).Normalized;
        }
        public SurfaceType Surface(float x, float z) => SurfaceFunc != null ? SurfaceFunc(x, z) : Type;
        public float Roughness(float x, float z) => Z0;
        public float Exposure(float x, float z) => 1f;
    }

    public sealed class StubGround : StubSystem, IGround
    {
        public float WetnessValue, SoilMoistureValue = 0.2f, WaterDepthValue, Stage, RiverLevel = -10f;
        public float Wetness(float x, float z) => WetnessValue; public float SoilMoisture(float x, float z) => SoilMoistureValue; public float WaterDepth(float x, float z) => WaterDepthValue;
        public float RiverStage => Stage; public float RiverSurface(float x, float z) => RiverLevel; public void AddWater(float x, float z, float litres, float radius) { }
    }

    /// <summary>Brute-force collision: terrain plus boxes, vertical cylinders and spheres. Slow and simple.</summary>
    public sealed class StubCollision : ICollisionWorld
    {
        public ITerrain Terrain = new FlatTerrain(); public IGround Ground; readonly Dictionary<int, ColliderDef> _c = new Dictionary<int, ColliderDef>(); readonly List<int> _order = new List<int>(); int _next = 1;
        public readonly List<ImpactReport> ImpactList = new List<ImpactReport>(); public IReadOnlyList<ImpactReport> Impacts => ImpactList;
        public int Add(in ColliderDef def) { _c[_next] = def; _order.Add(_next); return _next++; }
        public void Remove(int id) { if (_c.Remove(id)) _order.Remove(id); }
        public void Move(int id, in Pose3 pose) { if (_c.TryGetValue(id, out var d)) { d.Pose = pose; _c[id] = d; } }
        public bool TryGet(int id, out ColliderDef def) => _c.TryGetValue(id, out def);
        public bool ProbeGround(in Vec3 from, float maxRise, float maxDrop, out GroundHit hit)
        {
            float best = float.NegativeInfinity; hit = default; float h = Terrain.Height(from.X, from.Z);
            if (h <= from.Y + maxRise && h >= from.Y - maxDrop)
            {
                best = h; hit = new GroundHit { Height = h, Normal = Terrain.Normal(from.X, from.Z), Surface = Terrain.Surface(from.X, from.Z), Owner = new EntityRef(EntityKind.World, 0) };
                if (Ground != null) { hit.Wetness = Ground.Wetness(from.X, from.Z); hit.WaterDepth = Ground.WaterDepth(from.X, from.Z); hit.SoilMoisture = Ground.SoilMoisture(from.X, from.Z); }
            }
            foreach (int id in _order)
            {
                var c = _c[id]; if ((c.Flags & ColliderFlags.Walkable) == 0 || c.Shape != ColliderShape.Box) continue; Vec3 l = c.Pose.InverseTransformPoint(new Vec3(from.X, c.Pose.Position.Y + c.HalfExtents.Y, from.Z));
                if (MathF.Abs(l.X) > c.HalfExtents.X || MathF.Abs(l.Z) > c.HalfExtents.Z) continue; float top = c.Pose.Position.Y + c.HalfExtents.Y;
                if (top > best && top <= from.Y + maxRise && top >= from.Y - maxDrop) { best = top; hit = new GroundHit { Height = top, Normal = c.Pose.Rotation.Up, Surface = c.Surface, Owner = c.Owner }; }
            }
            return best > float.NegativeInfinity;
        }
        static bool ClosestPoint(in ColliderDef c, Vec3 p, out Vec3 q, out Vec3 n, out float dist)
        {
            Vec3 l = c.Pose.InverseTransformPoint(p); Vec3 h = c.HalfExtents;
            if (c.Shape == ColliderShape.Sphere) { float r = h.X, d = l.Length; Vec3 ln = d > 1e-6f ? l / d : Vec3.Up; q = c.Pose.TransformPoint(ln * r); n = c.Pose.TransformDirection(ln); dist = d - r; return true; }
            if (c.Shape == ColliderShape.Cylinder)
            {
                float rd = MathF.Sqrt(l.X * l.X + l.Z * l.Z), dy = MathF.Abs(l.Y) - h.Y, dr = rd - h.X; Vec3 rad = rd > 1e-6f ? new Vec3(l.X / rd, 0, l.Z / rd) : Vec3.Right;
                Vec3 ln; if (dr > dy) ln = rad; else ln = new Vec3(0, MathF.Sign(l.Y == 0 ? 1 : l.Y), 0);
                float ox = MathF.Max(dr, 0), oy = MathF.Max(dy, 0); dist = ox > 0 || oy > 0 ? MathF.Sqrt(ox * ox + oy * oy) : MathF.Max(dr, dy); q = p - c.Pose.TransformDirection(ln) * dist; n = c.Pose.TransformDirection(ln); return true;
            }
            Vec3 cl = new Vec3(MathX.Clamp(l.X, -h.X, h.X), MathX.Clamp(l.Y, -h.Y, h.Y), MathX.Clamp(l.Z, -h.Z, h.Z)); Vec3 diff = l - cl; float len = diff.Length;
            if (len > 1e-6f) { q = c.Pose.TransformPoint(cl); n = c.Pose.TransformDirection(diff / len); dist = len; return true; }
            float px = h.X - MathF.Abs(l.X), py = h.Y - MathF.Abs(l.Y), pz = h.Z - MathF.Abs(l.Z); Vec3 nn; float pen;
            if (px <= py && px <= pz) { nn = new Vec3(l.X < 0 ? -1 : 1, 0, 0); pen = px; } else if (py <= pz) { nn = new Vec3(0, l.Y < 0 ? -1 : 1, 0); pen = py; } else { nn = new Vec3(0, 0, l.Z < 0 ? -1 : 1); pen = pz; }
            n = c.Pose.TransformDirection(nn); q = p + n * pen; dist = -pen; return true;
        }
        public int OverlapSphere(in Vec3 center, float radius, ColliderFlags mask, ContactHit[] results)
        {
            int k = 0; foreach (int id in _order)
            {
                var c = _c[id]; if ((c.Flags & mask) == 0) continue; ClosestPoint(c, center, out Vec3 q, out Vec3 n, out float d); if (d >= radius) continue; if (k >= results.Length) break;
                results[k++] = new ContactHit { Collider = id, Owner = c.Owner, Point = q, Normal = n, Depth = radius - d, Flags = c.Flags, BreakEnergy = c.BreakEnergy };
            }
            return k;
        }
        public int OverlapBox(in Pose3 pose, in Vec3 halfExtents, ColliderFlags mask, ContactHit[] results)
        {
            // corner and centre samples are enough for tests
            int k = 0; foreach (int id in _order)
            {
                var c = _c[id]; if ((c.Flags & mask) == 0) continue; float deepest = 0; ContactHit best = default;
                for (int i = 0; i < 9; i++) { Vec3 l = i == 8 ? Vec3.Zero : new Vec3((i & 1) == 0 ? -halfExtents.X : halfExtents.X, (i & 2) == 0 ? -halfExtents.Y : halfExtents.Y, (i & 4) == 0 ? -halfExtents.Z : halfExtents.Z); Vec3 w = pose.TransformPoint(l); ClosestPoint(c, w, out Vec3 q, out Vec3 n, out float d); if (-d > deepest) { deepest = -d; best = new ContactHit { Collider = id, Owner = c.Owner, Point = w, Normal = n, Depth = -d, Flags = c.Flags, BreakEnergy = c.BreakEnergy }; } }
                if (deepest > 0 && k < results.Length) results[k++] = best;
            }
            return k;
        }
        public bool Raycast(in Vec3 origin, in Vec3 direction, float maxDistance, ColliderFlags mask, out RayHit hit)
        {
            // sphere-march against signed distances; terrain by stepping
            Vec3 dir = direction.Normalized; hit = default; float t = 0;
            for (int i = 0; i < 4000 && t < maxDistance; i++)
            {
                Vec3 p = origin + dir * t; float step = 2f; float th = p.Y - Terrain.Height(p.X, p.Z); if (th <= 0.001f) { hit = new RayHit { Distance = t, Point = p, Normal = Terrain.Normal(p.X, p.Z), Owner = new EntityRef(EntityKind.World, 0), Terrain = true, Surface = Terrain.Surface(p.X, p.Z) }; return true; }
                step = MathF.Min(step, MathF.Max(0.01f, th * 0.5f));
                foreach (int id in _order) { var c = _c[id]; if ((c.Flags & mask) == 0) continue; ClosestPoint(c, p, out Vec3 q, out Vec3 n, out float d); if (d <= 0.002f) { hit = new RayHit { Distance = t, Point = p, Normal = n, Owner = c.Owner, Collider = id, Surface = c.Surface }; return true; } step = MathF.Min(step, MathF.Max(0.004f, d)); }
                t += step;
            }
            return false;
        }
        public bool LineOfSight(in Vec3 a, in Vec3 b) { Vec3 d = b - a; float l = d.Length; return l < 0.01f || !Raycast(a, d, l - 0.01f, ColliderFlags.BlocksSight, out _); }
        public void ReportImpact(int collider, in Vec3 point, in Vec3 impulse, float energy, EntityRef source, int causeEvent) { TryGet(collider, out var c); ImpactList.Add(new ImpactReport { Collider = collider, Owner = c.Owner, Source = source, Point = point, Impulse = impulse, Energy = energy, CauseEvent = causeEvent }); }
    }

    public sealed class StubRoads : StubSystem, IRoads
    {
        public readonly Dictionary<int, RoadStatus> Status = new Dictionary<int, RoadStatus>(); public IReadOnlyList<RoadDef> Roads { get; set; } = Array.Empty<RoadDef>();
        public RoadStatus GetStatus(int roadId) => Status.TryGetValue(roadId, out var s) ? s : default;
        public void SetClosed(int roadId, bool closed, ClosureReason reason, Vec2 at, EntityRef source, int causeEvent) => Status[roadId] = new RoadStatus { Closed = closed, Reason = reason, At = at, CauseEvent = causeEvent };
        public bool FindRoute(Vec2 from, Vec2 to, bool avoidClosed, List<Vec2> points, out float length) { points.Clear(); points.Add(from); points.Add(to); length = Vec2.Distance(from, to); return true; }
        public int NearestRoad(Vec2 position, out Vec2 point, out float distance, out float heading) { point = position; distance = 0; heading = 0; return -1; }
    }

    /// <summary>Uniform or scripted air. Set WindFunc for gust histories; everything else is constant unless set.</summary>
    public sealed class StubWeather : StubSystem, IWeather
    {
        public Vec3 Wind; public Func<Vec3, float, double, Vec3> WindFunc; public Func<Vec3, float, double, AtmosphereSample> SampleFunc; public IVortices Vortices;
        public float Temperature = 28f, Dewpoint = 20f, RainRate, HailRate, HailSize, Density = SimConstants.RhoSurface, SurfacePressure = 96000f; public Sounding Sounding { get; set; } = new Sounding();
        public readonly List<StormCellState> CellList = new List<StormCellState>(); public IReadOnlyList<StormCellState> Cells => CellList;
        public int GetCells(double time, StormCellState[] buffer) { int n = Math.Min(buffer.Length, CellList.Count); for (int i = 0; i < n; i++) buffer[i] = CellList[i]; return n; }
        public Vec3 SampleBackgroundWind(in Vec3 p, float h, double t) => WindFunc != null ? WindFunc(p, h, t) : Wind;
        public Vec3 SampleWind(in Vec3 p, float h, double t) { Vec3 bg = SampleBackgroundWind(p, h, t); if (Vortices == null) return bg; var inf = VortexInfluence.None; Vortices.Accumulate(p, h, t, ref inf); return bg * inf.BackgroundWeight + inf.Wind; }
        public AtmosphereSample SampleAtmosphere(in Vec3 p, float h, double t)
        {
            if (SampleFunc != null) return SampleFunc(p, h, t); var inf = VortexInfluence.None; if (Vortices != null) Vortices.Accumulate(p, h, t, ref inf);
            float hydro = SurfacePressure - Density * SimConstants.Gravity * h;
            return new AtmosphereSample { Wind = SampleBackgroundWind(p, h, t) * inf.BackgroundWeight + inf.Wind, Pressure = hydro - inf.PressureDeficit, PressureDeficit = inf.PressureDeficit, Temperature = Temperature, Dewpoint = Dewpoint, RainRate = RainRate, HailRate = HailRate, HailSize = HailSize, Density = Density, Dust = inf.Dust, DebrisLoad = inf.DebrisLoad, CloudWater = inf.CloudWater, Turbulence = inf.Turbulence, DominantVortex = inf.Dominant, VortexSpeed = inf.DominantSpeed };
        }
        public float RainTotal(float x, float z) => 0f; public float CloudShade(float x, float z, double time) => 0f;
    }

    public sealed class StubVortices : StubSystem, IVortices
    {
        public readonly List<VortexState> LiveList = new List<VortexState>(); public IReadOnlyList<VortexState> Live => LiveList; public readonly List<VortexTrack> TrackList = new List<VortexTrack>(); public IReadOnlyList<VortexTrack> Tracks => TrackList;
        public int GetVortices(double time, VortexState[] buffer) { int n = Math.Min(buffer.Length, LiveList.Count); for (int i = 0; i < n; i++) buffer[i] = LiveList[i]; return n; }
        public void Accumulate(in Vec3 p, float h, double t, ref VortexInfluence influence) { } public int Spawn(in VortexSpawn request) => 0;
    }
    /// <summary>One upright Rankine vortex moving at constant velocity: predictable loads for structure, crop and debris tests.</summary>
    public sealed class SimpleVortex : StubSystem, IVortices
    {
        public Vec2 Start, Motion; public float Vmax = 70f, Core = 60f, Alpha = 0.8f; public int Id = 1; readonly List<VortexState> _live = new List<VortexState>(); readonly List<VortexTrack> _tracks = new List<VortexTrack>();
        public Vec2 Center(double t) => Start + Motion * (float)t;
        public IReadOnlyList<VortexState> Live { get { _live.Clear(); _live.Add(State(0)); return _live; } } public IReadOnlyList<VortexTrack> Tracks => _tracks;
        VortexState State(double t) { Vec2 c = Center(t); var n = new VortexNode[2]; for (int i = 0; i < 2; i++) n[i] = new VortexNode { Position = new Vec3(c.X, i * 1000f, c.Y), Velocity = new Vec3(Motion.X, 0, Motion.Y), CoreRadius = Core, Vtan = Vmax, CondensationRadius = Core, CondensationOpacity = 1 }; return new VortexState { Id = Id, Kind = VortexKind.Tornado, Stage = VortexStage.Mature, Nodes = n, NodeCount = 2, Spin = 1, Vmax = Vmax, SurfaceVmax = Vmax, DecayExponent = Alpha, OuterRadius = 2500, SurfaceContact = 1, Translation = Motion, DamageRadius = Core * MathF.Pow(Vmax / 29f, 1 / Alpha) }; }
        public int GetVortices(double time, VortexState[] buffer) { if (buffer.Length == 0) return 0; buffer[0] = State(time); return 1; }
        public void Accumulate(in Vec3 p, float h, double t, ref VortexInfluence inf)
        {
            Vec2 d = p.XZ - Center(t); float r = d.Length; if (r < 1e-3f) { inf.BackgroundWeight = 0; inf.Wind += new Vec3(Motion.X, 0, Motion.Y); return; }
            float x = r / Core, f = x < 1 ? x : MathF.Pow(x, -Alpha); Vec2 e = d / r; float vt = Vmax * f, vr = -0.3f * vt; float w = MathX.Saturate(f); inf.BackgroundWeight *= 1 - w;
            inf.Wind += new Vec3(-e.Y * vt + e.X * vr + Motion.X * w, 0.2f * vt, e.X * vt + e.Y * vr + Motion.Y * w); inf.Dominant = Id; inf.DominantSpeed = vt; inf.PressureDeficit += SimConstants.RhoSurface * Vmax * Vmax * (x < 1 ? 1 - 0.5f * x * x : 0.5f / (x * x));
        }
        public int Spawn(in VortexSpawn request) => 0;
    }

    public sealed class StubCrops : StubSystem, ICrops
    {
        public GroundDamageMap Map { get; } = new GroundDamageMap(new Rect2(-512, -512, 512, 512), 64, 64); public IReadOnlyList<TreeState> Trees { get; } = Array.Empty<TreeState>(); public IReadOnlyList<FenceState> Fences { get; } = Array.Empty<FenceState>();
        public FieldDef FieldAt(float x, float z) => null; public void MarkBurned(float x, float z, float radius, float amount) { } public void Flatten(in Vec3 p, float r, float a, float h) { } public void DamageTree(int tree, TreeDamage damage, float heading, EntityRef source, CauseKind cause, int causeEvent) { }
    }
    public sealed class StubVehicles : StubSystem, IVehicles
    {
        public readonly List<VehicleState> List = new List<VehicleState>(); public IReadOnlyList<VehicleState> All => List; public VehicleState Get(int id) => List.Find(v => v.Id == id); public int Spawn(string model, in Pose3 pose, string livery) => -1; public void SetControls(int id, in VehicleControls controls) { }
        public struct Hit { public int Id; public float Energy; public EntityRef Source; public int Cause; } public readonly List<Hit> Hits = new List<Hit>();
        public void ApplyImpact(int id, in Vec3 point, in Vec3 impulse, float energy, float sharpness, EntityRef source, int causeEvent) => Hits.Add(new Hit { Id = id, Energy = energy, Source = source, Cause = causeEvent });
        public void Recover(int id, in Pose3 pose, bool repairMinimum) { } public void Repair(int id, VehiclePart part) { } public float RepairCost(int id, List<RepairLine> lines) => 0; public void SetDoor(int id, VehiclePart door, float open01) { }
    }
    public sealed class StubPlayer : StubSystem, IPlayer { public PlayerState State { get; } = new PlayerState(); public Vec3 EyePosition => State.Position + new Vec3(0, State.EyeHeight, 0); public void Teleport(in Vec3 position, float yaw) { State.Position = State.PreviousPosition = position; State.ViewYaw = State.BodyYaw = yaw; } public void SetAppearance(string characterId, string outfitId) { } }
    public sealed class StubStructures : StubSystem, IStructures
    {
        public readonly List<StructureInstance> List = new List<StructureInstance>(); public IReadOnlyList<StructureInstance> All => List; public StructureInstance Get(int id) => List.Find(s => s.Id == id); public int Spawn(StructurePlacement placement) => -1; public StructureArchetype GetArchetype(string id) => null;
        public struct Hit { public int Structure, Component; public float Energy; public EntityRef Source; public int Cause; } public readonly List<Hit> Hits = new List<Hit>(); public readonly List<Hit> Heats = new List<Hit>();
        public void ApplyImpact(int structure, int component, in Vec3 point, in Vec3 impulse, float energy, EntityRef source, int causeEvent) => Hits.Add(new Hit { Structure = structure, Component = component, Energy = energy, Source = source, Cause = causeEvent });
        public void ApplyHeat(int structure, int component, float heat, float charAmount, int causeEvent) => Heats.Add(new Hit { Structure = structure, Component = component, Energy = heat, Cause = causeEvent });
        public void SetOpening(int structure, int component, bool open, EntityRef by) { } public void SetConnectionScale(int structure, int connection, float scale) { } public bool IsSheltered(in Vec3 worldPoint, out int structure, out int room) { structure = -1; room = -1; return false; } public SurveyResult Survey(int structure) => new SurveyResult { Structure = structure };
    }
    public sealed class StubDebris : StubSystem, IDebris
    {
        public readonly List<DebrisBody> List = new List<DebrisBody>(); int _next = 1; public float AirborneLoadValue; public IReadOnlyList<DebrisBody> Bodies => List; public int Spawn(in DebrisBody body, int causeEvent) { var b = body; b.Id = _next++; b.CauseEvent = causeEvent; List.Add(b); return b.Id; }
        public bool TryGet(int id, out DebrisBody body) { int i = List.FindIndex(b => b.Id == id); body = i >= 0 ? List[i] : default; return i >= 0; } public void Remove(int id) => List.RemoveAll(b => b.Id == id); public float AirborneLoad(in Vec3 position, float radius) => AirborneLoadValue; public int QueryResting(Vec2 center, float radius, List<int> ids) { ids.Clear(); return 0; }
    }
    public sealed class StubPower : StubSystem, IPower
    {
        public bool Energized = true; public IReadOnlyList<PowerNodeState> Nodes { get; } = Array.Empty<PowerNodeState>(); public IReadOnlyList<PowerSpanState> Spans { get; } = Array.Empty<PowerSpanState>(); public IReadOnlyList<FeederState> Feeders { get; } = Array.Empty<FeederState>();
        public bool IsEnergized(EntityRef consumer) => Energized; public void HitSpan(int span, float energy, in Vec3 point, EntityRef source, int causeEvent) { } public void DamagePole(int node, float momentRatio, float heading, EntityRef source, CauseKind cause, int causeEvent) { } public Vec3 WirePoint(int span, float t, int wire) => Vec3.Zero; public void RequestRepair(int feeder, double completeAt) { }
    }
    public sealed class StubLightning : StubSystem, ILightning
    {
        public readonly List<LightningFlash> List = new List<LightningFlash>(); public IReadOnlyList<LightningFlash> Flashes => List; public void BuildChannel(in LightningFlash flash, List<ChannelSegment> segments) => segments.Clear(); public float Brightness(in LightningFlash flash, double time) => 0; public int Trigger(in Vec3 groundPoint, float peakCurrentKa, uint seed) => -1; public void ThunderDelay(in LightningFlash flash, in Vec3 listener, out float first, out float last, out float loudness) { first = last = loudness = 0; }
    }
    public sealed class StubFire : StubSystem, IFire
    {
        public struct Try { public EntityRef Target; public Vec3 Position; public float Energy; public int Cause; } public readonly List<Try> Tries = new List<Try>(); public IgnitionOutcome Outcome = IgnitionOutcome.None; public IReadOnlyList<FireNode> Nodes { get; } = Array.Empty<FireNode>(); public IReadOnlyList<EmberState> Embers { get; } = Array.Empty<EmberState>();
        public IgnitionOutcome TryIgnite(EntityRef target, in Vec3 position, float energyScore, CauseKind cause, EntityRef source, int causeEvent) { Tries.Add(new Try { Target = target, Position = position, Energy = energyScore, Cause = causeEvent }); return Outcome; }
        public void ApplyWater(in Vec3 position, float radius, float litres, EntityRef by) { } public float SmokeDensity(in Vec3 position) => 0; public float TotalHeatRelease => 0; public bool AnyActive => false;
    }
    public sealed class StubRadar : StubSystem, IRadar { public IReadOnlyList<RadarSiteDef> Sites { get; } = Array.Empty<RadarSiteDef>(); public IReadOnlyList<RadarScan> Scans(int siteId) => Array.Empty<RadarScan>(); public RadarScan Latest(int siteId, float tilt) => null; public float BeamHeight(int siteId, float tilt, float range) => 0; public bool SiteOnline(int siteId) => true; }
    public sealed class StubInstruments : StubSystem, IInstruments
    {
        public IReadOnlyList<ProbeState> Probes { get; set; } = Array.Empty<ProbeState>(); public IReadOnlyList<StationState> Stations { get; } = Array.Empty<StationState>(); public IReadOnlyList<TowerCameraState> Cameras { get; } = Array.Empty<TowerCameraState>();
        public bool CanPlace(int probe, in Vec3 position, out string reason) { reason = null; return true; } public bool Place(int probe, in Vec3 position, float heading, EntityRef by) => true; public bool PickUp(int probe, EntityRef by) => true; public bool Stow(int probe, int vehicle, int slot) => true; public InstrumentSample ReadHandheld(in Vec3 position) => default; public float SignalAt(in Vec3 from, in Vec3 to) => 1;
    }
    public sealed class StubPhotos : StubSystem, IPhotos { public IReadOnlyList<PhotoRecord> Photos { get; } = Array.Empty<PhotoRecord>(); public PhotoRecord Take(in Pose3 camera, float aspect, in PhotoSettings settings, EntityRef by) => new PhotoRecord(); public PhotoRecord Evaluate(in Pose3 camera, float aspect, in PhotoSettings settings) => new PhotoRecord(); public float MeterScene(in Pose3 camera) => 10; }
    public sealed class StubComms : StubSystem, IComms
    {
        public readonly List<RadioMessage> List = new List<RadioMessage>(); public readonly List<SpotterReport> ReportList = new List<SpotterReport>(); public bool Warned; public IReadOnlyList<RadioMessage> Messages => List; public IReadOnlyList<WarningArea> Warnings { get; } = Array.Empty<WarningArea>(); public IReadOnlyList<SpotterReport> Reports => ReportList; public IReadOnlyList<bool> SirensActive { get; } = Array.Empty<bool>();
        public int Submit(SpotterReport report) { ReportList.Add(report); return ReportList.Count; } public bool IsWarned(Vec2 position, WarningKind atLeast) => Warned; public void Broadcast(RadioChannel channel, string speaker, string text, int priority, int sourceEvent, string voiceKey = null) => List.Add(new RadioMessage { Channel = channel, Speaker = speaker, Text = text, Priority = priority, SourceEvent = sourceEvent, VoiceKey = voiceKey }); public float RelaySignal(in Vec3 position) => 1;
    }
    public sealed class StubResidents : StubSystem, IResidents { public IReadOnlyList<ResidentState> All { get; } = Array.Empty<ResidentState>(); public int ShelteredCount => 0; public int AlertedCount => 0; }
    public sealed class StubMission : StubSystem, IMission { public MissionPhase Phase { get; set; } public IReadOnlyList<ObjectiveState> Objectives { get; } = Array.Empty<ObjectiveState>(); public IReadOnlyList<DecisionOption> Decisions { get; } = Array.Empty<DecisionOption>(); public string DecisionMade => null; public ChaseResult Result { get; } = new ChaseResult(); public string Guidance => ""; }
    public sealed class StubRecorder : StubSystem, IRecorder { public IReadOnlyList<RoutePoint> Route { get; } = Array.Empty<RoutePoint>(); public IReadOnlyList<PlayerCommand> Commands { get; } = Array.Empty<PlayerCommand>(); public IReadOnlyList<ReviewBookmark> Bookmarks { get; } = Array.Empty<ReviewBookmark>(); public void AddBookmark(string title, int eventId, in Vec3 position, float heading, int vortexId) { } public void Explain(int eventId, List<string> lines) => lines.Clear(); public void EventsFor(EntityRef subject, List<SimEvent> events) => events.Clear(); }
}
