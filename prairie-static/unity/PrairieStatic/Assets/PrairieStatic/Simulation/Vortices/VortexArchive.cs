using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Fixed-size block of archived frames. Pooled so a running chase does not allocate.</summary>
    internal sealed class VortexChunk
    {
        /// <summary>Holds 16 seconds of a full column, or as long of a subvortex.</summary>
        public const int Floats = 8192;
        public readonly float[] Data = new float[Floats]; public readonly double[] Time = new double[Floats / VortexFrame.Header];
        /// <summary>Frames per block as a power of two, so that finding a frame is a shift and a mask.</summary>
        public static int ShiftFor(int nodes) { int s = 0; while ((2 << s) * VortexFrame.Size(nodes) <= Floats) s++; return s; }
    }

    /// <summary>Everything one vortex did, from birth to end.</summary>
    internal sealed class VortexHistory
    {
        public int Id, ParentId, CellId, Spin, Nodes, Count; public uint Seed; public VortexKind Kind; public double BornAt, EndedAt = double.PositiveInfinity;
        public readonly List<VortexChunk> Chunks = new List<VortexChunk>(32);
        /// <summary>Subvortices are chained from their parent so a past query can add them to the circulation they belong to.</summary>
        public int FirstChild = -1, NextSibling = -1;
        /// <summary>Box covering every frame so far, m. Lets a past query skip vortices that were never near.</summary>
        public float MinX = float.MaxValue, MaxX = float.MinValue, MinZ = float.MaxValue, MaxZ = float.MinValue;

        public int Size, Shift, TicksPerFrame; public int Mask => (1 << Shift) - 1;
        public void Shape(int nodes) { Nodes = nodes; Size = VortexFrame.Size(nodes); Shift = VortexChunk.ShiftFor(nodes); TicksPerFrame = VortexArchive.TicksFor(Kind); }

        public ReadOnlySpan<float> Frame(int k) => new ReadOnlySpan<float>(Chunks[k >> Shift].Data, (k & Mask) * Size, Size);
        public double Time(int k) => Chunks[k >> Shift].Time[k & Mask];
        /// <summary>Index of the last frame at or before a time, -1 when the time is earlier than all of them.</summary>
        public int FrameBefore(double time)
        {
            int n = Count; if (n == 0 || time < Time(0)) return -1; if (time >= Time(n - 1)) return n - 1;
            // frames after the first are evenly spaced, so the first guess is nearly always right
            int k = 1 + (int)((time - Time(1)) * SimConstants.TickRate / TicksPerFrame); if (k < 0) k = 0; if (k > n - 2) k = n - 2;
            while (k > 0 && Time(k) > time) k--; while (k < n - 2 && Time(k + 1) <= time) k++; return k;
        }
    }

    /// <summary>
    /// Past states of every vortex: one frame a second for whole tornadoes, two for the small quick ones, plus the instants of birth
    /// and end. Values are rounded to fixed binary steps when they are stored, so the archive in memory and the archive in a save
    /// file are the same numbers and a reloaded game answers questions about the past exactly as the original would have.
    /// </summary>
    internal sealed class VortexArchive
    {
        /// <summary>
        /// Between frames positions follow a cubic through both ends and both velocities. Its error grows with the fourth power of
        /// the interval: under a centimetre for a tornado at one second, for a subvortex circling in seven seconds at half of that.
        /// </summary>
        public static int TicksFor(VortexKind kind) => kind == VortexKind.Subvortex || kind == VortexKind.HorizontalTube ? SimConstants.TickRate / 2 : SimConstants.TickRate;
        public readonly List<VortexHistory> Histories = new List<VortexHistory>(128);
        readonly Stack<VortexChunk> _free = new Stack<VortexChunk>();

        /// <summary>
        /// Rounding step per field, all powers of two so the stored float is exact. Positions go to 3 cm, which at the steepest place
        /// in a tight vortex is about 0.1 m/s; everything else is well below what an instrument in the game resolves.
        /// </summary>
        static readonly float[] HeaderStep = BuildHeaderSteps(); static readonly float[] NodeStep = BuildNodeSteps();
        static float Step(int bits) => 1f / (1 << bits);
        static float[] BuildHeaderSteps()
        {
            var q = new float[VortexFrame.Header]; for (int i = 0; i < q.Length; i++) q[i] = Step(8);
            q[VortexFrame.Vmax] = q[VortexFrame.SurfaceVmax] = q[VortexFrame.MoveX] = q[VortexFrame.MoveZ] = q[VortexFrame.InflowDepth] = q[VortexFrame.Ground] = q[VortexFrame.Top] = Step(5); q[VortexFrame.RoughInverse] = Step(4);
            q[VortexFrame.CloudRadius] = q[VortexFrame.CloudHeight] = q[VortexFrame.DamageRadius] = Step(2); q[VortexFrame.Path] = Step(1); q[VortexFrame.Outer] = q[VortexFrame.Stage] = 1f;
            q[VortexFrame.Decay] = Step(10); q[VortexFrame.Inflow] = q[VortexFrame.Updraft] = q[VortexFrame.Hollow] = Step(9); q[VortexFrame.UpdraftScale] = Step(12); q[VortexFrame.FrictionNorm] = Step(14);
            q[VortexFrame.MinX] = q[VortexFrame.MaxX] = q[VortexFrame.MinZ] = q[VortexFrame.MaxZ] = q[VortexFrame.MinH] = q[VortexFrame.MaxH] = 1f; return q;
        }
        static float[] BuildNodeSteps()
        {
            var q = new float[VortexFrame.Stride]; for (int i = 0; i < q.Length; i++) q[i] = Step(5);
            q[VortexFrame.CondRadius] = Step(3); q[VortexFrame.CondOpacity] = Step(6); q[VortexFrame.Twist] = Step(4); q[VortexFrame.Water] = Step(8); return q;
        }
        /// <summary>Slopes follow from the positions, so they are worked out again on load and not stored.</summary>
        static bool Derived(int i) { int k = i - VortexFrame.Header; if (k < 0) return false; k %= VortexFrame.Stride; return k == VortexFrame.SlopeX || k == VortexFrame.SlopeY || k == VortexFrame.SlopeZ; }
        static float StepOf(int i) => i < VortexFrame.Header ? HeaderStep[i] : NodeStep[(i - VortexFrame.Header) % VortexFrame.Stride];

        /// <summary>Sets blocks aside for a whole chase so that recording it never allocates.</summary>
        public void Reserve(int chunks) { while (_free.Count < chunks) _free.Push(new VortexChunk()); }

        public int Open(VortexBody b, VortexHistory parent)
        {
            var h = new VortexHistory { Id = b.Id, ParentId = b.ParentId, CellId = b.CellId, Spin = b.Spin, Seed = b.Seed, Kind = b.Kind, BornAt = b.BornAt }; h.Shape(b.Nodes); int at = Histories.Count; Histories.Add(h);
            if (parent != null && b.Kind == VortexKind.Subvortex) { h.NextSibling = parent.FirstChild; parent.FirstChild = at; } return at;
        }

        public void Record(VortexHistory h, ReadOnlySpan<float> frame, double time)
        {
            if (h.Count > 0 && time <= h.Time(h.Count - 1)) return;
            int size = h.Size; if (h.Count == h.Chunks.Count << h.Shift) h.Chunks.Add(_free.Count > 0 ? _free.Pop() : new VortexChunk());
            VortexChunk c = h.Chunks[h.Count >> h.Shift]; int at = h.Count & h.Mask, o = at * size; c.Time[at] = time;
            for (int i = 0; i < size; i++) { float q = StepOf(i); c.Data[o + i] = MathF.Round(frame[i] / q) * q; }
            VortexFrame.Slopes(new Span<float>(c.Data, o, size), h.Nodes, h.Kind == VortexKind.HorizontalTube);
            h.MinX = MathF.Min(h.MinX, c.Data[o + VortexFrame.MinX]); h.MaxX = MathF.Max(h.MaxX, c.Data[o + VortexFrame.MaxX]); h.MinZ = MathF.Min(h.MinZ, c.Data[o + VortexFrame.MinZ]); h.MaxZ = MathF.Max(h.MaxZ, c.Data[o + VortexFrame.MaxZ]); h.Count++;
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            SaveNode list = node.Array_("histories");
            for (int k = 0; k < Histories.Count; k++)
            {
                VortexHistory h = Histories[k]; SaveNode n = list.AddObject();
                n.Set("id", h.Id).Set("parent", h.ParentId).Set("cell", h.CellId).Set("spin", h.Spin).Set("nodes", h.Nodes).Set("count", h.Count).Set("seed", (double)h.Seed).Set("kind", (int)h.Kind).Set("born", h.BornAt);
                if (!double.IsPositiveInfinity(h.EndedAt)) n.Set("ended", h.EndedAt); n.Set("child", h.FirstChild).Set("next", h.NextSibling); n.SetBytes("frames", Pack(h));
                var times = new double[h.Count]; for (int i = 0; i < times.Length; i++) times[i] = h.Time(i); var raw = new byte[times.Length * 8]; Buffer.BlockCopy(times, 0, raw, 0, raw.Length); n.SetBytes("times", raw);
            }
        }

        public void Load(SaveNode node)
        {
            for (int k = 0; k < Histories.Count; k++) { foreach (VortexChunk c in Histories[k].Chunks) _free.Push(c); } Histories.Clear(); SaveNode list = node["histories"];
            for (int k = 0; k < list.Count; k++)
            {
                SaveNode n = list[k]; var h = new VortexHistory { Id = n.GetInt("id"), ParentId = n.GetInt("parent"), CellId = n.GetInt("cell"), Spin = n.GetInt("spin", 1), Seed = (uint)n.GetDouble("seed"), Kind = (VortexKind)n.GetInt("kind"), BornAt = n.GetDouble("born"), EndedAt = n.GetDouble("ended", double.PositiveInfinity), FirstChild = n.GetInt("child", -1), NextSibling = n.GetInt("next", -1) }; h.Shape(MathX.Clamp(n.GetInt("nodes"), 2, VortexFrame.MaxNodes));
                byte[] raw = n.GetBytes("times") ?? Array.Empty<byte>(); var times = new double[raw.Length / 8]; Buffer.BlockCopy(raw, 0, times, 0, times.Length * 8); Unpack(h, n.GetBytes("frames"), times, n.GetInt("count")); Histories.Add(h);
            }
        }

        /// <summary>
        /// Frames as step counts, one field after another through time, each value predicted from the two before it and stored as the
        /// difference. Vortices move smoothly, so most differences are zero and come in runs, which the save format then packs.
        /// Nothing is lost.
        /// </summary>
        static byte[] Pack(VortexHistory h)
        {
            int size = h.Size; var o = new List<byte>(h.Count * size + 16);
            for (int i = 0; i < size; i++)
            {
                if (Derived(i)) continue; float step = StepOf(i); int a = 0, b = 0;
                for (int k = 0; k < h.Count; k++)
                {
                    int code = (int)MathF.Round(h.Chunks[k >> h.Shift].Data[(k & h.Mask) * size + i] / step), diff = unchecked(code - (2 * b - a)); uint z = unchecked((uint)((diff << 1) ^ (diff >> 31)));
                    while (z >= 0x80) { o.Add((byte)(z | 0x80)); z >>= 7; } o.Add((byte)z); a = k == 0 ? code : b; b = code;
                }
            }
            return o.ToArray();
        }

        void Unpack(VortexHistory h, byte[] p, double[] times, int count)
        {
            if (p == null) return; int size = h.Size, at = 0; count = Math.Min(count, times.Length); var all = new float[(long)count * size];
            for (int i = 0; i < size; i++)
            {
                if (Derived(i)) continue; float step = StepOf(i); int a = 0, b = 0;
                for (int k = 0; k < count; k++)
                {
                    uint z = 0; int shift = 0; while (true) { if (at >= p.Length || shift > 28) throw new FormatException("Vortex archive is damaged"); byte v = p[at++]; z |= (uint)(v & 0x7F) << shift; if ((v & 0x80) == 0) break; shift += 7; }
                    int diff = unchecked((int)(z >> 1) ^ -(int)(z & 1)), code = unchecked(2 * b - a + diff); a = k == 0 ? code : b; b = code; all[k * size + i] = code * step;
                }
            }
            for (int k = 0; k < count; k++) Record(h, new ReadOnlySpan<float>(all, k * size, size), times[k]);
        }
    }
}
