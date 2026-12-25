using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// How bright an electric arc may be from moment to moment. A real arc on a 60 Hz line flickers far faster than is safe to put on a whole screen, so
    /// the light surges at most MaxPerSecond times and only trembles by a few percent in between. With reduced motion it does not move at all.
    /// </summary>
    public static class SparkPulse
    {
        /// <summary>Photosensitivity guidance allows three flashes in any one second. Surges are kept to 2.6 so that two things flashing side by side still pass.</summary>
        public const float MaxPerSecond = 2.6f; const float Slot = 1f / MaxPerSecond;

        /// <summary>0..1 level of an arc. Depends only on its identity and the time.</summary>
        public static float Arc(uint seed, double time, bool still)
        {
            if (still) return 0.72f; double at = time / Slot; long n = (long)System.Math.Floor(at); float t = (float)(at - n) * Slot, power = 0.55f + 0.45f * SimRandom.Value01(seed, (uint)n);
            // Every slot has one surge at its start: a quick rise, then a fall to a plateau that lies above 60 % of it.
            float last = 0.55f + 0.45f * SimRandom.Value01(seed, (uint)(n - 1)), rest = 0.62f * last, up = Mathf.Clamp01(t / 0.03f), level = Mathf.Lerp(rest, power, up); if (t > 0.03f) level = power * (0.62f + 0.38f * Mathf.Exp(-(t - 0.03f) / 0.09f)); return level * (0.97f + 0.03f * SimNoise.Time1(time * 31.0, seed));
        }

        /// <summary>A transformer bank going: a few surges, each no closer than a slot to the last, over a glow that dies away. 0 after about 3 s.</summary>
        public static float Blow(uint seed, float age, bool still)
        {
            if (age < 0f || age > 3.4f) return 0f; float glow = Mathf.Exp(-age / 0.55f); if (still) return Mathf.Min(1f, age / 0.12f) * Mathf.Exp(-age / 0.9f); float level = Mathf.Min(1f, age / 0.025f) * Mathf.Max(glow, 0.0f);
            for (uint i = 1; i < 4; i++) { float start = i * Slot * (1.05f + 0.35f * SimRandom.Value01(seed, i)); if (age >= start) level = Mathf.Max(level, (0.95f - 0.2f * i) * Mathf.Min(1f, (age - start) / 0.03f) * Mathf.Exp(-(age - start) / 0.33f)); } return level;
        }
    }
}
