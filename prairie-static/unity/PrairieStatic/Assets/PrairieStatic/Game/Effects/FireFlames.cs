using System.Runtime.InteropServices;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    /// <summary>A patch of glowing fuel on the ground.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BedVertex
    {
        public Vector3 Centre; public Color32 Look;   // r heat, g cover, b char, a seed
        /// <summary>x half size m, y turn rad, zw slope of the ground (rise per metre east, north).</summary>
        public Vector4 Shape;
        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4)
        };
    }

    /// <summary>
    /// Flames and the bed they stand on, straight from the state of the fire: every burning node gets tongues by its heat, as tall as the simulation
    /// says and leaning as the wind there makes them. Nothing is remembered between frames, so a loaded save burns exactly as it did.
    /// </summary>
    public sealed class FireFlames
    {
        struct Tongue { public Vector3 Base, Lean; public float Width, Height, Frame, Seed, Strength; public Color32 Tint; }
        readonly Tongue[] _t; int _count; readonly int[] _pick; readonly float[] _score; int _picked;
        public FireFlames(int tongues) { _t = new Tongue[tongues]; _pick = new int[Mathf.Max(16, tongues)]; _score = new float[_pick.Length]; }
        public int Count => _count;
        public int Capacity => _t.Length;
        public void Clear() => _count = _picked = 0;

        public void Build(double time, SimContext sim, ParticleWind wind, in ParticleView view, ParticleBatch<BedVertex> bed, bool still)
        {
            _count = 0; _picked = 0; var nodes = sim.Fire?.Nodes; if (nodes == null || nodes.Count == 0) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                FireNode n = nodes[i]; if (n.State == BurnState.Unburned) continue; Vector3 p = Conv.V(n.Position); float d = (p - view.Eye).sqrMagnitude; if (d > 6000f * 6000f || view.Depth(p, 4f + n.FlameHeight * 2f) < 0f) continue;
                float score = (0.02f + n.HeatRelease) / (60f + d); if (_picked == _pick.Length && score <= _score[_picked - 1]) continue; int at = _picked < _pick.Length ? _picked++ : _picked - 1; while (at > 0 && _score[at - 1] < score) { _score[at] = _score[at - 1]; _pick[at] = _pick[at - 1]; at--; } _score[at] = score; _pick[at] = i;
            }
            float total = 0f; for (int i = 0; i < _picked; i++) total += Want(nodes[_pick[i]]); float share = total > _t.Length ? _t.Length / total : 1f;
            for (int i = 0; i < _picked; i++) { FireNode n = nodes[_pick[i]]; Bed(n, time, sim, bed, still); if (n.State == BurnState.Flaming || n.State == BurnState.Decaying) Flames(n, share, time, sim, wind, view, still); }
        }

        static float Want(in FireNode n) => n.State != BurnState.Flaming && n.State != BurnState.Decaying || n.FlameHeight < 0.05f ? 0f : Mathf.Clamp(1.6f + 1.8f * n.Radius / Mathf.Max(0.35f, n.FlameHeight), 1f, 6f);

        void Flames(in FireNode n, float share, double time, SimContext sim, ParticleWind wind, in ParticleView view, bool still)
        {
            float want = Want(n) * share; if (want <= 0f) return; uint id = (uint)n.Id; var dice = new ParticleDice(id, 0xF1AEu); int count = (int)want + (SimRandom.Value01(id, 5u) < want - (int)want ? 1 : 0); if (count == 0) return;
            Vector3 at = Conv.V(n.Position); float h = Mathf.Max(0.15f, n.FlameHeight), ground = sim.Terrain.Height(at.x, at.z), up = Mathf.Max(0f, at.y - ground); bool grounded = n.Fuel.Kind != EntityKind.StructureComponent; Vector3 w = wind.At(at, up + h * 0.6f); float speed = Mathf.Sqrt(w.x * w.x + w.z * w.z);
            // Flame tilt from the balance of wind against buoyancy (tan = 1.2 u / sqrt(g h)); a flame laid over is drawn out longer than it is tall.
            float tan = Mathf.Min(3.2f, 1.2f * speed / Mathf.Sqrt(9.81f * h)), tall = h * Mathf.Clamp(1.25f / Mathf.Sqrt(1f + 0.35f * tan * tan), 0.45f, 1.25f); Vector3 lean = speed > 0.1f ? new Vector3(w.x, 0f, w.z) * (tan * tall / speed) : Vector3.zero; FireFuelLook look = FireFuelLook.Of(n, sim);
            // Fires breathe: a flame of width D sheds a puff about 1.5 / sqrt(D) times a second.
            float pace = 1.5f / Mathf.Sqrt(Mathf.Max(0.3f, n.Radius * 1.4f));
            for (int i = 0; i < count && _count < _t.Length; i++)
            {
                float seed = dice.Next(), own = dice.Range(0.65f, 1.3f), off = dice.Next() * 6.283f, place = dice.Next(), beat = still ? 0f : Mathf.Sin((float)(time * pace * own % 1000.0) * 6.2832f + off); Vector3 side = dice.OnCircle() * (n.Radius * 0.85f * Mathf.Sqrt(place)); float size = own * (1f + 0.16f * beat) * (0.8f + 0.35f * SimNoise.Time1(time * pace * 0.6, id * 7u + (uint)i));
                ref Tongue t = ref _t[_count++]; t.Base = at + side; if (grounded) t.Base.y = sim.Terrain.Height(t.Base.x, t.Base.z) + 0.02f; else t.Base.y -= 0.1f; t.Height = tall * Mathf.Max(0.25f, size) * 1.15f; t.Width = Mathf.Max(t.Height * dice.Range(0.34f, 0.52f), n.Radius * 0.34f) * (1f + 0.12f * tan); t.Lean = lean * Mathf.Max(0.3f, size);
                t.Frame = (float)((time * (still ? 7.0 : 21.0 + 6.0 * own) + seed * 64.0) % 64.0); t.Seed = seed; t.Strength = Mathf.Clamp01(0.35f + n.HeatRelease * 1.2f) * (n.State == BurnState.Decaying ? 0.7f : 1f); t.Tint = ParticleTint.Pack(look.Flame);
            }
        }

        static void Bed(in FireNode n, double time, SimContext sim, ParticleBatch<BedVertex> bed, bool still)
        {
            if (n.Fuel.Kind == EntityKind.StructureComponent && n.State != BurnState.Decaying && n.State != BurnState.Smoldering && n.Sheltered) return; bool grounded = n.Fuel.Kind != EntityKind.StructureComponent; if (!grounded) return;
            float left = n.FuelInitial > 0f ? Mathf.Clamp01(n.FuelRemaining / n.FuelInitial) : 0.5f, heat; switch (n.State) { case BurnState.Flaming: heat = 0.55f + 0.45f * (1f - left); break; case BurnState.Decaying: heat = 0.75f; break; case BurnState.Smoldering: heat = 0.38f; break; case BurnState.BurnedOut: heat = 0.16f; break; default: heat = 0f; break; }
            if (heat <= 0f) return; uint id = (uint)n.Id; heat *= still ? 1f : 0.92f + 0.08f * SimNoise.Time1(time * 1.3, id); Vec3 up = sim.Terrain.Normal(n.Position.X, n.Position.Z); float g = sim.Terrain.Height(n.Position.X, n.Position.Z);
            bed.Add(new BedVertex { Centre = new Vector3(n.Position.X, g + 0.04f, n.Position.Z), Look = new Color32((byte)(heat * 255f), (byte)(255f * Mathf.Clamp01(1.2f - 0.7f * left)), 255, (byte)(id * 37u)), Shape = new Vector4(Mathf.Max(0.6f, n.Radius) * 1.3f, SimRandom.Value01(id, 1u) * 6.283f, -up.X / Mathf.Max(0.2f, up.Y), -up.Z / Mathf.Max(0.2f, up.Y)) });
        }

        public void Collect(in ParticleView view, ParticleSort sort, int firstId) { for (int i = 0; i < _count; i++) { float z = view.Depth(_t[i].Base + _t[i].Lean * 0.5f, _t[i].Height * 1.5f); if (z > 0.3f) sort.Add(firstId + i, z); } }

        public void Write(int i, ParticleBatch<PuffVertex> batch)
        {
            ref Tongue t = ref _t[i]; Color32 c = t.Tint; c.a = (byte)(t.Strength * 255f); batch.Add(new PuffVertex { Centre = t.Base, Tint = c, Shape = new Vector4(t.Width, t.Frame, t.Height, 64f * (int)PuffSheet.Flame + Mathf.Floor(t.Seed * 63.9f)), Axis = new Vector4(t.Lean.x, t.Lean.y, t.Lean.z, t.Seed) });
        }
    }
}
