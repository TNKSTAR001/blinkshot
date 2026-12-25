using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Lamps on poles, props and high steel. Each hangs on a node of the grid and is lit while that node has supply, so a recloser that tries twice makes a whole
    /// road of them blink and go. Near ones light the ground through the light field, the rest are points of light.
    /// </summary>
    internal sealed class PowerLamps
    {
        public enum Kind : byte { Yard, Street, Flood, Beacon }
        struct Lamp { public Kind Kind; public int Node, Pole, Prop; public EntityRef Consumer; public Vector3 At, Direction; public float Level, Phase; }
        struct Reflector { public Vector3 At, Facing; public Color Color; public int Prop; }
        readonly PowerNet _net; readonly List<Lamp> _lamps = new List<Lamp>(); readonly List<Reflector> _reflectors = new List<Reflector>();
        public int Count => _lamps.Count; public int Lit { get; private set; }
        /// <summary>Set by the prop field: true once a prop has left its place.</summary>
        public System.Func<int, bool> Gone;
        // Light on a card one metre away, in scene units: a yard light puts about an eighth of the evening's light on the ground eight metres below.
        static readonly Color Warm = new Color(9.5f, 7.0f, 4.1f), Cool = new Color(8.6f, 9.0f, 8.2f), Sodium = new Color(9.0f, 5.1f, 1.7f), Flood = new Color(62f, 60f, 52f), Red = new Color(2.6f, 0.09f, 0.03f);

        public PowerLamps(PowerNet net) { _net = net; }

        /// <summary>pole: index of the pole that carries it (position and direction are then in its frame), or -1. prop: id of the prop that carries it, or 0.</summary>
        public void Add(Kind kind, int node, Vector3 at, Vector3 direction, int pole = -1, int prop = 0, EntityRef consumer = default)
        {
            _lamps.Add(new Lamp { Kind = kind, Node = node, Pole = pole, Prop = prop, Consumer = consumer, At = at, Direction = direction.normalized, Phase = SimRandom.Value01((uint)_lamps.Count, 606u) });
        }
        public void Reflect(Vector3 at, Vector3 facing, Color color, int prop) => _reflectors.Add(new Reflector { At = at, Facing = facing.normalized, Color = color, Prop = prop });

        /// <summary>Supply for something that has no node of its own: the nearest customer, or failing that the nearest pole.</summary>
        public int Nearest(Vector3 at, float reach)
        {
            int best = -1; float least = reach * reach; for (int i = 0; i < _net.Nodes.Length; i++) { PowerNodeDef n = _net.Nodes[i]; Vector3 d = Conv.V(n.Position) - at; d.y = 0f; float q = d.sqrMagnitude * (n.Kind == PowerNodeKind.Consumer ? 1f : 4f); if (q < least) { least = q; best = i; } } return best;
        }
        bool Supplied(in Lamp l)
        {
            if (l.Consumer.Kind == EntityKind.Structure) { var s = _net.Sim.Structures; if (s != null && _net.Sim.Power != null) return _net.Sim.Power.IsEnergized(l.Consumer); }
            if (l.Node < 0) return true; var nodes = _net.Sim.Power?.Nodes; if (nodes == null || l.Node >= nodes.Count) return true; PowerNodeState n = nodes[l.Node]; return n.Energized || n.OnBackup;
        }
        static Color Tone(in Lamp l) => l.Kind == Kind.Flood ? Flood : l.Kind == Kind.Beacon ? Red : l.Kind == Kind.Street ? Sodium : l.Phase < 0.55f ? Warm : Cool;

        public void Frame(GameContext g, in FrameInfo f, in PropView view, PowerGlow glow)
        {
            Lit = 0; float thick = 0f; if (_net.Sim.Weather != null) { AtmosphereSample a = _net.Sim.Weather.SampleAtmosphere(Conv.S(view.Eye), 2f, _net.Sim.Time); thick = Mathf.Max(a.RainRate, a.Dust * 100f); }
            for (int i = 0; i < _lamps.Count; i++)
            {
                Lamp l = _lamps[i]; bool on = Supplied(l) && (l.Prop == 0 || Gone == null || !Gone(l.Prop)); Vector3 at = l.At, dir = l.Direction;
                if (l.Pole >= 0) { PolePose p = _net.Pose(l.Pole); if (_net.State(l.Pole).Status >= PoleStatus.Snapped) on = false; at = p.Point(at); dir = p.Turn * (p.Upright * dir); }
                l.Level = Mathf.MoveTowards(l.Level, on ? 1f : 0f, f.RealDt * (on ? 14f : 7f)); _lamps[i] = l; if (l.Level < 0.004f) continue; Lit++;
                float level = l.Level * l.Level; if (l.Kind == Kind.Beacon) { double beat = f.Time * 0.5 + l.Phase; level *= 0.06f + 0.94f * Mathf.Clamp01(Mathf.Sin((float)(beat - System.Math.Floor(beat)) * 6.2832f) * 3f); }
                Vector3 d = at - view.Eye; float dist = d.magnitude; if (dist > 9000f) continue; Color c = Tone(l) * level; float r = l.Kind == Kind.Flood ? 0.22f : l.Kind == Kind.Beacon ? 0.11f : 0.115f;
                if (view.Sees(at, 6f)) { glow.Lamp(at, dir, c * (1f / (r * r) * 0.8f), r, l.Kind == Kind.Beacon ? 1f : l.Kind == Kind.Flood ? 0.05f : 0.22f); if (l.Kind != Kind.Beacon && dist < 170f && thick > 1.5f) glow.Beam(at + dir * 0.1f, dir, c, l.Kind == Kind.Flood ? 26f : 9f, l.Kind == Kind.Flood ? 0.75f : 1.15f); }
                if (l.Kind == Kind.Beacon) continue; float range = l.Kind == Kind.Flood ? 70f : 24f; if (dist < range * 5f) g.Lights.Submit(LocalLight.Spot(at, dir, c, range, l.Kind == Kind.Flood ? 24f : 42f, l.Kind == Kind.Flood ? 44f : 78f));
            }
            for (int i = 0; i < _reflectors.Count; i++)
            {
                Reflector r = _reflectors[i]; float q = (r.At - view.Eye).sqrMagnitude; if (q > 200f * 200f || q < 1f || !view.Sees(r.At, 0.5f) || Gone != null && r.Prop != 0 && Gone(r.Prop)) continue; glow.Reflector(r.At, r.Facing, r.Color, 0.045f);
            }
        }
    }
}
