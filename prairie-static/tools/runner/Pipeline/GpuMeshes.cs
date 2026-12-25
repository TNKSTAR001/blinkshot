using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Gles;
using UnityEngine;
using UnityEngine.Rendering;
using static PrairieStatic.Runner.Gles.Gl;

namespace PrairieStatic.Runner;

internal sealed class GpuMesh
{
    public readonly uint[] Buffers = new uint[4]; public readonly int[] Strides = new int[4]; public int Streams; public uint Indices, Array, SkinArray; public int VertexVersion = -1, IndexVersion = -1; public bool Short;
    public readonly List<VertexAttributeDescriptor> Layout = new(8);
    /// <summary>Bit per VertexAttribute the mesh provides.</summary>
    public int Attributes;
}

/// <summary>Vertex and index buffers. Positions sit in a stream of their own, so depth and shadow passes fetch 12 bytes per vertex and nothing else.</summary>
internal sealed unsafe class GpuMeshes
{
    readonly GlDevice device; byte[] scratch0, scratch1; readonly byte[][] streams = new byte[4][]; ushort[] shorts = Array.Empty<ushort>(); readonly List<VertexAttributeDescriptor> layout = new(8);
    /// <summary>For draws without vertex data.</summary>
    public readonly uint Empty;

    public GpuMeshes(GlDevice device)
    {
        this.device = device; uint v; glGenVertexArrays(1, &v); Empty = v; ResetConstants();
    }
    /// <summary>What a shader reads for an attribute the mesh does not have: white for colour, 0 0 0 1 for the rest.</summary>
    public static void ResetConstants() { for (uint i = 0; i < 14; i++) glVertexAttrib4f(i, i == 3 ? 1f : 0f, i == 3 ? 1f : 0f, i == 3 ? 1f : 0f, 1f); }

    public GpuMesh For(Mesh m)
    {
        var g = (GpuMesh)m.gpu ?? new GpuMesh(); m.gpu = g; if (g.VertexVersion == m.vertexVersion && g.IndexVersion == m.indexVersion) return g; if (!m.HasCpuData) return g;
        if (g.VertexVersion != m.vertexVersion) UploadVertices(m, g); if (g.IndexVersion != m.indexVersion) UploadIndices(m, g); return g;
    }

    void UploadVertices(Mesh m, GpuMesh g)
    {
        int* strides = stackalloc int[4]; var strideArray = new int[4]; m.GetGpuVertices(layout, streams, strideArray, out int count, ref scratch0, ref scratch1); bool same = g.Array != 0 && count == g.Streams && layout.Count == g.Layout.Count;
        for (int i = 0; same && i < layout.Count; i++) same = layout[i].Equals(g.Layout[i]); for (int s = 0; same && s < count; s++) same = strideArray[s] == g.Strides[s];
        if (g.Buffers[0] == 0) fixed (uint* b = g.Buffers) glGenBuffers(4, b);
        for (int s = 0; s < count; s++) { int size = strideArray[s] * m.vertexCount; glBindBuffer(COPY_WRITE_BUFFER, g.Buffers[s]); fixed (byte* p = streams[s]) glBufferData(COPY_WRITE_BUFFER, size, size > 0 ? p : null, m.dynamic ? DYNAMIC_DRAW : STATIC_DRAW); g.Strides[s] = strideArray[s]; }
        g.Streams = count; g.VertexVersion = m.vertexVersion; if (same) return;
        g.Layout.Clear(); g.Layout.AddRange(layout); g.Attributes = 0; foreach (var a in layout) g.Attributes |= 1 << (int)a.attribute; if (g.Indices == 0) { uint e; glGenBuffers(1, &e); g.Indices = e; }
        DeleteArrays(g); g.Array = Describe(g, false); g.SkinArray = 0;
    }
    /// <summary>For skinning, bindings 4 and 5 replace the mesh's own positions and normal frames: they are pointed at fresh data before every draw.</summary>
    uint Describe(GpuMesh g, bool skinned)
    {
        uint v; glGenVertexArrays(1, &v); device.BindVertexArray(v); glBindBuffer(ELEMENT_ARRAY_BUFFER, g.Indices); for (int s = 0; s < g.Streams; s++) if (g.Strides[s] > 0) glBindVertexBuffer((uint)s, g.Buffers[s], 0, g.Strides[s]); int* offsets = stackalloc int[4]; for (int i = 0; i < 4; i++) offsets[i] = 0;
        foreach (var a in g.Layout)
        {
            uint index = (uint)a.attribute; int offset = offsets[a.stream]; offsets[a.stream] += a.Bytes; if (skinned && index <= 2) continue; glEnableVertexAttribArray(index); Format(index, a, (uint)offset); glVertexAttribBinding(index, (uint)a.stream);
        }
        if (skinned)
        {
            glEnableVertexAttribArray(0); glVertexAttribFormat(0, 3, FLOAT, 0, 0); glVertexAttribBinding(0, 4); glEnableVertexAttribArray(1); glVertexAttribFormat(1, 3, FLOAT, 0, 0); glVertexAttribBinding(1, 5); glEnableVertexAttribArray(2); glVertexAttribFormat(2, 4, FLOAT, 0, 12); glVertexAttribBinding(2, 5);
        }
        return v;
    }
    static void Format(uint index, in VertexAttributeDescriptor a, uint offset)
    {
        switch (a.format)
        {
            case VertexAttributeFormat.Float32: glVertexAttribFormat(index, a.dimension, FLOAT, 0, offset); break; case VertexAttributeFormat.Float16: glVertexAttribFormat(index, a.dimension, HALF_FLOAT, 0, offset); break;
            case VertexAttributeFormat.UNorm8: glVertexAttribFormat(index, a.dimension, UNSIGNED_BYTE, 1, offset); break; case VertexAttributeFormat.SNorm8: glVertexAttribFormat(index, a.dimension, BYTE, 1, offset); break;
            case VertexAttributeFormat.UNorm16: glVertexAttribFormat(index, a.dimension, UNSIGNED_SHORT, 1, offset); break; case VertexAttributeFormat.SNorm16: glVertexAttribFormat(index, a.dimension, SHORT, 1, offset); break;
            case VertexAttributeFormat.UInt8: glVertexAttribIFormat(index, a.dimension, UNSIGNED_BYTE, offset); break; case VertexAttributeFormat.SInt8: glVertexAttribIFormat(index, a.dimension, BYTE, offset); break;
            case VertexAttributeFormat.UInt16: glVertexAttribIFormat(index, a.dimension, UNSIGNED_SHORT, offset); break; case VertexAttributeFormat.SInt16: glVertexAttribIFormat(index, a.dimension, SHORT, offset); break;
            case VertexAttributeFormat.UInt32: glVertexAttribIFormat(index, a.dimension, UNSIGNED_INT, offset); break; default: glVertexAttribIFormat(index, a.dimension, INT, offset); break;
        }
    }

