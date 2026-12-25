using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;

namespace PrairieStatic.Runner.Host
{
    /// <summary>What happened in a run, for people: a timeline of the moments that matter, then totals. Reads the event log and the state at the end; judges nothing.</summary>
    public static class Summary
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        public static string Write(WatchedWorld w, string driver, double wall, int from)
        {
            SimContext s = w.Context; var b = new StringBuilder(); ScenarioDef d = s.Scenario; int ticks = s.Tick - w.StartedAt; var costs = new List<SystemCost>(); w.Costs(costs); double sim = costs.Sum(c => c.Total);
            b.Append(d.Title).Append(" (").Append(d.Id).Append("), seed ").Append(d.Seed.ToString(C)).Append(driver != null ? ", driver: " + driver : ", nobody driving").Append('\n');
            b.Append("  ").Append(Span(s.Time)).Append(" of play, clock ").Append(Clock(s, s.Time)).Append(from > 0 ? ", first " + Span(from / 60.0) + " from a remembered world" : "").Append(FormattableString.Invariant($"; this run {wall:0.0} s, {sim / Math.Max(1, ticks):0.00} ms per tick\n"));
            if (s.Mission != null) b.Append("  phase ").Append(s.Mission.Phase).Append(s.Mission.DecisionMade != null ? ", decision " + s.Mission.DecisionMade : "").Append(string.IsNullOrEmpty(s.Mission.Guidance) ? "" : ", guidance \"" + s.Mission.Guidance + "\"").Append('\n');

            b.Append("\nWhat happened\n"); Timeline(b, s);
            if (s.Mission != null && s.Mission.Objectives.Count > 0) { b.Append("\nObjectives\n"); foreach (ObjectiveState o in s.Mission.Objectives) b.Append("  ").Append(o.Status.ToString().PadRight(10)).Append(o.Title).Append(o.Optional ? " (optional)" : "").Append(o.EndedAt > 0 ? ", " + Span(o.EndedAt) : "").Append('\n'); }
            Storm(b, w); Damage(b, s); People(b, w); Money(b, s);

            b.Append("\nEvents: ").Append(s.Events.Count).Append('\n'); var count = new SortedDictionary<int, int>(); for (int i = 0; i < s.Events.Count; i++) { int t = (int)s.Events[i].Type; count[t] = count.TryGetValue(t, out int n) ? n + 1 : 1; }
            Wrap(b, count.Select(k => (SimEventType)k.Key + " " + k.Value.ToString(C)));
            if (ticks > 0 && costs.Count > 0) { b.Append("\nMilliseconds per tick, mean and worst\n"); Wrap(b, costs.Where(c => c.Total > 0).OrderByDescending(c => c.Total).Select(c => FormattableString.Invariant($"{c.Name} {c.Total / ticks:0.000}/{c.Worst:0.0}"))); }
            return b.ToString();
        }

        // ---------------------------------------------------------------- the moments that matter

        static void Timeline(StringBuilder b, SimContext s)
        {
            int last = -1000; string pending = null; int repeats = 0; SimEventType lastType = SimEventType.None; int lines = 0;
            void Flush() { if (pending == null) return; b.Append(pending).Append(repeats > 0 ? " (and " + repeats + " more)" : "").Append('\n'); pending = null; repeats = 0; lines++; }
            for (int i = 0; i < s.Events.Count; i++)
            {
                SimEvent e = s.Events[i]; string text = Words(s, in e); if (text == null) continue; if (e.Type == lastType && e.Tick - last < 600 && Often(e.Type)) { repeats++; last = e.Tick; continue; }
                Flush(); last = e.Tick; lastType = e.Type; pending = "  " + Clock(s, e.Time) + "  " + Span(e.Time).PadLeft(5) + "  " + text; if (lines > 220) { b.Append("  ...\n"); pending = null; break; }
            }
            Flush(); if (lines == 0) b.Append("  nothing worth a line\n");
        }
        static bool Often(SimEventType t) => t != SimEventType.TornadoTouchdown && t != SimEventType.TornadoLifted && t != SimEventType.ObjectiveCompleted && t != SimEventType.DecisionMade && t != SimEventType.WarningIssued && t != SimEventType.ChaseCompleted;

