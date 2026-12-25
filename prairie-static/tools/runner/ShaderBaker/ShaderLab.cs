using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner.Baker;

/// <summary>A problem with a place in the source the author wrote.</summary>
public sealed class SourceException : Exception
{
    public string File { get; } public int Line { get; }
    public SourceException(string file, int line, string message) : base(message) { File = file; Line = line; }
}

/// <summary>HLSL between a pair of keywords, with the line its first character stands on.</summary>
public sealed class CodeBlock { public string File, Text; public int Line; }

public sealed class PassSource { public PassData Data = new(); public CodeBlock Program; public List<CodeBlock> Includes = new(); public int Line; }
public sealed class ShaderSource { public ShaderData Data = new(); public List<PassSource> Passes = new(); public string File; public List<string> Warnings = new(); }

/// <summary>
/// Reads the part of ShaderLab the game uses: properties, one SubShader (the first), tags, render state at shader, SubShader and pass level,
/// HLSLINCLUDE and HLSLPROGRAM blocks. Anything it does not know is an error with a line number, never a silent difference from Unity.
/// </summary>
public sealed class ShaderLab
{
    enum Kind { End, Word, Number, Text, Mark, Code }
    struct Token { public Kind Kind; public string Text; public int Line; public double Number; }

    readonly string file, source; readonly List<Token> tokens = new(); int at;
    readonly ShaderSource result = new();

    ShaderLab(string file, string source) { this.file = file; this.source = source; }
    public static ShaderSource Parse(string file) => Parse(file, File.ReadAllText(file));
    public static ShaderSource Parse(string file, string source) { var p = new ShaderLab(file, source); p.Tokenize(); return p.Shader(); }

    SourceException Error(string message, int line = 0) => new(file, line > 0 ? line : tokens.Count > 0 ? Peek.Line : 1, message);

    // ---- tokens

