using System;
using System.Collections.Generic;
using System.Text;

namespace PrairieStatic.Sim
{
    public sealed partial class CommsSystem
    {
        /// <summary>One version of a warning as it was in force from Time on. Kept so that the office can be judged on the polygons it really had out.</summary>
        internal struct Issue { public double Time, Expires; public int Warning, Revision, Event; public WarningKind Kind; public Vec2[] Polygon; public bool ByReport; }
        struct SirenRun { public double StartAt, Until, Quiet; public int Cause; public bool Wired; }

        readonly List<WarningArea> _warnings = new List<WarningArea>(8); readonly List<Issue> _issues = new List<Issue>(16); double _loopAt = 4; string _loop, _loopShort; int _current = -1, _loopEvent; double _floodAt = -1; int _floodCause;
        bool[] _sirens = Array.Empty<bool>(); SirenRun[] _runs = Array.Empty<SirenRun>(); SirenDef[] _sirenDefs = Array.Empty<SirenDef>();

        public IReadOnlyList<WarningArea> Warnings => _warnings;
        public IReadOnlyList<bool> SirensActive => _sirens;
        internal IReadOnlyList<Issue> Issues => _issues;
        internal WeatherDesk Desk => _desk;

        public bool IsWarned(Vec2 position, WarningKind atLeast)
        {
            for (int i = 0; i < _warnings.Count; i++)
            {
                WarningArea w = _warnings[i]; if (!w.Active || !(_ctx.Time < w.Expires)) continue; bool enough = atLeast == WarningKind.FlashFlood ? w.Kind == WarningKind.FlashFlood : w.Kind != WarningKind.FlashFlood && WeatherDesk.Rank(w.Kind) >= WeatherDesk.Rank(atLeast); if (enough && WeatherDesk.Inside(w.Polygon, position)) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- the desk on the air

        /// <summary>The bulletin of 6:21. It described the storm of thirteen minutes ago on the track it had then, south of everybody in this valley.</summary>
        void FirstBulletin()
        {
            _loop = "desk.previous"; _loopShort = "desk.previous.short"; Vec2 at = _townAt.XZ + MathX.FromBearing(250f * MathX.Deg2Rad) * (12f * 1609.344f), motion = new Vec2(25f / MathX.MphPerMs, 0f); double issued = 18 * 3600 + 21 * 60 - _ctx.Scenario.StartClock, expires = 19 * 3600 - _ctx.Scenario.StartClock; if (expires <= 60) { _loop = _loopShort = null; return; }
            Vec2 dir = new Vec2(1f, 0f), side = new Vec2(0f, 1f); float run = motion.Length * (float)(expires - issued), w1 = 2000f + 0.13f * run; Vec2 a = at - dir * 1800f, b = at + dir * run;
            var w = new WarningArea { Id = 1, Kind = WarningKind.SevereStorm, Issued = issued, Expires = expires, Polygon = new[] { a + side * 2000f, b + side * w1, b - side * w1, a - side * 2000f }, Headline = "Severe Storm Warning, southern Calloway County", Text = RadioScript.Text("desk.previous"), Active = true }; _warnings.Add(w); _current = 0;
        }

        void Bulletins(double time)
        {
            if (!_hasRelay) return; for (int i = 0; i < _warnings.Count; i++) if (_warnings[i].Active && time >= _warnings[i].Expires) End(i, "ran out");
            if (_desk.Ready && _online) { Publish(time); return; }
            if (_desk.Over(time) && _online && _current >= 0 && _warnings[_current].Active) { End(_current, "the storm has weakened"); _desk.Cancel(); _loop = _loopShort = null; string key = _lines.Pick("desk.clear", time, 0, false); Enqueue(new Pending { Channel = RadioChannel.WeatherRadio, Speaker = RadioScript.Speaker(RadioScript.Voice.Desk), Text = RadioScript.Text(key), Key = key, Priority = 2, Source = _warnings[_current].EventId, Due = time + 1, Until = time + 120, Bulletin = true }); return; }
            if (_floodAt >= 0 && time >= _floodAt && _online) { _floodAt = -1; Flood(time); return; }
            // Between bulletins the transmitter plays the last one it was given.
            if (time < _loopAt || _queue.Count > 0 || time < _airFree + 6.0) return; string text = _loop; if (text == null) { _loopAt = time + 30; return; }
            Enqueue(new Pending { Channel = RadioChannel.WeatherRadio, Speaker = RadioScript.Speaker(RadioScript.Voice.Desk), Text = RadioScript.Text(text), Key = text, Priority = 0, Source = _loopEvent, Due = time, Until = time + 12 }); _loop = _loopShort; _loopAt = time + _delay.Range(100f, 135f);
        }

        void End(int i, string why) { WarningArea w = _warnings[i]; w.Active = false; w.EventId = _ctx.Events.Add(new SimEvent { Type = SimEventType.WarningExpired, Cause = why == "ran out" ? CauseKind.Schedule : CauseKind.Human, Subject = new EntityRef(EntityKind.Warning, w.Id), CauseId = w.EventId, Position = Middle(w.Polygon), Value0 = (float)w.Kind, Note = why }); if (i == _current) { _loop = _loopShort = null; } }
        static Vec3 Middle(Vec2[] p) { Vec2 s = Vec2.Zero; for (int i = 0; i < p.Length; i++) s += p[i]; return p.Length > 0 ? Vec3.FromXZ(s / p.Length, 0f) : Vec3.Zero; }

        /// <summary>Reads out what the desk has written. The warning counts from this moment, because nobody can act on one they have not been told.</summary>
        void Publish(double time)
        {
            int before = _current >= 0 && _warnings[_current].Active ? WeatherDesk.Rank(_warnings[_current].Kind) : 0; bool byReport = _desk.ByReport; _desk.Publish(time, _ctx.Clock); WarningKind kind = _desk.Kind; int cause = byReport ? _desk.ReportEvent : _desk.MarkerEvent; var from = byReport ? new EntityRef(EntityKind.Report, _desk.ReportIndex + 1) : _ctx.Radar.Sites.Count > 0 ? new EntityRef(EntityKind.RadarSite, _ctx.Radar.Sites[0].Id) : EntityRef.None;
            string key = Compose(kind, before, byReport, time), text = RadioScript.Text(key), headline = kind == WarningKind.TornadoConfirmed ? "Tornado on the ground, Calloway County" : kind == WarningKind.Tornado ? "Tornado Warning, Calloway County" : "Severe Storm Warning, Calloway County"; bool fresh = before < 2; WarningArea w;
            if (fresh) { if (_current >= 0 && _warnings[_current].Active) End(_current, "replaced"); w = new WarningArea { Id = _warnings.Count + 1 }; _warnings.Add(w); _current = _warnings.Count - 1; } else { w = _warnings[_current]; w.Revision++; }
            w.Kind = kind; if (fresh) w.Issued = time; w.Expires = _desk.Expires; w.Polygon = _desk.Polygon; w.Headline = headline; w.Text = text; w.Active = true; w.BasedOnReport = byReport ? _desk.ReportIndex + 1 : -1; Vec2 now = _desk.Now;
            w.EventId = _ctx.Events.Add(new SimEvent { Type = fresh ? SimEventType.WarningIssued : SimEventType.WarningUpdated, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Warning, w.Id), Source = from, CauseId = cause, Position = Vec3.FromXZ(now, _ctx.Terrain.Height(now.X, now.Y)), Value0 = (float)kind, Value1 = w.Revision, Value2 = byReport ? 1f : 0f });
            _issues.Add(new Issue { Time = time, Expires = w.Expires, Warning = w.Id, Revision = w.Revision, Event = w.EventId, Kind = kind, Polygon = w.Polygon, ByReport = byReport });
            // The old loop must not be heard again after this.
            for (int i = _queue.Count - 1; i >= 0; i--) if (_queue[i].Channel == RadioChannel.WeatherRadio && _queue[i].Priority == 0) _queue.RemoveAt(i);
            Enqueue(new Pending { Channel = RadioChannel.WeatherRadio, Speaker = RadioScript.Speaker(RadioScript.Voice.Desk), Text = text, Key = key, Priority = 3, Source = w.EventId, Due = time, Until = time + 150, Bulletin = true });
            _loop = _loopShort = kind == WarningKind.TornadoConfirmed ? "desk.loop.confirmed" : kind == WarningKind.Tornado ? "desk.loop.tornado" : "desk.loop.severe"; _loopEvent = w.EventId; _loopAt = time + 70;
        }

        /// <summary>Puts a bulletin together from recorded phrases: what is new, what it is, how we know, where, which way, until when, what to do.</summary>
        string Compose(WarningKind kind, int before, bool byReport, double time)
        {
            var sb = new StringBuilder(160); void Add(string group) { string k = _lines.Pick(group, time, 0, false); if (sb.Length > 0) sb.Append('+'); sb.Append(k); }
            Add(WeatherDesk.Rank(kind) > before ? "desk.new" : "desk.update"); Add(kind == WarningKind.TornadoConfirmed ? "desk.what.confirmed" : kind == WarningKind.Tornado ? "desk.what.tornado" : "desk.what.severe");
            Add(byReport && _desk.Told == ReportKind.Tornado ? "desk.basis.tornado" : byReport && _desk.Told == ReportKind.Funnel ? "desk.basis.funnel" : byReport && _desk.Told == ReportKind.WallCloud ? "desk.basis.wallcloud" : _desk.ByDebris && kind == WarningKind.TornadoConfirmed ? "desk.basis.debris" : "desk.basis.radar");
            string area = AreaKey(_desk.Now); if (area != null) { sb.Append('+'); sb.Append(area); } float speed = _desk.Motion.Length, mph = speed * MathX.MphPerMs; int point = (int)(MathX.WrapTwoPi(MathX.Bearing(_desk.Motion)) / (MathX.TwoPi / 8f) + 0.5f) & 7;
            Add(speed < 1f || point > 4 ? "desk.toward.other" : point == 0 ? "desk.toward.north" : point == 1 ? "desk.toward.northeast" : point == 2 ? "desk.toward.east" : point == 3 ? "desk.toward.southeast" : "desk.toward.south");
            Add(mph < 9f ? "desk.speed.slow" : mph < 17.5f ? "desk.speed.15" : mph < 22.5f ? "desk.speed.20" : mph < 27.5f ? "desk.speed.25" : mph < 32.5f ? "desk.speed.30" : mph < 37.5f ? "desk.speed.35" : mph < 46f ? "desk.speed.40" : "desk.speed.50");
            int quarter = (int)Math.Round((_ctx.Clock + (_desk.Expires - time)) / 900.0) * 15, hhmm = quarter / 60 % 24 * 100 + quarter % 60; string until = "desk.until." + hhmm.ToString("0000", System.Globalization.CultureInfo.InvariantCulture); if (RadioScript.Has(until)) { sb.Append('+'); sb.Append(until); }
            Add(kind == WarningKind.TornadoConfirmed ? "desk.do.confirmed" : kind == WarningKind.Tornado ? "desk.do.tornado" : "desk.do.severe"); return sb.ToString();
        }

        /// <summary>The place people would name, if there is a recorded phrase for one nearby; else the part of the county; else nothing.</summary>
        string AreaKey(Vec2 at)
        {
            PlaceDef[] places = _ctx.District.Places; string best = null; float d = 1100f; for (int i = 0; i < places.Length; i++) { float r = Vec2.Distance(places[i].Position.XZ, at); if (r >= d) continue; string key = "desk.area." + places[i].Id; if (!RadioScript.Has(key)) continue; d = r; best = key; } if (best != null) return best;
            float section = float.NaN; for (int i = 0; i < places.Length; i++) if (places[i].Id == "north_crossroads") section = places[i].Position.X; if (float.IsNaN(section) || !_hasBridge) return null; return at.X < section ? "desk.area.west" : at.X < _bridgeAt.X ? "desk.area.middle" : "desk.area.east";
        }

        /// <summary>High water at the low crossing: a strip along the river, for as long as the county keeps the road shut.</summary>
        void Flood(double time)
        {
            RiverDef river = _ctx.District.River; Vec2[] line = river?.Centerline; if (line == null || line.Length < 2) return; float half = MathF.Max(60f, river.Width) + 90f; var poly = new Vec2[line.Length * 2];
            for (int i = 0; i < line.Length; i++) { Vec2 dir = (line[Math.Min(i + 1, line.Length - 1)] - line[Math.Max(i - 1, 0)]).Normalized, side = new Vec2(-dir.Y, dir.X) * half; poly[i] = line[i] + side; poly[poly.Length - 1 - i] = line[i] - side; }
            var w = new WarningArea { Id = _warnings.Count + 1, Kind = WarningKind.FlashFlood, Issued = time, Expires = time + 3600, Polygon = poly, Headline = "High Water, " + (river.Name ?? "the river"), Text = RadioScript.Text("desk.flood"), Active = true }; _warnings.Add(w);
            w.EventId = _ctx.Events.Add(new SimEvent { Type = SimEventType.WarningIssued, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Warning, w.Id), CauseId = _floodCause, Position = Middle(poly), Value0 = (float)WarningKind.FlashFlood }); Say("desk.flood", 1, 0.5, 90, w.EventId, 600);
        }

