using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Working state of one vortex. Horizontal positions are doubles: at 60 ticks per second a float a few kilometres from the
    /// origin rounds each step by a noticeable fraction, which would show up as noise in the motion of the foot. Everything here
    /// is saved through Sync; anything a view or the wind query needs is written to Frame once per tick.
    /// </summary>
    internal sealed class VortexBody
    {
        public const int WanderBands = 5, SteerLevels = 4, SpeedMemory = 31;
        /// <summary>Slow scalar drifts, one use each.</summary>
        public const int Waver = 0, OrbitPace = 1, OrbitReach = 2, Drag = 3, Moisture = 4, Bend = 5, Breadth = 6, Hover = 7, SlowCount = 8;

        // ---- identity
        public int Id, ParentId, CellId, HistoryIndex = -1, TrackIndex = -1; public uint Seed; public VortexKind Kind; public VortexStage Stage; public int Spin = 1, Nodes; public double BornAt; public float Age;
        /// <summary>Fed by a storm cell. Otherwise it runs on its own request and lifetime.</summary>
        public bool Natural;
        public readonly SimRandom Rng = new SimRandom(0, 0);

        // ---- traits drawn once at birth
        /// <summary>Tangential speed (m/s) and core radius (m) this circulation settles at while fully fed.</summary>
        public float PeakSpeed, PeakCore;
        /// <summary>Exponential growth rate while stretching wins, 1/s, and time constants for losing speed and circulation, s.</summary>
        public float GrowRate, SpeedDecay, CirculationDecay;
        public float SwirlTrait, DecayTrait, FlareTrait, BendTrait, DrynessTrait, PatchTrait, OrbitTrait, WanderTrait, WaverDepth;
        /// <summary>Age at which its supply ends for reasons of its own (rain-cooled air closing round it), s.</summary>
        public float FeedUntil;
        /// <summary>Its storm has occluded while this vortex was attached. Once the storm forms a new centre this vortex is on its own.</summary>
        public bool SawOcclusion;
        /// <summary>The surface circulation lets go before the funnel does, rather than after it.</summary>
        public bool LiftsAtEnd;
        /// <summary>Lowest height an elevated funnel's wind reaches, m. 0 for vortices rooted at the ground.</summary>
        public float FloorHeight;
        /// <summary>Lifetime asked for by a request, 0 when fed by a storm.</summary>
        public float Lifetime;
        /// <summary>Position and motion of the point a requested vortex belongs to.</summary>
        public double HomeX, HomeZ; public float HomeVX, HomeVZ, HomeTurn;
        /// <summary>Height a requested vortex reaches (its cloud base), m. 0 for vortices that read theirs from a storm.</summary>
        public float HomeBase;

        // ---- circulation
        public float Speed, Circulation, Core, Swirl, Decay, Flare, Bottom, BottomRate, Reach, Feed, Coupling = 1f, CouplingHigh = 1f, Loose, Trend, PeakReached, MatureCore, Dryness, DrynessTarget;
        public float Inflow, InflowDepth, Hollow, CoreDown, UpdraftScale, Updraft, Outer, SurfaceSpeed, Contact, DamageRadius, Path, RainWrap;

        // ---- where it is held
        public double LowX, LowZ, HighX, HighZ; public float LowVX, LowVZ, HighVX, HighVZ, TopHeight, TopRate, Ground, GroundRate, OrbitPhase, OrbitRadius, HelixPhase;
        public readonly VortexDrift[] Wander = new VortexDrift[WanderBands * 2]; public readonly VortexDrift[] Slow = new VortexDrift[SlowCount];
        public readonly float[] SteerX = new float[SteerLevels], SteerZ = new float[SteerLevels]; public bool Steered;

        // ---- nodes
        public readonly double[] X = new double[VortexFrame.MaxNodes], Z = new double[VortexFrame.MaxNodes], Twist = new double[VortexFrame.MaxNodes];
        public readonly float[] Y = new float[VortexFrame.MaxNodes], VX = new float[VortexFrame.MaxNodes], VY = new float[VortexFrame.MaxNodes], VZ = new float[VortexFrame.MaxNodes];
        public readonly float[] NodeCore = new float[VortexFrame.MaxNodes], NodeSpeed = new float[VortexFrame.MaxNodes], CondRadius = new float[VortexFrame.MaxNodes], CondOpacity = new float[VortexFrame.MaxNodes], Water = new float[VortexFrame.MaxNodes];
        /// <summary>Subvortices: angle of each node round the parent, rad. Tubes: height above ground, m.</summary>
        public readonly float[] Aux = new float[VortexFrame.MaxNodes];
        /// <summary>Pressure drop that would condense cloud at each node, Pa. Worked out every tick; subvortices read their parent's.</summary>
        public readonly float[] Need = new float[VortexFrame.MaxNodes];
        /// <summary>Tubes: smoothed air velocity at each node, m/s.</summary>
        public readonly float[] FlowX = new float[VortexFrame.MaxNodes], FlowY = new float[VortexFrame.MaxNodes], FlowZ = new float[VortexFrame.MaxNodes];

        // ---- riders on a parent (subvortices and satellites)
        /// <summary>Orbit angle (mathematical, from east toward north) and distance as a fraction of the parent's core for subvortices, metres for satellites.</summary>
        public float Bearing, BearingRate, Distance, DistanceRate, PaceTrait, TwistTrait, StrengthTrait, CoreTrait;
        /// <summary>Subvortices: distance they tend toward, core radii. Satellites: mean radial speed, m/s. Tubes: how fast they rise by themselves, m/s.</summary>
        public float DriftTrait;
        /// <summary>Taken up by a stronger neighbour, whose id is Into. Merges counts how many this one has taken up.</summary>
        public bool Absorbed; public int Merges, Into;

        // ---- tubes
        /// <summary>Length at which tension vanishes, and length at birth, m.</summary>
        public float RestLength, BirthLength;

        // ---- ground and lofted material
        public float RoughInverse = 20f, FrictionNorm = 1f / 5.99f, Erodibility = 0.3f, LoftThreshold = 20f, Load, CloudRadius, CloudHeight, Rubble, Redness, RubbleLoad;

        // ---- events
        /// <summary>Seconds in the present stage, and whether the end of the circulation has been reported.</summary>
        public float StageFor; public bool Ended;
        public int FormedEvent, ContactEvent, LiftedEvent; public bool Down, GapOpen; public float GapTimer, LiftTimer, SurgeReady; public int GapEvent;
        public readonly float[] SpeedLog = new float[SpeedMemory]; public int SpeedLogAt;
        public bool Finished;

        // ---- published
        /// <summary>Node arrays handed out through Live, two sets so the previous tick's snapshot stays intact for one more tick.</summary>
        public readonly VortexNode[] ViewA = new VortexNode[VortexFrame.MaxNodes], ViewB = new VortexNode[VortexFrame.MaxNodes]; public bool ViewFlip;
        public float[] Frame = new float[VortexFrame.MaxSize], Previous = new float[VortexFrame.MaxSize];
        public double FrameTime, PreviousTime; public bool HasPrevious;

        public Vec2 LowPoint => new Vec2((float)LowX, (float)LowZ); public Vec2 HighPoint => new Vec2((float)HighX, (float)HighZ);
        /// <summary>The circulation this one is part of: itself, or the parent for a subvortex.</summary>
        public int RootId => Kind == VortexKind.Subvortex ? ParentId : Id;
        /// <summary>Anything that stands upright and is rooted in its own circulation, as opposed to riders and tubes.</summary>
        public bool IsColumn => Kind != VortexKind.Subvortex && Kind != VortexKind.HorizontalTube;

        /// <summary>Independent random stream so that one vortex's life never disturbs another's.</summary>
        public void Reseed(uint seed) { Seed = seed; Rng.Reseed(seed, SimRandom.Hash64("Vortices.body")); }

        /// <summary>Returns a pooled body to its just-constructed state.</summary>
        public void Clear()
        {
            Id = ParentId = CellId = 0; HistoryIndex = TrackIndex = -1; Seed = 0; Kind = default; Stage = default; Spin = 1; Nodes = 0; BornAt = 0; Age = 0f; Natural = false;
            PeakSpeed = PeakCore = GrowRate = SpeedDecay = CirculationDecay = SwirlTrait = DecayTrait = FlareTrait = BendTrait = DrynessTrait = PatchTrait = OrbitTrait = WanderTrait = WaverDepth = FeedUntil = FloorHeight = Lifetime = 0f;
            LiftsAtEnd = false; HomeX = HomeZ = 0; HomeVX = HomeVZ = HomeTurn = HomeBase = StageFor = 0f; Ended = false;
            Speed = Circulation = Core = Swirl = Decay = Flare = Bottom = BottomRate = Reach = Feed = Loose = Trend = PeakReached = MatureCore = Dryness = DrynessTarget = 0f; Coupling = CouplingHigh = 1f; SawOcclusion = false;
            Inflow = InflowDepth = Hollow = CoreDown = UpdraftScale = Updraft = Outer = SurfaceSpeed = Contact = DamageRadius = Path = RainWrap = 0f;
            LowX = LowZ = HighX = HighZ = 0; LowVX = LowVZ = HighVX = HighVZ = TopHeight = TopRate = Ground = GroundRate = OrbitPhase = OrbitRadius = HelixPhase = 0f;
            Array.Clear(Wander, 0, Wander.Length); Array.Clear(Slow, 0, Slow.Length); Array.Clear(SteerX, 0, SteerX.Length); Array.Clear(SteerZ, 0, SteerZ.Length); Steered = false;
            Array.Clear(X, 0, X.Length); Array.Clear(Z, 0, Z.Length); Array.Clear(Twist, 0, Twist.Length); Array.Clear(Y, 0, Y.Length); Array.Clear(VX, 0, VX.Length); Array.Clear(VY, 0, VY.Length); Array.Clear(VZ, 0, VZ.Length);
            Array.Clear(NodeCore, 0, NodeCore.Length); Array.Clear(NodeSpeed, 0, NodeSpeed.Length); Array.Clear(CondRadius, 0, CondRadius.Length); Array.Clear(CondOpacity, 0, CondOpacity.Length); Array.Clear(Water, 0, Water.Length); Array.Clear(Aux, 0, Aux.Length); Array.Clear(Need, 0, Need.Length);
            Array.Clear(FlowX, 0, FlowX.Length); Array.Clear(FlowY, 0, FlowY.Length); Array.Clear(FlowZ, 0, FlowZ.Length);
            Bearing = BearingRate = Distance = DistanceRate = PaceTrait = TwistTrait = StrengthTrait = CoreTrait = DriftTrait = RestLength = BirthLength = 0f; Absorbed = false; Merges = Into = 0;
            RoughInverse = 20f; FrictionNorm = 1f / 5.99f; Erodibility = 0.3f; LoftThreshold = 20f; Load = CloudRadius = CloudHeight = Rubble = Redness = RubbleLoad = 0f;
            FormedEvent = ContactEvent = LiftedEvent = GapEvent = 0; Down = GapOpen = Finished = false; GapTimer = LiftTimer = SurgeReady = 0f; Array.Clear(SpeedLog, 0, SpeedLog.Length); SpeedLogAt = 0;
            Array.Clear(Frame, 0, Frame.Length); Array.Clear(Previous, 0, Previous.Length); FrameTime = PreviousTime = 0; HasPrevious = ViewFlip = false;
        }

        public void Sync(VortexStateIo io)
        {
            io.Sync("id", ref Id); io.Sync("parent", ref ParentId); io.Sync("cell", ref CellId); io.Sync("history", ref HistoryIndex); io.Sync("track", ref TrackIndex); io.Sync("seed", ref Seed);
            io.Sync("kind", ref Kind); io.Sync("stage", ref Stage); io.Sync("spin", ref Spin); io.Sync("nodes", ref Nodes); io.Sync("born", ref BornAt); io.Sync("age", ref Age); io.Sync("natural", ref Natural); io.Sync("rng", Rng);

            io.Sync("peakSpeed", ref PeakSpeed); io.Sync("peakCore", ref PeakCore); io.Sync("growRate", ref GrowRate); io.Sync("speedDecay", ref SpeedDecay); io.Sync("circDecay", ref CirculationDecay);
            io.Sync("swirlTrait", ref SwirlTrait); io.Sync("decayTrait", ref DecayTrait); io.Sync("flareTrait", ref FlareTrait); io.Sync("bendTrait", ref BendTrait); io.Sync("dryTrait", ref DrynessTrait); io.Sync("patchTrait", ref PatchTrait);
            io.Sync("orbitTrait", ref OrbitTrait); io.Sync("wanderTrait", ref WanderTrait); io.Sync("waverDepth", ref WaverDepth); io.Sync("feedUntil", ref FeedUntil); io.Sync("lifts", ref LiftsAtEnd); io.Sync("floor", ref FloorHeight); io.Sync("lifetime", ref Lifetime);
            io.Sync("homeX", ref HomeX); io.Sync("homeZ", ref HomeZ); io.Sync("homeVX", ref HomeVX); io.Sync("homeVZ", ref HomeVZ); io.Sync("homeTurn", ref HomeTurn); io.Sync("homeBase", ref HomeBase); io.Sync("stageFor", ref StageFor); io.Sync("ended", ref Ended);

            io.Sync("speed", ref Speed); io.Sync("circ", ref Circulation); io.Sync("core", ref Core); io.Sync("swirl", ref Swirl); io.Sync("decay", ref Decay); io.Sync("flare", ref Flare); io.Sync("bottom", ref Bottom); io.Sync("bottomRate", ref BottomRate);
            io.Sync("reach", ref Reach); io.Sync("feed", ref Feed); io.Sync("coupling", ref Coupling); io.Sync("couplingHigh", ref CouplingHigh); io.Sync("sawOcclusion", ref SawOcclusion); io.Sync("loose", ref Loose); io.Sync("trend", ref Trend); io.Sync("peakReached", ref PeakReached); io.Sync("matureCore", ref MatureCore); io.Sync("dry", ref Dryness); io.Sync("dryTarget", ref DrynessTarget);
            io.Sync("inflow", ref Inflow); io.Sync("inflowDepth", ref InflowDepth); io.Sync("hollow", ref Hollow); io.Sync("coreDown", ref CoreDown); io.Sync("upScale", ref UpdraftScale); io.Sync("updraft", ref Updraft); io.Sync("outer", ref Outer); io.Sync("surfaceSpeed", ref SurfaceSpeed);
            io.Sync("contact", ref Contact); io.Sync("damage", ref DamageRadius); io.Sync("path", ref Path); io.Sync("rainWrap", ref RainWrap);

            io.Sync("lowX", ref LowX); io.Sync("lowZ", ref LowZ); io.Sync("highX", ref HighX); io.Sync("highZ", ref HighZ); io.Sync("lowVX", ref LowVX); io.Sync("lowVZ", ref LowVZ); io.Sync("highVX", ref HighVX); io.Sync("highVZ", ref HighVZ);
            io.Sync("top", ref TopHeight); io.Sync("topRate", ref TopRate); io.Sync("ground", ref Ground); io.Sync("groundRate", ref GroundRate); io.Sync("orbitPhase", ref OrbitPhase); io.Sync("orbitRadius", ref OrbitRadius); io.Sync("helix", ref HelixPhase);
            io.Sync("wander", Wander); io.Sync("slow", Slow); io.Sync("steerX", SteerX, SteerLevels); io.Sync("steerZ", SteerZ, SteerLevels); io.Sync("steered", ref Steered);

            io.Sync("x", X, Nodes); io.Sync("z", Z, Nodes); io.Sync("twist", Twist, Nodes); io.Sync("y", Y, Nodes); io.Sync("vx", VX, Nodes); io.Sync("vy", VY, Nodes); io.Sync("vz", VZ, Nodes);
            io.Sync("nodeCore", NodeCore, Nodes); io.Sync("nodeSpeed", NodeSpeed, Nodes); io.Sync("condRadius", CondRadius, Nodes); io.Sync("condOpacity", CondOpacity, Nodes); io.Sync("water", Water, Nodes); io.Sync("aux", Aux, Nodes);
            if (Kind == VortexKind.HorizontalTube) { io.Sync("flowX", FlowX, Nodes); io.Sync("flowY", FlowY, Nodes); io.Sync("flowZ", FlowZ, Nodes); }

            io.Sync("bearing", ref Bearing); io.Sync("bearingRate", ref BearingRate); io.Sync("drift", ref DriftTrait); io.Sync("merges", ref Merges); io.Sync("into", ref Into); io.Sync("birthLength", ref BirthLength); io.Sync("distance", ref Distance); io.Sync("distanceRate", ref DistanceRate); io.Sync("pace", ref PaceTrait); io.Sync("twistTrait", ref TwistTrait); io.Sync("strength", ref StrengthTrait); io.Sync("coreTrait", ref CoreTrait); io.Sync("absorbed", ref Absorbed); io.Sync("rest", ref RestLength);
            io.Sync("roughInv", ref RoughInverse); io.Sync("frictionNorm", ref FrictionNorm); io.Sync("erodibility", ref Erodibility); io.Sync("loft", ref LoftThreshold); io.Sync("load", ref Load); io.Sync("cloudR", ref CloudRadius); io.Sync("cloudH", ref CloudHeight);
            io.Sync("rubble", ref Rubble); io.Sync("redness", ref Redness); io.Sync("rubbleLoad", ref RubbleLoad);
            io.Sync("evFormed", ref FormedEvent); io.Sync("evContact", ref ContactEvent); io.Sync("evLifted", ref LiftedEvent); io.Sync("evGap", ref GapEvent); io.Sync("down", ref Down); io.Sync("gapOpen", ref GapOpen); io.Sync("gapTimer", ref GapTimer); io.Sync("liftTimer", ref LiftTimer); io.Sync("surgeReady", ref SurgeReady);
            io.Sync("speedLog", SpeedLog, SpeedMemory); io.Sync("speedLogAt", ref SpeedLogAt); io.Sync("finished", ref Finished);

            int size = VortexFrame.Size(Nodes); io.Sync("frame", Frame, size); io.Sync("previous", Previous, size); io.Sync("frameTime", ref FrameTime); io.Sync("previousTime", ref PreviousTime); io.Sync("hasPrevious", ref HasPrevious);
        }
    }
}
