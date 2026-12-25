using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// A panel that swings: door, tailgate or hood. Arm runs from the hinge to the middle of the closed panel, Outward is the way that middle first moves.
    /// </summary>
    internal struct HingeDef
    {
        public VehiclePart Part; public Vec3 Pivot, Arm, Outward;
        /// <summary>Widest opening, rad; area, m2; mass, kg; moment of inertia about the hinge, kg m2; holds per unit of travel, 0..1, -1 for none.</summary>
        public float MaxAngle, Area, Mass, Inertia, Detent1, Detent2;
        /// <summary>Torque it takes to leave a hold, N m, and the share of the panel's weight that springs or struts carry.</summary>
        public float Grip, Balance;
        /// <summary>Middle of the panel and its outward normal at an opening 0..1.</summary>
        public Vec3 Center(float open) { float a = open * MaxAngle; return Pivot + Arm * MathF.Cos(a) + Outward * (Arm.Length * MathF.Sin(a)); }
        public Vec3 Normal(float open) { float a = open * MaxAngle; return Outward * MathF.Cos(a) - Arm.Normalized * MathF.Sin(a); }
    }

    public static partial class VehicleDefs
    {
        static HingeDef Door(VehiclePart part, float side, float x, float y, float hinge, float width, float height, float mass) => new HingeDef
        {
            Part = part, Pivot = new Vec3(side * x, y, hinge), Arm = new Vec3(0f, 0f, -width * 0.5f), Outward = new Vec3(side, 0f, 0f), MaxAngle = 1.18f, Area = width * height, Mass = mass,
            Inertia = mass * width * width * 0.36f, Detent1 = 0.45f, Detent2 = 0.98f, Grip = 26f
        };
        internal static HingeDef[] Hinges(VehicleDef d)
        {
            if (d.Model == "calder_sedan") return SedanHinges(d); if (d.Model == "bulwark_6") return BulwarkHinges(d);
            return new[]
            {
                Door(VehiclePart.DoorFL, -1f, 0.945f, 1.15f, 1.19f, 1.08f, 1.10f, 38f), Door(VehiclePart.DoorFR, 1f, 0.945f, 1.15f, 1.19f, 1.08f, 1.10f, 38f),
                Door(VehiclePart.DoorRL, -1f, 0.945f, 1.15f, 0.09f, 0.88f, 1.10f, 31f), Door(VehiclePart.DoorRR, 1f, 0.945f, 1.15f, 0.09f, 0.88f, 1.10f, 31f),
                new HingeDef { Part = VehiclePart.Tailgate, Pivot = new Vec3(0f, 0.84f, -2.92f), Arm = new Vec3(0f, 0.25f, 0f), Outward = new Vec3(0f, 0f, -1f), MaxAngle = MathX.HalfPi, Area = 0.78f, Mass = 27f, Inertia = 2.2f, Detent1 = -1f, Detent2 = -1f, Balance = 0.25f },
                new HingeDef { Part = VehiclePart.Hood, Pivot = new Vec3(0f, 1.262f, 1.262f), Arm = new Vec3(0f, -0.03f, 0.68f), Outward = new Vec3(0f, 1f, 0.05f), MaxAngle = 0.96f, Area = 2.2f, Mass = 24f, Inertia = 15f, Detent1 = -1f, Detent2 = 1f, Grip = 90f, Balance = 0.65f }
            };
        }
        internal static ShadeBox[] ShadeBoxes(VehicleDef d)
        {
            if (d.Model == "calder_sedan") return SedanShade(d); if (d.Model == "bulwark_6") return BulwarkShade(d);
            return new[]
            {
                new ShadeBox(VehiclePart.Frame, -0.84f, 0.45f, -1.07f, 0.84f, 1.90f, 0.75f), new ShadeBox(VehiclePart.Frame, -0.97f, 0.45f, -1.07f, 0.97f, 1.24f, 2.68f),
                new ShadeBox(VehiclePart.Bed, -0.98f, 0.50f, -2.92f, -0.81f, 1.345f, -1.10f), new ShadeBox(VehiclePart.Bed, 0.81f, 0.50f, -2.92f, 0.98f, 1.345f, -1.10f), new ShadeBox(VehiclePart.Tailgate, -0.76f, 0.80f, -2.92f, 0.76f, 1.345f, -2.89f)
            };
        }
    }
}
