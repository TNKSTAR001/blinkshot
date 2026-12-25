using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PrairieStatic.Runner.Baker;

/// <summary>Source files split into tokens once and shared by every variant and thread.</summary>
public sealed class SourceCache
{
    readonly Dictionary<string, SourceText> files = new(StringComparer.Ordinal); readonly string[] folders; readonly string projectRoot;
    /// <summary>projectRoot is where "Assets/..." includes start.</summary>
    public SourceCache(IEnumerable<string> includeFolders, string projectRoot) { folders = new List<string>(includeFolders).ToArray(); this.projectRoot = projectRoot; }

    /// <summary>Looks beside the including file first, then in the include folders. Null when there is no such file.</summary>
    internal SourceText Include(string name, string fromFile)
    {
        string dir = Path.GetDirectoryName(fromFile); if (dir != null && Get(Path.Combine(dir, name)) is { } beside) return beside; foreach (string f in folders) if (Get(Path.Combine(f, name)) is { } found) return found;
        return projectRoot != null && name.StartsWith("Assets/", StringComparison.Ordinal) ? Get(Path.Combine(projectRoot, name)) : null;
    }
    SourceText Get(string path)
    {
        path = Path.GetFullPath(path); lock (files) { if (files.TryGetValue(path, out var t)) return t; return files[path] = File.Exists(path) ? new SourceText(path, 1, File.ReadAllText(path)) : null; }
    }
}

enum Pp : byte { Identifier, Number, Mark, Space, Other }
struct PpToken { public string Text; public Pp Kind; public bool Painted; public override readonly string ToString() => Text; }

/// <summary>One logical line: comments gone, continued lines joined.</summary>
sealed class PpLine { public int Line; public PpToken[] Tokens; public string Directive; public int DirectiveEnd; }

public sealed class SourceText
{
    public string File { get; } internal readonly List<PpLine> Lines = new();
    public SourceText(string file, int firstLine, string text) { File = file; Split(text.Replace("\r\n", "\n"), firstLine); }

    void Split(string s, int line)
    {
        int i = 0; var tokens = new List<PpToken>(); int start = line; if (s.Length > 0 && s[0] == '\ufeff') i++;
        void Space() { if (tokens.Count > 0 && tokens[^1].Kind != Pp.Space) tokens.Add(new PpToken { Text = " ", Kind = Pp.Space }); }
        while (true)
        {
            if (i >= s.Length || s[i] == '\n') { Finish(tokens, start); tokens.Clear(); if (i >= s.Length) break; i++; line++; start = line; continue; }
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i += 2; line++; Space(); continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i++; line++; } i++; } continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') { int from = line; i += 2; while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/')) { if (s[i] == '\n') line++; i++; } if (i + 1 >= s.Length) throw new SourceException(File, from, "comment is not closed"); i += 2; Space(); continue; }
            if (char.IsWhiteSpace(c)) { Space(); i++; continue; }
            int e = i + 1; Pp kind;
            if (char.IsLetter(c) || c == '_') { while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '_')) e++; kind = Pp.Identifier; }
            else if (char.IsDigit(c) || c == '.' && e < s.Length && char.IsDigit(s[e])) { while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '.' || s[e] == '_' || (s[e] == '+' || s[e] == '-') && (s[e - 1] == 'e' || s[e - 1] == 'E') && !(e - i >= 2 && (s[i + 1] == 'x' || s[i + 1] == 'X')))) e++; kind = Pp.Number; }
            else if (c == '"') { while (e < s.Length && s[e] != '"' && s[e] != '\n') e++; if (e < s.Length && s[e] == '"') e++; kind = Pp.Other; }
            else
            {
                kind = Pp.Mark; string two = e < s.Length ? s.Substring(i, 2) : ""; if (i + 2 < s.Length && (two == "<<" || two == ">>") && s[i + 2] == '=') e = i + 3; else if (two is "##" or "&&" or "||" or "==" or "!=" or "<=" or ">=" or "<<" or ">>" or "++" or "--" or "+=" or "-=" or "*=" or "/=" or "%=" or "&=" or "|=" or "^=" or "::") e = i + 2;
            }
            tokens.Add(new PpToken { Text = string.Intern(s.Substring(i, e - i)), Kind = kind }); i = e;
        }
    }
    void Finish(List<PpToken> t, int line)
    {
        while (t.Count > 0 && t[^1].Kind == Pp.Space) t.RemoveAt(t.Count - 1); if (t.Count == 0) return; var l = new PpLine { Line = line, Tokens = t.ToArray() };
        if (l.Tokens[0].Text == "#") { int i = 1; if (i < l.Tokens.Length && l.Tokens[i].Kind == Pp.Space) i++; l.Directive = i < l.Tokens.Length ? l.Tokens[i].Text : ""; l.DirectiveEnd = Math.Min(i + 1, l.Tokens.Length); if (l.DirectiveEnd < l.Tokens.Length && l.Tokens[l.DirectiveEnd].Kind == Pp.Space) l.DirectiveEnd++; }
        Lines.Add(l);
    }
}

