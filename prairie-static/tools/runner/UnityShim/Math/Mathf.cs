using System;
using System.Runtime.CompilerServices;

namespace UnityEngine
{
    /// <summary>Single-precision math helpers with Unity's names and edge-case behaviour.</summary>
    public struct Mathf
    {
        public const float PI = 3.14159265358979f;
        public const float Infinity = float.PositiveInfinity;
        public const float NegativeInfinity = float.NegativeInfinity;
        public const float Deg2Rad = PI * 2f / 360f;
        public const float Rad2Deg = 1f / Deg2Rad;
        /// <summary>Smallest denormal, or the smallest normal on hardware that flushes denormals to zero.</summary>
        public static readonly float Epsilon = float.Epsilon == 0f ? 1.17549435E-38f : float.Epsilon;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Sin(float f) => MathF.Sin(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Cos(float f) => MathF.Cos(f);
        public static float Tan(float f) => MathF.Tan(f);
        public static float Asin(float f) => MathF.Asin(f);
        public static float Acos(float f) => MathF.Acos(f);
        public static float Atan(float f) => MathF.Atan(f);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Sqrt(float f) => MathF.Sqrt(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Abs(float f) => MathF.Abs(f);
        public static int Abs(int value) => Math.Abs(value);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Min(float a, float b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Min(int a, int b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Max(float a, float b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(params float[] values) { if (values.Length == 0) return 0f; float m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] < m) m = values[i]; return m; }
        public static int Min(params int[] values) { if (values.Length == 0) return 0; int m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] < m) m = values[i]; return m; }
        public static float Max(params float[] values) { if (values.Length == 0) return 0f; float m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] > m) m = values[i]; return m; }
        public static int Max(params int[] values) { if (values.Length == 0) return 0; int m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] > m) m = values[i]; return m; }
        public static float Pow(float f, float p) => MathF.Pow(f, p);
        public static float Exp(float power) => MathF.Exp(power);
        public static float Log(float f, float p) => MathF.Log(f, p);
        public static float Log(float f) => MathF.Log(f);
        public static float Log10(float f) => MathF.Log10(f);
        public static float Ceil(float f) => MathF.Ceiling(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Floor(float f) => MathF.Floor(f);
        /// <summary>Halves round to the even neighbour, as in Unity.</summary>
        public static float Round(float f) => MathF.Round(f);
        public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
        public static int FloorToInt(float f) => (int)MathF.Floor(f);
        public static int RoundToInt(float f) => (int)MathF.Round(f);
        /// <summary>1 for zero and positive values, -1 for negative ones.</summary>
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;

        public static float LerpAngle(float a, float b, float t)
        {
            float delta = Repeat(b - a, 360f); if (delta > 180f) delta -= 360f;
            return a + delta * Clamp01(t);
        }

        public static float MoveTowards(float current, float target, float maxDelta)
            => Abs(target - current) <= maxDelta ? target : current + Sign(target - current) * maxDelta;

        public static float MoveTowardsAngle(float current, float target, float maxDelta)
        {
            float delta = DeltaAngle(current, target);
            if (-maxDelta < delta && delta < maxDelta) return target;
            return MoveTowards(current, current + delta, maxDelta);
        }

        public static float SmoothStep(float from, float to, float t)
        {
            t = Clamp01(t); t = t * t * (3f - 2f * t);
            return to * t + from * (1f - t);
        }

        public static float Gamma(float value, float absmax, float gamma)
        {
            bool negative = value < 0f; float magnitude = Abs(value);
            if (magnitude > absmax) return negative ? -magnitude : magnitude;
            float result = Pow(magnitude / absmax, gamma) * absmax;
            return negative ? -result : result;
        }

        /// <summary>Equal within about six significant digits, or within a few denormals of zero.</summary>
        public static bool Approximately(float a, float b)
            => Abs(b - a) < Max(1E-06f * Max(Abs(a), Abs(b)), Epsilon * 8f);

        public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed)
            => SmoothDamp(current, target, ref currentVelocity, smoothTime, maxSpeed, Time.deltaTime);
        public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime)
            => SmoothDamp(current, target, ref currentVelocity, smoothTime, Infinity, Time.deltaTime);
        /// <summary>Critically damped spring toward target (Game Programming Gems 4, chapter 1.10), never overshooting.</summary>
        public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed, float deltaTime)
        {
            smoothTime = Max(0.0001f, smoothTime);
            float omega = 2f / smoothTime, x = omega * deltaTime;
            float decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float goal = target, maxChange = maxSpeed * smoothTime;
            float change = Clamp(current - target, -maxChange, maxChange);
            target = current - change;
            float temp = (currentVelocity + omega * change) * deltaTime;
            currentVelocity = (currentVelocity - omega * temp) * decay;
            float output = target + (change + temp) * decay;
            if (goal - current > 0f == output > goal) { output = goal; currentVelocity = deltaTime > 0f ? (output - goal) / deltaTime : 0f; }
            return output;
        }

        public static float SmoothDampAngle(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed)
            => SmoothDampAngle(current, target, ref currentVelocity, smoothTime, maxSpeed, Time.deltaTime);
        public static float SmoothDampAngle(float current, float target, ref float currentVelocity, float smoothTime)
            => SmoothDampAngle(current, target, ref currentVelocity, smoothTime, Infinity, Time.deltaTime);
        public static float SmoothDampAngle(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed, float deltaTime)
            => SmoothDamp(current, current + DeltaAngle(current, target), ref currentVelocity, smoothTime, maxSpeed, deltaTime);

        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0f, length);
        public static float PingPong(float t, float length) { t = Repeat(t, length * 2f); return length - Abs(t - length); }
        public static float InverseLerp(float a, float b, float value) => a != b ? Clamp01((value - a) / (b - a)) : 0f;
        public static float DeltaAngle(float current, float target)
        {
            float delta = Repeat(target - current, 360f); if (delta > 180f) delta -= 360f;
            return delta;
        }

        public static bool IsPowerOfTwo(int value) => (value & (value - 1)) == 0;
        public static int NextPowerOfTwo(int value)
        {
            value -= 1; value |= value >> 16; value |= value >> 8; value |= value >> 4; value |= value >> 2; value |= value >> 1;
            return value + 1;
        }
        public static int ClosestPowerOfTwo(int value)
        {
            int next = NextPowerOfTwo(value), previous = next >> 1;
            return value - previous < next - value ? previous : next;
        }

        /// <summary>sRGB electro-optical transfer function.</summary>
        public static float GammaToLinearSpace(float value)
        {
            if (value <= 0.04045f) return value / 12.92f;
            if (value < 1f) return Pow((value + 0.055f) / 1.055f, 2.4f);
            return value == 1f ? 1f : Pow(value, 2.2f);
        }
        /// <summary>sRGB inverse transfer function.</summary>
        public static float LinearToGammaSpace(float value)
        {
            if (value <= 0f) return 0f;
            if (value <= 0.0031308f) return 12.92f * value;
            if (value < 1f) return 1.055f * Pow(value, 0.4166667f) - 0.055f;
            return value == 1f ? 1f : Pow(value, 0.45454545f);
        }

        public static ushort FloatToHalf(float val) => BitConverter.HalfToUInt16Bits((Half)val);
        public static float HalfToFloat(ushort val) => (float)BitConverter.UInt16BitsToHalf(val);

        static readonly byte[] Permutation = BuildPermutation();
        static byte[] BuildPermutation()
        {
            var p = new byte[512]; for (int i = 0; i < 256; i++) p[i] = (byte)i;
            uint state = 0x9E3779B9u;
            for (int i = 255; i > 0; i--) { state ^= state << 13; state ^= state >> 17; state ^= state << 5; int j = (int)(state % (uint)(i + 1)); byte t = p[i]; p[i] = p[j]; p[j] = t; }
            for (int i = 0; i < 256; i++) p[i + 256] = p[i];
            return p;
        }
        static float Grad(int hash, float x, float y)
        {
            switch (hash & 7)
            {
                case 0: return x + y; case 1: return x - y; case 2: return -x + y; case 3: return -x - y;
                case 4: return x * 1.41421356f; case 5: return -x * 1.41421356f; case 6: return y * 1.41421356f; default: return -y * 1.41421356f;
            }
        }
        /// <summary>Gradient noise in about 0..1. Same character as Unity's, not the same values: never seed anything visible in a test from it.</summary>
        public static float PerlinNoise(float x, float y)
        {
            float fx = Floor(x), fy = Floor(y); int ix = (int)fx & 255, iy = (int)fy & 255; x -= fx; y -= fy;
            float u = x * x * x * (x * (x * 6f - 15f) + 10f), v = y * y * y * (y * (y * 6f - 15f) + 10f);
            int a = Permutation[ix] + iy, b = Permutation[ix + 1] + iy;
            float n = LerpUnclamped(LerpUnclamped(Grad(Permutation[a], x, y), Grad(Permutation[b], x - 1f, y), u), LerpUnclamped(Grad(Permutation[a + 1], x, y - 1f), Grad(Permutation[b + 1], x - 1f, y - 1f), u), v);
            return n * 0.5f + 0.5f;
        }
        public static float PerlinNoise1D(float x) => PerlinNoise(x, 0f);
    }
}
