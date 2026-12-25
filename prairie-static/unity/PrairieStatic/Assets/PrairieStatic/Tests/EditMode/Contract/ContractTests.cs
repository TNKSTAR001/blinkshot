using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PrairieStatic.Sim.Tests
{
    public class ContractTests
    {
        static void Near(Vec3 a, Vec3 b, float eps, string what) => Assert.That((a - b).Length, Is.LessThan(eps), what + ": " + a + " vs " + b);

        [Test] public void HeadingsFollowTheCompass()
        {
            Near(Quat.Yaw(90f * MathX.Deg2Rad).Forward, Vec3.Right, 1e-5f, "heading 90 is east");
            Near(Quat.YawPitchRoll(0f, 30f * MathX.Deg2Rad, 0f).Forward, new Vec3(0f, -0.5f, 0.8660254f), 1e-5f, "positive pitch looks down");
            Vec2 w = MathX.WindVector(270f, 10f); Near(new Vec3(w.X, 0f, w.Y), new Vec3(10f, 0f, 0f), 1e-3f, "wind from the west blows east");
            Assert.That(MathX.WindFromDeg(new Vec3(w.X, 0f, w.Y)), Is.EqualTo(270f).Within(0.01f));
        }

        [Test] public void MatrixAndQuaternionAgree()
        {
            var rng = new SimRandom(1, 2);
            for (int i = 0; i < 2000; i++)
            {
                var q = new Quat(rng.Gaussian(), rng.Gaussian(), rng.Gaussian(), rng.Gaussian()).Normalized; Vec3 v = rng.OnUnitSphere() * 3f;
                Near(Mat3.FromQuat(q) * v, q.Rotate(v), 1e-4f, "matrix"); Near(Mat3.FromQuat(q).ToQuat().Rotate(v), q.Rotate(v), 2e-3f, "back to quaternion");
                Vec3 f = rng.OnUnitSphere(); Near(Quat.LookRotation(f, Vec3.Up).Forward, f, 1e-3f, "look rotation");
            }
        }

        [Test] public void NoiseIsCentredContinuousAndRepeatable()
        {
            double sum = 0; float worst = 0f;
            for (int i = 0; i < 50000; i++)
            {
                float x = i * 0.137f, a = SimNoise.Perlin3(x, 1.7f, 0.3f, 7), b = SimNoise.Perlin3(x + 0.001f, 1.7f, 0.3f, 7); sum += a; worst = Math.Max(worst, Math.Abs(a - b));
                Assert.That(SimNoise.Perlin3(x, 1.7f, 0.3f, 7), Is.EqualTo(a)); Assert.That(a, Is.InRange(-1.3f, 1.3f));
            }
            Assert.That(sum / 50000, Is.EqualTo(0).Within(0.02)); Assert.That(worst, Is.LessThan(0.02f));
            double t = 86400.0 * 3; Assert.That(Math.Abs(SimNoise.Time1(t, 5) - SimNoise.Time1(t + 0.001, 5)), Is.LessThan(0.02f), "stays smooth after days of simulated time");
        }

        [Test] public void SaveTreeRoundTripsExactly()
        {
            var rng = new SimRandom(3, 4); var bytes = new byte[60000]; for (int i = 0; i < 400; i++) bytes[rng.Range(0, bytes.Length)] = (byte)rng.Range(1, 256);
            var n = SaveNode.NewObject(); n.Set("f", 0.1f).Set("d", 1234567890123.25).Set("s", "q\"\n\u00e9").Set("v", new Vec3(1.1f, -2.2f, 3e-7f)).Set("u", ulong.MaxValue).Set("t", true).Set("rng", rng).SetBytes("map", bytes);
            n.Array_("list").AddObject().Set("k", 3); string text = n.ToJson(); var back = SaveNode.Parse(text);
            Assert.That(back.ToJson(), Is.EqualTo(text)); Assert.That(back.GetFloat("f"), Is.EqualTo(0.1f)); Assert.That(back.GetVec3("v").Equals(new Vec3(1.1f, -2.2f, 3e-7f))); Assert.That(back.GetULong("u"), Is.EqualTo(ulong.MaxValue));
            Assert.That(back.GetBytes("map"), Is.EqualTo(bytes)); var r2 = new SimRandom(0, 0); back.GetRandom("rng", r2); Assert.That(r2.NextUInt(), Is.EqualTo(rng.NextUInt()));
            Assert.Throws<FormatException>(() => SaveNode.Parse(text.Substring(0, text.Length / 2)));
        }

        [Test] public void CauseChainsWalkBackToTheRoot()
        {
            var log = new EventLog(); int a = log.Add(new SimEvent { Type = SimEventType.TornadoTouchdown }), b = log.Add(new SimEvent { Type = SimEventType.ConnectionFailed, CauseId = a }), c = log.Add(new SimEvent { Type = SimEventType.ComponentDetached, CauseId = b });
            var chain = new List<SimEvent>(); log.GetChain(c, chain); Assert.That(chain.Count, Is.EqualTo(3)); Assert.That(chain[0].Id, Is.EqualTo(a)); Assert.That(chain[2].Id, Is.EqualTo(c));
        }

        [Test] public void SunIsLowAndWestNorthWestAtTheHeroMoment()
        {
            var d = new DistrictDef { Latitude = 37.9f, DayOfYear = 123, SolarNoon = 12.2f }; SolarPosition.Compute(d, 18.7 * 3600, out float az, out float el);
            Assert.That(el * MathX.Rad2Deg, Is.EqualTo(3.7f).Within(0.3f)); Assert.That(az * MathX.Rad2Deg, Is.EqualTo(287f).Within(1.5f));
        }
    }
}
