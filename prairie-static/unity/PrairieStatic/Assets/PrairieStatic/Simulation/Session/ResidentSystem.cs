using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The seven people who live here. Each goes about an ordinary evening until something reaches them: a new bulletin on the radio, a siren, the sight or sound of it, a neighbour, or a stranger at the
    /// door. Then they do what people do: look, hesitate, pick something up, and go to the safest place they know. What happens to them is read from what is left of the building around them.
    /// Nobody is hurt or saved by a script, and nothing is ever shown beyond "hurt" and "needs help".
    /// </summary>
    public sealed partial class ResidentSystem : IResidents
    {
        enum By : byte { None, Radio, Siren, Sight, Sound, Neighbour, Phone, Player, Horn, Wind }
        /// <summary>What a resident is thinking and where they are going; the contract state holds only what others can see.</summary>
        sealed class Mind
        {
            public By Cue; public double CueAt = -1, Until; public int Cause; public EntityRef Teller; public bool Outside, Hurry, Clear, Called, Gathering; public int Stop, Ignored; public double StopUntil; public float Exposure; public int Version = -1;
            public readonly Vec2[] Way = new Vec2[10]; public int WayCount, WayAt; public float Walk; public int HarmEvent; public double HelpAt = -1;
        }

        SimContext _ctx; SimRandom _rng; ResidentDef[] _defs = Array.Empty<ResidentDef>(); ResidentState[] _s = Array.Empty<ResidentState>(); Mind[] _m = Array.Empty<Mind>(); Vec2[][] _stops = Array.Empty<Vec2[]>(); bool _settled; PromptOffer _offer; int _offerFor = -1; bool _offerHelp; double _helpDone = -1; int _helping = -1; float _horn;

        public string Name => "Residents";
        public IReadOnlyList<ResidentState> All => _s;
        /// <summary>People who reached shelter this evening, whether or not they have come out again.</summary>
        public int ShelteredCount { get { int n = 0; for (int i = 0; i < _s.Length; i++) if (_s[i].ShelteredAt >= 0) n++; return n; } }
        public int AlertedCount { get { int n = 0; for (int i = 0; i < _s.Length; i++) if (_s[i].AlertedAt >= 0) n++; return n; } }

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _rng = ctx.Rng("Residents"); _defs = ctx.District?.Residents ?? Array.Empty<ResidentDef>(); _s = new ResidentState[_defs.Length]; _m = new Mind[_defs.Length]; _stops = new Vec2[_defs.Length][];
            for (int i = 0; i < _defs.Length; i++)
            {
                ResidentDef d = _defs[i]; _s[i] = new ResidentState { Id = d.Id, Position = d.Position, AlertedAt = -1, ShelteredAt = -1, Structure = d.HomeStructure, Room = -1, Heading = _rng.Range(0f, MathX.TwoPi) }; _m[i] = new Mind { StopUntil = _rng.Range(20f, 90f) }; _stops[i] = Stops(d);
            }
            InitCrew();
        }

        /// <summary>Where this person has things to do in the evening: where they were found, their own door, and the nearest outbuilding or a few steps into the yard.</summary>
        Vec2[] Stops(ResidentDef d)
        {
            StructureInstance home = _ctx.Structures.Get(d.HomeStructure); if (home?.Archetype == null) return new[] { d.Position.XZ, d.Position.XZ + MathX.FromBearing(d.Id * 2.4f) * 6f }; Vec2 door = FootPaths.Door(home, 2f), yard = FootPaths.Door(home, 7f + 5f * SimRandom.Value01((uint)d.Id, 41u)); float near = 130f; IReadOnlyList<StructureInstance> all = _ctx.Structures.All;
            for (int i = 0; i < all.Count; i++) { if (all[i].Id == home.Id || all[i].Archetype == null || Lived(all[i].Id)) continue; Vec2 q = FootPaths.Door(all[i], 2.5f); float r = Vec2.Distance(q, door); if (r < near) { near = r; yard = q; } } return new[] { d.Position.XZ, door, yard };
        }
        bool Lived(int structure) { for (int i = 0; i < _defs.Length; i++) if (_defs[i].HomeStructure == structure) return true; return false; }
        StructureInstance Home(int i) { StructureInstance h = _ctx.Structures.Get(_defs[i].HomeStructure); return h?.Archetype == null ? null : h; }
        static bool Busy(ResidentActivity a) => a >= ResidentActivity.Trapped;

        public void Tick(double time, float dt)
        {
            if (_defs.Length == 0) return; if (!_settled) Settle(); PlayerState p = _ctx.Player.State; Hear(p, dt);
            for (int i = 0; i < _s.Length; i++)
            {
                if (_m[i].WayAt < _m[i].WayCount) Walk(i, dt); if ((_ctx.Tick + i * 4) % 30 != 0) continue; if (Harm(i, time)) continue; if (Busy(_s[i].Activity)) continue; Fire(i, time); if (_m[i].Cue == By.None) Notice(i, time); Think(i, time);
            }
            Talk(p, time); if (_ctx.Tick % 6 == 4) Crew(time);
        }

        /// <summary>Puts everybody on the floor they are standing on. Buildings have registered their floors by the first tick.</summary>
        void Settle() { _settled = true; for (int i = 0; i < _s.Length; i++) { Vec3 p = _s[i].Position; if (_ctx.Collision.ProbeGround(p + new Vec3(0f, 1f, 0f), 0.6f, 3f, out GroundHit g)) p.Y = g.Height; _s[i].Position = p; _m[i].Outside = FootPaths.Around(_ctx.Structures, p.XZ) < 0; } }

        // ---------------------------------------------------------------- walking

        void Go(int i, Vec2 to, float speed) { Mind m = _m[i]; m.WayCount = FootPaths.Find(_ctx.Structures, _s[i].Position.XZ, to, m.Way); m.WayAt = 0; m.Walk = MathF.Max(0.4f, speed * _defs[i].Mobility); }
        void Walk(int i, float dt)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; float step = m.Walk * dt; Vec2 at = s.Position.XZ;
            while (m.WayAt < m.WayCount && step > 0f) { Vec2 d = m.Way[m.WayAt] - at; float left = d.Length; if (left > 0.02f) s.Heading = MathX.Bearing(d); if (left <= step) { at = m.Way[m.WayAt++]; step -= left; } else { at += d * (step / left); step = 0f; } }
            float y = s.Position.Y; if ((_ctx.Tick + i) % 6 == 0 && _ctx.Collision.ProbeGround(new Vec3(at.X, y + 1f, at.Y), 0.8f, 3.2f, out GroundHit g)) y = g.Height; s.Position = Vec3.FromXZ(at, y); if (m.WayAt >= m.WayCount) m.Outside = FootPaths.Around(_ctx.Structures, at) < 0;
        }

        // ---------------------------------------------------------------- noticing

        void Cue(int i, By by, double when, int cause, EntityRef teller) { Mind m = _m[i]; if (m.Cue != By.None && m.CueAt <= when) return; m.Cue = by; m.CueAt = when; m.Cause = cause; m.Teller = teller; }

        /// <summary>Twice a second. Chances are per second and grow with attention; nobody notices everything.</summary>
        void Notice(int i, double time)
        {
            Mind m = _m[i]; ResidentDef d = _defs[i]; ref ResidentState s = ref _s[i]; if (s.Activity > ResidentActivity.Unaware || m.Clear) return; float sharp = 0.4f + d.Attention; Vec2 at = s.Position.XZ; const float half = 0.5f;
            IReadOnlyList<WarningArea> w = _ctx.Comms.Warnings;
            if (d.HasWeatherRadio) for (int k = 0; k < w.Count; k++) if (w[k].Active && WeatherDesk.Rank(w[k].Kind) >= 2 && time > w[k].Issued + 9.0 && WeatherDesk.Inside(w[k].Polygon, at) && _rng.Chance(0.12f * sharp * half)) { Cue(i, By.Radio, time + _rng.Range(1f, 5f), w[k].EventId, new EntityRef(EntityKind.Warning, w[k].Id)); return; }
            IReadOnlyList<bool> on = _ctx.Comms.SirensActive; SirenDef[] sirens = _ctx.District.Sirens;
            for (int k = 0; k < on.Count && k < sirens.Length; k++) if (on[k]) { float reach = sirens[k].Radius * (m.Outside ? 1f : 0.6f), far = Vec2.Distance(sirens[k].Position.XZ, at); if (far < reach && _rng.Chance(0.2f * sharp * (1.2f - far / reach) * half)) { Cue(i, By.Siren, time + _rng.Range(2f, 9f), Latest(SimEventType.SirenStarted, sirens[k].PowerNode), new EntityRef(EntityKind.PowerNode, sirens[k].PowerNode)); return; } }
            IReadOnlyList<VortexState> live = _ctx.Vortices.Live;
            for (int k = 0; k < live.Count; k++)
            {
                VortexState v = live[k]; if (v.NodeCount == 0 || v.Kind == VortexKind.Subvortex || !v.ReachesSurface && v.Kind != VortexKind.ElevatedFunnel && v.Kind != VortexKind.Tornado) continue; Vec3 foot = v.Foot; float far = Vec2.Distance(foot.XZ, at); var who = new EntityRef(EntityKind.Vortex, v.Id);
                if (v.ReachesSurface && far < 1300f && _rng.Chance(0.3f * (1f - far / 1300f) * half)) { Cue(i, By.Sound, time + _rng.Range(1f, 4f), Latest(SimEventType.TornadoTouchdown, v.Id), who); return; } // it carries over a mile, like a train that does not pass
                if (far < 3800f && _rng.Chance(0.09f * sharp * (1f - far / 3800f) * (m.Outside ? 1f : 0.3f) * half) && (!m.Outside || _ctx.Collision.LineOfSight(s.Position + new Vec3(0f, 1.6f, 0f), foot + new Vec3(0f, 120f, 0f)))) { Cue(i, By.Sight, time + _rng.Range(2f, 6f), Latest(v.ReachesSurface ? SimEventType.TornadoTouchdown : SimEventType.VortexFormed, v.Id), who); return; }
            }
            for (int k = 0; k < _s.Length; k++) if (k != i && _s[k].AlertedAt >= 0 && time - _s[k].AlertedAt < 90.0 && _s[k].Activity >= ResidentActivity.Deciding && Vec2.Distance(_s[k].Position.XZ, at) < 28f) { Cue(i, By.Neighbour, time + _rng.Range(3f, 9f), _s[k].AlertEvent, new EntityRef(EntityKind.Resident, _s[k].Id)); return; }
        }
        int Latest(SimEventType type, int subject) { IEventLog log = _ctx.Events; for (int i = log.Count - 1; i >= 0; i--) { SimEvent e = log[i]; if (e.Type == type && e.Subject.Id == subject) return e.Id; } return 0; }

        /// <summary>A horn held in the yard brings people to the door.</summary>
        void Hear(PlayerState p, float dt)
        {
            bool sounding = p.Mode == PlayerMode.Driving && _ctx.Command.Drive.Horn; _horn = sounding ? _horn + dt : 0f; if (!sounding || _horn < 0.8f || _horn - dt >= 0.8f) return; double time = _ctx.Time;
            for (int i = 0; i < _s.Length; i++) if (_s[i].Activity == ResidentActivity.Unaware && _m[i].Cue == By.None && !_m[i].Clear && Vec2.Distance(_s[i].Position.XZ, p.Position.XZ) < 95f && Danger()) Cue(i, By.Horn, time + _rng.Range(3f, 8f), 0, new EntityRef(EntityKind.Player, 0));
        }

        // ---------------------------------------------------------------- deciding

        void Think(int i, double time)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; float calm = 1.55f - _defs[i].Attention; if (m.Cue != By.None && s.Activity == ResidentActivity.Unaware) { if (time >= m.CueAt) Alert(i, time); else Potter(i, time); return; }
            switch (s.Activity)
            {
                case ResidentActivity.Unaware: Potter(i, time); break;
                case ResidentActivity.Watching:
                    if (m.Clear) return; Face(i); if (time < m.Until) return;
                    // A siren or a voice on the radio with nothing to see: some shrug, once. The next cue counts.
                    bool weak = m.Cue == By.Radio || m.Cue == By.Siren || m.Cue == By.Horn; if (weak && m.Ignored == 0 && !Sees(i) && _rng.Chance(0.4f * (1f - _defs[i].Attention))) { m.Ignored++; m.Cue = By.None; s.Activity = ResidentActivity.Unaware; m.StopUntil = time + 30; return; }
                    s.Activity = ResidentActivity.Deciding; m.Until = time + _rng.LogNormal(20f, 0.45f) * calm * Urgency(i); break;
                case ResidentActivity.Deciding:
                    if (time < m.Until && !Close(i)) return; if (!m.Gathering) { m.Gathering = true; m.Until = time + (Close(i) ? 1f : _rng.Range(6f, 18f) * calm); if (!Close(i)) return; } // shoes, the dog, a flashlight, the good radio
                    Shelter(i, time); break;
                case ResidentActivity.MovingToShelter: if (m.WayAt < m.WayCount) return; Arrive(i, time); break;
                case ResidentActivity.Sheltered: if (time - s.ShelteredAt < 200.0 || Danger() && Near(i, 6000f) || _ctx.Comms.IsWarned(s.Position.XZ, WarningKind.Tornado) && time - s.ShelteredAt < 900.0) return; m.Clear = true; s.Activity = ResidentActivity.Watching; Go(i, _stops[i][1], 1.2f); break;
            }
        }

        /// <summary>An ordinary evening: a while here, a while there, and a look at the sky from the yard.</summary>
        void Potter(int i, double time)
        {
            Mind m = _m[i]; if (m.WayAt < m.WayCount) return; if (time < m.StopUntil) { if (m.Outside) Face(i); return; } Vec2[] stops = _stops[i]; m.Stop = (m.Stop + 1 + (_rng.Chance(0.3f) ? 1 : 0)) % stops.Length; m.StopUntil = time + (m.Stop == 0 ? _rng.Range(70f, 190f) : _rng.Range(20f, 60f)); AtmosphereSample a = _ctx.SampleAt(_s[i].Position); if (m.Stop != 0 && (a.RainRate > 8f || a.Wind.Length > 22f)) m.Stop = 0; // not in this
            Go(i, stops[m.Stop], 1.25f);
        }

        void Alert(int i, double time)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; s.Activity = ResidentActivity.Watching; if (s.AlertedAt < 0) s.AlertedAt = time; m.Until = time + (m.Cue == By.Sight || m.Cue == By.Sound ? _rng.Range(2f, 7f) : m.Cue == By.Player ? _rng.Range(1f, 5f) : _rng.LogNormal(12f, 0.4f) * (1.5f - _defs[i].Attention));
            s.AlertEvent = _ctx.Events.Add(new SimEvent { Type = SimEventType.ResidentAlerted, Cause = m.Cue == By.Sight || m.Cue == By.Sound || m.Cue == By.Wind ? CauseKind.Wind : CauseKind.Human, Subject = new EntityRef(EntityKind.Resident, s.Id), Source = m.Teller, CauseId = m.Cause, Position = s.Position, Value0 = (float)m.Cue, Note = Cues[(int)m.Cue] });
            if (m.Cue != By.Player && m.Cue != By.Sound && !m.Outside && _rng.Chance(0.55f)) Go(i, _stops[i][1], 1.5f); // most people have to see for themselves
        }
        static readonly string[] Cues = { null, "heard it on the radio", "heard the siren", "saw it", "heard it coming", "was told by a neighbor", "got a call", "was warned at the door", "heard a horn in the yard", "felt the wind" };

        void Shelter(int i, double time)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; s.Activity = ResidentActivity.MovingToShelter; StructureInstance home = Home(i); Vec2 to = s.Position.XZ; m.Hurry = Danger() && Near(i, 4000f); if (home != null) to = home.Pose.TransformPoint(home.Archetype.ShelterLocal).XZ; Go(i, to, m.Hurry ? 2.7f : 1.6f);
            // One call before going down, if they are the kind.
            if (m.Called || m.Cue == By.Phone || !_rng.Chance(0.75f * _defs[i].Attention)) return; m.Called = true; int best = -1; float near = 1200f; for (int k = 0; k < _s.Length; k++) { if (_defs[k].HomeStructure == _defs[i].HomeStructure || _s[k].AlertedAt >= 0) continue; float r = Vec2.Distance(_s[k].Position.XZ, s.Position.XZ); if (r < near) { near = r; best = k; } }
            if (best >= 0) Cue(best, By.Phone, time + _rng.Range(12f, 35f), s.AlertEvent, new EntityRef(EntityKind.Resident, s.Id));
        }

        void Arrive(int i, double time)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; StructureInstance home = Home(i); s.Activity = ResidentActivity.Sheltered; if (home != null) { s.Position = home.Pose.TransformPoint(home.Archetype.ShelterLocal); s.Structure = home.Id; } m.Outside = home == null; s.Room = _ctx.Structures.IsSheltered(s.Position, out int inside, out int room) && inside == s.Structure ? room : ShelterRoom(home); m.Version = -1;
            if (s.ShelteredAt >= 0) return; s.ShelteredAt = time; _ctx.Events.Add(new SimEvent { Type = SimEventType.ResidentSheltered, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Resident, s.Id), Source = new EntityRef(EntityKind.Structure, s.Structure), CauseId = s.AlertEvent, Position = s.Position, Value0 = (float)(time - s.AlertedAt) });
        }
        static int ShelterRoom(StructureInstance s)
        {
            RoomDef[] rooms = s?.Archetype?.Rooms; if (rooms == null) return -1; Vec3 p = s.Archetype.ShelterLocal; int best = -1; float near = float.MaxValue; for (int i = 0; i < rooms.Length; i++) { Vec3 d = p - rooms[i].Center, h = rooms[i].HalfExtents; float r = MathF.Max(MathF.Abs(d.X) - h.X, MathF.Max(MathF.Abs(d.Y) - h.Y, MathF.Abs(d.Z) - h.Z)); if (r < near) { near = r; best = rooms[i].Id; } } return best;
        }

        // ---------------------------------------------------------------- judging the danger

        /// <summary>A storm anybody would worry about: rotation low enough to see, or something already on the ground.</summary>
        bool Danger()
        {
            IReadOnlyList<VortexState> v = _ctx.Vortices.Live; for (int i = 0; i < v.Count; i++) if (v[i].ReachesSurface && v[i].Kind != VortexKind.Gustnado) return true; IReadOnlyList<StormCellState> c = _ctx.Weather.Cells; for (int i = 0; i < c.Count; i++) if (c[i].Phase == StormPhase.WallCloud || c[i].Phase == StormPhase.Tornadic) return true; return false;
        }
        bool Near(int i, float reach) { Vec2 at = _s[i].Position.XZ; IReadOnlyList<VortexState> v = _ctx.Vortices.Live; for (int k = 0; k < v.Count; k++) if (v[k].ReachesSurface && Vec2.Distance(v[k].Foot.XZ, at) < reach) return true; return false; }
        bool Close(int i) => Near(i, 700f);
        bool Sees(int i) { Vec3 eye = _s[i].Position + new Vec3(0f, 1.6f, 0f); IReadOnlyList<VortexState> v = _ctx.Vortices.Live; for (int k = 0; k < v.Count; k++) if (v[k].NodeCount > 0 && Vec2.Distance(v[k].Foot.XZ, eye.XZ) < 4500f && (_m[i].Outside && _ctx.Collision.LineOfSight(eye, v[k].Foot + new Vec3(0f, 150f, 0f)))) return true; return false; }
        float Urgency(int i) { By c = _m[i].Cue; float u = c == By.Sight || c == By.Sound ? 0.35f : c == By.Player || c == By.Neighbour || c == By.Phone ? 0.6f : 1f; if (_ctx.Comms.IsWarned(_s[i].Position.XZ, WarningKind.TornadoConfirmed)) u *= 0.6f; return _m[i].Ignored > 0 ? u * 0.7f : u; }

        /// <summary>Turns toward the most interesting thing in the sky.</summary>
        void Face(int i)
        {
            Vec2 at = _s[i].Position.XZ, to = at; IReadOnlyList<VortexState> v = _ctx.Vortices.Live; if (v.Count > 0 && v[0].NodeCount > 0) to = v[0].Foot.XZ; else if (_ctx.Weather.Cells.Count > 0) to = _ctx.Weather.Cells[0].MesoCenter; if (Vec2.Distance(at, to) < 1f) return; float turn = MathX.DeltaAngle(_s[i].Heading, MathX.Bearing(to - at)); _s[i].Heading = MathX.WrapTwoPi(_s[i].Heading + MathX.Clamp(turn, -0.7f, 0.7f));
        }
    }
}