        // ---------------------------------------------------------------- sirens

        void InitSirens()
        {
            _sirenDefs = _ctx.District?.Sirens ?? Array.Empty<SirenDef>(); _sirens = new bool[_sirenDefs.Length]; _runs = new SirenRun[_sirenDefs.Length];
            // A siren in town is on a wire from the dispatcher's desk; one out in the county is switched over the relay.
            for (int i = 0; i < _runs.Length; i++) { _runs[i].StartAt = -1; _runs[i].Wired = !_hasRelay || _hasTown && Vec2.Distance(_sirenDefs[i].Position.XZ, _townAt.XZ) < 700f; }
        }

        /// <summary>The dispatcher sounds the siren of every town a tornado warning covers. A finger on a button, so some seconds late, and three minutes at a time.</summary>
        void Sirens(double time)
        {
            for (int i = 0; i < _runs.Length; i++)
            {
                ref SirenRun s = ref _runs[i]; SirenDef d = _sirenDefs[i]; var node = new EntityRef(EntityKind.PowerNode, d.PowerNode); bool live = d.PowerNode <= 0 || _ctx.Power.IsEnergized(node), reach = s.Wired || _online;
                if (_sirens[i])
                {
                    if (live && time < s.Until) continue; _sirens[i] = false; s.Quiet = time; int off = live ? 0 : Latest(SimEventType.ConsumerLostPower, node); _ctx.Events.Add(new SimEvent { Type = SimEventType.SirenStopped, Cause = live ? CauseKind.Schedule : CauseKind.ElectricalFault, Subject = node, CauseId = off != 0 ? off : s.Cause, Position = d.Position, Note = live ? null : "lost its supply" }); continue;
                }
                bool wanted = reach && Threatened(d.Position.XZ); if (!wanted) { s.StartAt = -1; continue; } if (s.StartAt < 0) { if (s.Quiet > 0 && time - s.Quiet < 120.0) continue; s.StartAt = time + _delay.Range(12f, 34f); continue; } if (time < s.StartAt) continue; s.StartAt = -1;
                if (!live) { s.Quiet = time; continue; } // the button lights up and nothing answers
                _sirens[i] = true; s.Until = time + 180.0; int current = _desk.InForce && _current >= 0 ? _warnings[_current].EventId : 0; s.Cause = _ctx.Events.Add(new SimEvent { Type = SimEventType.SirenStarted, Cause = CauseKind.Human, Subject = node, CauseId = current != 0 ? current : _desk.ByReport ? _desk.ReportEvent : _desk.MarkerEvent, Position = d.Position, Value0 = d.Radius });
            }
        }
        /// <summary>Whether the office holds a tornado warning for a place, including one that is written and cannot go out.</summary>
        bool Threatened(Vec2 p)
        {
            if (_desk.InForce && WeatherDesk.Rank(_desk.Kind) >= 2 && WeatherDesk.Inside(_desk.Polygon, p)) return true; if (!_desk.Ready || WeatherDesk.Rank(_desk.Drafted) < 2) return false;
            Vec2 at = _desk.Now, m = _desk.Motion; if (m.Length < 1f) return Vec2.Distance(p, at) < 5000f; float along = Vec2.Dot(p - at, m.Normalized), off = MathF.Abs(Vec2.Cross(m.Normalized, p - at)); return along > -1800f && along < m.Length * 1800f && off < 2000f + 0.18f * MathF.Max(0f, along);
        }
    }
}
