using UnityEngine;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>
    /// Direct sunlight on the ground: what molecules, haze and ozone leave of it on the long way through low air. The numbers are those of the storm's sky tables, so the light on a wall
    /// and the sky behind it come from the same air. Unit: luminance of a white card facing the sun, where 1 is a white card lying in the open under a clear evening sky.
    /// </summary>
    public static class Daylight
    {
        const float Earth = 6371f, Top = 100f;   // km
        /// <summary>Above the air: irradiance / pi in scene units.</summary>
        static readonly Vector3 Space = new Vector3(22.71f, 21.69f, 22.71f);
        static readonly Vector3 Molecules = new Vector3(6.4e-3f, 12.6e-3f, 30.4e-3f), Ozone = new Vector3(1.20e-3f, 0.76e-3f, 0f);
        // Humid haze and a little lofted soil, scattering plus absorption, per km at the ground.
        static readonly Vector3 Haze = new Vector3(0.0290f, 0.0309f, 0.0339f);
        const float MoleculeScale = 8f, HazeScale = 1.4f, DiscRadius = 0.004651f;

        /// <summary>Share of the sun's disc above a level horizon.</summary>
        public static float DiscShare(float elevation)
        {
            float x = Mathf.Clamp(elevation / DiscRadius, -1f, 1f); return 0.5f + (x * Mathf.Sqrt(1f - x * x) + Mathf.Asin(x)) / Mathf.PI;
        }

        /// <summary>Light of the whole disc for a height of the sun in radians, before cloud.</summary>
        public static Vector3 Sun(float elevation)
        {
            const int steps = 48; float mu = Mathf.Sin(Mathf.Max(elevation, 0.0015f)), along = Earth * mu, reach = -along + Mathf.Sqrt(along * along + Top * (2f * Earth + Top)), before = 0f; Vector3 depth = Vector3.zero;
            for (int i = 0; i < steps; i++)
            {
                float a = (i + 1f) / steps, end = a * a * reach, t = 0.5f * (before + end), q = t * (t + 2f * along), h = q / (Earth + Mathf.Sqrt(Earth * Earth + q));
                depth += (Molecules * Mathf.Exp(-h / MoleculeScale) + Haze * Mathf.Exp(-h / HazeScale) + Ozone * Mathf.Max(0f, 1f - Mathf.Abs(h - 25f) / 15f)) * (end - before); before = end;
            }
            return new Vector3(Space.x * Mathf.Exp(-depth.x), Space.y * Mathf.Exp(-depth.y), Space.z * Mathf.Exp(-depth.z)) * DiscShare(elevation);
        }
    }
}
