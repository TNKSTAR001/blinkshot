using System.Runtime.InteropServices;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    /// <summary>Kinds of small flat things. Up to Splinter the number says which pictures of fx_fragments_a it may use; the rest are drawn by the shader.</summary>
    public enum ScrapKind : byte { GreenLeaf, BrownLeaf, Straw, Chaff, Splinter, Paper, Plastic, Glass, Granule, Shingle, Panel, Clod, Fluff }

    /// <summary>One leaf, straw, splinter, sheet of paper or clod.</summary>
    public struct Scrap
    {
        public Vector3 Position, Velocity, Air, Axis;
        /// <summary>Half sizes m; seconds until it takes on the wind; fall speed in still air; turns per second.</summary>
        public float HalfWidth, HalfLength, Lag, Fall, Spin, Angle, Age, Life, Ground, Phase;
        public Color32 Tint; public ScrapKind Kind; public byte Cell; public bool Resting;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ScrapVertex
    {
        public Vector3 Centre; public Color32 Tint;
        /// <summary>x half width, y half length, z turn about the axis rad, w cell + 64 x look (0 picture, 1 plain sheet, 2 glass, 3 clod, 4 fluff).</summary>
        public Vector4 Shape;
        /// <summary>xyz the long axis, w flutter 0..1.</summary>
        public Vector4 Axis;
        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4)
        };
    }

    /// <summary>Small loose things in the wind. They lag behind the air by their weight, so round a vortex heavy pieces are thrown outward and light ones ride up, without anyone telling them to.</summary>
    public sealed class ParticleScraps
    {
        readonly Scrap[] _s; int _count; uint _frame, _born;
        public ParticleScraps(int capacity) { _s = new Scrap[capacity]; }
        public int Count => _count;
        public int Capacity => _s.Length;
        public ref Scrap this[int i] => ref _s[i];
        public void Clear() => _count = 0;

        public ref Scrap Add()
        {
            int at = _count; _born++;
            if (_count < _s.Length) _count++;
            else { float worst = -1f; at = 0; for (uint i = 0; i < 6; i++) { int k = (int)(SimRandom.Combine(_born, i) % (uint)_s.Length); float worn = _s[k].Age / _s[k].Life + (_s[k].Resting ? 1f : 0f); if (worn > worst) { worst = worn; at = k; } } }
            _s[at] = new Scrap { HalfWidth = 0.02f, HalfLength = 0.02f, Lag = 0.25f, Fall = 1.2f, Life = 5f, Axis = Vector3.right, Ground = float.NaN }; return ref _s[at];
        }

        public void Step(float dt, ParticleWind wind, ITerrain terrain, double time)
        {
            _frame++; int i = 0; float beat = (float)(time % 1000.0);
            while (i < _count)
            {
                ref Scrap s = ref _s[i]; s.Age += dt; if (s.Age >= s.Life) { s = _s[--_count]; continue; }
                uint turn = (uint)i + _frame; bool first = float.IsNaN(s.Ground); if (first || turn % 6 == 0) s.Ground = terrain.Height(s.Position.x, s.Position.z);
                float h = s.Position.y - s.Ground; if (first || turn % 3 == 0 || wind.NearCore(s.Position)) s.Air = wind.At(s.Position, Mathf.Max(h, 0.1f)); float speed2 = s.Air.x * s.Air.x + s.Air.z * s.Air.z;
                if (s.Resting)
                {
                    // Lies until a gust strong enough for its weight comes along.
                    float need = 2.2f * s.Fall + 3f; if (speed2 < need * need) { i++; continue; } s.Resting = false; s.Velocity = new Vector3(s.Air.x * 0.3f, 0.6f + 0.05f * Mathf.Sqrt(speed2), s.Air.z * 0.3f);
                }
                // Fluttering: lift that swings with the piece's own turning, stronger in stronger wind. It is what keeps leaves dancing instead of sliding along a line.
                float speed = Mathf.Sqrt(speed2), swing = Mathf.Sin(beat * (3f + s.Phase * 5f) + s.Phase * 40f), sway = Mathf.Cos(beat * (2.1f + s.Phase * 3f) + s.Phase * 71f), lift = (0.10f * speed + 0.4f) * swing, side = (0.07f * speed + 0.3f) * sway;
                float inv = speed > 0.2f ? 1f / speed : 0f, sx = -s.Air.z * inv * side, sz = s.Air.x * inv * side, k = 1f - Mathf.Exp(-dt / s.Lag);
                s.Velocity.x += (s.Air.x + sx - s.Velocity.x) * k; s.Velocity.y += (s.Air.y + lift - s.Fall - s.Velocity.y) * k; s.Velocity.z += (s.Air.z + sz - s.Velocity.z) * k; s.Position += s.Velocity * dt; s.Angle += s.Spin * dt;
                float rest = s.Ground + 0.015f;
                if (s.Position.y < rest)
                {
                    s.Position.y = rest; float hit = -s.Velocity.y; s.Velocity.x *= 0.55f; s.Velocity.z *= 0.55f; s.Velocity.y = hit * 0.25f + 0.04f * speed;
                    if (speed < 2f * s.Fall + 2.5f && hit < 2.5f) { s.Resting = true; s.Velocity = Vector3.zero; s.Axis.y = 0f; s.Axis = s.Axis.sqrMagnitude > 0.01f ? s.Axis.normalized : Vector3.right; s.Angle = 1.5708f + 0.12f * (s.Phase - 0.5f); }
                }
                i++;
            }
        }

        public void Write(in ParticleView view, ParticleBatch<ScrapVertex> batch)
        {
            for (int i = 0; i < _count; i++)
            {
                ref Scrap s = ref _s[i]; float z = view.Depth(s.Position, s.HalfLength); if (z < 0.25f) continue;
                float left = s.Life - s.Age, show = Mathf.Min(1f, left * 1.4f) * Mathf.Min(1f, s.Age * 8f + 0.2f) * Mathf.Min(1f, (z - 0.25f) * 1.5f);
                // A piece much smaller than a pixel would only cost vertices.
                float pixels = Mathf.Sqrt(s.HalfLength * s.HalfWidth) * 2f * view.Focal / z; if (pixels < 0.16f) continue;
                Color32 c = s.Tint; c.a = (byte)(show * 255f); batch.Add(new ScrapVertex { Centre = s.Position, Tint = c, Shape = new Vector4(s.HalfWidth, s.HalfLength, s.Angle, s.Cell + 64f * Look(s.Kind)), Axis = new Vector4(s.Axis.x, s.Axis.y, s.Axis.z, s.Resting ? 0f : s.Phase) });
            }
        }
        static int Look(ScrapKind k) => k <= ScrapKind.Splinter ? 0 : k == ScrapKind.Glass ? 2 : k == ScrapKind.Clod || k == ScrapKind.Granule ? 3 : k == ScrapKind.Fluff ? 4 : 1;

        /// <summary>A picture of the right kind from the fragment sheet, 0..31.</summary>
        public static byte CellOf(ScrapKind kind, uint bits) => kind switch
        {
            ScrapKind.GreenLeaf => (byte)(bits % 5), ScrapKind.BrownLeaf => (byte)(5 + bits % 3), ScrapKind.Straw => (byte)(8 + bits % 12), ScrapKind.Chaff => (byte)(20 + bits % 6), ScrapKind.Splinter => (byte)(26 + bits % 6), _ => (byte)(bits % 32)
        };
    }
}
