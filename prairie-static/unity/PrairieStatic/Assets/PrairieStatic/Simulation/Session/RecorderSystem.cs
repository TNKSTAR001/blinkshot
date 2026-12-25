using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>How the player learned of something, best first.</summary>
    public enum KnownBy : byte { Nothing, Did, Felt, Saw, Heard, Probe, Radar, Radio }

    /// <summary>
    /// Writes the evening down. Three things are kept apart: what was commanded (the tape, enough to run the evening again), what happened (the event log, which belongs to everybody) and what the player
    /// could have known when it happened. The review shows the last two side by side, because the difference between them is what a chase is about.
    /// </summary>
    public sealed class RecorderSystem : IRecorder
    {
        const int RouteEvery = SimConstants.TickRate / 4;
        const float NearEnough = 5000f; // m, beyond which passing a tornado is not an encounter

        struct Fact { public float At; public KnownBy How; }
        struct Pass { public int Vortex; public float Least; public double At; public Vec3 From; public float Heading; public bool Noted; }

        SimContext _ctx; CommandTape _tape; readonly List<RoutePoint> _route = new List<RoutePoint>(3600); readonly List<ReviewBookmark> _marks = new List<ReviewBookmark>(48); readonly List<Fact> _facts = new List<Fact>(4096); readonly List<Pass> _passes = new List<Pass>(16); readonly List<int> _hit = new List<int>(32); int _cursor, _photos; EntityRef _lookedAt; double _lookedWhen = -1; bool _sawIt;

        public string Name => "Recorder";
        public IReadOnlyList<RoutePoint> Route => _route;
        public IReadOnlyList<PlayerCommand> Commands => _tape;
        public IReadOnlyList<ReviewBookmark> Bookmarks => _marks;

        public void Init(SimContext ctx) { _ctx = ctx; _tape = new CommandTape(ctx.Scenario.MaxDuration); }

        public void Tick(double time, float dt)
        {
            _tape.Add(_ctx.Command); IEventLog log = _ctx.Events; for (int n = log.Count; _cursor < n; _cursor++) Take(log[_cursor]); if (_ctx.Tick % RouteEvery != 0) return;
            PlayerState p = _ctx.Player.State; VehicleState v = p.Vehicle >= 0 ? _ctx.Vehicles.Get(p.Vehicle) : null; _route.Add(new RoutePoint { Time = time, Position = p.Position, Heading = v != null ? v.Body.Rotation.Heading : p.BodyYaw, Speed = v != null ? MathF.Abs(v.Speed) : p.Velocity.Flat.Length, Mode = p.Mode }); Passing(time, p);
        }

        // ---------------------------------------------------------------- bookmarks

        public void AddBookmark(string title, int eventId, in Vec3 position, float heading, int vortexId) => Mark(_ctx.Time, title, eventId, position, heading, vortexId);
        void Mark(double when, string title, int eventId, in Vec3 position, float heading, int vortexId)
        {
            int at = _marks.Count; while (at > 0 && _marks[at - 1].Time > when) at--; _marks.Insert(at, new ReviewBookmark { Time = when, Title = title, EventId = eventId, Position = position, Heading = heading, VortexId = vortexId });
        }
        /// <summary>Marks a moment as seen from where the player stood, looking toward it.</summary>
        void Mark(in SimEvent e, string title, int vortex = 0) { Vec3 eye = _ctx.Player.EyePosition; Vec2 d = e.Position.XZ - eye.XZ; Mark(e.Time, title, e.Id, eye, d.Length > 1f ? MathX.Bearing(d) : _ctx.Player.State.ViewYaw, vortex); }

        /// <summary>The moment a tornado was closest. Known only once it has moved away again, so it is entered afterwards at its own time.</summary>
        void Passing(double time, PlayerState p)
        {
            IReadOnlyList<VortexState> live = _ctx.Vortices.Live;
            for (int i = 0; i < live.Count; i++)
            {
                VortexState v = live[i]; if (!v.ReachesSurface || v.Kind != VortexKind.Tornado && v.Kind != VortexKind.Satellite) continue; Vec2 d = v.Foot.XZ - p.Position.XZ; float far = d.Length; int k = 0; while (k < _passes.Count && _passes[k].Vortex != v.Id) k++; if (k == _passes.Count) { if (k >= 16) continue; _passes.Add(new Pass { Vortex = v.Id, Least = float.MaxValue }); }
                Pass s = _passes[k]; if (far < s.Least) { s.Least = far; s.At = time; s.From = _ctx.Player.EyePosition; s.Heading = far > 1f ? MathX.Bearing(d) : p.ViewYaw; s.Noted = false; _passes[k] = s; } else if (!s.Noted && far > s.Least * 1.3f + 60f) { s.Noted = true; _passes[k] = s; if (s.Least < NearEnough) Mark(s.At, "Closest: " + Wording.Distance(s.Least), Touchdown(v.Id), s.From, s.Heading, v.Id); }
            }
        }
        int Touchdown(int vortex) { IEventLog log = _ctx.Events; for (int i = log.Count - 1; i >= 0; i--) if (log[i].Type == SimEventType.TornadoTouchdown && log[i].Subject.Id == vortex) return log[i].Id; return 0; }

        void Take(in SimEvent e)
        {
            Learn(e);
            switch (e.Type)
            {
                case SimEventType.WallCloudFormed: Mark(e, "Wall cloud"); break; case SimEventType.TornadoTouchdown: Mark(e, "Touchdown", e.Subject.Id); break; case SimEventType.TornadoLifted: Mark(e, "It lets go of the ground", e.Subject.Id); break; case SimEventType.RotationCollapsed: Mark(e, "The rotation falls apart"); break;
                case SimEventType.VortexFormed: if ((VortexKind)(int)e.Value0 == VortexKind.Satellite) Mark(e, "A second tornado", e.Subject.Id); break;
                case SimEventType.ComponentDetached: case SimEventType.SectionCollapsed: if (!_hit.Contains(e.Subject.Id)) { _hit.Add(e.Subject.Id); Mark(e, Wording.Upper(Wording.Structure(_ctx, e.Subject.Id)) + " comes apart", e.Source.Kind == EntityKind.Vortex ? e.Source.Id : 0); } break;
                case SimEventType.FeederDeenergized: Mark(e, Wording.Upper(Wording.Feeder(_ctx, e.Subject.Id)) + " goes dark"); break; case SimEventType.CameraFeedLost: Mark(e, Wording.Upper(Wording.Camera(_ctx, e.Subject.Id)) + " freezes"); break; case SimEventType.BackupPowerStarted: if (e.Source.Kind == EntityKind.Player) Mark(e, "The generator starts"); break;
                case SimEventType.FireIgnited: Mark(e, "Fire"); break; case SimEventType.BridgeClosed: Mark(e, "The bridge closes"); break; case SimEventType.CrossingFlooded: Mark(e, "Water over the low crossing"); break; case SimEventType.WarningIssued: Mark(e, (WarningKind)(int)e.Value0 == WarningKind.FlashFlood ? "High water warning" : "New warning"); break;
                case SimEventType.ProbeDeployed: Mark(e, "Probe set"); break; case SimEventType.ProbePressureFall: Mark(e, "Pressure falls at " + Wording.Probe(_ctx, e.Subject.Id)); break; case SimEventType.ProbeSignalLost: Mark(e, Wording.Upper(Wording.Probe(_ctx, e.Subject.Id)) + " goes quiet"); break;
                case SimEventType.PhotoTaken: if (e.Value0 >= 0.55f && _photos < 8) { _photos++; Mark(e, "Good picture"); } break; case SimEventType.DecisionMade: Mark(e, e.Note == "bridge" ? "You take the bridge" : e.Note == "probe" ? "You leave it to the probe" : "You stay"); break;
                case SimEventType.VehicleRollover: Mark(e, "Rolled over"); break; case SimEventType.PlayerKnockedDown: Mark(e, "Knocked down"); break; case SimEventType.ResidentInjured: Mark(e, Wording.Resident(_ctx, e.Subject.Id) + (e.Value1 > 0.5f ? " is trapped" : " is hurt")); break; case SimEventType.ResidentRescued: Mark(e, Wording.Resident(_ctx, e.Subject.Id) + " is out"); break;
            }
        }

        // ---------------------------------------------------------------- known and recorded

        /// <summary>When and how the player learned of an event. False when nobody and nothing told them during the chase.</summary>
        public bool TryKnown(int eventId, out double when, out KnownBy how) { int i = eventId - 1; if ((uint)i < (uint)_facts.Count && _facts[i].How != KnownBy.Nothing) { when = _facts[i].At; how = _facts[i].How; return true; } when = 0; how = KnownBy.Nothing; return false; }

        void Learn(in SimEvent e)
        {
            while (_facts.Count < e.Id - 1) _facts.Add(default); KnownBy how = Source(e, out double when); _facts.Add(new Fact { At = (float)when, How = how }); if (e.Type != SimEventType.RadioBroadcast || e.CauseId <= 0 || e.CauseId > _facts.Count) return;
            Fact told = _facts[e.CauseId - 1]; if (told.How == KnownBy.Nothing) { told.How = KnownBy.Radio; told.At = (float)e.Time; _facts[e.CauseId - 1] = told; }
        }
        KnownBy Source(in SimEvent e, out double when)
        {
            when = e.Time; PlayerState p = _ctx.Player.State; if (e.Subject.Kind == EntityKind.Player || e.Source.Kind == EntityKind.Player || e.Type == SimEventType.RadioBroadcast || e.Subject.Kind == EntityKind.Objective || e.Subject.Kind == EntityKind.Report || e.Subject.Kind == EntityKind.Photo) return KnownBy.Did; if (e.Subject.Kind == EntityKind.Vehicle && e.Subject.Id == p.Vehicle) return KnownBy.Felt;
            if (e.Subject.Kind == EntityKind.Probe) { IReadOnlyList<ProbeState> all = _ctx.Instruments.Probes; for (int i = 0; i < all.Count; i++) if (all[i].Id == e.Subject.Id) return all[i].Signal > 0.05f || e.Type == SimEventType.ProbeSignalLost ? KnownBy.Probe : KnownBy.Nothing; return KnownBy.Nothing; }
            if (e.Type == SimEventType.RotationMarker || e.Type == SimEventType.DebrisSignature || e.Type == SimEventType.RadarScanCompleted) return _ctx.Comms.RelaySignal(_ctx.Player.EyePosition) >= CommsSystem.Readable ? KnownBy.Radar : KnownBy.Nothing;
            float sight, sound = 0f, high = 3f;
            switch (e.Type)
            {
                case SimEventType.TornadoTouchdown: case SimEventType.TornadoLifted: case SimEventType.VortexFormed: case SimEventType.WallCloudFormed: case SimEventType.CondensationGapOpened: case SimEventType.CondensationGapClosed: sight = 9000f; high = 160f; break; case SimEventType.LightningFlash: sight = 30000f; high = 400f; break; case SimEventType.ElectricalArc: sight = 7000f; high = 12f; break;
                case SimEventType.SectionCollapsed: sight = 1600f; sound = 500f; high = 6f; break; case SimEventType.ComponentDetached: case SimEventType.PoleFailed: case SimEventType.ConductorFailed: case SimEventType.TreeDamaged: case SimEventType.DebrisImpact: sight = 900f; sound = 160f; high = 6f; break; case SimEventType.FireIgnited: case SimEventType.FireSpread: sight = 3500f; high = 8f; break;
                case SimEventType.FeederDeenergized: case SimEventType.ConsumerLostPower: case SimEventType.ConsumerPowerRestored: case SimEventType.BackupPowerStarted: sight = 2500f; high = 8f; break; case SimEventType.SirenStarted: case SimEventType.SirenStopped: sight = 0f; sound = 2600f; break; case SimEventType.BridgeClosed: case SimEventType.BridgeReopened: case SimEventType.CrossingFlooded: case SimEventType.CrossingCleared: case SimEventType.RoadClosed: sight = 350f; break;
                case SimEventType.ResidentAlerted: case SimEventType.ResidentSheltered: case SimEventType.ResidentInjured: case SimEventType.ResidentRescued: case SimEventType.ResidentEvacuated: sight = 90f; break; default: return KnownBy.Nothing;
            }
            float far = Vec3.Distance(e.Position, _ctx.Player.EyePosition); if (sound > 0f && far < sound) { when += far / SimConstants.SpeedOfSound; return KnownBy.Heard; } return far < sight && Seen(e, high) ? KnownBy.Saw : KnownBy.Nothing;
        }
        /// <summary>A free line from the player's eye to a point above the event. A building that comes apart raises hundreds of events in a second; one look at it is enough.</summary>
        bool Seen(in SimEvent e, float high)
        {
            var what = new EntityRef(e.Subject.Kind == EntityKind.StructureConnection ? EntityKind.StructureComponent : e.Subject.Kind, e.Subject.Id); if (e.Time - _lookedWhen < 0.5 && what.Equals(_lookedAt)) return _sawIt; _lookedAt = what; _lookedWhen = e.Time; Vec3 at = e.Position; at.Y = MathF.Max(at.Y, _ctx.Terrain.Height(at.X, at.Z)) + high; Vec3 eye = _ctx.Player.EyePosition, d = at - eye; float far = d.Length; return _sawIt = far < 30f || _ctx.Collision.LineOfSight(eye, eye + d * MathF.Max(0f, 1f - 12f / far));
        }

        // ---------------------------------------------------------------- the review

        public void Explain(int eventId, List<string> lines) => Narration.Explain(_ctx, eventId, lines);

        /// <summary>Everything that happened to one thing. A building brings all its parts and joints, a feeder its poles and wires, a vehicle its parts.</summary>
        public void EventsFor(EntityRef subject, List<SimEvent> events)
        {
            events.Clear(); IEventLog log = _ctx.Events; for (int i = 0; i < log.Count; i++) { SimEvent e = log[i]; if (Concerns(e.Subject, subject) || (e.Type == SimEventType.DebrisImpact || e.Type == SimEventType.DebrisLofted) && Concerns(e.Source, subject)) events.Add(e); }
        }
        bool Concerns(EntityRef of, EntityRef asked)
        {
            if (of.Id == asked.Id && (of.Kind == asked.Kind ? asked.Sub < 0 || of.Sub == asked.Sub : asked.Kind == EntityKind.Structure && (of.Kind == EntityKind.StructureComponent || of.Kind == EntityKind.StructureConnection))) return true; if (asked.Kind != EntityKind.Feeder) return false;
            if (of.Kind == EntityKind.PowerSpan) { PowerSpanDef[] s = _ctx.District.PowerSpans; for (int i = 0; i < s.Length; i++) if (s[i].Id == of.Id) return s[i].Feeder == asked.Id; } if (of.Kind == EntityKind.Pole || of.Kind == EntityKind.PowerNode) { PowerNodeDef[] n = _ctx.District.PowerNodes; for (int i = 0; i < n.Length; i++) if (n[i].Id == of.Id) return n[i].Feeder == asked.Id; } return false;
        }

        // ---------------------------------------------------------------- saving

        public void Save(SaveNode n)
        {
            _tape.Save(n.Object("tape")); n.Set("cursor", _cursor).Set("photos", _photos).Set("lookedAt", _lookedAt).Set("lookedWhen", _lookedWhen).Set("sawIt", _sawIt); var w = new ByteWriter(_route.Count * 22 + 8); w.Count((uint)_route.Count);
            for (int i = 0; i < _route.Count; i++) { RoutePoint r = _route[i]; w.Count((uint)Math.Round(r.Time * SimConstants.TickRate)); w.Vec(r.Position); w.Float(r.Heading); w.Float(r.Speed); w.Byte((byte)r.Mode); } n.SetBytes("route", w.ToArray());
            w.Clear(); w.Count((uint)_facts.Count); int last = 0; for (int i = 0; i < _facts.Count; i++) { if (_facts[i].How == KnownBy.Nothing) continue; w.Count((uint)(i - last)); w.Byte((byte)_facts[i].How); w.Float(_facts[i].At); last = i; } n.SetBytes("known", w.ToArray());
            SaveNode a = n.Array_("marks"); for (int i = 0; i < _marks.Count; i++) { ReviewBookmark m = _marks[i]; a.AddObject().Set("t", m.Time).Set("title", m.Title).Set("e", m.EventId).Set("p", m.Position).Set("h", m.Heading).Set("v", m.VortexId); }
            a = n.Array_("passes"); for (int i = 0; i < _passes.Count; i++) { Pass s = _passes[i]; a.AddObject().Set("v", s.Vortex).Set("d", s.Least).Set("t", s.At).Set("p", s.From).Set("h", s.Heading).Set("n", s.Noted); } a = n.Array_("hit"); for (int i = 0; i < _hit.Count; i++) a.Add(_hit[i]);
        }
        public void Load(SaveNode n)
        {
            _tape.Load(n["tape"]); _cursor = n.GetInt("cursor"); _photos = n.GetInt("photos"); _lookedAt = n.GetEntity("lookedAt"); _lookedWhen = n.GetDouble("lookedWhen", -1); _sawIt = n.GetBool("sawIt"); _route.Clear(); _facts.Clear(); _marks.Clear(); _passes.Clear(); _hit.Clear();
            var r = new ByteReader(n.GetBytes("route")); int count = (int)r.Count(); for (int i = 0; i < count; i++) { double t = r.Count() / (double)SimConstants.TickRate; Vec3 p = r.Vec(); float h = r.Float(), s = r.Float(); _route.Add(new RoutePoint { Time = t, Position = p, Heading = h, Speed = s, Mode = (PlayerMode)r.Byte() }); }
            r = new ByteReader(n.GetBytes("known")); count = (int)r.Count(); if (count > _cursor) throw new FormatException("The review knows more than happened"); for (int i = 0; i < count; i++) _facts.Add(default); int at = 0; while (!r.End) { at += (int)r.Count(); if (at >= count) throw new FormatException("The review knows more than happened"); var how = (KnownBy)r.Byte(); _facts[at] = new Fact { How = how, At = r.Float() }; }
            SaveNode a = n["marks"]; for (int i = 0; i < a.Count; i++) _marks.Add(new ReviewBookmark { Time = a[i].GetDouble("t"), Title = a[i].GetString("title"), EventId = a[i].GetInt("e"), Position = a[i].GetVec3("p"), Heading = a[i].GetFloat("h"), VortexId = a[i].GetInt("v") });
            a = n["passes"]; for (int i = 0; i < a.Count; i++) _passes.Add(new Pass { Vortex = a[i].GetInt("v"), Least = a[i].GetFloat("d"), At = a[i].GetDouble("t"), From = a[i].GetVec3("p"), Heading = a[i].GetFloat("h"), Noted = a[i].GetBool("n") }); a = n["hit"]; for (int i = 0; i < a.Count; i++) _hit.Add(a[i].AsInt);
        }
    }
}
