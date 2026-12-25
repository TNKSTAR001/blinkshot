using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    // ---------------------------------------------------------------- debris

    public enum DebrisShape : byte { Panel, Board, Chunk, Branch, Cylinder, Sheet, Vehicle, Bale }
    [Serializable]
    public struct DebrisBody
    {
        public int Id; public DebrisShape Shape; public MaterialKind Material; public string Style;
        /// <summary>Where it came from. For structure parts Sub is the component; the view removes that panel from its source.</summary>
        public EntityRef Origin; public MotionState Body; public MotionState PreviousBody; public Vec3 HalfExtents; public float Mass;
        public bool Resting, Burning, Hazard; public double SpawnTime, RestTime; public int CauseEvent; public int LastImpactEvent; public int Vortex; public float PeakSpeed;
    }
    public interface IDebris : ISimSystem
    {
        IReadOnlyList<DebrisBody> Bodies { get; }
        int Spawn(in DebrisBody body, int causeEvent);
        bool TryGet(int id, out DebrisBody body);
        void Remove(int id);
        /// <summary>Mass of airborne debris per volume near a point, g/m3. Used by radar and visibility.</summary>
        float AirborneLoad(in Vec3 position, float radius);
        /// <summary>Resting hazards near a road or path.</summary>
        int QueryResting(Vec2 center, float radius, List<int> ids);
    }

    // ---------------------------------------------------------------- crops, soil, trees, fences

    /// <summary>
    /// High-resolution record of what the ground looks like. Row-major, index = z * Width + x, cell (0,0) at Area.Min.
    /// Four bytes per cell so a view can upload it directly: Lodging, LodgeDirection (0..255 = 0..2pi compass), Scour, Burn.
    /// </summary>
    [Serializable]
    public sealed class GroundDamageMap
    {
        public Rect2 Area; public int Width, Height; public float CellSize; public byte[] Data;
        /// <summary>Dirty cell rectangle since the view last cleared it; empty when MinX > MaxX.</summary>
        public int DirtyMinX, DirtyMinZ, DirtyMaxX, DirtyMaxZ; public int Version;
        public GroundDamageMap(Rect2 area, int width, int height) { Area = area; Width = width; Height = height; CellSize = area.Width / width; Data = new byte[width * height * 4]; ClearDirty(); }
        public void ClearDirty() { DirtyMinX = DirtyMinZ = int.MaxValue; DirtyMaxX = DirtyMaxZ = -1; }
        public bool HasDirty => DirtyMaxX >= DirtyMinX && DirtyMaxZ >= DirtyMinZ;
        public void MarkDirty(int x, int z) { if (x < DirtyMinX) DirtyMinX = x; if (x > DirtyMaxX) DirtyMaxX = x; if (z < DirtyMinZ) DirtyMinZ = z; if (z > DirtyMaxZ) DirtyMaxZ = z; Version++; }
        public bool ToCell(float wx, float wz, out int x, out int z) { x = (int)((wx - Area.MinX) / CellSize); z = (int)((wz - Area.MinZ) / CellSize); return wx >= Area.MinX && wz >= Area.MinZ && x < Width && z < Height; }
    }
    public enum TreeDamage : byte { None, LeavesStripped, LimbsBroken, TrunkSnapped, Uprooted, Burned }
    [Serializable] public struct TreeState { public TreeDamage Damage; public float Defoliation, LimbLoss, LeanAngle, LeanHeading, Heat; public bool Fallen; public int LastEvent; public int Collider; }
    [Serializable] public struct FenceState { public float[] SegmentDown; public int LastEvent; }
    public interface ICrops : ISimSystem
    {
        GroundDamageMap Map { get; }
        IReadOnlyList<TreeState> Trees { get; }
        IReadOnlyList<FenceState> Fences { get; }
        FieldDef FieldAt(float x, float z);
        void MarkBurned(float x, float z, float radius, float amount);
        /// <summary>Tyre tracks and rolled vehicles flatten crop too.</summary>
        void Flatten(in Vec3 position, float radius, float amount, float heading);
        void DamageTree(int tree, TreeDamage damage, float heading, EntityRef source, CauseKind cause, int causeEvent);
    }

    // ---------------------------------------------------------------- power

    public enum PowerNodeKind : byte { Source, Substation, WoodPole, SteelPole, Switch, Consumer }
    [Serializable]
    public sealed class PowerNodeDef
    {
        public int Id; public PowerNodeKind Kind; public Vec3 Position; public float Heading, Height, ButtDiameter; public string Name; public int Feeder;
        /// <summary>For consumers: what loses power. Structure, TowerCamera or Siren ids.</summary>
        public EntityRef Serves; public bool Transformer, Backup; public float BackupHours; public float Condition = 1f;
    }
    [Serializable] public sealed class PowerSpanDef { public int Id, From, To, Feeder; public int Wires = 3; public float Sag, BreakTension; public bool Service; }
    [Serializable] public sealed class FeederDef { public int Id; public string Name; public int SourceNode; public int RecloseAttempts = 2; }

    public enum PoleStatus : byte { Standing, Leaning, Snapped, Down }
    [Serializable] public struct PowerNodeState { public PoleStatus Status; public float LeanAngle, LeanHeading; public float Demand; public bool Energized, OnBackup; public int LastEvent; public int Collider; }
    [Serializable] public struct PowerSpanState { public bool Intact; public bool Energized; public float Swing, SwingVelocity, Tension; public double ArcUntil; public int LastEvent; public Vec3 BreakPoint; }
    [Serializable] public struct FeederState { public bool Energized, Faulted; public int Trips; public double NextReclose; public int LastEvent; public double RestoreAt; }
    public interface IPower : ISimSystem
    {
        IReadOnlyList<PowerNodeState> Nodes { get; }
        IReadOnlyList<PowerSpanState> Spans { get; }
        IReadOnlyList<FeederState> Feeders { get; }
        bool IsEnergized(EntityRef consumer);
        /// <summary>Something struck or pulled a span; may break it and arc.</summary>
        void HitSpan(int span, float energy, in Vec3 point, EntityRef source, int causeEvent);
        void DamagePole(int node, float momentRatio, float heading, EntityRef source, CauseKind cause, int causeEvent);
        /// <summary>Wire height and position at parameter t along a span, including swing.</summary>
        Vec3 WirePoint(int span, float t, int wire);
        void RequestRepair(int feeder, double completeAt);
    }

    // ---------------------------------------------------------------- lightning

    public enum FlashKind : byte { IntraCloud, CloudToGround, CloudToCloud, AnvilCrawler }
    [Serializable]
    public struct LightningFlash
    {
        public int Id; public FlashKind Kind; public double Time; public int CellId; public uint Seed;
        /// <summary>Channel start in cloud, and ground attachment for CG (or far end for others).</summary>
        public Vec3 Origin, End; public float PeakCurrentKa; public bool Positive; public int Strokes; public float Duration;
        /// <summary>Stroke start offsets s, up to 6 used.</summary>
        public float S0, S1, S2, S3, S4, S5; public EntityRef Struck; public int EventId;
        public float StrokeOffset(int i) => i switch { 0 => S0, 1 => S1, 2 => S2, 3 => S3, 4 => S4, _ => S5 };
    }
    /// <summary>Straight channel piece for drawing and for illumination.</summary>
    public struct ChannelSegment { public Vec3 A, B; public float Width, Brightness; public int Generation; }
    public interface ILightning : ISimSystem
    {
        /// <summary>All flashes so far, ordered by time.</summary>
        IReadOnlyList<LightningFlash> Flashes { get; }
        /// <summary>Deterministic branching geometry from the flash seed. Same everywhere, never stored.</summary>
        void BuildChannel(in LightningFlash flash, List<ChannelSegment> segments);
        /// <summary>0..1+ brightness of a flash at a time, including return strokes and afterglow.</summary>
        float Brightness(in LightningFlash flash, double time);
        /// <summary>Forces a ground flash for repeatable demonstrations. Runs through the same ignition code as natural strikes.</summary>
        int Trigger(in Vec3 groundPoint, float peakCurrentKa, uint seed);
        /// <summary>Seconds after the flash that thunder starts and ends at a listener.</summary>
        void ThunderDelay(in LightningFlash flash, in Vec3 listener, out float first, out float last, out float loudness);
    }

    // ---------------------------------------------------------------- fire

    public enum BurnState : byte { Unburned, Smoldering, Flaming, Decaying, BurnedOut, Extinguished }
    public enum IgnitionOutcome : byte { None, Smolder, Flame }
    /// <summary>One burning outdoor cell (4 m) or one building component.</summary>
    [Serializable]
    public struct FireNode
    {
        public int Id; public EntityRef Fuel; public Vec3 Position; public float Radius; public BurnState State;
        /// <summary>Heat release rate MW, remaining and initial fuel MJ, fuel moisture fraction, smoke production 0..1, flame height m.</summary>
        public float HeatRelease, FuelRemaining, FuelInitial, Moisture, Smoke, FlameHeight, Oxygen, Temperature; public double IgnitedAt; public bool Sheltered; public int CauseEvent;
    }
    public struct EmberState { public Vec3 Position, Velocity; public float Mass, Life; }
    public interface IFire : ISimSystem
    {
        IReadOnlyList<FireNode> Nodes { get; }
        IReadOnlyList<EmberState> Embers { get; }
        /// <summary>Evaluates ignition from an energy source against the actual fuel, wetness and shelter at that place.</summary>
        IgnitionOutcome TryIgnite(EntityRef target, in Vec3 position, float energyScore, CauseKind cause, EntityRef source, int causeEvent);
        /// <summary>Hose stream or tanker drop, litres per second over a radius for this tick.</summary>
        void ApplyWater(in Vec3 position, float radius, float litres, EntityRef by);
        float SmokeDensity(in Vec3 position);
        float TotalHeatRelease { get; }
        bool AnyActive { get; }
    }
}
