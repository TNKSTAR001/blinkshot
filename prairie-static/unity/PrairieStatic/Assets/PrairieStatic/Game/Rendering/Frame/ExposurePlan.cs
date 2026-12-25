using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>
    /// What the camera operator was told for this frame. The measuring itself happens on the GPU (PostExposure.shader), so nothing is ever read back. Exposure is a plain factor on scene light;
    /// a grey of 0.18 after that factor stays 0.18 on the display.
    /// </summary>
    public struct ExposurePlan
    {
        /// <summary>Exposure for a frame whose typical brightness is Reference, and how much of a change of brightness is followed: 0 never moves, 1 makes every scene equally bright.</summary>
        public float Base, Reference, Follow;
        /// <summary>Displayed level the brightest part of the frame may reach before the exposure gives way to it.</summary>
        public float Highlight;
        public float Min, Max;
        /// <summary>0 weighs the frame evenly, 1 looks out of the window and ignores the dark cab round it.</summary>
        public float Outward;
        /// <summary>Factor on the result, after everything else.</summary>
        public float Gain;
        /// <summary>Time constants for closing down and opening up, s.</summary>
        public float Close, Open;
        /// <summary>Largest sudden brightening let through, as a factor on the last second's mean.</summary>
        public float FlashLimit;
        /// <summary>Above 0: this exposure and no metering.</summary>
        public float Fixed;
        /// <summary>The picture was cut: start with the right exposure instead of moving toward it.</summary>
        public bool Cut;

        public static ExposurePlan Outdoors => new ExposurePlan { Base = 1.25f, Reference = 0.1f, Follow = 0.62f, Highlight = 5.5f, Min = 0.12f, Max = 48f, Outward = 0f, Gain = 1f, Close = 1.1f, Open = 2.8f, FlashLimit = 8f };

        /// <summary>
        /// Settings of a real camera to an exposure. The default settings (f/5.6, 1/125 s, ISO 400: EV 9.9) are right for a scene of brightness Reference, and a meter pointed at a scene of
        /// brightness L should therefore read log2(10400 L).
        /// </summary>
        public static float FromPhoto(in PhotoSettings p) => 1225f * Mathf.Pow(2f, p.ExposureBias) * Mathf.Max(p.Shutter, 1e-5f) * Mathf.Max(p.Iso, 1f) / (100f * Mathf.Max(p.Aperture * p.Aperture, 0.25f));
        /// <summary>EV100 at which a camera would expose a scene of this brightness (scene units) normally.</summary>
        public static float MeterReading(float brightness) => Mathf.Log(10400f * Mathf.Max(brightness, 1e-6f), 2f);
    }
}
