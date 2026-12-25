using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    // ---------------------------------------------------------------- player

    public enum PlayerMode : byte { OnFoot, Driving, Passenger, Down }
    public enum HeldItem : byte { None, Camera, Probe, Anemometer }
    public enum PlayerAction : byte
    {
        None = 0, Interact, EnterVehicle, ExitVehicle, TakeProbe, PlaceProbe, RetrieveProbe, StowProbe, RaiseCamera, LowerCamera, TakePhoto, ToggleAnemometer,
        SubmitReport, RequestRecovery, ChangeOutfit, ToggleDoor, SwitchSeat, AcknowledgeRadio, EndChase, SelectDecision
    }

    [Serializable]
    public struct SpotterReport
    {
        public int Id; public double Time; public Vec3 From; public ReportKind Kind; public float BearingDeg, Distance; public float HailSize, WindSpeed; public FunnelShape Shape; public float Confidence; public bool Verified; public float Credit; public int EventId; public string Channel;
    }
    public enum ReportKind : byte { None, WallCloud, Funnel, Tornado, Hail, Wind, Damage, Flooding, Fire, PowerLine, BridgeStatus }
    public enum FunnelShape : byte { Unknown, Cone, Rope, Stovepipe, Wedge, MultipleVortex, DustOnly }

    /// <summary>Everything a player decided this tick. Recorded; replaying the commands with the seed reproduces the session.</summary>
    [Serializable]
    public struct PlayerCommand
    {
        /// <summary>-1..1 strafe and forward in the view frame.</summary>
        public Vec2 Move; public float ViewYaw, ViewPitch; public bool Sprint, Crouch, Brace;
        public VehicleControls Drive; public PlayerAction Action; public int ActionArg; public PhotoSettings Photo; public float PhotoAspect; public SpotterReport Report;
    }

    public enum BodyBuild : byte { Slim, Average, Athletic, Heavy }
    [Serializable]
    public struct AppearanceState { public string CharacterId; public string OutfitId; public float Wetness, Mud, Fatigue; }

    [Serializable]
    public sealed class PlayerState
    {
        public PlayerMode Mode; public Vec3 Position, PreviousPosition; public Vec3 Velocity; public float BodyYaw, ViewYaw, ViewPitch; public float EyeHeight = 1.66f;
        public bool Grounded, Crouching, Bracing, Sprinting, Sheltered; public int Vehicle = -1, Seat = -1; public HeldItem Held; public int HeldProbe = -1;
        public float Health = 1f, Stamina = 1f; public AppearanceState Appearance; public Vec3 LocalWind; public float WindLoad; public SurfaceType Ground;
        /// <summary>What the context button would do now, with a short label key.</summary>
        public PlayerAction Prompt; public string PromptText; public EntityRef PromptTarget;
        public bool Injured => Health < 0.99f; public double DownUntil; public PhotoSettings Photo = PhotoSettings.Default;
        /// <summary>Progress 0..1 of a timed action such as entering a cab or arming a probe.</summary>
        public PlayerAction Busy; public float BusyProgress, BusyDuration;
    }
    public interface IPlayer : ISimSystem
    {
        PlayerState State { get; }
        Vec3 EyePosition { get; }
        void Teleport(in Vec3 position, float yaw);
        void SetAppearance(string characterId, string outfitId);
    }

    // ---------------------------------------------------------------- communications

    public enum RadioChannel : byte { WeatherRadio, CoOpNet, CountyDispatch, ChaserNet }
    [Serializable] public sealed class RadioMessage { public int Id; public double Time; public RadioChannel Channel; public string Speaker, Text; public int Priority; public bool Tone; public float Duration; public int SourceEvent; public string VoiceKey; }
    public enum WarningKind : byte { Watch, SevereStorm, Tornado, TornadoConfirmed, FlashFlood }
    [Serializable] public sealed class WarningArea { public int Id; public WarningKind Kind; public double Issued, Expires; public Vec2[] Polygon; public string Headline, Text; public int BasedOnReport = -1; public int EventId; public bool Active; public int Revision; }
    public interface IComms : ISimSystem
    {
        IReadOnlyList<RadioMessage> Messages { get; }
        IReadOnlyList<WarningArea> Warnings { get; }
        IReadOnlyList<SpotterReport> Reports { get; }
        IReadOnlyList<bool> SirensActive { get; }
        int Submit(SpotterReport report);
        bool IsWarned(Vec2 position, WarningKind atLeast);
        void Broadcast(RadioChannel channel, string speaker, string text, int priority, int sourceEvent, string voiceKey = null);
        /// <summary>0..1 signal of the relay network at a position; drops when the relay loses power.</summary>
        float RelaySignal(in Vec3 position);
    }

    public enum ResidentActivity : byte { Unaware, Watching, Deciding, MovingToShelter, Sheltered, Evacuating, Trapped, Injured, Rescued }
    [Serializable] public struct ResidentState { public int Id; public ResidentActivity Activity; public Vec3 Position; public float Heading; public double AlertedAt, ShelteredAt; public int AlertEvent; public float Injury; public int Structure, Room; }
    public interface IResidents : ISimSystem { IReadOnlyList<ResidentState> All { get; } int ShelteredCount { get; } int AlertedCount { get; } }

    // ---------------------------------------------------------------- mission

    public enum MissionPhase : byte { Briefing, Travel, Deploy, Observe, Decision, Resolve, Debrief, Complete }
    public enum ObjectiveStatus : byte { Hidden, Active, Completed, Failed, Skipped }
    [Serializable] public sealed class ObjectiveState { public string Id, Title, Detail; public ObjectiveStatus Status; public bool Optional; public Vec3 Marker; public bool HasMarker; public double StartedAt, EndedAt; public float Reward; }
    [Serializable] public sealed class DecisionOption { public string Id, Title, Detail; public bool Available; public string UnavailableReason; }
    [Serializable] public struct PayoutLine { public string Label; public float Amount; public string Reason; public int EventId; }
    [Serializable]
    public sealed class ChaseResult
    {
        public string ScenarioId; public ulong Seed; public double Duration; public string DecisionId, Outcome; public float Total; public List<PayoutLine> Lines = new List<PayoutLine>(); public float ReputationGain;
        public float PeakGust, MinPressure, ClosestApproach, DistanceDriven; public int PhotoCount; public float BestPhoto; public int ReportsVerified; public float WarningLeadTime; public int ResidentsSheltered; public EfRating SurveyRating = EfRating.Unknown; public bool Assisted, Aborted; public string Id;
    }
    public interface IMission : ISimSystem
    {
        MissionPhase Phase { get; }
        IReadOnlyList<ObjectiveState> Objectives { get; }
        IReadOnlyList<DecisionOption> Decisions { get; }
        string DecisionMade { get; }
        ChaseResult Result { get; }
        /// <summary>One short line telling the player what matters now.</summary>
        string Guidance { get; }
    }

    // ---------------------------------------------------------------- recorder and review

    [Serializable] public struct RoutePoint { public double Time; public Vec3 Position; public float Heading, Speed; public PlayerMode Mode; }
    [Serializable] public struct ReviewBookmark { public double Time; public string Title; public int EventId; public Vec3 Position; public float Heading; public int VortexId; }
    /// <summary>Data for Chase Review. Known = what the player had at the time; Recorded = what the simulation did.</summary>
    public interface IRecorder : ISimSystem
    {
        IReadOnlyList<RoutePoint> Route { get; }
        IReadOnlyList<PlayerCommand> Commands { get; }
        IReadOnlyList<ReviewBookmark> Bookmarks { get; }
        void AddBookmark(string title, int eventId, in Vec3 position, float heading, int vortexId);
        /// <summary>Human-readable explanation of an event, root cause first.</summary>
        void Explain(int eventId, List<string> lines);
        /// <summary>Events for one entity in time order, e.g. a tapped house.</summary>
        void EventsFor(EntityRef subject, List<SimEvent> events);
    }
}
