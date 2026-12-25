using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// How a flash unfolds in time, worked out from its seed: strokes, the continuing current that may follow the last one, light, and the
    /// heat it can leave in fuel. Everything here is a pure function of the flash, so views, replay and the ignition code agree.
    /// Distributions follow published summaries of ground flashes (three to five strokes, geometric-mean interval 60 ms, about 30 % of
    /// negative and most positive flashes with a continuing current longer than 40 ms).
    /// </summary>
    public static class FlashWaveform
    {
        /// <summary>How long a return stroke itself stays bright, s. Duration beyond the last stroke plus this is continuing current.</summary>
        public const float StrokeTail = 0.03f;
        /// <summary>CellId of flashes started by ILightning.Trigger instead of a storm.</summary>
        public const int TriggeredCell = -1;

        /// <summary>Fills Strokes, S0..S5 and Duration from Seed, Kind, Positive and CellId.</summary>
        public static void Shape(ref LightningFlash f)
        {
            float gap, spread; int n; float tail = StrokeTail;
            switch (f.Kind)
            {
                case FlashKind.CloudToGround:
                {
                    float u = U(f, 1);
                    if (f.Positive) n = u < 0.84f ? 1 : 2; else n = u < 0.20f ? 1 : u < 0.44f ? 2 : u < 0.68f ? 3 : u < 0.86f ? 4 : 5;
                    gap = 0.06f; spread = 0.55f; tail += ContinuingDraw(f); break;
                }
                // cloud flashes flicker through recoil pulses instead of return strokes
                case FlashKind.AnvilCrawler: n = 4 + (int)(U(f, 1) * 2.999f); gap = 0.30f; spread = 0.45f; tail += 0.25f + 0.5f * U(f, 2); break;
                case FlashKind.CloudToCloud: n = 2 + (int)(U(f, 1) * 3.999f); gap = 0.11f; spread = 0.5f; tail += 0.10f; break;
                default: n = 2 + (int)(U(f, 1) * 4.999f); gap = 0.08f; spread = 0.6f; tail += 0.08f; break;
            }
            f.Strokes = n; float t = 0f; f.S0 = 0f; f.S1 = f.S2 = f.S3 = f.S4 = f.S5 = 0f;
            for (int i = 1; i < n; i++) { t += MathX.Clamp(gap * MathF.Exp(spread * Normal(f, (uint)(10 + i))), 0.4f * gap, 4.2f * gap); SetOffset(ref f, i, t); }
            f.Duration = t + tail;
        }

        static float ContinuingDraw(in LightningFlash f)
        {
            float pick = U(f, 3), length = -MathF.Log(1f - 0.999f * U(f, 4));
            // Flashes set off on purpose behave like rocket-triggered lightning, which always carries an initial continuous current
            // (order 100 A for a few hundred ms). That also makes a demonstration strike a fair test of the fuel, not of luck.
            if (f.CellId == TriggeredCell) return 0.16f + 0.20f * U(f, 4);
            if (f.Positive) return pick < 0.85f ? MathF.Min(0.70f, 0.06f + 0.16f * length) : 0f;
            return pick < 0.30f ? MathF.Min(0.50f, 0.045f + 0.11f * length) : 0f;
        }

        static void SetOffset(ref LightningFlash f, int i, float v) { switch (i) { case 0: f.S0 = v; break; case 1: f.S1 = v; break; case 2: f.S2 = v; break; case 3: f.S3 = v; break; case 4: f.S4 = v; break; default: f.S5 = v; break; } }

        /// <summary>Seconds of continuing current after the last stroke of a ground flash; 0 for most negative flashes and all cloud flashes.</summary>
        public static float ContinuingCurrent(in LightningFlash f) =>
            f.Kind != FlashKind.CloudToGround || f.Strokes < 1 ? 0f : MathF.Max(0f, f.Duration - f.StrokeOffset(f.Strokes - 1) - StrokeTail);

        /// <summary>
        /// Heat a ground flash can put into fuel, as the energy score used by IFire.TryIgnite. 1 is about a 30 kA stroke followed by 70 ms of
        /// continuing current. Return strokes are violent but last tens of microseconds and mostly blow fuel apart; it is the slow current,
        /// a hundred amperes for a tenth of a second or more, that sets things alight.
        /// </summary>
        public static float IgnitionEnergy(in LightningFlash f)
        {
            if (f.Kind != FlashKind.CloudToGround) return 0f;
            float strokes = 0.32f * MathF.Sqrt(MathX.Clamp(MathF.Abs(f.PeakCurrentKa), 2f, 300f) / 30f) * (1f + 0.08f * Math.Max(0, f.Strokes - 1));
            float cc = ContinuingCurrent(f); return MathF.Min(4.5f, strokes + 0.85f * MathF.Pow(cc / 0.1f, 0.6f) * (f.Positive ? 1.25f : 1f) * (cc > 0f ? 1f : 0f));
        }

        /// <summary>
        /// Light of the whole flash relative to a 30 kA first stroke. Each stroke jumps to full light and fades over a few tens of ms (the cloud
        /// scatters and stretches the pulse), a continuing current glows and flutters between and after them, then the channel cools.
        /// </summary>
        public static float Brightness(in LightningFlash f, double time)
        {
            float t = (float)(time - f.Time); if (!(t >= 0f) || t > f.Duration + 0.4f) return 0f;
            float size = MathX.Clamp(MathF.Pow(MathX.Clamp(MathF.Abs(f.PeakCurrentKa), 2f, 300f) / 30f, 0.35f), 0.55f, 1.7f), b = 0f;
            bool ground = f.Kind == FlashKind.CloudToGround; float cloud = f.Kind == FlashKind.AnvilCrawler ? 0.42f : f.Kind == FlashKind.CloudToCloud ? 0.62f : 0.5f;
            int n = MathX.Clamp(f.Strokes, 1, 6);
            for (int i = 0; i < n; i++)
            {
                float s = t - f.StrokeOffset(i); if (s < 0f) break;
                float peak = i == 0 ? 1f : 0.38f + 0.5f * U(f, (uint)(40 + i)); // later strokes carry roughly half the current of the first
                // held for most of a 60 Hz frame so a stroke is never missed between two frames
                float decay = s < 0.012f ? 1f : 0.72f * MathF.Exp(-(s - 0.012f) / 0.02f) + 0.28f * MathF.Exp(-(s - 0.012f) / 0.07f); b += peak * decay;
            }
            float last = f.StrokeOffset(n - 1);
            if (ground)
            {
                float cc = ContinuingCurrent(f);
                if (cc > 0f && t > last)
                {
                    // M-components: brief surges riding on the continuing current
                    float flutter = 1f + 1.1f * MathF.Max(0f, SimNoise.Time1((t - last) * 38f, f.Seed)); float off = t - (last + StrokeTail + cc);
                    b += 0.24f * flutter * (off <= 0f ? 1f : MathF.Exp(-off / 0.045f));
                }
            }
            else
            {
                // cloud discharge: steady leader light under the pulses, rising and dying away
                float x = t / MathF.Max(0.05f, f.Duration), envelope = MathX.SmoothStep(0f, 0.12f, x) * (1f - MathX.SmoothStep(0.8f, 1.25f, x));
                b = b * cloud + 0.22f * envelope * (1f + 0.7f * SimNoise.Time1(t * 17f, f.Seed ^ 0x51u));
            }
            return MathF.Max(0f, b * size * (1f - MathX.SmoothStep(f.Duration + 0.2f, f.Duration + 0.4f, t)));
        }

        static float U(in LightningFlash f, uint k) => SimRandom.Value01(f.Seed, k);
        static float Normal(in LightningFlash f, uint k) => MathF.Sqrt(-2f * MathF.Log(1f - 0.999999f * U(f, k * 2u + 100u))) * MathF.Cos(MathX.TwoPi * U(f, k * 2u + 101u));
    }
}
