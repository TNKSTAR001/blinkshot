using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    internal sealed partial class StructureRuntime
    {
        /// <summary>Largest piece that leaves as one body. Bigger roofs and walls break along their weakest seams on the way out.</summary>
        const int MaxPieceParts = 14; const float MaxPieceMass = 900f, MaxPieceSize = 6.2f;
        /// <summary>Heaviest piece handed to the debris system; beyond this it falls where it stands.</summary>
        const float MaxBodyMass = 2600f;

        // parts falling in place: when they let go, where from, where to, and the point they swing about
        readonly double[] _fallStart; readonly Pose3[] _fallFrom, _fallTo; readonly Vec3[] _fallPivot; readonly float[] _fallTime; int _falling, _pile;
        readonly float[] _breachArea = new float[RoomAir.MaxRooms]; readonly int[] _breachBy = new int[RoomAir.MaxRooms];

        /// <summary>
        /// Finds out what still has a way to the ground. Parts that lost every fastening but still sit on something and are heavy enough stay
        /// there, loose. Everything else is released.
        /// </summary>
        void Settle(double time)
        {
            for (int round = 0; round < 4; round++)
            {
                Reach(); bool[] reach = _w.Reach; bool rested = false, any = false; int n = M.PartCount;
                for (int i = 0; i < n; i++)
                {
                    if (!_present[i] || reach[i]) continue; any = true; List<int> island = _w.Island; Gather(i, island);
                    if (Rests(island)) { rested = true; foreach (int p in island) reach[p] = true; } else { ReleaseIsland(island, time); foreach (int p in island) reach[p] = true; }
                }
                if (!any || !rested) return;
            }
        }

        /// <summary>Marks every part with a chain of acting joints to the ground. Hanging parts follow the holders that keep the larger share of their joints.</summary>
        void Reach()
        {
            bool[] reach = _w.Reach; int[] queue = _w.Queue; int head = 0, tail = 0, n = M.PartCount; for (int i = 0; i < n; i++) { reach[i] = M.Ground[i] && _present[i]; if (reach[i]) queue[tail++] = i; }
            for (int j = 0; j < M.JointCount; j++) { int a = M.A[j]; if (M.B[j] < 0 && _acting[j] != 0 && _present[a] && !reach[a] && M.Structural[a]) { reach[a] = true; queue[tail++] = a; } }
            while (head < tail) { int p = queue[head++]; for (int k = M.PartJointStart[p]; k < M.PartJointStart[p + 1]; k++) { int j = M.PartJoints[k]; if (_acting[j] == 0) continue; int q = M.A[j] == p ? M.B[j] : M.A[j]; if (q < 0 || reach[q] || !_present[q] || !M.Structural[q]) continue; reach[q] = true; queue[tail++] = q; } }
            int[] order = M.LeafOrder;
            for (int o = order.Length - 1; o >= 0; o--)
            {
                int i = order[o]; if (!_present[i]) continue; int held = 0, lost = 0; for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++) { int j = M.Hangs[k]; if (_acting[j] != 1) continue; int b = M.B[j]; if (b < 0 || reach[b]) held++; else lost++; }
                reach[i] = held > 0 && held >= lost; if (held == 0 || lost == 0) continue;
                for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++) { int j = M.Hangs[k]; if (_acting[j] != 1) continue; int b = M.B[j]; if ((b < 0 || reach[b]) != reach[i]) Sever(j, _lastBreakEvent); }
            }
        }
        /// <summary>Breaks a joint as a consequence of something already logged.</summary>
        void Sever(int j, int eventId)
        {
            ref ConnectionState c = ref S.Connections[j]; if (!c.Failed) { c.Failed = true; c.Integrity = 0f; c.FailEvent = eventId; } _contact[j] = 0; if (_present[M.A[j]]) SetActing(j, 0); else { _acting[j] = 0; if (M.Structural[M.A[j]] && M.B[j] >= 0) Soil(M.B[j]); } _redistributed = true;
        }
        void Gather(int from, List<int> island)
        {
            bool[] reach = _w.Reach; int stamp = ++_w.Stamp; int[] seen = _w.Touched; island.Clear(); island.Add(from); seen[from] = stamp;
            for (int at = 0; at < island.Count; at++) { int p = island[at]; for (int k = M.PartJointStart[p]; k < M.PartJointStart[p + 1]; k++) { int j = M.PartJoints[k]; if (_acting[j] == 0) continue; int q = M.A[j] == p ? M.B[j] : M.A[j]; if (q < 0 || seen[q] == stamp || !_present[q] || reach[q]) continue; seen[q] = stamp; island.Add(q); } }
            island.Sort();
        }

        /// <summary>A loose group stays if it still sits on something, the net load presses it down, and friction holds it sideways.</summary>
        bool Rests(List<int> island)
        {
            bool[] reach = _w.Reach; Vec3 net = Vec3.Zero; int seats = 0; foreach (int p in island) { net += S.Components[p].LastForce; net.Y -= M.Weight[p]; }
            if (net.Y >= -1f || net.XZ.Length > -0.5f * net.Y) return false;
            foreach (int p in island) for (int k = M.HangStart[p]; k < M.HangStart[p + 1]; k++) { int j = M.Hangs[k], b = M.B[j]; if (_contact[j] == 2 && (b < 0 || _present[b] && reach[b])) seats++; }
            if (seats == 0) return false; foreach (int p in island) for (int k = M.HangStart[p]; k < M.HangStart[p + 1]; k++) { int j = M.Hangs[k], b = M.B[j]; if (_contact[j] == 2 && (b < 0 || _present[b] && reach[b])) { _contact[j] = 1; SetActing(j, 2); } }
            return true;
        }

        void ReleaseIsland(List<int> island, double time)
        {
            int last = 0, joint = -1, main = island[0]; float heaviest = -1f; bool frame = false;
            foreach (int p in island)
            {
                for (int k = M.PartJointStart[p]; k < M.PartJointStart[p + 1]; k++) { int j = M.PartJoints[k]; if (S.Connections[j].Failed && S.Connections[j].FailEvent > last) { last = S.Connections[j].FailEvent; joint = j; } }
                frame |= M.Structural[p]; float m = _parts[p].Mass * (M.Structural[p] ? 4f : 1f); if (m > heaviest) { heaviest = m; main = p; }
            }
            if (last == 0) last = _lastBreakEvent; EntityRef source = joint >= 0 ? JointRef(joint) : PartRef(main); int cause = last;
            if (island.Count > 2 || frame) cause = _system.Log(new SimEvent { Type = SimEventType.SectionCollapsed, Subject = PartRef(main), Source = source, Cause = CauseKind.LossOfSupport, CauseId = last, Position = S.Pose.TransformPoint(M.Center[main]), Value0 = island.Count, Note = _parts[main].Name });
            Array.Clear(_breachArea, 0, _breachArea.Length); foreach (int p in island) { int r = _parts[p].Room; if (r < 0 || r >= _breachArea.Length || M.Blueprint.FrontRoom[p] >= 0) continue; float area = _parts[p].OpeningArea; if (area > (_breachArea[r] > 0f ? _parts[_breachBy[r]].OpeningArea : 0f)) _breachBy[r] = p; _breachArea[r] += area; }

            List<int> piece = _w.Members; int[] taken = _w.Cluster; foreach (int p in island) taken[p] = 0; int first = 0;
            for (int left = island.Count; left > 0;)
            {
                // frame parts seed pieces before loose panels do
                int seed = -1; for (int i = first; i < island.Count; i++) { int p = island[i]; if (taken[p] != 0) { if (i == first) first++; continue; } if (M.Structural[p]) { seed = p; break; } if (seed < 0) seed = p; }
                Grow(seed, piece, taken); left -= piece.Count; Drop(piece, time, cause, source, island.Count == 1);
            }
            for (int r = 0; r < S.Rooms.Length && r < _breachArea.Length; r++) if (_breachArea[r] > 0.05f) Breach(_breachBy[r], _breachArea[r], S.Components[_breachBy[r]].LastEvent, S.Components[_breachBy[r]].Cause, source);
        }

        /// <summary>Takes parts joined to the seed until the piece is as large as something that would hold together in the air.</summary>
        void Grow(int seed, List<int> piece, int[] taken)
        {
            piece.Clear(); piece.Add(seed); taken[seed] = 1; float mass = _parts[seed].Mass; Aabb box = BoxOf(seed); float limit = MathF.Max(MaxPieceSize, Longest(box) + 0.6f); Vec3 facing = Facing(seed);
            for (int at = 0; at < piece.Count && piece.Count < MaxPieceParts; at++)
            {
                int p = piece[at]; for (int k = M.PartJointStart[p]; k < M.PartJointStart[p + 1] && piece.Count < MaxPieceParts; k++)
                {
                    int j = M.PartJoints[k]; if (_acting[j] == 0) continue; int q = M.A[j] == p ? M.B[j] : M.A[j]; if (q < 0 || !_present[q] || _w.Reach[q] || taken[q] != 0) continue; if (mass + _parts[q].Mass > MaxPieceMass) continue;
                    Vec3 f = Facing(q); if (f.SqrLength > 0.5f && facing.SqrLength > 0.5f && Vec3.Dot(f, facing) < 0.85f) continue; Aabb grown = box, add = BoxOf(q); grown.Encapsulate(add.Min); grown.Encapsulate(add.Max); if (Longest(grown) > limit) continue;
                    if (facing.SqrLength < 0.5f) facing = f; box = grown; mass += _parts[q].Mass; taken[q] = 1; piece.Add(q);
                }
            }
        }
        static float Longest(in Aabb b) { Vec3 d = b.Max - b.Min; return MathF.Max(d.X, MathF.Max(d.Y, d.Z)); }
        Aabb BoxOf(int part) { Pose3 l = _parts[part].Local; Vec3 h = _parts[part].HalfExtents, x = l.Rotation.Right * h.X, y = l.Rotation.Up * h.Y, z = l.Rotation.Forward * h.Z, e = new Vec3(MathF.Abs(x.X) + MathF.Abs(y.X) + MathF.Abs(z.X), MathF.Abs(x.Y) + MathF.Abs(y.Y) + MathF.Abs(z.Y), MathF.Abs(x.Z) + MathF.Abs(y.Z) + MathF.Abs(z.Z)); return new Aabb(l.Position - e, l.Position + e); }
        /// <summary>Outward normal of sheet-like parts, zero for bars and blocks. Pieces do not fold around corners or ridges.</summary>
        Vec3 Facing(int part) { Vec3 h = _parts[part].HalfExtents; return h.Z < 0.2f * MathF.Min(h.X, h.Y) && _parts[part].Kind != ComponentKind.Truss ? M.Normal[part] : Vec3.Zero; }

        /// <summary>Hands one piece to the debris system, or lets it fall in place when wind cannot shift it.</summary>
        void Drop(List<int> piece, double time, int cause, EntityRef source, bool alone)
        {
            int main = piece[0], sheet = -1; float mass = 0f, area = 0f, biggest = 0f; Vec3 com = Vec3.Zero, push = Vec3.Zero;
            foreach (int p in piece) { ComponentDef c = _parts[p]; mass += c.Mass; com += M.Center[p] * c.Mass; push += S.Components[p].LastForce; Vec3 h = c.HalfExtents; float a = 4f * h.X * h.Y; if (Facing(p).SqrLength > 0.5f && a > biggest) { biggest = a; sheet = p; } if (M.InFront[p] < 0 || !_present[M.InFront[p]]) area = MathF.Max(area, a); }
            com = com / mass; ComponentDef head = _parts[main]; float speed = S.Components[main].LocalWind, q = 0.5f * _density * speed * speed; CauseKind kind = alone ? S.Components[main].Cause : CauseKind.LossOfSupport; if (kind == CauseKind.None) kind = CauseKind.LossOfSupport;
            bool glass = piece.Count == 1 && head.Kind == ComponentKind.Window; int id = _system.Log(new SimEvent { Type = glass ? SimEventType.ComponentDamaged : SimEventType.ComponentDetached, Subject = PartRef(main), Source = source, Cause = kind, CauseId = cause, Position = S.Pose.TransformPoint(com), Value0 = glass ? 1f : speed, Note = head.Name });
            foreach (int p in piece) Vacate(p, id); if (glass) { Finish(main, ComponentStatus.Destroyed, id); S.Components[main].Damage = 1f; return; }

            float flight = q * 1.2f * area / (mass * SimConstants.Gravity); int body = 0; bool canFly = mass <= MaxBodyMass && (flight > 0.3f || mass < 350f);
            if (canFly && _ctx.Debris != null)
            {
                Quat turn = _parts[sheet >= 0 ? sheet : main].Local.Rotation; Vec3 half = Vec3.Zero; var frame = new Pose3(com, turn); foreach (int p in piece) Bound(frame, p, ref half); Pose3 world = S.Pose.Transform(frame);
                Vec3 v = push / mass * 0.15f; float l = v.Length; if (l > 10f) v = v * (10f / l); Vec3 spin = S.Pose.TransformDirection(Vec3.Cross(Vec3.Up, S.Pose.InverseTransformDirection(push).Flat.Normalized)) * MathF.Min(3f, flight); MotionState motion = new MotionState { Position = world.Position, Rotation = world.Rotation, Velocity = v, AngularVelocity = spin };
                body = _ctx.Debris.Spawn(new DebrisBody { Shape = ShapeOf(head, half), Material = _parts[sheet >= 0 ? sheet : main].Material, Style = head.Style, Origin = PartRef(main), Body = motion, PreviousBody = motion, HalfExtents = half, Mass = mass, SpawnTime = time, CauseEvent = id, Vortex = _vortex, Hazard = mass > 1.5f }, id);
                if (body > 0) { foreach (int p in piece) { Finish(p, ComponentStatus.Detached, id); S.Components[p].DebrisId = body; Quat back = turn.Conjugate; S.Components[p].Offset = new Pose3(back.Rotate(M.Center[p] - com), (back * _parts[p].Local.Rotation).Normalized); } return; }
            }
            if (canFly && mass < 350f) { foreach (int p in piece) { Finish(p, ComponentStatus.Destroyed, id); S.Components[p].Damage = 1f; } return; }
            FallInPlace(piece, time, id, com, push);
        }
        void Bound(in Pose3 frame, int part, ref Vec3 half)
        {
            Pose3 l = _parts[part].Local; Vec3 h = _parts[part].HalfExtents; for (int k = 0; k < 8; k++) { Vec3 c = frame.InverseTransformPoint(l.TransformPoint(new Vec3((k & 1) == 0 ? -h.X : h.X, (k & 2) == 0 ? -h.Y : h.Y, (k & 4) == 0 ? -h.Z : h.Z))); half = Vec3.Max(half, new Vec3(MathF.Abs(c.X), MathF.Abs(c.Y), MathF.Abs(c.Z))); }
        }
        static DebrisShape ShapeOf(ComponentDef c, Vec3 half)
        {
            float a = MathF.Max(half.X, MathF.Max(half.Y, half.Z)), t = MathF.Min(half.X, MathF.Min(half.Y, half.Z)), m = half.X + half.Y + half.Z - a - t;
            switch (c.Material) { case MaterialKind.CorrugatedSteel: case MaterialKind.Tin: case MaterialKind.Aluminium: if (t < 0.25f * m) return DebrisShape.Sheet; break; case MaterialKind.Brick: case MaterialKind.Concrete: case MaterialKind.ReinforcedConcrete: return DebrisShape.Chunk; }
            if (c.Kind == ComponentKind.Truss || a > 4.5f * m) return DebrisShape.Board; return t < 0.3f * m ? DebrisShape.Panel : DebrisShape.Chunk;
        }

        /// <summary>Cuts every tie of a part that is leaving, including the sheet action it lent to the frame.</summary>
        void Vacate(int part, int eventId)
        {
            if (!_present[part]) return; for (int k = M.PartJointStart[part]; k < M.PartJointStart[part + 1]; k++) Sever(M.PartJoints[k], eventId); for (int k = M.LentStart[part]; k < M.LentStart[part + 1]; k++) Sever(M.Lent[k], eventId);
            for (int k = M.BesideStart[part]; k < M.BesideStart[part + 1]; k++) { int q = M.Beside[k]; _loose[q] = MathF.Min(PeelMost, _loose[q] + PeelPerEdge); }
            _present[part] = false; _open[part] = false; if (M.Structural[part]) Soil(part); S.RemainingComponents--; _system.DropCollider(this, part);
        }
        void Finish(int part, ComponentStatus status, int eventId)
        {
            ref ComponentState c = ref S.Components[part]; c.Status = status; c.LastEvent = eventId; if (c.Cause == CauseKind.None) c.Cause = CauseKind.LossOfSupport; c.Demand = 0f; c.LastForce = Vec3.Zero; if (status != ComponentStatus.Attached) c.Damage = MathF.Max(c.Damage, 0.6f); S.AnyDamage = true; S.Version++;
        }

        // ------------------------------------------------------------ falling where it stands

        void FallInPlace(List<int> piece, double time, int eventId, Vec3 com, Vec3 push)
        {
            Aabb box = Aabb.Empty; foreach (int p in piece) { Aabb b = BoxOf(p); box.Encapsulate(b.Min); box.Encapsulate(b.Max); } Vec3 size = box.Max - box.Min; ComponentDef head = _parts[piece[0]]; Vec3 dir = S.Pose.InverseTransformDirection(push).Flat; Vec3 n = M.Normal[piece[0]].Flat;
            // thin upright pieces fall over their base the way the wind pushes them; everything else drops
            bool upright = size.Y > 1.4f * MathF.Min(size.X, size.Z) && head.Kind != ComponentKind.Truss; if (head.Kind == ComponentKind.WallFrame || head.Kind == ComponentKind.InteriorWall || head.Kind == ComponentKind.Siding) { upright = true; if (n.SqrLength > 0.3f) dir = n.Normalized * (Vec3.Dot(dir, n) >= 0f ? 1f : -1f); }
            if (dir.SqrLength < 1e-4f) dir = n.SqrLength > 0.3f ? n : Vec3.FromXZ(MathX.FromBearing(MathX.TwoPi * SimRandom.Value01(Seed, 7700u + (uint)piece[0])), 0f); dir = dir.Normalized;
            float floor = RestingLevel(box, piece), pile = MathF.Min(0.7f, 0.05f * _pile); _pile++; float jitter = SimRandom.Value01(Seed, 9100u + (uint)piece[0]) - 0.5f; Quat turn; Vec3 pivot; float drop, duration;
            if (upright)
            {
                float lean = MathX.HalfPi - 0.05f - 0.10f * SimRandom.Value01(Seed, 9300u + (uint)piece[0]); turn = Quat.AxisAngle(Vec3.Cross(Vec3.Up, dir), lean); pivot = new Vec3(com.X, box.Min.Y, com.Z) + dir * (0.5f * (MathF.Abs(dir.X) * size.X + MathF.Abs(dir.Z) * size.Z)); drop = MathF.Max(0f, box.Min.Y - floor - pile * 0.4f); duration = 1.25f * MathF.Sqrt(2f * (drop + 0.5f * size.Y) / SimConstants.Gravity);
            }
            else { turn = Quat.AxisAngle(Vec3.Cross(Vec3.Up, dir), 0.10f + 0.12f * jitter) * Quat.Yaw(0.15f * jitter); pivot = com; drop = MathF.Max(0f, box.Min.Y - floor - pile); duration = MathF.Sqrt(2f * MathF.Max(0.05f, drop) / SimConstants.Gravity); }
            foreach (int p in piece)
            {
                Pose3 o = S.Components[p].Offset; Vec3 at = M.Center[p] + o.Position, end = pivot + turn.Rotate(at - pivot) - new Vec3(0f, drop, 0f); Finish(p, ComponentStatus.Collapsed, eventId); _fallStart[p] = time; _fallFrom[p] = o; _fallTo[p] = new Pose3(end - M.Center[p], (turn * o.Rotation).Normalized); _fallPivot[p] = pivot; _fallTime[p] = MathF.Max(0.1f, duration); _falling++;
            }
        }
        /// <summary>Top of whatever is still standing under a falling piece, else the floor inside the building or the ground outside.</summary>
        float RestingLevel(in Aabb box, List<int> piece)
        {
            Vec3 c = box.Center; bool inside = MathF.Abs(c.X) < M.ShellHalf.X && MathF.Abs(c.Z) < M.ShellHalf.Z; float level = inside ? M.Blueprint.FloorLevel : 0f; float hx = 0.25f * (box.Max.X - box.Min.X), hz = 0.25f * (box.Max.Z - box.Min.Z);
            for (int i = 0; i < M.PartCount; i++) { if (!_present[i] || !M.Structural[i] || M.Ground[i]) continue; Aabb b = BoxOf(i); if (b.Max.Y > box.Min.Y + 0.15f || b.Max.X < c.X - hx || b.Min.X > c.X + hx || b.Max.Z < c.Z - hz || b.Min.Z > c.Z + hz) continue; level = MathF.Max(level, b.Max.Y); }
            return level;
        }
        void Fall(double time)
        {
            for (int p = 0; p < M.PartCount; p++)
            {
                if (_fallTime[p] <= 0f) continue; float t = (float)(time - _fallStart[p]) / _fallTime[p]; Pose3 a = _fallFrom[p], b = _fallTo[p];
                if (t >= 1f) { S.Components[p].Offset = b; _fallTime[p] = 0f; _falling--; S.Version++; _system.PlaceCollider(this, p); continue; }
                // constant acceleration: progress grows with the square of time, and swinging pieces follow the arc about their pivot
                float s = t * t; Quat full = (b.Rotation * a.Rotation.Conjugate).Normalized, part = Quat.Nlerp(Quat.Identity, full, s); Vec3 pivot = _fallPivot[p], start = M.Center[p] + a.Position, swung = pivot + part.Rotate(start - pivot), end = M.Center[p] + b.Position, arc = pivot + full.Rotate(start - pivot);
                S.Components[p].Offset = new Pose3(swung + (end - arc) * s - M.Center[p], (part * a.Rotation).Normalized);
            }
        }
    }
}
