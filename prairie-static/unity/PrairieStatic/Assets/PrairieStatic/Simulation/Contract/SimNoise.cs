using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Deterministic, continuous noise. Results depend only on the arguments. Time may be a double: the lattice
    /// index is split off in double precision so long sessions keep smooth motion.
    /// All gradient functions return roughly [-1, 1] with zero mean.
    /// </summary>
    public static class SimNoise
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static int FastFloor(float x) { int i = (int)x; return x < i ? i - 1 : i; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint H(int x, int y, int z, uint seed)
        {
            unchecked
            {
                uint h = seed ^ ((uint)x * 0x8DA6B343U) ^ ((uint)y * 0xD8163841U) ^ ((uint)z * 0xCB1AB31FU);
                h ^= h >> 13; h *= 0x5BD1E995U; h ^= h >> 15; return h;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Grad3(uint h, float x, float y, float z)
        {
            uint c = h & 15; float u = c < 8 ? x : y, v = c < 4 ? y : (c == 12 || c == 14 ? x : z);
            return ((c & 1) == 0 ? u : -u) + ((c & 2) == 0 ? v : -v);
        }
        /// <summary>1D band-limited noise over time, about one swing per unit of t.</summary>
        public static float Time1(double t, uint seed)
        {
            double f = Math.Floor(t); int i = unchecked((int)(long)f); float x = (float)(t - f);
            float g0 = ((H(i, 0, 0, seed) & 0xFFFF) / 32767.5f - 1f), g1 = ((H(i + 1, 0, 0, seed) & 0xFFFF) / 32767.5f - 1f);
            return MathX.Lerp(g0 * x, g1 * (x - 1f), Fade(x)) * 2.2f;
        }
        public static float Perlin2(float x, float y, uint seed)
        {
            int xi = FastFloor(x), yi = FastFloor(y); float xf = x - xi, yf = y - yi, u = Fade(xf), v = Fade(yf);
            float a = MathX.Lerp(Grad2(H(xi, yi, 0, seed), xf, yf), Grad2(H(xi + 1, yi, 0, seed), xf - 1f, yf), u);
            float b = MathX.Lerp(Grad2(H(xi, yi + 1, 0, seed), xf, yf - 1f), Grad2(H(xi + 1, yi + 1, 0, seed), xf - 1f, yf - 1f), u);
            return MathX.Lerp(a, b, v) * 1.42f;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Grad2(uint h, float x, float y)
        {
            switch (h & 7)
            {
                case 0: return (x + y) * 0.7071f; case 1: return (x - y) * 0.7071f; case 2: return (-x + y) * 0.7071f; case 3: return (-x - y) * 0.7071f;
                case 4: return x; case 5: return -x; case 6: return y; default: return -y;
            }
        }
        public static float Perlin3(float x, float y, float z, uint seed)
        {
            int xi = FastFloor(x), yi = FastFloor(y), zi = FastFloor(z);
            float xf = x - xi, yf = y - yi, zf = z - zi, u = Fade(xf), v = Fade(yf), w = Fade(zf);
            float x00 = MathX.Lerp(Grad3(H(xi, yi, zi, seed), xf, yf, zf), Grad3(H(xi + 1, yi, zi, seed), xf - 1f, yf, zf), u);
            float x10 = MathX.Lerp(Grad3(H(xi, yi + 1, zi, seed), xf, yf - 1f, zf), Grad3(H(xi + 1, yi + 1, zi, seed), xf - 1f, yf - 1f, zf), u);
            float x01 = MathX.Lerp(Grad3(H(xi, yi, zi + 1, seed), xf, yf, zf - 1f), Grad3(H(xi + 1, yi, zi + 1, seed), xf - 1f, yf, zf - 1f), u);
            float x11 = MathX.Lerp(Grad3(H(xi, yi + 1, zi + 1, seed), xf, yf - 1f, zf - 1f), Grad3(H(xi + 1, yi + 1, zi + 1, seed), xf - 1f, yf - 1f, zf - 1f), u);
            return MathX.Lerp(MathX.Lerp(x00, x10, v), MathX.Lerp(x01, x11, v), w) * 1.05f;
        }
        public static float Fbm2(float x, float y, int octaves, uint seed, float gain = 0.5f, float lacunarity = 2.03f)
        {
            float s = 0f, a = 1f, n = 0f; for (int i = 0; i < octaves; i++) { s += a * Perlin2(x, y, seed + (uint)i * 101U); n += a; a *= gain; x *= lacunarity; y *= lacunarity; } return s / n;
        }
        public static float Fbm3(float x, float y, float z, int octaves, uint seed, float gain = 0.5f, float lacunarity = 2.03f)
        {
            float s = 0f, a = 1f, n = 0f; for (int i = 0; i < octaves; i++) { s += a * Perlin3(x, y, z, seed + (uint)i * 101U); n += a; a *= gain; x *= lacunarity; y *= lacunarity; z *= lacunarity; } return s / n;
        }
        /// <summary>Smooth 2D wander over time: two decorrelated Time1 channels.</summary>
        public static Vec2 Wander2(double t, uint seed) => new Vec2(Time1(t, seed), Time1(t + 37.31, seed ^ 0xA53C9E1BU));
    }

    /// <summary>Ornstein-Uhlenbeck process: zero-mean, continuous, time-correlated wander with a known relaxation time.</summary>
    [Serializable]
    public struct OuProcess
    {
        public float Value;
        public float Step(float dt, float tau, float sigma, SimRandom rng)
        {
            float k = MathF.Exp(-dt / tau); Value = Value * k + sigma * MathF.Sqrt(1f - k * k) * rng.Gaussian(); return Value;
        }
    }

    /// <summary>Second-order follower. Keeps position and velocity continuous when its target or gains change.</summary>
    [Serializable]
    public struct Spring1
    {
        public float Value, Velocity;
        public Spring1(float value) { Value = value; Velocity = 0f; }
        /// <param name="omega">Natural frequency, rad/s.</param><param name="zeta">Damping ratio, 1 = critical.</param>
        public float Step(float target, float omega, float zeta, float dt)
        {
            // implicit integration, stable for any dt
            float f = 1f + 2f * dt * zeta * omega, oo = omega * omega, hoo = dt * oo, hhoo = dt * hoo, det = 1f / (f + hhoo);
            float x = (f * Value + dt * Velocity + hhoo * target) * det, v = (Velocity + hoo * (target - Value)) * det; Value = x; Velocity = v; return x;
        }
    }
    [Serializable]
    public struct Spring3
    {
        public Vec3 Value, Velocity;
        public Spring3(Vec3 value) { Value = value; Velocity = Vec3.Zero; }
        public Vec3 Step(Vec3 target, float omega, float zeta, float dt)
        {
            float f = 1f + 2f * dt * zeta * omega, oo = omega * omega, hoo = dt * oo, hhoo = dt * hoo, det = 1f / (f + hhoo);
            Vec3 x = (Value * f + Velocity * dt + target * hhoo) * det, v = (Velocity + (target - Value) * hoo) * det; Value = x; Velocity = v; return x;
        }
    }
}
