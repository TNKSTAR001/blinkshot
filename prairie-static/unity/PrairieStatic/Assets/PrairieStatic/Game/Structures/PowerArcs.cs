using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Conductors that are shorting out: a ragged blue-white filament that is born again every half cycle, a glare that lights the road and the cloud base above it,
    /// and the scorched patch it leaves. Everything follows from ArcUntil and BreakPoint of the span; sparks, smoke and sound belong to others.
    /// </summary>
    internal sealed class PowerArcs
    {
        const int Most = 4;
        struct Patch { public Vector3 At, Normal; public float Radius, Dark; public int Span; }
        readonly PowerNet _net; readonly WireBatch _lines; readonly WireField _wires; readonly int[] _line = new int[Most * 2], _row = new int[Most * 2]; readonly Patch[] _patch = new Patch[48]; int _patches; readonly bool[] _marked; public int Burning { get; private set; }
        /// <summary>Light on a card one metre away at full strength, scene units.</summary>
        static readonly Color Light = new Color(26000f, 34000f, 46000f);

        public PowerArcs(PowerNet net, WireBatch lines, WireField wires) { _net = net; _lines = lines; _wires = wires; _marked = new bool[net.Spans.Length]; for (int i = 0; i < _line.Length; i++) { _line[i] = lines.Add(WireBatch.Nodes - 1); _row[i] = lines.AddRow(); } }

        /// <summary>Marks what earlier arcs burnt, for a loaded chase as for a running one.</summary>
        public void Tick()
        {
            for (int i = 0; i < _marked.Length; i++)
            {
                if (_marked[i]) continue; PowerSpanState s = _net.StateOfSpan(i); if (s.ArcUntil <= 0.0) continue; _marked[i] = true; if (_patches == _patch.Length) continue; uint id = (uint)_net.Spans[i].Id;
                Vector3 p = Place(i, s); ITerrain g = _net.Sim.Terrain; if (g == null) continue; p.y = g.Height(p.x, p.z); _patch[_patches++] = new Patch { At = p, Normal = Conv.V(g.Normal(p.x, p.z)), Radius = 0.9f + 1.4f * SimRandom.Value01(id, 71u), Dark = 0.75f + 0.25f * SimRandom.Value01(id, 72u), Span = i };
            }
        }
        Vector3 Place(int span, in PowerSpanState s)
        {
            if (_wires.Ends(span, 0, out Vector3 a, out _)) return a; Vector3 p = Conv.V(s.BreakPoint); return p != Vector3.zero ? p : _wires.PointOf(span, 0, 0.5f);
        }

        /// <summary>0..1 strength at a moment: mains frequency under a wandering, stuttering envelope with a hard stop at the end.</summary>
        public static float Strength(double time, double until, uint seed)
        {
            if (time >= until) return 0f; double beat = time * 120.0; long cycle = (long)System.Math.Floor(beat); float half = (float)(beat - cycle), slow = SimRandom.Value01(seed, (uint)(cycle / 9)), fast = SimRandom.Value01(seed + 7u, (uint)cycle), gap = SimRandom.Value01(seed + 3u, (uint)(cycle / 5)) < 0.16f ? 0.08f : 1f;
            return gap * (0.45f + 0.55f * slow) * (0.6f + 0.4f * fast) * (0.55f + 0.45f * Mathf.Sin(half * Mathf.PI)) * Mathf.Clamp01((float)(until - time) * 14f);
        }

        public void Frame(GameContext g, in FrameInfo f, in PropView view, PowerGlow glow)
        {
            Burning = 0; bool calm = g.Settings != null && g.Settings.ReducedMotion; float flash = g.Settings != null ? g.Settings.FlashIntensity : 1f;
            for (int i = 0; i < _marked.Length && Burning < Most; i++)
            {
                if (!_marked[i]) continue; PowerSpanState s = _net.StateOfSpan(i); if (s.ArcUntil <= f.Time) continue; uint seed = (uint)_net.Spans[i].Id; float k = calm ? 0.45f * Mathf.Clamp01((float)(s.ArcUntil - f.Time) * 4f) : Strength(f.Time, s.ArcUntil, seed); int slot = Burning++;
                Vector3 p = Place(i, s), q; bool broken = _wires.Ends(i, 0, out _, out _); ITerrain t = _net.Sim.Terrain; float ground = t != null ? t.Height(p.x, p.z) : p.y - 4f;
                // A loose end arcs to the earth beneath it, two wires that slap together arc across the gap between them.
                if (broken && p.y - ground < 3.5f) { uint c = (uint)(f.Time * 30.0); q = new Vector3(p.x + (SimRandom.Value01(seed, c) - 0.5f) * 0.9f, ground + 0.03f, p.z + (SimRandom.Value01(seed + 1u, c) - 0.5f) * 0.9f); p.y = Mathf.Max(p.y, ground + 0.12f); }
                else if (_net.Live(i) > 1) { q = _wires.PointOf(i, 1, 0.5f); Vector3 gap = q - p; if (gap.magnitude > 1.4f) q = p + gap.normalized * 1.4f; } else q = p + new Vector3(0.3f, 0.8f, 0.2f);
                Vector3 mid = (p + q) * 0.5f + Vector3.up * 0.25f; if (k < 0.02f) { Hide(slot); continue; }
                uint shape = (uint)((long)(f.Time * 120.0) & 0xffffff); for (int n = 0; n < 2; n++) Filament(slot * 2 + n, p, q, seed + shape * 31u + (uint)n * 977u, n == 0 ? 0.030f : 0.012f, k);
                float r = 0.34f; glow.Lamp(mid, Vector3.up, Light * (k * flash / (r * r) * 0.012f), r, 1f); Color far = Light * (k * flash * 1e-6f); g.Lights.SubmitFlash(mid + Vector3.up * 0.4f, far, 6000f);
                if ((mid - view.Eye).sqrMagnitude < 90f * 90f) g.Lights.Submit(new LocalLight { Position = mid + Vector3.up * 0.3f, Color = Light * (k * flash * 0.02f), Range = 60f, Direction = Vector3.up, InnerCos = -1f, OuterCos = -2f, Importance = 3f });
            }
            for (int i = Burning; i < Most; i++) Hide(i);
            for (int i = 0; i < _patches; i++) if ((_patch[i].At - view.Eye).sqrMagnitude < 220f * 220f && view.Sees(_patch[i].At, 3f)) glow.Scorch(_patch[i].At + _patch[i].Normal * 0.03f, _patch[i].Normal, _patch[i].Radius, _patch[i].Dark);
        }
        void Hide(int slot) { _lines.Hide(_line[slot * 2]); _lines.Hide(_line[slot * 2 + 1]); }
        void Filament(int k, Vector3 p, Vector3 q, uint seed, float radius, float strength)
        {
            Vector3 d = q - p; float len = d.magnitude, bow = Mathf.Min(0.6f, len * 0.35f); Vector3 a = Vector3.Cross(d, Mathf.Abs(d.y) > 0.8f * len ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(d.normalized, a); int n = WireBatch.Nodes;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / (n - 1), w = Mathf.Sin(t * Mathf.PI), x = 0f, y = 0f, amp = 1f; for (int o = 1; o <= 4; o++) { float s = t * (1 << o); int j = (int)s; float u = s - j; x += amp * Mathf.Lerp(R(seed, o, j, 0), R(seed, o, j + 1, 0), u); y += amp * Mathf.Lerp(R(seed, o, j, 1), R(seed, o, j + 1, 1), u); amp *= 0.62f; }
                _lines.Node(_row[k], i, Vector3.Lerp(p, q, t) + (a * x + b * y) * (len * 0.16f * w) + Vector3.up * (bow * w), 1f);
            }
            _lines.Follow(_line[k], _row[k], radius, WireBatch.Arc + strength * 2f, 1f);
        }
        static float R(uint seed, int octave, int j, int axis) => SimRandom.Value01(seed + (uint)octave * 101u, (uint)(j * 2 + axis)) * 2f - 1f;
    }
}
