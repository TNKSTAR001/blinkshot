using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public enum DriveMode : byte { TwoWheel, FourHigh, FourLow }
    public enum GearRequest : sbyte { Automatic = 0, Reverse = -1, Neutral = -2, Park = -3, ManualUp = 1, ManualDown = 2, Drive = 3 }
    public enum WiperMode : byte { Off, Intermittent, Low, High }
    public enum TurnSignal : byte { Off, Left, Right, Hazard }

    /// <summary>What a driver is holding this tick.</summary>
    [Serializable]
    public struct VehicleControls
    {
        /// <summary>Steering-wheel position -1 (full left) .. 1; throttle, brake and clutchless handbrake 0..1.</summary>
        public float Steer, Throttle, Brake, Handbrake;
        public GearRequest Gear; public DriveMode Drive; public WiperMode Wipers; public TurnSignal Signal;
        public bool Ignition, Headlights, HighBeams, Defrost, Horn, LightBar;
        /// <summary>Assisted driving: ABS, traction and gentle stability control.</summary>
        public bool Assist;
    }

    /// <summary>Parts that can be damaged, lost or repaired individually. Panels double as aerodynamic surfaces.</summary>
    public enum VehiclePart : byte
    {
        Frame, Hood, Roof, Windshield, RearGlass, DoorFL, DoorFR, DoorRL, DoorRR, GlassFL, GlassFR, GlassRL, GlassRR,
        FenderL, FenderR, Bed, Tailgate, BumperF, BumperR, MirrorL, MirrorR, HeadlampL, HeadlampR, TaillampL, TaillampR,
        Radiator, Engine, Transmission, Steering, Electrics, FuelTank, WheelFL, WheelFR, WheelRL, WheelRR,
        RoofStation, LightBar, Antenna, ProbeRack, Count
    }

    [Serializable]
    public sealed class WheelDef
    {
        public string Name; public Vec3 HubLocal; public float Radius, Width, Inertia; public bool Steered, Driven, Handbrake;
        /// <summary>Travel from full droop to bump stop, m; spring N/m; damper compression and rebound N s/m.</summary>
        public float Travel, SpringRate, DampCompression, DampRebound; public float BrakeTorque;
    }
    /// <summary>One wind-loaded patch. Force = q * Area * coefficient from the local flow angle, applied at CenterLocal.</summary>
    [Serializable]
    public struct AeroPanelDef { public VehiclePart Part; public Vec3 CenterLocal, NormalLocal; public float Area, PressureCoefficient, SuctionCoefficient; public bool Underbody; }
    [Serializable]
    public struct SeatDef { public string Name; public Vec3 EyeLocal, HipLocal, DoorLocal; public VehiclePart Door; public bool Driver; }
    [Serializable]
    public struct GearSlotDef { public string Name; public Vec3 Local; public Vec3 HalfExtents; public string Accepts; public Vec3 ReachLocal; }

    /// <summary>
    /// Vehicle description. Local frame: origin on the ground plane midway between the axles, +Z forward, +Y up, +X right.
    /// </summary>
    [Serializable]
    public sealed class VehicleDef
    {
        public string Model, DisplayName, Class;
        public float Mass; public Vec3 CenterOfMass; public Vec3 InertiaDiagonal;
        public float Length, Width, Height, Wheelbase, Track;
        public WheelDef[] Wheels; public AeroPanelDef[] Panels; public SeatDef[] Seats; public GearSlotDef[] Slots;
        /// <summary>Hull points that may touch the ground or obstacles when tipped or crashed.</summary>
        public Vec3[] HullPoints; public Vec3 HullCenter, HullHalfExtents;
        public LinearCurve TorqueCurve; public float IdleRpm, RedlineRpm, EngineInertia; public float[] GearRatios; public float ReverseRatio, FinalDrive, DrivelineEfficiency; public float ShiftTime;
        public float MaxSteerAngle; public float SteerRatio; public float BrakeBias; public float AntiRollFront, AntiRollRear;
        /// <summary>Load index style friction scaling, corner stiffness etc. for the fitted tyre compound.</summary>
        public TireDef Tire; public float FuelCapacity, IdleFuelRate, SpecificFuel; public float FrontalDrag, LowRangeRatio;
        public float TransferLift;
        public float SeatHeight;
    }
    [Serializable]
    public sealed class TireDef
    {
        public string Name; public float LongStiffness, CorneringStiffness, PeakSlipRatio, PeakSlipAngle, LoadSensitivity, PressureKpa, TreadDepth, MudFactor, SnowFactor;
    }

    [Serializable]
    public struct WheelState
    {
        /// <summary>Suspension compression from full droop, m; steer angle rad; spin rad/s; accumulated spin angle rad.</summary>
        public float Compression, SteerAngle, SpinRate; public double SpinAngle;
        public bool Contact; public Vec3 ContactPoint, ContactNormal; public SurfaceType Surface;
        /// <summary>Forces on the vehicle from this wheel, N.</summary>
        public float Load, LongForce, LatForce;
        /// <summary>Slip ratio, slip angle (rad), 0..1 combined slip relative to peak, and available friction coefficient.</summary>
        public float SlipRatio, SlipAngle, SlipFraction, Friction;
        /// <summary>0..1 share of contact patch lifted by water.</summary>
        public float Hydroplane; public float WaterDepth, SinkDepth; public float Pressure01; public bool Punctured, Detached, BrakeLocked;
    }

    [Serializable]
    public sealed class VehicleState
    {
        public int Id; public VehicleDef Def; public string Livery;
        /// <summary>Position is the vehicle local origin (ground plane midway between axles), not the centre of mass.</summary>
        public MotionState Body;
        public MotionState PreviousBody;
        public VehicleControls Controls; public WheelState[] Wheels;
        public bool EngineRunning; public float EngineRpm, EngineLoad, EngineTorque; public int Gear; public bool Shifting; public DriveMode Drive;
        public float Fuel, CoolantTemp, OilTemp, BatteryVoltage; public double Odometer; public float EngineWear;
        /// <summary>Forward speed along the body, m/s.</summary>
        public float Speed;
        /// <summary>0..1 damage per VehiclePart and whether it is gone. Glass at 1 is broken out.</summary>
        public float[] PartDamage = new float[(int)VehiclePart.Count]; public bool[] PartMissing = new bool[(int)VehiclePart.Count];
        /// <summary>0 closed .. 1 open, for the four doors, tailgate and hood in VehiclePart order of those parts.</summary>
        public float[] DoorOpen = new float[(int)VehiclePart.Count];
        /// <summary>Wiper sweep phase 0..1 (back and forth = 0..1..0), fog on the inside of the glass, water and dirt on the outside, 0..1.</summary>
        public float WiperPhase, GlassFog, GlassWater, GlassDirt; public double WiperTime;
        public bool Airborne, Rolled, Stuck, Upright; public float AirborneTime; public float MudLevel;
        /// <summary>Net aerodynamic force and moment about the centre of mass this tick, N and N m, for the developer overlay.</summary>
        public Vec3 AeroForce, AeroMoment; public Vec3 LocalWind; public float CabinPressureDelta;
        public int[] Occupants;      // resident/player id per seat, -1 empty, 0 = the solo player
        public int[] SlotItems;      // probe id per gear slot, -1 empty
        public int LastDamageEvent;
        public Vec3 PointVelocity(Vec3 local) => Body.PointVelocity(Body.Pose.TransformPoint(local));
    }

    public interface IVehicles : ISimSystem
    {
        IReadOnlyList<VehicleState> All { get; }
        VehicleState Get(int id);
        int Spawn(string model, in Pose3 pose, string livery);
        void SetControls(int id, in VehicleControls controls);
        /// <summary>Hits a vehicle from outside, e.g. debris. Point and impulse in world space.</summary>
        void ApplyImpact(int id, in Vec3 point, in Vec3 impulse, float energy, float sharpness, EntityRef source, int causeEvent);
        /// <summary>Tow or winch back onto its wheels at a safe spot; costs time and money decided by the caller.</summary>
        void Recover(int id, in Pose3 pose, bool repairMinimum);
        void Repair(int id, VehiclePart part);
        /// <summary>Itemised repair price from actual part damage, in dollars.</summary>
        float RepairCost(int id, List<RepairLine> lines);
        void SetDoor(int id, VehiclePart door, float open01);
    }
    [Serializable] public struct RepairLine { public VehiclePart Part; public float Damage, Cost; public bool Replace; public int CauseEvent; }
}