        static string Words(SimContext s, in SimEvent e)
        {
            string at = Near(s, e.Position);
            switch (e.Type)
            {
                case SimEventType.StormPhaseChanged: return "storm " + e.Subject.Id + ": " + ((StormPhase)(int)e.Value0).ToString().ToLowerInvariant();
                case SimEventType.WallCloudFormed: return "wall cloud"; case SimEventType.RotationCollapsed: return "rotation falls apart";
                case SimEventType.TornadoTouchdown: return "tornado " + e.Subject.Id + " touches down, " + N(e.Value0) + " m/s at the ground" + at; case SimEventType.TornadoLifted: return "tornado " + e.Subject.Id + " lifts after " + N(e.Value0 / 1000f, "0.0") + " km";
                case SimEventType.VortexFormed: return "vortex " + e.Subject.Id + " forms (" + (VortexKind)(int)e.Value0 + ")"; case SimEventType.RapidIntensification: return "tornado " + e.Subject.Id + " strengthens by " + N(e.Value0) + " m/s";
                case SimEventType.GustFrontArrived: return "gust front, " + N(e.Value0) + " m/s" + at; case SimEventType.DownburstStarted: return "downburst" + at;
                case SimEventType.EnvelopeBreached: return Subject(s, e.Subject) + " opens up, " + N(e.Value0, "0.0") + " m2 (" + e.Cause + ")"; case SimEventType.SectionCollapsed: return Subject(s, e.Subject) + ": " + N(e.Value0) + " parts come down (" + e.Cause + ")";
                case SimEventType.PoleFailed: return "pole " + e.Subject.Id + " breaks (" + e.Cause + ")" + at; case SimEventType.ConductorFailed: return "line " + e.Subject.Id + " breaks, by " + e.Source; case SimEventType.FeederDeenergized: return "feeder " + e.Subject.Id + " dead"; case SimEventType.FeederRestored: return "feeder " + e.Subject.Id + " back"; case SimEventType.BackupPowerStarted: return "backup power at " + e.Subject;
                case SimEventType.CameraFeedLost: return "camera " + e.Subject.Id + " lost"; case SimEventType.CameraFeedRestored: return "camera " + e.Subject.Id + " back";
                case SimEventType.FireIgnited: return "fire at " + Subject(s, e.Subject) + " (" + e.Cause + ")"; case SimEventType.FireExtinguished: case SimEventType.FireBurnedOut: return e.Type == SimEventType.FireBurnedOut ? "fire burned out" : "fire out";
                case SimEventType.VehicleCollision: return e.Value0 > 2000f ? "truck hits " + Subject(s, e.Source) + ", " + N(e.Value1) + " m/s" : null; case SimEventType.VehicleRollover: return "truck rolls over (" + e.Cause + ")"; case SimEventType.VehicleAirborne: return "truck leaves the ground"; case SimEventType.VehicleGlassBroken: return "truck glass breaks (" + e.Cause + ")";
                case SimEventType.TireFailed: return "tyre fails"; case SimEventType.EngineStopped: return "engine stops"; case SimEventType.VehicleStuck: return "truck stuck" + at; case SimEventType.VehicleRecovered: return "truck recovered"; case SimEventType.VehicleHydroplaned: return "truck aquaplanes";
                case SimEventType.PlayerEnteredVehicle: return "gets in"; case SimEventType.PlayerExitedVehicle: return "gets out" + at; case SimEventType.PlayerInjured: return "player hurt, " + N(e.Value0, "0.00") + " (" + e.Cause + ")"; case SimEventType.PlayerKnockedDown: return "player knocked down (" + e.Cause + ")"; case SimEventType.PlayerRecovered: return "player picked up";
                case SimEventType.ProbeDeployed: return "probe " + e.Subject.Id + " placed" + at; case SimEventType.ProbeRetrieved: return "probe " + e.Subject.Id + " picked up"; case SimEventType.ProbePressureFall: return "probe " + e.Subject.Id + ": pressure falls " + N(e.Value0 / 100f, "0.0") + " hPa"; case SimEventType.ProbeSignalLost: return "probe " + e.Subject.Id + " silent"; case SimEventType.ProbeDisplaced: return "probe " + e.Subject.Id + " moved by the wind"; case SimEventType.DebrisSignature: return "debris on radar";
                case SimEventType.PhotoTaken: return "photo " + e.Subject.Id + ", score " + N(e.Value0, "0.00"); case SimEventType.ReportSubmitted: return "report sent"; case SimEventType.ReportVerified: return "report confirmed"; case SimEventType.ReportRejected: return "report not confirmed";
                case SimEventType.WarningIssued: return "warning issued"; case SimEventType.WarningUpdated: return "warning updated"; case SimEventType.WarningExpired: return "warning over"; case SimEventType.SirenStarted: return "siren " + e.Subject.Id + " on"; case SimEventType.SirenStopped: return "siren " + e.Subject.Id + " off";
                case SimEventType.ResidentSheltered: return "resident " + e.Subject.Id + " in shelter"; case SimEventType.ResidentInjured: return "resident " + e.Subject.Id + " hurt"; case SimEventType.ResidentRescued: return "resident " + e.Subject.Id + " found";
                case SimEventType.RoadClosed: return "road " + e.Subject.Id + " closed (" + e.Cause + ")"; case SimEventType.BridgeClosed: return "bridge closed (" + e.Cause + ")"; case SimEventType.BridgeReopened: return "bridge open"; case SimEventType.CrossingFlooded: return "crossing under water";
                case SimEventType.ObjectiveStarted: return null; case SimEventType.ObjectiveCompleted: return "done: " + Objective(s, e.Subject.Id, e.Note); case SimEventType.ObjectiveFailed: return "missed: " + Objective(s, e.Subject.Id, e.Note); case SimEventType.DecisionMade: return "decision: " + (e.Note ?? s.Mission?.DecisionMade); case SimEventType.ChaseCompleted: return "chase over";
                default: return null;
            }
        }
        static string Objective(SimContext s, int id, string note) => s.Mission != null && id >= 0 && id < s.Mission.Objectives.Count ? s.Mission.Objectives[id].Title : note ?? id.ToString(C);

