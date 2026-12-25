using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PrairieStatic.Sim
{
    public enum SaveNodeKind : byte { Null, Object, Array, Number, String, Bool }

    /// <summary>
    /// Small document tree with its own JSON reader and writer, so saves have no engine or package dependency.
    /// Member order is insertion order. Floats round-trip exactly.
    /// </summary>
    public sealed class SaveNode
    {
        public SaveNodeKind Kind { get; private set; }
        List<string> _keys; Dictionary<string, SaveNode> _members; List<SaveNode> _items; double _number; string _text; bool _isFloat;

        public SaveNode() { Kind = SaveNodeKind.Null; }
        public static SaveNode NewObject() { var n = new SaveNode(); n.EnsureObject(); return n; }
        public static SaveNode NewArray() { var n = new SaveNode(); n.EnsureArray(); return n; }
        void EnsureObject() { if (Kind == SaveNodeKind.Object) return; Kind = SaveNodeKind.Object; _keys = new List<string>(); _members = new Dictionary<string, SaveNode>(); }
        void EnsureArray() { if (Kind == SaveNodeKind.Array) return; Kind = SaveNodeKind.Array; _items = new List<SaveNode>(); }

        // ---- objects
        public IReadOnlyList<string> Keys => _keys ?? (IReadOnlyList<string>)Array.Empty<string>();
        public bool Has(string key) => _members != null && _members.ContainsKey(key);
        /// <summary>Existing child, or a detached null node when missing.</summary>
        public SaveNode this[string key] => _members != null && _members.TryGetValue(key, out var n) ? n : new SaveNode();
        /// <summary>Creates or returns a child object.</summary>
        public SaveNode Object(string key) { var c = Child(key); c.EnsureObject(); return c; }
        /// <summary>Creates or returns a child array.</summary>
        public SaveNode Array_(string key) { var c = Child(key); c.EnsureArray(); return c; }
        SaveNode Child(string key) { EnsureObject(); if (!_members.TryGetValue(key, out var n)) { n = new SaveNode(); _members[key] = n; _keys.Add(key); } return n; }
        public SaveNode Set(string key, double v) { Child(key).SetNumber(v, false); return this; }
        public SaveNode Set(string key, float v) { Child(key).SetNumber(v, true); return this; }
        public SaveNode Set(string key, int v) { Child(key).SetNumber(v, false); return this; }
        public SaveNode Set(string key, bool v) { var c = Child(key); c.Kind = SaveNodeKind.Bool; c._number = v ? 1 : 0; return this; }
        public SaveNode Set(string key, string v) { var c = Child(key); if (v == null) { c.Kind = SaveNodeKind.Null; } else { c.Kind = SaveNodeKind.String; c._text = v; } return this; }
        /// <summary>64-bit values are stored as text because JSON numbers lose precision above 2^53.</summary>
        public SaveNode Set(string key, ulong v) => Set(key, v.ToString(CultureInfo.InvariantCulture));
        public SaveNode Set(string key, Vec2 v) { var a = Child(key); a.EnsureArray(); a._items.Clear(); a.Add(v.X); a.Add(v.Y); return this; }
        public SaveNode Set(string key, Vec3 v) { var a = Child(key); a.EnsureArray(); a._items.Clear(); a.Add(v.X); a.Add(v.Y); a.Add(v.Z); return this; }
        public SaveNode Set(string key, Quat v) { var a = Child(key); a.EnsureArray(); a._items.Clear(); a.Add(v.X); a.Add(v.Y); a.Add(v.Z); a.Add(v.W); return this; }
        public SaveNode Set(string key, EntityRef v) { var a = Child(key); a.EnsureArray(); a._items.Clear(); a.Add((int)v.Kind); a.Add(v.Id); a.Add(v.Sub); return this; }
        public SaveNode Set(string key, SimRandom r) => Set(key, r.State.ToString("x16", CultureInfo.InvariantCulture) + r.Increment.ToString("x16", CultureInfo.InvariantCulture));
        /// <summary>Bytes, run-length packed then base64. Suits damage maps that are mostly zero.</summary>
        public SaveNode SetBytes(string key, byte[] data) => Set(key, Convert.ToBase64String(Rle.Pack(data)));
        public SaveNode SetFloats(string key, float[] data) { var b = new byte[data.Length * 4]; Buffer.BlockCopy(data, 0, b, 0, b.Length); return SetBytes(key, b); }

        public float GetFloat(string key, float fallback = 0f) { var n = this[key]; return n.Kind == SaveNodeKind.Number ? (float)n._number : fallback; }
        public double GetDouble(string key, double fallback = 0) { var n = this[key]; return n.Kind == SaveNodeKind.Number ? n._number : fallback; }
        public int GetInt(string key, int fallback = 0) { var n = this[key]; return n.Kind == SaveNodeKind.Number ? (int)n._number : fallback; }
        public bool GetBool(string key, bool fallback = false) { var n = this[key]; return n.Kind == SaveNodeKind.Bool ? n._number != 0 : fallback; }
        public string GetString(string key, string fallback = null) { var n = this[key]; return n.Kind == SaveNodeKind.String ? n._text : fallback; }
        public ulong GetULong(string key, ulong fallback = 0) { var s = GetString(key); return s != null && ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : fallback; }
        public Vec2 GetVec2(string key, Vec2 fallback = default) { var n = this[key]; return n.Count == 2 ? new Vec2(n[0].AsFloat, n[1].AsFloat) : fallback; }
        public Vec3 GetVec3(string key, Vec3 fallback = default) { var n = this[key]; return n.Count == 3 ? new Vec3(n[0].AsFloat, n[1].AsFloat, n[2].AsFloat) : fallback; }
        public Quat GetQuat(string key) { var n = this[key]; return n.Count == 4 ? new Quat(n[0].AsFloat, n[1].AsFloat, n[2].AsFloat, n[3].AsFloat) : Quat.Identity; }
        public EntityRef GetEntity(string key) { var n = this[key]; return n.Count == 3 ? new EntityRef((EntityKind)n[0].AsInt, n[1].AsInt, n[2].AsInt) : EntityRef.None; }
        public void GetRandom(string key, SimRandom into)
        {
            var s = GetString(key); if (s == null || s.Length != 32) return;
            into.State = ulong.Parse(s.Substring(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture); into.Increment = ulong.Parse(s.Substring(16), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
        public byte[] GetBytes(string key) { var s = GetString(key); return s == null ? null : Rle.Unpack(Convert.FromBase64String(s)); }
        public float[] GetFloats(string key) { var b = GetBytes(key); if (b == null) return null; var f = new float[b.Length / 4]; Buffer.BlockCopy(b, 0, f, 0, f.Length * 4); return f; }

        // ---- arrays
        public int Count => _items?.Count ?? 0;
        public SaveNode this[int index] => _items[index];
        public SaveNode Add() { EnsureArray(); var n = new SaveNode(); _items.Add(n); return n; }
        public SaveNode AddObject() { var n = Add(); n.EnsureObject(); return n; }
        public void Add(double v) => Add().SetNumber(v, false);
        public void Add(float v) => Add().SetNumber(v, true);
        public void Add(int v) => Add().SetNumber(v, false);
        public void Add(string v) { var n = Add(); n.Kind = v == null ? SaveNodeKind.Null : SaveNodeKind.String; n._text = v; }

        // ---- values
        void SetNumber(double v, bool isFloat) { Kind = SaveNodeKind.Number; _number = v; _isFloat = isFloat; _text = null; }
        public float AsFloat => (float)_number; public double AsDouble => _number; public int AsInt => (int)_number; public string AsString => _text; public bool AsBool => _number != 0;

        // ---- JSON
        public string ToJson() { var sb = new StringBuilder(1024); Write(sb); return sb.ToString(); }
        void Write(StringBuilder sb)
        {
            switch (Kind)
            {
                case SaveNodeKind.Null: sb.Append("null"); break;
                case SaveNodeKind.Bool: sb.Append(_number != 0 ? "true" : "false"); break;
                case SaveNodeKind.Number:
                    if (double.IsNaN(_number) || double.IsInfinity(_number)) sb.Append("null");
                    else if (_text != null) sb.Append(_text); // keep the parsed spelling so load + save is byte-stable
                    else sb.Append(_isFloat ? ((float)_number).ToString("G9", CultureInfo.InvariantCulture) : _number.ToString("G17", CultureInfo.InvariantCulture)); break;
                case SaveNodeKind.String: WriteString(sb, _text); break;
                case SaveNodeKind.Array: sb.Append('['); for (int i = 0; i < _items.Count; i++) { if (i > 0) sb.Append(','); _items[i].Write(sb); } sb.Append(']'); break;
                case SaveNodeKind.Object: sb.Append('{'); for (int i = 0; i < _keys.Count; i++) { if (i > 0) sb.Append(','); WriteString(sb, _keys[i]); sb.Append(':'); _members[_keys[i]].Write(sb); } sb.Append('}'); break;
            }
        }
        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break; case '\\': sb.Append("\\\\"); break; case '\n': sb.Append("\\n"); break; case '\r': sb.Append("\\r"); break; case '\t': sb.Append("\\t"); break;
                    default: if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); else sb.Append(c); break;
                }
            }
            sb.Append('"');
        }
        /// <summary>Strict parser. Throws FormatException on damaged input so callers can fall back to the previous save.</summary>
        public static SaveNode Parse(string json) { int i = 0; var n = ParseValue(json, ref i, 0); SkipWs(json, ref i); if (i != json.Length) throw new FormatException("Trailing data at " + i); return n; }
        static void SkipWs(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t')) i++; }
        static SaveNode ParseValue(string s, ref int i, int depth)
        {
            if (depth > 64) throw new FormatException("Too deep"); SkipWs(s, ref i); if (i >= s.Length) throw new FormatException("Unexpected end");
            var n = new SaveNode(); char c = s[i];
            if (c == '{')
            {
                n.EnsureObject(); i++; SkipWs(s, ref i); if (i < s.Length && s[i] == '}') { i++; return n; }
                while (true)
                {
                    SkipWs(s, ref i); string key = ParseString(s, ref i); SkipWs(s, ref i); if (i >= s.Length || s[i] != ':') throw new FormatException("Expected ':' at " + i); i++;
                    var v = ParseValue(s, ref i, depth + 1); if (!n._members.ContainsKey(key)) n._keys.Add(key); n._members[key] = v; SkipWs(s, ref i);
                    if (i >= s.Length) throw new FormatException("Unexpected end"); if (s[i] == ',') { i++; continue; } if (s[i] == '}') { i++; return n; } throw new FormatException("Expected ',' or '}' at " + i);
                }
            }
            if (c == '[')
            {
                n.EnsureArray(); i++; SkipWs(s, ref i); if (i < s.Length && s[i] == ']') { i++; return n; }
                while (true)
                {
                    n._items.Add(ParseValue(s, ref i, depth + 1)); SkipWs(s, ref i);
                    if (i >= s.Length) throw new FormatException("Unexpected end"); if (s[i] == ',') { i++; continue; } if (s[i] == ']') { i++; return n; } throw new FormatException("Expected ',' or ']' at " + i);
                }
            }
            if (c == '"') { n.Kind = SaveNodeKind.String; n._text = ParseString(s, ref i); return n; }
            if (Match(s, ref i, "true")) { n.Kind = SaveNodeKind.Bool; n._number = 1; return n; }
            if (Match(s, ref i, "false")) { n.Kind = SaveNodeKind.Bool; return n; }
            if (Match(s, ref i, "null")) return n;
            int start = i; while (i < s.Length && ((s[i] >= '0' && s[i] <= '9') || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
            string raw = s.Substring(start, i - start);
            if (raw.Length == 0 || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double num)) throw new FormatException("Bad value at " + start);
            n.SetNumber(num, false); n._text = raw; return n;
        }
        static bool Match(string s, ref int i, string word) { if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false; i += word.Length; return true; }
        static string ParseString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw new FormatException("Expected string at " + i); i++; var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("Unterminated string"); char c = s[i++]; if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("Unterminated escape"); char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break; case '\\': sb.Append('\\'); break; case '/': sb.Append('/'); break; case 'n': sb.Append('\n'); break; case 'r': sb.Append('\r'); break; case 't': sb.Append('\t'); break; case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break;
                    case 'u': if (i + 4 > s.Length) throw new FormatException("Bad escape"); sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                    default: throw new FormatException("Bad escape");
                }
            }
        }
    }

    /// <summary>Byte run-length coding: [length varint][count byte][value]... Good enough for sparse maps and tiny to decode.</summary>
    public static class Rle
    {
        public static byte[] Pack(byte[] d)
        {
            var o = new List<byte>(d.Length / 8 + 16); uint n = (uint)d.Length; while (n >= 0x80) { o.Add((byte)(n | 0x80)); n >>= 7; } o.Add((byte)n);
            int i = 0;
            while (i < d.Length)
            {
                int run = 1; while (run < 128 && i + run < d.Length && d[i + run] == d[i]) run++;
                if (run >= 3 || i + run >= d.Length) { o.Add((byte)(0x80 | (run - 1))); o.Add(d[i]); i += run; continue; }
                int start = i; int len = 0; while (i < d.Length && len < 128) { if (i + 2 < d.Length && d[i] == d[i + 1] && d[i] == d[i + 2]) break; i++; len++; }
                o.Add((byte)(len - 1)); for (int k = 0; k < len; k++) o.Add(d[start + k]);
            }
            return o.ToArray();
        }
        public static byte[] Unpack(byte[] p)
        {
            int i = 0, shift = 0; uint n = 0; while (true) { byte b = p[i++]; n |= (uint)(b & 0x7F) << shift; if ((b & 0x80) == 0) break; shift += 7; if (shift > 28) throw new FormatException("Bad length"); }
            var d = new byte[n]; int o = 0;
            while (o < d.Length) { byte h = p[i++]; int c = (h & 0x7F) + 1; if ((h & 0x80) != 0) { byte v = p[i++]; for (int k = 0; k < c; k++) d[o++] = v; } else { Buffer.BlockCopy(p, i, d, o, c); i += c; o += c; } }
            return d;
        }
    }
}
