using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Which colours a building is painted in. The placement names the main colour; the rest follows from the kind of building, its age and its seed.</summary>
    public static class StructuresPaint
    {
        /// <summary>Colour as one sees it on a paint chart (sRGB) to the linear factor a near-white surface is multiplied with; gloss multiplies its smoothness.</summary>
        static Color C(int rgb, float gloss = 1f) { Color c = new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1f).linear; c.r *= 1.12f; c.g *= 1.12f; c.b *= 1.12f; c.a = gloss; return c; }

        static readonly int[] OldTrim = { 0xE8E4D8, 0x3F5A45, 0x5B3A2E, 0xDAD6C8 }, OldDoor = { 0x3E5641, 0x6E2B25, 0x44566B, 0x7A5A36 }, NewDoor = { 0x5A2A25, 0x2F3E4E, 0x46372B, 0x35473A }, RoomsOld = { 0xC9C2A2, 0xB7C2B0, 0xD0B9A0, 0xB9C3C9 }, RoomsNew = { 0xD8D0C0, 0xCFCBBF, 0xC7CDC6, 0xD9D3CA }, Cloths = { 0x8A4B3C, 0x5E6B58, 0x47586B, 0x9A7B4F };

        public static Color[] For(StructureInstance s)
        {
            StructureArchetype a = s.Archetype; uint h = ComponentMesher.Hash((uint)s.Id * 131u + s.Placement.Seed * 7u + 5u); bool old = a.YearBuilt > 0 && a.YearBuilt < 1970, home = a.SurveyFamily != null && a.SurveyFamily.IndexOf("residence", System.StringComparison.OrdinalIgnoreCase) >= 0; var p = new Color[(int)Paint.Count]; for (int i = 0; i < p.Length; i++) p[i] = Color.white; string id = a.Id ?? string.Empty;
            p[(int)Paint.Wall] = Wall(s.Placement.Paint); p[(int)Paint.Trim] = C(old ? OldTrim[s.Placement.Paint == "white" ? 0 : h % 4] : 0xE9E7E1, 1f); p[(int)Paint.Door] = C(home ? old ? OldDoor[h >> 3 & 3] : NewDoor[h >> 3 & 3] : 0x6B6E70); p[(int)Paint.Dark] = C(0x3A3A38, 0.9f); p[(int)Paint.Roof] = home ? Shade(0.85f + 0.3f * ((h >> 6 & 15) / 15f)) : C(0xC9CCCB);
            p[(int)Paint.Bare] = C(0x9EA2A3, 1.1f); p[(int)Paint.Porch] = C(old ? 0x8E9490 : 0xB9B4A6); int[] rooms = old ? RoomsOld : RoomsNew; for (int i = 0; i < 4; i++) p[(int)Paint.RoomA + i] = C(rooms[(i + (int)(h >> 9 & 3)) % 4]); p[(int)Paint.Wood] = C(old ? 0xC79A6C : 0xD8B48A); p[(int)Paint.FabricA] = C(Cloths[h >> 11 & 3]); p[(int)Paint.FabricB] = C(0xD9D3C4);
            p[(int)Paint.Appliance] = C(0xE4E3DE, 1.25f); p[(int)Paint.Curtain] = C(old ? 0xE6DCC3 : 0xD6D3C9); p[(int)Paint.Sign] = C(0x9B2F27); p[(int)Paint.Neon] = new Color(1f, 0.18f, 0.12f, 1f); p[(int)Paint.Bulb] = new Color(1f, 0.72f, 0.42f, 1f);
            if (id.StartsWith("barn", System.StringComparison.Ordinal)) { p[(int)Paint.Trim] = C(0xDCD8CB); p[(int)Paint.Door] = p[(int)Paint.Wall]; p[(int)Paint.Roof] = Color.white; }
            else if (id.StartsWith("metal_shed", System.StringComparison.Ordinal)) { p[(int)Paint.Trim] = C(0x5E6A70); p[(int)Paint.Door] = C(0xC7C9C6); p[(int)Paint.Roof] = s.Placement.Paint == "galvanized" ? Wall("galvanized") : C(0xBFC3C2); }
            else if (id.StartsWith("diner", System.StringComparison.Ordinal)) { p[(int)Paint.Trim] = C(0xB23A2E); p[(int)Paint.Door] = C(0xC8CBCB, 1.3f); p[(int)Paint.Sign] = C(0xC23B2C); }
            return p;
        }
        static Color Shade(float v) => new Color(v, v, v, 1f);
        static Color Wall(string name)
        {
            switch (name)
            {
                case "red": return C(0x9A3B2C, 0.85f); case "brick_red": return C(0x8E3A2E); case "sand": return C(0xD6C6A6); case "tan": return C(0xCDB891); case "clay": return C(0xBF9A7C); case "cream": return C(0xEADFBF); case "yellow": return C(0xE6D28C); case "blue": return C(0x8FA6BA); case "pale_blue": return C(0xBFD3DC); case "pale_green": return C(0xBFCDB2);
                case "sage": return C(0xA9B59A); case "grey": return C(0xB4B6B3); case "galvanized": return C(0xC3C8C9, 1.15f); case "aluminum": return C(0xB9BDB8); case "block": return C(0xE0DACB); case "whitewash": return C(0xF0EDE4, 0.9f); default: return Color.white;
            }
        }
    }
}
