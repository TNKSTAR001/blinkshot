using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    /// <summary>
    /// RGBA as authored. Colours given to materials, property blocks, lights and cameras are sRGB and are converted to linear on the way to the
    /// GPU, exactly where Unity does it in a linear project; vectors are never converted.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Color : IEquatable<Color>, IFormattable
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; a = 1f; }
        public float this[int index]
        {
            get { switch (index) { case 0: return r; case 1: return g; case 2: return b; case 3: return a; default: throw new IndexOutOfRangeException("Invalid Color index(" + index + ")!"); } }
            set { switch (index) { case 0: r = value; break; case 1: g = value; break; case 2: b = value; break; case 3: a = value; break; default: throw new IndexOutOfRangeException("Invalid Color index(" + index + ")!"); } }
        }

        public static Color red => new Color(1f, 0f, 0f, 1f);
        public static Color green => new Color(0f, 1f, 0f, 1f);
        public static Color blue => new Color(0f, 0f, 1f, 1f);
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color yellow => new Color(1f, 235f / 255f, 4f / 255f, 1f);
        public static Color cyan => new Color(0f, 1f, 1f, 1f);
        public static Color magenta => new Color(1f, 0f, 1f, 1f);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f, 1f);
        public static Color grey => gray;
        public static Color clear => default;

        public float grayscale => 0.299f * r + 0.587f * g + 0.114f * b;
        public Color linear => new Color(Mathf.GammaToLinearSpace(r), Mathf.GammaToLinearSpace(g), Mathf.GammaToLinearSpace(b), a);
        public Color gamma => new Color(Mathf.LinearToGammaSpace(r), Mathf.LinearToGammaSpace(g), Mathf.LinearToGammaSpace(b), a);
        public float maxColorComponent => Mathf.Max(Mathf.Max(r, g), b);

        public static Color Lerp(Color a, Color b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Color LerpUnclamped(Color a, Color b, float t) => new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);

        public static void RGBToHSV(Color rgbColor, out float H, out float S, out float V)
        {
            float max = rgbColor.maxColorComponent, min = Mathf.Min(Mathf.Min(rgbColor.r, rgbColor.g), rgbColor.b), d = max - min;
            V = max; S = max > 0f ? d / max : 0f; H = 0f; if (d <= 0f) { S = 0f; return; }
            if (rgbColor.r == max) H = (rgbColor.g - rgbColor.b) / d; else if (rgbColor.g == max) H = 2f + (rgbColor.b - rgbColor.r) / d; else H = 4f + (rgbColor.r - rgbColor.g) / d;
            H /= 6f; if (H < 0f) H += 1f;
        }
        public static Color HSVToRGB(float H, float S, float V) => HSVToRGB(H, S, V, true);
        public static Color HSVToRGB(float H, float S, float V, bool hdr)
        {
            float h = H * 6f; int sector = Mathf.FloorToInt(h); float f = h - sector, p = V * (1f - S), q = V * (1f - S * f), t = V * (1f - S * (1f - f)); Color c;
            switch (((sector % 6) + 6) % 6)
            {
                case 0: c = new Color(V, t, p); break; case 1: c = new Color(q, V, p); break; case 2: c = new Color(p, V, t); break;
                case 3: c = new Color(p, q, V); break; case 4: c = new Color(t, p, V); break; default: c = new Color(V, p, q); break;
            }
            return hdr ? c : new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b));
        }

        public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
        public static Color operator -(Color a, Color b) => new Color(a.r - b.r, a.g - b.g, a.b - b.b, a.a - b.a);
        public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
        public static Color operator *(Color a, float b) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);
        public static Color operator *(float b, Color a) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);
        public static Color operator /(Color a, float b) => new Color(a.r / b, a.g / b, a.b / b, a.a / b);
        public static bool operator ==(Color lhs, Color rhs) => (Vector4)lhs == (Vector4)rhs;
        public static bool operator !=(Color lhs, Color rhs) => !(lhs == rhs);
        public static implicit operator Vector4(Color c) => new Vector4(c.r, c.g, c.b, c.a);
        public static implicit operator Color(Vector4 v) => new Color(v.x, v.y, v.z, v.w);

        public override int GetHashCode() => HashCode.Combine(r, g, b, a);
        public override bool Equals(object other) => other is Color c && Equals(c);
        public bool Equals(Color other) => r == other.r && g == other.g && b == other.b && a == other.a;
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider p)
        {
            if (string.IsNullOrEmpty(format)) format = "F3"; p ??= CultureInfo.InvariantCulture;
            return "RGBA(" + r.ToString(format, p) + ", " + g.ToString(format, p) + ", " + b.ToString(format, p) + ", " + a.ToString(format, p) + ")";
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Color32 : IEquatable<Color32>, IFormattable
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public byte this[int index]
        {
            get { switch (index) { case 0: return r; case 1: return g; case 2: return b; case 3: return a; default: throw new IndexOutOfRangeException("Invalid Color32 index(" + index + ")!"); } }
            set { switch (index) { case 0: r = value; break; case 1: g = value; break; case 2: b = value; break; case 3: a = value; break; default: throw new IndexOutOfRangeException("Invalid Color32 index(" + index + ")!"); } }
        }
        static byte ToByte(float v) => (byte)MathF.Round(Mathf.Clamp01(v) * 255f);
        public static implicit operator Color32(Color c) => new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), ToByte(c.a));
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        public static Color32 Lerp(Color32 a, Color32 b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Color32 LerpUnclamped(Color32 a, Color32 b, float t) => new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), (byte)(a.a + (b.a - a.a) * t));
        public override int GetHashCode() => r | g << 8 | b << 16 | a << 24;
        public override bool Equals(object other) => other is Color32 c && Equals(c);
        public bool Equals(Color32 o) => r == o.r && g == o.g && b == o.b && a == o.a;
        public override string ToString() => ToString(null, null);
        public string ToString(string format) => ToString(format, null);
        public string ToString(string format, IFormatProvider p)
        {
            p ??= CultureInfo.InvariantCulture; return "RGBA(" + r.ToString(format, p) + ", " + g.ToString(format, p) + ", " + b.ToString(format, p) + ", " + a.ToString(format, p) + ")";
        }
    }

    public class ColorUtility
    {
        public static string ToHtmlStringRGB(Color color) { Color32 c = color; return c.r.ToString("X2") + c.g.ToString("X2") + c.b.ToString("X2"); }
        public static string ToHtmlStringRGBA(Color color) { Color32 c = color; return ToHtmlStringRGB(color) + c.a.ToString("X2"); }
        /// <summary>#RGB, #RGBA, #RRGGBB and #RRGGBBAA; named colours are not supported here.</summary>
        public static bool TryParseHtmlString(string htmlString, out Color color)
        {
            color = Color.white; if (string.IsNullOrEmpty(htmlString) || htmlString[0] != '#') return false; string s = htmlString.Substring(1);
            if (s.Length == 3 || s.Length == 4) { var e = new System.Text.StringBuilder(); foreach (char ch in s) e.Append(ch).Append(ch); s = e.ToString(); }
            if (s.Length == 6) s += "FF"; if (s.Length != 8 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
            color = new Color32((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v); return true;
        }
    }
}
