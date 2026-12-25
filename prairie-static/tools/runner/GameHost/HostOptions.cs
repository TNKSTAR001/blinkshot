using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PrairieStatic.Game.App;

namespace PrairieStatic.Runner.Host
{
    /// <summary>What the host itself needs to know. Everything about the game is a launch option and goes there.</summary>
    public sealed class HostOptions
    {
        public LaunchOptions Launch = new LaunchOptions();
        public string Out = "shots"; public int Width = 1560, Height = 720;
        /// <summary>Remembered worlds; null remembers nothing.</summary>
        public string Snapshots = Path.Combine(Path.GetTempPath(), "prairie-static", "snapshots");
        /// <summary>Folder for saves, settings and photos. Null keeps them in memory.</summary>
        public string Data;
        public string Events, EndSave, SummaryFile, Track; public bool Summary, Render = true, Compare, Quiet, Verbose, Help, StandIns = true; public string ListWhat; public double Timeout = 1800; public int Warnings = 20;

        public static HostOptions Read(string[] args)
        {
            var o = new HostOptions(); List<string> rest = o.Launch.Add(args); bool summary = false, noSummary = false;
            for (int i = 0; i < rest.Count; i++)
            {
                string a = rest[i], value = null; int eq = a.IndexOf('='); if (a.StartsWith("--", StringComparison.Ordinal) && eq > 0) { value = a.Substring(eq + 1); a = a.Substring(0, eq); }
                string Value() { if (value != null) return value; if (++i >= rest.Count) throw new FormatException(a + " needs a value"); return rest[i]; }
                switch (a)
                {
                    case "--out": o.Out = Value(); break;
                    case "--size": { string[] p = Value().Split('x'); if (p.Length != 2 || !int.TryParse(p[0], out o.Width) || !int.TryParse(p[1], out o.Height) || o.Width < 64 || o.Height < 64) throw new FormatException("A size looks like 1560x720"); break; }
                    case "--snapshots": o.Snapshots = Value(); break;
                    case "--no-snapshots": o.Snapshots = null; break;
                    case "--data": o.Data = Value(); break;
                    case "--events": o.Events = Value(); break;
                    case "--track": o.Track = Value(); break;
                    case "--save-end": o.EndSave = Value(); break;
                    case "--summary": summary = true; if (value != null) o.SummaryFile = value; break;
                    case "--no-summary": noSummary = true; break;
                    case "--render": o.Render = true; break;
                    case "--no-render": o.Render = false; break;
                    case "--compare": o.Compare = true; break;
                    case "--no-stand-ins": o.StandIns = false; break;
                    case "--timeout": o.Timeout = double.Parse(Value(), CultureInfo.InvariantCulture); break;
                    case "--quiet": case "-q": o.Quiet = true; break;
                    case "--verbose": case "-v": o.Verbose = true; break;
                    case "--help": case "-h": case "help": o.Help = true; break;
                    case "--list": o.ListWhat = Value(); break;
                    default: throw new FormatException("Unknown option " + a + ". --help lists them all.");
                }
            }
            o.Summary = !noSummary && (summary || o.Launch.Until != null || o.Launch.Page == "result" || o.Launch.Page == "review");
            // Pictures of the game as it is played unless something else is asked for; one thread, so that runs are easy to follow in a debugger. --worker tries the other way.
            if (!o.Launch.Worker.HasValue) o.Launch.Worker = false; if (!o.Launch.Automated && o.Launch.Page == "title" && o.Launch.Shots.Count == 0) o.Launch.Until = "5";
            return o;
        }

        public const string Usage = @"
gamehost: opens the game without a screen, plays it, takes pictures of it, and says what happened.

What to open
  --scenario ID            bridge_at_dusk, quiet_evening, wind_lab, strike_lab (--list scenarios)
  --seed N                 another evening
  --option NAME=VALUE      vehicleDamage, playerInjury, infiniteFuel, traffic, assistedDriving, earningsMultiplier, tornadoProfile
  --save FILE              a saved world instead of a scenario
  --page NAME              title, outlook, chase, result, review
  --launch FILE | JSON     all of this in one place; the names are the same
How to play
  --driver                 the scripted driver plays           --decision stay|probe|bridge
  --skip WHEN              run this far without views          --until WHEN | end
  WHEN is seconds since the start (462.5) or the time of day (18:41:42).
What to look at
  --shot ""NAME@WHEN from=PLACE at=PLACE fov=DEG lens=MM ui settle=S frames=N""   repeat for more
    from  cockpit hood chase firstperson thirdperson viewfinder orbit review player probe:0 tower:0
          truck+0,2,-9 (right, up, forward)   tornado+800@225,2 (metres @ bearing, height)   place:relay,1.7   1200,1.7,-340
    at    tornado vortex:3 storm truck player probe:0 place:ID structure:12 bearing:290,6   1200,4,-340
  --views a,b / --without a,b   only these views, or all but these (--list views)
  --no-interface  --overlay  --debug-view  --quality low|medium|high|ultra  --scale 0.7  --size 1560x720  --out DIR
What to keep
  --summary[=FILE] --events FILE --track FILE --save-end FILE
  --snapshots DIR | --no-snapshots   worlds remembered once a minute, so the next picture starts there (default: " + "<temp>/prairie-static/snapshots" + @")
  --data DIR               real saves, settings and photos in a folder; in memory otherwise
Checks
  --compare                play twice, ticks inside the frame and on their own thread, and compare events, saves and tracks
  --strict                 fail when a view reads the world while it could be running
  --worker  --no-render  --no-stand-ins  --timeout SECONDS  --quiet  --verbose
Exit codes: 0 fine, 1 an exception or a logged error, 2 wrong options, 3 the run did not get where it should, 4 the comparison differs.
";
    }
}
