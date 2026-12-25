using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class LightningTests
    {
        static StormCellState Cell(float perMinute, float groundPerMinute, StormMode mode = StormMode.Classic) => new StormCellState
        {
            Id = 1, Seed = 77, Mode = mode, Phase = StormPhase.Mesocyclone, Intensity = 0.8f, BaseHeight = 1100f, TopHeight = 14000f, UpdraftRadius = 2600f, UpdraftSpeed = 45f, Tilt = new Vec2(0.15f, 0.12f),
            AnvilOffset = new Vec2(16000f, 9000f), AnvilRadius = 22000f, AnvilDepth = 2600f, CoreOffset = new Vec2(3500f, 5200f), CoreBearing = 0.9f, CoreHalfLength = 6000f, CoreHalfWidth = 2600f,
            FlankBearing = 3.9f, FlankLength = 7000f, FlashRate = perMinute, GroundFlashRate = groundPerMinute
        };
        static LightningSystem Create(SimContext ctx) { var l = new LightningSystem(); ctx.Lightning = l; l.Init(ctx); return l; }
        static LightningSystem Storm(ulong seed, float seconds, StormCellState cell, out SimContext ctx) { ctx = TestWorld.Create(seed); ((StubWeather)ctx.Weather).CellList.Add(cell); var l = Create(ctx); TestWorld.Run(ctx, seconds, l); return l; }
        static LightningFlash Flash(FlashKind kind, uint seed, Vec3 origin, Vec3 end, bool positive = false, float kA = 30f)
        {
            var f = new LightningFlash { Id = 1, Kind = kind, Seed = seed, Origin = origin, End = end, Positive = positive, PeakCurrentKa = kA, CellId = 1 }; FlashWaveform.Shape(ref f); return f;
        }
        static LightningFlash GroundFlash(uint seed, float lean = 900f) => Flash(FlashKind.CloudToGround, seed, new Vec3(lean, 6200f, -0.4f * lean), Vec3.Zero);
        static bool Same(List<ChannelSegment> a, List<ChannelSegment> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!a[i].A.Equals(b[i].A) || !a[i].B.Equals(b[i].B) || a[i].Width != b[i].Width || a[i].Brightness != b[i].Brightness || a[i].Generation != b[i].Generation) return false; return true;
        }
        static float Angle(Vec3 a, Vec3 b) => MathF.Acos(MathX.Clamp(Vec3.Dot(a.Normalized, b.Normalized), -1f, 1f)) * MathX.Rad2Deg;

        // ------------------------------------------------------------ channel

        [Test]
        public void The_same_flash_is_drawn_the_same_everywhere()
        {
            var one = new LightningSystem(); var two = new LightningSystem(); var a = new List<ChannelSegment>(); var b = new List<ChannelSegment>(); LightningFlash f = GroundFlash(5);
            one.BuildChannel(f, a); two.BuildChannel(GroundFlash(99), b); two.BuildChannel(Flash(FlashKind.AnvilCrawler, 3, new Vec3(0, 11000, 0), new Vec3(15000, 11000, 4000)), b); two.BuildChannel(f, b);
            Assert.That(Same(a, b), "a channel depends only on its flash, not on what was drawn before it"); one.BuildChannel(GroundFlash(6), b); Assert.That(Same(a, b), Is.False, "another seed gives another shape");
        }

        [Test]
        public void Channels_connect_their_ends_and_stay_within_the_segment_budget()
        {
            var sys = new LightningSystem(); var s = new List<ChannelSegment>();
            for (uint seed = 1; seed <= 40; seed++)
                foreach (FlashKind kind in new[] { FlashKind.CloudToGround, FlashKind.IntraCloud, FlashKind.CloudToCloud, FlashKind.AnvilCrawler })
                {
                    Vec3 a = kind == FlashKind.CloudToGround ? new Vec3(700, 6000, -500) : kind == FlashKind.AnvilCrawler ? new Vec3(0, 10800, 0) : new Vec3(0, 6000, 0);
                    Vec3 b = kind == FlashKind.CloudToGround ? new Vec3(40, 12, 60) : kind == FlashKind.AnvilCrawler ? new Vec3(14000, 10700, 5000) : kind == FlashKind.IntraCloud ? new Vec3(900, 9700, 300) : new Vec3(7000, 5800, 2500);
                    sys.BuildChannel(Flash(kind, seed, a, b), s); string label = kind + " seed " + seed; Assert.That(s.Count, Is.InRange(60, LightningChannel.MaxSegments), label);
                    int main = 0; while (main < s.Count && s[main].Generation == 0) main++; Assert.That(main, Is.GreaterThan(20), label); Assert.That(Vec3.Distance(s[0].A, a), Is.LessThan(0.5f), label);
                    if (kind == FlashKind.CloudToGround) Assert.That(Vec3.Distance(s[main - 1].B, b), Is.LessThan(0.5f), label + " must touch what it struck");
                    for (int i = 0; i < s.Count; i++)
                    {
                        Assert.That(s[i].A.IsFinite && s[i].B.IsFinite, label); Assert.That(s[i].Width, Is.InRange(0f, 6f), label); Assert.That(s[i].Brightness, Is.InRange(0f, 3f), label); if (kind == FlashKind.CloudToGround) Assert.That(MathF.Min(s[i].A.Y, s[i].B.Y), Is.GreaterThan(b.Y - 0.5f), label + " went underground");
                        if (i > 0 && i < main && kind == FlashKind.CloudToGround) Assert.That(Vec3.Distance(s[i].A, s[i - 1].B), Is.LessThan(0.01f), label + " has a gap");
                    }
                }
        }

        [Test]
        public void Ground_flashes_are_crooked_and_their_branches_reach_downward_and_thin_out()
        {
            var sys = new LightningSystem(); var s = new List<ChannelSegment>(); float kinks = 0, path = 0, direct = 0, down = 0, branch = 0; int turns = 0; var width = new float[4]; var bright = new float[4]; var count = new int[4]; var forks = new List<float>();
            for (uint seed = 1; seed <= 30; seed++)
            {
                LightningFlash f = GroundFlash(seed); sys.BuildChannel(f, s); direct += Vec3.Distance(f.Origin, f.End);
                for (int i = 0; i < s.Count; i++)
                {
                    Vec3 d = s[i].B - s[i].A; int g = Math.Min(3, s[i].Generation); width[g] += s[i].Width; bright[g] += s[i].Brightness; count[g]++;
                    if (g == 0) { path += d.Length; if (i > 0 && s[i - 1].Generation == 0) { kinks += Angle(d, s[i - 1].B - s[i - 1].A); turns++; } continue; }
                    branch++; if (d.Y < 0) down++;
                    if (g == 1 && s[i - 1].B.Equals(s[i].A) == false) for (int m = 0; m < s.Count && s[m].Generation == 0; m++) if (s[m].A.Equals(s[i].A)) { forks.Add(Angle(d, s[m].B - s[m].A)); break; }
                }
            }
            Assert.That(kinks / turns, Is.InRange(12f, 30f), "mean change of direction between steps, degrees"); Assert.That(path / direct, Is.InRange(1.05f, 1.5f), "length of the channel over the straight line");
            Assert.That(down / branch, Is.GreaterThan(0.85f), "branches of a negative flash point down"); Assert.That(count[1], Is.GreaterThan(0)); Assert.That(count[2], Is.GreaterThan(0));
            for (int g = 1; g < 3; g++) { Assert.That(width[g] / count[g], Is.LessThan(0.75f * width[g - 1] / count[g - 1]), "width of generation " + g); Assert.That(bright[g] / count[g], Is.LessThan(0.8f * bright[g - 1] / count[g - 1]), "brightness of generation " + g); }
            forks.Sort(); Assert.That(forks.Count, Is.GreaterThan(100)); Assert.That(forks[forks.Count / 2], Is.InRange(20f, 60f), "median branch angle"); Assert.That(forks[forks.Count / 10], Is.GreaterThan(8f));
        }

        [Test]
        public void Anvil_crawlers_spread_sideways_under_the_anvil()
        {
            var sys = new LightningSystem(); var s = new List<ChannelSegment>();
            for (uint seed = 1; seed <= 12; seed++)
            {
                Vec3 a = new Vec3(0, 11000, 0), b = new Vec3(18000, 11000, 0); sys.BuildChannel(Flash(FlashKind.AnvilCrawler, seed, a, b), s); float left = 0, right = 0, low = float.MaxValue, high = 0;
                foreach (var c in s) { left = MathF.Min(left, c.B.Z); right = MathF.Max(right, c.B.Z); low = MathF.Min(low, c.B.Y); high = MathF.Max(high, c.B.Y); }
                Assert.That(right - left, Is.GreaterThan(5000f), "seed " + seed); Assert.That(right, Is.GreaterThan(900f)); Assert.That(left, Is.LessThan(-900f)); Assert.That(high - low, Is.LessThan(0.45f * (right - left)), "a crawler is flat, seed " + seed);
            }
        }

        // ------------------------------------------------------------ how often and what kind

        [Test]
        public void Flash_counts_follow_the_rates_of_the_storm()
        {
            int total = 0, ground = 0; const float minutes = 15f;
            for (ulong seed = 1; seed <= 6; seed++) { LightningSystem l = Storm(seed, minutes * 60f, Cell(18f, 4.5f), out _); foreach (var f in l.Flashes) { total++; if (f.Kind == FlashKind.CloudToGround) ground++; } }
            // 90 minutes at 18 a minute. Bunched arrivals scatter about 1.6 times as much as independent ones, so 5 standard deviations is about 20 %.
            Assert.That(total / (6f * minutes), Is.InRange(18f * 0.85f, 18f * 1.15f)); Assert.That(ground / (6f * minutes), Is.InRange(4.5f * 0.75f, 4.5f * 1.25f));
        }

        [Test]
        public void Flashes_come_in_bunches_with_lulls_between_them()
        {
            LightningSystem l = Storm(3, 1200f, Cell(12f, 3f), out _); int n = l.Flashes.Count - 1, quick = 0; double sum = 0, sq = 0, longest = 0;
            for (int i = 0; i < n; i++) { double gap = l.Flashes[i + 1].Time - l.Flashes[i].Time; Assert.That(gap, Is.GreaterThanOrEqualTo(0)); sum += gap; sq += gap * gap; if (gap < 1.0) quick++; longest = Math.Max(longest, gap); }
            double mean = sum / n, cv = Math.Sqrt(sq / n - mean * mean) / mean; Assert.That(cv, Is.InRange(1.05, 1.9), "spread of the gaps over their mean; 0 is a metronome, 1 is pure chance"); Assert.That(quick / (double)n, Is.GreaterThan(0.25)); Assert.That(longest, Is.GreaterThan(4 * mean));
        }

        [Test]
        public void Storms_make_every_kind_of_flash_and_quiet_cells_make_none()
        {
            var seen = new int[4]; for (ulong seed = 1; seed <= 3; seed++) foreach (var f in Storm(seed, 600f, Cell(20f, 4f), out _).Flashes) { seen[(int)f.Kind]++; Assert.That(f.Origin.Y, Is.InRange(1500f, 14000f)); Assert.That(f.Origin.IsFinite && f.End.IsFinite); }
            Assert.That(seen[(int)FlashKind.IntraCloud], Is.GreaterThan(seen[(int)FlashKind.CloudToGround])); foreach (int k in seen) Assert.That(k, Is.GreaterThan(10));
            Assert.That(Storm(1, 300f, Cell(0f, 0f), out _).Flashes.Count, Is.Zero);
        }

        [Test]
        public void Negative_strikes_keep_to_the_storm_and_some_positive_ones_land_far_from_it()
        {
            StormCellState cell = Cell(12f, 12f); Vec2 core = cell.Position + cell.CoreOffset; var near = new List<float>(); float farthest = 0; int positive = 0, all = 0;
            for (ulong seed = 1; seed <= 4; seed++) foreach (var f in Storm(seed, 900f, cell, out _).Flashes)
                { if (f.Kind != FlashKind.CloudToGround) continue; all++; float d = Vec2.Distance(f.End.XZ, core); if (f.Positive) { positive++; farthest = MathF.Max(farthest, d); } else near.Add(d); }
            near.Sort(); Assert.That(near[near.Count / 2], Is.LessThan(6500f), "half of the ordinary strikes fall within the storm"); Assert.That(farthest, Is.GreaterThan(15000f), "a bolt out of the anvil"); Assert.That(positive / (float)all, Is.InRange(0.07f, 0.24f));
        }

        // ------------------------------------------------------------ what gets struck

        static StructureInstance Block(int id, Vec3 at, float half, float height) => new StructureInstance { Id = id, Pose = new Pose3(at, Quat.Identity), Archetype = new StructureArchetype { HalfExtents = new Vec3(half, 0.5f * height, half), RidgeHeight = height } };

        [Test]
        public void Tall_things_collect_the_strikes_of_the_ground_around_them()
        {
            var ctx = TestWorld.Create(); ((StubStructures)ctx.Structures).List.Add(Block(1, new Vec3(0, 0, 0), 6f, 48f)); ctx.District.Trees = new[] { new TreeDef { Id = 4, Species = TreeSpecies.Cottonwood, Position = new Vec2(130, 0), Height = 16f, CrownRadius = 5f } };
            ctx.District.PowerNodes = new[] { new PowerNodeDef { Id = 9, Kind = PowerNodeKind.WoodPole, Position = new Vec3(-140, 0, 0), Height = 12f } }; ((StubVehicles)ctx.Vehicles).List.Add(new VehicleState { Id = 2, Body = MotionState.At(new Vec3(0, 0, 160), Quat.Identity) });
            // 30 kA leaders come down over a 400 m square; count what each kind of target collects per square metre of plan area it stands on
            var hit = new Dictionary<EntityKind, int>(); var rng = new SimRandom(5, 5);
            for (int i = 0; i < 6000; i++) { StrikeProbe(ctx, rng.Range(-200f, 200f), rng.Range(-200f, 200f), out EntityRef e); hit.TryGetValue(e.Kind, out int n); hit[e.Kind] = n + 1; }
            float cell = 400f * 400f / 6000f, tower = hit[EntityKind.Structure] * cell, tree = hit[EntityKind.Tree] * cell, pole = hit[EntityKind.Pole] * cell; hit.TryGetValue(EntityKind.Vehicle, out int cars);
            Assert.That(tower, Is.GreaterThan(80f * 144f), "a 48 m elevator collects from far more ground than its own footprint"); Assert.That(tower, Is.GreaterThan(1.8f * tree)); Assert.That(tree, Is.GreaterThan(1200f)); Assert.That(pole, Is.GreaterThan(1500f));
            Assert.That(cars * cell, Is.LessThan(0.25f * tree), "a truck on open ground is rarely chosen"); Assert.That(hit[EntityKind.GroundCell], Is.GreaterThan(1500), "open ground is still struck");
        }
        static void StrikeProbe(SimContext ctx, float x, float z, out EntityRef struck) => LightningSystem.FindAttachment(ctx, new Vec2(x, z), 30f, out struck, out _);

        [Test]
        public void Stronger_strokes_jump_to_tall_objects_from_further_away()
        {
            var ctx = TestWorld.Create(); ((StubStructures)ctx.Structures).List.Add(Block(1, Vec3.Zero, 0.5f, 60f)); float weak = 0, strong = 0;
            for (float r = 1f; r < 400f; r += 1f) { LightningSystem.FindAttachment(ctx, new Vec2(r, 0), 10f, out EntityRef a, out _); if (a.Kind == EntityKind.Structure) weak = r; LightningSystem.FindAttachment(ctx, new Vec2(r, 0), 100f, out EntityRef b, out _); if (b.Kind == EntityKind.Structure) strong = r; }
            Assert.That(weak, Is.InRange(35f, 60f)); Assert.That(strong, Is.InRange(120f, 210f));
        }

        [Test]
        public void A_triggered_flash_hits_what_stands_at_the_point_and_tells_the_whole_story()
        {
            var ctx = TestWorld.Create(); var fire = (StubFire)ctx.Fire; ((StubStructures)ctx.Structures).List.Add(Block(3, new Vec3(50, 0, 0), 5f, 7f)); ctx.District.Trees = new[] { new TreeDef { Id = 4, Position = new Vec2(-60, 0), Height = 14f, CrownRadius = 4f } }; var l = Create(ctx);
            int id = l.Trigger(new Vec3(48, 0, 1), 40f, 7); LightningFlash f = l.Flashes[id - 1]; Assert.That(f.Struck, Is.EqualTo(new EntityRef(EntityKind.Structure, 3))); Assert.That(f.End.Y, Is.EqualTo(7f).Within(0.01f)); Assert.That(Vec2.Distance(f.End.XZ, new Vec2(48, 1)), Is.LessThan(2.6f));
            Assert.That(l.Flashes[l.Trigger(new Vec3(-59, 0, 0.5f), 40f, 7) - 1].Struck, Is.EqualTo(new EntityRef(EntityKind.Tree, 4)));
            LightningFlash g = l.Flashes[l.Trigger(new Vec3(12, 0, 30), -40f, 7) - 1]; Assert.That(g.Struck.Kind, Is.EqualTo(EntityKind.GroundCell), "tall things nearby do not pull a triggered flash away"); Assert.That(g.End, Is.EqualTo(new Vec3(12, 0, 30)));
            Assert.That(ctx.Events.TryGet(f.EventId, out SimEvent e)); Assert.That(e.Type, Is.EqualTo(SimEventType.LightningFlash)); Assert.That(e.Subject, Is.EqualTo(new EntityRef(EntityKind.Lightning, f.Id))); Assert.That(e.Position, Is.EqualTo(f.End)); Assert.That(e.Value0, Is.EqualTo(40f)); Assert.That(e.Value1, Is.EqualTo((float)FlashKind.CloudToGround));
            Assert.That(fire.Tries.Count, Is.EqualTo(3)); Assert.That(fire.Tries[0].Cause, Is.EqualTo(f.EventId)); Assert.That(fire.Tries[0].Target, Is.EqualTo(f.Struck)); Assert.That(fire.Tries[2].Energy, Is.EqualTo(fire.Tries[0].Energy), "the same current and seed is the same strike whatever it hits"); Assert.That(fire.Tries[0].Energy, Is.InRange(1.2f, 2.6f));
        }

        [Test]
        public void Storm_flashes_name_their_storm_and_carry_their_event()
        {
            LightningSystem l = Storm(8, 240f, Cell(20f, 6f), out SimContext ctx); Assert.That(l.Flashes.Count, Is.GreaterThan(20)); double last = 0;
            for (int i = 0; i < l.Flashes.Count; i++) { LightningFlash f = l.Flashes[i]; Assert.That(f.Id, Is.EqualTo(i + 1)); Assert.That(f.Time, Is.GreaterThanOrEqualTo(last)); last = f.Time; Assert.That(ctx.Events.TryGet(f.EventId, out SimEvent e)); Assert.That(e.Source, Is.EqualTo(new EntityRef(EntityKind.StormCell, 1))); Assert.That(e.Subject.Id, Is.EqualTo(f.Id)); Assert.That(e.Time, Is.EqualTo(f.Time)); }
        }

        // ------------------------------------------------------------ light and sound

        [Test]
        public void Each_return_stroke_flickers_and_the_light_dies_away()
        {
            var sys = new LightningSystem(); int several = 0, glowing = 0, dimmed = 0, gaps = 0;
            for (uint seed = 1; seed <= 200; seed++)
            {
                LightningFlash f = GroundFlash(seed); f.Time = 1000.0; Assert.That(f.Strokes, Is.InRange(1, 5)); if (f.Strokes > 1) several++; Assert.That(sys.Brightness(f, 999.999), Is.Zero); Assert.That(sys.Brightness(f, f.Time + f.Duration + 0.5), Is.Zero);
                Assert.That(sys.Brightness(f, f.Time + 0.004), Is.GreaterThan(0.8f), "the first stroke is bright at once"); if (FlashWaveform.ContinuingCurrent(f) > 0.04f) glowing++;
                for (int i = 1; i < f.Strokes; i++)
                {
                    Assert.That(f.StrokeOffset(i), Is.GreaterThan(f.StrokeOffset(i - 1))); float at = sys.Brightness(f, f.Time + f.StrokeOffset(i) + 0.004), before = sys.Brightness(f, f.Time + f.StrokeOffset(i) - 0.004); Assert.That(at, Is.GreaterThan(before + 0.2f), "stroke " + i + " of seed " + seed);
                    gaps++; if (before < 0.35f) dimmed++;
                }
                for (double t = 0; t < 1.5; t += 0.01) Assert.That(sys.Brightness(f, f.Time + t), Is.InRange(0f, 3f));
            }
            Assert.That(several, Is.InRange(130, 185), "four in five negative flashes have more than one stroke"); Assert.That(glowing, Is.InRange(35, 90), "about three in ten carry a continuing current"); Assert.That(dimmed / (float)gaps, Is.GreaterThan(0.6f), "the channel goes dim between strokes");
        }

        [Test]
        public void Thunder_arrives_with_distance_cracks_when_close_and_rolls_when_far()
        {
            var sys = new LightningSystem(); LightningFlash f = GroundFlash(11, 1500f); float Loud(float x, out float first, out float last) { sys.ThunderDelay(f, new Vec3(-x, 1.7f, 0), out first, out last, out float l); return l; }
            float close = Loud(60, out float a0, out _), mid = Loud(3000, out float a1, out float b1), far = Loud(12000, out float a2, out float b2);
            Assert.That(a0, Is.LessThan(0.2f), "practically with the light"); Assert.That(a1, Is.InRange(2600f / 346f, 3000f / 346f + 0.01f)); Assert.That(a2, Is.InRange(11400f / 346f, 12000f / 346f + 0.01f)); Assert.That(b1 - a1, Is.GreaterThan(2f), "the upper channel is further away, so the sound rolls on"); Assert.That(b2 - a2, Is.GreaterThan(1.5f));
            Assert.That(close, Is.GreaterThan(0.9f)); Assert.That(close, Is.GreaterThan(4f * mid)); Assert.That(mid, Is.GreaterThan(1.8f * far)); Assert.That(far, Is.GreaterThan(0f)); Assert.That(Loud(21000, out _, out _), Is.Zero, "thunder does not carry past about 20 km");
        }

        // ------------------------------------------------------------ housekeeping

        [Test]
        public void Saving_and_loading_continues_the_same_storm()
        {
            SimContext Make(out LightningSystem l) { var c = TestWorld.Create(21); ((StubWeather)c.Weather).CellList.Add(Cell(25f, 8f)); var second = Cell(9f, 3f, StormMode.HighPrecipitation); second.Id = 2; second.Position = new Vec2(-9000, 4000); ((StubWeather)c.Weather).CellList.Add(second); l = Create(c); return c; }
            SimContext ctx = Make(out LightningSystem whole); TestWorld.Run(ctx, 200, whole); var node = SaveNode.NewObject(); whole.Save(node); string json = node.ToJson(); TestWorld.Run(ctx, 200, whole);
            SimContext ctx2 = Make(out LightningSystem resumed); TestWorld.Run(ctx2, 200, new LightningSystem().Quiet()); resumed.Load(SaveNode.Parse(json)); var again = SaveNode.NewObject(); resumed.Save(again); Assert.That(again.ToJson(), Is.EqualTo(json)); TestWorld.Run(ctx2, 200, resumed);
            Assert.That(resumed.Flashes.Count, Is.EqualTo(whole.Flashes.Count)); Assert.That(whole.Flashes.Count, Is.GreaterThan(120));
            for (int i = 0; i < whole.Flashes.Count; i++)
            {
                LightningFlash p = whole.Flashes[i], q = resumed.Flashes[i]; Assert.That(q.Seed, Is.EqualTo(p.Seed)); Assert.That(q.Time, Is.EqualTo(p.Time)); Assert.That(q.Kind, Is.EqualTo(p.Kind)); Assert.That(q.Origin, Is.EqualTo(p.Origin)); Assert.That(q.End, Is.EqualTo(p.End)); Assert.That(q.Struck, Is.EqualTo(p.Struck));
                Assert.That(q.Strokes, Is.EqualTo(p.Strokes)); Assert.That(q.Duration, Is.EqualTo(p.Duration)); Assert.That(q.S3, Is.EqualTo(p.S3)); Assert.That(q.PeakCurrentKa, Is.EqualTo(p.PeakCurrentKa)); Assert.That(q.Positive, Is.EqualTo(p.Positive));
            }
        }

        [Test]
        public void Missing_neighbours_bad_input_and_faraway_storms_are_harmless()
        {
            var bare = new SimContext { Scenario = new ScenarioDef { Seed = 1 }, Events = new EventLog() }; LightningSystem l = Create(bare); TestWorld.Run(bare, 1, l); Assert.That(l.Trigger(new Vec3(1, 0, 2), 30f, 1), Is.EqualTo(1)); Assert.That(l.Trigger(new Vec3(float.NaN, 0, 2), 30f, 1), Is.Zero); Assert.That(l.Trigger(new Vec3(5, 0, 2), float.NaN, 1), Is.EqualTo(2));
            l.ThunderDelay(l.Flashes[0], new Vec3(float.NaN, 0, 0), out float a, out float b, out float c); Assert.That(a + b + c, Is.Zero); l.ThunderDelay(l.Flashes[0], l.Flashes[0].End, out a, out b, out c); Assert.That(a, Is.LessThan(0.01f)); Assert.That(float.IsNaN(b + c), Is.False);
            var s = new List<ChannelSegment>(); l.BuildChannel(default, s); foreach (var seg in s) Assert.That(seg.A.IsFinite && seg.B.IsFinite); l.BuildChannel(new LightningFlash { Kind = FlashKind.CloudToGround, Origin = new Vec3(0, float.NaN, 0) }, s); Assert.That(s.Count, Is.Zero);
            StormCellState distant = Cell(30f, 15f); distant.Position = new Vec2(-30000, 28000); distant.AnvilRadius = 0; distant.CoreHalfLength = 0; var far = Storm(2, 200f, distant, out SimContext ctx); Assert.That(far.Flashes.Count, Is.GreaterThan(40)); Assert.That(((StubFire)ctx.Fire).Tries.Count, Is.Zero, "nothing outside the district is set alight");
            foreach (var f in far.Flashes) { l.BuildChannel(f, s); Assert.That(s.Count, Is.InRange(1, LightningChannel.MaxSegments)); foreach (var seg in s) Assert.That(seg.A.IsFinite && seg.B.IsFinite); }
        }

#if PS_STANDALONE_TESTS
        [Test]
        public void A_running_storm_does_not_allocate()
        {
            LightningSystem l = Storm(4, 60f, Cell(4f, 1f), out SimContext ctx); var cells = ((StubWeather)ctx.Weather).CellList; var quiet = cells[0]; quiet.FlashRate = 0.01f; quiet.GroundFlashRate = 0f; cells[0] = quiet; TestWorld.Run(ctx, 1, l); var s = new List<ChannelSegment>(LightningChannel.MaxSegments); LightningFlash f = GroundFlash(3); l.BuildChannel(f, s); l.ThunderDelay(f, Vec3.Zero, out _, out _, out _);
            long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 2000; i++) { l.Tick(ctx.Time, SimConstants.TickDt); l.Brightness(f, i * 0.001); l.ThunderDelay(f, new Vec3(i, 0, 0), out _, out _, out _); } l.BuildChannel(f, s); Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }
#endif
    }

    static class QuietSystems
    {
        /// <summary>A stand-in that only lets the clock run.</summary>
        public static ISimSystem Quiet(this LightningSystem _) => new StubLightning();
    }
}
