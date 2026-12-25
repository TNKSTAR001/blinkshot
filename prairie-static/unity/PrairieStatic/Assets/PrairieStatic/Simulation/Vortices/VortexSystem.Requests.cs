using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    // Vortices asked for by a scenario, a bookmark or a test, and the saved form of everything.
    public sealed partial class VortexSystem
    {
        /// <summary>
        /// Starts a vortex from a request. It runs through the same models as one that a storm made; the request only sets what the
        /// storm would have: strength, size, moisture, motion and how long it is fed. Returns its id, or 0 when the request cannot
        /// be met (not a finite place, a subvortex without a tornado to ride in, or too many vortices already).
        /// </summary>
        public int Spawn(in VortexSpawn request)
        {
            VortexSpawn q = request; if (_ctx == null || !Usable(ref q)) return 0; double time = _now; VortexBody parent = Find(q.ParentId); bool storm = TryCell(q.CellId, out StormCellState cell); uint seed = q.Seed != 0U ? q.Seed : _rng.NextUInt(); int id = 0;
            switch (q.Kind)
            {
                case VortexKind.Subvortex: id = AskSubvortex(q, parent, seed, time); break;
                case VortexKind.HorizontalTube: id = AskTube(q, parent, seed, time); break;
                default: id = AskColumn(q, parent, storm ? cell.BaseHeight : 950f, seed, time); break;
            }
            if (id != 0) Arrange(time); return id;
        }

        /// <summary>Replaces what was left out by typical values and refuses what cannot be simulated.</summary>
        static bool Usable(ref VortexSpawn q)
        {
            static bool Bad(float v) => float.IsNaN(v) || float.IsInfinity(v);
            if (Bad(q.Position.X) || Bad(q.Position.Y) || Bad(q.Motion.X) || Bad(q.Motion.Y) || Bad(q.Vmax) || Bad(q.CoreRadius) || Bad(q.Lifetime) || Bad(q.TopHeight) || Bad(q.BottomHeight) || Bad(q.Swirl) || Bad(q.Moisture)) return false;
            if (MathF.Abs(q.Position.X) > 1e6f || MathF.Abs(q.Position.Y) > 1e6f) return false; float s = q.Motion.Length; if (s > 40f) q.Motion *= 40f / s; q.Moisture = MathX.Saturate(q.Moisture); if (q.Spin == 0) q.Spin = 1; q.Spin = q.Spin > 0 ? 1 : -1; return true;
        }

        int AskColumn(in VortexSpawn q, VortexBody parent, float cloudBase, uint seed, double time)
        {
            VortexKind kind = q.Kind; if (kind > VortexKind.Gustnado) return 0; bool gust = kind == VortexKind.Gustnado, aloft = kind == VortexKind.ElevatedFunnel; if (parent != null && !parent.IsColumn) parent = null;
            VortexBody b = Take(kind, gust ? 12 : VortexFrame.MaxNodes, kind == VortexKind.Satellite && parent != null ? parent.Id : 0, q.CellId, seed); if (b == null) return 0; GiveTraits(b); b.DrynessTrait /= _bias.Dryness; b.PatchTrait -= _bias.Patch; SimRandom r = b.Rng;
            b.PeakSpeed = q.Vmax > 0f ? MathX.Clamp(q.Vmax, 5f, 125f) : gust ? 24f : aloft ? 32f : 55f; b.PeakCore = q.CoreRadius > 0f ? MathX.Clamp(q.CoreRadius, 6f, 600f) : gust ? 16f : aloft ? 28f : 70f; b.Spin = q.Spin; float life = q.Lifetime > 0f ? MathX.Clamp(q.Lifetime, 10f, 7200f) : gust ? 60f : 420f, top = q.TopHeight > 0f ? MathX.Clamp(q.TopHeight, 40f, 3000f) : gust ? 120f : cloudBase;
            SetRequest(b, q.Position, q.Motion, top, life); b.Dryness = b.DrynessTarget = MathX.Lerp(1.05f, 0.28f, q.Moisture); if (gust) b.OrbitTrait = 0.6f * b.PeakCore; if (q.Swirl > 0f) b.SwirlTrait = MathX.Clamp(q.Swirl / VortexColumn.Swirl(b.PeakCore, b.PeakSpeed), 0.1f, 5f);
            if (aloft) { b.FloorHeight = MathX.Clamp(q.BottomHeight > 0f ? q.BottomHeight : 0.5f * top, 60f, 0.85f * top); b.Bottom = 0.92f * top; }
            if (b.ParentId != 0)
            {
                Vec2 d = q.Position - new Vec2((float)parent.LowX, (float)parent.LowZ); float distance = MathX.Clamp(d.Length, 3f * parent.Core + 60f, 2500f), bearing = d.SqrLength > 1f ? MathF.Atan2(d.Y, d.X) : r.Range(0f, MathX.TwoPi); SetSatellite(b, parent, bearing, distance, life); b.Spin = q.Spin;
            }
            DriveFor(b, time, 0f, out VortexDrive drive); VortexColumn.Begin(b, drive, _world, time); Enter(b, time); return b.Id;
        }

        /// <summary>Everything a vortex needs that is not fed by a storm: where it belongs, how it moves and how long it is kept going.</summary>
        static void SetRequest(VortexBody b, Vec2 at, Vec2 motion, float top, float life)
        {
            SimRandom r = b.Rng; b.HomeX = at.X; b.HomeZ = at.Y; b.HomeVX = motion.X; b.HomeVZ = motion.Y; b.HomeBase = top; b.Lifetime = life; b.FeedUntil = 0.67f * life; b.HomeTurn = life > 0f ? r.Range(-0.0004f, 0.0011f) : 0f;
            b.GrowRate = 4.64f / MathX.Clamp(0.22f * life, 8f, 75f); b.SpeedDecay = MathX.Clamp(0.55f * life, 6f, 450f); b.CirculationDecay = MathX.Clamp(0.10f * life, 3f, 50f); b.WaverDepth = MathF.Min(b.WaverDepth, 0.10f); b.Speed = MathF.Max(2f, 0.08f * b.PeakSpeed); b.Circulation = 0.55f; b.Core = b.PeakCore * r.Range(1f, 1.35f);
        }

        int AskSubvortex(in VortexSpawn q, VortexBody parent, uint seed, double time)
        {
            if (parent == null || !parent.IsColumn || parent.FloorHeight > 0f || CountOf(VortexKind.Subvortex, parent.Id) >= VortexSuction.MaxPerParent) return 0; VortexBody b = Take(VortexKind.Subvortex, VortexSuction.Nodes, parent.Id, parent.CellId, seed); if (b == null) return 0;
            if (!VortexSuction.Begin(b, parent, _bodies, time)) { _nextId--; Release(b); return 0; }
            if (q.Vmax > 0f) b.StrengthTrait = MathX.Clamp(q.Vmax / MathF.Max(10f, parent.Speed), 0.1f, 0.7f); if (q.CoreRadius > 0f) b.CoreTrait = MathX.Clamp(q.CoreRadius / parent.Core, 0.05f, 0.35f); if (q.Lifetime > 0f) b.Lifetime = MathX.Clamp(q.Lifetime, 3f, 60f); b.Natural = false; Enter(b, time); return b.Id;
        }

        int AskTube(in VortexSpawn q, VortexBody parent, uint seed, double time)
        {
            if (parent != null && !parent.IsColumn) parent = null; VortexBody b = Take(VortexKind.HorizontalTube, VortexTube.Nodes, parent != null ? parent.Id : 0, q.CellId, seed); if (b == null) return 0; SimRandom r = b.Rng; b.Spin = q.Spin;
            b.PeakCore = q.CoreRadius > 0f ? MathX.Clamp(q.CoreRadius, 3f, 25f) : 8f; b.PeakSpeed = q.Vmax > 0f ? MathX.Clamp(q.Vmax, 5f, 40f) : 24f; b.Lifetime = q.Lifetime > 0f ? MathX.Clamp(q.Lifetime, 10f, 240f) : 60f; float low = q.BottomHeight > 0f ? q.BottomHeight : 90f, high = q.TopHeight > 0f ? q.TopHeight : low + 40f;
            // a roll lies across the flow that rolls it up
            float axis = q.Motion.SqrLength > 0.25f ? MathX.Bearing(q.Motion) + MathX.HalfPi : r.Range(0f, MathX.TwoPi); VortexTube.Begin(b, q.Position, low, high, axis, 22f * b.PeakCore, q.Motion, _world); Enter(b, time); return b.Id;
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            node.Set("version", 1).Set("now", _now).Set("ticks", _ticks).Set("nextId", _nextId).Set("cursor", _eventCursor).Set("rng", _rng);
            SaveNode bodies = node.Array_("bodies"); for (int i = 0; i < _bodies.Count; i++) _bodies[i].Sync(VortexStateIo.Writer(bodies.AddObject()));
            SaveNode watches = node.Array_("watches"); for (int i = 0; i < _watches.Count; i++) _watches[i].Sync(VortexStateIo.Writer(watches.AddObject()));
            _archive.Save(node.Object("archive")); SaveNode tracks = node.Array_("tracks");
            for (int i = 0; i < _tracks.Count; i++)
            {
                VortexTrack t = _tracks[i]; int n = t.Points.Count; var times = new double[n]; var values = new float[n * 5];
                for (int k = 0; k < n; k++) { VortexTrackPoint p = t.Points[k]; times[k] = p.Time; values[5 * k] = p.Position.X; values[5 * k + 1] = p.Position.Y; values[5 * k + 2] = p.CoreRadius; values[5 * k + 3] = p.SurfaceVmax; values[5 * k + 4] = p.DamageRadius; }
                var raw = new byte[n * 8]; Buffer.BlockCopy(times, 0, raw, 0, raw.Length); tracks.AddObject().Set("id", t.VortexId).Set("parent", t.ParentId).Set("kind", (int)t.Kind).SetBytes("times", raw).SetFloats("points", values);
            }
        }

        public void Load(SaveNode node)
        {
            for (int i = 0; i < _bodies.Count; i++) Release(_bodies[i]); _bodies.Clear(); _watches.Clear(); _tracks.Clear();
            _now = node.GetDouble("now"); _ticks = node.GetInt("ticks"); _nextId = node.GetInt("nextId", 1); _eventCursor = node.GetInt("cursor"); node.GetRandom("rng", _rng);
            SaveNode bodies = node["bodies"]; for (int i = 0; i < bodies.Count && _pool.Count > 0; i++) { VortexBody b = _pool.Pop(); SaveNode from = bodies[i]; b.Nodes = MathX.Clamp(from.GetInt("nodes"), 2, VortexFrame.MaxNodes); b.Sync(VortexStateIo.Reader(from)); _bodies.Add(b); }
            SaveNode watches = node["watches"]; for (int i = 0; i < watches.Count; i++) { var w = new VortexWatch(); w.Sync(VortexStateIo.Reader(watches[i])); _watches.Add(w); }
            _archive.Load(node["archive"]); SaveNode tracks = node["tracks"];
            for (int i = 0; i < tracks.Count; i++)
            {
                SaveNode s = tracks[i]; var t = new VortexTrack { VortexId = s.GetInt("id"), ParentId = s.GetInt("parent"), Kind = (VortexKind)s.GetInt("kind") }; byte[] raw = s.GetBytes("times") ?? Array.Empty<byte>(); float[] v = s.GetFloats("points") ?? Array.Empty<float>(); var times = new double[raw.Length / 8]; Buffer.BlockCopy(raw, 0, times, 0, times.Length * 8);
                for (int k = 0; k < times.Length && 5 * k + 4 < v.Length; k++) t.Points.Add(new VortexTrackPoint { Time = times[k], Position = new Vec2(v[5 * k], v[5 * k + 1]), CoreRadius = v[5 * k + 2], SurfaceVmax = v[5 * k + 3], DamageRadius = v[5 * k + 4] }); _tracks.Add(t);
            }
            Arrange(_now);
        }
    }
}
