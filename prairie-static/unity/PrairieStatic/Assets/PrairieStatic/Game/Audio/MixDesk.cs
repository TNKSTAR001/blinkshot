using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Fits 90 dB of weather into a phone. The desk follows the ear: it adapts at once to something loud and takes seconds to recover, so a roar buries
    /// what is around it and the prairie comes back slowly after a close strike. Loudness is computed from what is known about every clip instead
    /// of being measured afterwards, which lets the limiter act before the peak and not after it.
    /// </summary>
    internal sealed class MixDesk
    {
        /// <summary>The loudest thing in the game in dB(A) and what it comes out at, LUFS. Quieter scenes follow at Slope dB per dB.</summary>
        public const float TopLevel = 118f, TopLoudness = -13.5f, Slope = 0.25f;
        /// <summary>dB per dB between things heard at the same moment. Below 1 so that an engine is still there under rain.</summary>
        public const float Contrast = 0.62f;
        /// <summary>Speech sits here whatever the weather does, LUFS.</summary>
        public const float SpeechLoudness = -18.5f;
        /// <summary>Highest sample the sum may reach. Leaves room for the small error of the prediction and for lossy Bluetooth.</summary>
        public const float Ceiling = 0.84f;
        const float AttackSeconds = 0.045f, ReleaseSeconds = 1.9f, CalmLevel = 34f;

        /// <summary>Level the ears are used to, dB(A).</summary>
        public float Ear { get; private set; } = 45f;
        /// <summary>0..1 after something painfully loud: treble goes first and comes back last.</summary>
        public float Shock { get; private set; }
        /// <summary>dB taken off the world while someone speaks.</summary>
        public float Dip { get; private set; }
        public float Limiter { get; private set; } = 1f;
        /// <summary>For the record: expected loudness of the world alone (LUFS) and expected peak before the limiter.</summary>
        public float WorldLoudness { get; private set; } = -60f; public float ExpectedPeak { get; private set; }
        float _speech;

        /// <summary>Loudness of a scene, or of a single thing, that measures this many dB(A).</summary>
        public static float Programme(float level) => TopLoudness + Slope * (Mathf.Max(level, CalmLevel) - TopLevel);

        /// <summary>power: sum over everything that sounds or is about to, as 10^(dB/10). loudest: the single loudest one-shot starting now, dB(A).</summary>
        public void Listen(float power, float loudest, float dt)
        {
            float now = Mathf.Max(CalmLevel, Db.FromPower(power)); Ear += (now - Ear) * Conv.Follow(dt, now > Ear ? AttackSeconds : ReleaseSeconds);
            Shock = Mathf.Max(Shock * Mathf.Exp(-dt / 1.25f), Mathf.Clamp01((loudest - 106f) / 14f));
        }
        /// <summary>Loudness this thing should have in the mix, LUFS.</summary>
        public float Place(float heard) => heard > Ear ? Programme(heard) : Programme(Ear) + Contrast * (heard - Ear);
        /// <summary>Corner frequency that dazed ears still follow.</summary>
        public float Dull(float cutoff) => Shock < 0.02f ? cutoff : Mathf.Min(cutoff, 16000f * Mathf.Exp(-3.0f * Shock));

        /// <summary>speaking: someone is talking on the radio. world: summed 10^(LUFS/10) of everything else.</summary>
        public void Balance(bool speaking, float world, float dt)
        {
            WorldLoudness = Db.FromPower(world); _speech += ((speaking ? 1f : 0f) - _speech) * Conv.Follow(dt, speaking ? 0.09f : 0.45f);
            // Always a small step back, and as much as it takes to keep the voice 5 LU clear, up to 8 dB.
            Dip = _speech * Mathf.Clamp(WorldLoudness - (SpeechLoudness - 5f), 1.5f, 8f);
        }
        /// <summary>loudest: highest single peak on one side; rest: RMS of everything else on that side. Uncorrelated sounds pile up like noise, whose peaks reach about 3.3 times the RMS.</summary>
        public void Limit(float loudest, float rest, float dt)
        {
            ExpectedPeak = loudest + 3.3f * rest; float wanted = ExpectedPeak > Ceiling ? Ceiling / ExpectedPeak : 1f; Limiter = wanted < Limiter ? wanted : Mathf.Min(wanted, Limiter + (1f - Limiter) * Conv.Follow(dt, 0.35f) + 0.002f);
        }
        public void Rest() { Ear = 45f; Shock = 0f; Dip = 0f; Limiter = 1f; _speech = 0f; WorldLoudness = -60f; }

        /// <summary>Slider position to dB. Half way sounds about half as loud.</summary>
        public static float Slider(float v) => v <= 0.004f ? Db.Silent : 40f * Mathf.Log10(Mathf.Clamp01(v)) * 0.72f;
    }
}
