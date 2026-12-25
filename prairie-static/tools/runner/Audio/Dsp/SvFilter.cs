using System;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>
    /// Second-order state-variable filter (trapezoidal integration). It stays stable and silent of clicks while its cutoff moves every few samples,
    /// which a plain biquad does not; that matters because the game sweeps cutoffs constantly (doors, shelter, distance). Switching it in or out is a short
    /// crossfade with the untouched signal, so neither the state it starts from nor the state it leaves behind is ever heard.
    /// </summary>
    public struct SvFilter
    {
        float ic1, ic2;
        float logHz;        // smoothed cutoff, log2 of hertz; 0 means never used
        float q, mix;       // mix: 0 untouched, 1 filtered
        const int Chunk = 32;
        const float SwitchSeconds = 0.012f;

        /// <summary>A sound that begins with the filter on starts fully filtered. One that gets it later fades it in.</summary>
        public void Reset(bool active) { ic1 = ic2 = 0; logHz = 0; mix = active ? 1f : 0f; }

        /// <summary>Runs the filter in place. Returns false when the filter has faded out and can be skipped next time.</summary>
        public unsafe bool Run(float* x, int n, bool highPass, bool enabled, float cutoffHz, float resonance, int rate)
        {
            float target = MathF.Log2(Math.Clamp(cutoffHz, 10f, rate * 0.46f)), goalQ = Math.Clamp(resonance, 0.1f, 10f) * 0.70710678f;
            if (logHz == 0) { logHz = target; q = goalQ; } else if (!enabled) { target = logHz; goalQ = q; }
            // About 12 ms to settle; fast enough for a slammed door, slow enough to be silent.
            float ease = 1f - MathF.Exp(-Chunk / (0.004f * rate)), rise = (enabled ? 1f : -1f) / (SwitchSeconds * rate), m = mix;
            for (int i = 0; i < n; i += Chunk)
            {
                logHz += (target - logHz) * ease; q += (goalQ - q) * ease;
                float g = MathF.Tan(MathF.PI * MathF.Exp(logHz * 0.69314718f) / rate), k = 1f / q;
                float a1 = 1f / (1f + g * (g + k)), a2 = g * a1, a3 = g * a2;
                int e = Math.Min(n, i + Chunk);
                float c1 = ic1, c2 = ic2;
                if (enabled && m >= 1f)
                {
                    if (highPass)
                        for (int j = i; j < e; j++)
                        {
                            float v0 = x[j], v3 = v0 - c2, v1 = a1 * c1 + a2 * v3, v2 = c2 + a2 * c1 + a3 * v3;
                            c1 = 2f * v1 - c1; c2 = 2f * v2 - c2; x[j] = v0 - k * v1 - v2;
                        }
                    else
                        for (int j = i; j < e; j++)
                        {
                            float v3 = x[j] - c2, v1 = a1 * c1 + a2 * v3, v2 = c2 + a2 * c1 + a3 * v3;
                            c1 = 2f * v1 - c1; c2 = 2f * v2 - c2; x[j] = v2;
                        }
                }
                else
                    for (int j = i; j < e; j++)
                    {
                        float v0 = x[j], v3 = v0 - c2, v1 = a1 * c1 + a2 * v3, v2 = c2 + a2 * c1 + a3 * v3;
                        c1 = 2f * v1 - c1; c2 = 2f * v2 - c2;
                        // Smoothstep has no corner at either end of the fade.
                        m = Math.Clamp(m + rise, 0f, 1f); x[j] = v0 + ((highPass ? v0 - k * v1 - v2 : v2) - v0) * (m * m * (3f - 2f * m));
                    }
                // Denormals cost a lot on some cores.
                ic1 = MathF.Abs(c1) < 1e-15f ? 0 : c1; ic2 = MathF.Abs(c2) < 1e-15f ? 0 : c2;
            }
            mix = m; if (enabled || m > 0f) return true;
            Reset(false); return false;
        }
    }
}