        static string Subject(SimContext s, EntityRef r)
        {
            if ((r.Kind == EntityKind.Structure || r.Kind == EntityKind.StructureComponent || r.Kind == EntityKind.StructureConnection) && s.Structures != null)
            {
                StructureInstance b = s.Structures.Get(r.Id); if (b == null) return r.ToString(); string part = r.Kind == EntityKind.StructureComponent && r.Sub >= 0 && r.Sub < b.Archetype.Components.Length ? ", " + b.Archetype.Components[r.Sub].Name : ""; return b.Archetype.DisplayName + " #" + b.Id + part;
            }
            return r.IsNone ? "something" : r.ToString();
        }
        static string Near(SimContext s, Vec3 p)
        {
            if (p.X == 0f && p.Z == 0f || s.District?.Places == null) return ""; PlaceDef best = null; float least = 1500f; foreach (PlaceDef x in s.District.Places) { float d = Vec2.Distance(new Vec2(x.Position.X, x.Position.Z), new Vec2(p.X, p.Z)); if (d < least) { least = d; best = x; } }
            return best == null ? "" : ", " + N(least) + " m from " + (best.Name ?? best.Id);
        }

        // ---------------------------------------------------------------- totals

        static void Storm(StringBuilder b, WatchedWorld w)
        {
            SimContext s = w.Context; var seen = new List<int>(); foreach (TrackPoint p in w.Track) if (p.Vortex >= 0 && !seen.Contains(p.Vortex)) seen.Add(p.Vortex); b.Append("\nTornadoes near the player\n"); if (seen.Count == 0) b.Append("  none on the ground\n");
            foreach (int id in seen) { List<TrackPoint> t = w.Track.FindAll(p => p.Vortex == id); TrackPoint near = t.OrderBy(p => p.Distance).First(), strong = t.OrderByDescending(p => p.Wind).First(); b.Append(FormattableString.Invariant($"  {id}: {Span(t[0].Tick / 60.0)} to {Span(t[t.Count - 1].Tick / 60.0)}, strongest {strong.Wind:0} m/s at the ground at {Span(strong.Tick / 60.0)}, closest {near.Distance:0} m at {Span(near.Tick / 60.0)}\n")); }
        }

