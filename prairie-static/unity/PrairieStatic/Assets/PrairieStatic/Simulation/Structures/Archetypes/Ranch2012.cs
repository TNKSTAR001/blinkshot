using System;

namespace PrairieStatic.Sim
{
    internal static partial class Archetypes
    {
        /// <summary>
        /// Single-storey slab house, 18.3 x 8.1 m, built 2012: 2x4 walls with OSB, brick veneer in front and vinyl elsewhere, factory trusses at
        /// 0.61 m held by hurricane clips, OSB deck, two-car garage at the left end of the front. The garage has no ceiling, so its door guards
        /// the roof above it. An inner bathroom without outside walls is the shelter.
        /// </summary>
        public static StructureBlueprint Ranch2012()
        {
            const float L = 18.3f, D = 8.1f, slab = 0.15f, sill = 0.038f, plate = 2.62f, y0 = slab + sill, hx = L * 0.5f, hz = D * 0.5f, garage = -3.05f, hall = 2.6f;
            var b = new ArchetypeBuilder { DamageIndicator = 2, EdgeStrip = 0.95f, MeanRoofHeight = 3.55f, ConstructionQuality = 0.15f, FloorLevel = slab };
            int g = b.Room("Garage", new Vec3(-hx + 0.1f, slab, -hz + 0.1f), new Vec3(garage, plate, hz - 0.1f), 0.05f, 166f);
            int living = b.Room("Living room and kitchen", new Vec3(garage, slab, -hz + 0.1f), new Vec3(hall, plate, hz - 0.1f), 0.03f);
            int beds = b.Room("Bedrooms", new Vec3(hall, slab, -hz + 0.1f), new Vec3(hx - 0.1f, plate, hz - 0.1f), 0.03f);
            int bath = b.Room("Inner bathroom", new Vec3(hall, slab, -1.9f), new Vec3(5.0f, plate, 0.1f), 0f);
            int attic = b.Room("Attic", new Vec3(garage, plate, -hz), new Vec3(hx, 4.4f, hz), 0.02f, 95f, attic: true);
            int RoomAt(float x) => x < garage ? g : x < hall ? living : beds;

            int ground = b.Box("Slab", ComponentKind.Foundation, MaterialKind.Concrete, new Vec3(-hx, -0.45f, -hz), new Vec3(hx, slab, hz), 53000f, "slab");
            int ledge = b.Box("{F} brick ledge", ComponentKind.Foundation, MaterialKind.Concrete, new Vec3(-hx - 0.023f, -0.45f, hz), new Vec3(hx + 0.023f, 0.05f, hz + 0.115f), 2600f, "slab");
            int stoop = b.Box("{F} step", ComponentKind.Foundation, MaterialKind.Concrete, new Vec3(-2.75f, -0.1f, hz + 0.115f), new Vec3(-1.05f, 0.11f, hz + 1.25f), 900f, "slab");
            foreach (int f in new[] { ground, ledge, stoop }) b.Join(f, -1, new JointSpec(ConnectionKind.Gravity, 4000f, 4000f), Vec3.Zero, Vec3.Up);

            // ---- walls. U runs to the right for someone inside looking out: front u = x, back u = -x, right u = -z, left u = z.
            WallOpening Window(string name, float u, float w, float sillY, float h, string style = "window-double-hung") => new WallOpening { Name = name, U = u, Width = w, Sill = slab + sillY, Height = h, Style = style, Strength = 1.05f, Breach = 85f, Hail = 52f };
            WallOpening Door(string name, float u) => new WallOpening { Name = name, U = u, Width = 0.96f, Sill = slab, Height = 2.08f, Kind = ComponentKind.Door, Material = MaterialKind.StructuralSteel, Style = "door-panel lites=0", Strength = 2.3f, Fixing = ConnectionKind.HingeLatch, SwingsIn = true, Thickness = 0.1f, AreaMass = 17f, Leak = 0.0022f };
            WallSpec Side(string face, Vec3 n, float plane, float half) => new WallSpec
            {
                Name = face + " wall", SheathName = face + " sheathing", CladName = face + " siding", Normal = n, Plane = plane, U0 = -half, U1 = half, Y0 = y0, Y1 = plate, SheathY0 = slab - 0.02f, SheathY1 = plate, CladY0 = slab - 0.03f, CladY1 = plate, LeakPerArea = 0.00008f, CladStrength = 0.8f
            };
            const float depth = ArchetypeBuilder.Depth2x4 + ArchetypeBuilder.Drywall, osb = 0.011f, vinyl = 0.012f;

            WallSpec front = Side("{F}", Vec3.Forward, hz, hx); front.Room = (u, y) => RoomAt(u); front.SheathReach = osb; front.CladReach = osb + vinyl; front.CladY0 = 0.05f; front.CladY1 = 2.5f; front.CladName = "{F} brick";
            front.CladMaterial = MaterialKind.Brick; front.CladStyle = "brick-veneer"; front.CladThickness = 0.092f + 0.012f; front.CladMass = 175f; front.CladStrength = 1.9f; front.CladFixing = ConnectionKind.Strap; front.CladBase = ledge; front.Breaks = new[] { garage, hall, 6.0f };
            front.Openings.Add(new WallOpening { Name = "{F} garage door", U = -6.1f, Width = 4.88f, Sill = slab, Height = 2.13f, Kind = ComponentKind.GarageDoor, Material = MaterialKind.CorrugatedSteel, Style = "garage-sectional rows=4 cols=8 lites=1", Strength = 0.92f, Fixing = ConnectionKind.GarageTrack, Thickness = 0.05f, AreaMass = 10f, Behind = true, Leak = 0.0045f, Hail = 75f });
            front.Openings.Add(Door("{F} door", -1.9f)); front.Openings.Add(Window("Living room window", 0.75f, 2.1f, 0.75f, 1.35f, "window-picture panes=3")); front.Openings.Add(Window("{F} bedroom window", 4.4f, 1.2f, 0.85f, 1.25f)); front.Openings.Add(Window("{F} corner bedroom window", 7.4f, 1.2f, 0.85f, 1.25f));
            WallSpec back = Side("{B}", -Vec3.Forward, hz, hx); back.Room = (u, y) => RoomAt(-u); back.SheathReach = osb; back.CladReach = osb + vinyl; back.CladY1 = 2.5f; back.Breaks = new[] { -garage, -hall, -6.0f };
            back.Openings.Add(Window("Kitchen window", 1.75f, 1.2f, 1.1f, 1.0f, "window-slider")); back.Openings.Add(new WallOpening { Name = "Patio door", U = -0.95f, Width = 1.83f, Sill = slab, Height = 2.05f, Kind = ComponentKind.Door, Material = MaterialKind.Glass, Style = "door-glass-slider", Strength = 1.6f, Fixing = ConnectionKind.GlazingFrame, Thickness = 0.11f, AreaMass = 26f, Leak = 0.0025f, Breach = 95f, Hail = 60f });
            back.Openings.Add(Window("{B} bedroom window", -7.2f, 1.5f, 0.85f, 1.25f, "window-slider")); back.Openings.Add(Window("Garage window", 6.4f, 0.9f, 1.1f, 0.9f, "window-slider"));
            WallSpec right = Side("{R}", Vec3.Right, hx, hz - depth); right.Room = (u, y) => beds; right.SheathReach = depth; right.CladReach = depth + osb; right.Openings.Add(Window("{R} bedroom window", 1.9f, 1.2f, 0.85f, 1.25f));
            WallSpec left = Side("{L}", -Vec3.Right, hx, hz - depth); left.Room = (u, y) => g; left.SheathReach = depth; left.CladReach = depth + osb; WallOpening service = Door("Garage service door", -2.3f); service.Width = 0.9f; service.Style = "door-panel lites=1"; left.Openings.Add(service);
            WallResult wf = b.Wall(front), wb = b.Wall(back), wr = b.Wall(right), wl = b.Wall(left);

            var bolt = new JointSpec(ConnectionKind.AnchorBolt, 25f, 13f); var nailing = new JointSpec(ConnectionKind.CommonNail, 14f, 12f); var corner = new JointSpec(ConnectionKind.CommonNail, 8f, 14f, 0.25f);
            b.Sills(wf, ground, "{F} sill plate", sill, ArchetypeBuilder.Depth2x4, bolt, 1.83f, nailing); b.Sills(wb, ground, "{B} sill plate", sill, ArchetypeBuilder.Depth2x4, bolt, 1.83f, nailing); b.Sills(wr, ground, "{R} sill plate", sill, ArchetypeBuilder.Depth2x4, bolt, 1.83f, nailing); b.Sills(wl, ground, "{L} sill plate", sill, ArchetypeBuilder.Depth2x4, bolt, 1.83f, nailing);
            b.Corner(wr, false, wf, true, corner); b.Corner(wr, true, wb, false, corner); b.Corner(wl, true, wf, false, corner); b.Corner(wl, false, wb, true, corner);

            // ---- roof
            var roof = new GableRoofSpec
            {
                Length = L, Depth = D, PlateY = plate, Pitch = 5f / 12f, EaveOverhang = 4.88f / MathF.Sqrt(1f + 25f / 144f) - hz, RakeOverhang = 0.61f, Rows = 4, TrussStyle = "truss-fink", EndTrussStyle = "truss-gable", Room = x => x < garage ? g : attic, RidgeLeak = 0.09f,
                Bearing = (x, side) => side > 0 ? wf.FrameAt(x, plate) : wb.FrameAt(-x, plate), HeelJoint = new JointSpec(ConnectionKind.HurricaneClip, 6f, 3.4f), CoverStyle = "shingles-architectural", CoverStrength = 0.62f, CoverVariability = 0.17f, DeckLine = new JointSpec(ConnectionKind.CommonNail, 1.35f, 2.4f, 0.35f)
            };
            GableRoofResult top = b.GableRoof(roof); b.Eaves(roof, top, front.OuterFace, back.OuterFace, 3, true, true, 0.42f, 1.1f);
            var gable = new[] { new ArchetypeBuilder.GableLayer { Name = "gable sheathing", Kind = ComponentKind.Gable, Material = MaterialKind.Osb, Style = "osb", Inner = 0f, Thickness = osb, AreaMass = 7f, Strength = 3.4f, Fixing = ConnectionKind.CommonNail }, new ArchetypeBuilder.GableLayer { Name = "gable siding", Kind = ComponentKind.Siding, Material = MaterialKind.VinylSiding, Style = "lap-siding exposure=0.1", Inner = osb, Thickness = vinyl, AreaMass = 2.6f, Strength = 1.6f, Fixing = ConnectionKind.CommonNail, SideReach = osb } };
            var endNails = new JointSpec(ConnectionKind.CommonNail, 4.5f, 9f, 0.25f);
            for (int end = 1; end >= -1; end -= 2)
            {
                int truss = top.Trusses[end > 0 ? top.Trusses.Length - 1 : 0]; b.GableEnd(roof, end, end > 0 ? "{R}" : "{L}", gable, null, u => truss, end > 0 ? attic : g, 0.03f); WallResult w = end > 0 ? wr : wl; float x = end * (hx - 0.045f);
                for (int k = 0; k < 4; k++) { float z = MathX.Lerp(-hz + 0.9f, hz - 0.9f, k / 3f); b.Join(truss, w.FrameAt(end > 0 ? -z : z, plate), endNails, new Vec3(x, plate, z), Vec3.Up); }
                // braces that hold the gable upright against the third truss in
                int inner = top.Trusses[end > 0 ? top.Trusses.Length - 4 : 3]; float xi = top.TrussX[end > 0 ? top.Trusses.Length - 4 : 3];
                for (int s = 1; s >= -1; s -= 2)
                {
                    Vec3 p = new Vec3(x - end * 0.05f, plate + 0.1f, s * 1.45f), q = new Vec3(xi, roof.ChordTop(1.45f) - 0.17f, s * 1.45f), d = q - p; float len = d.Length;
                    int brace = b.Part((end > 0 ? "{R}" : "{L}") + " gable brace, " + (s > 0 ? "{f}" : "{b}") + " side", ComponentKind.Brace, MaterialKind.Softwood, (p + q) * 0.5f, Quat.LookRotation(Vec3.Cross(d, Vec3.Up), Vec3.Cross(Vec3.Cross(d, Vec3.Up), d)), new Vec3(len * 0.5f, 0.045f, 0.019f), len * 2f, "board");
                    b.Join(brace, truss, new JointSpec(ConnectionKind.CommonNail, 1.6f, 2.2f), p, d * end); b.Join(brace, inner, new JointSpec(ConnectionKind.CommonNail, 1.6f, 2.2f), q, -d * end);
                }
            }

            // gypsum board on the truss between garage and house keeps fire, and wind, out of the attic
            {
                int t = top.NearestTruss(garage); float x = top.TrussX[t] + 0.026f, h0 = plate + 0.005f, rise = roof.ApexY - h0 - 0.02f, span = rise / roof.Pitch; var tri = new System.Collections.Generic.List<Vec2> { new Vec2(-span, h0), new Vec2(span, h0), new Vec2(0f, h0 + rise) }; var mid = new Vec2(0f, h0 + rise * 0.5f); float area = ArchetypeBuilder.PolygonArea(tri, out Vec2 c);
                int stop = b.Part("Garage attic wall", ComponentKind.InteriorWall, MaterialKind.Drywall, new Vec3(x, mid.Y, 0f), ArchetypeBuilder.Facing(-Vec3.Right), new Vec3(span, rise * 0.5f, 0.0063f), area * 9f, "board" + ComponentStyle.Outline(tri, mid)); b.ExposeInterior(stop, area); b.Close(stop, attic, area * 0.8f, 0.02f, g);
                for (int s = 1; s >= -1; s -= 2) b.Join(stop, top.Trusses[t], new JointSpec(ConnectionKind.Screw, 0.7f * area, 1.2f * area, 0.6f), new Vec3(top.TrussX[t] + 0.019f, c.Y, s * 1.4f), Vec3.Right);
            }

            // ---- ceilings, and the stiffness their board gives the bottom chords
            var ceilings = new int[4]; string[] names = { "Living room ceiling, {f} half", "Living room ceiling, {b} half", "Bedroom ceiling, {f} half", "Bedroom ceiling, {b} half" };
            for (int i = 0; i < 4; i++)
            {
                bool bed = i >= 2, frontHalf = (i & 1) == 0; float x0 = bed ? hall : garage + 0.06f, x1 = bed ? hx - depth : hall, z0 = frontHalf ? 0f : -hz + depth, z1 = frontHalf ? hz - depth : 0f, area = (x1 - x0) * (z1 - z0);
                ceilings[i] = b.Flat(names[i], ComponentKind.Ceiling, MaterialKind.Drywall, new Vec3(x0, plate - 0.0125f, z0), new Vec3(x1, plate - 0.0005f, z1), area * 15f, "ceiling-board"); b[ceilings[i]].FuelLoad = 60f;
                b.ExposeInterior(ceilings[i], area); b.Close(ceilings[i], bed ? beds : living, area * 0.9f, 0.012f, attic); int picked = 0; for (int t = 0; t < top.TrussX.Length; t++) if (top.TrussX[t] > x0 + 0.1f && top.TrussX[t] < x1 - 0.1f) picked++;
                int step = Math.Max(1, picked / 4), count = 0; for (int t = 0; t < top.TrussX.Length; t++) if (top.TrussX[t] > x0 + 0.1f && top.TrussX[t] < x1 - 0.1f && count++ % step == step / 2) b.Join(ceilings[i], top.Trusses[t], new JointSpec(ConnectionKind.Screw, 1.7f * area * step / picked, 1.6f * area * step / picked, 0.5f), new Vec3(top.TrussX[t], plate, (z0 + z1) * 0.5f), -Vec3.Up);
            }
            for (int t = 0; t + 1 < top.Trusses.Length; t++)
            {
                float x = (top.TrussX[t] + top.TrussX[t + 1]) * 0.5f; bool inHouse = x > garage + 0.1f; int half = t & 1, provider = !inHouse ? -1 : x > hall ? ceilings[2 + half] : ceilings[half];
                b.Join(top.Trusses[t + 1], top.Trusses[t], inHouse ? new JointSpec(ConnectionKind.Screw, 8f, 7f, 0.4f) : new JointSpec(ConnectionKind.CommonNail, 0.9f, 1.1f, 0.05f), new Vec3(x, plate + 0.02f, half == 0 ? 1.4f : -1.4f), Vec3.Right, inHouse ? JointRole.Skin : JointRole.Lateral, provider);
            }

            // ---- inside. A hall runs from the living room to the bedrooms, with the inner bathroom behind it.
            var toe = new JointSpec(ConnectionKind.CommonNail, 4f, 9f, 0.35f, 0f, 3f); var butt = new JointSpec(ConnectionKind.CommonNail, 4.5f, 4.5f, 0f, 0f, 5f); var lapped = new JointSpec(ConnectionKind.CommonNail, 8f, 10f, 0.3f, 0f, 4f); const float t114 = 0.114f, h = t114 * 0.5f, head = slab + 2.05f, bathBack = -1.9f, hallBack = 0.1f, hallFront = 1.15f, bathRight = 5.0f, corner2 = 6.0f; float roofline = plate - 0.013f, zi = hz - depth, xi2 = hx - depth;
            int Inner(string name, float x0, float z0, float x1, float z1, int f2, int b2) => b.Partition(name, new Vec2(x0, z0), new Vec2(x1, z1), slab, roofline, t114, ground, f2, b2, toe);
            int Over(string name, float x0, float z0, float x1, float z1, int l2, int r2, int f2, int b2) => b.Doorway(name, new Vec2(x0, z0), new Vec2(x1, z1), head, roofline, t114, l2, r2, f2, b2, butt);
            void Prop(int wall, int against, float x, float z, Vec3 axis) => b.Join(wall, against, b[against].Kind == ComponentKind.InteriorWall ? lapped : butt, new Vec3(x, 1.7f, z), axis, JointRole.Lateral);
            void Top(int wall, float x, float z) { int t = top.NearestTruss(x); b.Join(wall, top.Trusses[t], new JointSpec(ConnectionKind.CommonNail, 2.6f, 4.5f, 0.3f, 0f, 8f), new Vec3(top.TrussX[t], roofline, z), -Vec3.Up, JointRole.Lateral); }

            // a partition listed from low to high z has its +Z face toward -x; low to high x has it toward +z
            int fireB = Inner("Garage wall, {b} half", garage, -zi, garage, -0.4f, g, living), fireF = Inner("Garage wall, {f} half", garage, 0.55f, garage, zi, g, living);
            int entryHead = Over("Garage wall over the entry door", garage, -0.4f, garage, 0.55f, fireB, fireF, g, living); b[entryHead].LeakArea = 0f;
            int entry = b.Part("Garage entry door", ComponentKind.Door, MaterialKind.Hardwood, new Vec3(garage, slab + 1.025f, 0.075f), ArchetypeBuilder.Facing(-Vec3.Right), new Vec3(0.475f, 1.025f, 0.055f), 34f, "door-panel lites=0"); b.ExposeInterior(entry, 1.95f); b.Close(entry, living, 1.95f, 0.012f, g);
            b.Join(entry, fireF, new JointSpec(ConnectionKind.HingeLatch, 2.6f, 2.4f), new Vec3(garage, slab + 1.02f, 0.55f), Vec3.Right); b.Join(entry, fireB, new JointSpec(ConnectionKind.HingeLatch, 1.9f, 2f), new Vec3(garage, slab + 1.02f, -0.4f), Vec3.Right);
            int hallB = Inner("Living room wall, {b} part", hall, -zi, hall, bathBack - h, living, beds), bathL = Inner("Bathroom wall, {l} side", hall, bathBack - h, hall, hallBack + h, living, bath), hallF = Inner("Living room wall, {f} part", hall, hallFront - h, hall, zi, living, beds);
            int hallHead = Over("Wall over the hall", hall, hallBack + h, hall, hallFront - h, bathL, hallF, living, beds);
            int bathB = Inner("Bathroom wall, {b} side", hall + h, bathBack, bathRight + h, bathBack, bath, beds), bathR = Inner("Bathroom wall, {r} side", bathRight, bathBack + h, bathRight, hallBack + h, bath, beds), bathF = Inner("Bathroom wall, hall side", hall + h, hallBack, bathRight - h - 0.85f, hallBack, beds, bath);
            int bathHead = Over("Wall over the bathroom door", bathRight - h - 0.85f, hallBack, bathRight - h, hallBack, bathF, bathR, beds, bath);
            int divF = Inner("Corner bedroom wall", corner2, hallBack + h + 0.9f, corner2, zi, beds, beds), divB = Inner("Bedroom partition", corner2 - h, hallBack, xi2, hallBack, beds, beds); int cornerHead = Over("Wall over the corner bedroom door", corner2, hallBack + h, corner2, hallBack + h + 0.9f, divB, divF, beds, beds), backHead = Over("Wall over the {b} bedroom door", bathRight + h, hallBack, corner2 - h, hallBack, bathR, divB, beds, beds);
            int bedF = Inner("{F} bedroom wall", hall + h, hallFront, corner2 - h - 0.85f, hallFront, beds, beds), bedHead = Over("Wall over the {f} bedroom door", corner2 - h - 0.85f, hallFront, corner2 - h, hallFront, bedF, divF, beds, beds);
            // partitions prop the outside walls and one another
            Prop(fireF, wf.FrameAt(garage, 1.5f), garage, zi, -Vec3.Forward); Prop(fireB, wb.FrameAt(-garage, 1.5f), garage, -zi, Vec3.Forward); Prop(hallF, wf.FrameAt(hall, 1.5f), hall, zi, -Vec3.Forward); Prop(hallB, wb.FrameAt(-hall, 1.5f), hall, -zi, Vec3.Forward);
            Prop(divF, wf.FrameAt(corner2, 1.5f), corner2, zi, -Vec3.Forward); Prop(divB, wr.FrameAt(-hallBack, 1.5f), xi2, hallBack, -Vec3.Right); Prop(bathB, bathL, hall + h, bathBack, Vec3.Right); Prop(bathF, bathL, hall + h, hallBack, Vec3.Right); Prop(bathR, bathB, bathRight, bathBack + h, Vec3.Forward); Prop(bathL, bathB, hall, bathBack, Vec3.Forward); Prop(bathL, bathF, hall, hallBack, -Vec3.Forward); Prop(bedF, hallF, hall + h, hallFront, Vec3.Right); Prop(hallB, bathL, hall, bathBack - h, -Vec3.Forward);
            Top(fireF, garage, 2.3f); Top(fireB, garage, -2.2f); Top(hallF, hall, 2.6f); Top(hallB, hall, -3f); Top(bathL, hall, -0.9f); Top(bathB, 3.8f, bathBack); Top(bathF, 3.4f, hallBack); Top(bathR, bathRight, -0.9f); Top(divF, corner2, 2.6f); Top(divB, 7.6f, hallBack); Top(bedF, 3.9f, hallFront);

            Furnish(b, ground, living, "Kitchen counter", MaterialKind.Hardwood, new Vec3(-2.95f, slab, -zi), new Vec3(-0.35f, slab + 0.92f, -zi + 0.62f), 160f, "counter", 2.2f);
            Furnish(b, ground, living, "Refrigerator", MaterialKind.StructuralSteel, new Vec3(-2.95f, slab, -zi + 0.72f), new Vec3(-2.2f, slab + 1.75f, -zi + 1.5f), 110f, "fridge", 0.15f);
            Furnish(b, ground, living, "Sofa", MaterialKind.Fabric, new Vec3(-0.5f, slab, 2.5f), new Vec3(1.7f, slab + 0.85f, 3.45f), 60f, "sofa", 0.1f); Furnish(b, ground, living, "Dining table", MaterialKind.Hardwood, new Vec3(0.3f, slab, -2.6f), new Vec3(1.7f, slab + 0.75f, -1.7f), 38f, "table", 0.05f);
            Furnish(b, ground, beds, "{F} bed", MaterialKind.Fabric, new Vec3(2.75f, slab, 1.95f), new Vec3(4.65f, slab + 0.6f, 3.4f), 70f, "bed", 0.1f); Furnish(b, ground, beds, "Corner bed", MaterialKind.Fabric, new Vec3(7.0f, slab, 1.9f), new Vec3(8.5f, slab + 0.6f, 3.85f), 70f, "bed", 0.1f); Furnish(b, ground, beds, "{B} bed", MaterialKind.Fabric, new Vec3(6.6f, slab, -3.85f), new Vec3(8.4f, slab + 0.6f, -1.8f), 85f, "bed", 0.1f);
            Furnish(b, ground, bath, "Bathtub", MaterialKind.StructuralSteel, new Vec3(2.7f, slab, -1.8f), new Vec3(4.25f, slab + 0.5f, -1.05f), 95f, "tub", 3f); Furnish(b, ground, g, "Water heater", MaterialKind.StructuralSteel, new Vec3(-3.85f, slab, -3.75f), new Vec3(-3.3f, slab + 1.55f, -3.2f), 190f, "water-heater", 0.8f);

            StructureBlueprint p2 = b.Build("ranch_2012", "Ranch house, 2012", "Wood frame on slab: anchor bolts, hurricane clips, OSB sheathing, brick veneer front, attached two-car garage", 2012, "1/2-family residence", new Vec2(L, D), plate, roof.ApexY);
            p2.Archetype.EntryLocal = new Vec3(-1.9f, slab, hz + 0.9f); p2.Archetype.ShelterLocal = new Vec3(4.55f, slab, -1.2f); return p2;
        }

        /// <summary>Loose or lightly fixed contents. They stay when the walls go until the wind reaches them.</summary>
        internal static int Furnish(ArchetypeBuilder b, int floor, int room, string name, MaterialKind material, Vec3 min, Vec3 max, float mass, string style, float holdKn)
        {
            int id = b.Box(name, ComponentKind.Furnishing, material, min, max, mass, style); Vec3 s = max - min; b.ExposeInterior(id, MathF.Max(s.X, s.Z) * s.Y); b.Close(id, room, 0f, 0f, room);
            b.Join(id, floor, new JointSpec(holdKn > 1f ? ConnectionKind.Screw : ConnectionKind.Gravity, holdKn, MathF.Max(holdKn, mass * 9.81f * 0.0005f), MathF.Min(s.X, s.Z) * 0.45f), new Vec3((min.X + max.X) * 0.5f, min.Y, (min.Z + max.Z) * 0.5f), Vec3.Up); return id;
        }
    }
}
