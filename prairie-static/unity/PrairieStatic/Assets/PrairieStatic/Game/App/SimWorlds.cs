#if !PS_NO_SESSION
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>The worlds of the product: SimWorld, with a name for each evening and a stopwatch on each system.</summary>
    public sealed class SimWorlds : IWorldSource
    {
        readonly bool _repeatable; readonly Func<SystemRegistry> _parts;
        /// <summary>repeatable: two runs of the same evening carry the same name, so their saves can be compared. A player's evenings are all different, or the books would pay only the first.</summary>
        public SimWorlds(bool repeatable = false, Func<SystemRegistry> parts = null) { _repeatable = repeatable; _parts = parts ?? SystemRegistry.Standard; }

        public string DefaultScenario => Scenarios.Default;
        public ScenarioDef Scenario(string id) => Scenarios.Create(id);
        public IWorld Create(ScenarioDef scenario) => new Live(new SimWorld(_parts(), scenario, _repeatable ? null : Name(scenario)));
        public IWorld Load(SaveNode save) => new Live(SimWorld.Load(_parts(), save));

        static string Name(ScenarioDef d) => string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2:yyyyMMddHHmmssfff}", d.Id, d.Seed, DateTime.UtcNow);

        sealed class Live : IWorld, ITickMeter
        {
            static readonly double Ms = 1000.0 / Stopwatch.Frequency;
            readonly SimWorld _w; readonly long[] _from, _all, _worst; readonly float[] _smooth;
            public Live(SimWorld w) { _w = w; int n = SimWorld.SystemNames.Count; _from = new long[n]; _all = new long[n]; _worst = new long[n]; _smooth = new float[n]; w.Meter = this; }

            public SimContext Context => _w.Context; public string Id => _w.ChaseId;
            public void Tick(in PlayerCommand command) => _w.Step(in command);
            public SaveNode Save() => _w.Save();
            public void Costs(List<SystemCost> into) { for (int i = 0; i < _all.Length; i++) into.Add(new SystemCost { Name = SimWorld.SystemNames[i], Milliseconds = _smooth[i], Worst = (float)(_worst[i] * Ms), Total = _all[i] * Ms }); }

            void ITickMeter.Begin(int system) => _from[system] = Stopwatch.GetTimestamp();
            void ITickMeter.End(int system) { long t = Stopwatch.GetTimestamp() - _from[system]; _all[system] += t; if (t > _worst[system]) _worst[system] = t; _smooth[system] += ((float)(t * Ms) - _smooth[system]) * (1f / 60f); }
        }
    }
}
#endif
