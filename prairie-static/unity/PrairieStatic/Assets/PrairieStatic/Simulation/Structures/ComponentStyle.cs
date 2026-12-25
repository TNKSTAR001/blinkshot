using System;
using System.Collections.Generic;
using System.Globalization;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Reads ComponentDef.Style. The text is a style name followed by optional hints: "truss-fink span=8.1 pitch=0.4167 tail=0.455".
    /// Names and values never contain spaces. A panel that is not a rectangle carries its outline in the component's local XY plane as
    /// "poly=x,y;x,y;..." (convex, counter-clockwise seen from local -Z, metres from the box centre); its thickness is still HalfExtents.Z.
    /// Meant for building meshes and exports, not for use inside a tick.
    /// </summary>
    public readonly struct ComponentStyle
    {
        readonly string _text; readonly int _nameLength;
        public ComponentStyle(string style) { _text = style ?? ""; int s = _text.IndexOf(' '); _nameLength = s < 0 ? _text.Length : s; }

        public string Name => _text.Substring(0, _nameLength);
        public bool Is(string name) => name.Length == _nameLength && string.CompareOrdinal(_text, 0, name, 0, _nameLength) == 0;
        public bool StartsWith(string prefix) => _nameLength >= prefix.Length && string.CompareOrdinal(_text, 0, prefix, 0, prefix.Length) == 0;
        public bool Has(string key) => Find(key, out _, out _);

        public string GetText(string key, string fallback = null) => Find(key, out int from, out int length) ? _text.Substring(from, length) : fallback;
        public float Get(string key, float fallback)
        {
            string t = GetText(key);
            return t != null && float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
        }
        public int GetInt(string key, int fallback) => (int)MathF.Round(Get(key, fallback));

        /// <summary>Fills the outline of a non-rectangular panel. False when the component is a plain box.</summary>
        public bool GetOutline(List<Vec2> into)
        {
            into.Clear(); string t = GetText("poly"); if (t == null) return false;
            foreach (string pair in t.Split(';'))
            {
                int c = pair.IndexOf(','); if (c < 0) continue;
                into.Add(new Vec2(float.Parse(pair.Substring(0, c), NumberStyles.Float, CultureInfo.InvariantCulture), float.Parse(pair.Substring(c + 1), NumberStyles.Float, CultureInfo.InvariantCulture)));
            }
            return into.Count >= 3;
        }

        bool Find(string key, out int from, out int length)
        {
            int i = _nameLength;
            while (i < _text.Length)
            {
                int start = i + 1, end = _text.IndexOf(' ', start); if (end < 0) end = _text.Length;
                if (end - start > key.Length && _text[start + key.Length] == '=' && string.CompareOrdinal(_text, start, key, 0, key.Length) == 0) { from = start + key.Length + 1; length = end - from; return true; }
                i = end;
            }
            from = 0; length = 0; return false;
        }

        /// <summary>Builds the "poly=" hint from points relative to a box centre.</summary>
        internal static string Outline(IReadOnlyList<Vec2> points, Vec2 center)
        {
            var sb = new System.Text.StringBuilder(" poly=");
            for (int i = 0; i < points.Count; i++) { if (i > 0) sb.Append(';'); sb.Append(FormattableString.Invariant($"{points[i].X - center.X:0.####},{points[i].Y - center.Y:0.####}")); }
            return sb.ToString();
        }
        internal static string Num(string key, float value) => FormattableString.Invariant($" {key}={value:0.####}");
    }
}
