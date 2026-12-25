using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Colours of the radar products in three sets, how a measured value becomes one of 255 steps, and the words that go with each picture. Standard follows what storm
    /// people are used to; high contrast steps in brightness only a little and in clear bands; the third set avoids every red and green pair.
    /// </summary>
    public static class Palettes
    {
        struct Stop { public float V; public int Rgb; public Stop(float v, int rgb) { V = v; Rgb = rgb; } }
        static Stop[] S(params float[] pairs) { var s = new Stop[pairs.Length / 2]; for (int i = 0; i < s.Length; i++) s[i] = new Stop(pairs[i * 2], (int)pairs[i * 2 + 1]); return s; }

        // Reflectivity, dBZ
        static readonly Stop[] Ref0 = S(5, 0x34434D, 15, 0x4C7486, 20, 0x4A93A0, 25, 0x3F9A62, 34, 0x246B35, 35, 0xE8DB56, 44, 0xC79B2E, 45, 0xEB8B35, 49, 0xC9622A, 50, 0xE0412F, 59, 0x8E1D24, 60, 0xC65BBE, 70, 0x7F3BA0, 75, 0xF4ECFA);
        static readonly Stop[] Ref1 = S(5, 0x2A3A48, 19.9f, 0x2A3A48, 20, 0x2F86C8, 34.9f, 0x2F86C8, 35, 0xFFE640, 49.9f, 0xFFE640, 50, 0xFF5A1F, 59.9f, 0xFF5A1F, 60, 0xFF4DFF, 75, 0xFFFFFF);
        static readonly Stop[] Ref2 = S(5, 0x2B3447, 20, 0x31538A, 30, 0x4F7FB5, 35, 0x8FA6B8, 45, 0xD8CBA0, 50, 0xF1B04C, 55, 0xE2762A, 60, 0xB8431A, 65, 0x7A2A14, 75, 0xFFF6E0);
        // Velocity as a share of the Nyquist speed
        static readonly Stop[] Vel0 = S(-1, 0xB8F5E4, -0.75f, 0x38D69A, -0.4f, 0x1F9A52, -0.08f, 0x35503E, 0, 0x5C5B58, 0.08f, 0x573A3A, 0.4f, 0xA82A2E, 0.75f, 0xEE5A3C, 1, 0xFFDFA8);
        static readonly Stop[] Vel1 = S(-1, 0xA9FFFF, -0.6f, 0x00E5FF, -0.25f, 0x007EA0, -0.06f, 0x263A40, 0, 0x4A4A4A, 0.06f, 0x40302A, 0.25f, 0xB23A00, 0.6f, 0xFF6A00, 1, 0xFFF2B0);
        static readonly Stop[] Vel2 = S(-1, 0xC9E7FF, -0.7f, 0x6CB6F0, -0.35f, 0x2E72B8, -0.08f, 0x34445A, 0, 0x5A5A5A, 0.08f, 0x5A4836, 0.35f, 0xB8741E, 0.7f, 0xF0AE45, 1, 0xFFE9BF);
        // Correlation: rain is all alike and stays quiet; wreckage is not and stands out.
        static readonly Stop[] Cor0 = S(0.2f, 0x5B2FC4, 0.6f, 0x3E8CF0, 0.8f, 0x5FE3E8, 0.85f, 0xE9E26A, 0.92f, 0x8E7A3C, 0.95f, 0x5E5A44, 1.05f, 0x3C423F);
        static readonly Stop[] Cor1 = S(0.2f, 0x00FFFF, 0.8f, 0x00FFFF, 0.81f, 0xFFE640, 0.92f, 0xFFE640, 0.93f, 0x505860, 1.05f, 0x343B40);
        static readonly Stop[] Cor2 = S(0.2f, 0xFFF0C8, 0.7f, 0xF2B24A, 0.85f, 0xC97A2C, 0.92f, 0x5E6F88, 0.96f, 0x3C4E68, 1.05f, 0x2F3B4C);
        // Spectrum width, m/s: how mixed up the wind inside one gate is
        static readonly Stop[] Wid0 = S(0, 0x2A3134, 3, 0x56605F, 6, 0x8D8A74, 9, 0xD8B45C, 12, 0xF08A3C, 16, 0xF4E9DA);
        static readonly Stop[] Wid1 = S(0, 0x20262A, 4, 0x20262A, 4.1f, 0x2F86C8, 8, 0x2F86C8, 8.1f, 0xFFE640, 12, 0xFFE640, 12.1f, 0xFFFFFF, 16, 0xFFFFFF);
        static readonly Stop[] Wid2 = S(0, 0x283040, 4, 0x4A6484, 8, 0x9FA9A8, 12, 0xE9B154, 16, 0xFFF3D6);
        // Rain on the ground, mm
        static readonly Stop[] Rai0 = S(1, 0x2F4651, 10, 0x3F7F96, 25, 0x59B8B0, 50, 0xC9DE8C, 80, 0xF3CF6A, 127, 0xF6F0E6);
        static readonly Stop[] Rai1 = S(1, 0x274A66, 12.6f, 0x274A66, 12.7f, 0x2F9AE8, 25.3f, 0x2F9AE8, 25.4f, 0x7FFFD4, 50.7f, 0x7FFFD4, 50.8f, 0xFFE640, 101, 0xFFE640, 102, 0xFFFFFF, 127, 0xFFFFFF);
        static readonly Stop[] Rai2 = S(1, 0x2C3A55, 15, 0x3E68A0, 40, 0x86ACC8, 70, 0xE6CE95, 127, 0xFFF7E4);
        static readonly Stop[][] All = { Ref0, Vel0, Vel0, Cor0, Wid0, Rai0, Ref1, Vel1, Vel1, Cor1, Wid1, Rai1, Ref2, Vel2, Vel2, Cor2, Wid2, Rai2 };

        public static readonly RadarProduct[] Products = { RadarProduct.Reflectivity, RadarProduct.Velocity, RadarProduct.StormRelativeVelocity, RadarProduct.CorrelationCoefficient, RadarProduct.SpectrumWidth, RadarProduct.RainTotal };
        public static string Name(RadarProduct p) { switch (p) { case RadarProduct.Reflectivity: return "Rain and hail"; case RadarProduct.Velocity: return "Wind"; case RadarProduct.StormRelativeVelocity: return "Wind in the storm"; case RadarProduct.CorrelationCoefficient: return "Debris"; case RadarProduct.SpectrumWidth: return "Rough air"; default: return "Rain so far"; } }
        public static string Short(RadarProduct p) { switch (p) { case RadarProduct.Reflectivity: return "Rain"; case RadarProduct.Velocity: return "Wind"; case RadarProduct.StormRelativeVelocity: return "Storm wind"; case RadarProduct.CorrelationCoefficient: return "Debris"; case RadarProduct.SpectrumWidth: return "Rough"; default: return "Total"; } }
        public static string Term(RadarProduct p) { switch (p) { case RadarProduct.Reflectivity: return "Reflectivity"; case RadarProduct.Velocity: return "Radial velocity"; case RadarProduct.StormRelativeVelocity: return "Storm-relative velocity"; case RadarProduct.CorrelationCoefficient: return "Correlation"; case RadarProduct.SpectrumWidth: return "Spectrum width"; default: return "Storm total"; } }
        /// <summary>What the picture shows and what to look for.</summary>
        public static string Explain(RadarProduct p)
        {
            switch (p)
            {
                case RadarProduct.Reflectivity: return "How much the beam gets back. Green is rain, red is a downpour, purple is hail. Look for a hook on the back corner of the storm: that is rain being wrapped round something that turns.";
                case RadarProduct.Velocity: return "The radar only feels wind toward it or away from it. Where the two colours touch, side by side at the same distance, the air is turning. Very fast wind wraps to the other colour; do not trust a lone speck.";
                case RadarProduct.StormRelativeVelocity: return "The same wind with the storm's own travel taken out, so a spin shows up even in a storm that is moving fast. This is the one to watch for rotation.";
                case RadarProduct.CorrelationCoefficient: return "Raindrops look alike to the radar. Boards, tin and wheat do not. A bright patch right where the wind turns means something has been picked up off the ground.";
                case RadarProduct.SpectrumWidth: return "How mixed up the wind is inside one little block of air. High along gust fronts and inside a tornado. Useful when the wind picture is a mess.";
                default: return "Water on the ground since the chase began. Low crossings go under after about two inches. Clay roads are gone well before that.";
            }
        }

        const float VLow = -32f, VStep = 0.5f;
        /// <summary>Steps 1..255 for a measured value, 0 for no signal. Velocity comes as a share of the Nyquist speed.</summary>
        public static byte Encode(RadarProduct p, float v)
        {
            if (float.IsNaN(v)) return 0; float s;
            switch (p) { case RadarProduct.Reflectivity: s = 1f + (v - VLow) / VStep; break; case RadarProduct.Velocity: case RadarProduct.StormRelativeVelocity: s = 128f + v * 127f; break; case RadarProduct.CorrelationCoefficient: s = 1f + (v - 0.2f) / 0.85f * 254f; break; case RadarProduct.SpectrumWidth: s = 1f + v / 16f * 254f; break; default: s = v < 0.25f ? 0f : 1f + v / 127f * 254f; break; }
            return (byte)Mathf.Clamp(Mathf.RoundToInt(s), p == RadarProduct.RainTotal ? 0 : 1, 255);
        }
        static float Decode(RadarProduct p, int s)
        {
            switch (p) { case RadarProduct.Reflectivity: return VLow + (s - 1) * VStep; case RadarProduct.Velocity: case RadarProduct.StormRelativeVelocity: return (s - 128f) / 127f; case RadarProduct.CorrelationCoefficient: return 0.2f + (s - 1) / 254f * 0.85f; case RadarProduct.SpectrumWidth: return (s - 1) / 254f * 16f; default: return (s - 1) / 254f * 127f; }
        }
        /// <summary>Range of values the legend shows.</summary>
        public static void Range(RadarProduct p, out float low, out float high) { switch (p) { case RadarProduct.Reflectivity: low = 5f; high = 75f; break; case RadarProduct.Velocity: case RadarProduct.StormRelativeVelocity: low = -1f; high = 1f; break; case RadarProduct.CorrelationCoefficient: low = 0.2f; high = 1.05f; break; case RadarProduct.SpectrumWidth: low = 0f; high = 16f; break; default: low = 0f; high = 127f; break; } }

        public static Color32 Color(RadarPalette set, RadarProduct p, float v)
        {
            Stop[] s = All[(int)set * 6 + (int)p]; if (float.IsNaN(v) || v < s[0].V && p != RadarProduct.Velocity && p != RadarProduct.StormRelativeVelocity && p != RadarProduct.CorrelationCoefficient) return new Color32(0, 0, 0, 0);
            int i = 0; while (i < s.Length - 2 && v >= s[i + 1].V) i++; float t = Mathf.Clamp01((v - s[i].V) / (s[i + 1].V - s[i].V)); int a = s[i].Rgb, b = s[i + 1].Rgb; return new Color32(Mix(a >> 16, b >> 16, t), Mix(a >> 8, b >> 8, t), Mix(a, b, t), 255);
        }
        static byte Mix(int a, int b, float t) => (byte)Mathf.RoundToInt(Mathf.Lerp(a & 255, b & 255, t));

        /// <summary>256 x 6 lookup for the shader, in display colours.</summary>
        public static Texture2D Bake(RadarPalette set, Texture2D into)
        {
            if (into == null) into = new Texture2D(256, 6, TextureFormat.RGBA32, false, false) { name = "Radar colours", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[256 * 6];
            for (int p = 0; p < 6; p++) for (int s = 1; s < 256; s++) px[p * 256 + s] = Color(set, (RadarProduct)p, Decode((RadarProduct)p, s)); into.SetPixels32(px); into.Apply(false, false); return into;
        }

        /// <summary>A colour bar with its numbers, drawn straight from the same colours.</summary>
        public static void Bar(Pen pen, RadarPalette set, RadarProduct p, float x, float y, float w, float h) { Range(p, out float lo, out float hi); int n = Mathf.Clamp((int)(w / 3f), 24, 200); for (int i = 0; i < n; i++) { Color32 c = Color(set, p, Mathf.Lerp(lo, hi, (i + 0.5f) / n)); pen.Fill(x + w * i / n, y, w / n + 0.6f, h, c); } }
    }
}
