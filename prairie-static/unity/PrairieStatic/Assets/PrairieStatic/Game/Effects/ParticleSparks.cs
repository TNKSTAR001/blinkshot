using System.Runtime.InteropServices;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    /// <summary>One glowing drop: molten aluminium from a burnt wire, an ember, a spark off steel.</summary>
    public struct Spark
    {
        public Vector3 Position, Velocity;
        /// <summary>Radius m; temperature K, which sets colour and brightness; kelvin lost per second; how fast air takes hold, 1/s; share of speed kept in a bounce.</summary>
        public float Radius, Heat, Cooling, Drag, Bounce, Age, Life, Ground, Lift; public byte Bounces; public bool Crackles;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SparkVertex
    {
        public Vector3 Centre; public Color32 Color;
        /// <summary>xyz from the head to the tail of the streak, w radius m.</summary>
        public Vector4 Tail;
        /// <summary>x brightness in scene units, y look (0 streak, 1 soft glow in the air, 2 arc piece), z softness against solid things m, w seed.</summary>
        public Vector4 Look;
        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4)
        };
    }

    /// <summary>Everything that glows by itself and flies: thrown, falling, bouncing, cooling.</summary>
    public sealed class ParticleSparks
    {
        readonly Spark[] _s; int _count; uint _frame, _born; public ParticleSparks(int capacity) { _s = new Spark[capacity]; }
        public int Count => _count;
        public int Capacity => _s.Length;
        public ref Spark this[int i] => ref _s[i];
        public void Clear() => _count = 0;

        public ref Spark Add()
        {
            int at = _count; _born++; if (_count < _s.Length) _count++; else at = (int)(SimRandom.Combine(_born, 77u) % (uint)_s.Length);
            _s[at] = new Spark { Radius = 0.004f, Heat = 2400f, Cooling = 900f, Drag = 0.5f, Bounce = 0.35f, Life = 3f, Ground = float.NaN }; return ref _s[at];
        }

        public void Step(float dt, ParticleWind wind, ITerrain terrain)
        {
            _frame++; int i = 0;
            while (i < _count)
            {
                ref Spark s = ref _s[i]; s.Age += dt; s.Heat -= s.Cooling * dt; if (s.Age >= s.Life || s.Heat < 850f) { s = _s[--_count]; continue; }
                if (float.IsNaN(s.Ground) || ((uint)i + _frame) % 5 == 0) s.Ground = terrain.Height(s.Position.x, s.Position.z);
                Vector3 air = wind.At(s.Position, s.Position.y - s.Ground); float k = 1f - Mathf.Exp(-s.Drag * dt); s.Velocity += (air - s.Velocity) * k; s.Velocity.y += (s.Lift - 9.81f) * dt; s.Position += s.Velocity * dt;
                if (s.Position.y < s.Ground + s.Radius)
                {
                    // A drop splashes smaller at each touch and loses heat to the ground.
                    s.Position.y = s.Ground + s.Radius; s.Velocity.y = -s.Velocity.y * s.Bounce; s.Velocity.x *= 0.6f; s.Velocity.z *= 0.6f; s.Heat -= 130f; if (++s.Bounces > 3) { s.Velocity.y = 0f; s.Cooling *= 1.6f; }
                }
                i++;
            }
        }

        public void Write(in ParticleView view, float shutter, ParticleBatch<SparkVertex> batch)
        {
            for (int i = 0; i < _count; i++)
            {
                ref Spark s = ref _s[i]; if (view.Depth(s.Position, 1f) < 0f) continue; Vector3 tail = s.Velocity * -shutter; float glow = Radiance(s.Heat), fade = Mathf.Min(1f, (s.Life - s.Age) * 4f); if (s.Crackles) glow *= 0.6f + 0.8f * SimRandom.Value01((uint)i * 31u + 7u, _frame / 3u);
                batch.Add(new SparkVertex { Centre = s.Position, Color = Pack(HeatColor(s.Heat)), Tail = new Vector4(tail.x, tail.y, tail.z, s.Radius), Look = new Vector4(glow * fade, 0f, 0f, 0f) });
            }
        }

        /// <summary>Colour of glowing matter, brightest channel 1. Fitted to a black body between 900 and 6500 K.</summary>
        public static Color HeatColor(float kelvin)
        {
            float t = kelvin / 1000f; float g = Mathf.Clamp01(-0.155f + 0.29f * t - 0.0235f * t * t + 0.0004f * t * t * t), b = t < 1.9f ? 0f : Mathf.Clamp01(-0.43f + 0.262f * t - 0.0085f * t * t); return new Color(1f, g, b);
        }
        /// <summary>Luminance of a hot surface in scene units: Wien's law through the melting point of platinum, eased above it so that arcs stay within what a picture can hold.</summary>
        public static float Radiance(float kelvin)
        {
            float l = 600f * Mathf.Exp(-25900f * (1f / Mathf.Max(500f, kelvin) - 1f / 2042f)); return l / (1f + l / 1800f);
        }
        public static Color32 Pack(Color c) => ParticleTint.Pack(c);
    }
}