    void Tokenize()
    {
        int i = 0, line = 1; string s = source.Replace("\r\n", "\n");
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\n') { line++; i++; continue; }
            if (char.IsWhiteSpace(c) || c == '\ufeff') { i++; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') { int start = line; i += 2; while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/')) { if (s[i] == '\n') line++; i++; } if (i + 1 >= s.Length) throw new SourceException(file, start, "comment is not closed"); i += 2; continue; }
            if (c == '"') { int e = s.IndexOf('"', i + 1); int nl = s.IndexOf('\n', i); if (e < 0 || nl >= 0 && nl < e) throw new SourceException(file, line, "string is not closed"); tokens.Add(new Token { Kind = Kind.Text, Text = s.Substring(i + 1, e - i - 1), Line = line }); i = e + 1; continue; }
            if (char.IsLetter(c) || c == '_')
            {
                int e = i; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '_')) e++; string word = s.Substring(i, e - i); string end = word switch { "HLSLPROGRAM" or "HLSLINCLUDE" => "ENDHLSL", "CGPROGRAM" or "CGINCLUDE" => "ENDCG", "GLSLPROGRAM" => "ENDGLSL", _ => null };
                if (end == null) { tokens.Add(new Token { Kind = Kind.Word, Text = word, Line = line }); i = e; continue; }
                int stop = s.IndexOf(end, e, StringComparison.Ordinal); if (stop < 0) throw new SourceException(file, line, word + " has no " + end); tokens.Add(new Token { Kind = Kind.Word, Text = word, Line = line }); string code = s.Substring(e, stop - e); tokens.Add(new Token { Kind = Kind.Code, Text = code, Line = line });
                foreach (char x in code) if (x == '\n') line++; i = stop + end.Length; continue;
            }
            if (char.IsDigit(c) || (c == '-' || c == '+' || c == '.') && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] == '.'))
            {
                int e = i + 1; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '.' || (s[e] == '-' || s[e] == '+') && (s[e - 1] == 'e' || s[e - 1] == 'E'))) e++; string text = s.Substring(i, e - i); // also takes 2D, 3D, 2DArray
                bool number = double.TryParse(text.TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v); tokens.Add(new Token { Kind = number ? Kind.Number : Kind.Word, Text = text, Line = line, Number = v }); i = e; continue;
            }
            if ("{}()[],=".IndexOf(c) >= 0) { tokens.Add(new Token { Kind = Kind.Mark, Text = c.ToString(), Line = line }); i++; continue; }
            throw new SourceException(file, line, "unexpected character '" + c + "'");
        }
        tokens.Add(new Token { Kind = Kind.End, Text = "end of file", Line = line });
    }
    Token Peek => tokens[at];
    Token Next() => tokens[at < tokens.Count - 1 ? at++ : at];
    bool IsMark(string m) => Peek.Kind == Kind.Mark && Peek.Text == m;
    bool IsWord(string w) => Peek.Kind == Kind.Word && string.Equals(Peek.Text, w, StringComparison.OrdinalIgnoreCase);
    bool TryMark(string m) { if (!IsMark(m)) return false; at++; return true; }
    void Mark(string m) { if (!TryMark(m)) throw Error("expected '" + m + "' but found '" + Peek.Text + "'"); }
    string Text() { if (Peek.Kind != Kind.Text) throw Error("expected a string but found '" + Peek.Text + "'"); return Next().Text; }
    string Word() { if (Peek.Kind != Kind.Word) throw Error("expected a name but found '" + Peek.Text + "'"); return Next().Text; }
    float Number() { if (Peek.Kind != Kind.Number) throw Error("expected a number but found '" + Peek.Text + "'"); return (float)Next().Number; }

    // ---- structure

    ShaderSource Shader()
    {
        result.File = file; if (!IsWord("Shader")) throw Error("expected Shader \"name\""); at++; result.Data.Name = Text(); Mark("{"); var state = new StateData(); var includes = new List<CodeBlock>(); bool haveSub = false;
        while (!TryMark("}"))
        {
            if (Peek.Kind == Kind.End) throw Error("missing '}'"); if (IsWord("Properties")) { at++; Properties(); continue; }
            if (IsWord("SubShader")) { int line = Next().Line; if (haveSub) { result.Warnings.Add(file + ":" + line + ": only the first SubShader is baked"); SkipBlock(); continue; } haveSub = true; SubShader(Copy(state), includes); continue; }
            if (IsWord("Fallback")) { at++; if (Peek.Kind == Kind.Text) Text(); else Word(); continue; } if (IsWord("CustomEditor")) { at++; Text(); continue; } if (Code(includes, out _)) continue; if (State(state)) continue;
            throw Error("'" + Peek.Text + "' is not supported here");
        }
        if (!haveSub) throw Error("no SubShader"); if (result.Passes.Count == 0) throw Error("no Pass"); result.Data.Passes = result.Passes.Select(p => p.Data).ToArray(); return result;
    }
    void SkipBlock() { Mark("{"); int depth = 1; while (depth > 0) { var t = Next(); if (t.Kind == Kind.End) throw Error("missing '}'"); if (t.Kind == Kind.Mark) depth += t.Text == "{" ? 1 : t.Text == "}" ? -1 : 0; } }

    /// <summary>HLSLINCLUDE adds to the shared code; HLSLPROGRAM is handed back.</summary>
    bool Code(List<CodeBlock> includes, out CodeBlock program)
    {
        program = null; if (Peek.Kind != Kind.Word) return false; string w = Peek.Text; if (w is "CGPROGRAM" or "CGINCLUDE" or "GLSLPROGRAM") throw Error(w + " is not supported: write HLSLPROGRAM"); if (w != "HLSLINCLUDE" && w != "HLSLPROGRAM") return false;
        at++; var t = Next(); var block = new CodeBlock { File = file, Text = t.Text, Line = t.Line }; if (w == "HLSLINCLUDE") includes.Add(block); else program = block; return true;
    }

    void SubShader(StateData state, List<CodeBlock> includes)
    {
        Mark("{"); includes = new List<CodeBlock>(includes); var tags = new List<KeyValuePair<string, string>>();
        while (!TryMark("}"))
        {
            if (IsWord("Tags")) { at++; Tags(tags); result.Data.Tags = tags.ToArray(); result.Data.Queue = Queue(result.Data.Tag("Queue")); continue; } if (IsWord("LOD")) { at++; Number(); continue; }
            if (IsWord("Pass")) { Pass(Copy(state), includes); continue; } if (Code(includes, out var program)) { if (program != null) throw Error("HLSLPROGRAM belongs inside a Pass", program.Line); continue; } if (State(state)) continue;
            throw Error("'" + Peek.Text + "' is not supported in a SubShader");
        }
    }
    void Pass(StateData state, List<CodeBlock> includes)
    {
        var p = new PassSource { Line = Next().Line }; p.Data.State = state; p.Includes.AddRange(includes); Mark("{"); var tags = new List<KeyValuePair<string, string>>();
        while (!TryMark("}"))
        {
            if (IsWord("Name")) { at++; p.Data.Name = Text(); continue; } if (IsWord("Tags")) { at++; Tags(tags); p.Data.Tags = tags.ToArray(); foreach (var t in tags) if (t.Key.Equals("LightMode", StringComparison.OrdinalIgnoreCase)) p.Data.LightMode = t.Value; continue; }
            if (IsWord("LOD")) { at++; Number(); continue; } if (Code(p.Includes, out var program)) { if (program != null) { if (p.Program != null) throw Error("a Pass has one HLSLPROGRAM", program.Line); p.Program = program; } continue; } if (State(p.Data.State)) continue;
            throw Error("'" + Peek.Text + "' is not supported in a Pass");
        }
        if (p.Program == null) throw new SourceException(file, p.Line, "the Pass has no HLSLPROGRAM"); result.Passes.Add(p);
    }
    void Tags(List<KeyValuePair<string, string>> into) { Mark("{"); while (!TryMark("}")) { string k = Text(); Mark("="); into.Add(new(k, Text())); } }

    int Queue(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return 2000; int split = tag.IndexOfAny(new[] { '+', '-' }); string name = (split < 0 ? tag : tag.Substring(0, split)).Trim(); int offset = split < 0 ? 0 : int.Parse(tag.Substring(split).Replace(" ", ""), CultureInfo.InvariantCulture);
        return offset + name.ToLowerInvariant() switch { "background" => 1000, "geometry" => 2000, "alphatest" => 2450, "transparent" => 3000, "overlay" => 4000, _ => throw Error("unknown queue '" + tag + "'") };
    }

    // ---- properties

    void Properties()
    {
        Mark("{"); var list = new List<PropertyData>();
        while (!TryMark("}"))
        {
            var p = new PropertyData(); while (TryMark("[")) { string a = Word(); if (TryMark("(")) while (!TryMark(")")) Next(); Mark("]"); p.Flags |= Flag(a); }
            p.Name = Word(); Mark("("); p.Description = Text(); Mark(","); string type = Word();
            switch (type.ToLowerInvariant())
            {
                case "range": p.Type = ShaderPropertyType.Range; Mark("("); p.Min = Number(); Mark(","); p.Max = Number(); Mark(")"); break;
                case "float": p.Type = ShaderPropertyType.Float; break; case "int": p.Type = ShaderPropertyType.Float; break; case "integer": p.Type = ShaderPropertyType.Int; break; case "color": p.Type = ShaderPropertyType.Color; break; case "vector": p.Type = ShaderPropertyType.Vector; break;
                case "2d": p.Type = ShaderPropertyType.Texture; break; case "3d": p.Type = ShaderPropertyType.Texture; p.Dimension = TextureDimension.Tex3D; break; case "2darray": p.Type = ShaderPropertyType.Texture; p.Dimension = TextureDimension.Tex2DArray; break; case "cube": p.Type = ShaderPropertyType.Texture; p.Dimension = TextureDimension.Cube; break;
                default: throw Error("unknown property type '" + type + "'");
            }
            Mark(")"); Mark("=");
            if (p.Type == ShaderPropertyType.Texture) { p.DefaultTexture = Text(); if (TryMark("{")) while (!TryMark("}")) Next(); }
            else if (p.Type is ShaderPropertyType.Color or ShaderPropertyType.Vector) { Mark("("); p.X = Number(); Mark(","); p.Y = Number(); Mark(","); p.Z = Number(); p.W = p.Type == ShaderPropertyType.Color ? 1f : 0f; if (TryMark(",")) p.W = Number(); Mark(")"); }
            else p.X = Number();
            list.Add(p);
        }
        result.Data.Properties = list.ToArray();
    }
    static ShaderPropertyFlags Flag(string a) => a switch
    {
        "HideInInspector" => ShaderPropertyFlags.HideInInspector, "PerRendererData" => ShaderPropertyFlags.PerRendererData, "NoScaleOffset" => ShaderPropertyFlags.NoScaleOffset, "Normal" => ShaderPropertyFlags.Normal, "HDR" => ShaderPropertyFlags.HDR, "Gamma" => ShaderPropertyFlags.Gamma, "MainTexture" => ShaderPropertyFlags.MainTexture, "MainColor" => ShaderPropertyFlags.MainColor, _ => 0
    };

    // ---- render state

    StateValue Value(Func<string, float?> named)
    {
        if (TryMark("[")) { string p = Word(); Mark("]"); return StateValue.From(p); } if (Peek.Kind == Kind.Number) return new StateValue(Number());
        string w = Peek.Text; float? v = Peek.Kind == Kind.Word ? named(w.ToLowerInvariant()) : null; if (v == null) throw Error("unknown value '" + w + "'"); at++; return new StateValue(v.Value);
    }
    static float? OnOff(string w) => w switch { "on" or "true" => 1f, "off" or "false" => 0f, _ => null };
    static float? CullValue(string w) => w switch { "off" => 0f, "front" => 1f, "back" => 2f, _ => null };
    static float? Compare(string w) => w switch { "disabled" or "off" => 8f, "never" => 1f, "less" => 2f, "equal" => 3f, "lequal" => 4f, "greater" => 5f, "notequal" => 6f, "gequal" => 7f, "always" => 8f, _ => null };
    static float? Factor(string w) => w switch
    {
        "zero" => 0f, "one" => 1f, "dstcolor" => 2f, "srccolor" => 3f, "oneminusdstcolor" => 4f, "srcalpha" => 5f, "oneminussrccolor" => 6f, "dstalpha" => 7f, "oneminusdstalpha" => 8f, "srcalphasaturate" => 9f, "oneminussrcalpha" => 10f, _ => null
    };
    static float? Operation(string w) => w switch { "add" => 0f, "sub" => 1f, "revsub" => 2f, "min" => 3f, "max" => 4f, _ => null };

    bool State(StateData s)
    {
        if (Peek.Kind != Kind.Word) return false;
        switch (Peek.Text.ToLowerInvariant())
        {
            case "cull": at++; s.Cull = Value(CullValue); return true;
            case "zwrite": at++; s.ZWrite = Value(OnOff); return true;
            case "ztest": at++; s.ZTest = Value(Compare); return true;
            case "zclip": at++; s.ZClip = Value(OnOff); return true;
            case "alphatomask": at++; s.AlphaToMask = Value(OnOff); return true;
            case "offset": at++; s.OffsetFactor = Value(_ => null); Mark(","); s.OffsetUnits = Value(_ => null); return true;
            case "colormask": at++; ColorMask(s); return true;
            case "blend": at++; Blend(s); return true;
            case "blendop": at++; BlendOp(s); return true;
            case "stencil": throw Error("Stencil is not supported by the runner yet");
        }
        return false;
    }
    void ColorMask(StateData s)
    {
        StateValue v; if (Peek.Kind == Kind.Word) { int m = 0; foreach (char c in Peek.Text.ToUpperInvariant()) m |= c switch { 'R' => 8, 'G' => 4, 'B' => 2, 'A' => 1, _ => throw Error("unknown ColorMask '" + Peek.Text + "'") }; at++; v = new StateValue(m); } else v = Value(_ => null);
        int target = Peek.Kind == Kind.Number ? (int)Number() : -1; if (target < 0) s.ColorMask = new[] { v }; else { Grow(ref s.ColorMask, target, s.ColorMask[0]); s.ColorMask[target] = v; }
    }
    int Target() { if (Peek.Kind != Kind.Number || tokens[at + 1].Kind == Kind.Mark && tokens[at + 1].Text == ",") return -1; return (int)Number(); }
    static void Grow<T>(ref T[] a, int index, T fill) { int n = a.Length; if (index < n) return; Array.Resize(ref a, index + 1); for (int i = n; i <= index; i++) a[i] = fill; }
    static BlendData Copy(BlendData b) => new() { Enabled = b.Enabled, Source = b.Source, Destination = b.Destination, SourceAlpha = b.SourceAlpha, DestinationAlpha = b.DestinationAlpha, Op = b.Op, OpAlpha = b.OpAlpha };
    BlendData BlendFor(StateData s, int target) { if (target < 0) return (s.Blend = new[] { Copy(s.Blend[0]) })[0]; int n = s.Blend.Length; if (target >= n) { Array.Resize(ref s.Blend, target + 1); for (int i = n; i <= target; i++) s.Blend[i] = Copy(s.Blend[0]); } return s.Blend[target]; }
    void Blend(StateData s)
    {
        var b = BlendFor(s, Target()); if (IsWord("Off")) { at++; b.Enabled = false; return; }
        b.Enabled = true; b.Source = Value(Factor); b.Destination = Value(Factor); b.SourceAlpha = b.Source; b.DestinationAlpha = b.Destination; if (TryMark(",")) { b.SourceAlpha = Value(Factor); b.DestinationAlpha = Value(Factor); }
    }
    void BlendOp(StateData s) { var b = BlendFor(s, Target()); b.Op = Value(Operation); b.OpAlpha = b.Op; if (TryMark(",")) b.OpAlpha = Value(Operation); }

    static StateData Copy(StateData s) => new() { Cull = s.Cull, ZWrite = s.ZWrite, ZTest = s.ZTest, ZClip = s.ZClip, OffsetFactor = s.OffsetFactor, OffsetUnits = s.OffsetUnits, AlphaToMask = s.AlphaToMask, ColorMask = (StateValue[])s.ColorMask.Clone(), Blend = s.Blend.Select(Copy).ToArray() };
}
