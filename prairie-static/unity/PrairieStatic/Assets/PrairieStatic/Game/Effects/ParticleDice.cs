using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>Repeatable chance for one burst or one puff. Seeded from event ids and step numbers, so the same save shows the same pieces flying the same way.</summary>
    public struct ParticleDice
    {
        uint _seed, _n;
        public ParticleDice(uint a, uint b) { _seed = SimRandom.Combine(a, b); _n = 0; }
        public ParticleDice(uint a, uint b, uint c) { _seed = SimRandom.Combine(SimRandom.Combine(a, b), c); _n = 0; }
        public uint Bits() => SimRandom.Hash32(_seed + (++_n) * 0x9E3779B9U);
        public float Next() => (Bits() >> 8) * (1f / 16777216f);
        public float Range(float lo, float hi) => lo + (hi - lo) * Next();
        /// <summary>-1..1, crowded toward 0.</summary>
        public float Bell() => (Next() + Next() + Next()) * (2f / 3f) - 1f;
        public bool Chance(float p) => Next() < p;
        public int Pick(int count) => (int)(Bits() % (uint)Mathf.Max(1, count));
        public Vector3 Ball() => new Vector3(Bell(), Bell(), Bell());
        public Vector3 OnCircle() { float a = Next() * 6.2831853f; return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
    }

    /// <summary>Colours of raised material, linear. Dust is always paler than the soil it came from because the grains are fine.</summary>
    public static class ParticleTint
    {
        public static readonly Color GravelDust = new Color(0.50f, 0.43f, 0.34f), DirtDust = new Color(0.40f, 0.29f, 0.19f), ClayDust = new Color(0.42f, 0.235f, 0.145f), StrawDust = new Color(0.44f, 0.35f, 0.21f), Plaster = new Color(0.72f, 0.70f, 0.67f),
            Concrete = new Color(0.50f, 0.49f, 0.46f), Brick = new Color(0.42f, 0.20f, 0.13f), WoodDust = new Color(0.46f, 0.36f, 0.25f), Shingle = new Color(0.14f, 0.135f, 0.13f), Insulation = new Color(0.78f, 0.50f, 0.52f), Steam = new Color(0.86f, 0.87f, 0.88f),
            TyreSmoke = new Color(0.62f, 0.62f, 0.63f), Rust = new Color(0.30f, 0.17f, 0.10f), Soil = new Color(0.16f, 0.105f, 0.070f), Straw = new Color(0.55f, 0.42f, 0.20f), GreenStalk = new Color(0.17f, 0.23f, 0.075f);

        /// <summary>Colour to four bytes with the square root taken, which keeps dark smoke from banding. The shader squares it again.</summary>
        public static Color32 Pack(Color c, float alpha = 1f) => new Color32(Byte(Mathf.Sqrt(Mathf.Max(0f, c.r))), Byte(Mathf.Sqrt(Mathf.Max(0f, c.g))), Byte(Mathf.Sqrt(Mathf.Max(0f, c.b))), Byte(alpha));
        static byte Byte(float v) => (byte)Mathf.Clamp((int)(v * 255f + 0.5f), 0, 255);
        public static Color Vary(Color c, float amount, ref ParticleDice dice) { float k = 1f + amount * dice.Bell(), w = 0.5f * amount * dice.Bell(); return new Color(c.r * (k + w), c.g * k, c.b * (k - w)); }
    }
}
