using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public static partial class VehicleDefs
    {
        /// <summary>Aerodynamic panels, hull points, seats and gear slots, for all three vehicles.</summary>
        static void Body(VehicleDef d)
        {
            if (d.Model == "calder_sedan") SedanBody(d); else if (d.Model == "bulwark_6") BulwarkBody(d); else HarrowBody(d);
        }

        /// <summary>
        /// Collects skin patches. Pressure is the mean coefficient over the patch with the wind square on, suction the mean with a crosswind blowing along
        /// it. Together the patches close the body: area times normal sums to nothing, so a uniform pressure change pushes the vehicle nowhere.
        /// </summary>
        sealed class Skin
        {
            readonly List<AeroPanelDef> _p = new List<AeroPanelDef>(64);
            public void One(VehiclePart part, float x, float y, float z, float nx, float ny, float nz, float area, float pressure, float suction, bool under = false) =>
                _p.Add(new AeroPanelDef { Part = part, CenterLocal = new Vec3(x, y, z), NormalLocal = new Vec3(nx, ny, nz).Normalized, Area = area, PressureCoefficient = pressure, SuctionCoefficient = suction, Underbody = under });
            /// <summary>Numbers are given for the right side (+X); the left one is the mirror image.</summary>
            public void Pair(VehiclePart left, VehiclePart right, float x, float y, float z, float nx, float ny, float nz, float area, float pressure, float suction, bool under = false)
            { One(left, -x, y, z, -nx, ny, nz, area, pressure, suction, under); One(right, x, y, z, nx, ny, nz, area, pressure, suction, under); }
            public AeroPanelDef[] Done() => _p.ToArray();
        }

        static Vec3[] Mirrored(params float[] rightSideXyz)
        {
            var o = new Vec3[rightSideXyz.Length / 3 * 2];
            for (int i = 0; i < rightSideXyz.Length / 3; i++) { var p = new Vec3(rightSideXyz[i * 3], rightSideXyz[i * 3 + 1], rightSideXyz[i * 3 + 2]); o[i * 2] = new Vec3(-p.X, p.Y, p.Z); o[i * 2 + 1] = p; }
            return o;
        }
        static SeatDef Seat(string name, VehiclePart door, float x, float hipY, float hipZ, float eyeUp, float eyeForward, float doorX, float doorZ, bool driver = false) =>
            new SeatDef { Name = name, Door = door, HipLocal = new Vec3(x, hipY, hipZ), EyeLocal = new Vec3(x, hipY + eyeUp, hipZ + eyeForward), DoorLocal = new Vec3(doorX, 0f, doorZ), Driver = driver };

        /// <summary>
        /// Half-ton crew cab. Numbers are read off the master surfaces the model is built from (tools/assetpipe/vehicles/surf_harrow.py): cowl at z 1.26,
        /// cab rear wall at -1.08, bed to -2.93, window sill 1.29, bed rail 1.34, bed floor 0.85, roof 1.92.
        /// </summary>
        static void HarrowBody(VehicleDef d)
        {
            const VehiclePart Fr = VehiclePart.Frame, Bed = VehiclePart.Bed; var s = new Skin();
            // Face: rounded corners bleed off much of the stagnation pressure, hence the low mean.
            s.One(Fr, 0f, 0.95f, 2.69f, 0f, 0.05f, 1f, 0.62f, 0.50f, 0.45f); s.Pair(VehiclePart.HeadlampL, VehiclePart.HeadlampR, 0.90f, 0.95f, 2.58f, 0.62f, 0f, 0.78f, 0.17f, 0.55f, 0.70f);
            s.One(VehiclePart.BumperF, 0f, 0.60f, 2.86f, 0f, -0.05f, 1f, 0.56f, 0.50f, 0.45f);
            // Hood in halves, the rounded fender tops beside it, fenders, wheels.
            s.Pair(VehiclePart.Hood, VehiclePart.Hood, 0.41f, 1.255f, 1.90f, 0.03f, 1f, 0.07f, 1.18f, 0.60f, 0.62f); s.Pair(VehiclePart.FenderL, VehiclePart.FenderR, 0.91f, 1.15f, 1.95f, 0.50f, 0.87f, 0f, 0.30f, 0.55f, 0.75f);
            s.Pair(VehiclePart.FenderL, VehiclePart.FenderR, 0.99f, 0.86f, 1.95f, 1f, 0f, 0f, 0.74f, 0.82f, 0.74f);
            s.Pair(VehiclePart.WheelFL, VehiclePart.WheelFR, 0.98f, 0.36f, 1.825f, 1f, 0f, 0f, 0.50f, 0.70f, 0.60f); s.Pair(VehiclePart.WheelRL, VehiclePart.WheelRR, 0.98f, 0.36f, -1.825f, 1f, 0f, 0f, 0.50f, 0.70f, 0.60f);
            // Cab: glass leans in 14 degrees, the windscreen lies back 50 degrees from upright.
            s.Pair(VehiclePart.Windshield, VehiclePart.Windshield, 0.35f, 1.56f, 0.91f, 0.09f, 0.758f, 0.645f, 0.68f, 0.62f, 0.55f);
            s.Pair(VehiclePart.DoorFL, VehiclePart.DoorFR, 0.985f, 0.93f, 0.65f, 1f, 0f, 0f, 0.83f, 0.84f, 0.74f); s.Pair(VehiclePart.DoorRL, VehiclePart.DoorRR, 0.985f, 0.93f, -0.35f, 1f, 0f, 0f, 0.68f, 0.84f, 0.74f);
            s.Pair(VehiclePart.GlassFL, VehiclePart.GlassFR, 0.87f, 1.52f, 0.47f, 0.96f, 0.27f, 0f, 0.33f, 0.78f, 0.80f); s.Pair(VehiclePart.GlassRL, VehiclePart.GlassRR, 0.87f, 1.53f, -0.35f, 0.96f, 0.27f, 0f, 0.37f, 0.78f, 0.80f);
            s.Pair(Fr, Fr, 0.83f, 1.70f, -0.10f, 0.78f, 0.62f, 0f, 0.48f, 0.60f, 0.80f); s.Pair(Fr, Fr, 0.95f, 0.50f, 0.10f, 1f, -0.15f, 0f, 0.38f, 0.70f, 0.55f);
            s.Pair(VehiclePart.Roof, VehiclePart.Roof, 0.34f, 1.905f, 0.20f, 0.05f, 1f, 0.03f, 0.51f, 0.70f, 0.85f); s.Pair(VehiclePart.Roof, VehiclePart.Roof, 0.34f, 1.900f, -0.60f, 0.05f, 1f, -0.05f, 0.51f, 0.70f, 0.80f);
            s.One(VehiclePart.RearGlass, 0f, 1.60f, -1.04f, 0f, 0.13f, -1f, 0.50f, 0.72f, 0.60f); s.Pair(Fr, Fr, 0.68f, 1.58f, -1.01f, 0.35f, 0.05f, -0.93f, 0.15f, 0.72f, 0.60f); s.One(Fr, 0f, 1.10f, -1.08f, 0f, 0f, -1f, 0.80f, 0.75f, 0.60f);
            // Box: outside, inside, rail caps, floor, tailgate both faces. Inner faces are shaded by the wall upwind of them.
            s.Pair(Bed, Bed, 0.99f, 0.96f, -2.00f, 1f, 0f, 0f, 1.16f, 0.84f, 0.74f); s.Pair(Bed, Bed, 0.80f, 1.09f, -2.00f, -1f, 0f, 0f, 0.84f, 0.75f, 0.50f); s.Pair(Bed, Bed, 0.89f, 1.345f, -2.00f, 0f, 1f, 0f, 0.27f, 0.70f, 0.70f);
            s.Pair(Bed, Bed, 0.40f, 0.86f, -2.00f, 0f, 1f, 0f, 1.40f, 0.70f, 0.50f); s.One(VehiclePart.Tailgate, 0f, 1.07f, -2.93f, 0f, 0f, -1f, 0.78f, 0.76f, 0.60f); s.One(VehiclePart.Tailgate, 0f, 1.09f, -2.88f, 0f, 0f, 1f, 0.76f, 0.75f, 0.45f);
            s.Pair(VehiclePart.TaillampL, VehiclePart.TaillampR, 0.90f, 1.00f, -2.88f, 0.40f, 0f, -0.92f, 0.20f, 0.65f, 0.65f); s.One(VehiclePart.BumperR, 0f, 0.64f, -3.05f, 0f, 0.35f, -1f, 0.46f, 0.70f, 0.55f);
            // Two-sided bits that stick out: mirrors, light bar, the mast of the roof station.
            s.Pair(VehiclePart.MirrorL, VehiclePart.MirrorR, 1.10f, 1.31f, 0.98f, 0f, 0f, 1f, 0.045f, 1.0f, 0.6f); s.Pair(VehiclePart.MirrorL, VehiclePart.MirrorR, 1.10f, 1.31f, 0.94f, 0f, 0f, -1f, 0.045f, 1.0f, 0.6f);
            s.One(VehiclePart.LightBar, 0f, 1.97f, 0.30f, 0f, 0f, 1f, 0.05f, 1.0f, 0.6f); s.One(VehiclePart.LightBar, 0f, 1.97f, 0.24f, 0f, 0f, -1f, 0.05f, 1.0f, 0.6f);
            // Floor, frame rails and exhaust, 0.42 m up.
            s.Pair(Fr, Fr, 0.46f, 0.42f, 1.95f, 0f, -1f, 0f, 1.40f, 0.75f, 0.45f, true); s.Pair(Fr, Fr, 0.48f, 0.42f, 0.05f, 0f, -1f, 0f, 2.05f, 0.75f, 0.45f, true); s.Pair(Fr, Fr, 0.47f, 0.42f, -2.00f, 0f, -1f, 0f, 1.62f, 0.75f, 0.45f, true);
            d.Panels = s.Done();

            d.HullCenter = new Vec3(0f, 1.12f, -0.07f); d.HullHalfExtents = new Vec3(1.00f, 0.78f, 3.00f);
            // Bumper corners, face, hood edge, roof corners, sills, mirrors, bed rails, tail.
            d.HullPoints = Mirrored(0.90f, 0.46f, 2.80f, 0.86f, 0.74f, 2.88f, 0.84f, 1.10f, 2.62f, 0.92f, 1.22f, 1.35f, 0.62f, 1.86f, 0.50f, 0.64f, 1.88f, -0.92f, 0.70f, 1.90f, -0.20f, 1.00f, 1.05f, 0.60f, 0.96f, 0.45f, 1.05f, 0.96f, 0.45f, -0.95f, 1.16f, 1.32f, 0.96f, 0.94f, 1.35f, -1.20f, 0.94f, 1.34f, -2.86f, 0.94f, 0.55f, -3.02f);

            // Hip points sit 0.35 m above the cab floor; eyes 0.64 m above the hip and slightly behind it. Door points are where someone stands to get in.
            d.Seats = new[]
            {
                Seat("Driver", VehiclePart.DoorFL, -0.42f, 0.93f, 0.24f, 0.64f, -0.04f, -1.50f, 0.55f, true), Seat("Front passenger", VehiclePart.DoorFR, 0.42f, 0.93f, 0.24f, 0.64f, -0.04f, 1.50f, 0.55f),
                Seat("Rear left", VehiclePart.DoorRL, -0.40f, 0.95f, -0.66f, 0.62f, -0.02f, -1.50f, -0.40f), Seat("Rear right", VehiclePart.DoorRR, 0.40f, 0.95f, -0.66f, 0.62f, -0.02f, 1.50f, -0.40f)
            };
            d.Slots = new[]
            {
                new GearSlotDef { Name = "Probe cradle, left", Local = new Vec3(-0.42f, 0.88f, -2.35f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe", ReachLocal = new Vec3(-0.45f, 0f, -3.60f) },
                new GearSlotDef { Name = "Probe cradle, right", Local = new Vec3(0.42f, 0.88f, -2.35f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe", ReachLocal = new Vec3(0.45f, 0f, -3.60f) },
                new GearSlotDef { Name = "Camera mount", Local = new Vec3(0.12f, 1.24f, 0.86f), HalfExtents = new Vec3(0.08f, 0.07f, 0.09f), Accepts = "camera", ReachLocal = new Vec3(1.50f, 0f, 0.55f) },
                new GearSlotDef { Name = "Roof station", Local = new Vec3(0f, 1.94f, -0.45f), HalfExtents = new Vec3(0.18f, 0.32f, 0.18f), Accepts = "weather_station", ReachLocal = new Vec3(-1.40f, 0f, -0.45f) }
            };
        }
    }
}