    void UploadIndices(Mesh m, GpuMesh g)
    {
        var idx = m.IndicesRaw; g.Short = m.FitsShortIndices; g.IndexVersion = m.indexVersion; uint usage = m.dynamic ? DYNAMIC_DRAW : STATIC_DRAW; if (g.Indices == 0) { uint e; glGenBuffers(1, &e); g.Indices = e; } glBindBuffer(COPY_WRITE_BUFFER, g.Indices);
        if (!g.Short) { fixed (int* p = idx) glBufferData(COPY_WRITE_BUFFER, idx.Length * 4, p, usage); return; }
        if (shorts.Length < idx.Length) shorts = new ushort[Math.Max(idx.Length, shorts.Length * 2)]; for (int i = 0; i < idx.Length; i++) shorts[i] = (ushort)idx[i]; fixed (ushort* p = shorts) glBufferData(COPY_WRITE_BUFFER, idx.Length * 2, p, usage);
    }

    public void Bind(GpuMesh g) => device.BindVertexArray(g.Array);
    /// <summary>Binds the mesh with positions and frames taken from this frame's skinning output.</summary>
    public void BindSkinned(GpuMesh g, in Slice positions, in Slice frames)
    {
        if (g.SkinArray == 0) g.SkinArray = Describe(g, true); device.BindVertexArray(g.SkinArray); glBindVertexBuffer(4, positions.Buffer, positions.Offset, Skinning.PositionStride); glBindVertexBuffer(5, frames.Buffer, frames.Offset, Skinning.FrameStride);
    }

    void DeleteArrays(GpuMesh g) { uint a = g.Array, b = g.SkinArray; if (a != 0) { glDeleteVertexArrays(1, &a); device.ForgetVertexArray(a); } if (b != 0) { glDeleteVertexArrays(1, &b); device.ForgetVertexArray(b); } g.Array = g.SkinArray = 0; }
    public void Release(Mesh m)
    {
        if (m.gpu is not GpuMesh g) return; DeleteArrays(g); if (g.Buffers[0] != 0) fixed (uint* b = g.Buffers) glDeleteBuffers(4, b); uint e = g.Indices; if (e != 0) glDeleteBuffers(1, &e); m.gpu = null;
    }

    public static uint Mode(MeshTopology t) => t switch { MeshTopology.Lines => LINES, MeshTopology.LineStrip => LINE_STRIP, MeshTopology.Points => POINTS, _ => TRIANGLES };
}
