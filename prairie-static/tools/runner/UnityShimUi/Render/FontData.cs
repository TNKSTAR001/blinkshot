using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>One character of a face. Box and advance in em, texture place in texels; the box is the letter itself, the field around it reaches further.</summary>
    internal struct GlyphData { public int Code; public ushort Tx, Ty, Tw, Th; public float X0, Y0, X1, Y1, Advance; public bool HasInk => Tw != 0; }

    /// <summary>Metrics (in em) and characters of one typeface.</summary>
    internal sealed class FaceData
    {
        public int Index, Weight; public string File, Family, Style; public bool Mono; public float Texels, Ascent, Descent, LineHeight, CapHeight, XHeight, UnderlineOffset, UnderlineThickness, StrikeOffset, StrikeThickness, SuperOffset, SuperSize, SubOffset, SubSize, TabWidth, SpaceWidth;
        public GlyphData[] Glyphs; short[] kern = Array.Empty<short>(); int kernCount; readonly short[] low = new short[0x250]; readonly Dictionary<int, short> high = new Dictionary<int, short>();
        /// <summary>The heavier face of the family, or this one when there is none.</summary>
        public FaceData Bolder;

        internal void Finish(short[] pairs, int count)
        {
            kern = pairs; kernCount = count; Array.Fill(low, (short)-1); for (int i = 0; i < Glyphs.Length; i++) if (Glyphs[i].Code < low.Length) low[Glyphs[i].Code] = (short)i; else high[Glyphs[i].Code] = (short)i;
        }
        /// <summary>Glyph index, or -1.</summary>
        public int Find(int code) => (uint)code < (uint)low.Length ? low[code] : high.TryGetValue(code, out short i) ? i : -1;
        /// <summary>Change of advance between two glyphs, in em.</summary>
        public float Kern(int a, int b) => a < kernCount && b < kernCount ? kern[a * kernCount + b] * 0.001f : 0f;
    }

    /// <summary>The baked faces with their shared distance-field atlas, see FontBaker/bake_sdf.py for the file format.</summary>
    internal sealed class FontData
    {
        static FontData shared; public static FontData Shared => shared ??= Load();
        public int Width, Height; public float Spread; public FaceData[] Faces; byte[] packed; int rawLength;

        static FontData Load()
        {
            using Stream s = typeof(FontData).Assembly.GetManifestResourceStream("PrairieFonts.psfont") ?? throw new FileNotFoundException("The baked fonts are missing from UnityShimUi. Run FontBaker/bake_sdf.py."); var b = new byte[s.Length]; s.ReadExactly(b, 0, b.Length); return new FontData(b);
        }
        FontData(byte[] b)
        {
            int p = 0; ushort U16() { p += 2; return BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p - 2)); } int I32() { p += 4; return BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p - 4)); } float F32() { p += 4; return BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(p - 4)); } string Text() { int n = b[p++]; p += n; return Encoding.UTF8.GetString(b, p - n, n); }
            if (b.Length < 32 || I32() != 0x4e465350) throw new InvalidDataException("Not a baked font file."); int version = I32(); if (version != 2) throw new InvalidDataException("Baked fonts have version " + version + ", expected 2."); Width = U16(); Height = U16(); Spread = F32(); U16(); U16(); Faces = new FaceData[U16()];
            for (int i = 0; i < Faces.Length; i++)
            {
                var f = Faces[i] = new FaceData { Index = i, File = Text(), Family = Text(), Style = Text() }; float e = f.Texels = F32(); f.Ascent = F32() / e; f.Descent = F32() / e; f.LineHeight = F32() / e; f.CapHeight = F32() / e; f.XHeight = F32() / e; f.UnderlineOffset = F32() / e; f.UnderlineThickness = F32() / e; f.StrikeOffset = F32() / e; f.StrikeThickness = F32() / e; f.SuperOffset = F32() / e; f.SuperSize = F32(); f.SubOffset = F32() / e; f.SubSize = F32(); f.TabWidth = F32() / e; f.SpaceWidth = F32() / e;
                f.Glyphs = new GlyphData[U16()]; for (int g = 0; g < f.Glyphs.Length; g++) { ref GlyphData d = ref f.Glyphs[g]; d.Code = I32(); d.Tx = U16(); d.Ty = U16(); d.Tw = U16(); d.Th = U16(); d.X0 = F32() / e; d.Y1 = F32() / e; d.X1 = d.X0 + d.Tw / e; d.Y0 = d.Y1 - d.Th / e; d.Advance = F32() / e; }
                int k = U16(); var pairs = new short[k * k]; Buffer.BlockCopy(b, p, pairs, 0, pairs.Length * 2); p += pairs.Length * 2; if (!BitConverter.IsLittleEndian) for (int q = 0; q < pairs.Length; q++) pairs[q] = BinaryPrimitives.ReverseEndianness(pairs[q]); f.Finish(pairs, k);
                f.Weight = f.File.EndsWith("SemiBold", StringComparison.Ordinal) ? 600 : f.File.EndsWith("Medium", StringComparison.Ordinal) ? 500 : 400; int iW = f.Find('i'), mW = f.Find('m'); f.Mono = iW >= 0 && mW >= 0 && Math.Abs(f.Glyphs[iW].Advance - f.Glyphs[mW].Advance) < 1e-4f;
            }
            rawLength = I32(); int n = I32(); packed = b.AsSpan(p, n).ToArray(); if (rawLength != Width * Height) throw new InvalidDataException("Damaged font atlas.");
            foreach (var f in Faces) { f.Bolder = f; foreach (var o in Faces) if (o.Family == f.Family && o.Weight > f.Bolder.Weight) f.Bolder = o; }
        }
        /// <summary>The atlas, one byte per texel, bottom row first. Unpacked for each upload so that it does not stay in memory.</summary>
        public byte[] Unpack() { var raw = new byte[rawLength]; using var z = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress); z.ReadExactly(raw, 0, raw.Length); return raw; }

        /// <summary>Finds a face by file name, with or without the " SDF" that Unity's font asset creator appends, or by the name the design documents use.</summary>
        public FaceData Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null; int slash = name.LastIndexOf('/'); if (slash >= 0) name = name.Substring(slash + 1); if (name.EndsWith(" SDF", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4); if (name.StartsWith("IBMPlexMono", StringComparison.OrdinalIgnoreCase)) name = "FieldbookMono" + name.Substring(11);
            foreach (var f in Faces) if (string.Equals(f.File, name, StringComparison.OrdinalIgnoreCase)) return f; return null;
        }
        public FaceData Weighted(FaceData like, int weight) { var best = like; foreach (var f in Faces) if (f.Family == like.Family && Math.Abs(f.Weight - weight) < Math.Abs(best.Weight - weight)) best = f; return best; }
    }
}