        static void Damage(StringBuilder b, SimContext s)
        {
            if (s.Structures == null) return; var hurt = s.Structures.All.Where(x => x.AnyDamage).OrderBy(x => x.RemainingComponents / (float)Math.Max(1, x.Archetype.Components.Length)).ToList(); b.Append("\nBuildings with damage: ").Append(hurt.Count).Append(" of ").Append(s.Structures.All.Count).Append('\n');
            foreach (StructureInstance x in hurt.Take(24))
            {
                SurveyResult r = null; try { r = s.Structures.Survey(x.Id); } catch (Exception e) { b.Append("  survey of ").Append(x.Id).Append(" failed: ").Append(e.Message).Append('\n'); }
                b.Append(FormattableString.Invariant($"  #{x.Id} {x.Archetype.DisplayName}: {x.RemainingComponents} of {x.Archetype.Components.Length} parts stand, gust {x.PeakGust:0} m/s")).Append(r != null ? ", " + r.Rating + (r.Evidence.Count > 0 ? " from " + r.Evidence.Count + " findings" : "") : "").Append('\n');
            }
            if (hurt.Count > 24) b.Append("  and ").Append(hurt.Count - 24).Append(" more\n");
        }

        static void People(StringBuilder b, WatchedWorld w)
        {
            SimContext s = w.Context; float far = 0f, fast = 0f; TrackPoint last = default; foreach (TrackPoint p in w.Track) { if (last.Tick > 0) { float d = Vec3.Distance(p.Truck, last.Truck); if (d < 60f) far += d; } fast = Math.Max(fast, Math.Abs(p.Speed)); last = p; }
            b.Append("\nTruck and people\n").Append(FormattableString.Invariant($"  driven {far / 1000f:0.0} km, fastest {fast * 3.6f:0} km/h")); if (s.Vehicles != null && s.Vehicles.All.Count > 0) { VehicleState t = s.Vehicles.All[0]; b.Append(FormattableString.Invariant($", fuel {t.Fuel:0.0} of {t.Def.FuelCapacity:0} l{(t.Rolled ? ", rolled" : "")}{(t.Stuck ? ", stuck" : "")}")); } b.Append('\n');
            if (s.Photos != null && s.Photos.Photos.Count > 0) b.Append("  photos: ").Append(string.Join(", ", s.Photos.Photos.Select(p => FormattableString.Invariant($"\"{p.Title}\" {p.Score:0.00}")))).Append('\n');
            if (s.Residents != null && s.Residents.All.Count > 0) b.Append("  residents: ").Append(s.Residents.AlertedCount).Append(" warned, ").Append(s.Residents.ShelteredCount).Append(" sheltered, of ").Append(s.Residents.All.Count).Append('\n');
        }

        static void Money(StringBuilder b, SimContext s)
        {
            ChaseResult r = s.Mission?.Result; if (r == null) return; b.Append("\nResult: ").Append(r.Outcome ?? "none").Append(r.Aborted ? " (ended early)" : "").Append(r.SurveyRating != EfRating.Unknown ? ", survey " + r.SurveyRating : "").Append('\n');
            foreach (PayoutLine l in r.Lines) b.Append("  ").Append(l.Amount.ToString("0.00", C).PadLeft(10)).Append("  ").Append(l.Label).Append(string.IsNullOrEmpty(l.Reason) ? "" : ": " + l.Reason).Append(l.EventId > 0 ? " (event " + l.EventId + ")" : "").Append('\n'); b.Append("  ").Append(r.Total.ToString("0.00", C).PadLeft(10)).Append("  in all\n");
        }

        static void Wrap(StringBuilder b, IEnumerable<string> words) { int width = 0; b.Append("  "); foreach (string x in words) { if (width + x.Length > 150) { b.Append("\n  "); width = 0; } b.Append(x).Append("  "); width += x.Length + 2; } b.Append('\n'); }
        static string N(float v, string f = "0") => v.ToString(f, C);
        public static string Span(double t) => FormattableString.Invariant($"{(int)t / 60}:{(int)t % 60:00}");
        static string Clock(SimContext s, double t) { int c = (int)(s.Scenario.StartClock + t); return FormattableString.Invariant($"{c / 3600 % 24:00}:{c / 60 % 60:00}:{c % 60:00}"); }
    }
}