/// <summary>
/// The C preprocessor as HLSL uses it. The baker runs it itself, rather than leaving it to the compiler, because the expanded text is the perfect
/// cache key: two variants that expand to the same text are the same shader, and a change in a comment changes nothing.
/// </summary>
public sealed class Preprocessor
{
    sealed class Macro { public string[] Parameters; public PpToken[] Body; public bool Disabled; }
    readonly Dictionary<string, Macro> macros = new(StringComparer.Ordinal); readonly SourceCache cache;
    readonly StringBuilder output = new(); readonly List<(string File, int Line)> map = new(); readonly HashSet<string> once = new();
    int depth;

    public Preprocessor(SourceCache cache) { this.cache = cache; }
    public string Output => output.ToString();
    /// <summary>Where output line n (from 1) was written.</summary>
    public (string File, int Line) Origin(int n) => n >= 1 && n <= map.Count ? map[n - 1] : map.Count > 0 ? map[^1] : ("", 0);
    public void Define(string name, string value) => macros[name] = new Macro { Body = value.Length == 0 ? Array.Empty<PpToken>() : new SourceText("<define>", 1, value).Lines[0].Tokens };
    public bool IsDefined(string name) => macros.ContainsKey(name);
    public List<string> Includes { get; } = new();

    struct Condition { public bool Taken, Outer, SawElse; public int Line; }

