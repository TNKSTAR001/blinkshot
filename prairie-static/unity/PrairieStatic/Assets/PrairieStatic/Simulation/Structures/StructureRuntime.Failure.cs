using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class StructureRuntime
    {
        /// <summary>Joints that may let go in one evaluation, of which in the frame. The rest wait for the load to find its new path.</summary>
        const int MaxBreaks = 28, MaxFrameBreaks = 8;
        /// <summary>Force below which a contact neither lifts nor lands, N. Keeps a part at the point of balance from chattering.</summary>
        const float ContactForce = 60f;
        /// <summary>Strength lost per second at full demand; falls with a high power of demand, so ten seconds at 90 % cost far more than a minute at 60 %.</summary>
        const float WearRate = 0.05f;

        readonly int[] _worst = new int[96]; readonly float[] _worstDemand = new float[96], _worstPull = new float[96]; bool _factorDirty, _redistributed; float _lastPush = 1f;
        readonly int[] _breachEvent, _breachPart, _jumpEvent; readonly float[] _breachPressure; readonly double[] _breachTime;

        void Evaluate(double time, float dt, long tick)
        {
            StructureWorkspace w = _w; w.Fit(M); _now = time; if (_changed) { _changed = false; Settle(time); _lastBreak = time; }
            Loads(dt); if (_factorDirty) { M.Solver.Update(_factor, _acting, _present, w.Frame); _factorDirty = false; }
            Statics(w); NoteOpenings(); PressureJumps(time); bool contacts = Demands(dt, out int waiting); if (S.AnyDamage) Sag(time, w);
            if (waiting > 0) LetGo(waiting, time); if (waiting > 0 || contacts) { _lastBreak = waiting > 0 ? time : _lastBreak; Settle(time); }
        }

        /// <summary>Works out demand on every joint, wears those near capacity, moves contacts, and lists the overloaded ones worst first.</summary>
        bool Demands(float dt, out int waiting)
        {
            StructureWorkspace w = _w; waiting = 0; bool contacts = false; float push = MathF.Max(1f, _peakNode * _peakNode), ratio = MathX.Clamp(push / MathF.Max(1f, _lastPush), 0.25f, 4f); _lastPush = push; ConnectionState[] joints = S.Connections; ComponentState[] parts = S.Components; for (int i = 0; i < M.PartCount; i++) parts[i].Demand = 0f;
            for (int j = 0; j < M.JointCount; j++)
            {
                byte acting = _acting[j]; if (acting == 0 && _contact[j] != 2) { joints[j].Demand = 0f; continue; } int a = M.A[j]; float d, pull;
                if (acting == 0)
                {
                    pull = Vec3.Dot(w.Force[j], M.Axis[j]); if (_present[a] && pull < -ContactForce) { _contact[j] = 1; SetActing(j, 2); contacts = true; } joints[j].Demand = 0f; continue;
                }
                if (acting == 2)
                {
                    d = RestingDemand(j, w.Force[j], w.Moment[j], out pull); joints[j].Demand = MathF.Min(d, 9f); if (pull > ContactForce) { _contact[j] = 2; SetActing(j, 0); contacts = true; } else if (d >= 1f && pull < 0f) { _contact[j] = 3; SetActing(j, 0); contacts = true; } continue;
                }
                d = DemandOn(j, w.Force[j], w.Moment[j], Strength(j), out pull); if (float.IsNaN(d)) d = 0f;
                if (_redistributed) { float expected = joints[j].Demand * ratio; _shifted[j] = d > 1e-3f ? MathX.Saturate((_shifted[j] * MathF.Min(expected, d) + MathF.Max(0f, d - expected)) / d) : 0f; }
                joints[j].Demand = d; if (d > joints[j].PeakDemand) joints[j].PeakDemand = d; if (d > parts[a].Demand) parts[a].Demand = d;
                if (d > 0.6f && d < 1f) joints[j].Integrity = MathF.Max(0.05f, joints[j].Integrity - WearRate * MathF.Pow(d, M.Fatigue[j]) * dt);
                if (d < 1f) continue; int at = waiting < _worst.Length ? waiting++ : _worst.Length; if (at == _worst.Length && d <= _worstDemand[at - 1]) continue; if (at == _worst.Length) at--;
                while (at > 0 && _worstDemand[at - 1] < d) { _worst[at] = _worst[at - 1]; _worstDemand[at] = _worstDemand[at - 1]; _worstPull[at] = _worstPull[at - 1]; at--; } _worst[at] = j; _worstDemand[at] = d; _worstPull[at] = pull;
            }
            _redistributed = contacts; return contacts;
        }

        void SetActing(int j, byte value)
        {
            if (_acting[j] == value) return; _acting[j] = value; int a = M.A[j], b = M.B[j];
            if (!M.Structural[a]) { _leafInverse[a] = LiveHangers(a) > 1 ? M.ComputeLeafInverse(a, _acting) : null; return; }
            Soil(a); if (b >= 0) Soil(b);
        }
        /// <summary>Marks a part's column of the frame matrix for refactoring, taking a private copy of the shared factor first.</summary>
        void Soil(int part) { if (M.Solver.SlotOf[part] < 0) return; if (_factor.Shared) _factor = M.Solver.CopyOf(_factor); M.Solver.MarkDirty(_factor, part); _factorDirty = true; }
        int LiveHangers(int part) { int n = 0; for (int k = M.HangStart[part]; k < M.HangStart[part + 1]; k++) if (_acting[M.Hangs[k]] == 1) n++; return n; }

        /// <summary>
        /// Breaks the worst joints. A joint is spared this time round when one next to it has just gone, unless it is far past capacity: once the
        /// nearest fuse blows, the load it was carrying never reaches the next one.
        /// </summary>
        void LetGo(int waiting, double time)
        {
            InternalShare(waiting); int[] touched = _w.Touched; int stamp = ++_w.Stamp, broken = 0, frame = 0;
            for (int k = 0; k < waiting && broken < MaxBreaks; k++)
            {
                int j = _worst[k], a = M.A[j], b = M.B[j]; float d = _worstDemand[k]; bool inFrame = M.Structural[a]; if (touched[a] == stamp && d < 1.6f || b >= 0 && touched[b] == stamp && d < 1.6f && inFrame) continue; if (inFrame && frame >= MaxFrameBreaks) continue;
                Why(j, _worstPull[k], _w.PullInternal[j], out CauseKind cause, out EntityRef source, out int causeId); FailJoint(j, d, _worstPull[k], cause, source, causeId, touched[a] != stamp); touched[a] = stamp; if (b >= 0 && inFrame) touched[b] = stamp; broken++; if (inFrame) frame++;
            }
        }

        void FailJoint(int j, float demand, float pull, CauseKind cause, EntityRef source, int causeId, bool report)
        {
            ref ConnectionState c = ref S.Connections[j]; int a = M.A[j]; if (c.Failed) return; c.Failed = true; c.Integrity = 0f; ComponentDef part = _parts[a]; ref ComponentState state = ref S.Components[a];
            if (report || state.LastEvent == 0)
            {
                int room = part.Room >= 0 ? part.Room : StrongestRoom(); c.FailEvent = _system.Log(new SimEvent { Type = SimEventType.ConnectionFailed, Subject = JointRef(j), Source = source, Cause = cause, CauseId = causeId, Position = S.Pose.TransformPoint(M.P[j]), Value0 = demand, Value1 = state.LocalWind, Value2 = room >= 0 ? S.Rooms[room].Pressure : 0f, Note = part.Name });
                state.LastEvent = c.FailEvent; state.Cause = cause;
            }
            else c.FailEvent = state.LastEvent;
            _lastBreakEvent = c.FailEvent; if (state.Status == ComponentStatus.Attached) state.Status = ComponentStatus.Loosened; S.AnyDamage = true; S.Version++; _redistributed = true;
            _contact[j] = M.CanRest[j] ? (byte)(pull < 0f ? 1 : 2) : (byte)0; SetActing(j, _contact[j] == 1 ? (byte)2 : (byte)0);
        }

        // ------------------------------------------------------------ why

        /// <summary>Repeats the statics with room pressure alone for the overloaded joints, to tell a roof pushed up from inside from one pulled off by suction.</summary>
        void InternalShare(int waiting)
        {
            StructureWorkspace w = _w; for (int k = 0; k < waiting; k++) w.PullInternal[_worst[k]] = 0f; int top = StrongestRoom(); if (top < 0 || MathF.Abs(S.Rooms[top].Pressure) < 120f) return;
            for (int i = 0; i < M.PartCount; i++) { w.OwnLocal[i] = w.OwnFrame[i] = w.PassLocal[i] = w.PassFrame[i] = w.TurnLocal[i] = w.TurnFrame[i] = Vec3.Zero; }
            foreach (int b in M.Boundary) { if (!_present[b]) continue; ComponentDef c = _parts[b]; int far = M.Blueprint.FrontRoom[b]; float p = S.Rooms[c.Room].Pressure - (far >= 0 ? S.Rooms[far].Pressure : 0f); w.OwnLocal[b] = w.OwnFrame[b] = M.Normal[b] * (p * c.ExposedArea * (1f - M.Blueprint.Aero[b].Overhang)); }
            Statics(w); for (int k = 0; k < waiting; k++) { int j = _worst[k]; w.PullInternal[j] = Vec3.Dot(w.Force[j], M.Axis[j]); }
        }
        int StrongestRoom() { int best = -1; float most = 0f; for (int r = 0; r < S.Rooms.Length; r++) { float p = MathF.Abs(S.Rooms[r].Pressure) * (S.Rooms[r].Breached ? 1.5f : 1f); if (p > most) { most = p; best = r; } } return best; }

        void Why(int j, float pull, float internalPull, out CauseKind cause, out EntityRef source, out int causeId)
        {
            float inside = pull > 1f && internalPull > 0f ? MathX.Saturate(internalPull / pull) : 0f, moved = _shifted[j];
            if (moved > 0.35f && moved >= inside) { int near = NearestBroken(j); if (near >= 0) { cause = CauseKind.LoadRedistribution; source = JointRef(near); causeId = S.Connections[near].FailEvent; return; } }
            if (inside > 0.35f)
            {
                int room = BreachedRoom(j); if (room >= 0) { cause = CauseKind.InternalPressure; source = PartRef(_breachPart[room]); causeId = _jumpEvent[room] != 0 ? _jumpEvent[room] : _breachEvent[room]; return; }
            }
            WindCause(j, out cause, out source, out causeId);
        }
        /// <summary>Room whose breach explains a pressure-driven failure: the part's own room, else the most pressurised breached one.</summary>
        int BreachedRoom(int j)
        {
            int own = _parts[M.A[j]].Room; if (own >= 0 && _breachEvent[own] != 0) return own; int best = -1; float most = 100f; for (int r = 0; r < S.Rooms.Length; r++) if (_breachEvent[r] != 0 && S.Rooms[r].Pressure > most) { most = S.Rooms[r].Pressure; best = r; } return best;
        }
        /// <summary>The most recent failure one or two parts away.</summary>
        int NearestBroken(int j)
        {
            int best = -1, a = M.A[j], b = M.B[j]; Newest(a, j, ref best); if (b >= 0 && !M.Ground[b]) Newest(b, j, ref best); if (best >= 0) return best;
            for (int side = 0; side < 2; side++)
            {
                int p = side == 0 ? a : b; if (p < 0 || M.Ground[p]) continue;
                for (int k = M.PartJointStart[p]; k < M.PartJointStart[p + 1]; k++) { int q = M.PartJoints[k], other = M.A[q] == p ? M.B[q] : M.A[q]; if (other >= 0 && !M.Ground[other]) Newest(other, j, ref best); }
            }
            return best;
        }
        void Newest(int part, int except, ref int best)
        {
            for (int k = M.PartJointStart[part]; k < M.PartJointStart[part + 1]; k++) { int q = M.PartJoints[k]; if (q == except || !S.Connections[q].Failed || S.Connections[q].FailEvent == 0) continue; if (best < 0 || S.Connections[q].FailEvent > S.Connections[best].FailEvent) best = q; }
        }
        void WindCause(int j, out CauseKind cause, out EntityRef source, out int causeId)
        {
            if (_peakNode < 20f)
            {
                // hardly any wind: water against the walls, a member burned thin, or something that was holding it is gone
                if (Flooding) { cause = CauseKind.Water; source = new EntityRef(EntityKind.River, 0); causeId = 0; return; }
                int a = M.A[j], b = M.B[j], hot = Softening(a) < 0.8f ? a : b >= 0 && Softening(b) < 0.8f ? b : -1; if (hot >= 0) { cause = CauseKind.Fire; source = PartRef(hot); causeId = S.Components[hot].LastEvent; return; }
                cause = CauseKind.LossOfSupport; source = _lastBreakEvent != 0 ? PartRef(a) : EntityRef.None; causeId = _lastBreakEvent; return;
            }
            cause = CauseKind.Wind; if (_vortex != 0) { source = new EntityRef(EntityKind.Vortex, _vortex); causeId = _system.TouchdownOf(_vortex); } else { source = _system.NearestCell(S.Pose.Position); causeId = 0; }
        }

        // ------------------------------------------------------------ openings and room pressure

        /// <summary>Area open through a part that is still in place: a door someone opened, or a hole punched by debris.</summary>
        float HoleArea(int part)
        {
            ComponentDef c = _parts[part]; if (_open[part]) return c.OpeningArea; float d = S.Components[part].Damage; return d >= 1f ? MathF.Min(0.25f, c.OpeningArea) : 0f;
        }
        void Breach(int part, float area, int causeId, CauseKind cause, EntityRef source)
        {
            int r = _parts[part].Room, far = r >= 0 ? M.Blueprint.FrontRoom[part] : -1; if (r < 0 || area < 0.05f || far >= 0) return; int id = _system.Log(new SimEvent { Type = SimEventType.EnvelopeBreached, Subject = PartRef(part), Source = source, Cause = cause, CauseId = causeId, Position = S.Pose.TransformPoint(M.Center[part]), Value0 = area, Note = _parts[part].Name });
            S.Rooms[r].Breached = true; bool larger = _breachPart[r] < 0 || area >= _parts[_breachPart[r]].OpeningArea * 0.8f && _jumpEvent[r] == 0; if (!larger) return; _breachPart[r] = part; _breachEvent[r] = id; _breachPressure[r] = S.Rooms[r].Pressure; _breachTime[r] = _ctx.Time; _jumpEvent[r] = 0;
        }
        void NoteOpenings()
        {
            for (int r = 0; r < S.Rooms.Length; r++) S.Rooms[r].OpeningWindward = S.Rooms[r].OpeningLeeward = 0f;
            foreach (int b in M.Boundary) { ComponentDef c = _parts[b]; if (M.Blueprint.FrontRoom[b] >= 0) continue; float open = _present[b] ? HoleArea(b) : c.OpeningArea; if (open <= 0f) continue; if (_w.OutsideFrame[b] > 0f) S.Rooms[c.Room].OpeningWindward += open; else S.Rooms[c.Room].OpeningLeeward += open; }
        }
        void PressureJumps(double time)
        {
            for (int r = 0; r < S.Rooms.Length; r++)
            {
                if (_breachEvent[r] == 0 || _jumpEvent[r] != 0 || time - _breachTime[r] > 1.5) continue; float jump = S.Rooms[r].Pressure - _breachPressure[r]; if (MathF.Abs(jump) < 150f) continue;
                _jumpEvent[r] = _system.Log(new SimEvent { Type = SimEventType.InternalPressureJump, Subject = PartRef(_breachPart[r]), Source = PartRef(_breachPart[r]), Cause = CauseKind.InternalPressure, CauseId = _breachEvent[r], Position = S.Pose.TransformPoint(S.Archetype.Rooms[r].Center), Value0 = jump, Note = S.Archetype.Rooms[r].Name });
            }
        }

        // ------------------------------------------------------------ what it looks like before it goes

        /// <summary>
        /// Movement of loosened parts for the eye: the frame's computed movement where supports have gone, and panels that have lost part of their
        /// nailing lifting and shuddering about what still holds them.
        /// </summary>
        void Sag(double time, StructureWorkspace w)
        {
            for (int i = 0; i < M.PartCount; i++)
            {
                ref ComponentState c = ref S.Components[i]; if (!_present[i] || M.Ground[i] || _open[i]) continue; Pose3 target = Pose3.Identity;
                if (M.Structural[i]) { Vec3 u = w.Move[i], t = w.Turn[i]; float l = u.Length, a = t.Length; if (l > 0.004f || a > 0.004f) { if (l > 0.35f) u = u * (0.35f / l); if (a > 0.12f) t = t * (0.12f / a); target = new Pose3(u, Quat.AxisAngle(t, MathF.Min(a, 0.12f))); } }
                else
                {
                    int live = 0, all = 0, holder = -1; Vec3 grip = Vec3.Zero; for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++) { int j = M.Hangs[k]; all++; if (_acting[j] != 1) continue; live++; grip += M.P[j]; if (holder < 0) holder = M.B[j]; }
                    if (holder >= 0) { Pose3 h = S.Components[holder].Offset; Vec3 arm = M.Center[i] - M.Center[holder]; target = new Pose3(h.Position + h.Rotation.Rotate(arm) - arm, h.Rotation); }
                    if (live > 0 && live < all)
                    {
                        // hinge about the line of remaining fasteners; suction opens the free side
                        Vec3 arm = M.Center[i] - grip / live, axis = Vec3.Cross(arm, M.Normal[i]); float lift = Vec3.Dot(w.OwnLocal[i], M.Normal[i]) / (M.Weight[i] * 4f + 200f), free = 1f - live / (float)all, shake = 0.75f + 0.25f * SimNoise.Time1(time * 7.0, Seed + (uint)i * 31u);
                        if (axis.SqrLength > 1e-6f && lift > 0f) { float angle = MathF.Min(0.5f, 0.35f * lift * free) * shake; Quat q = Quat.AxisAngle(axis, angle); target = new Pose3(target.Position + q.Rotate(arm) - arm, q * target.Rotation); }
                    }
                }
                c.Offset = Pose3.Lerp(c.Offset, target, 0.5f);
            }
        }
    }
}
