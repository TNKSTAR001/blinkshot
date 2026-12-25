using System;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class VehicleRigTests
    {
        static Rig Make() { VehicleDef d = VehicleDefs.Create("harrow_1500"); return new Rig(new VehicleState { Id = 1, Def = d, Wheels = new WheelState[4] }, new SimRandom(1, 1)); }

        [Test] public void Free_tumble_keeps_energy_and_angular_momentum_bounded()
        {
            Rig r = Make(); r.Teleport(new Pose3(new Vec3(0, 500, 0), Quat.Identity), Vec3.Zero); r.Omega = new Vec3(3f, 0.4f, 5f); Vec3 i = r.Def.InertiaDiagonal;
            float Energy() { Vec3 w = r.Rot.InverseRotate(r.Omega); return 0.5f * Vec3.Dot(w, Vec3.Scale(i, w)); }
            float e0 = Energy(), worst = 0f; for (int k = 0; k < 240 * 20; k++) { r.Integrate(1f / 240f); worst = MathF.Max(worst, Energy()); }
            Assert.That(worst, Is.LessThan(e0 * 1.001f), "a tumbling body must not gain energy"); Assert.That(Energy(), Is.GreaterThan(e0 * 0.97f), "or lose it by itself");
        }

        [Test] public void Local_and_world_points_are_inverses_and_the_origin_is_published()
        {
            Rig r = Make(); var pose = new Pose3(new Vec3(10, 2, -5), Quat.YawPitchRoll(1f, 0.2f, -0.3f)); r.Teleport(pose, new Vec3(1, 2, 3)); var p = new Vec3(0.4f, 1.1f, -2f); Assert.That((r.ToLocal(r.ToWorld(p)) - p).Length, Is.LessThan(1e-5f)); Assert.That((r.S.Body.Position - pose.Position).Length, Is.LessThan(1e-5f));
        }

        [Test] public void An_impulse_along_a_direction_changes_speed_by_the_effective_mass()
        {
            Rig r = Make(); r.Teleport(Pose3.Identity, Vec3.Zero); var at = new Vec3(0.9f, 0.5f, 2.6f); Vec3 n = new Vec3(-1f, 0f, 0f); float m = r.EffectiveMass(at, n); r.AddImpulse(at, n * 1000f); Assert.That(Vec3.Dot(r.PointVelocity(at), n), Is.EqualTo(1000f / m).Within(0.01f)); Assert.That(m, Is.LessThan(r.Def.Mass));
        }
    }
}
