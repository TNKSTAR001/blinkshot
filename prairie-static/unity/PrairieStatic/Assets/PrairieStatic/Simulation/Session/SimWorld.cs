using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Supplies the command for the next tick: a person's hands, the scripted driver or a recorded tape.</summary>
    public delegate void CommandFeed(SimContext world, out PlayerCommand command);

    /// <summary>Lets a host time the systems. The simulation itself never looks at a clock.</summary>
    public interface ITickMeter { void Begin(int system); void End(int system); }

    /// <summary>
    /// One session: builds the context, owns the order in which systems tick, turns real time into fixed ticks, and saves and loads everything at once.
    /// Not thread-safe, but tied to no thread either: a host may hand it from one thread to another between calls.
    /// </summary>
    public sealed class SimWorld
    {
        public const string Format = "prairie-static.world";
        /// <summary>Most ticks one Advance will run. Below 7.5 frames per second the world slows down; catching up would make the next frame later still.</summary>
        public const int MostTicksPerAdvance = 8;

        static readonly string[] Names = { "weather", "vortices", "ground", "crops", "vehicles", "player", "structures", "debris", "power", "lightning", "fire", "radar", "instruments", "photos", "comms", "residents", "roads", "mission", "recorder" };
        /// <summary>Names of the systems in the order they tick; also their keys in a save.</summary>
        public static IReadOnlyList<string> SystemNames => Names;

        readonly SimContext _ctx; readonly ISimSystem[] _systems; readonly ISimSystem _collision; readonly EventLog _log = new EventLog(); readonly EventLogCodec _logCodec = new EventLogCodec();
        double _owed;

        public SimContext Context => _ctx;
        /// <summary>
        /// Names this one evening. The career pays each name once, so a retry needs a new one and a reloaded save keeps its own. The host passes something unique; without it the name follows
        /// from scenario, seed and options, which makes two runs of the same evening the same evening.
        /// </summary>
        public string ChaseId { get; }
        public ITickMeter Meter;
        /// <summary>Advance does nothing while set. Step still works, for tests and frame-by-frame review.</summary>
        public bool Paused;
        /// <summary>Where the moment on screen lies between the last two ticks, 0..1.</summary>
        public float Alpha { get; private set; }
        /// <summary>Used by Advance when no feed is given. An action in it is carried out once.</summary>
        public PlayerCommand Held;

        public SimWorld(SystemRegistry registry, ScenarioDef scenario, string chaseId = null)
        {
            if (registry == null) throw new ArgumentNullException(nameof(registry)); if (scenario == null) throw new ArgumentNullException(nameof(scenario));
            _ctx = new SimContext { Scenario = ScenarioCodec.Copy(scenario), Events = _log }; ChaseId = string.IsNullOrEmpty(chaseId) ? PlainId(_ctx.Scenario) : chaseId; registry.Fill(_ctx); SimContext c = _ctx;
            _systems = new ISimSystem[] { c.Weather, c.Vortices, c.Ground, c.Crops, c.Vehicles, c.Player, c.Structures, c.Debris, c.Power, c.Lightning, c.Fire, c.Radar, c.Instruments, c.Photos, c.Comms, c.Residents, c.Roads, c.Mission, c.Recorder };
            // Collision has no slot of its own in the tick order; an implementation that needs a tick to age its impact list gets it first.
            _collision = c.Collision as ISimSystem; _collision?.Init(c); foreach (ISimSystem s in _systems) s.Init(c); Stamp();
        }

        static string PlainId(ScenarioDef d)
        {
            ScenarioOptions o = d.Options; uint h = SimRandom.Combine((uint)(o.VehicleDamage ? 1 : 0) | (uint)(o.PlayerInjury ? 2 : 0) | (uint)(o.InfiniteFuel ? 4 : 0) | (uint)(o.Traffic ? 8 : 0), unchecked((uint)BitConverter.SingleToInt32Bits(o.EarningsMultiplier) ^ (uint)SimRandom.Hash64(o.TornadoProfile ?? "")));
            return FormattableString.Invariant($"{d.Id}/{d.Seed}/{h:x8}");
        }

        // ---------------------------------------------------------------- time

        /// <summary>Runs exactly one tick.</summary>
        public void Step(in PlayerCommand command)
        {
            _ctx.Tick++; _ctx.Time = _ctx.Tick / (double)SimConstants.TickRate; _log.CurrentTick = _ctx.Tick; _log.CurrentTime = _ctx.Time; _ctx.Command = CommandGuard.Clean(command); double t = _ctx.Time; const float dt = SimConstants.TickDt; _collision?.Tick(t, dt);
            if (Meter == null) for (int i = 0; i < _systems.Length; i++) _systems[i].Tick(t, dt);
            else for (int i = 0; i < _systems.Length; i++) { Meter.Begin(i); _systems[i].Tick(t, dt); Meter.End(i); }
            Stamp();
        }

        /// <summary>
        /// Moves the world on by a stretch of real time and returns Alpha. The same commands per tick give the same world at any frame rate, because frames only decide how many ticks are run at once.
        /// </summary>
        public float Advance(double realSeconds, CommandFeed feed = null)
        {
            if (Paused || !(realSeconds > 0)) return Alpha; _owed += Math.Min(realSeconds, 1.0) * SimConstants.TickRate;
            // The allowance keeps rounding from holding back a tick when frames and ticks run in step.
            int due = (int)Math.Floor(_owed + 1e-6); if (due > MostTicksPerAdvance) { _owed -= due - MostTicksPerAdvance; due = MostTicksPerAdvance; }
            for (int i = 0; i < due; i++) { if (feed != null) { feed(_ctx, out PlayerCommand c); Step(c); } else { Step(Held); Held.Action = PlayerAction.None; } }
            _owed = Math.Max(0, _owed - due); Alpha = (float)Math.Min(1.0, _owed); return Alpha;
        }

        void Stamp() { ChaseResult r = _ctx.Mission.Result; if (r != null && string.IsNullOrEmpty(r.Id)) r.Id = ChaseId; }

        // ---------------------------------------------------------------- saves

        /// <summary>Everything needed to go on from this tick. The tree shares nothing with the world, so another thread may write it while the world runs on.</summary>
        public SaveNode Save()
        {
            SaveNode n = SaveNode.NewObject(); n.Set("format", Format).Set("version", SimConstants.SaveVersion).Set("chase", ChaseId).Set("tick", _ctx.Tick); ScenarioCodec.Save(_ctx.Scenario, n.Object("scenario")); _logCodec.Save(_log, n.Object("events"));
            SaveNode systems = n.Object("systems"); for (int i = 0; i < _systems.Length; i++) _systems[i].Save(systems.Object(Names[i])); if (_collision != null) _collision.Save(systems.Object("collision")); return n;
        }

        /// <summary>
        /// Builds the world of a save. Throws FormatException for anything that is not a whole save of this or an earlier version, so the caller can fall back to the generation before it.
        /// The tree may be changed by migrations; do not use it again.
        /// </summary>
        public static SimWorld Load(SystemRegistry registry, SaveNode save)
        {
            if (save == null || save.Kind != SaveNodeKind.Object || save.GetString("format") != Format) throw new FormatException("This is not a saved chase"); SaveMigrations.Lift(save, SimConstants.SaveVersion, SaveMigrations.World);
            if (save["systems"].Kind != SaveNodeKind.Object) throw new FormatException("The save has no systems"); ScenarioDef scenario = ScenarioCodec.Load(save["scenario"]); int tick = save.GetInt("tick", -1); if (tick < 0) throw new FormatException("The save has no time");
            var w = new SimWorld(registry, scenario, save.GetString("chase"));
            try { w.Restore(save, tick); }
            // Damaged data shows up as whatever its reader trips over first. To the caller it is all one thing: this file is no good, take the one before it.
            catch (Exception e) when (!(e is FormatException) && !(e is OutOfMemoryException)) { throw new FormatException("The save is damaged: " + e.Message, e); }
            return w;
        }

        void Restore(SaveNode save, int tick)
        {
            // Whatever Init logged belongs to a fresh start and is in the saved log already.
            _log.Restore(_logCodec.Load(save["events"])); _ctx.Tick = _log.CurrentTick = tick; _ctx.Time = _log.CurrentTime = tick / (double)SimConstants.TickRate; SaveNode systems = save["systems"];
            if (_collision != null && systems.Has("collision")) _collision.Load(systems["collision"]); for (int i = 0; i < _systems.Length; i++) _systems[i].Load(systems[Names[i]]); Stamp();
        }

        /// <summary>Plays a tape into a fresh world: the same evening again, up to a tick. Used by the review, for highlights, and as the strictest test of determinism.</summary>
        public static SimWorld Replay(SystemRegistry registry, ScenarioDef scenario, IReadOnlyList<PlayerCommand> tape, int ticks, string chaseId = null)
        {
            var w = new SimWorld(registry, scenario, chaseId); int n = Math.Min(ticks, tape.Count); for (int i = 0; i < n; i++) w.Step(tape[i]); return w;
        }
    }
}
