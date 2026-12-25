using System;
using System.Collections.Generic;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Keeps the loading bar honest. Every step weighs what it really took on this phone last time; before there is a last time, what it took on the development machine. The words name the
    /// step that is running.
    /// </summary>
    public sealed class LoadPlan
    {
        readonly Dictionary<string, float> _ms = new Dictionary<string, float>(StringComparer.Ordinal)
        {
            { "world", 2500f }, { "land", 1500f }, { "structures", 1500f }, { "actors", 900f }, { "storm", 400f }, { "effects", 200f }, { "frame", 120f }, { "fields", 120f }, { "warm", 250f }
        };
        static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "start", "Opening up" }, { "redraw", "Redrawing the county" }, { "world", "Laying out the county" }, { "resume", "Finding your place" }, { "land", "Standing up the wheat" }, { "structures", "Raising the barns" }, { "actors", "Checking the truck" }, { "storm", "Building the storm" },
            { "effects", "Settling the dust" }, { "frame", "Waiting for the light" }, { "fields", "Reading the wind" }, { "warm", "Nearly there" }
        };
        readonly List<string> _steps = new List<string>(); int _at; float _done, _all;

        public float Progress { get; private set; }
        public string Note { get; private set; } = "";
        public bool Changed { get; private set; }

        public void Begin(string first) { _steps.Clear(); _at = -1; _done = _all = 0f; Progress = 0f; Add(first); Next(); }
        public void Add(string step) { _steps.Add(step); _all += Expected(step); }
        /// <summary>Moves to the next step. tookMs is what the finished one cost, 0 when unknown.</summary>
        public void Next(float tookMs = 0f)
        {
            if (_at >= 0 && _at < _steps.Count) { string s = _steps[_at]; _done += Expected(s); if (tookMs > 1f) Learn(s, tookMs); }
            if (++_at < _steps.Count && Words.TryGetValue(_steps[_at], out string note)) Note = note; Inside(0f);
        }
        /// <summary>How far the running step is, 0..1.</summary>
        public void Inside(float part)
        {
            float now = _at < _steps.Count ? Expected(_steps[_at]) : 0f, p = _all > 0f ? (_done + now * Math.Min(1f, Math.Max(0f, part))) / _all : 1f; if (p > Progress) Progress = Math.Min(1f, p);   // never backwards, also when steps are added late
        }
        /// <summary>For a step that cannot say how far it is: by the clock, slowing down as it overruns instead of standing at the end.</summary>
        public void ByClock(float elapsedMs) { float x = elapsedMs / Math.Max(1f, _at < _steps.Count ? Expected(_steps[_at]) : 1f); Inside(x < 0.7f ? x : 1f - 0.3f * (float)Math.Exp(-(x - 0.7f) / 0.3f)); }

        float Expected(string step) => _ms.TryGetValue(step, out float v) ? v : 60f;
        void Learn(string step, float ms)
        {
            // Half way to the new figure: one slow start with a cold disk should not spoil the next.
            float before = Expected(step), after = before + (ms - before) * 0.5f; if (Math.Abs(after - before) > before * 0.05f) { _ms[step] = after; Changed = true; }
        }

        public void Read(SaveNode n) { foreach (string k in n.Keys) { float v = n.GetFloat(k); if (v > 0.5f && v < 120000f) _ms[k] = v; } Changed = false; }
        public void Write(SaveNode n) { var keys = new List<string>(_ms.Keys); keys.Sort(StringComparer.Ordinal); foreach (string k in keys) n.Set(k, _ms[k]); Changed = false; }
    }
}
