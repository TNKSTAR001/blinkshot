using System;

namespace PrairieStatic.Sim
{
    public sealed partial class CommsSystem
    {
        public void Save(SaveNode n)
        {
            _lines.Save(n.Object("lines")); n.Set("delay", _delay); _desk.Save(n.Object("desk")); n.Set("airFree", _airFree).Set("cursor", _cursor).Set("submitTick", _submitTick);
            SaveNode a = n.Array_("messages"); for (int i = 0; i < _messages.Count; i++) { RadioMessage m = _messages[i]; SaveNode o = a.AddObject().Set("t", m.Time).Set("c", (int)m.Channel).Set("s", m.Speaker).Set("p", m.Priority).Set("d", m.Duration).Set("e", m.SourceEvent).Set("k", m.VoiceKey); if (m.Tone) o.Set("tone", true); if (m.VoiceKey == null || RadioScript.Text(m.VoiceKey) != m.Text) o.Set("x", m.Text); }
            a = n.Array_("queue"); for (int i = 0; i < _queue.Count; i++) { Pending p = _queue[i]; a.AddObject().Set("c", (int)p.Channel).Set("s", p.Speaker).Set("x", p.Text).Set("k", p.Key).Set("p", p.Priority).Set("e", p.Source).Set("due", p.Due).Set("until", p.Until).Set("near", p.Near).Set("bulletin", p.Bulletin); }
            n.Set("powered", _powered).Set("mast", _mast).Set("mastVersion", _mastVersion).Set("mastHeight", _mastHeight).Set("online", _online).Set("onlineAt", _onlineAt).Set("offAt", _offAt).Set("relayEvent", _relayEvent); _generator.Save(n, "generator");
            SaveReports(n); SaveBulletins(n); n.Set("phase", (int)_phase).Set("talkAt", _talkAt).Set("askAt", _askAt).Set("asked", _asked);
        }
        public void Load(SaveNode n)
        {
            _lines.Load(n["lines"]); n.GetRandom("delay", _delay); _desk.Load(n["desk"]); _airFree = n.GetDouble("airFree"); _cursor = n.GetInt("cursor"); _submitTick = n.GetInt("submitTick", -1); _messages.Clear(); _queue.Clear(); SaveNode a = n["messages"];
            for (int i = 0; i < a.Count; i++) { SaveNode m = a[i]; string key = m.GetString("k"); _messages.Add(new RadioMessage { Id = i + 1, Time = m.GetDouble("t"), Channel = (RadioChannel)m.GetInt("c"), Speaker = m.GetString("s"), Priority = m.GetInt("p"), Duration = m.GetFloat("d"), SourceEvent = m.GetInt("e"), VoiceKey = key, Tone = m.GetBool("tone"), Text = m.GetString("x") ?? RadioScript.Text(key) }); }
            a = n["queue"]; for (int i = 0; i < a.Count; i++) { SaveNode p = a[i]; _queue.Add(new Pending { Channel = (RadioChannel)p.GetInt("c"), Speaker = p.GetString("s"), Text = p.GetString("x"), Key = p.GetString("k"), Priority = p.GetInt("p"), Source = p.GetInt("e"), Due = p.GetDouble("due"), Until = p.GetDouble("until"), Near = p.GetBool("near"), Bulletin = p.GetBool("bulletin") }); }
            _powered = n.GetBool("powered", true); _mast = n.GetBool("mast", true); _mastVersion = n.GetInt("mastVersion", -1); _mastHeight = n.GetFloat("mastHeight", _mastHeight); _online = n.GetBool("online", true); _onlineAt = n.GetDouble("onlineAt"); _offAt = n.GetDouble("offAt", -1); _relayEvent = n.GetInt("relayEvent"); _generator.Load(n, "generator");
            LoadReports(n); LoadBulletins(n); _phase = (MissionPhase)n.GetInt("phase"); _talkAt = n.GetDouble("talkAt"); _askAt = n.GetDouble("askAt"); _asked = n.GetInt("asked");
        }

