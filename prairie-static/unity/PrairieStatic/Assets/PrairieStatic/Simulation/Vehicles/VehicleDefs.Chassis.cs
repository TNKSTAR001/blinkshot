using System;

namespace PrairieStatic.Sim
{
    public static partial class VehicleDefs
    {
        /// <summary>Mass, wheels, springs, engine, gearbox, brakes and tyres. Bodywork is added afterwards.</summary>
        static void Chassis(VehicleDef d) { if (d.Model == "calder_sedan") SedanChassis(d); else if (d.Model == "bulwark_6") BulwarkChassis(d); else HarrowChassis(d); }

        /// <summary>Speed at which the engine controller stops pulling, m/s: the rating of the tyres, not the limit of the engine.</summary>
        internal static float TopSpeed(VehicleDef d) => d.Class == "interceptor" ? 36f : d.Class == "pickup" ? 45.5f : 52f;

        /// <summary>One axle's pair of corners. Spring and damper values are per wheel, at the wheel.</summary>
        struct Corner
        {
            public float X, Z, Radius, Width, Inertia, Travel, Spring, Bump, Rebound, Brake; public bool Steered, Driven, Handbrake;
            public WheelDef Make(string name, float side) => new WheelDef { Name = name, HubLocal = new Vec3(side * X, Radius, Z), Radius = Radius, Width = Width, Inertia = Inertia, Steered = Steered, Driven = Driven, Handbrake = Handbrake, Travel = Travel, SpringRate = Spring, DampCompression = Bump, DampRebound = Rebound, BrakeTorque = Brake };
        }
        static void Axles(VehicleDef d, Corner front, Corner rear)
        {
            d.Wheels = new[] { front.Make("FL", -1f), front.Make("FR", 1f), rear.Make("RL", -1f), rear.Make("RR", 1f) }; d.Wheelbase = front.Z - rear.Z; d.Track = 2f * front.X; d.BrakeBias = front.Brake / (front.Brake + rear.Brake);
        }

        /// <summary>
        /// Half-ton 4x4 crew cab, a used one. Figures sit where road tests and NHTSA inertia tables put this class: 57 % of the mass on the front axle,
        /// ride near 1.4 Hz, roll about 5 degrees per g, stops from 100 km/h in a little over 45 m. The 4.10 axle is the towing one and turns 1670 rpm at 25 m/s.
        /// </summary>
        static void HarrowChassis(VehicleDef d)
        {
            d.DisplayName = "Harrow 1500"; d.Class = "pickup"; d.Mass = 2350f; d.CenterOfMass = new Vec3(0f, 0.72f, 0.24f); d.InertiaDiagonal = new Vec3(5600f, 6100f, 1150f); d.Length = 5.85f; d.Width = 2.03f; d.Height = 1.92f;
            Axles(d, new Corner { X = 0.86f, Z = 1.825f, Radius = 0.40f, Width = 0.265f, Inertia = 2.6f, Travel = 0.24f, Spring = 46000f, Bump = 2600f, Rebound = 4400f, Brake = 3650f, Steered = true }, new Corner { X = 0.86f, Z = -1.825f, Radius = 0.40f, Width = 0.265f, Inertia = 2.6f, Travel = 0.25f, Spring = 42000f, Bump = 2300f, Rebound = 4000f, Brake = 1450f, Driven = true, Handbrake = true });
            d.TorqueCurve = new LinearCurve(600, 270, 1200, 340, 2200, 390, 3200, 425, 4100, 440, 5000, 405, 5600, 372, 6000, 320); d.IdleRpm = 640f; d.RedlineRpm = 5900f; d.EngineInertia = 0.28f;
            d.GearRatios = new[] { 4.03f, 2.36f, 1.53f, 1.15f, 0.85f, 0.67f }; d.ReverseRatio = 3.06f; d.FinalDrive = 4.10f; d.DrivelineEfficiency = 0.86f; d.ShiftTime = 0.32f; d.LowRangeRatio = 2.72f;
            d.MaxSteerAngle = 0.60f; d.SteerRatio = 17f; d.AntiRollFront = 26000f; d.AntiRollRear = 7000f; d.FuelCapacity = 98f; d.IdleFuelRate = 1.4f; d.SpecificFuel = 0.29f; d.FrontalDrag = 1.42f; d.SeatHeight = 0.78f;
            d.Tire = new TireDef { Name = "265/70R17 all-terrain", LongStiffness = 14f, CorneringStiffness = 11f, PeakSlipRatio = 0.12f, PeakSlipAngle = 0.15f, LoadSensitivity = 0.10f, PressureKpa = 240f, TreadDepth = 0.007f, MudFactor = 1f, SnowFactor = 1f };
        }

