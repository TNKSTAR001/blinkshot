using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Tests.App
{
    /// <summary>The application from start to finish with a toy world: pages, loading, saves, retries, and nothing left behind.</summary>
    public sealed class FlowTests
    {
        static void ExpectErrors()
        {
#if UNITY_INCLUDE_TESTS
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
#endif
        }

        [Test] public void From_title_to_result_and_back()
        {
            using (var r = new Rig().Start())
            {
                Assert.AreEqual(FlowState.Boot, r.App.State); r.Until(FlowState.Title); Assert.IsNotNull(r.App.Context.Sim, "the living district is behind the title"); Assert.IsTrue(r.App.Session.Ticket.Backdrop); int before = r.App.Context.Sim.Tick; r.Frame(30); Assert.Greater(r.App.Context.Sim.Tick, before, "and it is alive"); Assert.IsFalse(r.App.CanResume);
                SimContext title = r.App.Context.Sim; r.App.ShowOutlook("dusk", 42, null); r.Until(() => r.App.Context.Outlook != null); Assert.AreEqual(FlowState.Outlook, r.App.State); Assert.AreSame(title, r.App.Context.Sim, "the title's world stays behind the page"); SimContext promised = r.App.Context.Outlook; Assert.AreEqual(42UL, promised.Scenario.Seed); Assert.AreEqual(0, promised.Tick);
                r.App.StartChase(); r.Frame(); Assert.AreEqual(FlowState.Loading, r.App.State); Assert.IsNull(r.App.Context.Outlook); r.Until(FlowState.Chase); Assert.AreSame(promised, r.App.Context.Sim, "the very world the outlook showed is played"); Assert.AreEqual("dusk", r.App.Context.Sim.Scenario.Id);
                r.Until(FlowState.Result); Assert.AreEqual(1, r.Saves.Books.Count); Assert.AreEqual(42UL, r.Saves.Books[0].Seed); Assert.IsFalse(r.App.CanResume, "a finished chase is not offered again"); r.Frame(120); int rest = r.App.Context.Sim.Tick; r.Frame(60); Assert.AreEqual(rest, r.App.Context.Sim.Tick, "the world has come to rest behind the result");
                r.App.OpenReview(); r.Frame(); Assert.AreEqual(FlowState.Review, r.App.State); r.App.OpenReview(); r.Frame(); Assert.AreEqual(FlowState.Result, r.App.State); r.App.ToTitle(); r.Frame(); Assert.AreEqual(FlowState.Title, r.App.State); r.Until(FlowState.Title); Assert.AreEqual(r.Page.Starts, r.Page.Ends + 1); Assert.AreEqual(0, r.App.Views.Errors);
            }
        }

        [Test] public void Loading_happens_in_slices_and_the_bar_never_goes_back()
        {
            using (var r = new Rig())
            {
                r.Prepare = s => { s.BuildSteps = 12; s.BuildMilliseconds = 5f; }; r.Worlds.MakeMilliseconds = 60; r.Start(); r.Until(FlowState.Title); r.App.ShowOutlook("dusk", null, null); r.App.StartChase(); int frames = 0, moved = 0; float last = -1f; string notes = ""; r.App.StartChase(); r.Frame();
                while (r.App.State != FlowState.Chase) { frames++; Assert.GreaterOrEqual(r.App.LoadProgress, last); if (r.App.LoadProgress > last) moved++; last = r.App.LoadProgress; if (notes.IndexOf(r.App.LoadNote, StringComparison.Ordinal) < 0) notes += r.App.LoadNote + ";"; r.Frame(); Thread.Sleep(1); Assert.Less(frames, 5000); }
                // 24 steps of 5 ms at 11 ms per frame: never more than three in one.
                Assert.GreaterOrEqual(frames, 8); Assert.GreaterOrEqual(moved, 8); Assert.Greater(last, 0.8f); StringAssert.Contains("Laying out the county", notes);
            }
        }

        [Test] public void Only_one_world_is_made_at_a_time_however_fast_the_player_leafs()
        {
            using (var r = new Rig())
            {
                r.Worlds.MakeMilliseconds = 25; r.Start(); r.Until(FlowState.Title); for (int i = 0; i < 12; i++) { r.App.ShowOutlook("s" + i, (ulong)i, null); r.Frame(); } r.Until(() => r.App.Context.Outlook != null); Assert.AreEqual("s11", r.App.Context.Outlook.Scenario.Id); Assert.AreEqual(1, r.Worlds.MostAtOnce); Assert.Less(r.Worlds.Made.Count, 6, "worlds nobody waits for any more are not made");
            }
        }

        [Test] public void A_scenario_that_does_not_exist_leads_back_to_the_title_with_a_word_about_it()
        {
            ExpectErrors(); using (var r = new Rig().Start()) { r.Until(FlowState.Title); r.App.ShowOutlook("unknown", null, null); r.Until(() => r.App.State == FlowState.Title && r.App.Context.Notices.Count > 0); Assert.IsTrue(r.App.Context.Notices.TryTake(out Notice n)); Assert.IsNotEmpty(n.Text); }
        }

        [Test] public void Unfinished_chase_survives_the_process_and_goes_on_where_it_was()
        {
            var disk = new MemorySaves(); string seen; int tick; Vec3 place;
            using (var r = new Rig(disk)) { r.Worlds.Length = 3000; r.Play("dusk", 5); r.App.Context.Controls.Move = new Vector2(0.4f, 1f); r.App.Context.View.Yaw = 1.2f; r.Frame(400); r.App.SaveNow(); r.Frame(); tick = r.App.Context.Saved != null ? (int)Math.Round(r.App.Context.Saved.Played * 60) : -1; Assert.Greater(tick, 300); r.Frame(200); }   // the rig dies here, 200 frames after the save
            seen = disk.Newest; Assert.IsNotNull(seen); SaveNode n = SaveNode.Parse(seen); tick = n.GetInt("tick"); place = n.GetVec3("position");
            using (var r = new Rig(disk).Start())
            {
                r.Until(FlowState.Title); Assert.IsTrue(r.App.CanResume); Assert.AreEqual("dusk", r.App.Context.Saved.ScenarioId); Assert.AreEqual(5UL, r.App.Context.Saved.Seed); r.App.ResumeSaved(); r.Until(FlowState.Chase); ToyWorld w = r.World; Assert.That(w.Ctx.Tick, Is.InRange(tick, tick + 2)); Assert.AreEqual(place.X, w.Player.State.PreviousPosition.X, 0.2f); Assert.AreEqual(1.2f, r.App.Context.View.Yaw, 1e-5f, "the player keeps looking where they looked");
                foreach (string line in r.Diary) StringAssert.DoesNotContain("alpha LightningFlash@0", line); Assert.AreEqual(seen, disk.Newest, "opening a save does not write one");
            }
        }

        [Test] public void A_damaged_save_falls_back_to_the_one_before_and_says_so()
        {
            var disk = new MemorySaves(); using (var r = new Rig(disk)) { r.Worlds.Length = 3000; r.Play(); r.Frame(100); r.App.SaveNow(); r.Frame(60); Settle(r); r.App.SaveNow(); r.Frame(10); }
            Assert.GreaterOrEqual(disk.Writes, 2); disk.Newest = disk.Newest.Substring(0, disk.Newest.Length / 2);
            using (var r = new Rig(disk).Start()) { r.Until(FlowState.Title); r.App.ResumeSaved(); r.Until(FlowState.Chase); Assert.Greater(r.World.Ctx.Tick, 60); Assert.IsTrue(r.App.Context.Notices.TryTake(out Notice n)); StringAssert.Contains("damaged", n.Text); }
        }
        static void Settle(Rig r) { for (int i = 0; i < 200 && r.Saves.Writes < 1; i++) { r.Frame(); Thread.Sleep(1); } }

        [Test] public void When_no_save_can_be_read_the_title_comes_back_in_plain_words()
        {
            ExpectErrors(); var disk = new MemorySaves(); disk.WriteUnfinished(SaveNode.NewObject().Set("toy", 2), new SavedChase { ScenarioId = "dusk" });
            using (var r = new Rig(disk).Start()) { r.Until(FlowState.Title); r.App.ResumeSaved(); r.Until(() => r.App.Context.Notices.Count > 0); Assert.IsTrue(r.App.Context.Notices.TryTake(out Notice n)); StringAssert.Contains("journal are safe", n.Text); r.Until(FlowState.Title); Assert.IsFalse(r.App.CanResume); }
        }

        [Test] public void Nothing_is_paid_twice()
        {
            var disk = new MemorySaves(); string early; SavedChase about; using (var r = new Rig(disk)) { r.Play("dusk", 9); r.Frame(200); r.App.SaveNow(); r.Frame(5); Settle(r); early = disk.Newest; about = disk.Unfinished; r.Until(FlowState.Result); Assert.AreEqual(1, disk.Books.Count); }
            Assert.IsNull(disk.Unfinished); disk.WriteUnfinished(SaveNode.Parse(early), about);   // as if the phone had died between the books and the clean-up
            using (var r = new Rig(disk).Start()) { r.Until(FlowState.Title); r.App.ResumeSaved(); r.Until(FlowState.Result); Assert.AreEqual(1, disk.Books.Count); Assert.IsFalse(r.App.CanResume); }
        }

        [Test] public void Retry_starts_over_with_the_same_or_a_new_seed()
        {
            using (var r = new Rig())
            {
                r.Worlds.Length = 3000; r.Play("dusk", 77); r.Frame(100); ToyWorld first = r.World; r.App.Retry(false); r.Frame(); Assert.AreEqual(FlowState.Loading, r.App.State); r.Until(FlowState.Chase); Assert.AreNotSame(first, r.World); Assert.AreEqual(77UL, r.World.Ctx.Scenario.Seed); Assert.AreEqual("dusk", r.World.Ctx.Scenario.Id); Assert.Less(r.World.Ctx.Tick, 4);
                r.App.Retry(true); r.Until(() => r.App.State == FlowState.Loading); r.Until(FlowState.Chase); Assert.AreNotEqual(77UL, r.World.Ctx.Scenario.Seed); Assert.That(r.World.Ctx.Scenario.Seed, Is.InRange(100000UL, 999999UL)); Assert.AreEqual("dusk", r.World.Ctx.Scenario.Id);
                r.Until(FlowState.Result, 6000); r.App.Retry(false); r.Until(() => r.App.State == FlowState.Loading); r.Until(FlowState.Chase); Assert.Less(r.World.Ctx.Tick, 4);
            }
        }

        [Test] public void Options_reach_the_world()
        {
            using (var r = new Rig().Start()) { r.Until(FlowState.Title); r.App.ShowOutlook("dusk", null, new ScenarioOptions { InfiniteFuel = true, TornadoProfile = "satellite" }); r.Until(() => r.App.Context.Outlook != null); Assert.IsTrue(r.App.Context.Outlook.Scenario.Options.InfiniteFuel); Assert.AreEqual("satellite", r.App.Context.Outlook.Scenario.Options.TornadoProfile); }
        }

        [Test] public void Leaving_a_chase_keeps_it_and_a_demonstration_leaves_no_trace()
        {
            using (var r = new Rig())
            {
                r.Worlds.Length = 3000; r.Play(); r.Frame(100); r.App.ToTitle(); r.Frame(); Assert.AreEqual(FlowState.Title, r.App.State); Assert.IsTrue(r.App.CanResume); r.Until(FlowState.Title); int writes = r.Saves.Writes;
                r.Play("lab"); r.Frame(3200); Assert.AreEqual(FlowState.Chase, r.App.State, "a demonstration runs until the player has seen enough"); r.App.SaveNow(); r.App.Pause(true); r.App.ToTitle(); r.Until(FlowState.Title); Assert.AreEqual(writes, r.Saves.Writes); Assert.AreEqual(0, r.Saves.Books.Count);
            }
        }

        [Test] public void Pausing_lets_go_of_everything_and_stops_the_world()
        {
            using (var r = new Rig())
            {
                r.Worlds.Length = 3000; r.Play(); ControlState c = r.App.Context.Controls; c.Steer = 0.7f; c.Throttle = 1f; c.Move = Vector2.one; c.Horn = true; c.Headlights = false; r.Frame(5); r.App.Pause(true); Assert.IsTrue(r.App.Paused); Assert.AreEqual(0f, c.Steer); Assert.AreEqual(0f, c.Throttle); Assert.AreEqual(Vector2.zero, c.Move); Assert.IsFalse(c.Horn); Assert.IsFalse(c.Headlights, "switches stay where they are");
                r.Frame(); int tick = r.World.Ctx.Tick; r.Frame(50); Assert.AreEqual(tick, r.World.Ctx.Tick); Assert.IsTrue(r.Spies[r.Spies.Count - 1].LastFrame.Paused); Assert.AreEqual(0f, r.Spies[r.Spies.Count - 1].LastFrame.SimDt); r.App.Pause(false); r.Frame(20); Assert.Greater(r.World.Ctx.Tick, tick + 15); PlayerCommand last = r.World.Commands[r.World.Commands.Count - 1]; Assert.AreEqual(0f, last.Drive.Throttle);
            }
        }

        [Test] public void Autosaves_come_with_phases_and_every_45_seconds()
        {
            using (var r = new Rig())
            {
                r.Worlds.Length = 60 * 400; r.Play(); var at = new List<int>(); int writes = r.Saves.Writes; SavedChase last = r.App.Context.Saved;
                for (int i = 0; i < 60 * 210; i++) { r.Frame(); if (r.App.Context.Saved != last) { last = r.App.Context.Saved; at.Add(r.World.Ctx.Tick); } }
                // After the first phase change, every 45 s, and at the two phases that start at 100 s and 200 s.
                Assert.AreEqual(7, at.Count, string.Join(" ", at)); for (int i = 0; i < at.Count; i++) Assert.LessOrEqual(at[i] - (i == 0 ? 0 : at[i - 1]), 45 * 60 + 2); Assert.IsTrue(at.Exists(t => t >= 6000 && t <= 6002), "the phase that starts at 100 s is saved at once"); Assert.IsTrue(at.Exists(t => t >= 12000 && t <= 12002));
            }
        }

        [Test] public void Teardown_leaves_nothing_behind()
        {
            int passes = FramePasses.All.Count; SpyView spy; Transform child; GameObject root;
            using (var r = new Rig()) { r.Launch.Worker = true; r.Renders = true; r.Play(); r.Frame(30); spy = r.Spies[r.Spies.Count - 1]; child = spy.Child; root = r.App.Session.Root; Assert.IsTrue(root.activeInHierarchy); r.App.ToTitle(); r.Until(FlowState.Title); Assert.AreEqual(1, spy.TornDown); Assert.IsTrue(root == null || !root.activeSelf); foreach (SpyView s in r.Spies) Assert.AreEqual(s.Built - (s == r.Spies[r.Spies.Count - 1] || s == r.Spies[r.Spies.Count - 2] ? 1 : 0), s.TornDown, s.Label); }
            Assert.IsNull(GameApp.Current); Assert.AreEqual(passes, FramePasses.All.Count);
        }

        [Test] public void A_pass_that_a_view_forgot_is_taken_out()
        {
            ExpectErrors(); int passes = FramePasses.All.Count; using (var r = new Rig()) { r.Views = c => { c.Session("sloppy", () => new Sloppy()); }; r.Play(); Assert.IsTrue(HasForgotten()); r.App.ToTitle(); r.Frame(2); r.App.Context.Notices.TryTake(out _); int n = 0; foreach (IFramePass p in FramePasses.All) if (p is Sloppy.Forgotten) n++; Assert.LessOrEqual(n, 1); } Assert.AreEqual(passes, FramePasses.All.Count);
        }
        static bool HasForgotten() { foreach (IFramePass p in FramePasses.All) if (p is Sloppy.Forgotten) return true; return false; }
        sealed class Sloppy : IGameView
        {
            public sealed class Forgotten : IFramePass { public string Name => "Forgotten"; public FramePassEvent Event => FramePassEvent.AfterOpaque; public int Order => 0; public bool Prepare(Camera camera, int width, int height) => false; public void Render(UnityEngine.Rendering.CommandBuffer cmd, Camera camera, in FrameTargets targets) { } }
            public string Name => "Sloppy"; public int Order => 5; public IEnumerator<float> Build(GameContext g) { FramePasses.Register(new Forgotten()); yield return 1f; } public void OnEvent(in SimEvent e) { } public void Frame(in FrameInfo f) { } public void Teardown() { }
        }

        [Test] public void Two_sessions_in_a_row_are_the_same()
        {
            using (var r = new Rig())
            {
                r.Launch.Driver = false; r.Worlds.Length = 900; r.Play("dusk", 3); string a = Life(r); r.App.Retry(false); r.Until(() => r.App.State == FlowState.Loading); r.Until(FlowState.Chase); string b = Life(r); Assert.AreEqual(a, b); StringAssert.Contains("alpha LightningFlash@30", a);
            }
        }
        /// <summary>Plays with hands that depend on nothing but the count of frames and writes down everything a view gets to see.</summary>
        static string Life(Rig r)
        {
            int from = r.Diary.Count; var b = new System.Text.StringBuilder(); SpyView spy = r.Spies[r.Spies.Count - 1]; ControlState c = r.App.Context.Controls;
            for (int i = 0; i < 700; i++) { c.Steer = Mathf.Sin(i * 0.1f); c.Move = new Vector2(Mathf.Cos(i * 0.05f), 1f); if (i % 50 == 10) c.Do(PlayerAction.Interact, i); r.Frame(); FrameInfo f = spy.LastFrame; b.Append(f.Tick).Append(' ').Append(f.Time.ToString("R")).Append(' ').Append(f.Alpha).Append(' ').Append(f.SimDt).Append(f.Paused).Append('\n'); }
            for (int i = from; i < r.Diary.Count; i++) b.Append(r.Diary[i]).Append('\n'); return b.Append(r.World.Save().ToJson()).ToString();
        }

        [Test] public void Nobody_sees_a_half_advanced_world()
        {
            using (var r = new Rig()) { r.Launch.Worker = true; r.Renders = true; r.Worlds.SpinMicroseconds = 1500; r.Worlds.Length = 4000; r.Play(); int elsewhere = 0; for (int i = 0; i < 300; i++) { r.Frame(); if (r.World.TickedOn != Thread.CurrentThread) elsewhere++; Assert.IsTrue(r.App.WorldAway || r.App.Paused); if (i % 40 == 0) { r.App.Pause(true); Assert.IsFalse(r.World.Busy, "asking the application for something waits for the world first"); r.App.Pause(false); } } Assert.AreEqual(0, r.Torn); Assert.Greater(elsewhere, 200, "the simulation has to have run on its own thread"); Assert.AreEqual(0, r.App.Views.Errors); }
        }

        [Test] public void Worker_and_inline_play_the_same_chase_with_the_same_driver()
        {
            string[] life = new string[2]; string[] books = new string[2];
            for (int k = 0; k < 2; k++) using (var r = new Rig()) { r.Launch = LaunchOptions.Parse("{\"scenario\":\"dusk\",\"seed\":\"21\",\"driver\":true,\"until\":\"end\",\"worker\":" + (k == 1 ? "true" : "false") + "}"); r.Renders = true; r.Start(); for (int i = 0; i < 6000 && !r.App.Auto.Finished; i++) r.Frame(); Assert.IsTrue(r.App.Auto.Finished); Assert.IsNull(r.App.Auto.Failure); ToyWorld w = r.World; r.App.Session.Pump.Hold(); w.Commands.RemoveRange(600, w.Commands.Count - 600); life[k] = Text(w); r.Until(FlowState.Result); books[k] = r.Saves.Books[0].Id; }
            Assert.AreEqual(life[0], life[1]); Assert.AreEqual(books[0], books[1]);
        }
        static string Text(ToyWorld w) { var b = new System.Text.StringBuilder(); for (int i = 0; i < w.Log.Count && w.Log[i].Tick <= 600; i++) b.Append(w.Log[i]).Append('\n'); foreach (PlayerCommand c in w.Commands) b.Append(c.Move.X).Append(' ').Append(c.Drive.Steer).Append(' ').Append(c.Action).Append('\n'); return b.ToString(); }

        [Test] public void A_view_that_fails_is_switched_off_and_the_rest_goes_on()
        {
            ExpectErrors(); using (var r = new Rig()) { r.Prepare = s => { if (s.Label == "alpha") s.ThrowInFrame = true; else s.BuildSteps = 2; }; r.Play(); r.Frame(50); SpyView alpha = r.Spies[r.Spies.Count - 2], beta = r.Spies[r.Spies.Count - 1]; Assert.AreEqual(1, alpha.Frames); Assert.Greater(beta.Frames, 50); Assert.Greater(r.App.Views.Errors, 0); r.App.ToTitle(); r.Frame(3); Assert.AreEqual(1, alpha.TornDown, "it still gets to clean up"); }
        }

        [Test] public void A_view_that_cannot_be_built_does_not_stop_the_chase()
        {
            ExpectErrors(); using (var r = new Rig()) { r.Prepare = s => s.ThrowInBuild = s.Label == "alpha"; r.Play(); r.Frame(10); Assert.AreEqual(0, r.Spies[r.Spies.Count - 2].Frames); Assert.Greater(r.Spies[r.Spies.Count - 1].Frames, 5); }
        }

        [TestCase(false)] [TestCase(true)] public void A_simulation_that_breaks_ends_the_chase_and_keeps_the_last_save(bool worker)
        {
            ExpectErrors(); var disk = new MemorySaves();
            using (var r = new Rig(disk)) { r.Launch.Worker = worker; r.Renders = true; r.Worlds.Length = 3000; r.Play(); r.Frame(100); r.App.SaveNow(); r.Frame(2); r.World.FailAt = r.World.Ctx.Tick + 60; r.Until(() => r.App.State != FlowState.Chase); r.Until(FlowState.Title); Assert.IsTrue(r.App.CanResume); string said = ""; while (r.App.Context.Notices.TryTake(out Notice n)) said += n.Text; StringAssert.Contains("Continue", said); r.App.ResumeSaved(); r.Until(FlowState.Chase); r.Frame(100); Assert.AreEqual(FlowState.Chase, r.App.State); }
        }

        [Test] public void A_new_picture_quality_rebuilds_the_views_and_keeps_the_world()
        {
            using (var r = new Rig()) { r.Worlds.Length = 4000; r.Play(); r.Frame(60); ToyWorld w = r.World; int spies = r.Spies.Count, tick = w.Ctx.Tick; r.App.Context.Settings.Quality = QualityLevel.Low; r.App.SettingsChanged(); Assert.AreEqual(QualityLevel.Low, r.App.Context.Quality.Level); r.Until(() => r.App.State == FlowState.Loading); r.Until(FlowState.Chase); Assert.AreSame(w, r.World); Assert.AreEqual(spies + 2, r.Spies.Count); Assert.That(w.Ctx.Tick, Is.InRange(tick, tick + 6)); r.Frame(20); Assert.Greater(w.Ctx.Tick, tick + 15); }
        }

        [Test] public void Settings_are_kept()
        {
            var disk = new MemorySaves(); using (var r = new Rig(disk).Start()) { r.Until(FlowState.Title); r.App.Context.Settings.RadioVolume = 0.25f; r.App.Context.Settings.TargetFps = 120; r.App.SettingsChanged(); r.Frame(100); } using (var r = new Rig(disk).Start()) { r.Until(FlowState.Title); Assert.AreEqual(0.25f, r.App.Context.Settings.RadioVolume); Assert.AreEqual(120, r.App.Context.Settings.TargetFps); }
        }

        [Test] public void A_save_that_cannot_be_written_is_mentioned()
        {
            ExpectErrors(); using (var r = new Rig()) { r.Worlds.Length = 3000; r.Play(); r.Frame(5); var full = new FullDisk(); var w = new SaveWriter(full); w.Write(SaveNode.NewObject(), new SavedChase()); Assert.IsTrue(w.Flush(2000)); Exception e = w.TakeFailure(); Assert.IsInstanceOf<System.IO.IOException>(e); Assert.IsNull(w.TakeFailure()); w.Stop(); }
        }
        sealed class FullDisk : ISaves
        {
            public SaveNode ReadNote(string name) => null; public void WriteNote(string name, SaveNode note) { } public SavedChase Unfinished => null; public SaveNode ReadUnfinished(out bool repaired) { repaired = false; return null; } public void WriteUnfinished(SaveNode world, SavedChase about) => throw new System.IO.IOException("No space left on device"); public void DropUnfinished() { } public bool Settle(ChaseResult result) => false;
        }

        [Test] public void Of_several_waiting_saves_only_the_newest_is_written()
        {
            var slow = new SlowDisk(); var w = new SaveWriter(slow); for (int i = 0; i < 20; i++) w.Write(SaveNode.NewObject().Set("n", i), new SavedChase()); Assert.IsTrue(w.Flush(5000)); w.Stop(); Assert.AreEqual(19, slow.Last); Assert.Less(slow.Writes, 5);
        }
        sealed class SlowDisk : ISaves
        {
            public int Last, Writes; public SaveNode ReadNote(string name) => null; public void WriteNote(string name, SaveNode note) { } public SavedChase Unfinished => null; public SaveNode ReadUnfinished(out bool repaired) { repaired = false; return null; } public void WriteUnfinished(SaveNode world, SavedChase about) { Thread.Sleep(30); Last = world.GetInt("n"); Writes++; } public void DropUnfinished() { } public bool Settle(ChaseResult result) => false;
        }
    }
}
