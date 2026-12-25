using System;
using System.Collections.Generic;
using System.Globalization;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Works through a list of shots and stopping points without a player. The host feeds frames until Finished; it only has to draw those with NeedsRender set, and saves the picture of the frame for which Due is set.
    ///
    /// Long stretches run without views, which are then built for the world as it stands, exactly as after loading a save. The seconds before a picture run with views, so that dust,
    /// exposure and wind look the way they do in play.
    /// </summary>
    public sealed class AutoRun
    {
        /// <summary>Gaps longer than this are skipped without views, seconds.</summary>
        const double LongGap = 20;
        /// <summary>Seconds with views before a picture, when the shot does not say.</summary>
        const float DefaultSettle = 2.5f;

        readonly GameApp _app; readonly LaunchOptions _o; readonly ISnapshotShelf _shelf; readonly ShotCamera _camera = new ShotCamera(); readonly IEnumerator<bool> _script; ShotSpec _shot;
        public AutoRun(GameApp app, LaunchOptions options, ISnapshotShelf shelf) { _app = app; _o = options; _shelf = shelf; _script = Script(); }

        public bool Finished { get; private set; }
        /// <summary>The picture of this frame is part of a shot (or of the frames that lead up to it).</summary>
        public bool NeedsRender { get; private set; }
        /// <summary>The shot whose picture this frame is, or null.</summary>
        public ShotSpec Due { get; private set; }
        public string Failure { get; private set; }
        /// <summary>The shot turns the player's head itself, instead of the driver.</summary>
        internal bool Steers { get; private set; }
        public int Taken { get; private set; }

        /// <summary>Start of every Step.</summary>
        internal void Begin()
        {
            NeedsRender = false; Due = null; Steers = false; if (Finished) return;
            try { if (!_script.MoveNext()) Finished = true; else if (_shot != null) Steers = _camera.Apply(_shot, _app.Context, _app.Now); }
            catch (Exception e) when (e is FormatException || e is InvalidOperationException) { Fail(e.Message); }
        }
        internal void Fail(string why) { Failure = Failure ?? why; Finished = true; NeedsRender = false; Due = null; }

        IEnumerator<bool> Script()
        {
            while (!_app.Booted) yield return true;
            bool page = _o.Page == "title" || _o.Page == "outlook", end = _o.Page == "result" || _o.Page == "review"; var timed = new List<ShotSpec>(); var loose = new List<ShotSpec>(); foreach (ShotSpec s in _o.Shots) (s.When != null && _o.Page != "outlook" ? timed : loose).Add(s);
            ScenarioDef d = _app.Describe(_o.Scenario); double start = d?.StartClock ?? 0; timed.Sort((a, b) => LaunchOptions.Moment(a.When, start).CompareTo(LaunchOptions.Moment(b.When, start)));

            // Where to come in: the first moment anybody wants to see.
            double first = _o.Skip == "end" ? double.PositiveInfinity : _o.Skip != null ? LaunchOptions.Moment(_o.Skip, start) : 0; if (timed.Count > 0 && _o.Skip == null) first = Math.Max(0, LaunchOptions.Moment(timed[0].When, start) - Settle(timed[0]));
            bool blind = timed.Count == 0 && _o.Skip == "end" && loose.Count == 0;   // nobody looks at anything: no views at all
            if (_o.Page == "outlook") _app.ShowOutlook(_o.Scenario, _o.Seed, null); else _app.OpenAt(_o, first, blind, page);
            yield return true; while (_app.Busy) yield return true; if (_app.Failed) { Fail("The world could not be opened."); yield break; }

            if (page || !end) foreach (ShotSpec s in loose) { IEnumerator<bool> take = Take(s, _app.Now); while (take.MoveNext()) yield return true; }
            foreach (ShotSpec s in timed)
            {
                double at = LaunchOptions.Moment(s.When, start), lead = Settle(s);
                if (at - lead - _app.Now > LongGap) { _app.JumpTo(at - lead, false); yield return true; while (_app.Busy) yield return true; }
                IEnumerator<bool> take = Take(s, at); while (take.MoveNext()) yield return true;
            }
            _shot = null;
            if (_o.Until != null && _o.Until != "end") { double until = LaunchOptions.Moment(_o.Until, start); while (_app.Now < until - 1e-6 && !_app.ChaseOver) yield return true; }
            if (_o.Until == "end") while (!_app.ChaseOver) { if (_app.Overtime) { Fail("The chase did not come to an end in time."); yield break; } yield return true; }
            if (!end || page) yield break;

            if (!_app.ChaseOver) { _app.JumpTo(double.PositiveInfinity, false); yield return true; while (_app.Busy) yield return true; }
            while (_app.State != FlowState.Result) { if (_app.Overtime) { Fail("The chase did not come to a result."); yield break; } yield return true; }
            if (_o.Page == "review") { _app.OpenReview(); while (_app.State != FlowState.Review) yield return true; }
            foreach (ShotSpec s in loose) { IEnumerator<bool> take = Take(s, _app.Now); while (take.MoveNext()) yield return true; }
        }

        /// <summary>Lets the views settle in front of the shot's camera and marks the last frames for drawing. The very last one is the picture.</summary>
        IEnumerator<bool> Take(ShotSpec s, double at)
        {
            _shot = s; int frames = s.Frames > 0 ? s.Frames : _app.Context.Quality.StormHistory + 2; double until = Math.Max(at, _app.Now), begin = _app.Now; bool still = _app.State != FlowState.Chase && _app.State != FlowState.Title; float lead = Math.Min(Settle(s), 1.2f);
            // A new camera needs a moment even when the clock is already there: wind and ground around it have to be read first.
            if (until - _app.Now < lead * 0.99 && !(s.Settle == 0f)) until = _app.Now + lead; if (still) { for (int i = 0; i < 30; i++) yield return true; }
            else while (_app.Now < until - (frames + 0.5) * _app.FrameStep) yield return true;
            for (int i = 0; i < frames; i++) { NeedsRender = true; if (i == frames - 1) { Due = s; Taken++; } yield return true; }
        }
        static float Settle(ShotSpec s) => s.Settle >= 0f ? s.Settle : DefaultSettle;

        // ---------------------------------------------------------------- worlds remembered between runs

        /// <summary>One name for everything that decides how a run goes.</summary>
        internal string Key(ScenarioDef d) { ScenarioOptions o = d.Options; return string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}{3}{4}{5}{6}|{7:R}|{8}|{9}", d.Id, d.Seed, o.VehicleDamage, o.PlayerInjury, o.InfiniteFuel, o.Traffic, o.AssistedDriving, o.EarningsMultiplier, o.TornadoProfile, _o.Driver ? "driver " + (_o.Decision ?? "own choice") : "nobody"); }
        internal ISnapshotShelf Shelf => _shelf;
    }
}