        void SaveReports(SaveNode n)
        {
            SaveNode a = n.Array_("reports");
            for (int i = 0; i < _reports.Count; i++)
            {
                SpotterReport r = _reports[i]; ReportFile f = _files[i]; a.AddObject().Set("t", r.Time).Set("from", r.From).Set("kind", (int)r.Kind).Set("bearing", r.BearingDeg).Set("distance", r.Distance).Set("hail", r.HailSize).Set("wind", r.WindSpeed).Set("shape", (int)r.Shape).Set("confidence", r.Confidence).Set("verified", r.Verified).Set("credit", r.Credit).Set("event", r.EventId).Set("channel", r.Channel)
                    .Set("proof", f.Proof).Set("heardAt", f.HeardAt).Set("judgeAt", f.JudgeAt).Set("sent", f.Sent).Set("heard", f.Heard).Set("judged", f.Judged).Set("good", f.Good).Set("again", f.Again).Set("first", f.First).Set("located", f.Located).Set("quality", f.Quality).Set("about", f.About).Set("at", f.At);
            }
            a = n.Array_("sights"); for (int i = 0; i < _sightCount; i++) a.AddObject().Set("at", _sights[i].At).Set("t", _sights[i].Time).Set("k", (int)_sights[i].Kind).Set("e", _sights[i].Event).Set("w", _sights[i].What);
            n.Set("hail", _hail).Set("hailBefore", _hailBefore).Set("gust", _gust).Set("gustBefore", _gustBefore).Set("feelSince", _feelSince);
        }
        void LoadReports(SaveNode n)
        {
            _reports.Clear(); _files.Clear(); SaveNode a = n["reports"];
            for (int i = 0; i < a.Count; i++)
            {
                SaveNode r = a[i]; _reports.Add(new SpotterReport { Id = i + 1, Time = r.GetDouble("t"), From = r.GetVec3("from"), Kind = (ReportKind)r.GetInt("kind"), BearingDeg = r.GetFloat("bearing"), Distance = r.GetFloat("distance"), HailSize = r.GetFloat("hail"), WindSpeed = r.GetFloat("wind"), Shape = (FunnelShape)r.GetInt("shape"), Confidence = r.GetFloat("confidence"), Verified = r.GetBool("verified"), Credit = r.GetFloat("credit"), EventId = r.GetInt("event"), Channel = r.GetString("channel") });
                _files.Add(new ReportFile { Event = r.GetInt("event"), Proof = r.GetInt("proof"), HeardAt = r.GetDouble("heardAt"), JudgeAt = r.GetDouble("judgeAt"), Sent = r.GetBool("sent"), Heard = r.GetBool("heard"), Judged = r.GetBool("judged"), Good = r.GetBool("good"), Again = r.GetBool("again"), First = r.GetBool("first"), Located = r.GetBool("located"), Quality = r.GetFloat("quality"), About = r.GetEntity("about"), At = r.GetVec2("at") });
            }
            a = n["sights"]; _sightCount = Math.Min(a.Count, _sights.Length); for (int i = 0; i < _sightCount; i++) _sights[i] = new Sight { At = a[i].GetVec2("at"), Time = a[i].GetDouble("t"), Kind = (ReportKind)a[i].GetInt("k"), Event = a[i].GetInt("e"), What = a[i].GetEntity("w") };
            _hail = n.GetFloat("hail"); _hailBefore = n.GetFloat("hailBefore"); _gust = n.GetFloat("gust"); _gustBefore = n.GetFloat("gustBefore"); _feelSince = n.GetDouble("feelSince");
        }

        void SaveBulletins(SaveNode n)
        {
            SaveNode a = n.Array_("warnings"); for (int i = 0; i < _warnings.Count; i++) { WarningArea w = _warnings[i]; SaveNode o = a.AddObject().Set("kind", (int)w.Kind).Set("issued", w.Issued).Set("expires", w.Expires).Set("headline", w.Headline).Set("text", w.Text).Set("report", w.BasedOnReport).Set("event", w.EventId).Set("active", w.Active).Set("revision", w.Revision); WeatherDesk.SavePolygon(o, "polygon", w.Polygon); }
            a = n.Array_("issues"); for (int i = 0; i < _issues.Count; i++) { Issue s = _issues[i]; SaveNode o = a.AddObject().Set("t", s.Time).Set("expires", s.Expires).Set("warning", s.Warning).Set("revision", s.Revision).Set("event", s.Event).Set("kind", (int)s.Kind).Set("report", s.ByReport); WeatherDesk.SavePolygon(o, "polygon", s.Polygon); }
            n.Set("current", _current).Set("loop", _loop).Set("loopShort", _loopShort).Set("loopAt", _loopAt).Set("loopEvent", _loopEvent).Set("floodAt", _floodAt).Set("floodCause", _floodCause);
            a = n.Array_("sirens"); for (int i = 0; i < _runs.Length; i++) a.AddObject().Set("on", _sirens[i]).Set("start", _runs[i].StartAt).Set("until", _runs[i].Until).Set("quiet", _runs[i].Quiet).Set("cause", _runs[i].Cause);
        }
        void LoadBulletins(SaveNode n)
        {
            _warnings.Clear(); _issues.Clear(); SaveNode a = n["warnings"]; for (int i = 0; i < a.Count; i++) { SaveNode w = a[i]; _warnings.Add(new WarningArea { Id = i + 1, Kind = (WarningKind)w.GetInt("kind"), Issued = w.GetDouble("issued"), Expires = w.GetDouble("expires"), Headline = w.GetString("headline"), Text = w.GetString("text"), BasedOnReport = w.GetInt("report", -1), EventId = w.GetInt("event"), Active = w.GetBool("active"), Revision = w.GetInt("revision"), Polygon = WeatherDesk.LoadPolygon(w, "polygon") }); }
            a = n["issues"]; for (int i = 0; i < a.Count; i++) { SaveNode s = a[i]; _issues.Add(new Issue { Time = s.GetDouble("t"), Expires = s.GetDouble("expires"), Warning = s.GetInt("warning"), Revision = s.GetInt("revision"), Event = s.GetInt("event"), Kind = (WarningKind)s.GetInt("kind"), ByReport = s.GetBool("report"), Polygon = WeatherDesk.LoadPolygon(s, "polygon") }); }
            _current = n.GetInt("current", -1); if (_current >= _warnings.Count) throw new FormatException("The current warning is missing"); _loop = n.GetString("loop"); _loopShort = n.GetString("loopShort"); _loopAt = n.GetDouble("loopAt"); _loopEvent = n.GetInt("loopEvent"); _floodAt = n.GetDouble("floodAt", -1); _floodCause = n.GetInt("floodCause");
            a = n["sirens"]; for (int i = 0; i < _runs.Length && i < a.Count; i++) { _sirens[i] = a[i].GetBool("on"); _runs[i].StartAt = a[i].GetDouble("start", -1); _runs[i].Until = a[i].GetDouble("until"); _runs[i].Quiet = a[i].GetDouble("quiet"); _runs[i].Cause = a[i].GetInt("cause"); }
        }
    }
}
