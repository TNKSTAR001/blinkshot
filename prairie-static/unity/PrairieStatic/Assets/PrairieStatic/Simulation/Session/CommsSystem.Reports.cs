using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public sealed partial class CommsSystem
    {
        /// <summary>What the office knows about a report beside its text. Truth is compared when the report is made, because by the time anybody checks the storm has moved.</summary>
        struct ReportFile { public int Event, Proof; public double HeardAt, JudgeAt; public bool Sent, Heard, Judged, Good, Again, First, Located; public float Quality; public EntityRef About; public Vec2 At; }
        /// <summary>Something on the ground a report can be about: where it is and since when.</summary>
        struct Sight { public Vec2 At; public double Time; public ReportKind Kind; public int Event; public EntityRef What; }

        readonly List<SpotterReport> _reports = new List<SpotterReport>(16); readonly List<ReportFile> _files = new List<ReportFile>(16); readonly Sight[] _sights = new Sight[64]; int _sightCount;
        // The last one to two minutes of hail and gusts where the player is, in two halves.
        float _hail, _hailBefore, _gust, _gustBefore; double _feelSince;

        public IReadOnlyList<SpotterReport> Reports => _reports;
        /// <summary>Reports that have been made but that nobody has heard yet, because there is no path to the desk.</summary>
        public int Unheard { get { int n = 0; for (int i = 0; i < _files.Count; i++) if (!_files[i].Sent) n++; return n; } }

        void Feel()
        {
            double time = _ctx.Time; if (time - _feelSince > 60.0) { _hailBefore = _hail; _gustBefore = _gust; _hail = _gust = 0f; _feelSince = time; }
            AtmosphereSample a = _ctx.SampleAt(_ctx.Player.EyePosition); if (a.HailRate > 0.2f) _hail = MathF.Max(_hail, a.HailSize); _gust = MathF.Max(_gust, a.Wind.Flat.Length);
        }

        /// <summary>
        /// Files a report. It is on its way at once if the relay can be reached and otherwise waits in the set until it can. Returns its id, or 0 when there is nothing in it.
        /// </summary>
        public int Submit(SpotterReport r)
        {
            double time = _ctx.Time; _submitTick = _ctx.Tick; if (r.Kind == ReportKind.None) return 0; if (_reports.Count > 0) { SpotterReport last = _reports[_reports.Count - 1]; if (last.Kind == r.Kind && time - last.Time < 1.5) return last.Id; } // one press, not two
            Vec3 eye = _ctx.Player.EyePosition; if (!r.From.IsFinite || Vec3.Distance(r.From, eye) > 40f) r.From = eye; r.Id = _reports.Count + 1; r.Time = time; r.Verified = false; r.Credit = 0f; r.Channel = "Skywarden Net"; if (!(r.Confidence > 0f)) r.Confidence = 0.6f;
            ReportFile f = Assess(ref r); f.First = !Known(r.Kind); f.Again = Repeats(r, f);
            Vec3 at = f.Located ? Vec3.FromXZ(f.At, _ctx.Terrain.Height(f.At.X, f.At.Y)) : r.From; f.Event = r.EventId = _ctx.Events.Add(new SimEvent { Type = SimEventType.ReportSubmitted, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Report, r.Id), Source = new EntityRef(EntityKind.Player, 0), CauseId = f.Proof, Position = at, Value0 = (float)r.Kind, Value1 = r.BearingDeg, Value2 = r.Distance });
            _reports.Add(r); _files.Add(f); return r.Id;
        }

        /// <summary>Moves reports along: sent when there is a path, heard when read out, judged when the office has compared it with everything else.</summary>
        void Deliver(double time)
        {
            float signal = -1f; int waiting = 0;
            for (int i = 0; i < _files.Count; i++)
            {
                ReportFile f = _files[i]; if (f.Judged) continue; SpotterReport r = _reports[i];
                if (!f.Sent)
                {
                    if (signal < 0f) signal = RelaySignal(_ctx.Player.EyePosition); if (signal < Readable) { if (_hasRelay && !_online && time - r.Time > 6.0) Say("chaser.dead", 1, 1.0, 30, _relayEvent, 400); continue; }
                    f.Sent = true; f.HeardAt = time + MathX.Lerp(11f, 4f, MathX.Saturate(signal * 1.5f)) + 2.5 * waiting++; _files[i] = f; continue; // a weak path costs repeats
                }
                if (!f.Heard) { if (time < f.HeardAt) continue; f.Heard = true; f.JudgeAt = time + _delay.Range(25f, 50f); _files[i] = f; Heard(i, r, f, time); continue; }
                if (time < f.JudgeAt) continue; f.Judged = true; _files[i] = f; Judge(i, time);
            }
        }

        void Heard(int i, in SpotterReport r, in ReportFile f, double time)
        {
            _desk.Hear(r, i, f.Event, f.At, f.Located); if (r.Kind == ReportKind.BridgeStatus || r.Kind == ReportKind.PowerLine || r.Kind == ReportKind.Fire) Say("net.copy", 1, 1.5, 20, f.Event, 0);
            else if (time - r.Time > 45.0) Say("net.copy.old", 2, 1.5, 40, f.Event, 60); else if (f.Again) Say("net.again", 1, 1.5, 20, f.Event, 25); else if (r.Kind == ReportKind.Tornado) Say("net.copy.tornado", 3, 0.8, 25, f.Event, 60); else Say("net.copy", 2, 1.5, 25, f.Event, 0);
        }

        void Judge(int i, double time)
        {
            SpotterReport r = _reports[i]; ReportFile f = _files[i]; r.Verified = f.Good;
            if (f.Good && !f.Again)
            {
                float worth; switch (r.Kind) { case ReportKind.Tornado: worth = 160f; break; case ReportKind.Funnel: worth = 80f; break; case ReportKind.WallCloud: case ReportKind.Fire: worth = 60f; break; case ReportKind.Damage: worth = 50f; break; case ReportKind.Flooding: case ReportKind.PowerLine: worth = 45f; break; case ReportKind.BridgeStatus: worth = 30f; break; default: worth = 40f; break; }
                float late = time - r.Time > 120.0 && (r.Kind == ReportKind.Tornado || r.Kind == ReportKind.Funnel || r.Kind == ReportKind.WallCloud) ? 0.5f : 1f; r.Credit = MathF.Round(worth * f.Quality * (f.First ? 1.25f : 1f) * late * MathX.Lerp(0.75f, 1f, r.Confidence));
            }
            _reports[i] = r; _ctx.Events.Add(new SimEvent { Type = f.Good ? SimEventType.ReportVerified : SimEventType.ReportRejected, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Report, r.Id), CauseId = f.Event, Position = r.From, Value0 = r.Credit, Value1 = f.Quality, Note = f.Good ? f.Again ? "nothing new" : f.First ? "first to report it" : "matches" : "nothing there that matches" });
            if (!f.Good) Say("net.doubt", 1, 2, 30, f.Event, 60); else if (r.Credit >= 45f) Say("net.good", 1, 3, 30, f.Event, 150);
        }

        /// <summary>Whether the office already knew about something of this kind.</summary>
        bool Known(ReportKind k)
        {
            if (k == ReportKind.Tornado && _ctx.Time - _desk.GroundAt < 600.0) return true; for (int i = 0; i < _files.Count; i++) if (_files[i].Sent && _files[i].Good && _reports[i].Kind == k) return true; return false;
        }
        /// <summary>Same kind, same thing, within four minutes and nothing much changed.</summary>
        bool Repeats(in SpotterReport r, in ReportFile f)
        {
            for (int i = _files.Count - 1; i >= 0; i--)
            {
                if (r.Time - _reports[i].Time > 240.0) return false; if (_reports[i].Kind != r.Kind || !_files[i].Good && f.Good) continue; if (!f.About.IsNone && !_files[i].About.IsNone && !f.About.Equals(_files[i].About)) continue;
                if (f.Located && _files[i].Located && Vec2.Distance(f.At, _files[i].At) > 900f) continue; if (r.Kind == ReportKind.Hail && r.HailSize > 1.5f * _reports[i].HailSize || r.Kind == ReportKind.Wind && r.WindSpeed > _reports[i].WindSpeed + 8f) continue; return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- comparing with the world

        ReportFile Assess(ref SpotterReport r)
        {
            var f = new ReportFile { About = EntityRef.None }; float bearing = r.BearingDeg * MathX.Deg2Rad; f.Located = r.Distance > 0f; f.At = r.From.XZ + MathX.FromBearing(bearing) * r.Distance;
            switch (r.Kind)
            {
                case ReportKind.Tornado: case ReportKind.Funnel: AssessVortex(r, ref f); break;
                case ReportKind.WallCloud:
                    for (int i = 0; i < _ctx.Weather.Cells.Count; i++)
                    {
                        StormCellState c = _ctx.Weather.Cells[i]; if (c.WallCloudOpacity < 0.25f && c.Phase != StormPhase.WallCloud && c.Phase != StormPhase.Tornadic) continue; float q = Fit(r, c.Position + c.WallCloudOffset, 24f);
                        if (q > f.Quality) { f.Quality = q; f.Good = true; f.About = new EntityRef(EntityKind.StormCell, c.Id); f.Proof = Latest(SimEventType.WallCloudFormed, f.About); }
                    }
                    break;
                case ReportKind.Hail: { float seen = MathF.Max(_hail, _hailBefore); f.Quality = seen > 4f && r.HailSize > 0f ? 1f - MathX.Saturate(MathF.Abs(MathF.Log(r.HailSize / seen)) / 0.6f) : 0f; f.Good = f.Quality > 0.2f; f.Located = false; break; }
                case ReportKind.Wind: { float felt = MathF.Max(_gust, _gustBefore); f.Quality = felt > 12f && r.WindSpeed > 0f ? 1f - MathX.Saturate(MathF.Abs(MathF.Log(r.WindSpeed / felt)) / 0.5f) : 0f; f.Good = f.Quality > 0.2f; f.Located = false; break; }
                case ReportKind.Flooding:
                    AssessSight(r, ref f); if (!f.Good) { Vec2 at = f.Located ? f.At : r.From.XZ; float deep = _ctx.Ground.WaterDepth(at.X, at.Y); if (deep > 0.15f) { f.Good = true; f.Quality = 0.8f; } } break;
                case ReportKind.Fire:
                    AssessSight(r, ref f); if (!f.Good && _ctx.Fire.AnyActive) { IReadOnlyList<FireNode> nodes = _ctx.Fire.Nodes; for (int i = 0; i < nodes.Count; i++) { if (nodes[i].State != BurnState.Flaming && nodes[i].State != BurnState.Smoldering) continue; float q = Fit(r, nodes[i].Position.XZ, 20f); if (q > f.Quality) { f.Quality = q; f.Good = true; f.About = new EntityRef(EntityKind.Fire, nodes[i].Id); f.Proof = nodes[i].CauseEvent; } } } break;
                default: AssessSight(r, ref f); break;
            }
            return f;
        }

        void AssessVortex(in SpotterReport r, ref ReportFile f)
        {
            IReadOnlyList<VortexState> live = _ctx.Vortices.Live;
            for (int i = 0; i < live.Count; i++)
            {
                VortexState v = live[i]; if (v.NodeCount < 1 || v.Kind == VortexKind.Subvortex) continue; bool down = v.ReachesSurface; if (r.Kind == ReportKind.Tornado && !down) continue; if (r.Kind == ReportKind.Funnel && !down && !Visible(v)) continue;
                float q = Fit(r, v.Foot.XZ, 20f); if (q <= 0f) continue; if (r.Kind == ReportKind.Funnel && down) q *= 0.6f; if (v.Kind == VortexKind.Gustnado) q *= 0.4f; // spun-up dust along a gust front is not the storm's tornado, though it is an honest mistake
                FunnelShape shape = ShapeOf(v, live); if (r.Shape != FunnelShape.Unknown) q = MathX.Clamp(q + (r.Shape == shape ? 0.15f : -0.1f), 0.1f, 1f); if (q <= f.Quality) continue;
                f.Quality = q; f.Good = true; f.About = new EntityRef(EntityKind.Vortex, v.Id); f.Proof = Latest(down ? SimEventType.TornadoTouchdown : SimEventType.VortexFormed, f.About);
            }
        }
        static bool Visible(in VortexState v) { for (int i = 0; i < v.NodeCount; i++) if (v.Nodes[i].CondensationOpacity > 0.2f && v.Nodes[i].CondensationRadius > 2f) return true; return v.DebrisLoad > 0.05f; }

        /// <summary>What a trained eye would call it, from condensation and dust as they are.</summary>
        public static FunnelShape ShapeOf(in VortexState v, IReadOnlyList<VortexState> live)
        {
            int parts = 0; if (live != null) for (int i = 0; i < live.Count; i++) if (live[i].ParentId == v.Id && live[i].Kind == VortexKind.Subvortex) parts++; if (parts >= 2) return FunnelShape.MultipleVortex;
            int n = v.NodeCount; if (n < 2) return FunnelShape.Unknown; float low = 0f, high = 0f, seen = 0f; int k = Math.Max(1, n / 3); for (int i = 0; i < k; i++) { low += v.Nodes[i].CondensationRadius / k; seen += v.Nodes[i].CondensationOpacity / k; high += v.Nodes[n - 1 - i].CondensationRadius / k; }
            if (seen < 0.25f) return FunnelShape.DustOnly; float height = MathF.Max(100f, v.Top.Y - v.Foot.Y), width = 2f * low; if (v.Stage == VortexStage.RopeOut || width < 0.06f * height) return FunnelShape.Rope; if (width > 0.8f * height) return FunnelShape.Wedge; return high > 1.9f * low ? FunnelShape.Cone : FunnelShape.Stovepipe;
        }

        /// <summary>0 when the thing is not where the report puts it, up to 1 for a good bearing and a good distance. A report without a distance can still earn two thirds.</summary>
        static float Fit(in SpotterReport r, Vec2 truth, float allowDeg)
        {
            Vec2 d = truth - r.From.XZ; float far = d.Length; if (far < 40f) return 0.7f; float off = MathF.Abs(MathX.DeltaAngle(r.BearingDeg * MathX.Deg2Rad, MathX.Bearing(d))) * MathX.Rad2Deg; if (off > allowDeg) return 0f;
            float angle = 1f - MathX.Saturate((off - 3f) / (allowDeg - 3f)), range = 0.35f; if (r.Distance > 0f) { float miss = MathF.Abs(MathF.Log(r.Distance / far)) / 1.1f; if (miss > 1f) return 0f; range = 1f - miss; } return 0.2f + 0.4f * angle + 0.4f * range;
        }

        void AssessSight(in SpotterReport r, ref ReportFile f)
        {
            Vec2 at = f.Located ? f.At : r.From.XZ; float allow = 140f + 0.25f * r.Distance;
            for (int i = 0; i < _sightCount; i++)
            {
                Sight s = _sights[i]; if (s.Kind != r.Kind && !(r.Kind == ReportKind.Damage && s.Kind == ReportKind.PowerLine)) continue; float d = Vec2.Distance(s.At, at), q = 1f - 0.7f * MathX.Saturate(d / allow); if (d > allow) { q = f.Located ? 0f : Fit(r, s.At, 14f) * 0.8f; if (q <= 0f) continue; }
                if (q > f.Quality) { f.Quality = q; f.Good = true; f.About = s.What; f.Proof = s.Event; }
            }
        }

        /// <summary>Keeps one entry per place and kind, so a collapsing barn does not push everything else out.</summary>
        void Remember(ReportKind kind, in SimEvent e, EntityRef what)
        {
            Vec2 at = e.Position.XZ; if (!CommandGuard.IsFinite(at)) return; for (int i = 0; i < _sightCount; i++) if (_sights[i].Kind == kind && (_sights[i].What.Equals(what) || Vec2.Distance(_sights[i].At, at) < 45f)) return;
            var s = new Sight { At = at, Time = e.Time, Kind = kind, Event = e.Id, What = what }; if (_sightCount < _sights.Length) { _sights[_sightCount++] = s; return; } for (int i = 1; i < _sights.Length; i++) _sights[i - 1] = _sights[i]; _sights[_sights.Length - 1] = s;
        }
        int Latest(SimEventType type, EntityRef subject) { IEventLog log = _ctx.Events; for (int i = log.Count - 1; i >= 0; i--) { SimEvent e = log[i]; if (e.Type == type && e.Subject.Kind == subject.Kind && e.Subject.Id == subject.Id) return e.Id; } return 0; }
    }
}
