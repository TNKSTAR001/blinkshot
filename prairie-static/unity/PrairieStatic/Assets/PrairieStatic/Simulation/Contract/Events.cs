using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public enum EntityKind : byte
    {
        None = 0, World, Player, Vehicle, Structure, StructureComponent, StructureConnection, Debris, GroundCell, Tree, Pole,
        PowerSpan, PowerNode, Feeder, Fire, Lightning, StormCell, Vortex, RadarSite, Probe, WeatherStation, TowerCamera,
        PlayerCamera, Resident, Road, Bridge, River, Warning, Photo, Report, RadioMessage, Objective, Fence, Prop, Crew
    }

    /// <summary>Stable reference to anything in the world. Sub addresses a part: component, connection, wheel, panel.</summary>
    [Serializable]
    public struct EntityRef : IEquatable<EntityRef>
    {
        public EntityKind Kind; public int Id; public int Sub;
        public EntityRef(EntityKind kind, int id, int sub = -1) { Kind = kind; Id = id; Sub = sub; }
        public static readonly EntityRef None = new EntityRef(EntityKind.None, 0);
        public bool IsNone => Kind == EntityKind.None;
        public bool Equals(EntityRef o) => Kind == o.Kind && Id == o.Id && Sub == o.Sub;
        public override bool Equals(object o) => o is EntityRef e && Equals(e);
        public override int GetHashCode() => ((int)Kind * 397 ^ Id) * 397 ^ Sub;
        public override string ToString() => Sub >= 0 ? $"{Kind}:{Id}/{Sub}" : $"{Kind}:{Id}";
    }

    /// <summary>
    /// Everything worth remembering. Values are stable: saves and replays store them. Add at the end of a block.
    /// Value0..2 meanings are listed per type; views, audio, scoring and Chase Review all read from this log.
    /// </summary>
    public enum SimEventType : ushort
    {
        None = 0,
        // --- storm (Subject = StormCell or Vortex)
        StormPhaseChanged = 100,      // Value0 = new StormPhase
        MesocycloneTightened = 101,   // Value0 = Vmax m/s
        WallCloudFormed = 102,
        RotationCollapsed = 103,      // tightened, then weakened with no tornado
        TornadoTouchdown = 104,       // damaging wind first reaches the surface. Value0 = near-surface Vmax
        TornadoLifted = 105,          // surface circulation ended. Value0 = path length m
        VortexFormed = 106,           // Value0 = VortexKind
        VortexDissipated = 107,       // Value0 = VortexKind
        CondensationGapOpened = 108,  // surface circulation persists under a visible gap
        CondensationGapClosed = 109,
        RapidIntensification = 110,   // Value0 = dVmax over 30 s
        GustFrontArrived = 111,       // Position = where; Value0 = gust m/s
        DownburstStarted = 112,
        // --- lightning (Subject = Lightning)
        LightningFlash = 200,         // Value0 = peak current kA, Value1 = FlashKind
        IgnitionEvaluated = 201,      // Subject = what was struck. Value0 = energy score, Value1 = fuel moisture, Value2 = IgnitionOutcome
        // --- structures (Subject = StructureComponent or StructureConnection)
        ConnectionFailed = 300,       // Value0 = demand/capacity at failure, Value1 = local wind m/s, Value2 = internal pressure Pa
        ComponentDetached = 301,      // Value0 = local wind m/s
        ComponentDamaged = 302,       // Value0 = damage 0..1, Value1 = impact energy J when Cause is DebrisImpact
        EnvelopeBreached = 303,       // an opening formed. Value0 = opening area m2
        InternalPressureJump = 304,   // Value0 = change in Pa
        SectionCollapsed = 305,       // unsupported components released. Value0 = component count
        // --- debris (Subject = Debris)
        DebrisLofted = 400,           // Source = where it came from. Value0 = mass kg
        DebrisImpact = 401,           // Source = target. Value0 = energy J, Value1 = speed m/s
        DebrisSettled = 402,
        // --- landscape
        CropDamaged = 450,            // aggregated per parcel. Value0 = m2 lodged, Value1 = m2 scoured
        TreeDamaged = 451,            // Value0 = TreeDamage
        PoleFailed = 452,             // Value0 = moment demand/capacity
        FenceDowned = 453,
        // --- power (Subject = PowerSpan, PowerNode or Feeder)
        ConductorFailed = 500,        // Source = what broke it
        ElectricalArc = 501,          // Value0 = energy J
        BreakerTripped = 502,
        FeederDeenergized = 503,
        FeederRestored = 504,
        ConsumerLostPower = 505,
        ConsumerPowerRestored = 506,
        BackupPowerStarted = 507,
        CameraFeedLost = 508,         // Subject = TowerCamera
        CameraFeedRestored = 509,
        // --- fire (Subject = Fire, GroundCell or StructureComponent)
        FireIgnited = 600, FireSmoldering = 601, FireSpread = 602, FireExtinguished = 603, FireBurnedOut = 604, MemberWeakened = 605, FireRekindled = 606,
        // --- vehicles (Subject = Vehicle, Sub = part or wheel)
        VehicleCollision = 700,       // Value0 = energy J, Value1 = closing speed
        VehicleRollover = 701, VehicleAirborne = 702, VehicleLanded = 703,
        VehiclePartDamaged = 704,     // Sub = VehiclePart, Value0 = damage 0..1
        VehicleGlassBroken = 705, TireFailed = 706, EngineStopped = 707,
        VehicleHydroplaned = 708, VehicleStuck = 709, VehicleRecovered = 710, VehicleWheelLifted = 711,
        // --- player
        PlayerEnteredVehicle = 800, PlayerExitedVehicle = 801, PlayerInjured = 802, PlayerKnockedDown = 803, PlayerRecovered = 804, OutfitChanged = 805,
        // --- instruments (Subject = Probe, WeatherStation, RadarSite)
        ProbeCarried = 900, ProbeDeployed = 901, ProbeRetrieved = 902,
        ProbePressureFall = 903,      // Value0 = fall Pa, Value1 = over seconds
        ProbePeakGust = 904,          // new record for this deployment. Value0 = m/s
        ProbeSignalLost = 905, ProbeSignalRestored = 906, SensorFailed = 907, ProbeDisplaced = 908, RadarScanCompleted = 909, RotationMarker = 910, DebrisSignature = 911,
        // --- photography and reports
        PhotoTaken = 950,             // Subject = Photo. Value0 = score
        ReportSubmitted = 951, ReportVerified = 952, ReportRejected = 953,
        // --- communications
        RadioBroadcast = 1000, WarningIssued = 1001, WarningUpdated = 1002, WarningExpired = 1003, SirenStarted = 1004, SirenStopped = 1005,
        // --- residents
        ResidentAlerted = 1100, ResidentSheltered = 1101, ResidentInjured = 1102, ResidentRescued = 1103, ResidentEvacuated = 1104,
        // --- roads and water
        RoadClosed = 1200, RoadReopened = 1201, BridgeClosed = 1202, BridgeReopened = 1203, CrossingFlooded = 1204, CrossingCleared = 1205,
        // --- mission
        ObjectiveStarted = 1300, ObjectiveCompleted = 1301, ObjectiveFailed = 1302, DecisionMade = 1303, ChaseCompleted = 1304, PayoutCredited = 1305
    }

    /// <summary>Dominant physical reason for an event. Combined with CauseId this gives a walkable chain.</summary>
    public enum CauseKind : byte
    {
        None = 0, Wind, InternalPressure, DebrisImpact, Hail, LightningStrike, Fire, Water, Collision, LoadRedistribution,
        LossOfSupport, ElectricalFault, Human, SensorLimit, Schedule
    }

    [Serializable]
    public struct SimEvent
    {
        /// <summary>1-based, assigned by the log, strictly increasing.</summary>
        public int Id;
        public int Tick; public double Time;
        public SimEventType Type; public CauseKind Cause;
        /// <summary>What it happened to.</summary>
        public EntityRef Subject;
        /// <summary>What did it: the vortex, the debris body, the strike, the failed neighbour. For wind this is Vortex (tornadic) or StormCell (straight-line).</summary>
        public EntityRef Source;
        /// <summary>Id of the earlier event that led to this one, 0 when it is a root.</summary>
        public int CauseId;
        public Vec3 Position; public float Value0, Value1, Value2;
        /// <summary>Optional short literal for logs and review; never parsed.</summary>
        public string Note;
        public override string ToString() => FormattableString.Invariant($"#{Id} t={Time:0.00} {Type} {Subject} <- {Cause}/{Source} (cause #{CauseId}) v=({Value0:0.##},{Value1:0.##},{Value2:0.##}) {Note}");
    }

    public interface IEventLog
    {
        int Count { get; }
        SimEvent this[int index] { get; }
        /// <summary>Fills Id, Tick and Time and appends. Returns the new id.</summary>
        int Add(SimEvent e);
        bool TryGet(int id, out SimEvent e);
        /// <summary>Root-first chain ending at the given event.</summary>
        void GetChain(int id, List<SimEvent> rootFirst);
    }

    /// <summary>The one event log. Append only.</summary>
    public sealed class EventLog : IEventLog
    {
        readonly List<SimEvent> _events = new List<SimEvent>(4096);
        public int CurrentTick; public double CurrentTime;
        public int Count => _events.Count;
        public SimEvent this[int index] => _events[index];
        public int Add(SimEvent e) { e.Id = _events.Count + 1; e.Tick = CurrentTick; e.Time = CurrentTime; _events.Add(e); return e.Id; }
        public bool TryGet(int id, out SimEvent e) { if (id > 0 && id <= _events.Count) { e = _events[id - 1]; return true; } e = default; return false; }
        public void GetChain(int id, List<SimEvent> rootFirst)
        {
            rootFirst.Clear(); int guard = 0;
            while (TryGet(id, out SimEvent e) && guard++ < 256) { rootFirst.Add(e); if (e.CauseId >= id) break; id = e.CauseId; }
            rootFirst.Reverse();
        }
        /// <summary>Restores a saved log verbatim. Ids must already be 1..n in order.</summary>
        public void Restore(IEnumerable<SimEvent> events) { _events.Clear(); _events.AddRange(events); }
    }
}