    public void Run(SourceText source)
    {
        if (++depth > 64) throw new SourceException(source.File, 1, "includes are nested too deeply"); var conditions = new Stack<Condition>(); bool active = true; var lines = source.Lines;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (l.Directive == null) { if (active) i = Emit(source, i); continue; }
            var rest = new ReadOnlySpan<PpToken>(l.Tokens, l.DirectiveEnd, l.Tokens.Length - l.DirectiveEnd);
            switch (l.Directive)
            {
                case "if": conditions.Push(new Condition { Outer = active, Line = l.Line }); if (active) { active = Evaluate(source, l, rest); SetTaken(conditions, active); } break;
                case "ifdef": case "ifndef": conditions.Push(new Condition { Outer = active, Line = l.Line }); if (rest.Length == 0) throw new SourceException(source.File, l.Line, "#" + l.Directive + " needs a name"); if (active) { active = macros.ContainsKey(rest[0].Text) == (l.Directive == "ifdef"); SetTaken(conditions, active); } break;
                case "elif": { if (conditions.Count == 0) throw new SourceException(source.File, l.Line, "#elif without #if"); var c = conditions.Pop(); active = c.Outer && !c.Taken && Evaluate(source, l, rest); c.Taken |= active; conditions.Push(c); break; }
                case "else": { if (conditions.Count == 0 || conditions.Peek().SawElse) throw new SourceException(source.File, l.Line, "#else without #if"); var c = conditions.Pop(); active = c.Outer && !c.Taken; c.Taken = true; c.SawElse = true; conditions.Push(c); break; }
                case "endif": if (conditions.Count == 0) throw new SourceException(source.File, l.Line, "#endif without #if"); active = conditions.Pop().Outer; break;
                case "define": if (active) DefineLine(source, l, rest); break;
                case "undef": if (active && rest.Length > 0) macros.Remove(rest[0].Text); break;
                case "include": case "include_with_pragmas": if (active) Include(source, l, rest); break;
                case "error": if (active) throw new SourceException(source.File, l.Line, "#error " + Join(rest)); break;
                case "pragma": if (active && rest.Length > 0 && rest[0].Text == "once") once.Add(source.File); break;
                case "line": case "warning": case "": break;
                default: if (active) throw new SourceException(source.File, l.Line, "unknown directive #" + l.Directive); break;
            }
        }
        if (conditions.Count > 0) throw new SourceException(source.File, conditions.Peek().Line, "#if has no #endif"); depth--;
    }
    static void SetTaken(Stack<Condition> s, bool taken) { var c = s.Pop(); c.Taken = taken; s.Push(c); }
    static string Join(ReadOnlySpan<PpToken> t) { var b = new StringBuilder(); foreach (var x in t) b.Append(x.Text); return b.ToString(); }

    void Include(SourceText source, PpLine l, ReadOnlySpan<PpToken> rest)
    {
        string name = Join(rest).Trim(); if (name.Length < 3 || !(name[0] == '"' && name[^1] == '"' || name[0] == '<' && name[^1] == '>')) name = Join(Expand(rest, source, l).ToArray()).Trim(); if (name.Length < 3) throw new SourceException(source.File, l.Line, "#include needs a file name"); name = name.Substring(1, name.Length - 2);
        var file = cache.Include(name, source.File) ?? throw new SourceException(source.File, l.Line, "cannot find include \"" + name + "\""); Includes.Add(file.File); if (!once.Contains(file.File)) Run(file);
    }
    void DefineLine(SourceText source, PpLine l, ReadOnlySpan<PpToken> rest)
    {
        if (rest.Length == 0 || rest[0].Kind != Pp.Identifier) throw new SourceException(source.File, l.Line, "#define needs a name"); var m = new Macro(); int i = 1;
        if (i < rest.Length && rest[i].Text == "(")
        {
            var names = new List<string>(); i++; while (i < rest.Length && rest[i].Text != ")") { if (rest[i].Kind == Pp.Identifier) names.Add(rest[i].Text); else if (rest[i].Kind != Pp.Space && rest[i].Text != ",") throw new SourceException(source.File, l.Line, "unexpected '" + rest[i].Text + "' in macro parameters"); i++; } if (i >= rest.Length) throw new SourceException(source.File, l.Line, "macro parameters are not closed"); i++; m.Parameters = names.ToArray();
        }
        if (i < rest.Length && rest[i].Kind == Pp.Space) i++; m.Body = rest.Slice(i).ToArray(); macros[rest[0].Text] = m;
    }

    // ---- text lines

    int Emit(SourceText source, int index)
    {
        var l = source.Lines[index]; bool plain = true; foreach (var t in l.Tokens) if (t.Kind == Pp.Identifier && macros.ContainsKey(t.Text)) { plain = false; break; }
        if (plain) foreach (var t in l.Tokens) output.Append(t.Text);
        else
        {
            // A macro call may run over several lines; they all belong to the line it starts on.
            var input = new List<PpToken>(l.Tokens); while (Unclosed(input) && index + 1 < source.Lines.Count && source.Lines[index + 1].Directive == null) { index++; input.Add(new PpToken { Text = " ", Kind = Pp.Space }); input.AddRange(source.Lines[index].Tokens); }
            Append(Expand(input.ToArray(), source, l));
        }
        output.Append('\n'); map.Add((source.File, l.Line)); return index;
    }
    void Append(List<PpToken> tokens)
    {
        PpToken last = default; foreach (var t in tokens) { if (last.Text != null && last.Kind != Pp.Space && t.Kind != Pp.Space && (last.Kind is Pp.Identifier or Pp.Number && t.Kind is Pp.Identifier or Pp.Number || last.Kind == Pp.Mark && t.Kind == Pp.Mark && Glues(last.Text, t.Text))) output.Append(' '); output.Append(t.Text); last = t; }
    }
    /// <summary>Marks that would read as another operator without a space, such as "-" and "-1" from two macros.</summary>
    static bool Glues(string a, string b) { char x = a[^1], y = b[0]; return x == y && "+-&|=<>#:/".IndexOf(x) >= 0 || y == '=' && "+-*/%&|^!<>=".IndexOf(x) >= 0; }
    bool Unclosed(List<PpToken> t)
    {
        for (int i = 0; i < t.Count; i++)
        {
            if (t[i].Kind != Pp.Identifier || !macros.TryGetValue(t[i].Text, out var m) || m.Parameters == null) continue; int j = i + 1; while (j < t.Count && t[j].Kind == Pp.Space) j++; if (j >= t.Count) return false; if (t[j].Text != "(") continue;
            int level = 0; for (; j < t.Count; j++) { if (t[j].Text == "(") level++; else if (t[j].Text == ")" && --level == 0) break; } if (level > 0) return true;
        }
        return false;
    }

    // ---- expansion

    /// <summary>Replaces macros. Pending tokens sit on a stack in reverse order; a marker token re-enables a macro when its replacement has been read.</summary>
    List<PpToken> Expand(ReadOnlySpan<PpToken> input, SourceText source, PpLine line)
    {
        var result = new List<PpToken>(input.Length + 16); var work = new List<PpToken>(input.Length + 16); for (int i = input.Length - 1; i >= 0; i--) work.Add(input[i]); var active = new Stack<Macro>();
        while (work.Count > 0)
        {
            var t = work[^1]; work.RemoveAt(work.Count - 1); if (t.Text == EndMacro) { active.Pop().Disabled = false; continue; }
            if (t.Kind != Pp.Identifier || t.Painted || !macros.TryGetValue(t.Text, out var m)) { result.Add(t); continue; } if (m.Disabled) { t.Painted = true; result.Add(t); continue; }
            List<PpToken> body;
            if (m.Parameters == null) body = Paste(m, null, null, source, line);
            else
            {
                int k = work.Count - 1; while (k >= 0 && (work[k].Kind == Pp.Space || work[k].Text == EndMacro)) k--; if (k < 0 || work[k].Text != "(") { result.Add(t); continue; }
                while (work[^1].Text != "(") { if (work[^1].Text == EndMacro) active.Pop().Disabled = false; work.RemoveAt(work.Count - 1); } work.RemoveAt(work.Count - 1);
                var raw = new List<PpToken[]>(); var one = new List<PpToken>(); int level = 1;
                while (true)
                {
                    if (work.Count == 0) throw new SourceException(source.File, line.Line, "macro call " + t.Text + "( is not closed"); var a = work[^1]; work.RemoveAt(work.Count - 1); if (a.Text == EndMacro) { active.Pop().Disabled = false; continue; }
                    if (a.Text == "(") level++; else if (a.Text == ")" && --level == 0) { raw.Add(Trim(one)); break; } if (a.Text == "," && level == 1) { raw.Add(Trim(one)); one.Clear(); continue; } one.Add(a);
                }
                if (m.Parameters.Length == 0 && raw.Count == 1 && raw[0].Length == 0) raw.Clear(); if (raw.Count != m.Parameters.Length) throw new SourceException(source.File, line.Line, "macro " + t.Text + " takes " + m.Parameters.Length + " arguments, not " + raw.Count);
                var expanded = new PpToken[raw.Count][]; for (int i = 0; i < raw.Count; i++) expanded[i] = Uses(m, i) ? Expand(raw[i], source, line).ToArray() : raw[i]; body = Paste(m, raw, expanded, source, line);
            }
            m.Disabled = true; active.Push(m); work.Add(new PpToken { Text = EndMacro, Kind = Pp.Other }); for (int i = body.Count - 1; i >= 0; i--) work.Add(body[i]);
        }
        while (active.Count > 0) active.Pop().Disabled = false; return result;
    }
    const string EndMacro = "\u0001";
    static PpToken[] Trim(List<PpToken> t) { int a = 0, b = t.Count; while (a < b && t[a].Kind == Pp.Space) a++; while (b > a && t[b - 1].Kind == Pp.Space) b--; return t.GetRange(a, b - a).ToArray(); }
    static bool Uses(Macro m, int parameter) { foreach (var t in m.Body) if (t.Text == m.Parameters[parameter]) return true; return false; }

    List<PpToken> Paste(Macro m, List<PpToken[]> raw, PpToken[][] expanded, SourceText source, PpLine line)
    {
        var o = new List<PpToken>(m.Body.Length + 8); var b = m.Body; bool glue = false;
        for (int i = 0; i < b.Length; i++)
        {
            if (b[i].Text == "##") { while (o.Count > 0 && o[^1].Kind == Pp.Space) o.RemoveAt(o.Count - 1); glue = true; while (i + 1 < b.Length && b[i + 1].Kind == Pp.Space) i++; continue; }
            int p = raw != null && b[i].Kind == Pp.Identifier ? Array.IndexOf(m.Parameters, b[i].Text) : -1; if (p < 0) { Add(o, b[i], ref glue); continue; }
            int n = i + 1; while (n < b.Length && b[n].Kind == Pp.Space) n++; bool pasted = glue || n < b.Length && b[n].Text == "##"; var arg = pasted ? raw[p] : expanded[p]; if (arg.Length == 0) { continue; } foreach (var t in arg) Add(o, t, ref glue);
        }
        return o;
    }
    static void Add(List<PpToken> o, PpToken t, ref bool glue)
    {
        if (glue && o.Count > 0 && t.Kind != Pp.Space) { string s = string.Intern(o[^1].Text + t.Text); Pp k = char.IsLetter(s[0]) || s[0] == '_' ? Pp.Identifier : char.IsDigit(s[0]) ? Pp.Number : Pp.Mark; o[^1] = new PpToken { Text = s, Kind = k }; glue = false; return; } glue = false; o.Add(t);
    }

    // ---- #if expressions

    bool Evaluate(SourceText source, PpLine line, ReadOnlySpan<PpToken> rest)
    {
        // defined() must be answered before macros are replaced.
        var t = new List<PpToken>(); for (int i = 0; i < rest.Length; i++)
        {
            if (rest[i].Text != "defined") { t.Add(rest[i]); continue; } int j = i + 1; bool bracket = false; while (j < rest.Length && (rest[j].Kind == Pp.Space || rest[j].Text == "(")) { bracket |= rest[j].Text == "("; j++; } if (j >= rest.Length) throw new SourceException(source.File, line.Line, "defined needs a name");
            t.Add(new PpToken { Text = macros.ContainsKey(rest[j].Text) ? "1" : "0", Kind = Pp.Number }); if (bracket) { j++; while (j < rest.Length && rest[j].Kind == Pp.Space) j++; if (j >= rest.Length || rest[j].Text != ")") throw new SourceException(source.File, line.Line, "defined( is not closed"); } i = j;
        }
        var e = Expand(t.ToArray(), source, line); e.RemoveAll(x => x.Kind == Pp.Space); if (e.Count == 0) throw new SourceException(source.File, line.Line, "#if needs an expression"); int at = 0; long v = Ternary(e, ref at, source, line); if (at < e.Count) throw new SourceException(source.File, line.Line, "unexpected '" + e[at].Text + "' in #if"); return v != 0;
    }
    static long Ternary(List<PpToken> t, ref int at, SourceText s, PpLine l)
    {
        long c = Binary(t, ref at, 0, s, l); if (at >= t.Count || t[at].Text != "?") return c; at++; long a = Ternary(t, ref at, s, l); if (at >= t.Count || t[at].Text != ":") throw new SourceException(s.File, l.Line, "expected ':' in #if"); at++; long b = Ternary(t, ref at, s, l); return c != 0 ? a : b;
    }
    static int Rank(string op) => op switch { "||" => 1, "&&" => 2, "|" => 3, "^" => 4, "&" => 5, "==" or "!=" => 6, "<" or ">" or "<=" or ">=" => 7, "<<" or ">>" => 8, "+" or "-" => 9, "*" or "/" or "%" => 10, _ => 0 };
    static long Binary(List<PpToken> t, ref int at, int min, SourceText s, PpLine l)
    {
        long a = Unary(t, ref at, s, l);
        while (at < t.Count && Rank(t[at].Text) is int r && r > min)
        {
            string op = t[at++].Text; long b = Binary(t, ref at, r, s, l); if (op is "/" or "%" && b == 0) throw new SourceException(s.File, l.Line, "division by zero in #if");
            a = op switch { "||" => a != 0 || b != 0 ? 1 : 0, "&&" => a != 0 && b != 0 ? 1 : 0, "|" => a | b, "^" => a ^ b, "&" => a & b, "==" => a == b ? 1 : 0, "!=" => a != b ? 1 : 0, "<" => a < b ? 1 : 0, ">" => a > b ? 1 : 0, "<=" => a <= b ? 1 : 0, ">=" => a >= b ? 1 : 0, "<<" => a << (int)b, ">>" => a >> (int)b, "+" => a + b, "-" => a - b, "*" => a * b, "/" => a / b, _ => a % b };
        }
        return a;
    }
    static long Unary(List<PpToken> t, ref int at, SourceText s, PpLine l)
    {
        if (at >= t.Count) throw new SourceException(s.File, l.Line, "#if expression ends early"); var x = t[at++];
        switch (x.Text) { case "!": return Unary(t, ref at, s, l) == 0 ? 1 : 0; case "-": return -Unary(t, ref at, s, l); case "+": return Unary(t, ref at, s, l); case "~": return ~Unary(t, ref at, s, l); case "(": { long v = Ternary(t, ref at, s, l); if (at >= t.Count || t[at++].Text != ")") throw new SourceException(s.File, l.Line, "missing ')' in #if"); return v; } }
        if (x.Kind == Pp.Identifier) return x.Text == "true" ? 1 : 0; if (x.Kind == Pp.Number) { string n = x.Text.TrimEnd('u', 'U', 'l', 'L'); if (n.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(n.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out long h)) return h; if (long.TryParse(n, out long d)) return d; }
        throw new SourceException(s.File, l.Line, "'" + x.Text + "' cannot be used in #if");
    }
}
