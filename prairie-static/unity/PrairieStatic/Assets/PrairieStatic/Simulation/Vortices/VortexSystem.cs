using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Every tornado, satellite, subvortex, horizontal tube, elevated funnel and gustnado, from the first turning air to the last
    /// dust. Three things are kept apart for each: the circulation (what loads a roof), the condensation (what can be seen) and
    /// the lofted material (what can be seen when nothing has condensed).
    ///
    /// Vortices come out of the state of their parent storm (VortexSystem.Genesis) or out of a request made by a scenario; both run
    /// through the same models. The player's position is never read.
    /// </summary>
    public sealed partial class VortexSystem : IVortices
    {
        /// <summary>Most vortices alive at once. Enough for two tornadoes with full families; a request beyond it is refused.</summary>
        public const int MaxLive = 28;

        SimContext _ctx; VortexSurroundings _world; VortexArchive _archive; VortexBias _bias; SimRandom _rng;
        readonly List<VortexBody> _bodies = new List<VortexBody>(MaxLive); readonly Stack<VortexBody> _pool = new Stack<VortexBody>(MaxLive);
        readonly List<VortexState> _live = new List<VortexState>(MaxLive); readonly List<VortexTrack> _tracks = new List<VortexTrack>();
        /// <summary>Live vortices in query order: each parent directly followed by its subvortices.</summary>
        readonly VortexBody[] _field = new VortexBody[MaxLive]; int _fieldCount;
        readonly float[] _pushX = new float[VortexFrame.MaxNodes], _pushZ = new float[VortexFrame.MaxNodes];
        int _nextId = 1, _ticks; double _now;

        public string Name => "Vortices";
        public IReadOnlyList<VortexState> Live => _live;
        public IReadOnlyList<VortexTrack> Tracks => _tracks;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _world = new VortexSurroundings(ctx); _bias = VortexBias.For(ctx.Scenario?.Options?.TornadoProfile); _archive = new VortexArchive(); _rng = ctx.Rng("Vortices.genesis");
            _bodies.Clear(); _live.Clear(); _tracks.Clear(); _fieldCount = 0; _nextId = 1; _ticks = 0; _now = ctx.Time; ResetWatches();
            while (_pool.Count < MaxLive) _pool.Push(new VortexBody());
            // Room for one long-track tornado and its company over a whole chase; longer sessions add blocks as they need them.
            double span = ctx.Scenario != null && ctx.Scenario.MaxDuration > 0 ? Math.Min(ctx.Scenario.MaxDuration, 1800) : 900; _archive.Reserve(32 + (int)(span / 16));
        }

        // ---------------------------------------------------------------- tick

        public void Tick(double time, float dt)
        {
            _ticks++; _now = time; WatchStorms(time, dt);
            for (int i = 0; i < _bodies.Count; i++)
            {
                VortexBody b = _bodies[i];
                switch (b.Kind)
                {
                    case VortexKind.Subvortex: VortexSuction.Tick(b, Find(b.ParentId), _bodies, time, dt); break;
                    case VortexKind.HorizontalTube: VortexTube.Tick(b, _bodies, _world, time, dt); break;
                    default: DriveFor(b, time, dt, out VortexDrive d); VortexColumn.Tick(b, d, _world, time, dt, _pushX, _pushZ); break;
                }
                FollowLife(b, time, dt);
            }
            FormCompany(time, dt); Publish(time); Remember(time);
        }

        VortexBody Find(int id) { if (id == 0) return null; for (int i = 0; i < _bodies.Count; i++) if (_bodies[i].Id == id) return _bodies[i]; return null; }

        /// <summary>Writes the frames that queries read, then the snapshot that views read, and lets go of vortices that have ended.</summary>
        void Publish(double time)
        {
            for (int i = 0; i < _bodies.Count; i++)
            {
                VortexBody b = _bodies[i]; float[] old = b.Previous; b.Previous = b.Frame; b.PreviousTime = b.FrameTime; b.HasPrevious = true; b.Frame = old; VortexPublisher.Fill(b, b.Frame); b.FrameTime = time;
            }
            for (int i = _bodies.Count - 1; i >= 0; i--) if (_bodies[i].Finished) Retire(i, time);
            Arrange(time);
        }

        void Arrange(double time)
        {
            _fieldCount = 0;
            for (int i = 0; i < _bodies.Count; i++)
            {
                VortexBody b = _bodies[i]; if (b.Kind == VortexKind.Subvortex) continue; _field[_fieldCount++] = b;
                for (int k = i + 1; k < _bodies.Count; k++) if (_bodies[k].Kind == VortexKind.Subvortex && _bodies[k].ParentId == b.Id) _field[_fieldCount++] = _bodies[k];
            }
            _live.Clear();
            for (int i = 0; i < _bodies.Count; i++)
            {
                VortexBody b = _bodies[i]; b.ViewFlip = !b.ViewFlip; var s = new VortexState { Nodes = b.ViewFlip ? b.ViewA : b.ViewB }; VortexPublisher.Describe(_archive.Histories[b.HistoryIndex], b.Frame, time, ref s); _live.Add(s);
            }
        }

        void Retire(int index, double time)
        {
            VortexBody b = _bodies[index]; VortexHistory h = _archive.Histories[b.HistoryIndex]; _archive.Record(h, b.Frame, time); h.EndedAt = time; _bodies.RemoveAt(index); Release(b);
        }
        void Release(VortexBody b) { b.Clear(); _pool.Push(b); }

        /// <summary>Archive frames on whole seconds (half seconds for the small ones) and two track points per second, on the same ticks for every vortex.</summary>
        void Remember(double time)
        {
            if (_ticks % (SimConstants.TickRate / 2) != 0) return;
            for (int i = 0; i < _bodies.Count; i++)
            {
                VortexBody b = _bodies[i]; VortexHistory h = _archive.Histories[b.HistoryIndex]; if (_ticks % h.TicksPerFrame == 0) _archive.Record(h, new ReadOnlySpan<float>(b.Frame, 0, h.Size), time);
                if (b.Contact <= 0.02f || b.SurfaceSpeed <= 5f) continue;
                if (b.TrackIndex < 0) { b.TrackIndex = _tracks.Count; var t = new VortexTrack { VortexId = b.Id, ParentId = b.ParentId, Kind = b.Kind }; t.Points.Capacity = b.Kind == VortexKind.Subvortex ? 64 : 1024; _tracks.Add(t); }
                _tracks[b.TrackIndex].Points.Add(new VortexTrackPoint { Time = time, Position = new Vec2((float)b.X[0], (float)b.Z[0]), CoreRadius = b.Core, SurfaceVmax = b.SurfaceSpeed, DamageRadius = b.DamageRadius });
            }
        }

        // ---------------------------------------------------------------- queries

        /// <summary>
        /// Wind, pressure and suspended matter of every vortex at a place and time. Times before the present come from the archive.
        /// Reads only; safe to call from several threads between ticks.
        /// </summary>
        public void Accumulate(in Vec3 worldPosition, float heightAboveGround, double simulationTime, ref VortexInfluence influence)
        {
            var at = new VortexProbe(worldPosition.X, worldPosition.Z, heightAboveGround > 0f ? heightAboveGround : 0f, _ctx?.Terrain);
            if (simulationTime >= _now - 1e-7) AccumulateNow(ref at, ref influence); else AccumulatePast(ref at, simulationTime, ref influence);
        }

        void AccumulateNow(ref VortexProbe at, ref VortexInfluence inf)
        {
            VortexBody[] field = _field; int n = _fieldCount;
            for (int i = 0; i < n;)
            {
                VortexBody b = field[i++]; bool near = !at.Misses(b.Frame); if (!near) { while (i < n && field[i].Kind == VortexKind.Subvortex) i++; continue; } // subvortices never reach outside their parent
                Vec3 own = default; Evaluate(b.Kind, b.Frame, b.Nodes, b.Spin, ref at, ref inf, ref own);
                for (; i < n && field[i].Kind == VortexKind.Subvortex; i++) { VortexBody s = field[i]; if (!at.Misses(s.Frame)) VortexField.Upright(s.Frame, s.Nodes, s.Spin, true, ref at, ref inf, ref own); }
                Weigh(b.Id, own, ref inf);
            }
        }

        static void Evaluate(VortexKind kind, ReadOnlySpan<float> f, int nodes, int spin, ref VortexProbe at, ref VortexInfluence inf, ref Vec3 own)
        {
            if (kind == VortexKind.HorizontalTube) VortexField.Tube(f, nodes, spin, ref at, ref inf, ref own); else VortexField.Upright(f, nodes, spin, kind == VortexKind.Subvortex, ref at, ref inf, ref own);
        }

        /// <summary>
        /// A subvortex is part of its parent's circulation, so their wind is weighed together under the parent's id. That is what a
        /// damage chain needs: the parent has the touchdown that explains the loss.
        /// </summary>
        static void Weigh(int id, in Vec3 own, ref VortexInfluence inf)
        {
            float s2 = own.SqrLength; if (s2 > inf.DominantSpeed * inf.DominantSpeed && s2 > 0.0025f) { inf.DominantSpeed = MathF.Sqrt(s2); inf.Dominant = id; }
        }

        void AccumulatePast(ref VortexProbe at, double time, ref VortexInfluence inf)
        {
            if (_archive == null) return; List<VortexHistory> all = _archive.Histories; Span<float> frame = stackalloc float[VortexFrame.MaxSize];
            for (int i = 0; i < all.Count; i++)
            {
                VortexHistory r = all[i]; if (r.Kind == VortexKind.Subvortex) continue; Vec3 own = default; if (!EvaluatePast(r, ref at, time, frame, ref inf, ref own)) continue;
                // newest first, and none lives a minute, so the search ends soon after passing the time asked for
                for (int c = r.FirstChild; c >= 0 && all[c].BornAt > time - 90; c = all[c].NextSibling) EvaluatePast(all[c], ref at, time, frame, ref inf, ref own);
                Weigh(r.Id, own, ref inf);
            }
        }

        /// <summary>Returns false when the vortex did not exist then or its reach did not include this place.</summary>
        bool EvaluatePast(VortexHistory r, ref VortexProbe at, double time, Span<float> frame, ref VortexInfluence inf, ref Vec3 own)
        {
            if (time < r.BornAt || time > r.EndedAt) return false;
            // the archive box lags the live vortex by up to a second of travel
            const float slack = 60f; if (at.X < r.MinX - slack || at.X > r.MaxX + slack || at.Z < r.MinZ - slack || at.Z > r.MaxZ + slack) return false;
            if (!Bracket(r, time, out ReadOnlySpan<float> a, out ReadOnlySpan<float> b, out float w, out float span) || (at.Misses(a) && at.Misses(b))) return false; int size = r.Size;
            if (r.Kind == VortexKind.HorizontalTube) VortexFrame.Blend(a, b, w, span, r.Nodes, frame);
            else { VortexFrame.BlendHeader(a, b, w, frame); int i = VortexFrame.Segment(at.H, frame[VortexFrame.Top], r.Nodes, out _); VortexFrame.BlendNodes(a, b, w, span, i, i + 2, frame); }
            Evaluate(r.Kind, frame.Slice(0, size), r.Nodes, r.Spin, ref at, ref inf, ref own); return true;
        }

        /// <summary>
        /// The two recorded instants around a past time: the last two ticks when it falls between them, otherwise archive frames,
        /// otherwise the last archive frame and the tick before the present.
        /// </summary>
        bool Bracket(VortexHistory r, double time, out ReadOnlySpan<float> a, out ReadOnlySpan<float> b, out float w, out float span)
        {
            a = b = default; w = span = 0f; if (time < r.BornAt || time > r.EndedAt) return false; int size = r.Size; VortexBody live = double.IsPositiveInfinity(r.EndedAt) ? Find(r.Id) : null;
            if (live != null)
            {
                if (time >= live.FrameTime) { a = b = new ReadOnlySpan<float>(live.Frame, 0, size); return true; }
                if (live.HasPrevious && time >= live.PreviousTime) { a = new ReadOnlySpan<float>(live.Previous, 0, size); b = new ReadOnlySpan<float>(live.Frame, 0, size); Set(live.PreviousTime, live.FrameTime, time, out w, out span); return true; }
            }
            int k = r.FrameBefore(time); if (k < 0) return false; a = r.Frame(k); double t0 = r.Time(k);
            if (k + 1 < r.Count) { b = r.Frame(k + 1); Set(t0, r.Time(k + 1), time, out w, out span); }
            else if (live != null && live.HasPrevious && live.PreviousTime > t0) { b = new ReadOnlySpan<float>(live.Previous, 0, size); Set(t0, live.PreviousTime, time, out w, out span); }
            else b = a; return true;
        }
        static void Set(double from, double to, double time, out float w, out float span) { double d = to - from; span = (float)d; w = d > 0 ? (float)((time - from) / d) : 1f; }

        public int GetVortices(double time, VortexState[] buffer)
        {
            if (buffer == null || _archive == null) return 0; List<VortexHistory> all = _archive.Histories; Span<float> frame = stackalloc float[VortexFrame.MaxSize]; int n = 0; if (time > _now) time = _now;
            for (int i = 0; i < all.Count && n < buffer.Length; i++)
            {
                VortexHistory r = all[i]; if (time < r.BornAt || time >= r.EndedAt || !Bracket(r, time, out ReadOnlySpan<float> a, out ReadOnlySpan<float> b, out float w, out float span)) continue; VortexFrame.Blend(a, b, w, span, r.Nodes, frame);
                // Reuse the arrays this buffer already carries, unless the caller copied Live into it: those belong to the snapshot.
                VortexNode[] nodes = buffer[n].Nodes; if (nodes == null || nodes.Length < r.Nodes || IsSnapshot(nodes)) nodes = new VortexNode[VortexFrame.MaxNodes];
                var s = new VortexState { Nodes = nodes }; VortexPublisher.Describe(r, frame.Slice(0, r.Size), time, ref s); buffer[n++] = s;
            }
            return n;
        }
        bool IsSnapshot(VortexNode[] a)
        {
            for (int i = 0; i < _bodies.Count; i++) if (ReferenceEquals(a, _bodies[i].ViewA) || ReferenceEquals(a, _bodies[i].ViewB)) return true;
            foreach (VortexBody b in _pool) if (ReferenceEquals(a, b.ViewA) || ReferenceEquals(a, b.ViewB)) return true; return false;
        }
    }
}
