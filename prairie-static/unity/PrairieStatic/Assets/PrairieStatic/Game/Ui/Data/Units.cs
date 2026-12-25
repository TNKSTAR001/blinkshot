using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Physical readings in the player's units, written into a reusable line. The simulation always speaks SI.</summary>
    public readonly struct Units
    {
        public readonly bool Metric; public Units(bool metric) { Metric = metric; }
        public Units(GameSettings s) { Metric = s.Units == UnitSystem.Metric; }

        public string SpeedUnit => Metric ? "km/h" : "mph";
        public string PressureUnit => Metric ? "hPa" : "in";
        public string TempUnit => Metric ? "\u00B0C" : "\u00B0F";
        public string FarUnit => Metric ? "km" : "mi";
        public string NearUnit => Metric ? "m" : "ft";
        public string HeightUnit => Metric ? "m" : "ft";

        public float SpeedOf(float ms) => ms * (Metric ? 3.6f : 2.236936f);
        public float PressureOf(float pa) => Metric ? pa * 0.01f : pa * 0.0002952998f;
        public float TempOf(float c) => Metric ? c : c * 1.8f + 32f;
        public float FarOf(float m) => Metric ? m * 0.001f : m * 0.0006213712f;
        public float NearOf(float m) => Metric ? m : m * 3.28084f;

        public Chars Speed(Chars c, float ms, bool unit = true) { c.Num(SpeedOf(ms), 0); return unit ? c.Add(' ').Add(SpeedUnit) : c; }
        /// <summary>29.41 in, 996.2 hPa.</summary>
        public Chars Pressure(Chars c, float pa, bool unit = true) { c.Num(PressureOf(pa), Metric ? 1 : 2); return unit ? c.Add(' ').Add(PressureUnit) : c; }
        /// <summary>A change of pressure, with its sign.</summary>
        public Chars PressureChange(Chars c, float pa, bool unit = true) { c.Signed(PressureOf(pa), Metric ? 1 : 2); return unit ? c.Add(' ').Add(PressureUnit) : c; }
        public Chars Temp(Chars c, float celsius) => c.Num(TempOf(celsius), 0).Add(TempUnit);
        /// <summary>Feet or metres when near, miles or kilometres when far, rounded to what a person would say.</summary>
        public Chars Distance(Chars c, float m, bool unit = true)
        {
            if (float.IsNaN(m) || float.IsInfinity(m)) return c.Add('\u2013'); m = Mathf.Max(0f, m);
            if (Metric ? m < 950f : m < 300f) { float v = NearOf(m), step = v < 100f ? 5f : v < 400f ? 10f : 50f; c.Num(Mathf.Round(v / step) * step, 0); return unit ? c.Add(' ').Add(NearUnit) : c; }
            float far = FarOf(m); c.Num(far, far < 9.95f ? 1 : 0); return unit ? c.Add(' ').Add(FarUnit) : c;
        }
        public Chars Height(Chars c, float m, bool unit = true) { float v = Metric ? m : m * 3.28084f, step = v < 1000f ? 10f : 100f; Thousands(c, (int)(Mathf.Round(v / step) * step)); return unit ? c.Add(' ').Add(HeightUnit) : c; }
        public Chars Rain(Chars c, float mm) => Metric ? c.Num(mm, 0).Add(" mm") : c.Num(mm / 25.4f, 1).Add(" in");
        /// <summary>1\u00BE in, 44 mm.</summary>
        public Chars Hail(Chars c, float mm)
        {
            if (Metric) return c.Num(mm, 0).Add(" mm"); int q = Mathf.Max(1, Mathf.RoundToInt(mm / 25.4f * 4f)); if (q >= 4) c.Int(q / 4); switch (q % 4) { case 1: c.Add('\u00BC'); break; case 2: c.Add('\u00BD'); break; case 3: c.Add('\u00BE'); break; }
            return c.Add(" in");
        }
        public static Chars Thousands(Chars c, int v) { if (v < 0) { c.Add('\u2212'); v = -v; } if (v >= 1000) return c.Int(v / 1000).Add(',').Int(v % 1000, 3); return c.Int(v); }
        public static Chars Money(Chars c, float dollars) { int v = Mathf.RoundToInt(dollars); if (v < 0) { c.Add('\u2212'); v = -v; } return Thousands(c.Add('$'), v); }
    }

    public static class Compass
    {
        static readonly string[] Short = { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };
        static readonly string[] Long = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };
        public static float Wrap(float deg) { deg %= 360f; return deg < 0f ? deg + 360f : deg; }
        /// <summary>-180..180.</summary>
        public static float Turn(float deg) { deg = Wrap(deg); return deg > 180f ? deg - 360f : deg; }
        /// <summary>16-point abbreviation of a compass bearing in degrees.</summary>
        public static string Point(float deg) => Short[(int)(Wrap(deg) / 22.5f + 0.5f) & 15];
        public static string Name(float deg) => Long[(int)(Wrap(deg) / 45f + 0.5f) & 7];
        /// <summary>Arrow for a bearing relative to where one looks: 0 ahead, 90 right.</summary>
        public static char Arrow(float relativeDeg) { const string a = "\u2191\u2197\u2192\u2198\u2193\u2199\u2190\u2196"; return a[(int)(Wrap(relativeDeg) / 45f + 0.5f) & 7]; }
        /// <summary>Where something is, said from the driver's seat.</summary>
        public static string Relative(float relativeDeg)
        {
            switch ((int)(Wrap(relativeDeg) / 45f + 0.5f) & 7) { case 0: return "ahead"; case 1: return "ahead, right"; case 2: return "to your right"; case 3: return "behind, right"; case 4: return "behind you"; case 5: return "behind, left"; case 6: return "to your left"; default: return "ahead, left"; }
        }
    }
}
