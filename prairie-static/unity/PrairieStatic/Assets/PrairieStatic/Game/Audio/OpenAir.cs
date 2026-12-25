using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// What open country does to a sound on its way: the air soaks up the treble (ISO 9613-1, from temperature, humidity and pressure), soft ground
    /// eats sounds that travel low (ISO 9613-2, equation 10), and wind that grows with height bends sound up and away when it has to travel against it.
    /// </summary>
    internal sealed class OpenAir
    {
        const int Steps = 25; const float FirstStep = 6f; // metres; each step is half an octave of distance, so the table reaches 24 km
        readonly float[] _cutoff = new float[Steps]; float _temperature = float.NaN, _humidity; double _mid;
        public float Humidity => _humidity;

        public OpenAir() { SetClimate(25f, 18f, 96000f); }

        /// <summary>Air temperature and dew point in deg C, pressure in Pa. Cheap unless the air has really changed.</summary>
        public void SetClimate(float temperature, float dewpoint, float pressure)
        {
            float humidity = Mathf.Clamp(100f * Saturation(dewpoint) / Saturation(temperature), 5f, 100f);
            if (Mathf.Abs(temperature - _temperature) < 0.7f && Mathf.Abs(humidity - _humidity) < 3f) return;
            _temperature = temperature; _humidity = humidity; double t = temperature + 273.15, pa = pressure / 101325.0; _mid = Absorption(500.0, t, humidity, pa);
            for (int i = 0; i < Steps; i++)
            {
                // A two-pole low-pass has lost 6 dB at 1.32 times its corner: put that where the air has taken 6 dB over the distance.
                double d = FirstStep * System.Math.Pow(2.0, i * 0.5), lo = 40.0, hi = 40000.0;
                for (int k = 0; k < 16; k++) { double f = System.Math.Sqrt(lo * hi); if (Absorption(f, t, humidity, pa) * d > 6.0) hi = f; else lo = f; }
                _cutoff[i] = (float)System.Math.Min(22000.0, lo / 1.32);
            }
        }
        static float Saturation(float celsius) => Mathf.Exp(17.62f * celsius / (243.12f + celsius));

        /// <summary>dB per metre for a pure tone, ISO 9613-1. Temperature K, relative humidity %, pressure in atmospheres.</summary>
        internal static double Absorption(double f, double t, double humidity, double pa)
        {
            double r = t / 293.15, h = humidity * System.Math.Pow(10.0, -6.8346 * System.Math.Pow(273.16 / t, 1.261) + 4.6151) / pa;
            double oxygen = pa * (24.0 + 4.04e4 * h * (0.02 + h) / (0.391 + h)), nitrogen = pa * System.Math.Pow(r, -0.5) * (9.0 + 280.0 * h * System.Math.Exp(-4.170 * (System.Math.Pow(r, -1.0 / 3.0) - 1.0)));
            return 8.686 * f * f * (1.84e-11 / pa * System.Math.Sqrt(r) + System.Math.Pow(r, -2.5) * (0.01275 * System.Math.Exp(-2239.1 / t) / (oxygen + f * f / oxygen) + 0.1068 * System.Math.Exp(-3352.0 / t) / (nitrogen + f * f / nitrogen)));
        }

        /// <summary>Corner of the low-pass that stands for the air over this distance, Hz.</summary>
        public float Cutoff(float distance)
        {
            if (distance <= FirstStep) return _cutoff[0]; float x = Mathf.Min(Steps - 1.001f, 2.8853901f * Mathf.Log(distance / FirstStep)); int i = (int)x; return Mathf.Lerp(_cutoff[i], _cutoff[i + 1], x - i);
        }
        /// <summary>Loss of the middle register over a distance, dB.</summary>
        public float Loss(float distance) => (float)(_mid * distance);

        /// <summary>dB lost to grass and crop when both ends are low. h is the mean height of the path above the ground, m.</summary>
        public static float Ground(float distance, float h) => distance < 12f ? 0f : Mathf.Clamp(4.8f - 2f * h / distance * (17f + 300f / distance), 0f, 4.8f);

        /// <summary>
        /// dB lost because wind lifts the sound over the listener's head; negative when the wind helps. along: wind speed from the source towards the
        /// listener, m/s. Heights above ground, m. Against 10 m/s, talk between two standing people starts to vanish near 120 m, and a source high up reaches much further.
        /// </summary>
        public static float Shadow(float distance, float along, float sourceHeight, float earHeight)
        {
            if (along >= 0f) return -Mathf.Min(3f, along * 0.25f) * Mathf.Clamp01(distance / 300f);
            float edge = 120f * Mathf.Sqrt(10f / Mathf.Max(1f, -along)) * (Mathf.Sqrt(Mathf.Max(0.5f, sourceHeight)) + Mathf.Sqrt(Mathf.Max(0.5f, earHeight))) / 2.6f, past = distance / edge - 0.6f;
            return past <= 0f ? 0f : 20f * Mathf.Clamp01(-along / 3f) * (1f - Mathf.Exp(-0.8f * past));
        }

        /// <summary>Seconds by which the reflection from flat ground trails the direct sound.</summary>
        public static float ReflectionDelay(float horizontal, float sourceHeight, float earHeight)
        {
            float d2 = horizontal * horizontal, sum = sourceHeight + earHeight, diff = sourceHeight - earHeight; return (Mathf.Sqrt(d2 + sum * sum) - Mathf.Sqrt(d2 + diff * diff)) / SimConstants.SpeedOfSound;
        }

        /// <summary>
        /// What closed walls leave of the outside. open 0..1. Even a small gap lets a lot in, because the open path is added as power.
        /// Returns dB (negative) and lowers the corner frequency.
        /// </summary>
        public static float Walls(float open, float closedDb, float closedCutoff, ref float cutoff)
        {
            open = Mathf.Clamp01(open); float leak = Mathf.Pow(open, 0.8f); cutoff = Mathf.Min(cutoff, closedCutoff * Mathf.Pow(20000f / closedCutoff, Mathf.Sqrt(open)));
            return Db.FromPower(Db.Power(closedDb) * (1f - leak) + 0.75f * leak + 0.25f * leak * open);
        }
    }
}
