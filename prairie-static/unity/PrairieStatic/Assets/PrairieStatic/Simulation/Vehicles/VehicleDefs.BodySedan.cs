namespace PrairieStatic.Sim
{
    public static partial class VehicleDefs
    {
        /// <summary>
        /// Adds floor and tail so that the patches close the body exactly. The floor comes in three sheets given by their middle along the car; wake is the suction behind the tail.
        /// </summary>
        static AeroPanelDef[] Closed(Skin s, float half, float floor, float tail, float tailUp, float front, float middle, float back, float wake)
        {
            AeroPanelDef[] p = s.Done(); Vec3 sum = Vec3.Zero; for (int i = 0; i < p.Length; i++) sum += p[i].NormalLocal * p[i].Area; const VehiclePart Fr = VehiclePart.Frame;
            s.Pair(Fr, Fr, half * 0.48f, floor, front, 0f, -1f, 0f, sum.Y * 0.14f, 0.75f, 0.45f, true); s.Pair(Fr, Fr, half * 0.48f, floor, middle, 0f, -1f, 0f, sum.Y * 0.21f, 0.75f, 0.45f, true); s.Pair(Fr, Fr, half * 0.48f, floor, back, 0f, -1f, 0f, sum.Y * 0.15f, 0.75f, 0.45f, true);
            s.One(VehiclePart.Tailgate, 0f, tailUp, tail, 0f, 0f, -1f, sum.Z * 0.65f, 0.72f, wake); s.One(VehiclePart.BumperR, 0f, floor + 0.28f, tail - 0.05f, 0f, 0f, -1f, sum.Z * 0.35f, 0.70f, wake); return s.Done();
        }

        // ---------------------------------------------------------------- Calder: 4.82 x 1.80 x 1.46 m, nose at 2.33, tail at -2.49

        /// <summary>
        /// Low three-box family car. In a side wind the measured loads of this class are about 4.5 m2 of side and 3 m2 of lift area (Baker 1986; Haan et al.
        /// 2017), which puts sliding near 50 m/s and upset in the 51 to 67 m/s that Schmidlin et al. (2002) found for parked sedans.
        /// </summary>
        static void SedanBody(VehicleDef d)
        {
            const VehiclePart Fr = VehiclePart.Frame, Bed = VehiclePart.Bed; var s = new Skin();
            s.One(Fr, 0f, 0.62f, 2.26f, 0f, 0.15f, 1f, 0.42f, 0.34f, 0.45f); s.Pair(VehiclePart.HeadlampL, VehiclePart.HeadlampR, 0.72f, 0.66f, 2.12f, 0.62f, 0.10f, 0.78f, 0.12f, 0.34f, 0.70f); s.One(VehiclePart.BumperF, 0f, 0.38f, 2.30f, 0f, -0.05f, 1f, 0.52f, 0.36f, 0.45f);
            s.Pair(VehiclePart.Hood, VehiclePart.Hood, 0.36f, 0.82f, 1.56f, 0.03f, 1f, 0.12f, 0.92f, 0.55f, 0.52f); s.Pair(VehiclePart.FenderL, VehiclePart.FenderR, 0.80f, 0.82f, 1.55f, 0.50f, 0.87f, 0f, 0.16f, 0.50f, 0.65f);
            s.Pair(VehiclePart.FenderL, VehiclePart.FenderR, 0.88f, 0.60f, 1.55f, 1f, 0f, 0f, 0.54f, 0.74f, 0.62f); s.Pair(VehiclePart.WheelFL, VehiclePart.WheelFR, 0.87f, 0.30f, 1.365f, 1f, 0f, 0f, 0.30f, 0.62f, 0.52f); s.Pair(VehiclePart.WheelRL, VehiclePart.WheelRR, 0.87f, 0.30f, -1.365f, 1f, 0f, 0f, 0.30f, 0.62f, 0.52f);
            s.Pair(VehiclePart.DoorFL, VehiclePart.DoorFR, 0.89f, 0.62f, 0.26f, 1f, 0f, 0f, 0.58f, 0.76f, 0.64f); s.Pair(VehiclePart.DoorRL, VehiclePart.DoorRR, 0.89f, 0.62f, -0.62f, 1f, 0f, 0f, 0.50f, 0.76f, 0.64f); s.Pair(Fr, Fr, 0.86f, 0.26f, -0.10f, 1f, -0.20f, 0f, 0.24f, 0.62f, 0.50f);
            s.Pair(Bed, Bed, 0.88f, 0.64f, -1.78f, 1f, 0f, 0f, 0.62f, 0.74f, 0.62f);
            s.Pair(VehiclePart.GlassFL, VehiclePart.GlassFR, 0.76f, 1.15f, 0.20f, 0.90f, 0.43f, 0f, 0.29f, 0.62f, 0.72f); s.Pair(VehiclePart.GlassRL, VehiclePart.GlassRR, 0.76f, 1.15f, -0.58f, 0.90f, 0.43f, 0f, 0.27f, 0.62f, 0.72f); s.Pair(Fr, Fr, 0.72f, 1.16f, -1.12f, 0.82f, 0.42f, -0.30f, 0.17f, 0.60f, 0.70f); s.Pair(Fr, Fr, 0.63f, 1.40f, -0.20f, 0.60f, 0.80f, 0f, 0.17f, 0.50f, 0.75f);
            s.Pair(VehiclePart.Windshield, VehiclePart.Windshield, 0.32f, 1.19f, 0.66f, 0.07f, 0.84f, 0.54f, 0.50f, 0.34f, 0.50f); s.Pair(VehiclePart.Roof, VehiclePart.Roof, 0.28f, 1.45f, 0.00f, 0.05f, 1f, 0.05f, 0.35f, 0.60f, 0.72f); s.Pair(VehiclePart.Roof, VehiclePart.Roof, 0.28f, 1.44f, -0.58f, 0.05f, 1f, -0.05f, 0.31f, 0.60f, 0.68f);
            s.One(VehiclePart.RearGlass, 0f, 1.21f, -1.18f, 0f, 0.86f, -0.51f, 0.84f, 0.60f, 0.50f); s.Pair(Bed, Bed, 0.36f, 0.98f, -1.96f, 0.03f, 1f, -0.04f, 0.64f, 0.60f, 0.48f); s.Pair(VehiclePart.TaillampL, VehiclePart.TaillampR, 0.74f, 0.80f, -2.36f, 0.45f, 0f, -0.89f, 0.11f, 0.60f, 0.60f);
            s.Pair(VehiclePart.MirrorL, VehiclePart.MirrorR, 0.98f, 1.00f, 0.72f, 0f, 0f, 1f, 0.03f, 1.0f, 0.6f); s.Pair(VehiclePart.MirrorL, VehiclePart.MirrorR, 0.98f, 1.00f, 0.68f, 0f, 0f, -1f, 0.03f, 1.0f, 0.6f);
            d.Panels = Closed(s, 0.88f, 0.20f, -2.44f, 0.80f, 1.45f, 0f, -1.55f, 0.40f);

            d.HullCenter = new Vec3(0f, 0.82f, -0.08f); d.HullHalfExtents = new Vec3(0.89f, 0.63f, 2.40f);
            // Bumper corners, face, hood edge, screen base, roof corners, doors, sills, mirrors, boot, tail, belly.
            d.HullPoints = Mirrored(0.78f, 0.36f, 2.22f, 0.70f, 0.60f, 2.28f, 0.76f, 0.80f, 2.00f, 0.80f, 0.93f, 0.95f, 0.58f, 1.42f, 0.28f, 0.60f, 1.45f, -0.25f, 0.58f, 1.42f, -0.82f, 0.89f, 0.72f, 0.20f, 0.84f, 0.24f, 0.90f, 0.84f, 0.24f, -0.90f, 1.00f, 1.00f, 0.72f, 0.78f, 0.97f, -2.30f, 0.80f, 0.42f, -2.44f, 0.45f, 0.17f, 1.50f, 0.45f, 0.19f, -1.70f);
            d.Seats = new[]
            {
                Seat("Driver", VehiclePart.DoorFL, -0.37f, 0.55f, 0.02f, 0.62f, -0.05f, -1.40f, 0.20f, true), Seat("Front passenger", VehiclePart.DoorFR, 0.37f, 0.55f, 0.02f, 0.62f, -0.05f, 1.40f, 0.20f),
                Seat("Rear left", VehiclePart.DoorRL, -0.36f, 0.53f, -0.82f, 0.60f, -0.04f, -1.40f, -0.62f), Seat("Rear right", VehiclePart.DoorRR, 0.36f, 0.53f, -0.82f, 0.60f, -0.04f, 1.40f, -0.62f)
            };
            d.Slots = new[]
            {
                new GearSlotDef { Name = "Boot", Local = new Vec3(0f, 0.62f, -1.85f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe", ReachLocal = new Vec3(0f, 0f, -3.05f) },
                new GearSlotDef { Name = "Camera mount", Local = new Vec3(0.10f, 0.98f, 0.70f), HalfExtents = new Vec3(0.08f, 0.07f, 0.09f), Accepts = "camera", ReachLocal = new Vec3(1.40f, 0f, 0.20f) }
            };
        }
        static Stations SedanStations(VehicleDef d) => new Stations { HalfWidth = 0.89f, Sill = 0.28f, Belt = 0.94f, Hood = 0.88f, Roof = 1.46f, Deck = 0.98f, DeckFloor = 0.42f, FrontBumper = 2.33f, Nose = 2.24f, Cowl = 0.92f, RoofFront = 0.32f, Post = -0.20f, RearDoor = -1.00f, RoofRear = -0.86f, CabRear = -1.42f, Tail = -2.42f, RearBumper = -2.49f, Lamp = 0.66f };
        static HingeDef[] SedanHinges(VehicleDef d) => new[]
        {
            Door(VehiclePart.DoorFL, -1f, 0.85f, 0.78f, 0.74f, 0.94f, 0.95f, 30f), Door(VehiclePart.DoorFR, 1f, 0.85f, 0.78f, 0.74f, 0.94f, 0.95f, 30f), Door(VehiclePart.DoorRL, -1f, 0.85f, 0.78f, -0.21f, 0.80f, 0.95f, 25f), Door(VehiclePart.DoorRR, 1f, 0.85f, 0.78f, -0.21f, 0.80f, 0.95f, 25f),
            new HingeDef { Part = VehiclePart.Tailgate, Pivot = new Vec3(0f, 0.98f, -1.48f), Arm = new Vec3(0f, -0.02f, -0.46f), Outward = new Vec3(0f, 1f, -0.04f), MaxAngle = 1.35f, Area = 1.20f, Mass = 15f, Inertia = 4.4f, Detent1 = -1f, Detent2 = 1f, Grip = 40f, Balance = 0.90f },
            new HingeDef { Part = VehiclePart.Hood, Pivot = new Vec3(0f, 0.90f, 0.95f), Arm = new Vec3(0f, -0.07f, 0.60f), Outward = new Vec3(0f, 1f, 0.11f), MaxAngle = 0.90f, Area = 1.75f, Mass = 17f, Inertia = 8.5f, Detent1 = -1f, Detent2 = 1f, Grip = 60f, Balance = 0.20f }
        };
        static ShadeBox[] SedanShade(VehicleDef d) => new[] { new ShadeBox(VehiclePart.Frame, -0.70f, 0.28f, -1.15f, 0.70f, 1.44f, 0.45f), new ShadeBox(VehiclePart.Frame, -0.86f, 0.26f, -2.40f, 0.86f, 0.90f, 2.22f) };

        // ---------------------------------------------------------------- Bulwark: 6.10 x 2.32 x 2.38 m, nose at 3.02, tail at -3.08

        /// <summary>
        /// Interceptor: flat steel plates that lean inward, a wedge of a nose, narrow panes. High-sided and with much more area than the pickup, but six
        /// tonnes. The skirts and the lowered ride belong to Deployment; the plates below the sills are not part of the body here.
        /// </summary>
        static void BulwarkBody(VehicleDef d)
        {
            const VehiclePart Fr = VehiclePart.Frame, Bed = VehiclePart.Bed; var s = new Skin();
            s.One(Fr, 0f, 1.14f, 2.80f, 0f, 0.45f, 1f, 0.92f, 0.55f, 0.45f); s.Pair(VehiclePart.HeadlampL, VehiclePart.HeadlampR, 0.95f, 1.05f, 2.72f, 0.50f, 0.20f, 0.84f, 0.16f, 0.55f, 0.65f); s.One(VehiclePart.BumperF, 0f, 0.72f, 2.98f, 0f, -0.05f, 1f, 1.05f, 0.60f, 0.45f);
            s.Pair(VehiclePart.Hood, VehiclePart.Hood, 0.48f, 1.44f, 2.05f, 0.03f, 1f, 0.20f, 1.12f, 0.55f, 0.55f); s.Pair(VehiclePart.FenderL, VehiclePart.FenderR, 1.13f, 1.02f, 2.05f, 1f, 0.12f, 0f, 1.15f, 0.80f, 0.68f);
            s.Pair(VehiclePart.WheelFL, VehiclePart.WheelFR, 1.12f, 0.42f, 1.95f, 1f, 0f, 0f, 0.42f, 0.70f, 0.55f); s.Pair(VehiclePart.WheelRL, VehiclePart.WheelRR, 1.12f, 0.42f, -1.95f, 1f, 0f, 0f, 0.42f, 0.70f, 0.55f);
            s.Pair(VehiclePart.DoorFL, VehiclePart.DoorFR, 1.13f, 1.05f, 0.70f, 1f, 0.12f, 0f, 1.02f, 0.80f, 0.68f); s.Pair(VehiclePart.DoorRL, VehiclePart.DoorRR, 1.13f, 1.05f, -0.40f, 1f, 0.12f, 0f, 1.02f, 0.80f, 0.68f); s.Pair(Bed, Bed, 1.13f, 1.05f, -2.02f, 1f, 0.12f, 0f, 1.95f, 0.80f, 0.68f); s.Pair(Fr, Fr, 1.10f, 0.56f, 0.10f, 1f, -0.30f, 0f, 0.55f, 0.68f, 0.50f);
            s.Pair(VehiclePart.GlassFL, VehiclePart.GlassFR, 0.98f, 1.84f, 0.65f, 0.94f, 0.34f, 0f, 0.30f, 0.70f, 0.72f); s.Pair(VehiclePart.GlassRL, VehiclePart.GlassRR, 0.98f, 1.84f, -0.40f, 0.94f, 0.34f, 0f, 0.28f, 0.70f, 0.72f); s.Pair(Fr, Fr, 0.98f, 1.86f, -1.60f, 0.94f, 0.34f, 0f, 1.35f, 0.70f, 0.72f); s.Pair(Fr, Fr, 0.98f, 1.95f, 0.10f, 0.94f, 0.34f, 0f, 0.72f, 0.70f, 0.72f);
            s.Pair(VehiclePart.Windshield, VehiclePart.Windshield, 0.42f, 1.90f, 1.08f, 0.05f, 0.62f, 0.78f, 0.52f, 0.62f, 0.52f); s.Pair(VehiclePart.Roof, VehiclePart.Roof, 0.42f, 2.33f, 0.20f, 0.05f, 1f, 0.03f, 0.88f, 0.65f, 0.78f); s.Pair(VehiclePart.Roof, VehiclePart.Roof, 0.42f, 2.31f, -1.40f, 0.05f, 1f, -0.03f, 1.55f, 0.65f, 0.72f);
            s.One(VehiclePart.RearGlass, 0f, 1.90f, -2.62f, 0f, 0.42f, -0.91f, 0.36f, 0.66f, 0.55f); s.One(Fr, 0f, 1.85f, -2.66f, 0f, 0.42f, -0.91f, 0.95f, 0.66f, 0.55f); s.Pair(VehiclePart.TaillampL, VehiclePart.TaillampR, 1.02f, 1.10f, -3.00f, 0.30f, 0f, -0.95f, 0.08f, 0.60f, 0.60f);
            s.Pair(VehiclePart.MirrorL, VehiclePart.MirrorR, 1.26f, 1.75f, 1.22f, 0f, 0f, 1f, 0.05f, 1.0f, 0.6f); s.Pair(VehiclePart.MirrorL, VehiclePart.MirrorR, 1.26f, 1.75f, 1.18f, 0f, 0f, -1f, 0.05f, 1.0f, 0.6f);
            d.Panels = Closed(s, 1.10f, 0.50f, -3.02f, 1.12f, 1.95f, 0f, -2.05f, 0.55f);

            d.HullCenter = new Vec3(0f, 1.42f, -0.03f); d.HullHalfExtents = new Vec3(1.15f, 0.92f, 3.05f);
            d.HullPoints = Mirrored(1.02f, 0.56f, 2.90f, 0.98f, 0.92f, 3.00f, 0.95f, 1.32f, 2.70f, 1.08f, 1.52f, 1.40f, 0.86f, 2.28f, 0.72f, 0.88f, 2.33f, -0.40f, 0.86f, 2.28f, -2.30f, 1.14f, 1.10f, 0.40f, 1.14f, 1.10f, -1.60f, 1.10f, 0.50f, 1.05f, 1.10f, 0.50f, -1.05f, 1.28f, 1.75f, 1.20f, 1.06f, 1.48f, -2.98f, 1.04f, 0.58f, -3.05f);
            d.Seats = new[]
            {
                Seat("Driver", VehiclePart.DoorFL, -0.48f, 1.12f, 0.42f, 0.66f, -0.04f, -1.75f, 0.70f, true), Seat("Observer", VehiclePart.DoorFR, 0.48f, 1.12f, 0.42f, 0.66f, -0.04f, 1.75f, 0.70f),
                Seat("Instruments, left", VehiclePart.DoorRL, -0.46f, 1.12f, -0.62f, 0.66f, -0.04f, -1.75f, -0.40f), Seat("Instruments, right", VehiclePart.DoorRR, 0.46f, 1.12f, -0.62f, 0.66f, -0.04f, 1.75f, -0.40f)
            };
            d.Slots = new[]
            {
                new GearSlotDef { Name = "Probe rack, left", Local = new Vec3(-0.45f, 0.98f, -2.35f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe", ReachLocal = new Vec3(-0.50f, 0f, -3.65f) }, new GearSlotDef { Name = "Probe rack, right", Local = new Vec3(0.45f, 0.98f, -2.35f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe", ReachLocal = new Vec3(0.50f, 0f, -3.65f) },
                new GearSlotDef { Name = "Turret camera", Local = new Vec3(0f, 2.40f, -0.60f), HalfExtents = new Vec3(0.12f, 0.12f, 0.12f), Accepts = "camera", ReachLocal = new Vec3(1.75f, 0f, -0.40f) }, new GearSlotDef { Name = "Roof station", Local = new Vec3(0f, 2.40f, -1.70f), HalfExtents = new Vec3(0.18f, 0.32f, 0.18f), Accepts = "weather_station", ReachLocal = new Vec3(-1.75f, 0f, -1.40f) }
            };
        }
        static Stations BulwarkStations(VehicleDef d) => new Stations { HalfWidth = 1.14f, Sill = 0.55f, Belt = 1.58f, Hood = 1.52f, Roof = 2.34f, Deck = 1.60f, DeckFloor = 0.92f, FrontBumper = 3.02f, Nose = 2.86f, Cowl = 1.36f, RoofFront = 0.78f, Post = 0.15f, RearDoor = -0.95f, RoofRear = -2.35f, CabRear = -2.60f, Tail = -3.00f, RearBumper = -3.08f, Lamp = 1.08f };
        static HingeDef[] BulwarkHinges(VehicleDef d) => new[]
        {
            Door(VehiclePart.DoorFL, -1f, 1.09f, 1.35f, 1.22f, 1.04f, 1.45f, 135f), Door(VehiclePart.DoorFR, 1f, 1.09f, 1.35f, 1.22f, 1.04f, 1.45f, 135f), Door(VehiclePart.DoorRL, -1f, 1.09f, 1.35f, 0.12f, 1.04f, 1.45f, 135f), Door(VehiclePart.DoorRR, 1f, 1.09f, 1.35f, 0.12f, 1.04f, 1.45f, 135f),
            new HingeDef { Part = VehiclePart.Hood, Pivot = new Vec3(0f, 1.52f, 1.38f), Arm = new Vec3(0f, -0.13f, 0.66f), Outward = new Vec3(0f, 1f, 0.20f), MaxAngle = 0.85f, Area = 2.2f, Mass = 85f, Inertia = 52f, Detent1 = -1f, Detent2 = 1f, Grip = 300f, Balance = 0.75f }
        };
        static ShadeBox[] BulwarkShade(VehicleDef d) => new[] { new ShadeBox(VehiclePart.Frame, -0.98f, 0.55f, -2.60f, 0.98f, 2.30f, 0.90f), new ShadeBox(VehiclePart.Frame, -1.10f, 0.55f, -3.00f, 1.10f, 1.50f, 2.80f) };
    }
}
