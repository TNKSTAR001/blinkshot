using System;
using System.Collections.Generic;
using NUnit.Framework;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Tests.App
{
    /// <summary>Launch options, automated runs, and the pace of frames.</summary>
    public sealed class LaunchTests
    {
        [Test] public void Json_and_command_line_say_the_same_thing()
        {
            LaunchOptions a = LaunchOptions.Parse("{\"scenario\":\"bridge_at_dusk\",\"seed\":\"77\",\"options\":{\"tornadoProfile\":\"satellite\",\"infiniteFuel\":true},\"skip\":\"18:41\",\"decision\":\"probe\",\"interface\":false,\"views\":[\"storm\",\"land\"],\"quality\":\"Ultra\",\"shots\":[\"funnel@18:42:00 from=place:relay at=tornado fov=35\",{\"name\":\"cab\",\"time\":\"500\",\"from\":\"cockpit\",\"ui\":true,\"frames\":4}]}"), b = new LaunchOptions();
            List<string> rest = b.Add(new[] { "run", "--scenario", "bridge_at_dusk", "--seed=77", "--option", "tornadoProfile=satellite", "--option=infiniteFuel=yes", "--skip", "18:41", "--decision", "probe", "--no-interface", "--views", "storm,land", "--quality", "ultra", "--shot", "funnel@18:42:00 from=place:relay at=tornado fov=35", "--shot", "cab@500 from=cockpit ui frames=4", "--out", "x" }); CollectionAssert.AreEqual(new[] { "run", "--out", "x" }, rest);
            foreach (LaunchOptions o in new[] { a, b })
            {
                Assert.AreEqual("bridge_at_dusk", o.Scenario); Assert.AreEqual(77UL, o.Seed); Assert.IsTrue(o.Driver); Assert.AreEqual("probe", o.Decision); Assert.IsFalse(o.Interface); Assert.AreEqual(QualityLevel.Ultra, o.Quality); Assert.AreEqual("chase", o.Page); Assert.IsTrue(o.Wants("storm", false)); Assert.IsFalse(o.Wants("actors", false)); Assert.IsFalse(o.Wants("interface", true));
                Assert.AreEqual(2, o.Shots.Count); Assert.AreEqual("funnel", o.Shots[0].Name); Assert.AreEqual("18:42:00", o.Shots[0].When); Assert.AreEqual("place:relay", o.Shots[0].From); Assert.AreEqual("tornado", o.Shots[0].At); Assert.AreEqual(35f, o.Shots[0].Fov); Assert.IsFalse(o.Shots[0].Interface); Assert.IsTrue(o.Shots[1].Interface); Assert.AreEqual(4, o.Shots[1].Frames);
                ScenarioOptions s = o.Applied(new ScenarioOptions { Traffic = true }); Assert.AreEqual("satellite", s.TornadoProfile); Assert.IsTrue(s.InfiniteFuel); Assert.IsTrue(s.Traffic);
            }
        }

        [TestCase("{\"sceanrio\":\"x\"}")] [TestCase("{\"seed\":\"-3\"}")] [TestCase("{\"quality\":\"best\"}")] [TestCase("{\"options\":{\"tornadoAt\":\"600\"}}")] [TestCase("{\"page\":\"shop\"}")] [TestCase("{\"shots\":[\"a@1 form=cockpit\"]}")] [TestCase("{\"strict\":\"maybe\"}")]
        public void Mistakes_are_named_instead_of_ignored(string json) => Assert.Throws<FormatException>(() => LaunchOptions.Parse(json));

        [Test] public void Moments_are_seconds_or_times_of_day()
        {
            const double start = 18 * 3600 + 34 * 60; Assert.AreEqual(462.5, LaunchOptions.Moment("462.5", start)); Assert.AreEqual(480, LaunchOptions.Moment("18:42", start)); Assert.AreEqual(462, LaunchOptions.Moment("18:41:42", start)); Assert.AreEqual(1200, LaunchOptions.Moment("00:05", 23 * 3600 + 45 * 60)); Assert.Throws<FormatException>(() => LaunchOptions.Moment("dusk", start));
        }

        [Test] public void Without_options_the_game_starts_like_a_players()
        {
            var o = new LaunchOptions(); Assert.AreEqual("title", o.Page); Assert.IsFalse(o.Direct); Assert.IsFalse(o.Automated); Assert.IsTrue(o.Wants("land", false)); Assert.IsTrue(o.Wants("interface", true));
        }

        [Test] public void Shots_are_taken_at_their_times_with_their_frames()
        {
            using (var r = new Rig())
            {
                r.Launch = LaunchOptions.Parse("{\"scenario\":\"dusk\",\"seed\":\"4\",\"driver\":true,\"shots\":[\"late@95 frames=5\",\"early@30.5 from=firstperson at=bearing:90,10 frames=3 ui\"]}"); r.Worlds.Length = 60000; r.Start(); var taken = new List<string>(); int drawn = 0;
                for (int i = 0; i < 9000 && !r.App.Auto.Finished; i++) { r.Frame(); if (r.App.Auto.NeedsRender) drawn++; ShotSpec s = r.App.Auto.Due; if (s == null) continue; Assert.IsTrue(r.App.Auto.NeedsRender); taken.Add(s.Name); Assert.AreEqual(s.Name == "early" ? 30.5 : 95.0, r.App.Now, 0.03); Assert.AreEqual(s.Name != "early", r.App.Context.View.CleanFrame); }
                Assert.IsNull(r.App.Auto.Failure); CollectionAssert.AreEqual(new[] { "early", "late" }, taken); Assert.AreEqual(8, drawn); Assert.AreEqual(4, r.Spies.Count, "the long gap in between was skipped and the views built afresh");
            }
        }

        [Test] public void An_impossible_camera_fails_the_run_with_a_reason()
        {
            using (var r = new Rig()) { r.Launch = LaunchOptions.Parse("{\"scenario\":\"dusk\",\"shots\":[\"x@5 from=tornado+800@225 frames=2\"]}"); r.Start(); for (int i = 0; i < 2000 && !r.App.Auto.Finished; i++) r.Frame(); Assert.IsTrue(r.App.Auto.Finished); StringAssert.Contains("no tornado", r.App.Auto.Failure); }
        }

        [Test] public void Worlds_on_the_shelf_save_the_way_there()
        {
            var shelf = new Shelf(); string first, second;
            using (var r = new Rig { Shelf = shelf }) { r.Launch = LaunchOptions.Parse("{\"scenario\":\"dusk\",\"seed\":\"4\",\"driver\":true,\"skip\":\"150\",\"until\":\"151\"}"); r.Worlds.Length = 60000; r.Start(); for (int i = 0; i < 9000 && !r.App.Auto.Finished; i++) r.Frame(); Assert.IsNull(r.App.Auto.Failure); first = r.World.Save().ToJson(); Assert.AreEqual(3, shelf.Kept.Count, "one a minute and one at the end of the skip"); Assert.Greater(r.World.Commands.Count, 9000); }
            using (var r = new Rig { Shelf = shelf }) { r.Launch = LaunchOptions.Parse("{\"scenario\":\"dusk\",\"seed\":\"4\",\"driver\":true,\"skip\":\"150\",\"until\":\"151\"}"); r.Worlds.Length = 60000; r.Start(); for (int i = 0; i < 9000 && !r.App.Auto.Finished; i++) r.Frame(); second = r.World.Save().ToJson(); Assert.Less(r.World.Commands.Count, 200, "it did not run from zero"); }
            Assert.AreEqual(first, second);
        }
        sealed class Shelf : ISnapshotShelf
        {
            public readonly SortedList<int, string[]> Kept = new SortedList<int, string[]>();
            public SaveNode Find(string chase, int tick, out SaveNode pilot) { pilot = null; string[] best = null; foreach (KeyValuePair<int, string[]> k in Kept) if (k.Key <= tick) best = k.Value; if (best == null) return null; if (best[1] != null) pilot = SaveNode.Parse(best[1]); return SaveNode.Parse(best[0]); }
            public void Keep(string chase, int tick, SaveNode world, SaveNode pilot) => Kept[tick] = new[] { world.ToJson(), pilot?.ToJson() };
        }

        [Test] public void The_result_and_the_review_can_be_opened_directly()
        {
            foreach (string page in new[] { "result", "review" })
                using (var r = new Rig()) { r.Launch = LaunchOptions.Parse("{\"scenario\":\"dusk\",\"driver\":true,\"page\":\"" + page + "\",\"shots\":[\"sheet ui frames=2\"]}"); r.Start(); string seen = null; for (int i = 0; i < 4000 && !r.App.Auto.Finished; i++) { r.Frame(); if (r.App.Auto.Due != null) seen = r.App.State.ToString().ToLowerInvariant(); } Assert.IsNull(r.App.Auto.Failure); Assert.AreEqual(page, seen); }
        }

        [Test] public void Strict_runs_catch_a_view_that_reads_the_world_too_late()
        {
            using (var r = new Rig()) { r.Launch.Strict = true; r.Renders = true; r.Worlds.Length = 3000; r.Play(); r.Frame(3); SimContext c = r.App.Context.Sim; Assert.IsNull(c.Player, "between the hand-over and the next frame there is nothing to read"); GameApp.BeginFrame(); Assert.IsNotNull(c.Player); Assert.AreEqual(0, r.App.Views.Errors); }
        }

        // ---------------------------------------------------------------- pace

        static float Run(ResolutionGovernor g, Quality q, ref float scale, float seconds, float gpu, float thermal = -1f, float frame = 1f / 60f, float cpu = -1f) { for (float t = 0; t < seconds; t += frame) scale = g.Update(q, scale, frame, gpu < 0 ? gpu : gpu * scale * scale / (q.RenderScale * q.RenderScale), cpu, thermal, true); return scale; }

        [Test] public void Resolution_falls_fast_and_comes_back_slowly()
        {
            Quality q = Quality.For(QualityLevel.High); var g = new ResolutionGovernor(); g.Begin(60); float scale = q.RenderScale; Run(g, q, ref scale, 5f, 10f); Assert.AreEqual(q.RenderScale, scale, 1e-4f); Run(g, q, ref scale, 0.7f, 22f); Assert.Less(scale, q.RenderScale); Run(g, q, ref scale, 4f, 40f); Assert.AreEqual(q.MinRenderScale, scale, 0.011f, "never below the floor of the level"); Run(g, q, ref scale, 1f, 8f); Assert.Less(scale, q.RenderScale - 0.1f); Run(g, q, ref scale, 90f, 8f); Assert.AreEqual(q.RenderScale, scale, 0.011f);
        }

        [Test] public void A_steady_load_settles_without_breathing()
        {
            Quality q = Quality.For(QualityLevel.High); var g = new ResolutionGovernor(); g.Begin(60); float scale = q.RenderScale; Run(g, q, ref scale, 20f, 17f); int changes = 0; float last = scale; for (int i = 0; i < 60 * 60; i++) { Run(g, q, ref scale, 0.016f, 17f); if (scale != last) { changes++; last = scale; } } Assert.LessOrEqual(changes, 6, "changes in a minute");
        }

        [Test] public void Heat_takes_effect_before_the_phone_throttles_and_lowers_the_frame_rate_last()
        {
            Quality q = Quality.For(QualityLevel.High); var g = new ResolutionGovernor(); g.Begin(120); float scale = q.RenderScale; Run(g, q, ref scale, 30f, 3f, 0.3f); Assert.AreEqual(120, g.Fps); Assert.AreEqual(q.RenderScale, scale, 1e-4f); Run(g, q, ref scale, 30f, 3f, 0.75f); Assert.AreEqual(60, g.Fps); Assert.Less(scale, q.RenderScale); Run(g, q, ref scale, 40f, 3f, 1f); Assert.AreEqual(30, g.Fps); Assert.AreEqual(q.MinRenderScale, scale, 0.011f); Run(g, q, ref scale, 120f, 3f, 0.1f); Assert.AreEqual(120, g.Fps);
        }

        [Test] public void Without_gpu_times_late_frames_are_the_sign_unless_the_processor_was_late()
        {
            Quality q = Quality.For(QualityLevel.High); var g = new ResolutionGovernor(); g.Begin(60); float scale = q.RenderScale; Run(g, q, ref scale, 3f, -1f, -1f, 1f / 40f); Assert.Less(scale, q.RenderScale); scale = q.RenderScale; g.Begin(60); Run(g, q, ref scale, 3f, -1f, -1f, 1f / 40f, 24f); Assert.AreEqual(q.RenderScale, scale, 1e-4f, "fewer pixels do not help a busy processor");
        }

        [Test] public void A_player_who_does_not_want_it_gets_the_full_size()
        {
            Quality q = Quality.For(QualityLevel.Medium); var g = new ResolutionGovernor(); g.Begin(60); float scale = 0.5f; for (int i = 0; i < 200; i++) scale = g.Update(q, scale, 1f / 30f, 40f, -1f, -1f, false); Assert.AreEqual(q.RenderScale, scale);
        }
    }
}
