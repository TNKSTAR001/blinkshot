using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// All conductors. A sound span hangs between the insulators of its poles the way the simulation says it hangs (WirePoint): swinging, slapping, taut on one side of a
    /// leaning pole and slack on the other. A broken one, or one that has come down with its pole, becomes a chain of points that falls, whips and curls on the ground (WireRope).
    /// </summary>
    internal sealed class WireField
    {
        enum Mode : byte { Hidden, Curve, Lying, Broken }
        struct Wire { public int Span, Index, Line, LineB, RowA, RowB; public float Radius, Tint, Depth; public Mode Mode; public WireRope RopeA, RopeB; public Vector3 Hang0, Hang1, Shown, Offset; }
        /// <summary>When a span was last read and how many ticks lie between two readings.</summary>
        struct Reading { public int Tick, Every, Lively; public bool Still; }
        const float Near = 420f; const int Far = 6;

        readonly PowerNet _net; readonly WireBatch _lines; readonly Wire[] _wires; readonly Reading[] _read; readonly List<int> _live = new List<int>(64); int _turn, _tick;
        readonly Stack<int> _spareLines = new Stack<int>(), _spareRows = new Stack<int>(); public int RopeRows { get; } public int Awake { get; private set; }
        /// <summary>From where near and far are told apart; set by the view.</summary>
        public Vector3 Eye;

        public WireField(PowerNet net, WireBatch lines, int ropeRows)
        {
            _net = net; _lines = lines; RopeRows = ropeRows; _wires = new Wire[net.WireCount]; _read = new Reading[net.Spans.Length];
            for (int s = 0; s < net.Spans.Length; s++) for (int w = 0; w < net.WiresOf(s); w++)
            {
                bool service = net.Spans[s].Service; var wire = new Wire { Span = s, Index = w, RowA = -1, RowB = -1, LineB = -1, Radius = service ? 0.0105f : w >= net.Live(s) ? 0.0050f : 0.0060f, Tint = service ? WireBatch.Black : WireBatch.Aluminium, Mode = Mode.Hidden };
                wire.Line = net.Indoors(s) || net.From(s) < 0 || net.To(s) < 0 ? -1 : lines.Add(service ? 12 : 18); _wires[net.First(s) + w] = wire;
            }
            // Second halves of broken wires; set aside once for all of them.
            for (int i = 0; i < RopeRows; i++) { int r = lines.AddRow(), l = lines.Add(WireBatch.Nodes - 1); if (r >= 0) _spareRows.Push(r); if (l >= 0) _spareLines.Push(l); }
        }
        public int Count => _wires.Length;
        public bool HasRope(int i) => _wires[i].RopeA != null || _wires[i].RopeB != null;

        /// <summary>First look at the state, on a new chase or a loaded one. Settle then lets every fallen wire come to rest.</summary>
        public void Start()
        {
            for (int s = 0; s < _read.Length; s++) { _read[s] = new Reading { Every = 1 }; for (int w = 0; w < _net.WiresOf(s); w++) { ref Wire x = ref _wires[_net.First(s) + w]; if (x.Line < 0) continue; Seat(ref x); x.Hang0 = x.Hang1 = x.Shown = Hang(ref x, true); } }
            for (int i = 0; i < _wires.Length; i++) if (_wires[i].Line >= 0) Decide(i, false);
        }
        public void Settle(int i) { ref Wire w = ref _wires[i]; w.RopeA?.Settle(); w.RopeB?.Settle(); ShowRopes(ref w); }

        // ---- reading the simulation

        int Channel(in Wire w) => w.Index < _net.Live(w.Span) ? w.Index : PowerSystem.NeutralWire;
        Vector3 Point(in Wire w, float t) => Conv.V(_net.Sim.Power.WirePoint(_net.Spans[w.Span].Id, t, Channel(w)));
        /// <summary>Middle of the chord in the simulation, which hangs its wires a hand's breadth from where the insulators hold them.</summary>
        void Seat(ref Wire w) { if (_net.Sim.Power != null) w.Offset = (Point(w, 0f) + Point(w, 1f)) * 0.5f; }
        Vector3 Hang(ref Wire w, bool at)
        {
            float rest = _net.RestSag(w.Span, w.Index); if (_net.Sim.Power == null) return new Vector3(0f, -rest, 0f); Vector3 h = Point(w, 0.5f) - w.Offset; float m = h.magnitude; if (!(m > 0.005f) || m > 12f * rest + 6f) return new Vector3(0f, -rest, 0f);
            // Tension is worked out ten times a second; the depth is eased so that this never shows, the swing is not.
            w.Depth = at || w.Depth <= 0f ? m : Mathf.Lerp(w.Depth, m, 0.25f); return h * (w.Depth / m);
        }

        /// <summary>Once per simulation tick, after PowerNet.Tick.</summary>
        public void Tick(bool[] moving)
        {
            _tick++;
            for (int s = 0; s < _read.Length; s++)
            {
                int a = _net.From(s), b = _net.To(s), first = _net.First(s), n = _net.WiresOf(s); if (a < 0 || b < 0 || _wires[first].Line < 0) continue; bool shifted = moving[a] || moving[b];
                if (shifted || (_tick + s) % 20 == 0) for (int w = 0; w < n; w++) Decide(first + w, true);
                Vector3 mid = Conv.V((_net.Nodes[a].Position + _net.Nodes[b].Position) * 0.5f); float dx = mid.x - Eye.x, dz = mid.z - Eye.z; ref Reading r = ref _read[s]; bool near = dx * dx + dz * dz < Near * Near && (r.Lively > 0 || !r.Still || shifted); int every = near ? 1 : Far;
                if (!shifted && (_tick + s) % every != 0) continue; PowerSpanState state = _net.StateOfSpan(s); if (!state.Intact) { r.Still = true; continue; } float change = 0f;
                for (int w = 0; w < n; w++) { ref Wire x = ref _wires[first + w]; if (x.Mode != Mode.Curve) continue; if (shifted) Seat(ref x); Vector3 h = Hang(ref x, false); change = Mathf.Max(change, (h - x.Hang1).sqrMagnitude); x.Hang0 = r.Every > 1 && every == 1 ? x.Shown : x.Hang1; x.Hang1 = h; }
                r.Tick = _tick; r.Every = every; r.Lively = change > 1e-6f ? 90 : Mathf.Max(0, r.Lively - every); r.Still = r.Lively == 0;
            }
        }

        // ---- from hanging to lying

        void Decide(int i, bool live)
        {
            ref Wire w = ref _wires[i]; if (w.Line < 0) return; PowerSpanState s = _net.StateOfSpan(w.Span); int a = _net.From(w.Span), b = _net.To(w.Span); Mode want = !s.Intact ? Mode.Broken : w.Mode == Mode.Lying && (Fallen(a) || Fallen(b)) || Low(w, a, b) ? Mode.Lying : Mode.Curve;
            // The neutral hangs slacker than the phases and is stronger for it. Now and then it outlives them.
            if (want == Mode.Broken && w.Index >= _net.Live(w.Span) && SimRandom.Value01((uint)_net.Spans[w.Span].Id, 5150u) < 0.4f) want = Fallen(a) || Fallen(b) ? Mode.Lying : Mode.Curve;
            if (want == w.Mode || w.Mode == Mode.Broken && !s.Intact) return; Vector3 pa = _net.World(w.Span, w.Index, 0), pb = _net.World(w.Span, w.Index, 1); uint seed = (uint)(_net.Spans[w.Span].Id * 64 + w.Index);
            if (want == Mode.Curve) { Free(i); w.Mode = want; Seat(ref w); w.Hang0 = w.Hang1 = w.Shown = Hang(ref w, true); _lines.Set(w.Line, pa, w.Radius, pb, w.Radius, w.Shown, w.Tint, 0.85f); return; }
            Vector3 hang = w.Shown; float c = Vector3.Distance(pa, pb), length = Mathf.Max(c + 8f * hang.sqrMagnitude / (3f * Mathf.Max(1f, c)), live ? 0.2f : _net.Length(w.Span, w.Index)); ITerrain g = _net.Sim.Terrain; if (w.Mode == Mode.Lying) length = w.RopeA != null ? w.RopeA.Length : length;
            if (want == Mode.Lying)
            {
                if (w.RowA < 0 && _spareRows.Count > 0) w.RowA = _spareRows.Pop(); w.Mode = want; if (w.RowA < 0) { _lines.Hide(w.Line); return; }
                w.RopeA = new WireRope(); w.RopeA.Lay(pa, pb, hang, 0f, 1f, length, true, true, w.Radius, seed, g, false); Attach(i); return;
            }
            float t = BreakAt(s, pa, pb, seed); if (w.LineB < 0 && _spareLines.Count > 0) w.LineB = _spareLines.Pop(); if (w.RowA < 0 && _spareRows.Count > 0) w.RowA = _spareRows.Pop(); if (w.RowB < 0 && _spareRows.Count > 0) w.RowB = _spareRows.Pop(); w.Mode = want;
            if (w.RowA < 0 || w.RowB < 0 || w.LineB < 0) { _lines.Hide(w.Line); return; }
            w.RopeA = new WireRope(); w.RopeB = new WireRope(); w.RopeA.Lay(pa, pb, hang, 0f, t, Mathf.Max(0.5f, length * t), true, false, w.Radius, seed, g, live); w.RopeB.Lay(pa, pb, hang, t, 1f, Mathf.Max(0.5f, length * (1f - t)), false, true, w.Radius, seed + 32u, g, live); Attach(i);
        }
        bool Fallen(int node) => _net.State(node).Status >= PoleStatus.Snapped;
        /// <summary>A wire that would reach into the ground can no longer be a clean curve.</summary>
        bool Low(in Wire w, int a, int b)
        {
            if (w.Mode == Mode.Lying || !Fallen(a) && !Fallen(b)) return false; ITerrain g = _net.Sim.Terrain; if (g == null) return false; Vector3 pa = _net.World(w.Span, w.Index, 0), pb = _net.World(w.Span, w.Index, 1);
            for (int k = 0; k <= 8; k++) { float t = k / 8f; Vector3 p = Vector3.Lerp(pa, pb, t) + w.Hang1 * (4f * t * (1f - t)); if (p.y < g.Height(p.x, p.z) + 0.25f) return true; } return false;
        }
        void Attach(int i)
        {
            ref Wire w = ref _wires[i]; _lines.Follow(w.Line, w.RowA, w.Radius, w.Tint, 0.85f); if (w.LineB >= 0) _lines.Follow(w.LineB, w.RowB, w.Radius, w.Tint, 0.85f); ShowRopes(ref w); if (!_live.Contains(i)) _live.Add(i);
        }
        void Free(int i)
        {
            ref Wire w = ref _wires[i]; if (w.RowA >= 0) _spareRows.Push(w.RowA); if (w.RowB >= 0) _spareRows.Push(w.RowB); if (w.LineB >= 0) { _lines.Hide(w.LineB); _spareLines.Push(w.LineB); } w.RowA = w.RowB = w.LineB = -1; w.RopeA = w.RopeB = null; _live.Remove(i);
        }
        /// <summary>Where along the span the wires parted. Each goes at its own weak spot near the blow, so the ends do not match.</summary>
        static float BreakAt(in PowerSpanState s, Vector3 a, Vector3 b, uint seed)
        {
            float t; Vector3 p = Conv.V(s.BreakPoint), d = b - a; if (p != Vector3.zero) t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(1f, d.sqrMagnitude)); else t = 0.15f + 0.7f * SimRandom.Value01(seed / 64u, 9u); return Mathf.Clamp(t + 0.10f * (SimRandom.Value01(seed, 21u) - 0.5f), 0.02f, 0.98f);
        }

        // ---- every frame

        /// <summary>After the poles have been placed. moved marks poles that are not where they were in the last frame.</summary>
        public void Frame(float alpha, float dt, bool[] moved)
        {
            for (int s = 0; s < _read.Length; s++)
            {
                int a = _net.From(s), b = _net.To(s), first = _net.First(s); if (a < 0 || b < 0 || _wires[first].Line < 0) continue; Reading r = _read[s]; bool shifted = moved[a] || moved[b]; if (r.Still && !shifted && _tick - r.Tick > r.Every + 1) continue; float k = Mathf.Clamp01((_tick - r.Tick + alpha) / Mathf.Max(1, r.Every));
                for (int i = 0; i < _net.WiresOf(s); i++)
                {
                    ref Wire w = ref _wires[first + i];
                    if (w.Mode == Mode.Curve) { Vector3 hang = Vector3.LerpUnclamped(w.Hang0, w.Hang1, k); if (!shifted && w.Shown == hang) continue; w.Shown = hang; if (shifted) _lines.Ends(w.Line, _net.World(s, i, 0), _net.World(s, i, 1)); _lines.Hang(w.Line, hang); }
                    else if (shifted && w.Mode != Mode.Hidden) { Vector3 pa = _net.World(s, i, 0), pb = _net.World(s, i, 1); w.RopeA?.Pull(pa, pb); w.RopeB?.Pull(pa, pb); }
                }
            }
            Awake = 0; if (dt <= 0f || _live.Count == 0) return;
            // Falling wires take turns when a whole line comes down at once.
            int most = 24, n = _live.Count, k0 = _turn % n; for (int j = 0; j < n && most > 0; j++)
            {
                int i = _live[(k0 + j) % n]; ref Wire w = ref _wires[i]; bool a = w.RopeA != null && !w.RopeA.Asleep, b = w.RopeB != null && !w.RopeB.Asleep; if (!a && !b) continue; Vector3 at = _net.World(w.Span, w.Index, 0), wind = _net.Sim.Weather != null ? Conv.V(_net.Sim.Weather.SampleWind(Conv.S(at), 5f, _net.Sim.Time)) : Vector3.zero;
                bool any = false; if (a) { any |= w.RopeA.Run(dt, wind, 4); most--; Awake++; } if (b) { any |= w.RopeB.Run(dt, wind, 4); most--; Awake++; } if (any) ShowRopes(ref w); if (most <= 0) _turn = (k0 + j + 1) % n;
            }
        }
        void ShowRopes(ref Wire w) { if (w.RopeA != null && w.RowA >= 0) w.RopeA.Show(_lines, w.RowA); if (w.RopeB != null && w.RowB >= 0) w.RopeB.Show(_lines, w.RowB); }

        /// <summary>Where a wire is drawn at t, for the tests and for whoever has to put an arc on it.</summary>
        public Vector3 PointOf(int span, int wire, float t)
        {
            ref Wire w = ref _wires[_net.First(span) + wire]; if (w.Mode == Mode.Lying && w.RopeA != null) return w.RopeA[Mathf.RoundToInt(t * (WireRope.N - 1))];
            if (w.Mode == Mode.Broken && w.RopeA != null) return t < 0.5f ? w.RopeA[Mathf.RoundToInt(t * 2f * (WireRope.N - 1))] : w.RopeB[Mathf.RoundToInt((t * 2f - 1f) * (WireRope.N - 1))];
            return Vector3.Lerp(_net.World(span, wire, 0), _net.World(span, wire, 1), t) + w.Shown * (4f * t * (1f - t));
        }
        /// <summary>The two loose ends of a broken wire.</summary>
        public bool Ends(int span, int wire, out Vector3 a, out Vector3 b) { ref Wire w = ref _wires[_net.First(span) + wire]; a = b = Vector3.zero; if (w.Mode != Mode.Broken || w.RopeA == null) return false; a = w.RopeA[WireRope.N - 1]; b = w.RopeB[0]; return true; }
        public float LongestStretch { get { float m = 0f; foreach (Wire w in _wires) { if (w.RopeA != null) m = Mathf.Max(m, w.RopeA.Stretch); if (w.RopeB != null) m = Mathf.Max(m, w.RopeB.Stretch); } return m; } }
    }
}
