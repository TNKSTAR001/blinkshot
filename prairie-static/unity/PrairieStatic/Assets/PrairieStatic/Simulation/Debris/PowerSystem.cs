using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Landscape;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The county's distribution line from the transmission tie to each porch light. PowerLines moves the poles and wires, PowerGrid follows the
    /// current; both speak through the shared event log, so every dark window can be traced to what cut its wire.
    /// Spans, nodes and feeders are addressed by their definition ids; the lists are in definition order.
    /// </summary>
    public sealed class PowerSystem : IPower
    {
        const float ReachForStarter = 4f; // m, from someone on foot to a generator that is started by hand

        SimContext _ctx; PowerNodeState[] _nodes = Array.Empty<PowerNodeState>(); PowerSpanState[] _spans = Array.Empty<PowerSpanState>(); FeederState[] _feeders = Array.Empty<FeederState>();
        PowerLines _lines; PowerGrid _grid; readonly WindAttribution _blame = new WindAttribution(); readonly ImpactInbox _inbox = new ImpactInbox();

        public string Name => "Power";
        public IReadOnlyList<PowerNodeState> Nodes => _nodes;
        public IReadOnlyList<PowerSpanState> Spans => _spans;
        public IReadOnlyList<FeederState> Feeders => _feeders;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _nodes = new PowerNodeState[ctx.District?.PowerNodes?.Length ?? 0]; _spans = new PowerSpanState[ctx.District?.PowerSpans?.Length ?? 0]; _feeders = new FeederState[ctx.District?.Feeders?.Length ?? 0];
            _blame.Reset(); _lines = new PowerLines(ctx, _blame, _nodes, _spans); _grid = new PowerGrid(ctx, _lines, _nodes, _spans, _feeders); _lines.Connect(_grid);
        }

        public void Tick(double time, float dt)
        {
            if (_lines == null) return;
            _blame.Scan(_ctx.Events);
            int reports = _inbox.Open(_ctx.Collision); for (int i = 0; i < reports; i++) if (_inbox.Take(i, EntityKind.Pole, out ImpactReport r)) _lines.TakeImpact(r); _inbox.Close();
            _lines.Tick(_ctx.Tick, dt); _grid.Tick(time, dt);
            PlayerState player = _ctx.Player?.State; if (_ctx.Command.Action != PlayerAction.Interact || player == null || player.Mode != PlayerMode.OnFoot) return;
            int node = _grid.StarterNear(player.Position.XZ, ReachForStarter); if (node >= 0) _grid.StartBackup(node, new EntityRef(EntityKind.Player, 0));
        }

        /// <summary>
        /// Whether something has supply it can count on: false from the first flicker until the line has held for a second, true on a running
        /// generator and for anything that was never wired to this grid. Accepts structures, tower cameras, radar sites, nodes, spans and feeders.
        /// </summary>
        public bool IsEnergized(EntityRef consumer) => _grid == null || _grid.IsEnergized(consumer);
        public void HitSpan(int span, float energy, in Vec3 point, EntityRef source, int causeEvent) { if (_lines != null && _lines.TrySpan(span, out int s)) _lines.Touch(s, energy, point, source, causeEvent); }
        public void DamagePole(int node, float momentRatio, float heading, EntityRef source, CauseKind cause, int causeEvent) { if (_lines != null && _lines.TryNode(node, out int n)) _lines.Strike(n, momentRatio, heading, source, cause, causeEvent); }
        public Vec3 WirePoint(int span, float t, int wire) => _lines != null && _lines.TrySpan(span, out int s) ? _lines.WirePoint(s, t, wire) : Vec3.Zero;
        public void RequestRepair(int feeder, double completeAt) => _grid?.RequestRepair(feeder, completeAt);

        /// <summary>Starts a generator by hand. False when there is none, it is running, dry or broken, or the mains are on.</summary>
        public bool StartBackup(int node, EntityRef by) => _lines != null && _lines.TryNode(node, out int n) && _grid.StartBackup(n, by);
        /// <summary>Id of a generator within arm's reach that someone could start now, or 0. For the context button.</summary>
        public int StartableNear(Vec2 position) { int n = _grid?.StarterNear(position, ReachForStarter) ?? -1; return n < 0 ? 0 : _lines.NodeDefs[n].Id; }
        /// <summary>0..1 share of a feeder's damage already put right by crews.</summary>
        public float RestorationProgress(int feeder) => _grid?.Progress(feeder) ?? 1f;
        /// <summary>Height above the ground at which a pole breaks when it breaks, m, so views can cut the mesh there.</summary>
        public static float BreakHeight(PowerNodeDef pole) => PowerLines.BreakHeight(pole);
        /// <summary>Wire seats on a pole, m: half width of the crossarm, and heights from the pole top of outer phases, middle phase, neutral, neutral of a two-wire tap and service drop.</summary>
        public const float ArmHalf = PowerLines.ArmHalf, ArmHeight = PowerLines.ArmHeight, PinHeight = PowerLines.PinHeight, NeutralHeight = PowerLines.NeutralHeight, TapNeutralHeight = PowerLines.TapNeutralHeight, ServiceHeight = PowerLines.ServiceHeight;
        /// <summary>Index to pass to WirePoint for the neutral of a three-phase line, which comes on top of the span's Wires.</summary>
        public const int NeutralWire = 3;

        public void Save(SaveNode node) { if (_lines == null) return; _lines.Save(node); _grid.Save(node); _inbox.Save(node, "seen"); }
        public void Load(SaveNode node) { if (_lines == null) return; _blame.Reset(); _lines.Load(node); _grid.Load(node); _inbox.Load(node, "seen"); }
    }
}
