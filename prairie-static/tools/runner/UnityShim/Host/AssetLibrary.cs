using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PrairieStatic.Runner
{
    /// <summary>Where Resources files come from. Paths use forward slashes, relative to the Resources folder, with extension.</summary>
    public interface IAssetSource
    {
        /// <summary>Every file path. Called once, when the source is mounted.</summary>
        IEnumerable<string> List();
        byte[] Read(string path);
    }
    public sealed class DirectoryAssets : IAssetSource
    {
        readonly string root;
        public DirectoryAssets(string resourcesFolder) { root = Path.GetFullPath(resourcesFolder); }
        public IEnumerable<string> List()
        {
            if (!Directory.Exists(root)) yield break; foreach (string f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) if (!f.EndsWith(".meta", StringComparison.Ordinal)) yield return f.Substring(root.Length + 1).Replace('\\', '/');
        }
        public byte[] Read(string path) => File.ReadAllBytes(Path.Combine(root, path));
    }

    /// <summary>Decoded image: RGBA, 8 bits, top row first, as image files store it.</summary>
    public struct DecodedImage { public byte[] Pixels; public int Width, Height; public bool HasAlpha; }

    /// <summary>
    /// Finds, imports and caches Resources. Importers are chosen by the requested type and the file extension; other assemblies add theirs with <see cref="Register"/>.
    /// Names are matched without case, like Unity's.
    /// </summary>
    public static class AssetLibrary
    {
        public delegate Object Importer(string path, byte[] file);
        sealed class Entry { public string Path, Extension; public IAssetSource Source; }
        sealed class Rule { public Type Type; public string[] Extensions; public Importer Import; }
        static readonly Dictionary<string, List<Entry>> Files = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase); static readonly List<Rule> Rules = new List<Rule>(); static readonly Dictionary<(string, Type), Object> Loaded = new Dictionary<(string, Type), Object>();
        /// <summary>Turns png or jpg bytes into pixels. The host provides it, so that a phone can use the system decoder.</summary>
        public static Func<byte[], DecodedImage> DecodeImage { get; set; }
        /// <summary>Largest texture edge to keep, for hosts short of memory. 0 keeps everything.</summary>
        public static int MaxTextureSize { get; set; }

        static AssetLibrary()
        {
            Register(typeof(Texture2D), new[] { ".png", ".jpg", ".jpeg" }, ImportTexture);
            Register(typeof(TextAsset), new[] { ".bytes", ".json", ".txt", ".csv", ".xml", ".md" }, (path, file) => TextAsset.Wrap(file, Path.GetFileNameWithoutExtension(path)));
        }
        /// <summary>Teaches Resources.Load a type. A later rule for the same type and extension wins.</summary>
        public static void Register(Type type, string[] extensions, Importer import) => Rules.Insert(0, new Rule { Type = type, Extensions = extensions, Import = import });

        /// <summary>Adds a source. Files of a source mounted later hide files with the same path.</summary>
        public static void Mount(IAssetSource source)
        {
            foreach (string path in source.List())
            {
                string ext = Path.GetExtension(path), key = path.Substring(0, path.Length - ext.Length); if (!Files.TryGetValue(key, out var list)) Files[key] = list = new List<Entry>(1); list.RemoveAll(e => string.Equals(e.Extension, ext, StringComparison.OrdinalIgnoreCase)); list.Insert(0, new Entry { Path = path, Extension = ext, Source = source });
            }
        }
        public static void MountDirectory(string resourcesFolder) { RunnerHost.ResourcePath = Path.GetFullPath(resourcesFolder); Mount(new DirectoryAssets(resourcesFolder)); }
        public static void UnmountAll() { Files.Clear(); Loaded.Clear(); }
        public static int FileCount { get { int n = 0; foreach (var l in Files.Values) n += l.Count; return n; } }

        static Rule Match(Type wanted, string ext) { foreach (var r in Rules) if (wanted.IsAssignableFrom(r.Type) && Array.Exists(r.Extensions, e => string.Equals(e, ext, StringComparison.OrdinalIgnoreCase))) return r; return null; }
        static string Clean(string path) => (path ?? throw new ArgumentNullException(nameof(path))).Replace('\\', '/').Trim('/');

        internal static Object Load(string path, Type type)
        {
            path = Clean(path); if (!Files.TryGetValue(path, out var entries)) return null; foreach (var e in entries) { var o = Import(e, path, type); if (!Object.IsNull(o)) return o; }
            return null;
        }
        static Object Import(Entry e, string key, Type type)
        {
            var rule = Match(type, e.Extension); if (rule == null) return null; var id = (e.Path, rule.Type); if (Loaded.TryGetValue(id, out var have) && !Object.IsNull(have)) return have;
            Object made; try { made = rule.Import(e.Path, e.Source.Read(e.Path)); } catch (Exception x) { Debug.LogError("Could not load '" + e.Path + "' as " + rule.Type.Name + ": " + x.Message); return null; }
            if (!Object.IsNull(made)) { if (made.name.Length == 0) made.name = Path.GetFileName(key); Loaded[id] = made; } return made;
        }
        internal static List<Object> LoadAll(string path, Type type)
        {
            path = Clean(path); var keys = new List<string>(); string prefix = path.Length == 0 ? "" : path + "/"; foreach (string k in Files.Keys) if (string.Equals(k, path, StringComparison.OrdinalIgnoreCase) || k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) keys.Add(k);
            keys.Sort(StringComparer.OrdinalIgnoreCase); var result = new List<Object>(); foreach (string k in keys) foreach (var e in Files[k]) { var o = Import(e, k, type); if (!Object.IsNull(o)) result.Add(o); } return result;
        }
        internal static void Unload(Object o) { foreach (var k in new List<(string, Type)>(Loaded.Keys)) if (ReferenceEquals(Loaded[k], o)) Loaded.Remove(k); if (!Object.IsNull(o)) o.DestroyNow(); }

        /// <summary>_a (albedo) and _e (emission) sets are sRGB colour, every other map is linear data. Rows are turned so the bottom one comes first.</summary>
        public static bool IsSrgbName(string name) { string n = Path.GetFileNameWithoutExtension(name); return n.EndsWith("_a", StringComparison.OrdinalIgnoreCase) || n.EndsWith("_e", StringComparison.OrdinalIgnoreCase); }
        static Object ImportTexture(string path, byte[] file)
        {
            var decode = DecodeImage ?? throw new InvalidOperationException("The host has not set AssetLibrary.DecodeImage."); return ToTexture(decode(file), Path.GetFileNameWithoutExtension(path), IsSrgbName(path), true);
        }
        /// <summary>Makes a texture with a full mip chain from decoded pixels.</summary>
        public static Texture2D ToTexture(DecodedImage image, string name, bool srgb, bool mips)
        {
            int w = image.Width, h = image.Height; if (image.Pixels == null || w <= 0 || h <= 0) throw new InvalidDataException("empty image"); var store = new PixelStore(TextureFormat.RGBA32, w, h, 1, 1, mips ? Formats.MipCount(w, h) : 1); int row = w * 4;
            for (int y = 0; y < h; y++) Buffer.BlockCopy(image.Pixels, (h - 1 - y) * row, store.Bytes, y * row, row); if (mips) MipBuilder.Build(store, srgb);
            if (MaxTextureSize > 0 && mips) store = DropMips(store, MaxTextureSize); var t = Texture2D.FromStore(store, srgb, name); t.filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear; t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = mips ? 4 : 1; return t;
        }
        static PixelStore DropMips(PixelStore s, int limit)
        {
            int skip = 0; while (skip < s.Mips - 1 && Math.Max(s.WidthAt(skip), s.HeightAt(skip)) > limit) skip++; if (skip == 0) return s;
            var d = new PixelStore(s.Format, s.WidthAt(skip), s.HeightAt(skip), 1, 1, s.Mips - skip); for (int m = skip; m < s.Mips; m++) s.Level(0, m).CopyTo(d.Level(0, m - skip)); return d;
        }
    }
}