        /// <summary>Front-drive family sedan with 200,000 km on it: soft springs, tired dampers, tyres worn to four millimetres. The loaner.</summary>
        static void SedanChassis(VehicleDef d)
        {
            d.DisplayName = "Calder sedan"; d.Class = "sedan"; d.Mass = 1480f; d.CenterOfMass = new Vec3(0f, 0.55f, 0.27f); d.InertiaDiagonal = new Vec3(2350f, 2600f, 540f); d.Length = 4.82f; d.Width = 1.80f; d.Height = 1.46f;
            Axles(d, new Corner { X = 0.77f, Z = 1.365f, Radius = 0.324f, Width = 0.205f, Inertia = 1.15f, Travel = 0.18f, Spring = 23200f, Bump = 850f, Rebound = 1750f, Brake = 1850f, Steered = true, Driven = true }, new Corner { X = 0.77f, Z = -1.365f, Radius = 0.324f, Width = 0.205f, Inertia = 1.15f, Travel = 0.19f, Spring = 18300f, Bump = 600f, Rebound = 1200f, Brake = 640f, Handbrake = true });
            d.TorqueCurve = new LinearCurve(700, 128, 1500, 172, 2500, 202, 3500, 222, 4200, 230, 5000, 222, 6000, 200, 6500, 176); d.IdleRpm = 720f; d.RedlineRpm = 6400f; d.EngineInertia = 0.15f;
            d.GearRatios = new[] { 4.58f, 2.96f, 1.91f, 1.44f, 1.00f, 0.74f }; d.ReverseRatio = 2.94f; d.FinalDrive = 3.06f; d.DrivelineEfficiency = 0.90f; d.ShiftTime = 0.36f; d.LowRangeRatio = 0f;
            d.MaxSteerAngle = 0.62f; d.SteerRatio = 16f; d.AntiRollFront = 13000f; d.AntiRollRear = 4500f; d.FuelCapacity = 62f; d.IdleFuelRate = 0.9f; d.SpecificFuel = 0.27f; d.FrontalDrag = 0.67f; d.SeatHeight = 0.52f;
            d.Tire = new TireDef { Name = "205/65R15 all-season, worn", LongStiffness = 17f, CorneringStiffness = 14f, PeakSlipRatio = 0.11f, PeakSlipAngle = 0.14f, LoadSensitivity = 0.12f, PressureKpa = 220f, TreadDepth = 0.004f, MudFactor = 0.8f, SnowFactor = 0.7f };
        }

        /// <summary>
        /// Interceptor on a one-ton truck frame: steel over a diesel, stiff, slow and heavy. The long travel is there so that lowering the body onto its
        /// skirts (Rig.RideOffset, up to 0.20 m) stays clear of the bump stops.
        /// </summary>
        static void BulwarkChassis(VehicleDef d)
        {
            d.DisplayName = "Bulwark 6"; d.Class = "interceptor"; d.Mass = 6100f; d.CenterOfMass = new Vec3(0f, 0.88f, 0.10f); d.InertiaDiagonal = new Vec3(18500f, 20000f, 4300f); d.Length = 6.10f; d.Width = 2.32f; d.Height = 2.38f;
            Axles(d, new Corner { X = 0.96f, Z = 1.95f, Radius = 0.47f, Width = 0.32f, Inertia = 7.2f, Travel = 0.36f, Spring = 172000f, Bump = 8600f, Rebound = 14500f, Brake = 8600f, Steered = true, Driven = true }, new Corner { X = 0.96f, Z = -1.95f, Radius = 0.47f, Width = 0.32f, Inertia = 7.2f, Travel = 0.36f, Spring = 172000f, Bump = 8600f, Rebound = 14500f, Brake = 5200f, Driven = true, Handbrake = true });
            d.TorqueCurve = new LinearCurve(600, 520, 1200, 760, 1600, 880, 2400, 880, 2900, 790, 3200, 680, 3500, 400); d.IdleRpm = 680f; d.RedlineRpm = 3300f; d.EngineInertia = 0.75f;
            d.GearRatios = new[] { 3.10f, 1.81f, 1.41f, 1.00f, 0.71f, 0.61f }; d.ReverseRatio = 4.49f; d.FinalDrive = 5.13f; d.DrivelineEfficiency = 0.82f; d.ShiftTime = 0.45f; d.LowRangeRatio = 2.72f;
            d.MaxSteerAngle = 0.56f; d.SteerRatio = 19f; d.AntiRollFront = 70000f; d.AntiRollRear = 45000f; d.FuelCapacity = 150f; d.IdleFuelRate = 1.8f; d.SpecificFuel = 0.23f; d.FrontalDrag = 3.1f; d.SeatHeight = 0.95f;
            d.Tire = new TireDef { Name = "37x12.5R17 load range F", LongStiffness = 11.5f, CorneringStiffness = 9f, PeakSlipRatio = 0.14f, PeakSlipAngle = 0.17f, LoadSensitivity = 0.08f, PressureKpa = 450f, TreadDepth = 0.012f, MudFactor = 1.25f, SnowFactor = 1.2f };
        }
    }
}
