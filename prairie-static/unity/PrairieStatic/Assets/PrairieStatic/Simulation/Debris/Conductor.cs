using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Handbook figures for one overhead wire and the statics of a hanging cable. Wires are treated as shallow parabolas, which is within a
    /// percent of a catenary for the 2 % sags used on distribution lines.
    /// </summary>
    internal readonly struct Conductor
    {
        /// <summary>Outer diameter, m; weight per metre, N/m; axial stiffness EA, N; breaking load, N.</summary>
        public readonly float Diameter, Weight, Stiffness, Strength;
        const float DragCoefficient = 1.1f; // stranded cable in cross flow at these Reynolds numbers
        Conductor(float diameter, float weight, float stiffness, float strength) { Diameter = diameter; Weight = weight; Stiffness = stiffness; Strength = strength; }

        /// <summary>
        /// Bare lines scale from 1/0 ACSR (10.1 mm, 2.12 N/m, breaks at 19 kN): metal area, and with it weight and stiffness, goes with strength.
        /// A service drop is insulated triplex, thick and heavy for its strength.
        /// </summary>
        public static Conductor For(PowerSpanDef d)
        {
            if (d.Service) { float s = d.BreakTension > 100f ? d.BreakTension : 5500f; return new Conductor(0.022f, 4f, 250f * s, s); }
            float strength = d.BreakTension > 100f ? d.BreakTension : 19e3f, area = strength / 19e3f; return new Conductor(0.0101f * MathF.Sqrt(area), 2.12f * area, 250f * strength, strength);
        }

        /// <summary>Drag per metre for the wind component across the wire, N/m, with the sign of that component.</summary>
        public float WindLoad(float density, float across) => 0.5f * density * DragCoefficient * Diameter * across * MathF.Abs(across);

        /// <summary>
        /// Horizontal tension of a wire of given unstretched length hung between two points, N. Solves
        /// chord + q2 c3 / (24 H2) = natural (1 + H / stiffness), which is convex in H, by Newton steps from an upper bound; they fall
        /// monotonically onto the root, so four are enough and none can overshoot.
        /// </summary>
        /// <param name="run">horizontal distance between the ends, m</param>
        /// <param name="rise">height difference between the ends, m</param>
        /// <param name="load">resultant force per metre, N/m</param>
        public static float Tension(float run, float rise, float natural, float stiffness, float load)
        {
            run = MathF.Max(run, 0.1f); float chord = MathF.Sqrt(run * run + rise * rise), a = natural / stiffness, b = chord - natural, k = load * load * run * run * run / 24f; if (!(k > 0f)) return b > 0f ? b / a : 0f;
            float h = MathF.Cbrt(k / a); if (b < 0f) h = MathF.Min(h, MathF.Sqrt(k / -b)); else h += b / a;
            for (int i = 0; i < 6; i++) { float f = (a * h - b) * h * h - k, slope = (3f * a * h - 2f * b) * h; if (!(slope > 1e-20f)) break; float step = f / slope; h -= step; if (step < 1e-4f * h) break; }
            return h;
        }
        /// <summary>Mid-span sag in the direction of the load, m.</summary>
        public static float Sag(float run, float load, float tension) => tension > 1f ? load * run * run / (8f * tension) : 0.5f * run;

        /// <summary>
        /// Stiffness felt by one wire, N: its own in series with ties, crossarms and poles that give about a centimetre per 300 N.
        /// </summary>
        public float Softened(float length) => Stiffness / (1f + Stiffness / (MathF.Max(1f, length) * 30e3f));
        /// <summary>Unstretched length that hangs with the given sag in still air, m.</summary>
        public float Natural(float run, float rise, float sag, float stiffness)
        {
            run = MathF.Max(run, 0.1f); sag = MathF.Max(sag, 0.004f * run); float h = Weight * run * run / (8f * sag); return (MathF.Sqrt(run * run + rise * rise) + 8f * sag * sag / (3f * run)) / (1f + h / stiffness);
        }
    }
}
