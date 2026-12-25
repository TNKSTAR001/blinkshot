using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The true state of the air at one point and time. Everything that reacts to weather reads this.
    /// Instruments add their own delay and error; they never change it.
    /// </summary>
    public struct AtmosphereSample
    {
        /// <summary>Resolved 3D air velocity, m/s, including storm-scale flow, vortices and resolved gusts.</summary>
        public Vec3 Wind;
        /// <summary>Static pressure at this height, Pa.</summary>
        public float Pressure;
        /// <summary>How far storm dynamics pull pressure below the undisturbed value, Pa. Positive = lower pressure.</summary>
        public float PressureDeficit;
        /// <summary>Air temperature and dew point, deg C.</summary>
        public float Temperature, Dewpoint;
        /// <summary>Air density, kg/m3.</summary>
        public float Density;
        /// <summary>Rain intensity, mm/h at this point.</summary>
        public float RainRate;
        /// <summary>Hail intensity as liquid equivalent, mm/h, and the largest common stone diameter, mm.</summary>
        public float HailRate, HailSize;
        /// <summary>Standard deviation of unresolved gusts, m/s.</summary>
        public float Turbulence;
        /// <summary>Lofted soil, g/m3.</summary>
        public float Dust;
        /// <summary>Lofted solid debris loading, g/m3. Feeds radar and visibility.</summary>
        public float DebrisLoad;
        /// <summary>Condensed cloud water, g/m3.</summary>
        public float CloudWater;
        /// <summary>Vortex contributing most of the wind here, 0 when the flow is not vortex-dominated.</summary>
        public int DominantVortex;
        /// <summary>Speed contributed by that vortex, m/s.</summary>
        public float VortexSpeed;
    }

    public interface IAtmosphere
    {
        /// <summary>
        /// Pure function of the seeded storm state. Valid for any time from 0 to now; past times come from the storm
        /// archive (used by replay and by radar beams still in flight). No side effects, no random draws, thread-safe for reads
        /// between ticks.
        /// </summary>
        AtmosphereSample SampleAtmosphere(in Vec3 worldPosition, float heightAboveGround, double simulationTime);
        /// <summary>Same wind as SampleAtmosphere without the scalar fields; use in hot loops.</summary>
        Vec3 SampleWind(in Vec3 worldPosition, float heightAboveGround, double simulationTime);
    }

    // ---------------------------------------------------------------- environment

    [Serializable]
    public struct SoundingLevel
    {
        /// <summary>Height above ground m, pressure Pa, temperature and dew point deg C, wind as (east, north) m/s.</summary>
        public float Height, Pressure, Temperature, Dewpoint; public Vec2 Wind;
    }

    /// <summary>Vertical profile plus derived indices. Indices are computed, never typed in.</summary>
    [Serializable]
    public sealed class Sounding
    {
        public string Name; public SoundingLevel[] Levels;
        /// <summary>Surface-based and mixed-layer CAPE and CIN, J/kg. CIN is stored as a positive number.</summary>
        public float SbCape, SbCin, MlCape, MlCin;
        /// <summary>Heights above ground, m.</summary>
        public float LclHeight, LfcHeight, ElHeight;
        /// <summary>Storm-relative helicity, m2/s2, for the right-moving storm.</summary>
        public float Srh01, Srh03;
        /// <summary>Bulk wind difference magnitudes, m/s.</summary>
        public float Shear01, Shear06;
        /// <summary>Bunkers right mover, left mover and 0-6 km mean wind, m/s (east, north).</summary>
        public Vec2 StormMotionRight, StormMotionLeft, MeanWind06;
        /// <summary>Lifted index (K), 700-500 hPa lapse rate (K/km), precipitable water (mm).</summary>
        public float LiftedIndex, LapseRate75, PrecipitableWater;
        /// <summary>Composite guidance: supercell composite and significant tornado style parameters, dimensionless.</summary>
        public float SupercellComposite, TornadoComposite;
    }

    // ---------------------------------------------------------------- storms

    public enum StormMode : byte { LowPrecipitation, Classic, HighPrecipitation, Multicell, SquallLine }
    public enum StormPhase : byte { Towering, Organizing, Mesocyclone, WallCloud, Tornadic, Occluding, Weakening, Dissipated }

    /// <summary>
    /// Parent storm. The view draws clouds from this and the atmosphere derives storm-scale wind, rain, hail and temperature
    /// from it, so what the player sees and what hits the truck stay the same storm. All angles are compass radians.
    /// </summary>
    [Serializable]
    public struct StormCellState
    {
        public int Id; public uint Seed; public StormMode Mode; public StormPhase Phase; public float Age;
        /// <summary>Centre of the updraft base projected to the ground, (east, north) m.</summary>
        public Vec2 Position;
        /// <summary>Storm motion, m/s.</summary>
        public Vec2 Motion;
        /// <summary>0..1 overall organisation; scales most other terms.</summary>
        public float Intensity;

        /// <summary>Rain-free base, storm top and overshoot, m above ground.</summary>
        public float BaseHeight, TopHeight, Overshoot;
        public float UpdraftRadius;
        /// <summary>Peak vertical speed, m/s.</summary>
        public float UpdraftSpeed;
        /// <summary>Horizontal lean of the updraft, m per m of height (east, north).</summary>
        public Vec2 Tilt;
        /// <summary>Anvil: centre offset from the updraft at TopHeight, radius, depth.</summary>
        public Vec2 AnvilOffset; public float AnvilRadius, AnvilDepth;

        /// <summary>Mesocyclone at cloud base.</summary>
        public Vec2 MesoOffset; public float MesoRadius, MesoVmax;
        /// <summary>Accumulated rotation of the meso, rad. Continuous, never wrapped, for advecting cloud detail.</summary>
        public double MesoPhase;
        /// <summary>Low-level vertical vorticity available for stretching, 1/s.</summary>
        public float LowLevelVorticity;

        /// <summary>Wall cloud: offset from the updraft centre, radius, how far it hangs below the base, 0..1 opacity.</summary>
        public Vec2 WallCloudOffset; public float WallCloudRadius, WallCloudDepth, WallCloudOpacity;
        /// <summary>Tail cloud: compass bearing it extends toward, length, opacity.</summary>
        public float TailCloudBearing, TailCloudLength, TailCloudOpacity;
        /// <summary>Inflow bands feeding the base: 0..1 strength and bearing they arrive from.</summary>
        public float InflowBandStrength, InflowBearing;
        /// <summary>Clear slot: 0..1 strength, bearing of its middle from the meso centre, angular half width.</summary>
        public float ClearSlotStrength, ClearSlotBearing, ClearSlotHalfWidth;
        /// <summary>Flanking line of younger towers: bearing and length.</summary>
        public float FlankBearing, FlankLength;

        /// <summary>Surface inflow speed near the updraft edge, m/s.</summary>
        public float InflowSpeed;
        /// <summary>Rear-flank downdraft: 0..1 strength, outflow speed m/s, direction it surges toward, leading-edge radius from the meso, cooling K.</summary>
        public float RfdStrength, RfdSpeed, RfdBearing, RfdRadius, RfdCooling;
        /// <summary>Forward-flank precipitation: core centre offset, half length along Bearing, half width.</summary>
        public Vec2 CoreOffset; public float CoreBearing, CoreHalfLength, CoreHalfWidth;
        /// <summary>Peak rain mm/h, peak hail mm/h liquid equivalent, largest stones mm, forward-flank cooling K.</summary>
        public float PeakRain, PeakHail, MaxHailSize, CoreCooling;
        /// <summary>Hook echo: 0..1 rain wrapping around the meso, and how far it has wrapped, rad.</summary>
        public float HookStrength, HookWrap;
        /// <summary>Radius of the outflow boundary from the core, m, and its gust speed.</summary>
        public float GustFrontRadius, GustFrontSpeed;

        /// <summary>All flashes and ground flashes per minute.</summary>
        public float FlashRate, GroundFlashRate;

        public Vec2 MesoCenter => Position + MesoOffset;
    }

    // ---------------------------------------------------------------- vortices

    public enum VortexKind : byte { Tornado, Subvortex, Satellite, HorizontalTube, ElevatedFunnel, Gustnado }
    public enum VortexStage : byte { Forming, Intensifying, Mature, Shrinking, RopeOut, Dissipated }

    /// <summary>One point on a vortex centreline. Point 0 is the foot; the last point is the top.</summary>
    [Serializable]
    public struct VortexNode
    {
        public Vec3 Position, Velocity;
        /// <summary>Radius of maximum wind, m.</summary>
        public float CoreRadius;
        /// <summary>Peak tangential speed at CoreRadius relative to the centre, m/s. 0 when no wind reaches this height.</summary>
        public float Vtan;
        /// <summary>Visible condensation radius, m, and its 0..1 opacity. Independent of Vtan: may be 0 inside violent wind.</summary>
        public float CondensationRadius, CondensationOpacity;
        /// <summary>Accumulated rotation of the core at this point, rad.</summary>
        public double TwistPhase;
    }

    /// <summary>
    /// A vortex keeps three things separate: the circulation (Nodes.Vtan/CoreRadius), what has condensed
    /// (Nodes.Condensation*) and what has been lofted (Debris*). A view draws the last two; physics uses the first.
    /// </summary>
    [Serializable]
    public struct VortexState
    {
        public int Id; public int ParentId; public int CellId; public uint Seed;
        public VortexKind Kind; public VortexStage Stage;
        public double BornAt; public float Age;
        /// <summary>Foot-to-top (or end-to-end for tubes). Length is NodeCount entries; arrays are owned by the snapshot, do not modify.</summary>
        public VortexNode[] Nodes; public int NodeCount;
        /// <summary>+1 cyclonic (counter-clockwise seen from above in the northern hemisphere), -1 anticyclonic.</summary>
        public int Spin;
        /// <summary>Strongest tangential speed anywhere, and near the surface, m/s.</summary>
        public float Vmax, SurfaceVmax;
        /// <summary>Outer decay exponent of the modified Rankine profile, and radius where the vortex blends to nothing.</summary>
        public float DecayExponent, OuterRadius;
        /// <summary>Peak radial inflow and vertical speed as fractions of Vtan. CoreDowndraft 0..1 is two-celled structure.</summary>
        public float InflowRatio, UpdraftRatio, CoreDowndraft;
        /// <summary>Swirl ratio: low is a smooth rope, above about 1 favours multiple vortices.</summary>
        public float Swirl;
        /// <summary>Forward motion of the foot, m/s.</summary>
        public Vec2 Translation;
        /// <summary>0..1 how strongly surface wind is in contact with the ground. 0 = elevated, no damage.</summary>
        public float SurfaceContact;
        /// <summary>Lofted material: loading g/m3 at the base, cloud radius and height m, 0..1 soil versus rubble, and dust tint 0..1.</summary>
        public float DebrisLoad, DebrisRadius, DebrisHeight, DebrisRubble, SoilRedness;
        /// <summary>0..1 rain wrapped around the funnel.</summary>
        public float RainWrap;
        /// <summary>Radius to which damaging wind (above 29 m/s) reaches at 10 m height, m.</summary>
        public float DamageRadius;
        /// <summary>Path length on the ground so far, m.</summary>
        public float PathLength;

        public Vec3 Foot => NodeCount > 0 ? Nodes[0].Position : Vec3.Zero;
        public Vec3 Top => NodeCount > 0 ? Nodes[NodeCount - 1].Position : Vec3.Zero;
        /// <summary>True when this vortex can load anything standing on the ground.</summary>
        public bool ReachesSurface => SurfaceContact > 0.02f && SurfaceVmax > 5f;
    }

    /// <summary>Accumulated vortex contribution at a point. Final wind = background * BackgroundWeight + Wind.</summary>
    public struct VortexInfluence
    {
        public Vec3 Wind;
        /// <summary>Starts at 1; vortices reduce it toward 0 in their cores so translation and environment are counted once.</summary>
        public float BackgroundWeight;
        public float PressureDeficit, Dust, DebrisLoad, CloudWater, Turbulence;
        public int Dominant; public float DominantSpeed;
        public static VortexInfluence None => new VortexInfluence { BackgroundWeight = 1f };
    }

    /// <summary>Storm evolution, storm-scale flow and the combined query.</summary>
    public interface IWeather : ISimSystem, IAtmosphere
    {
        Sounding Sounding { get; }
        /// <summary>Live cells for this tick.</summary>
        IReadOnlyList<StormCellState> Cells { get; }
        /// <summary>Interpolated cells at a past or present time. Returns the count written.</summary>
        int GetCells(double time, StormCellState[] buffer);
        /// <summary>Background flow (environment plus storm scale) without any vortex, for use by the vortex system.</summary>
        Vec3 SampleBackgroundWind(in Vec3 worldPosition, float heightAboveGround, double simulationTime);
        /// <summary>Surface rain accumulation since start at a point, mm.</summary>
        float RainTotal(float x, float z);
        /// <summary>0..1 fraction of direct sun and of sky light blocked by cloud at a ground position.</summary>
        float CloudShade(float x, float z, double time);
    }

    /// <summary>Tornadoes and every other vortex.</summary>
    public interface IVortices : ISimSystem
    {
        IReadOnlyList<VortexState> Live { get; }
        /// <summary>Interpolated vortices at a past or present time. The returned states reference pooled node arrays valid until the next call with the same buffer.</summary>
        int GetVortices(double time, VortexState[] buffer);
        void Accumulate(in Vec3 worldPosition, float heightAboveGround, double simulationTime, ref VortexInfluence influence);
        /// <summary>Ground tracks for survey, review and the map. One per vortex that had SurfaceContact.</summary>
        IReadOnlyList<VortexTrack> Tracks { get; }
        /// <summary>Adds a vortex outside the parent-storm life cycle. Used by test scenarios and rare-vortex selections; not aimed at players.</summary>
        int Spawn(in VortexSpawn request);
    }

    [Serializable]
    public struct VortexTrackPoint { public double Time; public Vec2 Position; public float CoreRadius, SurfaceVmax, DamageRadius; }
    [Serializable]
    public sealed class VortexTrack
    {
        public int VortexId, ParentId; public VortexKind Kind; public List<VortexTrackPoint> Points = new List<VortexTrackPoint>();
    }
    [Serializable]
    public struct VortexSpawn
    {
        public VortexKind Kind; public int ParentId, CellId; public Vec2 Position; public Vec2 Motion; public float Vmax, CoreRadius, Lifetime, TopHeight, BottomHeight; public float Swirl; public uint Seed;
        /// <summary>0..1 moisture available for condensation; low values keep the vortex mostly invisible.</summary>
        public float Moisture; public int Spin;
    }
}
