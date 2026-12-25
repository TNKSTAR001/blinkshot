using NUnit.Framework;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Tests
{
    public sealed class CoreStateTests
    {
        [Test] public void Settings_survive_a_round_trip_and_ignore_nonsense()
        {
            var s = new GameSettings { MasterVolume = 0.25f, LeftHanded = true, Steering = SteeringKind.Tilt, TextScale = 1.5f, Units = UnitSystem.Metric, Quality = QualityLevel.Low, TargetFps = 120, ReducedMotion = true }; s.ControlOffsets["steer"] = new Vector2(12f, -30f);
            var n = SaveNode.NewObject(); s.Save(n); GameSettings r = GameSettings.Load(SaveNode.Parse(n.ToJson()));
            Assert.That(r.MasterVolume, Is.EqualTo(0.25f)); Assert.That(r.LeftHanded, Is.True); Assert.That(r.Steering, Is.EqualTo(SteeringKind.Tilt)); Assert.That(r.TextScale, Is.EqualTo(1.5f)); Assert.That(r.Units, Is.EqualTo(UnitSystem.Metric)); Assert.That(r.Quality, Is.EqualTo(QualityLevel.Low));
            Assert.That(r.TargetFps, Is.EqualTo(120)); Assert.That(r.ReducedMotion, Is.True); Assert.That(r.ControlOffsets["steer"], Is.EqualTo(new Vector2(12f, -30f)));
            GameSettings bad = GameSettings.Load(SaveNode.Parse("{\"sound\":{\"master\":900,\"weather\":\"loud\"},\"display\":{\"fps\":17,\"quality\":\"Potato\",\"units\":\"99\"},\"controls\":[]}")); var d = new GameSettings();
            Assert.That(bad.MasterVolume, Is.EqualTo(d.MasterVolume)); Assert.That(bad.WeatherVolume, Is.EqualTo(d.WeatherVolume)); Assert.That(bad.TargetFps, Is.EqualTo(60)); Assert.That(bad.Quality, Is.EqualTo(d.Quality)); Assert.That(bad.Units, Is.EqualTo(d.Units)); Assert.That(GameSettings.Load(null).TargetFps, Is.EqualTo(60));
        }

        [Test] public void Only_the_lights_that_matter_are_kept()
        {
            var f = new LightField(); f.Begin(Vector3.zero, 4); for (int i = 0; i < 40; i++) f.Submit(LocalLight.Point(new Vector3(0, 0, 10 + i * 10), Color.white, 12f)); LocalLight mine = LocalLight.Point(new Vector3(0, 0, 300), Color.white, 12f); mine.Importance = 500f; f.Submit(mine); f.Submit(LocalLight.Point(Vector3.zero, Color.black, 12f));
            var kept = new System.Collections.Generic.List<float>(); for (int i = 0; i < f.Count; i++) kept.Add(f[i].Position.z);
            Assert.That(kept, Is.EquivalentTo(new[] { 10f, 20f, 30f, 300f }), "the nearest three, and the far lamp that was marked important"); f.Begin(Vector3.zero, 0); f.Submit(mine); Assert.That(f.Count, Is.EqualTo(0));
        }

        [Test] public void Controls_let_go_completely_and_actions_keep_their_order()
        {
            var c = new ControlState { Throttle = 1f, Steer = -0.4f, Move = Vector2.one, Sprint = true, Headlights = false }; c.AddLook(new Vector2(0.1f, 0.2f)); c.AddLook(new Vector2(0.1f, 0f)); Assert.That(c.TakeLook().x, Is.EqualTo(0.2f).Within(1e-6f)); Assert.That(c.TakeLook(), Is.EqualTo(Vector2.zero));
            for (int i = 0; i < 20; i++) c.Do(PlayerAction.Interact, i); int taken = 0; while (c.TryTakeAction(out ActionRequest a)) Assert.That(a.Arg, Is.EqualTo(taken++)); Assert.That(taken, Is.EqualTo(6)); c.Release(); Assert.That(c.Throttle, Is.EqualTo(0f)); Assert.That(c.Move, Is.EqualTo(Vector2.zero)); Assert.That(c.Sprint, Is.False); Assert.That(c.Headlights, Is.False, "switches stay where they are");
        }

        [Test] public void Every_quality_level_is_complete_and_dearer_than_the_one_below()
        {
            Quality last = null; foreach (QualityLevel l in new[] { QualityLevel.Low, QualityLevel.Medium, QualityLevel.High, QualityLevel.Ultra })
            {
                Quality q = Quality.For(l); Assert.That(q.Level, Is.EqualTo(l)); Assert.That(q.MinRenderScale, Is.LessThanOrEqualTo(q.RenderScale)); if (last != null) { Assert.That(q.RenderScale, Is.GreaterThan(last.RenderScale)); Assert.That(q.StormSteps, Is.GreaterThan(last.StormSteps)); Assert.That(q.CropNear, Is.GreaterThan(last.CropNear)); Assert.That(q.LocalLights, Is.LessThanOrEqualTo(LightField.MaxLights)); } last = q;
            }
        }

        [Test] public void Teleports_are_not_smeared_across_the_map()
        {
            MotionState a = MotionState.At(new Vec3(0, 0, 0), Quat.Identity), b = MotionState.At(new Vec3(1, 0, 0), Quat.Yaw(0.2f)), far = MotionState.At(new Vec3(900, 0, 0), Quat.Identity); Assert.That(Conv.Between(a, b, 0.5f).Position.X, Is.EqualTo(0.5f).Within(1e-6f)); Assert.That(Conv.Between(a, far, 0.5f).Position.X, Is.EqualTo(900f));
        }
    }
}
