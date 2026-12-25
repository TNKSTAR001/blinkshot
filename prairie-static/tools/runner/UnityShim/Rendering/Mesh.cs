using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace UnityEngine
{
    /// <summary>
    /// Mesh data in one of two forms. The classic calls (SetVertices, SetNormals, SetUVs ...) keep one typed array per attribute; SetVertexBufferParams
    /// and SetVertexBufferData keep raw streams in the caller's layout. Reading converts when needed. Indices are held as ints and narrowed on upload.
    /// </summary>
    public sealed class Mesh : Object
    {
        int count;
        Vector3[] pos, nrm; Vector4[] tan; Color32[] col32; Color[] col; readonly Array[] uvs = new Array[8]; BoneWeight[] weights; Matrix4x4[] poses = Array.Empty<Matrix4x4>();
        VertexAttributeDescriptor[] rawLayout; byte[][] raw; int[] rawStride;
        int[] idx = Array.Empty<int>(); int idxCount; IndexFormat format;
        SubMeshDescriptor[] subs = { new SubMeshDescriptor(0, 0) };
        Bounds box; bool readable = true;

        internal object gpu;
        /// <summary>Bumped on writes; the backend re-uploads the part that changed.</summary>
        internal int vertexVersion, indexVersion;
        internal bool dynamic;

        public Mesh() { }

        public int vertexCount => count;
        public IndexFormat indexFormat { get => format; set => format = value; }
        public bool isReadable => readable;
        public Bounds bounds { get => box; set => box = value; }
        public Matrix4x4[] bindposes { get => (Matrix4x4[])poses.Clone(); set => poses = value == null ? Array.Empty<Matrix4x4>() : (Matrix4x4[])value.Clone(); }
        public int bindposeCount => poses.Length;
        internal Matrix4x4[] BindPosesRaw => poses;
        internal BoneWeight[] WeightsRaw => weights;
        /// <summary>Morph targets are not supported by the runner.</summary>
        public int blendShapeCount => 0;
        public int vertexBufferCount => raw != null ? raw.Length : 1;

        void CheckAlive() { ThrowIfDestroyed(); if (!readable) throw new InvalidOperationException("Mesh '" + name + "' is not readable: UploadMeshData(true) released its data."); }

        // ---- typed attributes

        /// <summary>Copies into an existing array of the right size when there is one, so per-frame updates do not allocate.</summary>
        static void Store<T>(ref T[] slot, ReadOnlySpan<T> v) { if (slot == null || slot.Length != v.Length) slot = new T[v.Length]; v.CopyTo(slot); }
        void SetAttribute<T>(ref T[] slot, ReadOnlySpan<T> v, string what)
        {
            CheckAlive(); Unpack(); if (v.Length == 0) { slot = null; vertexVersion++; return; }
            if (v.Length != count) throw new ArgumentException("Mesh." + what + " is out of bounds. The supplied array needs to be the same size as the Mesh.vertices array (" + v.Length + " != " + count + ").");
            Store(ref slot, v); vertexVersion++;
        }
        void SetPositions(ReadOnlySpan<Vector3> v, MeshUpdateFlags flags)
        {
            CheckAlive(); Unpack(); if (v.Length != count) Resize(v.Length); Store(ref pos, v); vertexVersion++; if ((flags & MeshUpdateFlags.DontRecalculateBounds) == 0 && idxCount == 0) box = BoundsOf(pos, 0, count);
        }
        void Resize(int n)
        {
            count = n; if (nrm != null) Array.Resize(ref nrm, n); if (tan != null) Array.Resize(ref tan, n); if (col32 != null) Array.Resize(ref col32, n); if (col != null) Array.Resize(ref col, n); if (weights != null) Array.Resize(ref weights, n);
            for (int i = 0; i < 8; i++) if (uvs[i] is Vector2[] a) { Array.Resize(ref a, n); uvs[i] = a; } else if (uvs[i] is Vector3[] b) { Array.Resize(ref b, n); uvs[i] = b; } else if (uvs[i] is Vector4[] c) { Array.Resize(ref c, n); uvs[i] = c; }
        }
        static T[] Copy<T>(T[] a) => a == null ? Array.Empty<T>() : (T[])a.Clone();
        static void Fill<T>(List<T> to, T[] a) { if (to == null) throw new ArgumentNullException("The result list cannot be null."); to.Clear(); if (a != null) to.AddRange(a); }

        public Vector3[] vertices { get { Unpack(); return Copy(pos); } set => SetPositions(value, 0); }
        public Vector3[] normals { get { Unpack(); return Copy(nrm); } set => SetAttribute(ref nrm, value, "normals"); }
        public Vector4[] tangents { get { Unpack(); return Copy(tan); } set => SetAttribute(ref tan, value, "tangents"); }
        public Color32[] colors32 { get { Unpack(); return col32 != null ? Copy(col32) : col != null ? Array.ConvertAll(col, c => (Color32)c) : Array.Empty<Color32>(); } set { col = null; SetAttribute(ref col32, value, "colors32"); } }
        public Color[] colors { get { Unpack(); return col != null ? Copy(col) : col32 != null ? Array.ConvertAll(col32, c => (Color)c) : Array.Empty<Color>(); } set { col32 = null; SetAttribute(ref col, value, "colors"); } }
        public BoneWeight[] boneWeights { get { Unpack(); return Copy(weights); } set => SetAttribute(ref weights, value, "boneWeights"); }
        public Vector2[] uv { get => Uv2(0); set => SetUv<Vector2>(0, value); }
        public Vector2[] uv2 { get => Uv2(1); set => SetUv<Vector2>(1, value); }
        public Vector2[] uv3 { get => Uv2(2); set => SetUv<Vector2>(2, value); }
        public Vector2[] uv4 { get => Uv2(3); set => SetUv<Vector2>(3, value); }
        public Vector2[] uv5 { get => Uv2(4); set => SetUv<Vector2>(4, value); }
        public Vector2[] uv6 { get => Uv2(5); set => SetUv<Vector2>(5, value); }
        public Vector2[] uv7 { get => Uv2(6); set => SetUv<Vector2>(6, value); }
        public Vector2[] uv8 { get => Uv2(7); set => SetUv<Vector2>(7, value); }

        static ReadOnlySpan<T> Span<T>(List<T> l) => l == null ? default : CollectionsMarshal.AsSpan(l);
        static ReadOnlySpan<T> Span<T>(List<T> l, int start, int length) => CollectionsMarshal.AsSpan(l).Slice(start, length);
        public void SetVertices(List<Vector3> inVertices) => SetPositions(Span(inVertices), 0);
        public void SetVertices(List<Vector3> inVertices, int start, int length) => SetPositions(Span(inVertices, start, length), 0);
        public void SetVertices(List<Vector3> inVertices, int start, int length, MeshUpdateFlags flags) => SetPositions(Span(inVertices, start, length), flags);
        public void SetVertices(Vector3[] inVertices) => SetPositions(inVertices, 0);
        public void SetVertices(Vector3[] inVertices, int start, int length) => SetPositions(inVertices.AsSpan(start, length), 0);
        public void SetVertices(Vector3[] inVertices, int start, int length, MeshUpdateFlags flags) => SetPositions(inVertices.AsSpan(start, length), flags);
        public void GetVertices(List<Vector3> vertices) { Unpack(); Fill(vertices, pos); }
        public void SetNormals(List<Vector3> inNormals) => SetAttribute(ref nrm, Span(inNormals), "normals");
        public void SetNormals(List<Vector3> inNormals, int start, int length) => SetAttribute(ref nrm, Span(inNormals, start, length), "normals");
        public void SetNormals(List<Vector3> inNormals, int start, int length, MeshUpdateFlags flags) => SetAttribute(ref nrm, Span(inNormals, start, length), "normals");
        public void SetNormals(Vector3[] inNormals) => SetAttribute(ref nrm, inNormals, "normals");
        public void SetNormals(Vector3[] inNormals, int start, int length) => SetAttribute(ref nrm, inNormals.AsSpan(start, length), "normals");
        public void SetNormals(Vector3[] inNormals, int start, int length, MeshUpdateFlags flags) => SetAttribute(ref nrm, inNormals.AsSpan(start, length), "normals");
        public void GetNormals(List<Vector3> normals) { Unpack(); Fill(normals, nrm); }
        public void SetTangents(List<Vector4> inTangents) => SetAttribute(ref tan, Span(inTangents), "tangents");
        public void SetTangents(List<Vector4> inTangents, int start, int length) => SetAttribute(ref tan, Span(inTangents, start, length), "tangents");
        public void SetTangents(List<Vector4> inTangents, int start, int length, MeshUpdateFlags flags) => SetAttribute(ref tan, Span(inTangents, start, length), "tangents");
        public void SetTangents(Vector4[] inTangents) => SetAttribute(ref tan, inTangents, "tangents");
        public void SetTangents(Vector4[] inTangents, int start, int length) => SetAttribute(ref tan, inTangents.AsSpan(start, length), "tangents");
        public void SetTangents(Vector4[] inTangents, int start, int length, MeshUpdateFlags flags) => SetAttribute(ref tan, inTangents.AsSpan(start, length), "tangents");
        public void GetTangents(List<Vector4> tangents) { Unpack(); Fill(tangents, tan); }
        void SetByteColors(ReadOnlySpan<Color32> v) { col = null; SetAttribute(ref col32, v, "colors"); }
        void SetFloatColors(ReadOnlySpan<Color> v) { col32 = null; SetAttribute(ref col, v, "colors"); }
        public void SetColors(List<Color> inColors) => SetFloatColors(Span(inColors));
        public void SetColors(List<Color> inColors, int start, int length) => SetFloatColors(Span(inColors, start, length));
        public void SetColors(List<Color> inColors, int start, int length, MeshUpdateFlags flags) => SetFloatColors(Span(inColors, start, length));
        public void SetColors(Color[] inColors) => SetFloatColors(inColors);
        public void SetColors(Color[] inColors, int start, int length) => SetFloatColors(inColors.AsSpan(start, length));
        public void SetColors(Color[] inColors, int start, int length, MeshUpdateFlags flags) => SetFloatColors(inColors.AsSpan(start, length));
        public void SetColors(List<Color32> inColors) => SetByteColors(Span(inColors));
        public void SetColors(List<Color32> inColors, int start, int length) => SetByteColors(Span(inColors, start, length));
        public void SetColors(List<Color32> inColors, int start, int length, MeshUpdateFlags flags) => SetByteColors(Span(inColors, start, length));
        public void SetColors(Color32[] inColors) => SetByteColors(inColors);
        public void SetColors(Color32[] inColors, int start, int length) => SetByteColors(inColors.AsSpan(start, length));
        public void SetColors(Color32[] inColors, int start, int length, MeshUpdateFlags flags) => SetByteColors(inColors.AsSpan(start, length));
        public void GetColors(List<Color> colors) => Fill(colors, this.colors);
        public void GetColors(List<Color32> colors) => Fill(colors, colors32);

        void SetUv<T>(int channel, ReadOnlySpan<T> v) where T : struct { if ((uint)channel > 7u) throw new IndexOutOfRangeException("The uv index is invalid. Must be in the range 0 to 7."); var a = uvs[channel] as T[]; SetAttribute(ref a, v, "uv"); uvs[channel] = a; }
        Vector2[] Uv2(int channel) { Unpack(); var l = new List<Vector2>(); GetUVs(channel, l); return l.ToArray(); }
        public void SetUVs(int channel, List<Vector2> uvs) => SetUv(channel, Span(uvs));
        public void SetUVs(int channel, List<Vector3> uvs) => SetUv(channel, Span(uvs));
        public void SetUVs(int channel, List<Vector4> uvs) => SetUv(channel, Span(uvs));
        public void SetUVs(int channel, List<Vector2> uvs, int start, int length) => SetUv(channel, Span(uvs, start, length));
        public void SetUVs(int channel, List<Vector2> uvs, int start, int length, MeshUpdateFlags flags) => SetUv(channel, Span(uvs, start, length));
        public void SetUVs(int channel, List<Vector3> uvs, int start, int length) => SetUv(channel, Span(uvs, start, length));
        public void SetUVs(int channel, List<Vector3> uvs, int start, int length, MeshUpdateFlags flags) => SetUv(channel, Span(uvs, start, length));
        public void SetUVs(int channel, List<Vector4> uvs, int start, int length) => SetUv(channel, Span(uvs, start, length));
        public void SetUVs(int channel, List<Vector4> uvs, int start, int length, MeshUpdateFlags flags) => SetUv(channel, Span(uvs, start, length));
        public void SetUVs(int channel, Vector2[] uvs) => SetUv<Vector2>(channel, uvs);
        public void SetUVs(int channel, Vector3[] uvs) => SetUv<Vector3>(channel, uvs);
        public void SetUVs(int channel, Vector4[] uvs) => SetUv<Vector4>(channel, uvs);
        public void SetUVs(int channel, Vector2[] uvs, int start, int length) => SetUv<Vector2>(channel, uvs.AsSpan(start, length));
        public void SetUVs(int channel, Vector2[] uvs, int start, int length, MeshUpdateFlags flags) => SetUv<Vector2>(channel, uvs.AsSpan(start, length));
        public void SetUVs(int channel, Vector3[] uvs, int start, int length) => SetUv<Vector3>(channel, uvs.AsSpan(start, length));
        public void SetUVs(int channel, Vector3[] uvs, int start, int length, MeshUpdateFlags flags) => SetUv<Vector3>(channel, uvs.AsSpan(start, length));
        public void SetUVs(int channel, Vector4[] uvs, int start, int length) => SetUv<Vector4>(channel, uvs.AsSpan(start, length));
        public void SetUVs(int channel, Vector4[] uvs, int start, int length, MeshUpdateFlags flags) => SetUv<Vector4>(channel, uvs.AsSpan(start, length));
        public void GetUVs(int channel, List<Vector2> uvs) { Unpack(); uvs.Clear(); foreach (var v in Uv4(channel)) uvs.Add(new Vector2(v.x, v.y)); }
        public void GetUVs(int channel, List<Vector3> uvs) { Unpack(); uvs.Clear(); foreach (var v in Uv4(channel)) uvs.Add(new Vector3(v.x, v.y, v.z)); }
        public void GetUVs(int channel, List<Vector4> uvs) { Unpack(); uvs.Clear(); uvs.AddRange(Uv4(channel)); }
        Vector4[] Uv4(int channel)
        {
            switch (uvs[channel]) { case Vector2[] a: return Array.ConvertAll(a, v => new Vector4(v.x, v.y, 0f, 0f)); case Vector3[] b: return Array.ConvertAll(b, v => new Vector4(v.x, v.y, v.z, 0f)); case Vector4[] c: return c; default: return Array.Empty<Vector4>(); }
        }

        // ---- raw streams

        public void SetVertexBufferParams(int vertexCount, params VertexAttributeDescriptor[] attributes)
        {
            CheckAlive(); if (attributes == null || attributes.Length == 0) attributes = new[] { new VertexAttributeDescriptor(VertexAttribute.Position) };
            int streams = 0; foreach (var a in attributes) { if (a.stream > 3) throw new ArgumentException("Vertex stream must be 0..3."); if (a.Bytes % 4 != 0) throw new ArgumentException("Vertex attribute " + a + " is not a multiple of 4 bytes."); streams = Math.Max(streams, a.stream + 1); }
            rawLayout = (VertexAttributeDescriptor[])attributes.Clone(); Array.Sort(rawLayout, (x, y) => x.stream != y.stream ? x.stream.CompareTo(y.stream) : x.attribute.CompareTo(y.attribute));
            rawStride = new int[streams]; foreach (var a in rawLayout) rawStride[a.stream] += a.Bytes; if (raw == null || raw.Length != streams) raw = new byte[streams][]; for (int s = 0; s < streams; s++) if (raw[s] == null || raw[s].Length != rawStride[s] * vertexCount) raw[s] = new byte[rawStride[s] * vertexCount];
            DropTyped(); count = vertexCount; vertexVersion++;
        }
        void DropTyped() { pos = nrm = null; tan = null; col32 = null; col = null; weights = null; Array.Clear(uvs, 0, 8); }
        public void SetVertexBufferData<T>(T[] data, int dataStart, int meshBufferStart, int count, int stream = 0, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct => SetRaw<T>(data.AsSpan(dataStart, count), meshBufferStart, stream);
        public void SetVertexBufferData<T>(List<T> data, int dataStart, int meshBufferStart, int count, int stream = 0, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct => SetRaw(Span(data, dataStart, count), meshBufferStart, stream);
        void SetRaw<T>(ReadOnlySpan<T> data, int start, int stream) where T : struct
        {
            CheckAlive(); if (raw == null) throw new InvalidOperationException("Call SetVertexBufferParams before SetVertexBufferData."); MemoryMarshal.AsBytes(data).CopyTo(raw[stream].AsSpan(start * System.Runtime.CompilerServices.Unsafe.SizeOf<T>())); vertexVersion++;
        }
        /// <summary>Switches from raw streams to typed arrays, decoding what is there.</summary>
        void Unpack()
        {
            if (raw == null) return; var layout = rawLayout; var data = raw; var stride = rawStride; raw = null; rawLayout = null; rawStride = null; var at = new int[data.Length];
            foreach (var a in layout)
            {
                var v = new Vector4[count]; int o = at[a.stream]; at[a.stream] += a.Bytes; for (int i = 0; i < count; i++) v[i] = Decode(data[a.stream].AsSpan(o + i * stride[a.stream]), a.format, a.dimension);
                switch (a.attribute)
                {
                    case VertexAttribute.Position: pos = Array.ConvertAll(v, x => (Vector3)x); break; case VertexAttribute.Normal: nrm = Array.ConvertAll(v, x => (Vector3)x); break; case VertexAttribute.Tangent: tan = v; break;
                    case VertexAttribute.Color: if (a.format == VertexAttributeFormat.UNorm8) col32 = Array.ConvertAll(v, x => (Color32)(Color)x); else col = Array.ConvertAll(v, x => (Color)x); break;
                    case VertexAttribute.BlendWeight: weights ??= new BoneWeight[count]; for (int i = 0; i < count; i++) { weights[i].weight0 = v[i].x; weights[i].weight1 = v[i].y; weights[i].weight2 = v[i].z; weights[i].weight3 = v[i].w; } break;
                    case VertexAttribute.BlendIndices: weights ??= new BoneWeight[count]; for (int i = 0; i < count; i++) { weights[i].boneIndex0 = (int)v[i].x; weights[i].boneIndex1 = (int)v[i].y; weights[i].boneIndex2 = (int)v[i].z; weights[i].boneIndex3 = (int)v[i].w; } break;
                    default: { int c = a.attribute - VertexAttribute.TexCoord0; uvs[c] = a.dimension <= 2 ? Array.ConvertAll(v, x => (Vector2)x) : a.dimension == 3 ? Array.ConvertAll(v, x => (Vector3)x) : (Array)v; break; }
                }
            }
            if (pos == null) pos = new Vector3[count];
        }
        static Vector4 Decode(ReadOnlySpan<byte> b, VertexAttributeFormat f, int dim)
        {
            Vector4 v = default; int size = VertexAttributeDescriptor.ComponentBytes(f);
            for (int i = 0; i < dim; i++)
            {
                var c = b.Slice(i * size, size);
                switch (f)
                {
                    case VertexAttributeFormat.Float32: v[i] = BitConverter.ToSingle(c); break; case VertexAttributeFormat.Float16: v[i] = Mathf.HalfToFloat(BitConverter.ToUInt16(c)); break;
                    case VertexAttributeFormat.UNorm8: v[i] = c[0] / 255f; break; case VertexAttributeFormat.SNorm8: v[i] = Math.Max(-1f, (sbyte)c[0] / 127f); break;
                    case VertexAttributeFormat.UNorm16: v[i] = BitConverter.ToUInt16(c) / 65535f; break; case VertexAttributeFormat.SNorm16: v[i] = Math.Max(-1f, BitConverter.ToInt16(c) / 32767f); break;
                    case VertexAttributeFormat.UInt8: v[i] = c[0]; break; case VertexAttributeFormat.SInt8: v[i] = (sbyte)c[0]; break; case VertexAttributeFormat.UInt16: v[i] = BitConverter.ToUInt16(c); break; case VertexAttributeFormat.SInt16: v[i] = BitConverter.ToInt16(c); break;
                    case VertexAttributeFormat.UInt32: v[i] = BitConverter.ToUInt32(c); break; default: v[i] = BitConverter.ToInt32(c); break;
                }
            }
            return v;
        }

        public VertexAttributeDescriptor[] GetVertexAttributes() { if (raw != null) return (VertexAttributeDescriptor[])rawLayout.Clone(); var l = new List<VertexAttributeDescriptor>(); TypedLayout(l, false); return l.ToArray(); }
        public int vertexAttributeCount => GetVertexAttributes().Length;
        public bool HasVertexAttribute(VertexAttribute attr) { foreach (var a in GetVertexAttributes()) if (a.attribute == attr) return true; return false; }
        public int GetVertexAttributeDimension(VertexAttribute attr) { foreach (var a in GetVertexAttributes()) if (a.attribute == attr) return a.dimension; return 0; }
        public VertexAttributeFormat GetVertexAttributeFormat(VertexAttribute attr) { foreach (var a in GetVertexAttributes()) if (a.attribute == attr) return a.format; return 0; }
        public int GetVertexAttributeStream(VertexAttribute attr) { foreach (var a in GetVertexAttributes()) if (a.attribute == attr) return a.stream; return -1; }
        public int GetVertexBufferStride(int stream) { if (raw != null) return stream < rawStride.Length ? rawStride[stream] : 0; int n = 0; foreach (var a in GetVertexAttributes()) if (a.stream == stream) n += a.Bytes; return n; }

        // ---- what the backend uploads

        /// <summary>Layout of the typed arrays. On the GPU positions have a stream of their own, which is all that shadow and depth passes read.</summary>
        void TypedLayout(List<VertexAttributeDescriptor> l, bool forGpu)
        {
            int rest = forGpu ? 1 : 0; l.Add(new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0));
            if (nrm != null) l.Add(new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3, rest)); if (tan != null) l.Add(new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4, rest));
            if (col32 != null) l.Add(new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, rest)); else if (col != null) l.Add(new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4, rest));
            for (int i = 0; i < 8; i++) if (uvs[i] != null) l.Add(new VertexAttributeDescriptor(VertexAttribute.TexCoord0 + i, VertexAttributeFormat.Float32, uvs[i] is Vector2[] ? 2 : uvs[i] is Vector3[] ? 3 : 4, rest));
            if (weights != null && !forGpu) { l.Add(new VertexAttributeDescriptor(VertexAttribute.BlendWeight, VertexAttributeFormat.Float32, 4, rest)); l.Add(new VertexAttributeDescriptor(VertexAttribute.BlendIndices, VertexAttributeFormat.UInt32, 4, rest)); }
        }
        /// <summary>Layout and byte streams to upload. Returns the caller's own buffers in raw mode, or fills <paramref name="scratch"/> with interleaved data.</summary>
        internal void GetGpuVertices(List<VertexAttributeDescriptor> layout, byte[][] streams, int[] strides, out int streamCount, ref byte[] scratch0, ref byte[] scratch1)
        {
            layout.Clear();
            if (raw != null) { layout.AddRange(rawLayout); streamCount = raw.Length; for (int s = 0; s < raw.Length; s++) { streams[s] = raw[s]; strides[s] = rawStride[s]; } return; }
            TypedLayout(layout, true); int stride = 0; for (int i = 1; i < layout.Count; i++) stride += layout[i].Bytes;
            if (scratch0 == null || scratch0.Length < count * 12) scratch0 = new byte[count * 12]; if (pos != null) MemoryMarshal.AsBytes<Vector3>(pos).CopyTo(scratch0); streams[0] = scratch0; strides[0] = 12; streamCount = 1; if (stride == 0) return;
            if (scratch1 == null || scratch1.Length < count * stride) scratch1 = new byte[count * stride]; int o = 0;
            if (nrm != null) Weave<Vector3>(nrm, scratch1, stride, ref o); if (tan != null) Weave<Vector4>(tan, scratch1, stride, ref o); if (col32 != null) Weave<Color32>(col32, scratch1, stride, ref o); else if (col != null) Weave<Color>(col, scratch1, stride, ref o);
            for (int i = 0; i < 8; i++) if (uvs[i] is Vector2[] a) Weave<Vector2>(a, scratch1, stride, ref o); else if (uvs[i] is Vector3[] b) Weave<Vector3>(b, scratch1, stride, ref o); else if (uvs[i] is Vector4[] c) Weave<Vector4>(c, scratch1, stride, ref o);
            streams[1] = scratch1; strides[1] = stride; streamCount = 2;
        }
        static unsafe void Weave<T>(T[] src, byte[] dst, int stride, ref int offset) where T : unmanaged
        {
            if (src.Length > 0) fixed (T* s = src) fixed (byte* d = &dst[offset]) for (int i = 0; i < src.Length; i++) *(T*)(d + (long)i * stride) = s[i]; offset += sizeof(T);
        }
        internal Vector3[] PositionsRaw { get { Unpack(); return pos; } }
        internal Vector3[] NormalsRaw { get { Unpack(); return nrm; } }
        internal Vector4[] TangentsRaw { get { Unpack(); return tan; } }
        internal ReadOnlySpan<int> IndicesRaw => idx.AsSpan(0, idxCount);
        /// <summary>True when 16-bit indices are enough for every submesh.</summary>
        internal bool FitsShortIndices => count <= 65536;

        // ---- indices and submeshes

        public int subMeshCount
        {
            get => subs.Length;
            set { CheckAlive(); if (value < 1) value = 1; if (value == subs.Length) return; if (value < subs.Length) idxCount = Math.Min(idxCount, EndOf(value)); int old = subs.Length; Array.Resize(ref subs, value); for (int i = old; i < value; i++) subs[i] = new SubMeshDescriptor(idxCount, 0); indexVersion++; }
        }
        int EndOf(int n) { int e = 0; for (int i = 0; i < n; i++) e = Math.Max(e, subs[i].indexStart + subs[i].indexCount); return e; }

        void SetRange(ReadOnlySpan<int> v, MeshTopology topology, int submesh, bool calculateBounds, int baseVertex)
        {
            CheckAlive(); if ((uint)submesh >= (uint)subs.Length) throw new IndexOutOfRangeException("Failed setting triangles. Submesh index is out of bounds.");
            if (topology == MeshTopology.Triangles && v.Length % 3 != 0) throw new ArgumentException("Failed setting triangles. The number of supplied triangle indices must be a multiple of 3.");
            int lo = int.MaxValue, hi = -1; for (int i = 0; i < v.Length; i++) { if (v[i] < lo) lo = v[i]; if (v[i] > hi) hi = v[i]; }
            if (hi >= 0 && (lo + baseVertex < 0 || hi + baseVertex >= Count())) throw new ArgumentException("Failed setting triangles. Some indices are referencing out of bounds vertices (index " + (hi + baseVertex) + ", vertices " + Count() + ").");
            int[] quads = null; if (topology == MeshTopology.Quads) { quads = new int[v.Length / 4 * 6]; for (int q = 0, o = 0; q + 3 < v.Length; q += 4) { quads[o++] = v[q]; quads[o++] = v[q + 1]; quads[o++] = v[q + 2]; quads[o++] = v[q]; quads[o++] = v[q + 2]; quads[o++] = v[q + 3]; } topology = MeshTopology.Triangles; }
            ReadOnlySpan<int> src = quads ?? v; int start = subs[submesh].indexStart, oldCount = subs[submesh].indexCount, delta = src.Length - oldCount, tail = idxCount - (start + oldCount);
            if (idxCount + delta > idx.Length) { var bigger = new int[Math.Max(idxCount + delta, idx.Length * 3 / 2)]; Array.Copy(idx, bigger, idxCount); idx = bigger; }
            if (delta != 0 && tail > 0) Array.Copy(idx, start + oldCount, idx, start + oldCount + delta, tail);
            src.CopyTo(idx.AsSpan(start)); idxCount += delta; for (int i = 0; i < subs.Length; i++) if (i != submesh && subs[i].indexStart >= start + oldCount && (i > submesh || subs[i].indexCount > 0)) subs[i].indexStart += delta;
            subs[submesh].indexCount = src.Length; subs[submesh].topology = topology; subs[submesh].baseVertex = baseVertex; subs[submesh].firstVertex = hi >= 0 ? lo + baseVertex : 0; subs[submesh].vertexCount = hi >= 0 ? hi - lo + 1 : 0;
            if (hi >= 0) subs[submesh].bounds = RangeBounds(submesh); indexVersion++; if (calculateBounds) RecalculateBounds();
        }
        int Count() => count;
        Bounds RangeBounds(int s)
        {
            var p = PositionsForBounds(); if (p == null || subs[s].indexCount == 0) return default; Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity; int b = subs[s].baseVertex;
            for (int i = subs[s].indexStart, e = i + subs[s].indexCount; i < e; i++) { ref Vector3 v = ref p[idx[i] + b]; if (v.x < lo.x) lo.x = v.x; if (v.y < lo.y) lo.y = v.y; if (v.z < lo.z) lo.z = v.z; if (v.x > hi.x) hi.x = v.x; if (v.y > hi.y) hi.y = v.y; if (v.z > hi.z) hi.z = v.z; }
            var r = new Bounds(); r.SetMinMax(lo, hi); return r;
        }
        /// <summary>Positions without leaving raw mode.</summary>
        Vector3[] PositionsForBounds()
        {
            if (raw == null) return pos; int o = 0; foreach (var a in rawLayout) { if (a.attribute != VertexAttribute.Position) { if (a.stream == 0) o += a.Bytes; continue; } var p = new Vector3[count]; for (int i = 0; i < count; i++) p[i] = Decode(raw[a.stream].AsSpan((a.stream == 0 ? o : 0) + i * rawStride[a.stream]), a.format, a.dimension); return p; }
            return null;
        }

        public int[] triangles
        {
            get { var l = new List<int>(); for (int s = 0; s < subs.Length; s++) if (subs[s].topology == MeshTopology.Triangles) l.AddRange(GetIndices(s)); return l.ToArray(); }
            set { subMeshCount = 1; SetRange(value, MeshTopology.Triangles, 0, true, 0); }
        }
        public int[] GetTriangles(int submesh) => GetIndices(submesh, true);
        public int[] GetTriangles(int submesh, bool applyBaseVertex) => GetIndices(submesh, applyBaseVertex);
        public void GetTriangles(List<int> triangles, int submesh) => GetIndices(triangles, submesh, true);
        public void GetTriangles(List<int> triangles, int submesh, bool applyBaseVertex) => GetIndices(triangles, submesh, applyBaseVertex);
        public int[] GetIndices(int submesh) => GetIndices(submesh, true);
        public int[] GetIndices(int submesh, bool applyBaseVertex)
        {
            CheckAlive(); var s = subs[submesh]; var r = new int[s.indexCount]; Array.Copy(idx, s.indexStart, r, 0, r.Length); if (applyBaseVertex && s.baseVertex != 0) for (int i = 0; i < r.Length; i++) r[i] += s.baseVertex; return r;
        }
        public void GetIndices(List<int> indices, int submesh) => GetIndices(indices, submesh, true);
        public void GetIndices(List<int> indices, int submesh, bool applyBaseVertex) { indices.Clear(); indices.AddRange(GetIndices(submesh, applyBaseVertex)); }
        static int[] Widen(ReadOnlySpan<ushort> v) { var r = new int[v.Length]; for (int i = 0; i < r.Length; i++) r[i] = v[i]; return r; }
        public void SetTriangles(int[] triangles, int submesh) => SetRange(triangles, MeshTopology.Triangles, submesh, true, 0);
        public void SetTriangles(int[] triangles, int submesh, bool calculateBounds) => SetRange(triangles, MeshTopology.Triangles, submesh, calculateBounds, 0);
        public void SetTriangles(int[] triangles, int submesh, bool calculateBounds, int baseVertex) => SetRange(triangles, MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetTriangles(int[] triangles, int trianglesStart, int trianglesLength, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(triangles.AsSpan(trianglesStart, trianglesLength), MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetTriangles(ushort[] triangles, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Widen(triangles), MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetTriangles(ushort[] triangles, int trianglesStart, int trianglesLength, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Widen(triangles.AsSpan(trianglesStart, trianglesLength)), MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetTriangles(List<int> triangles, int submesh) => SetRange(Span(triangles), MeshTopology.Triangles, submesh, true, 0);
        public void SetTriangles(List<int> triangles, int submesh, bool calculateBounds) => SetRange(Span(triangles), MeshTopology.Triangles, submesh, calculateBounds, 0);
        public void SetTriangles(List<int> triangles, int submesh, bool calculateBounds, int baseVertex) => SetRange(Span(triangles), MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetTriangles(List<int> triangles, int trianglesStart, int trianglesLength, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Span(triangles, trianglesStart, trianglesLength), MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetTriangles(List<ushort> triangles, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Widen(Span(triangles)), MeshTopology.Triangles, submesh, calculateBounds, baseVertex);
        public void SetIndices(int[] indices, MeshTopology topology, int submesh) => SetRange(indices, topology, submesh, true, 0);
        public void SetIndices(int[] indices, MeshTopology topology, int submesh, bool calculateBounds) => SetRange(indices, topology, submesh, calculateBounds, 0);
        public void SetIndices(int[] indices, MeshTopology topology, int submesh, bool calculateBounds, int baseVertex) => SetRange(indices, topology, submesh, calculateBounds, baseVertex);
        public void SetIndices(int[] indices, int indicesStart, int indicesLength, MeshTopology topology, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(indices.AsSpan(indicesStart, indicesLength), topology, submesh, calculateBounds, baseVertex);
        public void SetIndices(ushort[] indices, MeshTopology topology, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Widen(indices), topology, submesh, calculateBounds, baseVertex);
        public void SetIndices(List<int> indices, MeshTopology topology, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Span(indices), topology, submesh, calculateBounds, baseVertex);
        public void SetIndices(List<int> indices, int indicesStart, int indicesLength, MeshTopology topology, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Span(indices, indicesStart, indicesLength), topology, submesh, calculateBounds, baseVertex);
        public void SetIndices(List<ushort> indices, MeshTopology topology, int submesh, bool calculateBounds = true, int baseVertex = 0) => SetRange(Widen(Span(indices)), topology, submesh, calculateBounds, baseVertex);

        public void SetIndexBufferParams(int indexCount, IndexFormat format) { CheckAlive(); this.format = format; if (idx.Length < indexCount) Array.Resize(ref idx, indexCount); idxCount = indexCount; indexVersion++; }
        public void SetIndexBufferData<T>(T[] data, int dataStart, int meshBufferStart, int count, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct => SetRawIndices<T>(data.AsSpan(dataStart, count), meshBufferStart);
        public void SetIndexBufferData<T>(List<T> data, int dataStart, int meshBufferStart, int count, MeshUpdateFlags flags = MeshUpdateFlags.Default) where T : struct => SetRawIndices(Span(data, dataStart, count), meshBufferStart);
        void SetRawIndices<T>(ReadOnlySpan<T> data, int start) where T : struct
        {
            CheckAlive(); var bytes = MemoryMarshal.AsBytes(data); if (start + (format == IndexFormat.UInt16 ? bytes.Length / 2 : bytes.Length / 4) > idxCount) throw new ArgumentException("Trying to write outside the index buffer: call SetIndexBufferParams first.");
            if (format == IndexFormat.UInt16) { var s = MemoryMarshal.Cast<byte, ushort>(bytes); for (int i = 0; i < s.Length; i++) idx[start + i] = s[i]; } else MemoryMarshal.Cast<byte, int>(bytes).CopyTo(idx.AsSpan(start)); indexVersion++;
        }
        public SubMeshDescriptor GetSubMesh(int index) => subs[index];
        public void SetSubMesh(int index, SubMeshDescriptor desc, MeshUpdateFlags flags = MeshUpdateFlags.Default)
        {
            CheckAlive(); if ((uint)index >= (uint)subs.Length) throw new IndexOutOfRangeException("SetSubMesh index out of range."); if (desc.indexStart < 0 || desc.indexStart + desc.indexCount > idxCount) throw new ArgumentException("Submesh indices are out of bounds."); if (desc.topology == MeshTopology.Quads) throw new NotSupportedException("Quad submeshes need SetIndices in the runner.");
            subs[index] = desc; if ((flags & MeshUpdateFlags.DontRecalculateBounds) == 0) { subs[index].bounds = RangeBounds(index); UniteBounds(); } indexVersion++;
        }
        public void SetSubMeshes(SubMeshDescriptor[] desc, MeshUpdateFlags flags = MeshUpdateFlags.Default) => SetSubMeshes(desc, 0, desc.Length, flags);
        public void SetSubMeshes(SubMeshDescriptor[] desc, int start, int count, MeshUpdateFlags flags = MeshUpdateFlags.Default) { if (subs.Length != count) Array.Resize(ref subs, Math.Max(1, count)); for (int i = 0; i < count; i++) SetSubMesh(i, desc[start + i], flags); }
        public void SetSubMeshes(List<SubMeshDescriptor> desc, MeshUpdateFlags flags = MeshUpdateFlags.Default) => SetSubMeshes(desc.ToArray(), flags);
        public MeshTopology GetTopology(int submesh) => subs[submesh].topology;
        public uint GetIndexStart(int submesh) => (uint)subs[submesh].indexStart;
        public uint GetIndexCount(int submesh) => (uint)subs[submesh].indexCount;
        public uint GetBaseVertex(int submesh) => (uint)subs[submesh].baseVertex;

        // ---- housekeeping

        public void Clear() => Clear(true);
        public void Clear(bool keepVertexLayout)
        {
            ThrowIfDestroyed(); readable = true; DropTyped(); raw = null; rawLayout = null; rawStride = null; count = 0; idxCount = 0; subs = new[] { new SubMeshDescriptor(0, 0) }; poses = Array.Empty<Matrix4x4>(); box = default; vertexVersion++; indexVersion++;
        }
        /// <summary>Tells the backend to expect new vertices often.</summary>
        public void MarkDynamic() => dynamic = true;
        public void MarkModified() { vertexVersion++; indexVersion++; }
        /// <summary>Uploads now. With <paramref name="markNoLongerReadable"/> the CPU copy is dropped, except for skinned meshes, whose vertices are read every frame.</summary>
        public void UploadMeshData(bool markNoLongerReadable)
        {
            CheckAlive(); GraphicsBackend.Current?.Upload(this); if (!markNoLongerReadable || GraphicsBackend.Current == null) return; readable = false; if (weights != null) return;
            DropTyped(); if (raw != null) for (int s = 0; s < raw.Length; s++) raw[s] = null; idx = Array.Empty<int>();
        }
        internal bool HasCpuData => pos != null || raw != null && raw.Length > 0 && raw[0] != null;
        public void Optimize() { }
        public void OptimizeIndexBuffers() { }
        public void OptimizeReorderVertexBuffer() { }

        static Bounds BoundsOf(Vector3[] p, int first, int n)
        {
            if (n == 0) return default; Vector3 lo = p[first], hi = lo; for (int i = first + 1; i < first + n; i++) { ref Vector3 v = ref p[i]; if (v.x < lo.x) lo.x = v.x; else if (v.x > hi.x) hi.x = v.x; if (v.y < lo.y) lo.y = v.y; else if (v.y > hi.y) hi.y = v.y; if (v.z < lo.z) lo.z = v.z; else if (v.z > hi.z) hi.z = v.z; }
            var b = new Bounds(); b.SetMinMax(lo, hi); return b;
        }
        void UniteBounds() { bool any = false; foreach (var s in subs) if (s.indexCount > 0) { if (any) box.Encapsulate(s.bounds); else box = s.bounds; any = true; } }
        public void RecalculateBounds() => RecalculateBounds(0);
        public void RecalculateBounds(MeshUpdateFlags flags) { CheckAlive(); var p = PositionsForBounds(); if (p == null) return; for (int s = 0; s < subs.Length; s++) if (subs[s].indexCount > 0) subs[s].bounds = RangeBounds(s); box = BoundsOf(p, 0, count); }
        public void RecalculateNormals() => RecalculateNormals(0);
        /// <summary>Area-weighted face normals averaged over triangles that share a vertex index.</summary>
        public void RecalculateNormals(MeshUpdateFlags flags)
        {
            CheckAlive(); Unpack(); if (nrm == null || nrm.Length != count) nrm = new Vector3[count]; else Array.Clear(nrm, 0, count);
            foreach (var s in subs) if (s.topology == MeshTopology.Triangles) for (int i = s.indexStart, e = i + s.indexCount; i + 2 < e; i += 3)
                    { int a = idx[i] + s.baseVertex, b = idx[i + 1] + s.baseVertex, c = idx[i + 2] + s.baseVertex; Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]); nrm[a] += n; nrm[b] += n; nrm[c] += n; }
            for (int i = 0; i < count; i++) nrm[i] = nrm[i].normalized; vertexVersion++;
        }
        public void RecalculateTangents() => RecalculateTangents(0);
        /// <summary>Tangents along +u with the bitangent sign in w, from the first UV set.</summary>
        public void RecalculateTangents(MeshUpdateFlags flags)
        {
            CheckAlive(); Unpack(); if (nrm == null) return; var uv = Uv4(0); if (uv.Length != count) return; var t = new Vector3[count]; var bt = new Vector3[count];
            foreach (var s in subs) if (s.topology == MeshTopology.Triangles) for (int i = s.indexStart, e = i + s.indexCount; i + 2 < e; i += 3)
                    {
                        int a = idx[i] + s.baseVertex, b = idx[i + 1] + s.baseVertex, c = idx[i + 2] + s.baseVertex; Vector3 e1 = pos[b] - pos[a], e2 = pos[c] - pos[a]; float x1 = uv[b].x - uv[a].x, y1 = uv[b].y - uv[a].y, x2 = uv[c].x - uv[a].x, y2 = uv[c].y - uv[a].y, det = x1 * y2 - x2 * y1;
                        if (Mathf.Abs(det) < 1e-20f) continue; float r = 1f / det; Vector3 td = (e1 * y2 - e2 * y1) * r, bd = (e2 * x1 - e1 * x2) * r; t[a] += td; t[b] += td; t[c] += td; bt[a] += bd; bt[b] += bd; bt[c] += bd;
                    }
            tan = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 n = nrm[i], v = t[i] - n * Vector3.Dot(n, t[i]); if (v.sqrMagnitude < 1e-20f) v = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right); v.Normalize(); tan[i] = new Vector4(v.x, v.y, v.z, Vector3.Dot(Vector3.Cross(n, v), bt[i]) < 0f ? -1f : 1f);
            }
            vertexVersion++;
        }

        public void CombineMeshes(CombineInstance[] combine) => CombineMeshes(combine, true, true);
        public void CombineMeshes(CombineInstance[] combine, bool mergeSubMeshes) => CombineMeshes(combine, mergeSubMeshes, true);
        public void CombineMeshes(CombineInstance[] combine, bool mergeSubMeshes, bool useMatrices, bool hasLightmapData) => CombineMeshes(combine, mergeSubMeshes, useMatrices);
        public void CombineMeshes(CombineInstance[] combine, bool mergeSubMeshes, bool useMatrices)
        {
            var b = new MeshCombiner(); foreach (var c in combine) if (c.mesh) b.Add(c.mesh, c.subMeshIndex, useMatrices ? c.transform : Matrix4x4.identity); b.Write(this, mergeSubMeshes);
        }

        internal override Object CloneAsset()
        {
            CheckAlive(); Unpack(); var m = new Mesh { name = name, count = count, format = format, box = box, dynamic = dynamic, idxCount = idxCount, idx = idx.AsSpan(0, idxCount).ToArray(), subs = (SubMeshDescriptor[])subs.Clone(), poses = (Matrix4x4[])poses.Clone() };
            m.pos = (Vector3[])pos?.Clone(); m.nrm = (Vector3[])nrm?.Clone(); m.tan = (Vector4[])tan?.Clone(); m.col32 = (Color32[])col32?.Clone(); m.col = (Color[])col?.Clone(); m.weights = (BoneWeight[])weights?.Clone(); for (int i = 0; i < 8; i++) m.uvs[i] = (Array)uvs[i]?.Clone(); m.vertexVersion = m.indexVersion = 1; return m;
        }
        internal override void ReleaseResources() { GraphicsBackend.Current?.Release(this); gpu = null; DropTyped(); raw = null; idx = Array.Empty<int>(); idxCount = 0; }
    }
}
