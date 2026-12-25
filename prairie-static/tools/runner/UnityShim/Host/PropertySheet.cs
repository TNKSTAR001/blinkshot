using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PrairieStatic.Runner
{
    internal enum PropertyKind : byte { None, Float, Int, Vector, Color, Matrix, FloatArray, VectorArray, MatrixArray, Texture }

    /// <summary>
    /// Shader values by property id: the storage behind materials, property blocks and globals. Values sit in one float array; the index is an
    /// open-addressed table, so a lookup is a multiply and usually one probe. Colours keep both their linear value (what shaders receive) and the original.
    /// </summary>
    internal sealed class PropertySheet
    {
        internal struct Slot { public int Id; public PropertyKind Kind; public int Offset, Count, Capacity; }

        Slot[] slots = new Slot[8]; int slotCount;
        int[] table = NewTable(16);
        float[] data = new float[32]; int used;
        object[] textures = new object[4]; int textureCount;
        /// <summary>Changes with every effective write.</summary>
        public int Version { get; private set; }

        static int[] NewTable(int size) { var t = new int[size]; Array.Fill(t, -1); return t; }
        static uint Hash(int id) => (uint)id * 2654435769u;

        public bool IsEmpty => slotCount == 0;
        public ReadOnlySpan<Slot> Slots => slots.AsSpan(0, slotCount);
        public ReadOnlySpan<float> Values(in Slot s) => data.AsSpan(s.Offset, Floats(s.Kind, s.Count));

        /// <summary>Index of the property, or -1.</summary>
        public int Find(int id)
        {
            int mask = table.Length - 1; for (int i = (int)(Hash(id) >> 7) & mask; ; i = i + 1 & mask) { int s = table[i]; if (s < 0) return -1; if (slots[s].Id == id) return s; }
        }
        public ref readonly Slot At(int index) => ref slots[index];
        public ReadOnlySpan<float> ValuesAt(int index) { ref Slot s = ref slots[index]; return data.AsSpan(s.Offset, Floats(s.Kind, s.Count)); }

        static int Floats(PropertyKind k, int count)
        {
            switch (k)
            {
                case PropertyKind.Float: return 1; case PropertyKind.Int: return 2; case PropertyKind.Vector: return 4; case PropertyKind.Color: return 8; case PropertyKind.Matrix: return 16;
                case PropertyKind.FloatArray: return count; case PropertyKind.VectorArray: return count * 4; case PropertyKind.MatrixArray: return count * 16; default: return 0;
            }
        }

        void Rehash(int size)
        {
            table = NewTable(size); int mask = size - 1; for (int s = 0; s < slotCount; s++) { int i = (int)(Hash(slots[s].Id) >> 7) & mask; while (table[i] >= 0) i = i + 1 & mask; table[i] = s; }
        }
        /// <summary>Finds or creates the slot and makes room for its values. True when the slot already held the same kind and size.</summary>
        bool Prepare(int id, PropertyKind kind, int count, out int index)
        {
            index = Find(id); int need = Floats(kind, count);
            if (index >= 0)
            {
                ref Slot s = ref slots[index]; bool same = s.Kind == kind && s.Count == count;
                if (need > s.Capacity) { s.Offset = Reserve(need); s.Capacity = need; }
                s.Kind = kind; s.Count = count; return same;
            }
            if (slotCount == slots.Length) Array.Resize(ref slots, slots.Length * 2); index = slotCount++; slots[index] = new Slot { Id = id, Kind = kind, Offset = need > 0 ? Reserve(need) : 0, Count = count, Capacity = need };
            if (slotCount * 2 > table.Length) Rehash(table.Length * 2); else { int mask = table.Length - 1, i = (int)(Hash(id) >> 7) & mask; while (table[i] >= 0) i = i + 1 & mask; table[i] = index; }
            return false;
        }
        int Reserve(int n) { if (used + n > data.Length) Array.Resize(ref data, Math.Max(data.Length * 2, used + n)); int o = used; used += n; return o; }

        void Write(int id, PropertyKind kind, int count, ReadOnlySpan<float> v)
        {
            bool same = Prepare(id, kind, count, out int i); var dst = data.AsSpan(slots[i].Offset, v.Length);
            // Compared as bits: NaN equals itself, and 0 differs from -0.
            if (same && MemoryMarshal.AsBytes(v).SequenceEqual(MemoryMarshal.AsBytes(dst))) return; v.CopyTo(dst); Version++;
        }
        public void SetFloat(int id, float v) => Write(id, PropertyKind.Float, 1, MemoryMarshal.CreateReadOnlySpan(ref v, 1));
        /// <summary>Integers keep their exact bits beside the float value, for shaders that declare an int.</summary>
        public void SetInteger(int id, int v) { Span<float> f = stackalloc float[2] { v, BitConverter.Int32BitsToSingle(v) }; Write(id, PropertyKind.Int, 1, f); }
        public void SetVector(int id, Vector4 v) { Span<float> f = stackalloc float[4] { v.x, v.y, v.z, v.w }; Write(id, PropertyKind.Vector, 1, f); }
        /// <summary>The shader sees <paramref name="shaderValue"/>; GetColor returns <paramref name="original"/>.</summary>
        public void SetColor(int id, Color original, Color shaderValue)
        {
            Span<float> f = stackalloc float[8] { shaderValue.r, shaderValue.g, shaderValue.b, shaderValue.a, original.r, original.g, original.b, original.a }; Write(id, PropertyKind.Color, 1, f);
        }
        public void SetMatrix(int id, Matrix4x4 m) => Write(id, PropertyKind.Matrix, 1, MemoryMarshal.Cast<Matrix4x4, float>(MemoryMarshal.CreateReadOnlySpan(ref m, 1)));
        public void SetFloatArray(int id, ReadOnlySpan<float> v) => Write(id, PropertyKind.FloatArray, v.Length, v);
        public void SetVectorArray(int id, ReadOnlySpan<Vector4> v) => Write(id, PropertyKind.VectorArray, v.Length, MemoryMarshal.Cast<Vector4, float>(v));
        public void SetMatrixArray(int id, ReadOnlySpan<Matrix4x4> v) => Write(id, PropertyKind.MatrixArray, v.Length, MemoryMarshal.Cast<Matrix4x4, float>(v));
        /// <summary>Texture references are kept outside the value array: Offset is their index, Count is 1 for the depth part of a render texture.</summary>
        public void SetTexture(int id, Texture t, bool depthPart = false)
        {
            int i = Find(id); if (i >= 0 && slots[i].Kind == PropertyKind.Texture) { ref Slot s = ref slots[i]; if (ReferenceEquals(textures[s.Offset], t) && s.Count == (depthPart ? 1 : 0)) return; textures[s.Offset] = t; s.Count = depthPart ? 1 : 0; Version++; return; }
            Prepare(id, PropertyKind.Texture, depthPart ? 1 : 0, out i); if (textureCount == textures.Length) Array.Resize(ref textures, textures.Length * 2); slots[i].Offset = textureCount; slots[i].Capacity = 0; textures[textureCount++] = t; Version++;
        }

        public Texture TextureAt(int index) => (Texture)textures[slots[index].Offset];
        public Texture GetTexture(int id) { int i = Find(id); return i >= 0 && slots[i].Kind == PropertyKind.Texture ? (Texture)textures[slots[i].Offset] : null; }
        public float GetFloat(int id) { int i = Find(id); return i >= 0 && slots[i].Kind != PropertyKind.Texture && slots[i].Count > 0 ? data[slots[i].Offset] : 0f; }
        public int GetInteger(int id) { int i = Find(id); if (i < 0 || slots[i].Kind == PropertyKind.Texture) return 0; return slots[i].Kind == PropertyKind.Int ? BitConverter.SingleToInt32Bits(data[slots[i].Offset + 1]) : (int)data[slots[i].Offset]; }
        public Vector4 GetVector(int id)
        {
            int i = Find(id); if (i < 0) return default; ref Slot s = ref slots[i]; if (s.Kind == PropertyKind.Float || s.Kind == PropertyKind.Int) return new Vector4(data[s.Offset], 0f, 0f, 0f);
            // A colour read as a vector gives the original numbers, as Unity does.
            int o = s.Kind == PropertyKind.Color ? s.Offset + 4 : s.Offset; return s.Kind == PropertyKind.Vector || s.Kind == PropertyKind.Color ? new Vector4(data[o], data[o + 1], data[o + 2], data[o + 3]) : default;
        }
        public Color GetColor(int id) { var v = GetVector(id); return new Color(v.x, v.y, v.z, v.w); }
        public Matrix4x4 GetMatrix(int id) { int i = Find(id); return i >= 0 && slots[i].Kind == PropertyKind.Matrix ? MemoryMarshal.Cast<float, Matrix4x4>(data.AsSpan(slots[i].Offset, 16))[0] : Matrix4x4.zero; }
        public T[] GetArray<T>(int id, PropertyKind kind) where T : struct { int i = Find(id); return i >= 0 && slots[i].Kind == kind ? MemoryMarshal.Cast<float, T>(ValuesAt(i)).ToArray() : null; }

        public bool Has(int id) => Find(id) >= 0;
        public bool Has(int id, PropertyKind kind)
        {
            int i = Find(id); if (i < 0) return false; var k = slots[i].Kind;
            return k == kind || kind == PropertyKind.Vector && k == PropertyKind.Color || kind == PropertyKind.Color && k == PropertyKind.Vector || kind == PropertyKind.Float && k == PropertyKind.Int || kind == PropertyKind.Int && k == PropertyKind.Float;
        }
        public void Clear()
        {
            if (slotCount == 0) return; slotCount = 0; used = 0; Array.Clear(textures, 0, textureCount); textureCount = 0; Array.Fill(table, -1); Version++;
        }
        public void CopyFrom(PropertySheet o)
        {
            if (slots.Length < o.slotCount) slots = new Slot[o.slots.Length]; Array.Copy(o.slots, slots, o.slotCount); slotCount = o.slotCount;
            if (table.Length != o.table.Length) table = new int[o.table.Length]; Array.Copy(o.table, table, table.Length);
            if (data.Length < o.used) data = new float[o.data.Length]; Array.Copy(o.data, data, o.used); used = o.used;
            if (textures.Length < o.textureCount) textures = new object[o.textures.Length]; else if (textureCount > o.textureCount) Array.Clear(textures, o.textureCount, textureCount - o.textureCount);
            Array.Copy(o.textures, textures, o.textureCount); textureCount = o.textureCount; Version++;
        }
        /// <summary>Overwrites only what the other sheet defines.</summary>
        public void Merge(PropertySheet o)
        {
            for (int i = 0; i < o.slotCount; i++) { ref Slot s = ref o.slots[i]; if (s.Kind == PropertyKind.Texture) SetTexture(s.Id, (Texture)o.textures[s.Offset], s.Count == 1); else Write(s.Id, s.Kind, s.Count, o.data.AsSpan(s.Offset, Floats(s.Kind, s.Count))); }
        }
    }

    /// <summary>Property names to small dense integers, shared by everything that speaks of shader properties.</summary>
    internal static class PropertyIds
    {
        static readonly Dictionary<string, int> Ids = new Dictionary<string, int>(256); static readonly List<string> Names = new List<string>(256) { "" };
        public static int Get(string name)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            lock (Ids) { if (Ids.TryGetValue(name, out int id)) return id; id = Names.Count; Names.Add(name); Ids[name] = id; return id; }
        }
        public static string Name(int id) { lock (Ids) return (uint)id < (uint)Names.Count ? Names[id] : "#" + id; }
    }
}
