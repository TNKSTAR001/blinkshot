using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static PrairieStatic.Runner.Gles.Gl;

namespace PrairieStatic.Runner.Gles;

/// <summary>A piece of GPU memory that is valid until the end of the frame.</summary>
public unsafe struct Slice { public uint Buffer; public nint Offset; public byte* Data; public int Size; }

/// <summary>
/// Memory for data that changes every frame: uniforms, instances, skinned vertices, streamed meshes. Pages are written directly through a persistent mapping
/// and handed out front to back; a page returns to the pool when the GPU has passed the fence of the frame that used it. Where persistent mapping is
/// missing, pages live in CPU memory and <see cref="Flush"/> uploads the new part before each draw.
/// </summary>
public sealed unsafe class RingBuffer : IDisposable
{
    sealed class Page { public uint Buffer; public byte* Data; public int Size, Used, Flushed; public bool Mapped; }
    readonly GlDevice device; readonly int pageSize; readonly List<Page> free = new(); readonly Queue<(nint Fence, Page[] Pages)> inFlight = new(); readonly List<Page> used = new(); Page current;
    public long BytesThisFrame { get; private set; }
    public int PageCount { get; private set; }

    public RingBuffer(GlDevice device, int pageSize) { this.device = device; this.pageSize = pageSize; }
    /// <summary>Bytes that exist behind every page. A uniform block may be bound with its full size over a shorter slice, as long as shaders read only what was written.</summary>
    public const int Reach = 16384;

    /// <summary>Room for <paramref name="size"/> bytes at an offset that is a multiple of <paramref name="align"/> (a power of two).</summary>
    public Slice Allocate(int size, int align)
    {
        int at = current == null ? 0 : (current.Used + align - 1) & ~(align - 1); if (current == null || at + size > current.Size) { NextPage(size); at = 0; } current.Used = at + size; BytesThisFrame += size;
        return new Slice { Buffer = current.Buffer, Offset = at, Data = current.Data + at, Size = size };
    }
    /// <summary>Gives back the end of the slice that was allocated last.</summary>
    public void Shrink(ref Slice last, int size) { if (current == null || current.Buffer != last.Buffer || last.Offset + last.Size != current.Used) return; BytesThisFrame -= last.Size - size; current.Used = (int)last.Offset + size; last.Size = size; }
    void NextPage(int atLeast)
    {
        Flush(); if (current == null || free.Count == 0) Reclaim(false); for (int i = 0; i < free.Count; i++) if (free[i].Size >= atLeast) { current = free[i]; free.RemoveAt(i); used.Add(current); return; }
        var p = new Page { Size = Math.Max(pageSize, atLeast) }; p.Data = device.CreatePersistent(COPY_WRITE_BUFFER, p.Size + Reach, out p.Buffer); p.Mapped = p.Data != null; if (!p.Mapped) p.Data = (byte*)NativeMemory.AlignedAlloc((nuint)p.Size, 256); PageCount++; GlDevice.Check("ring buffer page of " + p.Size + " bytes"); current = p; used.Add(p);
    }
    /// <summary>Makes everything written so far visible to the GPU. Free when mapped persistently.</summary>
    public void Flush()
    {
        if (current == null || current.Mapped || current.Flushed == current.Used) return; glBindBuffer(COPY_WRITE_BUFFER, current.Buffer); glBufferSubData(COPY_WRITE_BUFFER, current.Flushed, current.Used - current.Flushed, current.Data + current.Flushed); current.Flushed = current.Used;
    }
    /// <summary>Closes the frame: its pages are reused once the GPU is done with them. Waits when more than <paramref name="maxQueued"/> frames are pending.</summary>
    public void EndFrame(int maxQueued = 2)
    {
        Flush(); if (used.Count > 0) { inFlight.Enqueue((glFenceSync(SYNC_GPU_COMMANDS_COMPLETE, 0), used.ToArray())); used.Clear(); } current = null; BytesThisFrame = 0; while (inFlight.Count > maxQueued) Reclaim(true); Reclaim(false);
    }
    void Reclaim(bool wait)
    {
        while (inFlight.Count > 0)
        {
            var (fence, pages) = inFlight.Peek(); uint r = glClientWaitSync(fence, SYNC_FLUSH_COMMANDS_BIT, wait ? 1_000_000_000ul : 0ul); if (r == TIMEOUT_EXPIRED) { if (!wait) return; continue; }
            glDeleteSync(fence); inFlight.Dequeue(); foreach (var p in pages) { p.Used = p.Flushed = 0; free.Add(p); } if (wait) return;
        }
    }
    /// <summary>Drops all pages without GL calls, after the context was lost.</summary>
    public void Abandon() { foreach (var p in free) FreeCpu(p); free.Clear(); used.Clear(); inFlight.Clear(); current = null; PageCount = 0; }
    static void FreeCpu(Page p) { if (!p.Mapped) NativeMemory.AlignedFree(p.Data); }
    public void Dispose()
    {
        glFinish(); foreach (var (fence, pages) in inFlight) { glDeleteSync(fence); free.AddRange(pages); } free.AddRange(used); foreach (var p in free) { uint b = p.Buffer; if (p.Mapped) { glBindBuffer(COPY_WRITE_BUFFER, b); glUnmapBuffer(COPY_WRITE_BUFFER); } glDeleteBuffers(1, &b); FreeCpu(p); } free.Clear(); used.Clear(); inFlight.Clear(); current = null; PageCount = 0;
    }
}
