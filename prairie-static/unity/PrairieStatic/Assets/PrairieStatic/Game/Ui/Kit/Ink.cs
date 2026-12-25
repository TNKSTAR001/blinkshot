using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Colours by what they mean. Bone ink on slate; amber is "watch this"; red is danger to life and nothing else. Every pairing that carries text passes 4.5:1.
    /// </summary>
    public sealed class Ink
    {
        public Color32 Paper, Raised, Selected, Track, Rule, RuleStrong, Bone, Dim, Faint, Amber, AmberDeep, Red, RedDeep, Plate, PlateLight, Scrim, Water;
        public bool HighContrast;

        public static Ink For(bool highContrast) => highContrast
            ? new Ink
            {
                HighContrast = true, Paper = C(0x000000), Raised = C(0x0A0C0E), Selected = C(0x23282C), Track = C(0x3A4045), Rule = C(0x8C8C86), RuleStrong = C(0xC9C9C2), Bone = C(0xFFFFFF), Dim = C(0xE9E9E2), Faint = C(0xC4C4BC),
                Amber = C(0xFFC23D), AmberDeep = C(0x4A3300), Red = C(0xFF6A52), RedDeep = C(0x5A0E04), Plate = C(0x000000, 252), PlateLight = C(0x000000, 235), Scrim = C(0x000000, 210), Water = C(0x5B7386)
            }
            : new Ink
            {
                Paper = C(0x0F1316), Raised = C(0x161B1F), Selected = C(0x20272C), Track = C(0x2C343A), Rule = C(0x3D454A), RuleStrong = C(0x73756F), Bone = C(0xECE4D2), Dim = C(0xBDB7A7), Faint = C(0x8F8C81),
                Amber = C(0xEBA53C), AmberDeep = C(0x4D3712), Red = C(0xF0573E), RedDeep = C(0x571C12), Plate = C(0x0F1316, 238), PlateLight = C(0x0F1316, 200), Scrim = C(0x07090B, 190), Water = C(0x44535F)
            };

        static Color32 C(int rgb, byte a = 255) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, a);
        public static Color32 Fade(Color32 c, float alpha) => new Color32(c.r, c.g, c.b, (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * alpha), 0, 255));
        public static Color32 Mix(Color32 a, Color32 b, float t)
        {
            t = Mathf.Clamp01(t); return new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), (byte)(a.a + (b.a - a.a) * t));
        }
    }

    public enum Face : byte { Regular, Medium, SemiBold, Mono, MonoMedium }

    /// <summary>One step of the type scale. Size in units at text scale 1; Spacing in hundredths of an em.</summary>
    public readonly struct TypeStyle
    {
        public readonly Face Face; public readonly float Size, Spacing, Leading; public readonly bool Upper;
        public TypeStyle(Face face, float size, float spacing = 0f, bool upper = false, float leading = 0f) { Face = face; Size = size; Spacing = spacing; Upper = upper; Leading = leading; }
    }

    /// <summary>Barlow Condensed for words, Fieldbook Mono for anything read off an instrument.</summary>
    public static class Type
    {
        public static readonly TypeStyle Wordmark = new TypeStyle(Face.SemiBold, 104f, 14f, true), Display = new TypeStyle(Face.SemiBold, 76f, 1f), Title = new TypeStyle(Face.SemiBold, 48f, 2f, true), Heading = new TypeStyle(Face.SemiBold, 36f, 0.5f),
            Body = new TypeStyle(Face.Regular, 28f, 0.4f), Strong = new TypeStyle(Face.Medium, 28f, 0.4f), Button = new TypeStyle(Face.SemiBold, 28f, 5f, true), Label = new TypeStyle(Face.Medium, 22f, 9f, true), Small = new TypeStyle(Face.Regular, 24f, 0.6f),
            SmallStrong = new TypeStyle(Face.Medium, 24f, 0.6f), Tiny = new TypeStyle(Face.Medium, 20f, 7f, true), Figure = new TypeStyle(Face.MonoMedium, 64f, -4f), Reading = new TypeStyle(Face.MonoMedium, 36f, -3f), Value = new TypeStyle(Face.MonoMedium, 26f, -2f),
            Note = new TypeStyle(Face.Mono, 22f, -2f), Micro = new TypeStyle(Face.Mono, 19f, -2f);
    }
}
