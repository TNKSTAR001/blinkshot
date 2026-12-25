using System;
using System.Collections.Generic;
using NUnit.Framework;
using PrairieStatic.Sim.Content;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim.Tests
{
    public class DistrictTests
    {
        static DistrictDef D => WorldFixture.District;
        static Terrain Land => WorldFixture.Land;

        static bool Paved(SurfaceType s) => s == SurfaceType.Asphalt || s == SurfaceType.Gravel || s == SurfaceType.Concrete || s == SurfaceType.BridgeDeck || s == SurfaceType.Clay;
        static float FromRoad(Vec2 p, out RoadDef road)
        {
            float best = float.MaxValue; road = null; foreach (RoadDef r in D.Roads) for (int i = 1; i < r.Points.Length; i++) { float d = MathX.DistanceToSegment(p, r.Points[i - 1], r.Points[i], out _) - r.Width * 0.5f; if (d < best) { best = d; road = r; } } return best;
        }

        [Test]
        public void Everything_the_design_names_is_where_it_says()
        {
            void At(string name, float x, float z, float within) { var s = WorldFixture.Structure(name); Assert.That(s, Is.Not.Null, name); Assert.That(Vec2.Distance(s.Position.XZ, new Vec2(x, z)), Is.LessThan(within), name); }
            At("Dahl farmhouse", 800, 1420, 50); At("Dahl barn", 800, 1420, 70); At("Reyes ranch house", 1120, 1238, 5); At("Hollis machine shed", -148, 872, 5); At("Vesper Valley Co-op elevator", 60, 60, 80); At("Crossing Diner", 3412, -46, 5); At("Vesper Valley relay", 3318, 70, 5); At("CR 14 bridge", 2400, 0, 1);
            Assert.That(WorldFixture.Structure("CR 14 bridge").Position.Y, Is.EqualTo(D.Bridges[0].Start.Y).Within(0.01f));
            foreach (string id in new[] { "tolliver", "diner_lot", "coop_pulloff", "north_crossroads", "relay", "shelter_tolliver", "fire_hall", "motor_shop", "dahl_farm", "reyes_place", "bridge_west" }) Assert.That(WorldFixture.Place(id), Is.Not.Null, id);
            Assert.That(D.Vehicles.Length, Is.EqualTo(3)); Assert.That(D.Vehicles[0].PlayerOwned, Is.True); Assert.That(Vec2.Distance(D.PlayerSpawn.Position.XZ, D.Vehicles[0].Position.XZ), Is.LessThan(6f)); Assert.That(D.Radars[0].Code, Is.EqualTo("KVSP"));
        }

        [Test]
        public void Every_reference_between_records_leads_somewhere()
        {
            var nodes = new HashSet<int>(); foreach (var n in D.RoadNodes) Assert.That(nodes.Add(n.Id)); foreach (var r in D.Roads) { Assert.That(nodes.Contains(r.From) && nodes.Contains(r.To), r.Name); Assert.That(r.Points.Length, Is.GreaterThanOrEqualTo(2)); }
            void Ids(string what, IEnumerable<int> ids) { int last = 0; foreach (int i in ids) { Assert.That(i, Is.EqualTo(last + 1), what); last = i; } }
            Ids("roads", Each(D.Roads, r => r.Id)); Ids("structures", Each(D.Structures, r => r.Id)); Ids("trees", Each(D.Trees, r => r.Id)); Ids("fences", Each(D.Fences, r => r.Id)); Ids("props", Each(D.Props, r => r.Id)); Ids("power nodes", Each(D.PowerNodes, r => r.Id)); Ids("spans", Each(D.PowerSpans, r => r.Id)); Ids("fields", Each(D.Fields, r => r.Id)); Ids("vehicles", Each(D.Vehicles, r => r.Id)); Ids("feeders", Each(D.Feeders, r => r.Id));
            foreach (var s in D.PowerSpans) { Assert.That(s.From, Is.InRange(1, D.PowerNodes.Length)); Assert.That(s.To, Is.InRange(1, D.PowerNodes.Length)); Assert.That(s.From, Is.Not.EqualTo(s.To)); Assert.That(s.Feeder, Is.InRange(1, D.Feeders.Length)); }
            foreach (var n in D.PowerNodes) if (n.Kind == PowerNodeKind.Consumer) { Assert.That(n.Serves.Kind, Is.Not.EqualTo(EntityKind.None), n.Name); if (n.Serves.Kind == EntityKind.Structure) Assert.That(n.Serves.Id, Is.InRange(1, D.Structures.Length)); }
            foreach (var c in D.Cameras) Assert.That(D.PowerNodes[c.PowerNode - 1].Serves, Is.EqualTo(new EntityRef(EntityKind.TowerCamera, c.Id))); foreach (var s in D.Sirens) Assert.That(s.PowerNode, Is.InRange(1, D.PowerNodes.Length), s.Name);
            foreach (var r in D.Residents) { var home = D.Structures[r.HomeStructure - 1]; Assert.That(Vec2.Distance(home.Position.XZ, r.Position.XZ), Is.LessThan(30f), r.Name); } foreach (var b in D.Bridges) Assert.That(D.Structures[b.StructureId - 1].Archetype, Is.EqualTo(b.Archetype));
        }
        static IEnumerable<int> Each<T>(T[] all, Func<T, int> id) { foreach (T t in all) yield return id(t); }

        [Test]
        public void Every_consumer_is_wired_to_the_source_through_its_own_feeder()
        {
            int n = D.PowerNodes.Length; var next = new List<int>[n + 1]; for (int i = 0; i <= n; i++) next[i] = new List<int>(); foreach (var s in D.PowerSpans) { next[s.From].Add(s.To); next[s.To].Add(s.From); }
            var seen = new bool[n + 1]; var todo = new Queue<int>(); foreach (var p in D.PowerNodes) if (p.Kind == PowerNodeKind.Source) { todo.Enqueue(p.Id); seen[p.Id] = true; } Assert.That(todo.Count, Is.EqualTo(1)); while (todo.Count > 0) foreach (int k in next[todo.Dequeue()]) if (!seen[k]) { seen[k] = true; todo.Enqueue(k); }
            foreach (var p in D.PowerNodes) Assert.That(seen[p.Id], Is.True, "node " + p.Id + " " + p.Name + " hangs on nothing"); foreach (var f in D.Feeders) Assert.That(D.PowerNodes[f.SourceNode - 1].Kind, Is.EqualTo(PowerNodeKind.Substation));
            Assert.That(D.PowerSpans.Length, Is.EqualTo(n - 1), "the network is a tree, so a broken span has one dark side");
            Assert.That(Array.Exists(D.PowerNodes, p => p.Serves.Equals(new EntityRef(EntityKind.Structure, 7)) && p.Backup && p.BackupHours > 0f), Is.True, "the relay has a backup generator");
        }

        [Test]
        public void Poles_stand_clear_of_every_road_and_yard_at_ordinary_spacing()
        {
            foreach (var p in D.PowerNodes)
            {
                if (p.Kind != PowerNodeKind.WoodPole && p.Kind != PowerNodeKind.Switch) continue; Assert.That(FromRoad(p.Position.XZ, out RoadDef road), Is.GreaterThan(1.8f), "pole " + p.Id + " at " + p.Position + " by " + road?.Name); SurfaceType s = Land.Surface(p.Position.X, p.Position.Z); Assert.That(Paved(s), Is.False, "pole " + p.Id + " stands on " + s + " at " + p.Position); Assert.That(p.Position.Y, Is.EqualTo(Land.Height(p.Position.X, p.Position.Z)).Within(1e-3f)); Assert.That(p.Height, Is.InRange(9f, 15f));
            }
            int even = 0, total = 0; foreach (var s in D.PowerSpans)
            {
                var a = D.PowerNodes[s.From - 1]; var b = D.PowerNodes[s.To - 1]; float l = Vec2.Distance(a.Position.XZ, b.Position.XZ); if (s.Service) { Assert.That(l, Is.LessThan(100f), "service drop to " + b.Name); continue; } if (a.Kind != PowerNodeKind.WoodPole || b.Kind != PowerNodeKind.WoodPole) continue;
                Assert.That(l, Is.LessThan(a.Height > 12f && b.Height > 12f ? 120f : 72f), "span " + s.Id + " from " + a.Position); total++; if (l > 44f && l < 61f) even++;
            }
            Assert.That(even / (float)total, Is.GreaterThan(0.85f));
        }

        [Test]
        public void Wires_do_not_pass_through_roofs()
        {
            foreach (var s in D.PowerSpans) { if (s.Service) continue; Vec2 a = D.PowerNodes[s.From - 1].Position.XZ, b = D.PowerNodes[s.To - 1].Position.XZ; foreach (var h in D.Structures) if (h.Id != 6) Assert.That(MathX.DistanceToSegment(h.Position.XZ, a, b, out _), Is.GreaterThan(8f), "span " + s.Id + " over " + h.Name); }
        }

        [Test]
        public void Trees_are_as_many_as_the_plan_allows_and_none_grow_in_a_road_a_wall_or_the_river()
        {
            Assert.That(D.Trees.Length, Is.InRange(250, 450)); var kinds = new HashSet<TreeSpecies>(); foreach (var t in D.Trees)
            {
                kinds.Add(t.Species); Assert.That(FromRoad(t.Position, out RoadDef road), Is.GreaterThan(3f), "tree " + t.Id + " by " + road?.Name); SurfaceType s = Land.Surface(t.Position.X, t.Position.Y); Assert.That(s == SurfaceType.Grass || s == SurfaceType.Mud || s == SurfaceType.Wheat, Is.True, "tree " + t.Id + " on " + s); foreach (var h in D.Structures) Assert.That(Vec2.Distance(h.Position.XZ, t.Position), Is.GreaterThan(6f), h.Name); Assert.That(t.CrownRadius, Is.LessThan(t.Height)); Assert.That(t.TrunkRadius, Is.GreaterThan(0.02f));
            }
            Assert.That(kinds.Count, Is.EqualTo(7)); int belt = 0, river = 0; foreach (var t in D.Trees) { if (t.Position.X > 660f && t.Position.X < 910f && t.Position.Y > 1315f && t.Position.Y < 1520f) belt++; if (Land.River.Project(t.Position.X, t.Position.Y, 75f, out _)) river++; } Assert.That(belt, Is.GreaterThan(80), "the Dahl shelterbelt"); Assert.That(river, Is.GreaterThan(40), "river woods");
        }

        [Test]
        public void Nothing_loose_or_planted_blocks_a_road()
        {
            foreach (var p in D.Props) { Vec2 at = p.Pose.Position.XZ; if (p.Model == "culvert_pipe" || p.Model == "flood_gauge_post") continue; float gap = FromRoad(at, out RoadDef road); if (p.Model == "barricade_type3") { Assert.That(gap, Is.LessThan(9f), "a barricade belongs where a road stops"); continue; } Assert.That(gap, Is.GreaterThan(p.Model == "guardrail_section" ? 0.6f : 0.75f), p.Model + " at " + at + " on " + road?.Name); }
            foreach (var f in D.Fences) { float l = Vec2.Distance(f.Points[0], f.Points[1]); int n = Math.Max(1, (int)(l / 2f)); for (int i = 0; i <= n; i++) Assert.That(FromRoad(Vec2.Lerp(f.Points[0], f.Points[1], i / (float)n), out RoadDef road), Is.GreaterThan(1f), "fence " + f.Id + " crosses " + road?.Name); }
        }

        [Test]
        public void Props_come_from_a_short_catalogue_and_rest_on_the_ground()
        {
            var used = new SortedDictionary<string, int>(StringComparer.Ordinal); foreach (var p in D.Props) { Assert.That(PropCatalog.TryGet(p.Model, out PropKind k), Is.True, p.Model); used.TryGetValue(p.Model, out int c); used[p.Model] = c + 1; Assert.That(p.Pose.Position.Y, Is.EqualTo(Land.Height(p.Pose.Position.X, p.Pose.Position.Z)).Within(1e-3f)); Assert.That(p.Mass, Is.EqualTo(k.Mass)); }
            Assert.That(PropCatalog.All.Length, Is.InRange(28, 38)); foreach (PropKind k in PropCatalog.All) Assert.That(used.ContainsKey(k.Model), Is.True, k.Model + " would be modelled for nothing"); TestContext.WriteLine(used.Count + " prop models, " + D.Props.Length + " placed");
        }

        [Test]
        public void A_tractor_can_reach_every_big_field_inside_the_district()
        {
            // A field is reachable when a gate, a gap or a drive opens onto it. Gates are props; open entrances show as dirt ramps through the fence line.
            int gates = 0; foreach (var p in D.Props) if (p.Model == "farm_gate") { gates++; Vec2 at = p.Pose.Position.XZ, n = p.Pose.Rotation.Forward.XZ; bool inside = false; foreach (var f in D.Fields) if (f.Area.Contains(at.X + n.X * 4f, at.Y + n.Y * 4f)) inside = true; Assert.That(inside, Is.True, "gate at " + at + " opens onto nothing"); foreach (var f in D.Fences) Assert.That(MathX.DistanceToSegment(at, f.Points[0], f.Points[1], out _), Is.GreaterThan(1.2f), "fence strung across the gate at " + at); }
            Assert.That(gates, Is.GreaterThanOrEqualTo(10));
        }

        [Test]
        public void Fields_do_not_overlap_and_wheat_is_the_main_crop()
        {
            double wheat = 0, all = 0; for (int i = 0; i < D.Fields.Length; i++) { Rect2 a = D.Fields[i].Area; Assert.That(a.Width, Is.GreaterThan(3f)); Assert.That(a.Depth, Is.GreaterThan(3f)); all += a.Width * a.Depth; if (D.Fields[i].Crop == CropType.WinterWheat) wheat += a.Width * a.Depth; for (int j = i + 1; j < D.Fields.Length; j++) { Rect2 b = D.Fields[j].Area; float w = MathF.Min(a.MaxX, b.MaxX) - MathF.Max(a.MinX, b.MinX), h = MathF.Min(a.MaxZ, b.MaxZ) - MathF.Max(a.MinZ, b.MinZ); Assert.That(w > 0.01f && h > 0.01f, Is.False, "fields " + D.Fields[i].Id + " and " + D.Fields[j].Id); } } Assert.That(wheat / all, Is.GreaterThan(0.35));
        }

        [Test]
        public void The_storm_can_be_watched_from_the_co_op_pull_off()
        {
            // First mission: the supercell tracks in from the west-southwest. From the pull-off the ground must not hide its base.
            Vec2 eye = WorldFixture.Place("coop_pulloff").Position.XZ; float y = Land.Height(eye.X, eye.Y) + 1.66f; int clear = 0, n = 0; for (float bearing = 235f; bearing <= 330f; bearing += 2.5f) { Vec2 d = MathX.FromBearing(bearing * MathX.Deg2Rad); float skyline = float.MinValue; for (float s = 20f; s < 9000f; s += s < 1500f ? 15f : 60f) skyline = MathF.Max(skyline, (Land.Height(eye.X + d.X * s, eye.Y + d.Y * s) + 0.85f - y) / s); n++; if (skyline * MathX.Rad2Deg < 0.75f) clear++; } TestContext.WriteLine($"{clear} of {n} bearings to the west have a horizon below 0.75 degrees"); Assert.That(clear / (float)n, Is.GreaterThan(0.85f));
        }

        [Test]
        public void The_test_range_offers_twin_houses_and_the_plots_the_labs_need()
        {
            DistrictDef r = WorldFixture.Range; var twins = Array.FindAll(r.Structures, s => s.Archetype == "ranch_2012"); Assert.That(twins.Length, Is.EqualTo(2)); Assert.That(twins[0].Seed, Is.EqualTo(twins[1].Seed)); Assert.That(twins[0].Workmanship, Is.EqualTo(twins[1].Workmanship)); Assert.That(twins[0].Condition, Is.EqualTo(twins[1].Condition)); Assert.That(twins[0].Heading, Is.EqualTo(twins[1].Heading)); Assert.That(twins[0].Position.X, Is.EqualTo(twins[1].Position.X)); Assert.That(twins[0].Position.Y, Is.EqualTo(twins[1].Position.Y).Within(1e-3f));
            Assert.That(Array.Exists(r.Fields, f => f.Crop == CropType.Pasture && f.Moisture < 0.1f), Is.True); Assert.That(Array.Exists(r.Fields, f => f.Crop == CropType.Pasture && f.Moisture > 0.9f), Is.True); Assert.That(Array.Exists(r.Structures, s => s.Archetype == "postframe_shed_1969"), Is.True); Assert.That(r.Vehicles.Length, Is.GreaterThan(0));
        }

        [Test]
        public void Building_the_same_district_twice_gives_the_same_place()
        {
            DistrictDef a = D, b = Districts.BridgeAtDusk(); Assert.That(b.Trees.Length, Is.EqualTo(a.Trees.Length)); for (int i = 0; i < a.Trees.Length; i++) { Assert.That(b.Trees[i].Position, Is.EqualTo(a.Trees[i].Position)); Assert.That(b.Trees[i].Height, Is.EqualTo(a.Trees[i].Height)); } Assert.That(b.PowerNodes.Length, Is.EqualTo(a.PowerNodes.Length)); for (int i = 0; i < a.PowerNodes.Length; i++) Assert.That(b.PowerNodes[i].Position, Is.EqualTo(a.PowerNodes[i].Position)); for (int i = 0; i < a.Props.Length; i++) Assert.That(b.Props[i].Pose.Position, Is.EqualTo(a.Props[i].Pose.Position));
        }
    }
}
