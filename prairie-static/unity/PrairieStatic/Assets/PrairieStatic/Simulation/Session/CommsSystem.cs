using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Everything that is said and everything that depends on being heard: the relay on River Road, the weather desk and its warnings, the volunteers' net, the county's dispatcher, three other chasers
    /// and the sirens. All of it is fictional and stays inside the game.
    ///
    /// One rule makes the evening: a message needs a path. Reports from west of the river and new bulletins both go through the relay. When it has no power the desk cannot hear and cannot be heard,
    /// and the transmitter goes on repeating the last bulletin it was given.
    /// </summary>
    public sealed partial class CommsSystem : IComms
    {
        /// <summary>Below this nobody can make out a voice.</summary>
        public const float Readable = 0.12f;

        struct Pending { public RadioChannel Channel; public string Speaker, Text, Key; public int Priority, Source; public double Due, Until; public bool Near, Bulletin; }

        SimContext _ctx; LineBook _lines; SimRandom _delay; WeatherDesk _desk;
        readonly List<RadioMessage> _messages = new List<RadioMessage>(128); readonly List<Pending> _queue = new List<Pending>(32); double _airFree; int _cursor, _submitTick = -1;
        // Fixed facts of the district.
        EntityRef _relayPower; int _relayStructure = -1, _relayFeeder = -1; Vec3 _relayAt, _generatorAt, _townAt, _bridgeAt; float _mastHeight = 30f; bool _hasRelay, _hasTown, _hasBridge, _hasGenerator, _stale;
        // The relay now.
        bool _powered = true, _mast = true, _online = true; int _mastVersion = -1; double _onlineAt, _offAt = -1; int _relayEvent; PromptOffer _generator;

        public string Name => "Comms";
        public IReadOnlyList<RadioMessage> Messages => _messages;
        /// <summary>The relay carries voices and bulletins right now.</summary>
        public bool RelayOnline => _online;
        /// <summary>It is off the air and starting the generator by hand would bring it back.</summary>
        public bool RelayNeedsHand => _hasRelay && !_powered && _mast && _hasGenerator;
        /// <summary>The mast has come down. No generator helps.</summary>
        public bool RelayMastDown => _hasRelay && !_mast;
        /// <summary>The event that took the relay off the air, or brought it back.</summary>
        public int RelayEvent => _relayEvent;
        /// <summary>Generator handle of the relay, where somebody has to stand.</summary>
        public Vec3 GeneratorAt => _generatorAt;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _lines = new LineBook(ctx.Rng("Comms.lines")); _delay = ctx.Rng("Comms.delay"); Survey(); _desk = new WeatherDesk(ctx); InitSirens();
            // Somebody saw this storm earlier and warned for where it was going then.
            StormSeedDef[] storms = ctx.Scenario.Storms; _stale = _hasRelay && _hasTown && storms != null && storms.Length > 0 && storms[0].Intensity >= 0.5f; if (_stale) FirstBulletin(); if (_hasRelay) Greet();
        }

        /// <summary>Finds the relay, its supply, its generator, the town and the bridge in the district. Any of them may be missing.</summary>
        void Survey()
        {
            DistrictDef d = _ctx.District; if (d == null) return; float near = 90f;
            foreach (PlaceDef p in d.Places) { if (p.Kind == PlaceKind.RelayStation && !_hasRelay) { _hasRelay = true; _relayAt = _generatorAt = p.Position; } if (p.Kind == PlaceKind.FireStation || p.Kind == PlaceKind.Town && !_hasTown) { _hasTown = true; _townAt = p.Position; } }
            if (d.Bridges.Length > 0) { _hasBridge = true; _bridgeAt = Vec3.Lerp(d.Bridges[0].Start, d.Bridges[0].End, 0.5f); }
            if (!_hasRelay) return; _relayPower = EntityRef.None;
            foreach (PowerNodeDef n in d.PowerNodes)
            {
                float r = Vec2.Distance(n.Position.XZ, _relayAt.XZ); if (n.Kind != PowerNodeKind.Consumer || r >= near) continue; near = r; _relayPower = n.Serves.IsNone ? new EntityRef(EntityKind.PowerNode, n.Id) : new EntityRef(n.Serves.Kind, n.Serves.Id); _relayFeeder = n.Feeder; _relayStructure = n.Serves.Kind == EntityKind.Structure ? n.Serves.Id : -1; _hasGenerator = n.Backup; _generatorAt = n.Position;
            }
            float reach = 60f; foreach (PropDef p in d.Props) { float r = Vec2.Distance(p.Pose.Position.XZ, _generatorAt.XZ); if (p.Model == "backup_generator" && r < reach) { reach = r; _generatorAt = p.Pose.Position; } }
            _generatorAt = Vec3.FromXZ(_generatorAt.XZ, _ctx.Terrain.Height(_generatorAt.X, _generatorAt.Z));
        }

        public void Tick(double time, float dt)
        {
            IEventLog log = _ctx.Events; for (int n = log.Count; _cursor < n; _cursor++) Listen(log[_cursor]);
            PlayerAction act = _ctx.Command.Action; if (act == PlayerAction.SubmitReport && _submitTick != _ctx.Tick) Submit(_ctx.Command.Report); else if (act == PlayerAction.AcknowledgeRadio) CheckIn(time);
            int phase = _ctx.Tick % 60; if (phase % 15 == 3) { Relay(time); Deliver(time); } if (phase % 30 == 9) Feel(); if (phase == 7) { _desk.Tick(time); Bulletins(time); } if (phase == 22) Sirens(time); if (phase == 37) Chatter(time);
            Offer(); Air(time);
        }

        // ---------------------------------------------------------------- the relay

        void Relay(double time)
        {
            if (!_hasRelay) return; _powered = _relayPower.IsNone || _ctx.Power.IsEnergized(_relayPower); Mast(); bool up = _powered && _mast; if (!up) _onlineAt = -1; else if (_onlineAt < 0) _onlineAt = time + 3.0; // the repeater takes a moment to come up
            bool on = up && time >= _onlineAt; if (on == _online) return; _online = on; IEventLog log = _ctx.Events; _relayEvent = 0;
            for (int i = log.Count - 1, k = 0; i >= 0 && k < 4000 && _relayEvent == 0; i--, k++)
            {
                SimEvent e = log[i]; bool ours = e.Subject.Kind == _relayPower.Kind && e.Subject.Id == _relayPower.Id;
                if (on ? ours && (e.Type == SimEventType.BackupPowerStarted || e.Type == SimEventType.ConsumerPowerRestored) : ours && e.Type == SimEventType.ConsumerLostPower || !_mast && e.Subject.Kind == EntityKind.StructureComponent && e.Subject.Id == _relayStructure && (e.Type == SimEventType.SectionCollapsed || e.Type == SimEventType.ComponentDetached)) _relayEvent = e.Id;
            }
            if (on) { Say("net.back", 2, _delay.Range(2f, 5f), 60, _relayEvent, 30); _offAt = -1; }
            else { _offAt = time; Say("chaser.dead", 1, _delay.Range(16f, 30f), 60, _relayEvent, 400); }
        }

        /// <summary>The antenna is at the top of a guyed mast. Whether it still stands is read from the building, whose parts know what the wind did to them.</summary>
        void Mast()
        {
            if (_relayStructure < 0) return; StructureInstance s = _ctx.Structures.Get(_relayStructure); if (s?.Components == null || s.Version == _mastVersion) return; _mastVersion = s.Version; ComponentDef[] def = s.Archetype?.Components; if (def == null) return; int antennas = 0, left = 0, mast = 0, standing = 0; float top = 0f;
            for (int i = 0; i < def.Length && i < s.Components.Length; i++)
            {
                bool up = s.Components[i].Status <= ComponentStatus.Loosened; if (def[i].Kind == ComponentKind.Antenna) { antennas++; if (up) left++; } else if (def[i].Kind == ComponentKind.Mast) { mast++; if (up) { standing++; top = MathF.Max(top, def[i].Local.Position.Y + def[i].HalfExtents.Y); } }
            }
            _mast = antennas > 0 ? left > 0 && (mast == 0 || standing > 0) : mast == 0 || standing == mast; if (top > 6f) _mastHeight = top;
        }

        /// <summary>
        /// Signal between the relay and an antenna at a position. Radio at these frequencies runs along the ground: beyond half a kilometre the loss follows 40 log d less the gain of both antenna
        /// heights (plane-earth model), hills in the way add knife-edge loss, and what is left above the receiver's floor is mapped to 0..1. Without the relay only the town itself hears you.
        /// </summary>
        public float RelaySignal(in Vec3 position)
        {
            if (!_hasRelay) return 1f; if (!position.IsFinite) return 0f; float direct = _hasTown ? MathX.Saturate((190f - Vec2.Distance(position.XZ, _townAt.XZ)) / 50f) : 0f; if (!_online) return direct;
            float ground = _ctx.Terrain.Height(position.X, position.Z), h = MathF.Max(1f, position.Y - ground), d = MathF.Max(20f, Vec2.Distance(position.XZ, _relayAt.XZ)), db = 20f * MathF.Log10(d) + 16.3f, plane = 40f * MathF.Log10(d) - 20f * MathF.Log10(h * _mastHeight); if (plane > db) db = plane; // 155 MHz
            db += Obstruction(position.XZ, ground + h, d); PlayerState p = _ctx.Player.State; if (p.Mode == PlayerMode.OnFoot && Vec2.Distance(position.XZ, p.Position.XZ) < 3f) db += 6f; // a set on a belt, next to a body
            else if (p.Vehicle >= 0) { VehicleState v = _ctx.Vehicles.Get(p.Vehicle); if (v != null && Vec2.Distance(position.XZ, v.Body.Position.XZ) < 5f) db += v.PartMissing[(int)VehiclePart.Antenna] ? 14f : 6f * v.PartDamage[(int)VehiclePart.Antenna]; }
            const float floor = 150f; return MathF.Max(direct, MathX.Saturate((floor - db) / 60f)); // 5 W against a receiver at -113 dBm
        }
        float Obstruction(Vec2 from, float height, float d)
        {
            float top = _relayAt.Y + _mastHeight, worst = -1f; for (int i = 1; i < 8; i++)
            {
                float t = i / 8f; Vec2 q = Vec2.Lerp(from, _relayAt.XZ, t); float over = _ctx.Terrain.Height(q.X, q.Y) - MathX.Lerp(height, top, t), nu = over * MathF.Sqrt(2f / (1.935f * d * t * (1f - t))); if (nu > worst) worst = nu;
            }
            return worst > -0.78f ? 6.9f + 20f * MathF.Log10(MathF.Sqrt(MathX.Sq(worst - 0.1f) + 1f) + worst - 0.1f) : 0f; // ITU single knife edge
        }

        /// <summary>The generator is started by the power system when somebody on foot presses the button beside it. This only tells the player that the button does something.</summary>
        void Offer()
        {
            if (!RelayNeedsHand) { _generator.Hide(_ctx); return; } PlayerState p = _ctx.Player.State; if (p.Mode == PlayerMode.OnFoot && Vec2.Distance(p.Position.XZ, _generatorAt.XZ) < 3.6f) _generator.Show(_ctx, "Start the generator", _relayPower); else _generator.Hide(_ctx);
        }

        // ---------------------------------------------------------------- speaking

        public void Broadcast(RadioChannel channel, string speaker, string text, int priority, int sourceEvent, string voiceKey = null)
        {
            if (string.IsNullOrEmpty(text)) text = RadioScript.Text(voiceKey); if (string.IsNullOrEmpty(text)) return; for (int i = 0; i < _queue.Count; i++) if (_queue[i].Text == text) return;
            if (_messages.Count > 0 && _messages[_messages.Count - 1].Text == text && _ctx.Time - _messages[_messages.Count - 1].Time < 20.0) return;
            Enqueue(new Pending { Channel = channel, Speaker = speaker, Text = text, Key = voiceKey, Priority = priority, Source = sourceEvent, Due = _ctx.Time, Until = _ctx.Time + (priority >= 2 ? 90 : 30) });
        }

        /// <summary>Has somebody say one of the lines of a group after a delay. False when the group was used less than cooldown seconds ago or has nothing left.</summary>
        internal bool Say(string group, int priority, double delay, double life, int cause, double cooldown, bool once = false)
        {
            double now = _ctx.Time; string key = _lines.Pick(group, now, cooldown, once); if (key == null) return false; RadioScript.TryGet(key, out RadioScript.Line l);
            Enqueue(new Pending { Channel = RadioScript.Channel(l.Voice), Speaker = RadioScript.Speaker(l.Voice), Text = l.Text, Key = key, Priority = priority, Source = cause, Due = now + delay, Until = now + delay + life, Near = l.Voice == RadioScript.Voice.Crew }); return true;
        }
        void Enqueue(in Pending p) { if (_queue.Count >= 48) { int drop = -1; for (int i = 0; i < _queue.Count; i++) if (_queue[i].Priority < p.Priority && (drop < 0 || _queue[i].Priority < _queue[drop].Priority)) drop = i; if (drop < 0) return; _queue.RemoveAt(drop); } _queue.Add(p); }
        void Unsay(string group) { for (int i = _queue.Count - 1; i >= 0; i--) if (_queue[i].Key != null && _queue[i].Key.StartsWith(group, StringComparison.Ordinal)) _queue.RemoveAt(i); }

        /// <summary>Whether the player's radio would pick a channel up here and now.</summary>
        bool Audible(in Pending p)
        {
            if (p.Channel == RadioChannel.WeatherRadio || p.Channel == RadioChannel.ChaserNet) return true; if (p.Near && _hasBridge && Vec2.Distance(_ctx.Player.State.Position.XZ, _bridgeAt.XZ) < 2600f) return true; return RelaySignal(_ctx.Player.EyePosition) >= Readable;
        }

        /// <summary>Puts the most important waiting message on the air when the air is free. One voice at a time.</summary>
        void Air(double time)
        {
            if (_queue.Count == 0) return; int best = -1;
            for (int i = 0; i < _queue.Count; i++)
            {
                Pending p = _queue[i]; if (time < p.Due) continue; if (time > p.Until) { _queue.RemoveAt(i--); continue; }
                double free = p.Priority >= 2 ? _airFree - 1.2 : _airFree; if (time < free) continue; if (best < 0 || p.Priority > _queue[best].Priority || p.Priority == _queue[best].Priority && p.Due < _queue[best].Due) best = i;
            }
            if (best < 0) return; Pending m = _queue[best];
            if (!Audible(m)) { if (m.Priority >= 2) { m.Due = time + 2.0; _queue[best] = m; } else _queue.RemoveAt(best); return; }
            _queue.RemoveAt(best); float seconds = RadioScript.Seconds(m.Text); var msg = new RadioMessage { Id = _messages.Count + 1, Time = time, Channel = m.Channel, Speaker = m.Speaker, Text = m.Text, Priority = m.Priority, Tone = m.Bulletin, Duration = seconds, SourceEvent = m.Source, VoiceKey = m.Key }; _messages.Add(msg);
            _airFree = time + seconds + 1.8; _ctx.Events.Add(new SimEvent { Type = SimEventType.RadioBroadcast, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.RadioMessage, msg.Id), CauseId = m.Source, Position = _relayAt, Value0 = (float)m.Channel, Value1 = m.Priority, Note = m.Key });
        }

        void CheckIn(double time) { if (RelaySignal(_ctx.Player.EyePosition) >= Readable) Say("net.check", 1, _delay.Range(1.2f, 3f), 15, 0, 20); }
    }
}
