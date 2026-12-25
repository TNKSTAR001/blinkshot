using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>A reusable line of text for readings that change all the time, so that nothing is allocated while the game runs.</summary>
    public sealed class Chars
    {
        public char[] Buffer = new char[128]; public int Length;

        public Chars Clear() { Length = 0; return this; }
        public Chars Add(char c) { if (Length == Buffer.Length) System.Array.Resize(ref Buffer, Buffer.Length * 2); Buffer[Length++] = c; return this; }
        public Chars Add(string s) { if (s != null) for (int i = 0; i < s.Length; i++) Add(s[i]); return this; }
        public Chars Int(int v, int digits = 1, char pad = '0')
        {
            if (v < 0) { Add('\u2212'); v = -v; }
            int n = 1; for (int t = v; t >= 10; t /= 10) n++; for (int i = n; i < digits; i++) Add(pad); int at = Length; for (int i = 0; i < n; i++) Add('0'); for (int i = at + n - 1; i >= at; i--) { Buffer[i] = (char)('0' + v % 10); v /= 10; }
            return this;
        }
        /// <summary>Rounded to a fixed number of decimals. Not-a-number becomes a dash.</summary>
        public Chars Num(float v, int decimals)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return Add('\u2013'); int k = 1; for (int i = 0; i < decimals; i++) k *= 10; long r = (long)Mathf.Round(Mathf.Abs(v) * k);
            if (v < 0f && r != 0) Add('\u2212'); Int((int)(r / k)); if (decimals > 0) { Add('.'); Int((int)(r % k), decimals); }
            return this;
        }
        public Chars Signed(float v, int decimals) { if (v > 0f) Add('+'); return Num(v, decimals); }
        /// <summary>6:42 pm style local time from seconds after midnight.</summary>
        public Chars Clock(double seconds, bool withSeconds = false, bool metric = false)
        {
            int s = (int)System.Math.Floor(seconds); s = ((s % 86400) + 86400) % 86400; int h = s / 3600, m = s / 60 % 60;
            if (metric) Int(h, 2); else Int(h % 12 == 0 ? 12 : h % 12); Add(':').Int(m, 2); if (withSeconds) Add(':').Int(s % 60, 2); return this;
        }
        /// <summary>1:05 style duration.</summary>
        public Chars Span(double seconds) { int s = (int)System.Math.Max(0, System.Math.Floor(seconds)); if (s >= 3600) { Int(s / 3600).Add(':').Int(s / 60 % 60, 2); } else Int(s / 60); return Add(':').Int(s % 60, 2); }
        public Chars Upper() { for (int i = 0; i < Length; i++) Buffer[i] = char.ToUpperInvariant(Buffer[i]); return this; }
        public override string ToString() => new string(Buffer, 0, Length);
    }
}
