using System;
using System.Collections.Generic;
using System.Globalization;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>One picture an automated run should take.</summary>
    public sealed class ShotSpec
    {
        public string Name = "shot";
        /// <summary>When: seconds of simulation ("462"), a time of day in the chase ("18:41:42"), or null for as soon as everything has settled.</summary>
        public string When;
        /// <summary>Where the camera stands and what it looks at; see ShotCamera. "player" leaves the camera to the game.</summary>
        public string From = "player", At;
        /// <summary>Vertical field of view in degrees, or a 35 mm equivalent focal length in mm. 0 keeps what the view uses.</summary>
        public float Fov, Lens;
        /// <summary>With the interface drawn over it.</summary>
        public bool Interface;
        /// <summary>Seconds the world and the views run together before the picture, and how many of the last frames are really drawn. Below 0: chosen from the quality level.</summary>
        public float Settle = -1f; public int Frames = -1;

        /// <summary>"funnel@18:42:00 from=pulloff at=tornado fov=35 ui". Everything after the name is optional and separated by spaces or semicolons.</summary>
        public static ShotSpec Parse(string text)
        {
            string[] parts = text.Split(new[] { ' ', ';' }, StringSplitOptions.RemoveEmptyEntries); if (parts.Length == 0) throw new FormatException("Empty shot"); var s = new ShotSpec();
            int at = parts[0].IndexOf('@'); s.Name = at < 0 ? parts[0] : parts[0].Substring(0, at); if (at >= 0) s.When = parts[0].Substring(at + 1); if (s.Name.Length == 0) s.Name = "shot";
            for (int i = 1; i < parts.Length; i++) { int eq = parts[i].IndexOf('='); s.Set(eq < 0 ? parts[i] : parts[i].Substring(0, eq), eq < 0 ? "on" : parts[i].Substring(eq + 1), text); }
            return s;
        }
        public static ShotSpec Read(SaveNode n) { var s = new ShotSpec(); foreach (string k in n.Keys) s.Set(k, LaunchOptions.Text(n[k]), k); return s; }
        void Set(string key, string value, string context)
        {
            switch (key)
            {
                case "name": Name = value; break; case "time": case "when": When = value; break; case "from": case "camera": From = value; break; case "at": case "look": At = value; break;
                case "fov": Fov = LaunchOptions.Number(value, key); break; case "lens": Lens = LaunchOptions.Number(value, key); break; case "ui": case "interface": Interface = LaunchOptions.Flag(value, key); break;
                case "settle": Settle = LaunchOptions.Number(value, key); break; case "frames": Frames = (int)LaunchOptions.Number(value, key); break;
                default: throw new FormatException("Unknown word '" + key + "' in shot: " + context);
            }
        }
    }

    /// <summary>
    /// Lets a host open any state of the game directly, from JSON (an Android intent, a file) or from a command line. Every automated picture and playthrough goes through these
    /// options, so what gets tested is the game itself. With nothing set the game starts the way a player sees it.
    /// </summary>
    public sealed class LaunchOptions
    {
        public string Scenario; public ulong? Seed;
        /// <summary>Changes to the scenario's own options, by the names in ScenarioOptions: "tornadoProfile", "infiniteFuel", ...</summary>
        public SaveNode Options;
        /// <summary>A saved world to open instead of a fresh one.</summary>
        public string SaveFile;
        /// <summary>Where to go: title, outlook, chase, result, review. Left out, it is the title, or the chase when anything about one is given.</summary>
        public string Page { get => _page ?? (Scenario != null || SaveFile != null || Skip != null || Until != null || Driver ? "chase" : "title"); set => _page = value; } string _page;
        /// <summary>Run this far before anything is shown: seconds or time of day, like a shot.</summary>
        public string Skip;
        /// <summary>Keep going until this moment, or until the chase is over ("end"). Null stops after the last shot.</summary>
        public string Until;
        /// <summary>The scripted driver plays, and which of the three decisions it takes.</summary>
        public bool Driver; public string Decision;
        /// <summary>View ids from GameViews. Only: nothing else. Without: all but these.</summary>
        public readonly List<string> Only = new List<string>(), Without = new List<string>();
        public bool Interface = true;
        /// <summary>Null decides by the number of cores.</summary>
        public bool? Worker;
        /// <summary>Checks that nothing reads the world while it could be running; see WorldGuard. Inline ticks only.</summary>
        public bool Strict;
        public QualityLevel? Quality; public int Fps; public float RenderScale;
        public bool Overlay, DebugView;
        public readonly List<ShotSpec> Shots = new List<ShotSpec>();

        /// <summary>No player at the controls: fixed steps, no smoothing, no saves of its own.</summary>
        public bool Automated => Driver || Shots.Count > 0 || Until != null;
        /// <summary>Goes somewhere other than the ordinary start.</summary>
        public bool Direct => Page != "title";

        public static LaunchOptions Parse(string json) => new LaunchOptions().Add(SaveNode.Parse(json));

        public LaunchOptions Add(SaveNode n)
        {
            foreach (string k in n.Keys)
            {
                if (k == "shots") { SaveNode l = n[k]; for (int i = 0; i < l.Count; i++) Shots.Add(l[i].Kind == SaveNodeKind.String ? ShotSpec.Parse(l[i].AsString) : ShotSpec.Read(l[i])); }
                else if (k == "options") { SaveNode o = n[k]; foreach (string name in o.Keys) Option(name, Text(o[name])); }
                else if ((k == "views" || k == "without") && n[k].Kind == SaveNodeKind.Array) { SaveNode l = n[k]; for (int i = 0; i < l.Count; i++) (k == "views" ? Only : Without).Add(l[i].AsString); }
                else if (!TrySet(k, Text(n[k]))) throw new FormatException("Unknown launch option '" + k + "'");
            }
            return this;
        }

        /// <summary>Takes what it knows from a command line ("--seed 7", "--seed=7", "--no-interface", "--strict") and returns the rest in order.</summary>
        public List<string> Add(IReadOnlyList<string> args)
        {
            var rest = new List<string>();
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i]; if (!a.StartsWith("--", StringComparison.Ordinal)) { rest.Add(a); continue; }
                string key = a.Substring(2), value = null; int eq = key.IndexOf('='); if (eq >= 0) { value = key.Substring(eq + 1); key = key.Substring(0, eq); }
                if (value == null && key.StartsWith("no-", StringComparison.Ordinal) && IsFlag(key.Substring(3))) { TrySet(key.Substring(3), "off"); continue; }
                if (IsFlag(key)) { TrySet(key, value ?? "on"); continue; }
                if (!Known(key)) { rest.Add(a); continue; }
                if (value == null) { if (i + 1 >= args.Count) throw new FormatException("--" + key + " needs a value"); value = args[++i]; }
                TrySet(key, value);
            }
            return rest;
        }

        static readonly string[] Flags = { "driver", "interface", "worker", "strict", "overlay", "debug-view" };
        static readonly string[] Values = { "scenario", "seed", "option", "save", "page", "skip", "until", "decision", "views", "without", "quality", "fps", "scale", "shot", "launch" };
        static bool IsFlag(string k) => Array.IndexOf(Flags, k) >= 0;
        static bool Known(string k) => IsFlag(k) || Array.IndexOf(Values, k) >= 0;

        bool TrySet(string key, string v)
        {
            switch (key)
            {
                case "scenario": Scenario = v; break;
                case "seed": if (!ulong.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out ulong seed)) throw new FormatException("A seed is a whole number, not '" + v + "'"); Seed = seed; break;
                case "option": { int eq = v.IndexOf('='); if (eq < 1) throw new FormatException("Write an option as name=value, not '" + v + "'"); Option(v.Substring(0, eq), v.Substring(eq + 1)); break; }
                case "save": SaveFile = v; break; case "page": Page = OneOf(v, key, "title", "outlook", "chase", "result", "review"); break; case "skip": Skip = v; break; case "until": Until = v; break;
                case "driver": Driver = Flag(v, key); break; case "decision": Decision = v; Driver = true; break;
                case "views": Split(v, Only); break; case "without": Split(v, Without); break; case "interface": Interface = Flag(v, key); break; case "worker": Worker = Flag(v, key); break; case "strict": Strict = Flag(v, key); break;
                case "quality": if (!Enum.TryParse(v, true, out QualityLevel q) || !Enum.IsDefined(typeof(QualityLevel), q)) throw new FormatException("Quality is Low, Medium, High or Ultra, not '" + v + "'"); Quality = q; break;
                case "fps": Fps = (int)Number(v, key); break; case "scale": RenderScale = Number(v, key); break; case "overlay": Overlay = Flag(v, key); break; case "debug-view": DebugView = Flag(v, key); break;
                case "shot": Shots.Add(ShotSpec.Parse(v)); break; case "launch": Add(SaveNode.Parse(v)); break;
                default: return false;
            }
            return true;
        }

        void Option(string name, string value)
        {
            var known = new ScenarioOptions(); if (!Apply(known, name, value)) throw new FormatException("Scenarios have no option '" + name + "'"); Options = Options ?? SaveNode.NewObject(); Options.Set(name, value);
        }
        /// <summary>The scenario's options with this run's changes. Leaves the original alone.</summary>
        public ScenarioOptions Applied(ScenarioOptions from) { ScenarioOptions o = Copy(from); if (Options != null) foreach (string k in Options.Keys) Apply(o, k, Options.GetString(k)); return o; }
        public static ScenarioOptions Copy(ScenarioOptions o)
        {
            o = o ?? new ScenarioOptions();
            return new ScenarioOptions { VehicleDamage = o.VehicleDamage, PlayerInjury = o.PlayerInjury, InfiniteFuel = o.InfiniteFuel, Traffic = o.Traffic, AssistedDriving = o.AssistedDriving, EarningsMultiplier = o.EarningsMultiplier, TornadoProfile = o.TornadoProfile };
        }
        static bool Apply(ScenarioOptions o, string name, string v)
        {
            switch (name)
            {
                case "vehicleDamage": o.VehicleDamage = Flag(v, name); return true; case "playerInjury": o.PlayerInjury = Flag(v, name); return true; case "infiniteFuel": o.InfiniteFuel = Flag(v, name); return true; case "traffic": o.Traffic = Flag(v, name); return true;
                case "assistedDriving": o.AssistedDriving = Flag(v, name); return true; case "earningsMultiplier": o.EarningsMultiplier = Number(v, name); return true; case "tornadoProfile": case "tornado": o.TornadoProfile = v; return true;
                default: return false;
            }
        }

        /// <summary>Seconds of simulation for "462", "462.5" or a time of day such as "18:42" or "18:41:42".</summary>
        public static double Moment(string when, double startClock)
        {
            string[] p = when.Split(':'); double total = 0; bool ok = p.Length <= 3;
            for (int i = 0; i < p.Length && ok; i++) { ok = double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double part); total = total * 60 + part; }
            if (!ok) throw new FormatException("'" + when + "' is neither a number of seconds nor a time of day"); if (p.Length == 1) return total; if (p.Length == 2) total *= 60;
            double t = total - startClock; return t < -43200 ? t + 86400 : t;   // past midnight
        }

        internal static string Text(SaveNode n) => n.Kind switch
        {
            SaveNodeKind.String => n.AsString, SaveNodeKind.Bool => n.AsBool ? "on" : "off", SaveNodeKind.Number => n.AsDouble.ToString("R", CultureInfo.InvariantCulture), SaveNodeKind.Null => null, _ => throw new FormatException("Expected a plain value")
        };
        internal static float Number(string v, string key) => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : throw new FormatException(key + " needs a number, not '" + v + "'");
        internal static bool Flag(string v, string key)
        {
            switch (v) { case null: case "": case "on": case "true": case "yes": case "1": return true; case "off": case "false": case "no": case "0": return false; default: throw new FormatException(key + " is on or off, not '" + v + "'"); }
        }
        static string OneOf(string v, string key, params string[] allowed) => Array.IndexOf(allowed, v) >= 0 ? v : throw new FormatException(key + " is one of " + string.Join(", ", allowed) + ", not '" + v + "'");
        static void Split(string v, List<string> into) { foreach (string s in v.Split(new[] { ',', '+', ' ' }, StringSplitOptions.RemoveEmptyEntries)) into.Add(s); }

        public bool Wants(string viewId, bool persistent)
        {
            if (viewId == "interface" && !Interface) return false; if (Without.Contains(viewId)) return false; return Only.Count == 0 || Only.Contains(viewId);
        }
    }
}
