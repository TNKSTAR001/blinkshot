using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public enum SurfaceType : byte { Grass, Wheat, Stubble, Dirt, Clay, Gravel, Asphalt, Concrete, BridgeDeck, RiverBed, Water, Rock, WoodFloor, Metal, Mud }

    /// <summary>Unchanging shape of the land. Deterministic from the district definition.</summary>
    public interface ITerrain
    {
        /// <summary>Ground elevation, m, at (east, north). Roads and yards are already graded in; bridge decks are not included.</summary>
        float Height(float x, float z);
        Vec3 Normal(float x, float z);
        SurfaceType Surface(float x, float z);
        /// <summary>Aerodynamic roughness length z0, m.</summary>
        float Roughness(float x, float z);
        /// <summary>0..1 how exposed the point is: ridges above 1 is clamped, sheltered draws near 0.6.</summary>
        float Exposure(float x, float z);
    }

    /// <summary>Changing condition of the ground: rain soaks in, clay turns to mud, the river comes up.</summary>
    public interface IGround : ISimSystem
    {
        /// <summary>0 dry .. 1 saturated film on the surface. Drives grip, reflections and ignition.</summary>
        float Wetness(float x, float z);
        /// <summary>0..1 water held in the top soil; clay above about 0.55 becomes impassable for road tyres.</summary>
        float SoilMoisture(float x, float z);
        /// <summary>Standing or flowing water depth above the ground, m (puddles, river, flooded crossings).</summary>
        float WaterDepth(float x, float z);
        /// <summary>River level relative to its normal stage, m.</summary>
        float RiverStage { get; }
        /// <summary>Elevation of the river surface at a position, m.</summary>
        float RiverSurface(float x, float z);
        /// <summary>Adds water from a hose or tanker, litres, over a radius.</summary>
        void AddWater(float x, float z, float litres, float radius);
    }

    // ---------------------------------------------------------------- collision

    public enum ColliderShape : byte { Box, Cylinder, Sphere }
    [Flags]
    public enum ColliderFlags : ushort { None = 0, Solid = 1, Walkable = 2, BlocksSight = 4, BlocksWind = 8, Breakaway = 16, Loose = 32, Interactive = 64, All = 0xFFFF }

    /// <summary>Static or slow-moving collision shape. Cylinder: vertical in its local frame, HalfExtents.X = radius, .Y = half height. Sphere: .X = radius.</summary>
    [Serializable]
    public struct ColliderDef
    {
        public EntityRef Owner; public ColliderShape Shape; public Pose3 Pose; public Vec3 HalfExtents; public ColliderFlags Flags; public SurfaceType Surface;
        /// <summary>Impact energy that defeats it, J. 0 = effectively rigid.</summary>
        public float BreakEnergy;
    }
    public struct GroundHit
    {
        public float Height; public Vec3 Normal; public SurfaceType Surface; public EntityRef Owner;
        public float Wetness, WaterDepth, SoilMoisture;
    }
    public struct ContactHit { public int Collider; public EntityRef Owner; public Vec3 Point, Normal; public float Depth; public ColliderFlags Flags; public float BreakEnergy; }
    public struct RayHit { public float Distance; public Vec3 Point, Normal; public EntityRef Owner; public int Collider; public SurfaceType Surface; public bool Terrain; }

    /// <summary>Shared collision queries. Structures, poles and trees register themselves and remove shapes when parts are lost.</summary>
    public interface ICollisionWorld
    {
        int Add(in ColliderDef def);
        void Remove(int collider);
        void Move(int collider, in Pose3 pose);
        bool TryGet(int collider, out ColliderDef def);
        /// <summary>Highest standable surface at (x,z) between y + maxRise and y - maxDrop: terrain, bridge decks, floors, porches.</summary>
        bool ProbeGround(in Vec3 from, float maxRise, float maxDrop, out GroundHit hit);
        int OverlapSphere(in Vec3 center, float radius, ColliderFlags mask, ContactHit[] results);
        int OverlapBox(in Pose3 pose, in Vec3 halfExtents, ColliderFlags mask, ContactHit[] results);
        bool Raycast(in Vec3 origin, in Vec3 direction, float maxDistance, ColliderFlags mask, out RayHit hit);
        bool LineOfSight(in Vec3 a, in Vec3 b);
        /// <summary>Someone hit a registered shape hard. Owners subscribe through Impacts.</summary>
        void ReportImpact(int collider, in Vec3 point, in Vec3 impulse, float energy, EntityRef source, int causeEvent);
        /// <summary>Impacts reported since the start of the previous tick, for owners to consume.</summary>
        IReadOnlyList<ImpactReport> Impacts { get; }
    }
    public struct ImpactReport { public int Tick; public int Collider; public EntityRef Owner, Source; public Vec3 Point, Impulse; public float Energy; public int CauseEvent; }

    // ---------------------------------------------------------------- district content

    /// <summary>Everything placed in a district. Pure data; built in code by a content class so it is diffable and testable.</summary>
    [Serializable]
    public sealed class DistrictDef
    {
        public string Id, Name; public uint TerrainSeed;
        /// <summary>Playable extent and the smaller area covered by the high-resolution ground damage map.</summary>
        public Rect2 Bounds, GroundMap;
        public float BaseElevation;
        /// <summary>Sun position inputs: latitude degrees, day of year, local clock hour of solar noon.</summary>
        public float Latitude, SolarNoon; public int DayOfYear;
        public RiverDef River;
        public RoadNodeDef[] RoadNodes = Array.Empty<RoadNodeDef>();
        public RoadDef[] Roads = Array.Empty<RoadDef>();
        public BridgeDef[] Bridges = Array.Empty<BridgeDef>();
        public FieldDef[] Fields = Array.Empty<FieldDef>();
        public PadDef[] Pads = Array.Empty<PadDef>();
        public StructurePlacement[] Structures = Array.Empty<StructurePlacement>();
        public TreeDef[] Trees = Array.Empty<TreeDef>();
        public FenceDef[] Fences = Array.Empty<FenceDef>();
        public PropDef[] Props = Array.Empty<PropDef>();
        public PowerNodeDef[] PowerNodes = Array.Empty<PowerNodeDef>();
        public PowerSpanDef[] PowerSpans = Array.Empty<PowerSpanDef>();
        public FeederDef[] Feeders = Array.Empty<FeederDef>();
        public RadarSiteDef[] Radars = Array.Empty<RadarSiteDef>();
        public TowerCameraDef[] Cameras = Array.Empty<TowerCameraDef>();
        public SirenDef[] Sirens = Array.Empty<SirenDef>();
        public ResidentDef[] Residents = Array.Empty<ResidentDef>();
        public PlaceDef[] Places = Array.Empty<PlaceDef>();
        public VehicleSpawnDef[] Vehicles = Array.Empty<VehicleSpawnDef>();
        public Pose3 PlayerSpawn;
    }

    [Serializable] public sealed class RiverDef { public string Name; public Vec2[] Centerline; public float Width, BankHeight, NormalDepth; }
    [Serializable] public struct RoadNodeDef { public int Id; public Vec2 Position; public string Name; }
    [Serializable]
    public sealed class RoadDef
    {
        public int Id; public string Name; public int From, To; public Vec2[] Points; public float Width; public SurfaceType Surface;
        /// <summary>Metres per second.</summary>
        public float SpeedLimit; public bool HasMarkings; public float DitchDepth; public int BridgeId = -1;
        /// <summary>Low-water crossing: road dips to the river bed and floods with it.</summary>
        public bool LowWaterCrossing;
    }
    [Serializable] public sealed class BridgeDef { public int Id; public string Name, Archetype; public Vec3 Start, End; public float Width, DeckThickness; public int StructureId = -1; public float LoadLimitKg; }
    public enum CropType : byte { Pasture, WinterWheat, Stubble, Milo, Fallow, Lawn }
    [Serializable] public sealed class FieldDef { public int Id; public Rect2 Area; public CropType Crop; public float RowHeading, Height, Moisture; public string Owner; }
    /// <summary>Graded flat pad (yard, gravel lot, slab apron).</summary>
    [Serializable] public struct PadDef { public Vec2 Center; public float Heading; public Vec2 HalfSize; public float Elevation; public bool AutoElevation; public SurfaceType Surface; public float Blend; }
    [Serializable]
    public sealed class StructurePlacement
    {
        public int Id; public string Archetype, Name; public Vec3 Position; public float Heading; public bool SnapToGround = true;
        /// <summary>0.6 (rotted, poorly built) .. 1.2 (engineered) multiplier on connection strength; Condition affects variability.</summary>
        public float Workmanship = 1f, Condition = 1f; public uint Seed; public string Paint;
        public string[] Options = Array.Empty<string>();
    }
    public enum TreeSpecies : byte { Cottonwood, Elm, RedCedar, Oak, Hackberry, Shrub, DeadSnag }
    [Serializable] public struct TreeDef { public int Id; public TreeSpecies Species; public Vec2 Position; public float Height, CrownRadius, TrunkRadius, Yaw; public uint Seed; }
    [Serializable] public sealed class FenceDef { public int Id; public Vec2[] Points; public bool BarbedWire; public float PostSpacing, Height; }
    [Serializable] public sealed class PropDef { public int Id; public string Model; public Pose3 Pose; public bool SnapToGround = true; public float Mass; public Vec3 HalfExtents; public bool Solid; public bool Anchored; public float DragArea; }
    public enum PlaceKind : byte { Town, Shelter, RelayStation, Overlook, ParkingSpot, ProbeSite, Workshop, Home, Hospital, FireStation }
    [Serializable] public sealed class PlaceDef { public string Id, Name; public PlaceKind Kind; public Vec3 Position; public float Heading, Radius; }
    [Serializable] public sealed class VehicleSpawnDef { public int Id; public string Model; public Vec3 Position; public float Heading; public string Livery; public bool PlayerOwned; public string[] Gear = Array.Empty<string>(); }
    [Serializable] public sealed class SirenDef { public int Id; public string Name; public Vec3 Position; public float Radius; public int PowerNode; public bool Backup; }
    [Serializable] public sealed class ResidentDef { public int Id; public string Name; public int HomeStructure; public Vec3 Position; public float Attention, Mobility; public bool HasWeatherRadio; public string Role; }

    // ---------------------------------------------------------------- roads

    public enum ClosureReason : byte { None, CrewClosure, Debris, Flooding, DownedLine, Fire, StructuralDamage, Mud }
    public struct RoadStatus { public bool Closed; public ClosureReason Reason; public Vec2 At; public double Since; public int CauseEvent; }
    public interface IRoads : ISimSystem
    {
        IReadOnlyList<RoadDef> Roads { get; }
        RoadStatus GetStatus(int roadId);
        void SetClosed(int roadId, bool closed, ClosureReason reason, Vec2 at, EntityRef source, int causeEvent);
        /// <summary>Drivable route as world points honouring closures the traveller could know about. False when there is no way through.</summary>
        bool FindRoute(Vec2 from, Vec2 to, bool avoidClosed, List<Vec2> points, out float length);
        int NearestRoad(Vec2 position, out Vec2 point, out float distance, out float heading);
    }
}
