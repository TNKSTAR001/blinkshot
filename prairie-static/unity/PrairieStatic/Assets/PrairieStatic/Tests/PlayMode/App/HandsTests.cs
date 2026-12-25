using System.Collections.Generic;
using NUnit.Framework;
using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Tests.App
{
    /// <summary>From thumbs to commands: what is held, what is pressed once, and who may write when.</summary>
    public sealed class HandsTests
    {
        static GameContext Context() => new GameContext { Settings = new GameSettings(), Controls = new ControlState(), View = new ViewState(), Quality = Quality.For(QualityLevel.High) };

        [Test] public void A_command_carries_everything_that_is_held()
        {
            GameContext g = Context(); var hands = new PlayerHands(g); ControlState c = g.Controls; c.Steer = -0.4f; c.Throttle = 0.8f; c.Brake = 0.1f; c.Handbrake = 1f; c.Move = new Vector2(0.3f, -0.6f); c.Sprint = c.Horn = c.Defrost = true; c.Headlights = false; c.Wipers = WiperMode.High; c.Drive = DriveMode.FourHigh; c.Signal = TurnSignal.Hazard; g.View.Yaw = 2f; g.View.Pitch = -0.3f; g.View.Photo.FocalLength = 200f;
            hands.Next(out PlayerCommand p); Assert.AreEqual(-0.4f, p.Drive.Steer); Assert.AreEqual(0.8f, p.Drive.Throttle); Assert.AreEqual(0.1f, p.Drive.Brake); Assert.AreEqual(1f, p.Drive.Handbrake); Assert.AreEqual(0.3f, p.Move.X); Assert.AreEqual(-0.6f, p.Move.Y); Assert.IsTrue(p.Sprint && p.Drive.Horn && p.Drive.Defrost && p.Drive.Ignition); Assert.IsFalse(p.Drive.Headlights); Assert.AreEqual(WiperMode.High, p.Drive.Wipers); Assert.AreEqual(DriveMode.FourHigh, p.Drive.Drive); Assert.AreEqual(TurnSignal.Hazard, p.Drive.Signal); Assert.AreEqual(2f, p.ViewYaw); Assert.AreEqual(-0.3f, p.ViewPitch); Assert.AreEqual(200f, p.Photo.FocalLength); Assert.IsTrue(p.Drive.Assist); Assert.AreEqual(PlayerAction.None, p.Action);
            g.Settings.AssistedDriving = false; hands.Next(out p); Assert.IsFalse(p.Drive.Assist);
        }

        [Test] public void Presses_go_out_one_per_tick_in_order()
        {
            GameContext g = Context(); var hands = new PlayerHands(g); g.Controls.Do(PlayerAction.ExitVehicle); g.Controls.Do(PlayerAction.TakeProbe, 2); g.Controls.Do(new ActionRequest { Action = PlayerAction.SubmitReport, Report = new SpotterReport { Kind = ReportKind.Funnel, BearingDeg = 285f } });
            hands.Next(out PlayerCommand a); hands.Next(out PlayerCommand b); hands.Next(out PlayerCommand c); hands.Next(out PlayerCommand d); Assert.AreEqual(PlayerAction.ExitVehicle, a.Action); Assert.AreEqual(PlayerAction.TakeProbe, b.Action); Assert.AreEqual(2, b.ActionArg); Assert.AreEqual(ReportKind.Funnel, c.Report.Kind); Assert.AreEqual(285f, c.Report.BearingDeg); Assert.AreEqual(PlayerAction.None, d.Action); Assert.AreEqual(ReportKind.None, d.Report.Kind);
        }

        [Test] public void Broken_numbers_never_reach_the_simulation()
        {
            GameContext g = Context(); var hands = new PlayerHands(g); g.Controls.Steer = float.NaN; g.Controls.Throttle = 7f; g.Controls.Brake = float.PositiveInfinity; g.Controls.Move = new Vector2(-9f, float.NaN); g.View.Yaw = float.NaN; hands.Next(out PlayerCommand p); Assert.AreEqual(0f, p.Drive.Steer); Assert.AreEqual(1f, p.Drive.Throttle); Assert.AreEqual(0f, p.Drive.Brake); Assert.AreEqual(-1f, p.Move.X); Assert.AreEqual(0f, p.Move.Y); Assert.AreEqual(0f, p.ViewYaw);
        }

        static GameContext Driving(out ToyWorld w) { GameContext g = Context(); w = new ToyWorld(new ScenarioDef { Id = "x", Seed = 1 }); w.Player.State.Mode = PlayerMode.Driving; g.Sim = w.Ctx; g.Flow = new NoFlow(); return g; }
        sealed class NoFlow : IGameFlow
        {
            public FlowState State => FlowState.Chase; public float LoadProgress => 0f; public string LoadNote => ""; public bool Paused { get; private set; } public bool CanResume => false; public void ShowOutlook(string scenarioId, ulong? seed, ScenarioOptions options) { } public void StartChase() { } public void ResumeSaved() { } public void Retry(bool newSeed) { } public void Pause(bool paused) => Paused = paused; public void SaveNow() { } public void OpenReview() { } public void ToTitle() { } public void SettingsChanged() { }
        }

        [Test] public void A_pad_drives_and_touch_takes_over_cleanly()
        {
            GameContext g = Driving(out _); var pad = new HandInput { UsingPad = true, SteerAxis = 1f, ThrottleAxis = 0.7f, Held = PadButtons.Horn }; var router = new InputRouter(); for (int i = 0; i < 60; i++) router.Update(g, pad, 1f / 60f, true); Assert.AreEqual(1f, g.Controls.Steer, 1e-3f); Assert.AreEqual(0.7f, g.Controls.Throttle); Assert.IsTrue(g.Controls.Horn);
            pad.UsingPad = false; pad.SteerAxis = pad.ThrottleAxis = 0f; router.Update(g, pad, 1f / 60f, true); Assert.AreEqual(0f, g.Controls.Throttle); Assert.IsFalse(g.Controls.Horn); g.Controls.Throttle = 0.5f; router.Update(g, pad, 1f / 60f, true); Assert.AreEqual(0.5f, g.Controls.Throttle, "with touch in use the router keeps its hands off");
        }

        [Test] public void The_wheel_takes_time_to_turn_and_softens_with_speed()
        {
            GameContext g = Driving(out _); var pad = new HandInput { UsingPad = true, SteerAxis = 1f }; var router = new InputRouter(); router.Update(g, pad, 1f / 60f, true); Assert.That(g.Controls.Steer, Is.InRange(0.01f, 0.1f)); Assert.AreEqual(1f, InputRouter.Authority(0f)); Assert.Less(InputRouter.Authority(30f), 0.4f); Assert.AreEqual(0f, InputRouter.Tilt(0.02f, 1f, 0f), "a hand is never perfectly still"); Assert.Greater(InputRouter.Tilt(0.3f, 1f, 5f), InputRouter.Tilt(0.3f, 1f, 30f)); Assert.AreEqual(-InputRouter.Tilt(0.3f, 1f, 5f), InputRouter.Tilt(-0.3f, 1f, 5f));
        }

        [Test] public void Tilt_steers_only_when_chosen_and_only_the_wheel()
        {
            GameContext g = Driving(out _); var phone = new HandInput { HasTilt = true, TiltRoll = 0.4f }; var router = new InputRouter(); router.Update(g, phone, 1f / 60f, true); Assert.AreEqual(0f, g.Controls.Steer); g.Settings.Steering = SteeringKind.Tilt; g.Controls.Throttle = 0.6f; router.Update(g, phone, 1f / 60f, true); Assert.Greater(g.Controls.Steer, 0.2f); Assert.AreEqual(0.6f, g.Controls.Throttle); router.Update(g, phone, 1f / 60f, false); Assert.AreEqual(0f, g.Controls.Steer, "a pause lets go of the wheel");
        }

        [Test] public void A_page_that_has_the_pad_keeps_it()
        {
            GameContext g = Driving(out _); g.View.InterfaceHasPad = true; var pad = new HandInput { UsingPad = true, ThrottleAxis = 1f, Pressed = PadButtons.Action | PadButtons.Pause }; new InputRouter().Update(g, pad, 1f / 60f, true); Assert.AreEqual(0f, g.Controls.Throttle); Assert.IsFalse(g.Controls.TryTakeAction(out _)); Assert.IsFalse(g.Flow.Paused);
        }

        [Test] public void Pad_buttons_do_what_they_say()
        {
            GameContext g = Driving(out ToyWorld w); var pad = new HandInput { UsingPad = true }; var router = new InputRouter();
            pad.Pressed = PadButtons.Headlights; router.Update(g, pad, 0.016f, true); Assert.IsTrue(g.Controls.HighBeams); router.Update(g, pad, 0.016f, true); Assert.IsFalse(g.Controls.Headlights); router.Update(g, pad, 0.016f, true); Assert.IsTrue(g.Controls.Headlights); Assert.IsFalse(g.Controls.HighBeams);
            pad.Pressed = PadButtons.NextView; g.View.Active = CameraMode.Cockpit; router.Update(g, pad, 0.016f, true); Assert.AreEqual(CameraMode.Hood, g.View.Requested); Assert.AreEqual(CameraMode.Chase, InputRouter.NextView(CameraMode.Hood, true)); Assert.AreEqual(CameraMode.Cockpit, InputRouter.NextView(CameraMode.Chase, true)); Assert.AreEqual(CameraMode.ThirdPerson, InputRouter.NextView(CameraMode.FirstPerson, false));
            w.Player.State.Mode = PlayerMode.OnFoot; pad.Pressed = PadButtons.Shutter; router.Update(g, pad, 0.016f, true); Assert.IsFalse(g.Controls.TryTakeAction(out _), "no camera in hand, no picture"); w.Player.State.Held = HeldItem.Camera; router.Update(g, pad, 0.016f, true); Assert.IsTrue(g.Controls.TryTakeAction(out ActionRequest a)); Assert.AreEqual(PlayerAction.TakePhoto, a.Action);
            pad.Pressed = PadButtons.None; pad.Held = PadButtons.ZoomIn; float before = g.View.Photo.FocalLength; for (int i = 0; i < 30; i++) router.Update(g, pad, 1f / 30f, true); Assert.Greater(g.View.Photo.FocalLength, before * 2f); pad.Held = PadButtons.None; pad.Pressed = PadButtons.Pause; router.Update(g, pad, 0.016f, true); Assert.IsTrue(g.Flow.Paused);
        }

        [Test] public void Without_an_interface_back_pauses_and_resumes()
        {
            using (var r = new Rig()) { r.Worlds.Length = 3000; r.Views = c => c.Missing("interface"); r.Play(); r.Input.Pressed = PadButtons.Back; r.Frame(); Assert.IsTrue(r.App.Paused); r.Input.Pressed = PadButtons.None; r.Frame(3); r.Input.Pressed = PadButtons.Back; r.Frame(); Assert.IsFalse(r.App.Paused); }
        }

        [Test] public void Controls_reach_the_ticks_of_a_running_chase()
        {
            using (var r = new Rig()) { r.Worlds.Length = 3000; r.Play(); ControlState c = r.App.Context.Controls; c.Steer = 0.25f; c.Throttle = 0.5f; c.Do(PlayerAction.TakeProbe, 1); c.Do(PlayerAction.PlaceProbe, 1); int from = r.World.Commands.Count; r.Frame(10); List<PlayerCommand> all = r.World.Commands; Assert.AreEqual(PlayerAction.TakeProbe, all[from].Action); Assert.AreEqual(PlayerAction.PlaceProbe, all[from + 1].Action); for (int i = from; i < all.Count; i++) { Assert.AreEqual(0.25f, all[i].Drive.Steer); Assert.AreEqual(0.5f, all[i].Drive.Throttle); } Assert.AreEqual(2, r.World.Actions.Count); }
        }
    }
}
