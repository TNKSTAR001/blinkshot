using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public sealed partial class ResidentSystem
    {
        // ---------------------------------------------------------------- what the storm does to people

        /// <summary>The building somebody is in, or null in the open.</summary>
        StructureInstance Inside(int i)
        {
            if (_s[i].Activity == ResidentActivity.Sheltered) return Home(i); if (_m[i].Outside) return null; int at = FootPaths.Around(_ctx.Structures, _s[i].Position.XZ); return at >= 0 ? _ctx.Structures.All[at] : null;
        }

        /// <summary>
        /// Twice a second. Outcomes follow from the wind in the open and from what is left of the building indoors: a cellar under a house that has come down is safe but shut, an inside room that has
        /// lost its walls is not a room any more. True while somebody needs help or has had it, so that nothing else moves them.
        /// </summary>
        bool Harm(int i, double time)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; if (Busy(s.Activity)) return true; StructureInstance b = Inside(i); float wind = _ctx.SampleAt(s.Position + new Vec3(0f, 1.2f, 0f)).Wind.Flat.Length;
            if (b == null)
            {
                if (wind > 24f && s.Activity <= ResidentActivity.Watching && m.Cue != By.Wind && !m.Clear) { m.Cue = By.None; s.Activity = ResidentActivity.Unaware; Cue(i, By.Wind, time, LastTouchdown(), Blower(s.Position)); }
                // Standing gets impossible near 40 m/s, and everything loose is already in the air by then. The dose is in seconds at 48 m/s.
                if (wind > 36f) m.Exposure += MathX.Sq((wind - 36f) / 12f) * 0.5f; if (m.Exposure > 4f + 4f * SimRandom.Value01((uint)s.Id, 0x4A1u)) Hurt(i, false, MathX.Clamp(0.3f + (wind - 40f) / 80f, 0.3f, 0.8f), CauseKind.Wind, Blower(s.Position), LastTouchdown(), time); return Busy(s.Activity);
            }
            ComponentDef[] parts = b.Archetype.Components; if (parts == null || b.Components == null) return false; int room = s.Activity == ResidentActivity.Sheltered ? s.Room : -1; bool cellar = room >= 0 && room < b.Archetype.Rooms.Length && b.Archetype.Rooms[room].Basement;
            if (b.Version != m.Version)
            {
                m.Version = b.Version; int all = 0, gone = 0, mine = 0, open = 0, last = 0, why = -1;
                for (int k = 0; k < parts.Length && k < b.Components.Length; k++)
                {
                    bool off = b.Components[k].Status >= ComponentStatus.Detached; ComponentKind kind = parts[k].Kind; bool shell = kind == ComponentKind.WallFrame || kind == ComponentKind.Truss || kind == ComponentKind.InteriorWall || kind == ComponentKind.Ceiling || kind == ComponentKind.Post || kind == ComponentKind.Beam; if (!shell) continue;
                    all++; if (off) { gone++; if (b.Components[k].LastEvent > last) { last = b.Components[k].LastEvent; why = k; } } if (room >= 0 && parts[k].Room == room) { mine++; if (off) open++; }
                }
                m.Exposure = room >= 0 && mine > 0 && open * 2 > mine ? MathF.Max(m.Exposure, 0.01f) : m.Exposure; float lost = all > 0 ? gone / (float)all : 0f; EntityRef part = why >= 0 ? new EntityRef(EntityKind.StructureComponent, b.Id, parts[why].Id) : new EntityRef(EntityKind.Structure, b.Id); CauseKind cause = why >= 0 ? b.Components[why].Cause : CauseKind.LossOfSupport;
                if (cellar) { if (lost > 0.55f) Hurt(i, true, 0.05f, cause, part, last, time); } else if (lost > 0.6f) Hurt(i, true, 0.35f + 0.25f * SimRandom.Value01((uint)s.Id, 0x4A2u), cause, part, last, time); else if (mine > 0 && open * 2 > mine && lost > 0.3f) Hurt(i, false, 0.3f, cause, part, last, time);
            }
            else if (!cellar && m.Exposure > 0f && wind > 40f) { m.Exposure += MathX.Sq((wind - 40f) / 14f) * 0.25f; if (m.Exposure > 5f) Hurt(i, false, 0.35f, CauseKind.Wind, Blower(s.Position), LastTouchdown(), time); }
            return Busy(s.Activity);
        }
        int LastTouchdown() { IEventLog log = _ctx.Events; for (int i = log.Count - 1; i >= 0; i--) if (log[i].Type == SimEventType.TornadoTouchdown) return log[i].Id; return 0; }
        EntityRef Blower(in Vec3 at)
        {
            AtmosphereSample a = _ctx.SampleAt(at); if (a.DominantVortex > 0) return new EntityRef(EntityKind.Vortex, a.DominantVortex); IReadOnlyList<StormCellState> c = _ctx.Weather.Cells; return c.Count > 0 ? new EntityRef(EntityKind.StormCell, c[0].Id) : EntityRef.None;
        }

        void Hurt(int i, bool trapped, float injury, CauseKind cause, EntityRef by, int causeEvent, double time)
        {
            Mind m = _m[i]; ref ResidentState s = ref _s[i]; s.Activity = trapped ? ResidentActivity.Trapped : ResidentActivity.Injured; s.Injury = injury; m.WayCount = m.WayAt = 0; m.HelpAt = time + _rng.Range(45f, 100f); bool well = injury < 0.15f;
            m.HarmEvent = _ctx.Events.Add(new SimEvent { Type = SimEventType.ResidentInjured, Cause = cause, Subject = new EntityRef(EntityKind.Resident, s.Id), Source = by, CauseId = causeEvent, Position = s.Position, Value0 = injury, Value1 = trapped ? 1f : 0f, Note = trapped ? well ? "shut in, not hurt" : "trapped and hurt" : "hurt" });
        }
        void Rescue(int i, EntityRef by, double time)
        {
            ref ResidentState s = ref _s[i]; s.Activity = ResidentActivity.Rescued; StructureInstance home = Home(i); if (home != null && _ctx.Structures.Get(s.Structure) != null) { Vec2 out_ = FootPaths.Door(home, 6f); s.Position = Vec3.FromXZ(out_, _ctx.Terrain.Height(out_.X, out_.Y)); } _m[i].Outside = true; _m[i].HelpAt = -1;
            _ctx.Events.Add(new SimEvent { Type = SimEventType.ResidentRescued, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Resident, s.Id), Source = by, CauseId = _m[i].HarmEvent, Position = s.Position, Value0 = s.Injury });
        }

        /// <summary>A house on fire is left, whatever is outside.</summary>
        void Fire(int i, double time)
        {
            ref ResidentState s = ref _s[i]; if (!_ctx.Fire.AnyActive || s.Activity == ResidentActivity.Evacuating) return; int home = _defs[i].HomeStructure; if (Inside(i)?.Id != home) return; IReadOnlyList<FireNode> nodes = _ctx.Fire.Nodes;
            for (int k = 0; k < nodes.Count; k++)
            {
                FireNode n = nodes[k]; if (n.State != BurnState.Flaming || n.Fuel.Kind != EntityKind.StructureComponent || n.Fuel.Id != home) continue; StructureInstance b = Home(i); if (b == null) return; Vec3 wind = _ctx.SampleAt(s.Position).Wind; Vec2 up = wind.Flat.Length > 0.5f ? new Vec2(-wind.X, -wind.Z).Normalized : new Vec2(0f, 1f);
                s.Activity = ResidentActivity.Evacuating; if (s.AlertedAt < 0) s.AlertedAt = time; _m[i].Cue = By.Sight; Go(i, b.Pose.Position.XZ + up * 34f, 2.6f); _ctx.Events.Add(new SimEvent { Type = SimEventType.ResidentEvacuated, Cause = CauseKind.Fire, Subject = new EntityRef(EntityKind.Resident, s.Id), Source = new EntityRef(EntityKind.Fire, n.Id), CauseId = n.CauseEvent, Position = s.Position }); return;
            }
        }

        // ---------------------------------------------------------------- the player at the door

        /// <summary>Offers to warn somebody who does not know, or to help somebody who cannot get out. Helping takes some seconds of staying there.</summary>
        void Talk(PlayerState p, double time)
        {
            if (_helping >= 0)
            {
                if (p.Mode != PlayerMode.OnFoot || Vec2.Distance(p.Position.XZ, _s[_helping].Position.XZ) > 7f || _s[_helping].Activity == ResidentActivity.Rescued) { _helping = -1; return; }
                if (time >= _helpDone) { Rescue(_helping, new EntityRef(EntityKind.Player, 0), time); _helping = -1; _offer.Hide(_ctx); } return;
            }
            int best = -1; bool help = false; float near = 3.2f;
            if (p.Mode == PlayerMode.OnFoot) for (int i = 0; i < _s.Length; i++)
            {
                bool needs = _s[i].Activity == ResidentActivity.Trapped || _s[i].Activity == ResidentActivity.Injured, told = !needs && (_s[i].Activity == ResidentActivity.Unaware || _s[i].Activity == ResidentActivity.Watching) && !_m[i].Clear && _m[i].Cue != By.Player; if (!needs && !told) continue;
                Vec3 d = _s[i].Position - p.Position; float r = d.Flat.Length - (needs ? 2.5f : 0f); if (r < near && MathF.Abs(d.Y) < 4f && (needs || Danger())) { near = r; best = i; help = needs; }
            }
            if (best < 0) { _offer.Hide(_ctx); _offerFor = -1; return; } if (_offerFor != best || _offerHelp != help) _offer.Hide(_ctx); _offerFor = best; _offerHelp = help; if (_textFor != best) { string first = First(_defs[best].Name); _textFor = best; _helpText = "Help " + first; _warnText = "Warn " + first; } _offer.Show(_ctx, help ? _helpText : _warnText, new EntityRef(EntityKind.Resident, _defs[best].Id));
            if (!_offer.Taken(_ctx)) return; if (help) { _helping = best; _helpDone = time + 8.0; } else { _m[best].Cue = By.None; _s[best].Activity = ResidentActivity.Unaware; Cue(best, By.Player, time + 0.8, LastDanger(), new EntityRef(EntityKind.Player, 0)); _offer.Hide(_ctx); }
        }
        string _helpText, _warnText; int _textFor = -1;
        static string First(string name) { if (string.IsNullOrEmpty(name)) return "them"; int sp = name.IndexOf(' '); return sp < 0 ? name : name.Substring(0, sp); }
        int LastDanger() { IEventLog log = _ctx.Events; for (int i = log.Count - 1; i >= 0; i--) if (log[i].Type == SimEventType.TornadoTouchdown || log[i].Type == SimEventType.WallCloudFormed) return log[i].Id; return 0; }

        // ---------------------------------------------------------------- the volunteer fire crew

        public enum CrewTask : byte { AtHome, Dressing, Driving, Blocked, Working }
        const float CrewSpeed = 17f; // m/s: a loaded truck on county roads with things lying about

        bool _hasCrew; Vec2 _crewHome, _crewAt, _crewGoal; CrewTask _crewTask; int _crewFor = -1, _crewLeg, _crewClosures = -1; double _crewUntil, _crewLast; float _crewLength; readonly List<Vec2> _crewRoute = new List<Vec2>(64);
        /// <summary>Where the crew's truck is and what they are doing, for the map and the scene.</summary>
        public Vec3 CrewPosition => Vec3.FromXZ(_crewAt, _ctx.Terrain.Height(_crewAt.X, _crewAt.Y));
        public CrewTask CrewDoing => _crewTask;
        /// <summary>The points the crew is following and how far along it is.</summary>
        public IReadOnlyList<Vec2> CrewRoute => _crewRoute;
        public int CrewLeg => _crewLeg;

        void InitCrew() { PlaceDef[] places = _ctx.District?.Places; if (places == null) return; for (int i = 0; i < places.Length; i++) if (places[i].Kind == PlaceKind.FireStation && !_hasCrew) { _hasCrew = true; _crewHome = _crewAt = places[i].Position.XZ; } }

        /// <summary>Ten times a second. They go where someone needs help, by roads that are open, and turn around when one is not.</summary>
        void Crew(double time)
        {
            if (!_hasCrew) return; float dt = (float)Math.Min(0.5, Math.Max(0.0, time - _crewLast)); _crewLast = time;
            if (_crewFor >= 0 && _s[_crewFor].Activity == ResidentActivity.Rescued) { _crewFor = -1; if (_crewTask != CrewTask.AtHome) _crewTask = CrewTask.Dressing; _crewUntil = time + 5; }
            if (_crewFor < 0)
            {
                for (int i = 0; i < _s.Length; i++) if (_m[i].HelpAt >= 0 && time >= _m[i].HelpAt && (_s[i].Activity == ResidentActivity.Trapped || _s[i].Activity == ResidentActivity.Injured)) { _crewFor = i; break; }
                if (_crewFor < 0) return; if (_crewTask == CrewTask.AtHome) { _crewTask = CrewTask.Dressing; _crewUntil = time + _rng.Range(40f, 75f); } Radio(_s[_crewFor].Activity == ResidentActivity.Trapped ? "dispatch.trapped" : "dispatch.hurt", 2, 1); return;
            }
            switch (_crewTask)
            {
                case CrewTask.Dressing: if (time < _crewUntil) return; _crewGoal = _s[_crewFor].Position.XZ; if (Near(_crewFor, 2600f)) { _crewUntil = time + 5; return; } _crewClosures = -1; _crewTask = CrewTask.Driving; Radio("fire.rolling", 1, 1); break; // nobody drives into it
                case CrewTask.Driving: case CrewTask.Blocked:
                    int closures = Closures(); if (closures != _crewClosures) { bool first = _crewClosures < 0; float before = _crewLength; _crewClosures = closures; bool way = _ctx.Roads.FindRoute(_crewAt, _crewGoal, true, _crewRoute, out _crewLength); _crewLeg = 0; if (!way) { _crewRoute.Clear(); if (_crewTask != CrewTask.Blocked) Radio("fire.stuck", 2, 2); _crewTask = CrewTask.Blocked; return; } if (!first && _crewTask == CrewTask.Driving && _crewLength > before + 200f) Radio("fire.around", 1, 2); _crewTask = CrewTask.Driving; }
                    if (_crewTask == CrewTask.Blocked) return; float step = CrewSpeed * dt; _crewLength = MathF.Max(0f, _crewLength - step);
                    while (_crewLeg < _crewRoute.Count && step > 0f) { Vec2 d = _crewRoute[_crewLeg] - _crewAt; float left = d.Length; if (left <= step) { _crewAt = _crewRoute[_crewLeg++]; step -= left; } else { _crewAt += d * (step / left); step = 0f; } }
                    if (_crewLeg >= _crewRoute.Count) { _crewTask = CrewTask.Working; _crewUntil = time + 35.0 + 60.0 * _s[_crewFor].Injury; } break;
                case CrewTask.Working: if (time < _crewUntil) return; Rescue(_crewFor, new EntityRef(EntityKind.Crew, 1), time); _crewFor = -1; _crewTask = CrewTask.Dressing; _crewUntil = time + 10; Radio("fire.out", 1, 3); break;
            }
        }
        int Closures() { IReadOnlyList<RoadDef> roads = _ctx.Roads.Roads; int h = 17; for (int i = 0; i < roads.Count; i++) if (_ctx.Roads.GetStatus(roads[i].Id).Closed) h = unchecked(h * 31 + roads[i].Id + 1); return h & int.MaxValue; }
        void Radio(string group, int priority, double delay) => (_ctx.Comms as CommsSystem)?.Say(group, priority, delay, 60, _crewFor >= 0 ? _m[_crewFor].HarmEvent : 0, 30);

        // ---------------------------------------------------------------- saving

        public void Save(SaveNode n)
        {
            n.Set("rng", _rng).Set("settled", _settled).Set("offerFor", _offerFor).Set("offerHelp", _offerHelp).Set("helping", _helping).Set("helpDone", _helpDone).Set("horn", _horn); _offer.Save(n, "offer"); SaveNode a = n.Array_("people");
            for (int i = 0; i < _s.Length; i++)
            {
                ResidentState s = _s[i]; Mind m = _m[i]; SaveNode o = a.AddObject().Set("id", s.Id).Set("activity", (int)s.Activity).Set("at", s.Position).Set("heading", s.Heading).Set("alerted", s.AlertedAt).Set("sheltered", s.ShelteredAt).Set("alertEvent", s.AlertEvent).Set("injury", s.Injury).Set("structure", s.Structure).Set("room", s.Room)
                    .Set("cue", (int)m.Cue).Set("cueAt", m.CueAt).Set("until", m.Until).Set("cause", m.Cause).Set("teller", m.Teller).Set("outside", m.Outside).Set("hurry", m.Hurry).Set("clear", m.Clear).Set("called", m.Called).Set("gathering", m.Gathering).Set("stop", m.Stop).Set("ignored", m.Ignored).Set("stopUntil", m.StopUntil).Set("exposure", m.Exposure).Set("version", m.Version).Set("walk", m.Walk).Set("harm", m.HarmEvent).Set("helpAt", m.HelpAt);
                SaveNode w = o.Array_("way"); for (int k = m.WayAt; k < m.WayCount; k++) { w.Add(m.Way[k].X); w.Add(m.Way[k].Y); }
            }
            SaveNode c = n.Object("crew"); c.Set("at", _crewAt).Set("goal", _crewGoal).Set("task", (int)_crewTask).Set("for", _crewFor).Set("leg", _crewLeg).Set("closures", _crewClosures).Set("until", _crewUntil).Set("last", _crewLast).Set("length", _crewLength); SaveNode r = c.Array_("route"); for (int i = 0; i < _crewRoute.Count; i++) { r.Add(_crewRoute[i].X); r.Add(_crewRoute[i].Y); }
        }
        public void Load(SaveNode n)
        {
            n.GetRandom("rng", _rng); _settled = n.GetBool("settled"); _offerFor = n.GetInt("offerFor", -1); _offerHelp = n.GetBool("offerHelp"); _helping = n.GetInt("helping", -1); _helpDone = n.GetDouble("helpDone", -1); _horn = n.GetFloat("horn"); _offer.Load(n, "offer"); _textFor = -1; _helpText = _warnText = null; SaveNode a = n["people"]; if (a.Count != _s.Length) throw new FormatException("The save lists other residents");
            for (int i = 0; i < _s.Length; i++)
            {
                SaveNode o = a[i]; _s[i] = new ResidentState { Id = o.GetInt("id"), Activity = (ResidentActivity)o.GetInt("activity"), Position = o.GetVec3("at"), Heading = o.GetFloat("heading"), AlertedAt = o.GetDouble("alerted", -1), ShelteredAt = o.GetDouble("sheltered", -1), AlertEvent = o.GetInt("alertEvent"), Injury = o.GetFloat("injury"), Structure = o.GetInt("structure"), Room = o.GetInt("room", -1) };
                Mind m = _m[i]; m.Cue = (By)o.GetInt("cue"); m.CueAt = o.GetDouble("cueAt", -1); m.Until = o.GetDouble("until"); m.Cause = o.GetInt("cause"); m.Teller = o.GetEntity("teller"); m.Outside = o.GetBool("outside"); m.Hurry = o.GetBool("hurry"); m.Clear = o.GetBool("clear"); m.Called = o.GetBool("called"); m.Gathering = o.GetBool("gathering"); m.Stop = o.GetInt("stop"); m.Ignored = o.GetInt("ignored");
                m.StopUntil = o.GetDouble("stopUntil"); m.Exposure = o.GetFloat("exposure"); m.Version = o.GetInt("version", -1); m.Walk = o.GetFloat("walk"); m.HarmEvent = o.GetInt("harm"); m.HelpAt = o.GetDouble("helpAt", -1); SaveNode w = o["way"]; m.WayAt = 0; m.WayCount = Math.Min(w.Count / 2, m.Way.Length); for (int k = 0; k < m.WayCount; k++) m.Way[k] = new Vec2(w[2 * k].AsFloat, w[2 * k + 1].AsFloat);
            }
            SaveNode c = n["crew"]; _crewAt = c.GetVec2("at", _crewHome); _crewGoal = c.GetVec2("goal"); _crewTask = (CrewTask)c.GetInt("task"); _crewFor = c.GetInt("for", -1); if (_crewFor >= _s.Length || _helping >= _s.Length) throw new FormatException("The save names nobody who lives here"); _crewLeg = c.GetInt("leg"); _crewClosures = c.GetInt("closures", -1); _crewUntil = c.GetDouble("until"); _crewLast = c.GetDouble("last"); _crewLength = c.GetFloat("length");
            _crewRoute.Clear(); SaveNode r = c["route"]; for (int i = 0; i + 1 < r.Count; i += 2) _crewRoute.Add(new Vec2(r[i].AsFloat, r[i + 1].AsFloat));
        }
    }
}
