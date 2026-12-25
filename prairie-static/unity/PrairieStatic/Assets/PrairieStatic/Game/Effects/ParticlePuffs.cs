using System.Runtime.InteropServices;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    public enum PuffSheet : byte { Smoke, Dust, Flame }

    /// <summary>One soft lump of dust, smoke or steam.</summary>
    public struct Puff
    {
        /// <summary>Place; motion of its own on top of the wind, which dies away; wind it last felt; long axis times stretch, zero for a round one.</summary>
        public Vector3 Position, Own, Air, Axis;
        /// <summary>Mass is how opaque it would be at 1 m radius (optical depth): it thins as it spreads instead of fading on a timer.</summary>
        public float Radius, Grow, Mass, Age, Life, Rise, Angle, Spin, Ground, Drag, Follow, FadeIn;
        public Color32 Tint; public PuffSheet Sheet; public byte Cell; public bool Low;
    }

    /// <summary>What the shader gets, four times over, for every puff and every flame.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PuffVertex
    {
        public Vector3 Centre; public Color32 Tint;
        /// <summary>x radius m, y optical depth, z angle rad, w cell + 64 x sheet.</summary>
        public Vector4 Shape;
        /// <summary>Puffs: long axis times stretch, w how strongly it throws light forward. Flames: see FireFlames.</summary>
        public Vector4 Axis;
        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4)
        };
    }

    /// <summary>Every loose lump of dust and smoke: moved by the wind, thinned by spreading, kept off the ground, drawn back to front.</summary>
    public sealed class ParticlePuffs
    {
        readonly Puff[] _p; readonly float[] _depth; int _count; float _cut; uint _frame, _born;
        public ParticlePuffs(int capacity) { _p = new Puff[capacity]; _depth = new float[capacity]; }

        public int Count => _count;
        public int Capacity => _p.Length;
        public ref Puff this[int i] => ref _p[i];
        /// <summary>Screens of pixels the last frame's puffs covered, counted once per layer.</summary>
        public float Coverage { get; private set; }
        /// <summary>Screens of pixels puffs may cover before the faintest are dropped.</summary>
        public float CoverageLimit = 1.3f;
        public void Clear() { _count = 0; _cut = 0f; }

        /// <summary>Room for one more. When the pool is full the most worn of a handful gives way, so a new burst always shows.</summary>
        public ref Puff Add()
        {
            int at = _count; _born++;
            if (_count < _p.Length) _count++;
            else { float worst = -1f; at = 0; for (uint i = 0; i < 6; i++) { int k = (int)(SimRandom.Combine(_born, i) % (uint)_p.Length); float worn = _p[k].Age / _p[k].Life; if (worn > worst) { worst = worn; at = k; } } }
            _p[at] = new Puff { Radius = 1f, Grow = 0.4f, Mass = 1f, Life = 4f, Drag = 1.6f, Follow = 1f, FadeIn = 0.12f, Ground = float.NaN }; return ref _p[at];
        }

        public void Step(float dt, ParticleWind wind, ITerrain terrain)
        {
            _frame++; int i = 0;
            while (i < _count)
            {
                ref Puff p = ref _p[i]; p.Age += dt; if (p.Age >= p.Life) { p = _p[--_count]; continue; }
                bool first = float.IsNaN(p.Ground); if (first || ((uint)i + _frame) % 12 == 0) p.Ground = terrain.Height(p.Position.x, p.Position.z);
                float h = p.Position.y - p.Ground; if (first || ((uint)i + _frame) % 4 == 0 || wind.NearCore(p.Position)) p.Air = wind.At(p.Position, h);
                float keep = Mathf.Exp(-p.Drag * dt); p.Position.x += (p.Air.x * p.Follow + p.Own.x) * dt; p.Position.y += (p.Air.y * p.Follow + p.Own.y + p.Rise) * dt; p.Position.z += (p.Air.z * p.Follow + p.Own.z) * dt; p.Own *= keep;
                // Spreading is quick in the turbulence that raised it and settles to what the wind keeps up. Buoyancy goes with the heat, which mixes away at the same pace.
                float slow = 0.10f + 0.035f * Mathf.Abs(p.Air.x) + 0.035f * Mathf.Abs(p.Air.z); p.Radius += (p.Grow + slow) * dt; p.Grow *= 1f - Mathf.Min(1f, 0.55f * dt); p.Rise *= 1f - Mathf.Min(1f, 0.12f * dt); p.Angle += p.Spin * dt;
                float floor = p.Ground + p.Radius * (p.Low ? 0.10f : 0.42f); if (p.Position.y < floor) p.Position.y = floor;
                i++;
            }
        }

        /// <summary>Works out what shows, how far away it is and how opaque; the caller sorts and calls Write for each.</summary>
        public void Collect(in ParticleView view, ParticleSort sort, int firstId)
        {
            float covered = 0f, unit = view.Focal * view.Focal / view.Pixels;
            for (int i = 0; i < _count; i++)
            {
                ref Puff p = ref _p[i]; _depth[i] = 0f; float r = p.Radius, reach = r; if (p.Axis.x != 0f || p.Axis.z != 0f) reach *= p.Axis.magnitude;
                float z = view.Depth(p.Position, reach); if (z < 0.6f || z > 9000f || reach * view.Focal < 0.4f * z) continue;
                float k = Optical(p) * Near(z, r), seen = 1f - Mathf.Exp(-2.2f * k); if (seen < 0.004f || seen < _cut) continue;
                covered += Mathf.Min(1f, 3.2f * r * reach * unit / (z * z)); _depth[i] = k; sort.Add(firstId + i, z);
            }
            // The faintest puffs cost as much as the thickest and show least, so they are the ones to go when a lot of dust is close.
            Coverage = covered; float want = covered > CoverageLimit ? Mathf.Min(0.45f, _cut + 0.01f + 0.06f * (covered / CoverageLimit - 1f)) : Mathf.Max(0f, _cut - 0.004f); _cut = covered > CoverageLimit * 0.93f && covered <= CoverageLimit ? _cut : want;
        }

        static float Optical(in Puff p)
        {
            float t = p.Age / p.Life, end = t > 0.65f ? (1f - t) / 0.35f : 1f; return p.Mass / (p.Radius * p.Radius) * Mathf.Min(1f, p.Age / p.FadeIn + 0.05f) * end * end * (3f - 2f * end);
        }
        /// <summary>Puffs dissolve as the eye gets close: a sheet of pixels right in front of the lens costs a screen and looks like fog on glass.</summary>
        static float Near(float z, float radius) { float a = Mathf.Clamp01((z - 0.6f) / (1.2f + 1.1f * radius)); return a * a * (3f - 2f * a); }

        public void Write(int i, ParticleBatch<PuffVertex> batch)
        {
            ref Puff p = ref _p[i]; float k = _depth[i]; if (_cut > 0f) { float seen = 1f - Mathf.Exp(-2.2f * k); k *= Mathf.Clamp01((seen - _cut) / (0.35f * _cut)); }
            batch.Add(new PuffVertex { Centre = p.Position, Tint = p.Tint, Shape = new Vector4(p.Radius, k, p.Angle, p.Cell + 64f * (int)p.Sheet), Axis = new Vector4(p.Axis.x, p.Axis.y, p.Axis.z, p.Sheet == PuffSheet.Dust ? 0.55f : 0.35f) });
        }
    }
}
