using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// PCG32 with named streams. Every system draws from its own stream so adding a draw in one system never
    /// disturbs another. Never use System.Random, wall-clock time or hash-code ordering inside the simulation.
    /// </summary>
    [Serializable]
    public sealed class SimRandom
    {
        public ulong State; public ulong Increment;
        public SimRandom(ulong seed, ulong stream) { Reseed(seed, stream); }
        public static SimRandom ForStream(ulong seed, string stream) => new SimRandom(seed, Hash64(stream));
        public void Reseed(ulong seed, ulong stream) { State = 0; Increment = (stream << 1) | 1UL; NextUInt(); unchecked { State += seed; } NextUInt(); }
        public static ulong Hash64(string s) { ulong h = 14695981039346656037UL; for (int i = 0; i < s.Length; i++) { h ^= s[i]; unchecked { h *= 1099511628211UL; } } return h; }
        public static uint Hash32(uint x) { unchecked { x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16; } return x; }
        public static uint Combine(uint a, uint b) { unchecked { return Hash32(a * 0x9E3779B9U + b + 0x7F4A7C15U); } }
        /// <summary>Stateless uniform [0,1) from integer keys; use for per-entity variation that must not depend on call order.</summary>
        public static float Value01(uint a, uint b) => Combine(a, b) * (1f / 4294967296f);

        public uint NextUInt()
        {
            ulong old = State; unchecked { State = old * 6364136223846793005UL + Increment; }
            uint x = (uint)(((old >> 18) ^ old) >> 27); int r = (int)(old >> 59);
            return (x >> r) | (x << ((-r) & 31));
        }
        /// <summary>Uniform [0,1).</summary>
        public float Next01() => (NextUInt() >> 8) * (1f / 16777216f);
        public float Range(float lo, float hi) => lo + (hi - lo) * Next01();
        /// <summary>Integer in [lo, hiExclusive).</summary>
        public int Range(int lo, int hiExclusive) => hiExclusive <= lo ? lo : lo + (int)(NextUInt() % (uint)(hiExclusive - lo));
        public bool Chance(float p) => Next01() < p;
        public float Gaussian() { float u = 1f - Next01(), v = Next01(); return MathF.Sqrt(-2f * MathF.Log(u)) * MathF.Cos(MathX.TwoPi * v); }
        public float Gaussian(float mean, float sd) => mean + sd * Gaussian();
        public float LogNormal(float median, float sigma) => median * MathF.Exp(sigma * Gaussian());
        public float Exponential(float mean) => -mean * MathF.Log(1f - Next01());
        public float Sign() => (NextUInt() & 1) == 0 ? -1f : 1f;
        public Vec2 InsideUnitCircle() { float a = Next01() * MathX.TwoPi, r = MathF.Sqrt(Next01()); return new Vec2(MathF.Cos(a) * r, MathF.Sin(a) * r); }
        public Vec3 OnUnitSphere() { float z = Range(-1f, 1f), a = Next01() * MathX.TwoPi, r = MathF.Sqrt(MathF.Max(0f, 1f - z * z)); return new Vec3(r * MathF.Cos(a), z, r * MathF.Sin(a)); }
    }
}
