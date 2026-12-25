using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PrairieStatic.Game;
using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Runner.Host
{
    /// <summary>One run of the game from launch options to exit code.</summary>
    public sealed class Host
    {
        /// <summary>What is left of a run once the game is gone.</summary>
        public sealed class Outcome { public int Exit; public WatchedWorld World; public string Failure; public int Pictures; public double Wall; }

        readonly HostOptions _o; readonly List<string> _errors = new List<string>(); readonly Dictionary<string, int> _warnings = new Dictionary<string, int>(); readonly List<string> _standIns = new List<string>(); IFrameSource _screen;
        public Host(HostOptions o) { _o = o; }

        public int Run()
        {
            string temporary = _o.Data == null ? HostInfo.Temporary() : null, data = Path.GetFullPath(_o.Data ?? temporary); Directory.CreateDirectory(data);
            RunnerHost.Headless = true; RunnerHost.DataPath = data; RunnerHost.ScreenWidth = _o.Width; RunnerHost.ScreenHeight = _o.Height; RunnerHost.ResourcePath = Assets.Resources(); RunnerHost.SetLogSink(Log);
            PlatformServices.Input = null; PlatformServices.Haptics = null; PlatformServices.Info = new HostInfo(data);
            try
            {
                if (_o.Launch.Shots.Count > 0 && _o.Render) { _screen = Screens.Open(_o.Width, _o.Height, out string why); if (_screen == null) { Say("Pictures cannot be drawn: " + why + ". --no-render goes through the motions without them."); return 3; } Say("drawing with " + _screen.Name); }
                if (_o.Compare) return Compare();
                Outcome r = Play(_o.Launch.Worker == true); Report(r); return Close(r);
            }
            finally { _screen?.Dispose(); if (temporary != null) try { Directory.Delete(temporary, true); } catch (IOException) { } }
        }

        // ---------------------------------------------------------------- playing

        Outcome Play(bool worker, bool shelf = true, bool fingerprints = false)
        {
            LaunchOptions launch = _o.Launch; launch.Worker = worker; var worlds = new WatchedWorlds(new SimWorlds(true, _o.StandIns ? () => StandIns.Fill(_standIns) : (Func<SystemRegistry>)null), fingerprints); SnapshotFolder kept = shelf && _o.Snapshots != null ? new SnapshotFolder(_o.Snapshots) : null;
            var setup = new AppSetup { Launch = launch, Worlds = worlds, Snapshots = kept, Saves = _o.Data != null ? null : new MemorySaves() }; var clock = Stopwatch.StartNew(); var r = new Outcome(); int errors = _errors.Count;
            GameApp app = GameDriver.Start(setup); float dt = 1f / (launch.Fps > 0 ? launch.Fps : 60); double nextWord = 5; string state = null; SimContext seen = null;
            try
            {
                while (!app.Auto.Finished)
                {
                    GameDriver.Update(dt); ShotSpec due = app.Auto.Due; if (app.Context.Sim != null && app.Session != null && !app.Session.Ticket.Backdrop) seen = app.Context.Sim; else if (seen == null) seen = app.Context.Sim;
                    if (app.Auto.NeedsRender && _screen != null) { GameDriver.Render(); if (due != null) { Save(due, app); r.Pictures++; } } else GameApp.EndFrame();
                    if (_errors.Count - errors > 200) { r.Failure = "Too many errors."; break; }
                    if (clock.Elapsed.TotalSeconds > _o.Timeout) { r.Failure = "Stopped after " + _o.Timeout.ToString(CultureInfo.InvariantCulture) + " s of real time, at " + Summary.Span(app.Now) + " in the game."; break; }
                    if (!_o.Verbose || clock.Elapsed.TotalSeconds < nextWord && app.State.ToString() == state) continue; if (state != app.State.ToString()) state = app.State.ToString(); nextWord = clock.Elapsed.TotalSeconds + 5; Say("  " + state + ", " + Summary.Span(app.Session != null && app.Context.Sim != null ? app.Context.Sim.Time : 0) + " in the game");
                }
                if (r.Failure == null) r.Failure = app.Auto.Failure; GameApp.BeginFrame(); r.World = seen != null ? worlds.Of(seen) : null;
                if (kept != null && kept.Found > 0) Say("started from a remembered world at " + Summary.Span(kept.Found / 60.0)); if (_standIns.Count > 0) Say("NOT THE REAL SIMULATION: stand-ins for " + string.Join(", ", _standIns)); if (app.Catalog.Absent.Count > 0) Say("views missing from this build: " + string.Join(", ", app.Catalog.Absent));
            }
            finally { r.Wall = clock.Elapsed.TotalSeconds; GameDriver.Stop(); }
            return r;
        }

        void Save(ShotSpec shot, GameApp app)
        {
            Directory.CreateDirectory(_o.Out); string file = Path.GetFullPath(Path.Combine(_o.Out, shot.Name + ".png")); byte[] rgba = _screen.Capture(out int w, out int h); Png.Write(file, rgba, w, h); Say("  " + file + "  (" + Summary.Span(app.Now) + " in the game, " + app.State + ")");
        }

        // ---------------------------------------------------------------- telling

        void Report(Outcome r)
        {
            WatchedWorld w = r.World; if (w == null) return;
            if (_o.Summary) { string text = Summary.Write(w, _o.Launch.Driver ? _o.Launch.Decision ?? "own choice" : null, r.Wall, w.StartedAt); if (_o.SummaryFile != null) { Text(_o.SummaryFile, text); } else Console.WriteLine("\n" + text); }
            if (_o.Events != null) { var b = new StringBuilder(); IEventLog log = w.Context.Events; for (int i = 0; i < log.Count; i++) b.Append(log[i]).Append('\n'); Text(_o.Events, b.ToString()); }
            if (_o.Track != null) Text(_o.Track, w.TrackText); if (_o.EndSave != null) Text(_o.EndSave, w.PlainSave().ToJson());
        }
        void Text(string file, string text) { string full = Path.GetFullPath(file); Directory.CreateDirectory(Path.GetDirectoryName(full)); File.WriteAllText(full, text); Say("  " + full); }

        int Close(Outcome r)
        {
            foreach (KeyValuePair<string, int> k in _warnings.Take(_o.Warnings)) if (!_o.Quiet && !_o.Verbose) Console.Error.WriteLine("warning: " + k.Key + (k.Value > 1 ? " (" + k.Value + " times)" : "")); if (_warnings.Count > _o.Warnings) Console.Error.WriteLine("and " + (_warnings.Count - _o.Warnings) + " more kinds of warning");
            if (_errors.Count > 0) { Console.Error.WriteLine(_errors.Count + " logged errors, first ones above."); if (r.Failure != null) Console.Error.WriteLine(r.Failure); return 1; }
            if (r.Failure != null) { Console.Error.WriteLine("The run did not get where it should: " + r.Failure); return 3; } return RunnerHost.ExitCode;
        }

        void Log(LogType type, string message)
        {
            switch (type)
            {
                case LogType.Error: case LogType.Exception: case LogType.Assert: lock (_errors) _errors.Add(message); if (_errors.Count <= 20) Console.Error.WriteLine((type == LogType.Exception ? "exception: " : "error: ") + message); break;
                case LogType.Warning: { string key = message.Split('\n')[0]; lock (_warnings) _warnings[key] = _warnings.TryGetValue(key, out int n) ? n + 1 : 1; if (_o.Verbose) Console.Error.WriteLine("warning: " + message); break; }
                default: if (_o.Verbose) Console.WriteLine(message); break;
            }
        }
        void Say(string s) { if (!_o.Quiet) Console.WriteLine(s); }

        // ---------------------------------------------------------------- the same evening twice

        /// <summary>Once with the ticks inside the frame, once on their own thread: the events, the whole saved state and the tracks have to be the same to the last bit.</summary>
        int Compare()
        {
            if (_o.Launch.Until == null && _o.Launch.Shots.Count == 0) _o.Launch.Until = "120"; Say("first run: ticks inside the frame"); Outcome a = Play(false, false, true); int end = Close(a); if (end != 0) return end;
            Say(FormattableString.Invariant($"  {a.Wall:0.0} s\nsecond run: ticks on their own thread")); Outcome b = Play(true, false, true); end = Close(b); if (end != 0) return end; Say(FormattableString.Invariant($"  {b.Wall:0.0} s"));
            IEventLog x = a.World.Context.Events, y = b.World.Context.Events; int n = Math.Min(a.World.Context.Tick, b.World.Context.Tick); string different = null;
            for (int i = 0; i < Math.Min(a.World.Fingerprints.Count, b.World.Fingerprints.Count) && different == null; i++) if (a.World.Fingerprints[i] != b.World.Fingerprints[i]) different = "the saved state differs from minute " + (i + 1) + " on";
            for (int i = 0; i < Math.Max(x.Count, y.Count); i++) { string p = i < x.Count && x[i].Tick <= n ? x[i].ToString() : null, q = i < y.Count && y[i].Tick <= n ? y[i].ToString() : null; if (p == null && q == null) break; if (p != q) { different = (different != null ? different + "; " : "") + "first event that differs:\n  " + (p ?? "none") + "\n  " + (q ?? "none"); break; } }
            for (int i = 0; i < Math.Min(a.World.Track.Count, b.World.Track.Count); i++) if (a.World.Track[i].Line() != b.World.Track[i].Line()) { different = (different != null ? different + "\n" : "") + "first place that differs:\n  " + a.World.Track[i].Line() + "\n  " + b.World.Track[i].Line(); break; }
            if (a.World.Context.Tick == b.World.Context.Tick && different == null && a.World.PlainSave().ToJson() != b.World.PlainSave().ToJson()) different = "the saves at the end differ";
            if (different != null) { Console.Error.WriteLine("NOT THE SAME: " + different); return 4; }
            Say("the same: " + x.Count + " events, " + a.World.Track.Count + " places, " + a.World.Fingerprints.Count + " saves by the minute" + (a.World.Context.Tick == b.World.Context.Tick ? ", and the save at the end" : ""));  return 0;
        }
    }

    /// <summary>Somewhere to draw. Implemented by the renderer's adapter when there is one in the build.</summary>
    public interface IFrameSource : IDisposable
    {
        string Name { get; }
        /// <summary>The frame that was just rendered, as eight-bit RGBA with the first row at the top.</summary>
        byte[] Capture(out int width, out int height);
    }

    public static partial class Screens
    {
        /// <summary>Null, with the reason, when this build or this machine cannot draw.</summary>
        public static IFrameSource Open(int width, int height, out string why) { IFrameSource s = null; string reason = "this build has no renderer"; Make(width, height, ref s, ref reason); why = reason; return s; }
        static partial void Make(int width, int height, ref IFrameSource screen, ref string why);
    }

    public static class Assets
    {
        /// <summary>The game's Resources folder: next to the program, or found from the source tree it was built in.</summary>
        public static string Resources()
        {
            string fixedPath = Environment.GetEnvironmentVariable("PRAIRIE_RESOURCES"); if (!string.IsNullOrEmpty(fixedPath)) return fixedPath;
            foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory }) for (var d = new DirectoryInfo(start); d != null; d = d.Parent) foreach (string sub in new[] { "unity/PrairieStatic/Assets/PrairieStatic/Resources", "prairie-static/unity/PrairieStatic/Assets/PrairieStatic/Resources" }) { string p = Path.Combine(d.FullName, sub); if (Directory.Exists(p)) return p; }
            return null;
        }
    }
}
