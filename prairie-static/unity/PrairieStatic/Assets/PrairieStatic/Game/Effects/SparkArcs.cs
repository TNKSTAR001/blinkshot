using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// Electricity where it should not be: an arc for as long as the simulation says a span is arcing, with molten drops, smoke and its light on everything
    /// round it; and a transformer bank going in a blue-green dome that shows for kilometres at night. Spotters read those flashes low under a storm as
    /// a tornado they cannot see, so they are drawn at any distance and only ever because a real span or pole failed.
    /// </summary>
    public sealed class SparkArcs
    {
        struct Blow { public Vector3 At; public double Start; public uint Seed; public float Size; public bool Thrown; }
        const int MaxShown = 10; static readonly Color ArcColor = new Color(0.60f, 0.76f, 1f), BlowColor = new Color(0.30f, 1f, 0.80f);
        readonly List<Blow> _blows = new List<Blow>(8); readonly int[] _best = new int[MaxShown]; readonly float[] _score = new float[MaxShown]; double _drop, _wisp; uint _n;
        /// <summary>Arcs and blows drawn in the last frame.</summary>
        public int Shown { get; private set; }

        public void Clear() { _blows.Clear(); _drop = _wisp = 0.0; _n = 0; Shown = 0; }

        public void OnEvent(in SimEvent e, SimContext sim)
        {
            if (sim?.District == null) return; PowerNodeDef[] nodes = sim.District.PowerNodes; Vector3 at = Conv.V(e.Position); int node = -1;
            if (e.Type == SimEventType.ElectricalArc && e.Subject.Kind == EntityKind.PowerNode) node = Find(nodes, e.Subject.Id);
            else if (e.Type == SimEventType.PoleFailed) { int i = Find(nodes, e.Subject.Id); if (i >= 0 && nodes[i].Transformer && Live(sim, nodes[i].Feeder)) node = i; }
            else if (e.Type == SimEventType.ElectricalArc) for (int i = 0; i < nodes.Length; i++) if (nodes[i].Transformer && (Conv.V(nodes[i].Position) - at).sqrMagnitude < 8f * 8f) { node = i; break; }
            if (node < 0 || _blows.Count >= 8) return; Vector3 p = Conv.V(nodes[node].Position); p.y = Mathf.Max(p.y, sim.Terrain.Height(p.x, p.z)) + nodes[node].Height * 0.82f; for (int i = 0; i < _blows.Count; i++) if ((_blows[i].At - p).sqrMagnitude < 25f) return;
            _blows.Add(new Blow { At = p, Start = e.Time, Seed = (uint)e.Id, Size = Mathf.Clamp(0.7f + e.Value0 * 1e-6f, 0.7f, 1.6f) });
        }
        static int Find(PowerNodeDef[] nodes, int id) { for (int i = 0; i < nodes.Length; i++) if (nodes[i].Id == id) return i; return -1; }
        static bool Live(SimContext sim, int feeder) { var f = sim.District.Feeders; for (int i = 0; i < f.Length; i++) if (f[i].Id == feeder) return i >= sim.Power.Feeders.Count || sim.Power.Feeders[i].Energized || sim.Power.Feeders[i].Trips > 0; return true; }

        /// <summary>Shows a transformer failing at a place. Only for tests and the picture lab; in play they come from events.</summary>
        public void BlowAt(Vector3 at, double time, uint seed) => _blows.Add(new Blow { At = at, Start = time, Seed = seed, Size = 1f });

        public void Step(float dt, double time, SimContext sim, ParticleWind wind, ParticlePuffs puffs, ParticleSparks sparks, ParticleBatch<SparkVertex> batch, LightField lights, in ParticleView view, float bright, bool still)
        {
            Shown = 0; var spans = sim.Power?.Spans; int count = 0;
            if (spans != null) for (int i = 0; i < spans.Count; i++)
            {
                PowerSpanState s = spans[i]; if (s.ArcUntil <= time) continue; float d = (Conv.V(s.BreakPoint) - view.Eye).sqrMagnitude, score = 1f / (100f + d); if (count == MaxShown && score <= _score[MaxShown - 1]) continue;
                int at = count < MaxShown ? count++ : MaxShown - 1; while (at > 0 && _score[at - 1] < score) { _score[at] = _score[at - 1]; _best[at] = _best[at - 1]; at--; } _score[at] = score; _best[at] = i;
            }
            for (int k = 0; k < count; k++) Arc(_best[k], spans[_best[k]], k == 0, dt, time, sim, wind, puffs, sparks, batch, lights, view, bright, still);
            for (int i = _blows.Count - 1; i >= 0; i--) { Blow b = _blows[i]; float age = (float)(time - b.Start); if (age > 3.5f || age < -0.5f) { _blows.RemoveAt(i); continue; } if (Show(ref b, age, sim, wind, puffs, sparks, batch, lights, view, bright, still)) _blows[i] = b; }
        }

        void Arc(int id, in PowerSpanState s, bool nearest, float dt, double time, SimContext sim, ParticleWind wind, ParticlePuffs puffs, ParticleSparks sparks, ParticleBatch<SparkVertex> batch, LightField lights, in ParticleView view, float bright, bool still)
        {
            Vector3 at = Conv.V(s.BreakPoint); float ground = sim.Terrain.Height(at.x, at.z), away = (at - view.Eye).magnitude, level = SparkPulse.Arc((uint)id * 7919u + 13u, time, still) * bright; Shown++;
            // The last tenth of a second of an arc collapses instead of being cut off.
            level *= Mathf.Clamp01((float)(s.ArcUntil - time) / 0.1f + 0.2f); Color32 white = ParticleSparks.Pack(new Color(0.80f, 0.90f, 1f));
            if (away < 900f)
            {
                // The arc jumps to a new path a few dozen times a second. It is a hand's breadth across, so this small thing may flicker freely.
                uint path = SimRandom.Combine((uint)id, still ? 0u : (uint)(long)(time * 27.0)); var dice = new ParticleDice(path, 3u); Vector3 end = at.y - ground < 2.2f ? new Vector3(at.x + dice.Bell() * 0.5f, ground, at.z + dice.Bell() * 0.5f) : at + new Vector3(dice.Bell(), -0.35f - 0.5f * dice.Next(), dice.Bell()) * 0.9f, from = at; const int Pieces = 7; float span = (end - at).magnitude;
                for (int i = 1; i <= Pieces; i++) { Vector3 to = Vector3.Lerp(at, end, i / (float)Pieces) + (i < Pieces ? dice.Ball() * (span * 0.16f) : Vector3.zero); batch.Add(new SparkVertex { Centre = to, Color = white, Tail = new Vector4(from.x - to.x, from.y - to.y, from.z - to.z, 0.011f), Look = new Vector4(900f * level, 2f, 0f, 0f) }); from = to; }
            }
            Glow(batch, at, ArcColor, 0.42f, 60f * level, 0.3f); Glow(batch, at, ArcColor, Mathf.Clamp(away * 0.035f, 9f, 130f), 0.55f * level, 6f);
            lights.Submit(LocalLight.Point(at, ArcColor * (850f * level), 150f)); if (nearest && away > 400f) lights.SubmitFlash(at, ArcColor * (0.018f * level), 7000f);
            if (away > 260f || dt <= 0f) return; float near = Mathf.Clamp01(1.4f - away / 220f);
            _drop += dt * 85.0 * near * level; int n = (int)System.Math.Min(8.0, _drop); _drop -= n; if (_drop > 8.0) _drop = 0.0;
            for (int i = 0; i < n; i++) { var dice = new ParticleDice((uint)id, ++_n); Drop(sparks, at, dice.Ball() * dice.Range(1f, 5.5f) + Vector3.up * dice.Range(-0.5f, 2f), ref dice); }
            _wisp += dt * 5.0 * near; if (_wisp >= 1.0) { _wisp = 0.0; var dice = new ParticleDice((uint)id + 4000u, ++_n); ref Puff p = ref puffs.Add(); p.Position = at + dice.Ball() * 0.2f; p.Own = dice.Ball() * 0.6f; p.Rise = 1.1f; p.Radius = 0.14f; p.Grow = 0.5f; p.Mass = 0.018f; p.Life = dice.Range(1.8f, 3.4f); p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell(); p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(new Color(0.42f, 0.44f, 0.48f)); }
        }

        /// <summary>A drop of molten aluminium: white hot, bounces off the ground and dies orange.</summary>
        static void Drop(ParticleSparks sparks, Vector3 at, Vector3 velocity, ref ParticleDice dice)
        {
            ref Spark d = ref sparks.Add(); d.Position = at; d.Velocity = velocity; d.Radius = 0.0012f + 0.0032f * dice.Next() * dice.Next(); d.Heat = dice.Range(2300f, 2900f); d.Cooling = 2.2f / d.Radius; d.Drag = 0.0011f / d.Radius; d.Bounce = dice.Range(0.25f, 0.5f); d.Life = dice.Range(1.2f, 3.2f);
        }

        bool Show(ref Blow b, float age, SimContext sim, ParticleWind wind, ParticlePuffs puffs, ParticleSparks sparks, ParticleBatch<SparkVertex> batch, LightField lights, in ParticleView view, float bright, bool still)
        {
            float level = SparkPulse.Blow(b.Seed, age, still) * bright * b.Size, away = (b.At - view.Eye).magnitude; Shown++;
            // Copper and oil vapour burn blue-green; the last of it is an ordinary orange oil flame.
            Color c = Color.Lerp(Color.Lerp(new Color(0.55f, 0.85f, 1f), BlowColor, Mathf.Clamp01(age / 0.12f)), new Color(1f, 0.52f, 0.16f), Mathf.Clamp01((age - 0.9f) / 1.2f)); float dome = Mathf.Clamp(away * 0.05f, 28f, 240f);
            Glow(batch, b.At, c, dome, 1.6f * level, 12f); Glow(batch, b.At, Color.Lerp(c, Color.white, 0.5f), 1.6f + 1.2f * b.Size, 70f * level, 0.8f); lights.Submit(LocalLight.Point(b.At, c * (2600f * level), 260f)); lights.SubmitFlash(b.At, c * (0.07f * level), 12000f);
            if (b.Thrown) return false; b.Thrown = true; if (away > 700f) return true; var dice = new ParticleDice(b.Seed, 0x7F0Au); int n = away < 250f ? 130 : 50; for (int i = 0; i < n; i++) { Vector3 v = dice.Ball() * dice.Range(3f, 13f); v.y = v.y * 0.8f + 2.5f; Drop(sparks, b.At, v, ref dice); }
            for (int i = 0; i < 10; i++) { ref Puff p = ref puffs.Add(); p.Position = b.At + dice.Ball() * 0.8f; p.Own = dice.Ball() * 3.5f + Vector3.up * 2.5f; p.Rise = 2.2f; p.Radius = 0.7f; p.Grow = dice.Range(1.2f, 2.2f); p.Mass = 1.4f; p.Life = dice.Range(4f, 9f); p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell(); p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(new Color(0.09f, 0.085f, 0.08f)); }
            return true;
        }

        /// <summary>Light scattered by the air round a source. Brightness is at the middle, falling as one over the distance from it.</summary>
        public static void Glow(ParticleBatch<SparkVertex> batch, Vector3 at, Color color, float radius, float brightness, float soft)
        {
            if (brightness <= 1e-4f) return; batch.Add(new SparkVertex { Centre = at, Color = ParticleSparks.Pack(color), Tail = new Vector4(0f, 0f, 0f, radius), Look = new Vector4(brightness, 1f, soft, 0f) });
        }
    }
}
