using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Tests.App
{
    public sealed class ClockTests
    {
        static ToyWorld World(int spin = 0, int failAt = -1) => new ToyWorld(new ScenarioDef { Id = "clock", Seed = 11, MissionId = "toy", StartClock = 66000 }) { SpinMicroseconds = spin, FailAt = failAt };

        /// <summary>Frame times as phones produce them: steady, faster than the ticks, uneven, with stalls.</summary>
        static IEnumerable<Func<int, float>> Rhythms()
        {
            yield return i => 1f / 60f; yield return i => 1f / 120f; yield return i => 1f / 30f; yield return i => 0.0166f + 0.004f * Mathf.Sin(i * 1.7f); yield return i => i % 50 == 49 ? 0.4f : 0.0171f; yield return i => 0.003f + 0.03f * ((i * 7919 % 100) / 100f);
        }

        [Test] public void Worker_and_inline_runs_end_in_the_same_world()
        {
            int k = 0;
            foreach (Func<int, float> rhythm in Rhythms())
            {
                string a = Run(rhythm, false, out ToyWorld inline, out _), b = Run(rhythm, true, out ToyWorld worker, out bool elsewhere); k++;
                Assert.AreEqual(a, b, "rhythm " + k); Assert.AreEqual(inline.Commands.Count, worker.Commands.Count); for (int i = 0; i < inline.Commands.Count; i++) Assert.AreEqual(inline.Commands[i], worker.Commands[i], "command " + i + " of rhythm " + k); Assert.IsTrue(elsewhere, "the worker never ran a tick in rhythm " + k);
            }
        }
        static string Run(Func<int, float> rhythm, bool threaded, out ToyWorld world, out bool elsewhere)
        {
            world = World(); var pump = new SimPump(world, threaded) { Pilot = new ToyPilot() }; var clock = new FrameClock(); clock.Expect(60); elsewhere = false; const int End = 1500;
            for (int i = 0; world.Ctx.Tick < End - 8; i++) { pump.Hold(); if (world.TickedOn != null && world.TickedOn != Thread.CurrentThread) elsewhere = true; pump.Advance(clock.Step(rhythm(i))); pump.Release(clock.Next); }
            pump.Hold(); pump.Skip(End - world.Ctx.Tick); pump.Stop(); return world.Save().ToJson();
        }

        [Test] public void The_picture_never_leaves_the_last_two_ticks_and_never_runs_backwards()
        {
            foreach (bool threaded in new[] { false, true })
                foreach (Func<int, float> rhythm in Rhythms())
                {
                    ToyWorld w = World(); var pump = new SimPump(w, threaded); var clock = new FrameClock(); clock.Expect(60); double last = 0, moved = 0;
                    for (int i = 0; i < 700; i++)
                    {
                        pump.Hold(); pump.Advance(clock.Step(rhythm(i))); double t = pump.Time, end = w.Ctx.Tick / 60.0;
                        Assert.GreaterOrEqual(t, last - 1e-9); Assert.LessOrEqual(t, end + 1e-9); Assert.GreaterOrEqual(t, end - 1 / 60.0 - 1e-6); Assert.That(pump.Alpha, Is.InRange(0f, 1f)); Assert.AreEqual((w.Ctx.Tick - 1 + pump.Alpha) / 60.0, t, 2e-5); moved += pump.SimDt; last = t; pump.Release(clock.Next);
                    }
                    pump.Stop(); Assert.AreEqual(last, moved, 0.01, "SimDt has to add up to the time on screen");
                }
        }

        [Test] public void Sixty_frames_are_sixty_ticks_for_an_hour()
        {
            ToyWorld w = World(); var pump = new SimPump(w, false); for (int i = 0; i < 60 * 60 * 10; i++) pump.Advance(1f / 60f); Assert.AreEqual(36000, w.Ctx.Tick);
            w = World(); pump = new SimPump(w, false); for (int i = 0; i < 30 * 60 * 10; i++) pump.Advance(1f / 30f); Assert.AreEqual(36000, w.Ctx.Tick); w = World(); pump = new SimPump(w, false); for (int i = 0; i < 120 * 60 * 5; i++) pump.Advance(1f / 120f); Assert.AreEqual(18000, w.Ctx.Tick);
        }

        [Test] public void Standing_still_runs_nothing()
        {
            ToyWorld w = World(); var pump = new SimPump(w, true); pump.Advance(1f / 60f); int tick = w.Ctx.Tick; double time = pump.Time; for (int i = 0; i < 20; i++) { pump.Hold(); pump.Advance(0f); Assert.AreEqual(0f, pump.SimDt); } Assert.AreEqual(tick, w.Ctx.Tick); Assert.AreEqual(time, pump.Time, 1e-12); pump.Stop();
        }

        [Test] public void A_stall_slows_the_world_instead_of_piling_up_ticks()
        {
            ToyWorld w = World(); var pump = new SimPump(w, false); pump.Advance(1f / 60f); int before = w.Ctx.Tick; pump.Advance(3f); Assert.LessOrEqual(w.Ctx.Tick - before, SimPump.MostTicksPerFrame);
        }

        [TestCase(false)] [TestCase(true)] public void A_failing_tick_reaches_the_main_thread_and_the_pump_still_stops(bool threaded)
        {
            ToyWorld w = World(0, 20); var pump = new SimPump(w, threaded); InvalidOperationException caught = null;
            for (int i = 0; i < 60 && caught == null; i++) { try { pump.Hold(); pump.Advance(1f / 60f); pump.Release(1f / 60f); } catch (InvalidOperationException e) { caught = e; } }
            Assert.IsNotNull(caught); Assert.AreEqual("the toy broke", caught.Message); pump.Stop();
        }

        [Test] public void Hands_are_asked_once_per_tick_on_the_main_thread()
        {
            ToyWorld w = World(300); var hands = new CountingHands(); var pump = new SimPump(w, true) { Commands = hands }; for (int i = 0; i < 200; i++) { pump.Hold(); pump.Advance(1f / 60f); pump.Release(1f / 60f); } pump.Hold(); pump.Stop();
            Assert.AreEqual(w.Ctx.Tick, hands.Asked); Assert.IsTrue(hands.AlwaysMain); for (int i = 0; i < w.Commands.Count; i++) Assert.AreEqual(i, w.Commands[i].ActionArg, "commands arrive in the order they were given");
        }
        sealed class CountingHands : ICommandSource { public int Asked; public bool AlwaysMain = true; readonly Thread _main = Thread.CurrentThread; public void Next(out PlayerCommand c) { c = default; c.ActionArg = Asked++; if (Thread.CurrentThread != _main) AlwaysMain = false; } }

        [Test] public void Punctual_frames_get_the_step_that_was_promised()
        {
            var clock = new FrameClock(); clock.Expect(60); double real = 0, given = 0;
            for (int i = 0; i < 4000; i++) { float raw = 1f / 60f + 0.0012f * Mathf.Sin(i * 2.3f), promised = clock.Next, step = clock.Step(raw); Assert.AreEqual(promised, step, 1e-7f); Assert.AreEqual(1f / 60f, step, 0.0016f); real += raw; given += step; }
            Assert.AreEqual(real, given, 0.02, "the world must not drift from the clock");
        }

        [Test] public void A_new_rhythm_is_picked_up_within_a_few_frames()
        {
            var clock = new FrameClock(); clock.Expect(60); double real = 0, given = 0; for (int i = 0; i < 300; i++) { real += 1.0 / 30; given += clock.Step(1f / 30f); } Assert.AreEqual(1f / 30f, clock.Next, 0.001f); Assert.AreEqual(real, given, 0.05);
        }
    }
}
