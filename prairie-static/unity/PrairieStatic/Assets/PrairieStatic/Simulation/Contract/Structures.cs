using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public enum MaterialKind : byte
    {
        Softwood, Hardwood, Plywood, Osb, PlankBoard, Drywall, Brick, Concrete, ReinforcedConcrete, CorrugatedSteel, StructuralSteel, Glass,
        AsphaltShingle, StandingSeam, VinylSiding, ClapboardSiding, FiberCement, Insulation, Rubber, Plastic, Tin, Soil, Vegetation, Fabric, Copper, Aluminium
    }

    public enum ComponentKind : byte
    {
        Foundation, SillPlate, FloorDeck, FloorJoists, WallFrame, WallSheathing, Siding, Window, Door, GarageDoor, Truss, RoofDeck, RoofCover, Fascia, Gable,
        Chimney, PorchPost, PorchRoof, Post, Girt, Purlin, MetalWallPanel, MetalRoofPanel, SlidingDoor, SiloShell, HeadHouse, Catwalk, ConveyorLeg, Spout,
        BridgeTrussMember, BridgeDeckPanel, BridgeRail, Pier, Mast, Antenna, InteriorWall, Ceiling, Stairs, Furnishing, Brace, Beam, Awning, SignPanel, Tank
    }

    public enum ComponentStatus : byte { Attached, Loosened, Detached, Collapsed, Destroyed, Burned }

    /// <summary>One physical piece of a building. Local frame of the structure: origin at grade, centre of footprint, +Z = front, +Y up.</summary>
    [Serializable]
    public sealed class ComponentDef
    {
        public int Id; public string Name; public ComponentKind Kind; public MaterialKind Material;
        /// <summary>Box centre and orientation in structure space; local +Z is the outward face for panels, +X width, +Y height.</summary>
        public Pose3 Local; public Vec3 HalfExtents; public float Mass;
        /// <summary>Wind-exposed area m2 (0 for hidden members) and pressure-coefficient zone.</summary>
        public float ExposedArea; public CpZone Zone;
        /// <summary>Interior volume behind the panel (index into Rooms), -1 when it does not close a room.</summary>
        public int Room = -1;
        /// <summary>Opening area created if it goes, m2. Leakage area while intact, m2.</summary>
        public float OpeningArea, LeakArea;
        /// <summary>Impact energy that breaches it, J, and the largest hail it shrugs off, mm.</summary>
        public float BreachEnergy, HailResistance;
        /// <summary>Combustible load, MJ, and whether rain can reach it while everything above is intact.</summary>
        public float FuelLoad; public bool Sheltered;
        /// <summary>Gravity load path: components this one rests on. When all are lost it falls.</summary>
        public int[] SupportedBy = Array.Empty<int>(); public int MinSupports = 1;
        /// <summary>Mesh builder hints, e.g. "lap-siding", "window-double-hung", "truss-fink".</summary>
        public string Style; public int DamageIndicator;
    }

    /// <summary>Pressure-coefficient zones: walls by windward/side/leeward are resolved from the wind; corners, edges and ridges carry higher suction.</summary>
    public enum CpZone : byte { None, WallField, WallCorner, RoofField, RoofEdge, RoofCorner, RoofRidge, Overhang, Canopy, OpenFrame, Cylinder, Interior }

    public enum ConnectionKind : byte
    {
        CommonNail, RingShankNail, ToeNail, HurricaneClip, AnchorBolt, CutNail, Screw, Bolt, Weld, Rivet, HingeLatch, GarageTrack, GlazingFrame, Staple, Mortar, Gravity, PostEmbed, Strap, Pin, Cable
    }

    /// <summary>Joint between two components. B = -1 means the ground.</summary>
    [Serializable]
    public sealed class ConnectionDef
    {
        public int Id, A, B; public ConnectionKind Kind; public Vec3 LocalPosition;
        /// <summary>Median capacity: pull-out along the joint axis and shear across it, N; coefficient of variation.</summary>
        public float Tension, Shear, Variability; public Vec3 Axis;
        /// <summary>Exponent for damage under repeated near-capacity gusts; larger = more brittle.</summary>
        public float FatigueExponent;
    }
    [Serializable] public sealed class RoomDef { public int Id; public string Name; public float Volume; public Vec3 Center, HalfExtents; public float LeakArea; public bool Attic, Basement; }

    [Serializable]
    public sealed class StructureArchetype
    {
        public string Id, DisplayName, Construction; public int YearBuilt;
        public ComponentDef[] Components; public ConnectionDef[] Connections; public RoomDef[] Rooms = Array.Empty<RoomDef>();
        public Vec3 HalfExtents; public Vec2 Footprint; public float EaveHeight, RidgeHeight;
        /// <summary>Survey family: 1/2-family residence, farm outbuilding, metal building, service building, free-standing tower, bridge.</summary>
        public string SurveyFamily;
        public Vec3 EntryLocal; public Vec3 ShelterLocal; public bool HasBasement;
    }

    [Serializable]
    public struct ComponentState
    {
        public ComponentStatus Status; public float Damage; 
        /// <summary>Displacement from the built position in structure space while still attached (sag, racking).</summary>
        public Pose3 Offset;
        /// <summary>Latest demand/capacity over its weakest live connection and the wind that made it, m/s.</summary>
        public float Demand, LocalWind; public Vec3 LastForce;
        public float Heat, Char, Wetness; public int DebrisId; public int LastEvent; public CauseKind Cause;
    }
    [Serializable] public struct ConnectionState { public float Integrity; public float Demand, PeakDemand; public bool Failed; public float CapacityScale; public int FailEvent; }
    [Serializable] public struct RoomState { public float Pressure; public float OpeningWindward, OpeningLeeward; public float Smoke, Temperature; public bool Breached; }

    [Serializable]
    public sealed class StructureInstance
    {
        public int Id; public StructureArchetype Archetype; public StructurePlacement Placement; public Pose3 Pose;
        public ComponentState[] Components; public ConnectionState[] Connections; public RoomState[] Rooms;
        public int[] Colliders; public int RemainingComponents; public bool Powered; public bool AnyDamage; public int Version;
        /// <summary>Peak 3 s gust at eave height seen so far and which circulation made it.</summary>
        public float PeakGust; public int PeakGustVortex; public double PeakGustTime;
    }

    public interface IStructures : ISimSystem
    {
        IReadOnlyList<StructureInstance> All { get; }
        StructureInstance Get(int id);
        int Spawn(StructurePlacement placement);
        StructureArchetype GetArchetype(string id);
        void ApplyImpact(int structure, int component, in Vec3 point, in Vec3 impulse, float energy, EntityRef source, int causeEvent);
        /// <summary>Heat dose from fire, 0..1 per call scaled by the caller; weakens members and records char.</summary>
        void ApplyHeat(int structure, int component, float heat, float charAmount, int causeEvent);
        /// <summary>Force a door or window open or closed (player, resident).</summary>
        void SetOpening(int structure, int component, bool open, EntityRef by);
        /// <summary>Reduces a connection for experiments and prior damage: 0 removes it, 1 is as built.</summary>
        void SetConnectionScale(int structure, int connection, float scale);
        bool IsSheltered(in Vec3 worldPoint, out int structure, out int room);
        /// <summary>Damage assessment from what is actually broken, excluding other causes.</summary>
        SurveyResult Survey(int structure);
    }

    // ---------------------------------------------------------------- survey

    public enum EfRating : sbyte { Unknown = -1, EF0 = 0, EF1, EF2, EF3, EF4, EF5 }
    [Serializable]
    public struct DamageEvidence
    {
        public int Structure, Component; public string Indicator; public int Degree; public string Description;
        /// <summary>Lower bound, expected and upper bound wind for this degree of damage, m/s, already adjusted for construction quality.</summary>
        public float WindLow, WindExpected, WindHigh; public CauseKind Cause; public int CauseVortex; public bool Reliable; public string ExclusionReason; public int EventId;
    }
    [Serializable]
    public sealed class SurveyResult
    {
        public int Structure; public string Quality; public List<DamageEvidence> Evidence = new List<DamageEvidence>();
        /// <summary>Unknown is reported as EFU.</summary>
        public EfRating Rating = EfRating.Unknown; public float EstimatedWind; public float Confidence; public string Summary;
    }
}
