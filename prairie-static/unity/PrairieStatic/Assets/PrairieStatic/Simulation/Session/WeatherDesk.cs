using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The forecast office in Tolliver: two people, a radar screen and a telephone. It knows completed scans and the reports that reached it, never the storm itself. It has been wrong before and
    /// does not warn on one bright couplet, so belief builds from scan to scan; a person who can see the storm is worth several minutes of radar. Writing and reading out a warning takes a minute.
    /// </summary>
    internal sealed class WeatherDesk
    {
        /// <summary>
        /// Belief at which the desk warns. A strong couplet (25 m/s) in the lowest tilt adds about 0.5 and there is one such look every 56 s, while belief fades with a time constant of five minutes:
        /// lasting strong rotation alone takes about five looks, a funnel report on top of two looks is enough.
        /// </summary>
        public const float Convinced = 2f;
        const float Fade = 300f;

        readonly SimContext _ctx; readonly SimRandom _rng; int[] _seenScan = Array.Empty<int>();

        // What the desk believes.
        /// <summary>Last known position of the rotation, its motion, and when it was seen there.</summary>
        public Vec2 At, Motion; public double SeenAt = -1e6;
        public float Belief, RadarBelief;
        /// <summary>Last evidence of a tornado on the ground, or far in the past.</summary>
        public double GroundAt = -1e6;
        /// <summary>When radar alone would have had the warning on the air, -1 while it would not. The difference to the real time is what a report was worth.</summary>
        public double RadarAloneAt = -1;
        public int MarkerEvent, ReportEvent, ReportIndex = -1; public ReportKind Told; public double ToldAt = -1e6; int _debrisLooks; bool _debris;

        // What it has decided.
        public bool InForce; public WarningKind Kind; public double IssuedAt, Expires; public Vec2[] Polygon = Array.Empty<Vec2>();
        double _ready = -1; WarningKind _drafting;

        public WeatherDesk(SimContext ctx) { _ctx = ctx; _rng = ctx.Rng("Comms.desk"); _seenScan = new int[ctx.Radar?.Sites?.Count ?? 0]; for (int i = 0; i < _seenScan.Length; i++) _seenScan[i] = -1; }

        public static int Rank(WarningKind k) => k == WarningKind.TornadoConfirmed ? 3 : k == WarningKind.Tornado ? 2 : k == WarningKind.SevereStorm ? 1 : 0;
        public bool Rotating => _ctx.Time - SeenAt < 150.0 && Belief > 0.35f;
        /// <summary>Where the rotation should be by now.</summary>
        public Vec2 Now => At + Motion * (float)Math.Min(600.0, Math.Max(0.0, _ctx.Time - SeenAt));
        /// <summary>A warning is written and only has to be read out.</summary>
        public bool Ready => _ready >= 0 && _ctx.Time >= _ready;
        public WarningKind Drafted => _drafting;
        /// <summary>True when the evidence is a person's, false when it is the scope's.</summary>
        public bool ByReport => _ctx.Time - ToldAt < 200.0 && ReportIndex >= 0;
        public bool ByDebris => _debris;

        /// <summary>Once a second.</summary>
        public void Tick(double time)
        {
            float keep = 1f - 1f / Fade; Belief *= keep; RadarBelief *= keep; IRadar radar = _ctx.Radar;
            for (int s = 0; s < _seenScan.Length; s++)
            {
                RadarSiteDef site = radar.Sites[s]; IReadOnlyList<RadarScan> scans = radar.Scans(site.Id); int from = scans.Count; while (from > 0 && scans[from - 1].Index > _seenScan[s]) from--;
                for (int i = from; i < scans.Count; i++) { _seenScan[s] = scans[i].Index; if (site.Tilts == null || site.Tilts.Length == 0 || scans[i].Tilt <= site.Tilts[0] + 0.05f) Look(scans[i]); }
            }
            if (RadarAloneAt < 0 && RadarBelief >= Convinced) RadarAloneAt = time + 75.0;
            Decide(time);
        }

        /// <summary>One look at a finished low sweep.</summary>
        void Look(RadarScan scan)
        {
            int best = -1; float most = 0f; bool debris = false; for (int i = 0; i < scan.Markers.Count; i++)
            {
                RadarMarker m = scan.Markers[i]; if (m.Kind == RadarMarkerKind.HailCore) continue; if (m.Kind == RadarMarkerKind.DebrisSignature) { debris |= m.Confidence >= 0.45f; continue; }
                float weight = m.Confidence * MathX.Remap(m.Strength, 10f, 40f, 0.15f, 1f) * (m.Kind == RadarMarkerKind.TornadicRotation ? 1.5f : 1f); if (weight > most) { most = weight; best = i; }
            }
            if (best >= 0 && most > 0.05f) { RadarMarker m = scan.Markers[best]; Place(m.Position, m.Motion, m.Time); Belief += most; RadarBelief += most; }
            // One sweep with odd echoes in it is a flock of birds. Two in a row at the couplet are pieces of something.
            _debrisLooks = debris && best >= 0 ? _debrisLooks + 1 : 0; if (_debrisLooks >= 2) { GroundAt = scan.EndTime; _debris = true; }
        }
        void Place(Vec2 at, Vec2 motion, double when)
        {
            if (!CommandGuard.IsFinite(at)) return; if (!CommandGuard.IsFinite(motion) || motion.Length < 2f || motion.Length > 45f) { motion = Motion; if (motion.Length < 2f) motion = _ctx.Weather?.Sounding?.StormMotionRight ?? Vec2.Zero; }
            At = at; Motion = motion; SeenAt = when;
        }
        /// <summary>The radar module's own note of a couplet, kept so that a warning can point at what caused it.</summary>
        public void Marked(int eventId) => MarkerEvent = eventId;

        /// <summary>A report has reached the desk. Position is where the reporter says it is.</summary>
        public void Hear(in SpotterReport r, int index, int eventId, Vec2 at, bool located)
        {
            float trust = MathX.Lerp(0.35f, 1f, r.Confidence); float weight = r.Kind == ReportKind.Tornado ? 3f : r.Kind == ReportKind.Funnel ? 1.25f : r.Kind == ReportKind.WallCloud ? 0.5f : 0f; if (weight == 0f) return;
            // Somebody describing a tornado where the scope shows nothing at all is asked to look again before a county goes to the basement.
            bool fits = Belief > 0.2f || _ctx.Time - ToldAt < 180.0; if (!fits && r.Kind != ReportKind.WallCloud) weight *= 0.45f; Belief += weight * trust; Told = r.Kind; ToldAt = r.Time; ReportEvent = eventId; ReportIndex = index;
            if (located && (_ctx.Time - SeenAt > 90.0 || Vec2.Distance(at, Now) < 3000f)) Place(at, Vec2.Zero, r.Time);
            if (r.Kind == ReportKind.Tornado && Belief >= Convinced) { GroundAt = Math.Max(GroundAt, r.Time); _debris = false; }
        }

        void Decide(double time)
        {
            bool ground = time - GroundAt < 300.0, tornado = ground || Belief >= Convinced; if (InForce && time >= Expires) InForce = false; if (!tornado) { if (_ready >= 0 && Belief < 0.6f * Convinced && !ground) _ready = -1; return; }
            WarningKind want = ground ? WarningKind.TornadoConfirmed : WarningKind.Tornado; int have = InForce ? Rank(Kind) : 0;
            bool more = Rank(want) > have, moved = have >= 2 && (time - IssuedAt > 60.0 && !Inside(Polygon, Now) || time - IssuedAt > 270.0 && SeenAt > IssuedAt || Expires - time < 120.0); if (!more && !moved) { _ready = -1; return; }
            if (_ready < 0) { _drafting = want; _ready = time + (more ? ground ? _rng.Range(12f, 22f) : ByReport ? _rng.Range(18f, 35f) : _rng.Range(40f, 75f) : _rng.Range(20f, 35f)); return; }
            if (Rank(want) <= Rank(_drafting)) { if (have == 0 || Rank(want) > have) _drafting = want; return; } _drafting = want; _ready = Math.Min(_ready, time + _rng.Range(12f, 22f)); // tear it up, write the short one
        }

        /// <summary>It is on the air. Fixes area and end time from what is known at this moment.</summary>
        public void Publish(double time, double clock)
        {
            WarningKind k = _drafting; InForce = true; Kind = k; IssuedAt = time; _ready = -1;
            // Runs to the first quarter hour at least 25 minutes away.
            double end = (Math.Floor((clock + 1500.0) / 900.0) + 1.0) * 900.0; Expires = time + (end - clock); Polygon = Path(Now, Motion, (float)Math.Min(2100.0, Expires - time));
        }
        /// <summary>The storm has let go of it. Not before the last evidence is five minutes old.</summary>
        public bool Over(double time) => InForce && Rank(Kind) >= 2 && Belief < 0.45f && time - SeenAt > 150.0 && time - GroundAt > 300.0 && time - IssuedAt > 300.0;
        public void Cancel() { InForce = false; _ready = -1; }

        /// <summary>Area at risk: from a little behind the rotation to where it can be at the end, wider with distance because the track may bend.</summary>
        static Vec2[] Path(Vec2 at, Vec2 motion, float seconds)
        {
            float speed = MathF.Max(motion.Length, 6f); Vec2 dir = motion.Length > 0.5f ? motion.Normalized : new Vec2(1f, 0f), side = new Vec2(-dir.Y, dir.X); float run = MathF.Min(speed * seconds, 32000f), w0 = 2000f, w1 = 2000f + 0.18f * run;
            Vec2 a = at - dir * 1800f, b = at + dir * run; return new[] { a + side * w0, b + side * w1, b - side * w1, a - side * w0 };
        }

        public static bool Inside(Vec2[] poly, Vec2 p)
        {
            bool inside = false; if (poly == null) return false; for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++) { Vec2 a = poly[i], b = poly[j]; if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside; } return inside;
        }

        public void Save(SaveNode n)
        {
            n.Set("rng", _rng); SaveNode s = n.Array_("scans"); for (int i = 0; i < _seenScan.Length; i++) s.Add(_seenScan[i]);
            n.Set("at", At).Set("motion", Motion).Set("seen", SeenAt).Set("belief", Belief).Set("radarBelief", RadarBelief).Set("ground", GroundAt).Set("alone", RadarAloneAt).Set("marker", MarkerEvent).Set("report", ReportEvent).Set("reportIndex", ReportIndex).Set("told", (int)Told).Set("toldAt", ToldAt).Set("debrisLooks", _debrisLooks).Set("debris", _debris);
            n.Set("inForce", InForce).Set("kind", (int)Kind).Set("issued", IssuedAt).Set("expires", Expires).Set("ready", _ready).Set("drafting", (int)_drafting); SavePolygon(n, "polygon", Polygon);
        }
        public void Load(SaveNode n)
        {
            n.GetRandom("rng", _rng); SaveNode s = n["scans"]; for (int i = 0; i < _seenScan.Length; i++) _seenScan[i] = i < s.Count ? s[i].AsInt : -1;
            At = n.GetVec2("at"); Motion = n.GetVec2("motion"); SeenAt = n.GetDouble("seen", -1e6); Belief = n.GetFloat("belief"); RadarBelief = n.GetFloat("radarBelief"); GroundAt = n.GetDouble("ground", -1e6); RadarAloneAt = n.GetDouble("alone", -1); MarkerEvent = n.GetInt("marker"); ReportEvent = n.GetInt("report"); ReportIndex = n.GetInt("reportIndex", -1);
            Told = (ReportKind)n.GetInt("told"); ToldAt = n.GetDouble("toldAt", -1e6); _debrisLooks = n.GetInt("debrisLooks"); _debris = n.GetBool("debris"); InForce = n.GetBool("inForce"); Kind = (WarningKind)n.GetInt("kind"); IssuedAt = n.GetDouble("issued"); Expires = n.GetDouble("expires"); _ready = n.GetDouble("ready", -1); _drafting = (WarningKind)n.GetInt("drafting"); Polygon = LoadPolygon(n, "polygon");
        }
        public static void SavePolygon(SaveNode n, string key, Vec2[] p) { SaveNode a = n.Array_(key); if (p != null) for (int i = 0; i < p.Length; i++) { a.Add(p[i].X); a.Add(p[i].Y); } }
        public static Vec2[] LoadPolygon(SaveNode n, string key) { SaveNode a = n[key]; var p = new Vec2[a.Count / 2]; for (int i = 0; i < p.Length; i++) p[i] = new Vec2(a[2 * i].AsFloat, a[2 * i + 1].AsFloat); return p; }
    }
}
