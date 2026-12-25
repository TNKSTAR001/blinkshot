using System;
using System.Collections.Generic;
using System.Text;
using PrairieStatic.Runner;

namespace UnityEngine
{
    public class TextAsset : Object
    {
        readonly byte[] data; string decoded;
        public TextAsset() : this("") { }
        public TextAsset(string text) { data = Encoding.UTF8.GetBytes(text ?? ""); decoded = text ?? ""; }
        public TextAsset(ReadOnlySpan<byte> bytes) { data = bytes.ToArray(); }
        /// <summary>Takes the array without copying it.</summary>
        internal static TextAsset Wrap(byte[] owned, string name) => new TextAsset(owned) { name = name };
        TextAsset(byte[] owned) { data = owned; }
        /// <summary>A new copy on every call, as in Unity. Read it once.</summary>
        public byte[] bytes => (byte[])data.Clone();
        /// <summary>Reads the bytes in place, for loaders inside the runner.</summary>
        internal byte[] BytesRaw => data;
        public long dataSize => data.Length;
        public string text { get { if (decoded == null) { int skip = data.Length > 2 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0; decoded = Encoding.UTF8.GetString(data, skip, data.Length - skip); } return decoded; } }
        public override string ToString() => text;
    }

    /// <summary>
    /// Assets under a Resources folder, addressed without their last extension: "Models/pickup.glb" finds pickup.glb.bytes. Loading twice returns
    /// the same object until it is destroyed or unloaded. Hosts choose where files come from through <see cref="AssetLibrary"/>.
    /// </summary>
    public sealed class Resources
    {
        public static T Load<T>(string path) where T : Object => (T)AssetLibrary.Load(path, typeof(T));
        public static Object Load(string path) => AssetLibrary.Load(path, typeof(Object));
        public static Object Load(string path, Type systemTypeInstance) => AssetLibrary.Load(path, systemTypeInstance);
        /// <summary>Everything of the type in a folder and below, or the single asset with that path. Sorted by path.</summary>
        public static T[] LoadAll<T>(string path) where T : Object { var l = new List<T>(); foreach (var o in AssetLibrary.LoadAll(path, typeof(T))) l.Add((T)o); return l.ToArray(); }
        public static Object[] LoadAll(string path) => LoadAll(path, typeof(Object));
        public static Object[] LoadAll(string path, Type systemTypeInstance) => AssetLibrary.LoadAll(path, systemTypeInstance).ToArray();
        public static void UnloadAsset(Object assetToUnload) => AssetLibrary.Unload(assetToUnload);
        /// <summary>Has no effect: nothing counts references here. Destroy or UnloadAsset frees memory.</summary>
        public static void UnloadUnusedAssets() { }
    }
}
