using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Where a part sits on the body, for finding what a hit landed on. Cover is how much bodywork, in metres, a blunt hit must crush to reach it.</summary>
    internal struct PartBox
    {
        public VehiclePart Part; public Vec3 Min, Max; public float Cover;
        public float Distance(in Vec3 p) { float x = Outside(p.X, Min.X, Max.X), y = Outside(p.Y, Min.Y, Max.Y), z = Outside(p.Z, Min.Z, Max.Z); return System.MathF.Sqrt(x * x + y * y + z * z); }
        static float Outside(float v, float lo, float hi) => v < lo ? lo - v : v > hi ? v - hi : 0f;
    }

    /// <summary>What a part takes before it shows, J of a blunt hit; what finishes it; how much worse a sharp hit is; and what a new one costs fitted.</summary>
    internal struct PartTrait { public float Start, Ruin, Sharp, Price; public string Name; public PartTrait(string name, float start, float ruin, float sharp, float price) { Name = name; Start = start; Ruin = ruin; Sharp = sharp; Price = price; } }

    /// <summary>Lengthwise and height stations of a body, m, from which the part boxes are laid out.</summary>
    internal struct Stations
    {
        public float HalfWidth, Sill, Belt, Hood, Roof, Deck, DeckFloor;
        public float FrontBumper, Nose, Cowl, RoofFront, Post, RearDoor, RoofRear, CabRear, Tail, RearBumper, Lamp;
    }

    public static partial class VehicleDefs
    {
        internal static Stations StationsOf(VehicleDef d)
        {
            if (d.Model == "calder_sedan") return SedanStations(d); if (d.Model == "bulwark_6") return BulwarkStations(d);
            return new Stations { HalfWidth = 1.00f, Sill = 0.50f, Belt = 1.29f, Hood = 1.27f, Roof = 1.92f, Deck = 1.345f, DeckFloor = 0.85f, FrontBumper = 2.93f, Nose = 2.70f, Cowl = 1.26f, RoofFront = 0.55f, Post = 0.10f, RearDoor = -0.80f, RoofRear = -0.98f, CabRear = -1.09f, Tail = -2.93f, RearBumper = -3.07f, Lamp = 0.98f };
        }

        internal static PartBox[] PartBoxes(VehicleDef d)
        {
            Stations s = StationsOf(d); var o = new List<PartBox>(48); float w = s.HalfWidth;
            void Box(VehiclePart part, float x0, float x1, float y0, float y1, float z0, float z1, float cover = 0f) => o.Add(new PartBox { Part = part, Min = new Vec3(x0, y0, z0), Max = new Vec3(x1, y1, z1), Cover = cover });
            void Sides(VehiclePart left, VehiclePart right, float x0, float x1, float y0, float y1, float z0, float z1, float cover = 0f) { Box(left, -x1, -x0, y0, y1, z0, z1, cover); Box(right, x0, x1, y0, y1, z0, z1, cover); }
            Box(VehiclePart.Hood, -w * 0.80f, w * 0.80f, s.Hood - 0.14f, s.Hood + 0.03f, s.Cowl, s.Nose - 0.08f); Box(VehiclePart.Roof, -w * 0.68f, w * 0.68f, s.Roof - 0.07f, s.Roof + 0.02f, s.RoofRear, s.RoofFront);
            Box(VehiclePart.Windshield, -w * 0.74f, w * 0.74f, s.Belt, s.Roof - 0.06f, s.RoofFront, s.Cowl); Box(VehiclePart.RearGlass, -w * 0.64f, w * 0.64f, s.Belt + 0.07f, s.Roof - 0.07f, s.CabRear, s.RoofRear + 0.02f);
            Sides(VehiclePart.DoorFL, VehiclePart.DoorFR, w * 0.88f, w * 1.02f, s.Sill, s.Belt, s.Post, s.Cowl - 0.06f); Sides(VehiclePart.DoorRL, VehiclePart.DoorRR, w * 0.88f, w * 1.02f, s.Sill, s.Belt, s.RearDoor, s.Post);
            Sides(VehiclePart.GlassFL, VehiclePart.GlassFR, w * 0.74f, w * 0.94f, s.Belt + 0.01f, s.Roof - 0.13f, s.Post + 0.04f, s.Cowl - 0.32f); Sides(VehiclePart.GlassRL, VehiclePart.GlassRR, w * 0.74f, w * 0.94f, s.Belt + 0.01f, s.Roof - 0.13f, s.RearDoor + 0.04f, s.Post - 0.04f);
            Sides(VehiclePart.FenderL, VehiclePart.FenderR, w * 0.80f, w * 1.02f, s.Sill, s.Hood - 0.04f, s.Cowl - 0.04f, s.Nose - 0.12f); Box(VehiclePart.Bed, -w, w, s.Sill, s.Deck, s.Tail + 0.04f, s.CabRear);
            Box(VehiclePart.Tailgate, -w * 0.76f, w * 0.76f, s.DeckFloor - 0.02f, s.Deck, s.Tail - 0.04f, s.Tail + 0.06f); Box(VehiclePart.BumperF, -w, w, 0.42f, 0.78f, s.Nose - 0.12f, s.FrontBumper); Box(VehiclePart.BumperR, -w, w, 0.42f, 0.78f, s.RearBumper, s.Tail + 0.02f);
            Sides(VehiclePart.MirrorL, VehiclePart.MirrorR, w * 0.99f, w * 1.24f, s.Belt - 0.10f, s.Belt + 0.17f, s.Cowl - 0.42f, s.Cowl - 0.20f);
            Sides(VehiclePart.HeadlampL, VehiclePart.HeadlampR, w * 0.66f, w * 0.99f, s.Lamp - 0.12f, s.Lamp + 0.12f, s.Nose - 0.24f, s.Nose + 0.02f); Sides(VehiclePart.TaillampL, VehiclePart.TaillampR, w * 0.77f, w * 1.0f, s.Lamp - 0.12f, s.Lamp + 0.28f, s.Tail - 0.03f, s.Tail + 0.08f);
            Box(VehiclePart.Radiator, -w * 0.60f, w * 0.60f, 0.52f, s.Hood - 0.16f, s.Nose - 0.24f, s.Nose - 0.06f, 0.10f); Box(VehiclePart.Engine, -0.36f, 0.36f, 0.45f, s.Hood - 0.12f, s.Cowl + 0.10f, s.Nose - 0.42f, 0.30f);
            Box(VehiclePart.Transmission, -0.24f, 0.24f, 0.32f, 0.62f, -0.10f, s.Cowl + 0.05f, 0.30f); Box(VehiclePart.Electrics, w * 0.42f, w * 0.80f, s.Hood - 0.45f, s.Hood - 0.14f, s.Cowl + 0.45f, s.Cowl + 0.85f, 0.20f);
            Box(VehiclePart.FuelTank, -w * 0.78f, -w * 0.30f, 0.32f, 0.58f, s.CabRear - 0.20f, s.Post, 0.16f);
            float front = d.Wheels[0].HubLocal.Z, rear = d.Wheels[d.Wheels.Length - 1].HubLocal.Z, r = d.Wheels[0].Radius, x = System.MathF.Abs(d.Wheels[0].HubLocal.X), half = d.Wheels[0].Width * 0.5f;
            Box(VehiclePart.Steering, -x + 0.12f, x - 0.12f, r - 0.14f, r + 0.08f, front - 0.28f, front + 0.22f, 0.22f);
            Sides(VehiclePart.WheelFL, VehiclePart.WheelFR, x - half, x + half + 0.03f, 0f, r * 1.9f, front - r * 0.92f, front + r * 0.92f); Sides(VehiclePart.WheelRL, VehiclePart.WheelRR, x - half, x + half + 0.03f, 0f, r * 1.9f, rear - r * 0.92f, rear + r * 0.92f);
            Box(VehiclePart.RoofStation, -0.20f, 0.20f, s.Roof + 0.02f, s.Roof + 0.70f, s.RoofRear + 0.32f, s.RoofRear + 0.72f); Box(VehiclePart.LightBar, -w * 0.55f, w * 0.55f, s.Roof + 0.01f, s.Roof + 0.12f, s.RoofFront - 0.40f, s.RoofFront - 0.12f);
            Box(VehiclePart.Antenna, w * 0.82f, w * 0.88f, s.Hood, s.Hood + 0.75f, s.Cowl + 0.05f, s.Cowl + 0.12f); Box(VehiclePart.ProbeRack, -w * 0.74f, w * 0.74f, s.DeckFloor, s.DeckFloor + 0.40f, s.Tail + 0.22f, s.Tail + 0.95f, 0.05f);
            Box(VehiclePart.Frame, -w * 0.90f, w * 0.90f, 0.36f, s.Belt, s.Tail, s.Nose, 0.12f);
            return o.ToArray();
        }

        /// <summary>
        /// Indexed by VehiclePart. Glass: laminated screens craze from a few joules and give way near the 90 to 150 J of the ball and headform tests in
        /// UN R43; tempered side glass is whole or gone. Prices are for a used half-ton with fitted parts.
        /// </summary>
        static readonly PartTrait[] Traits =
        {
            new PartTrait("Frame", 5000f, 90000f, 0.0f, 3200f), new PartTrait("Hood", 18f, 2600f, 0.3f, 640f), new PartTrait("Roof", 30f, 12000f, 0.2f, 2400f), new PartTrait("Windscreen", 9f, 190f, 1.4f, 380f), new PartTrait("Rear glass", 16f, 34f, 1.6f, 290f),
            new PartTrait("Front left door", 25f, 5200f, 0.3f, 900f), new PartTrait("Front right door", 25f, 5200f, 0.3f, 900f), new PartTrait("Rear left door", 25f, 4800f, 0.3f, 820f), new PartTrait("Rear right door", 25f, 4800f, 0.3f, 820f),
            new PartTrait("Front left window", 14f, 30f, 1.6f, 210f), new PartTrait("Front right window", 14f, 30f, 1.6f, 210f), new PartTrait("Rear left window", 14f, 30f, 1.6f, 200f), new PartTrait("Rear right window", 14f, 30f, 1.6f, 200f),
            new PartTrait("Left fender", 20f, 2200f, 0.3f, 410f), new PartTrait("Right fender", 20f, 2200f, 0.3f, 410f), new PartTrait("Bed", 60f, 9000f, 0.2f, 1800f), new PartTrait("Tailgate", 40f, 4200f, 0.2f, 720f), new PartTrait("Front bumper", 250f, 9000f, 0.0f, 560f), new PartTrait("Rear bumper", 250f, 8000f, 0.0f, 430f),
            new PartTrait("Left mirror", 8f, 70f, 0.4f, 140f), new PartTrait("Right mirror", 8f, 70f, 0.4f, 140f), new PartTrait("Left headlamp", 14f, 130f, 0.8f, 230f), new PartTrait("Right headlamp", 14f, 130f, 0.8f, 230f), new PartTrait("Left tail lamp", 9f, 70f, 0.8f, 110f), new PartTrait("Right tail lamp", 9f, 70f, 0.8f, 110f),
            new PartTrait("Radiator", 160f, 3000f, 2.6f, 520f), new PartTrait("Engine", 3500f, 45000f, 0.2f, 4200f), new PartTrait("Transmission", 3500f, 40000f, 0.1f, 2900f), new PartTrait("Steering", 1100f, 12000f, 0.0f, 680f), new PartTrait("Wiring and battery", 700f, 8000f, 0.4f, 540f), new PartTrait("Fuel tank", 900f, 9000f, 1.0f, 610f),
            new PartTrait("Front left wheel", 900f, 14000f, 0.0f, 270f), new PartTrait("Front right wheel", 900f, 14000f, 0.0f, 270f), new PartTrait("Rear left wheel", 900f, 14000f, 0.0f, 270f), new PartTrait("Rear right wheel", 900f, 14000f, 0.0f, 270f),
            new PartTrait("Roof station", 22f, 260f, 0.3f, 950f), new PartTrait("Light bar", 22f, 280f, 0.4f, 320f), new PartTrait("Antenna", 3f, 25f, 0.2f, 45f), new PartTrait("Probe rack", 120f, 2500f, 0.1f, 380f)
        };
        internal static ref readonly PartTrait TraitOf(VehiclePart p) => ref Traits[(int)p];
    }
}
