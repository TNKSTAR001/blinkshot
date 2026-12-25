using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class StructureRuntime
    {
        /// <summary>Share of the outside pressure on a clad wall that the cladding itself feels; the rest passes through its gaps to the sheathing.</summary>
        const float CladdingShare = 0.5f;
        /// <summary>Extra suction on a panel whose neighbours have gone, per open edge and in total: wind gets under the exposed edge and peels it. This is how a few lost shingles become a bare slope.</summary>
        const float PeelPerEdge = 0.27f, PeelMost = 0.55f;
        readonly float[] _roomOpen = new float[RoomAir.MaxRooms], _roomShell = new float[RoomAir.MaxRooms], _roomMean = new float[RoomAir.MaxRooms], _roomWeight = new float[RoomAir.MaxRooms], _roomAir = new float[RoomAir.MaxRooms];

        // ------------------------------------------------------------ air at the building

        void SampleAir(double time, float dt)
        {
            IWeather weather = _ctx.Weather; float follow = _settled ? MathX.Approach(dt, GustLag) : 1f, density = 0f, best = -1f; _settled = true; _peakNode = 0f; _vortex = 0; int n = _nodeWorld.Length;
            // gusts finer than the weather resolves, one draw for the whole building: about one swing a second, stronger along the wind than across it
            float along = 1.3f * SimNoise.Time1(time * 0.9, Seed ^ 0x6E57u), across = 0.7f * SimNoise.Time1(time * 0.7 + 13.7, Seed ^ 0x2C9Bu);
            for (int i = 0; i < n; i++)
            {
                AtmosphereSample a = weather.SampleAtmosphere(_nodeWorld[i], _nodeHeight[i], time); Vec3 v = a.Wind; if (!v.IsFinite) v = Vec3.Zero; float flat = MathF.Sqrt(v.X * v.X + v.Z * v.Z);
                if (a.Turbulence > 0f && flat > 0.1f) { float g = MathF.Min(a.Turbulence, flat * 0.35f) / flat; v += new Vec3(v.X, 0f, v.Z) * (g * along) + new Vec3(-v.Z, 0f, v.X) * (g * across); }
                Vec3 local = S.Pose.InverseTransformDirection(v) * _shelter; _nodeWind[i] += (local - _nodeWind[i]) * follow; float drop = float.IsNaN(a.PressureDeficit) ? 0f : a.PressureDeficit; _nodeDrop[i] += (drop - _nodeDrop[i]) * follow; density += a.Density > 0.2f ? a.Density : SimConstants.RhoSurface;
                float speed = _nodeWind[i].Length; if (speed > _peakNode) _peakNode = speed; if (a.Wind.SqrLength > best) { best = a.Wind.SqrLength; _vortex = DominantOf(a); }
            }
            _density = density / n;
        }
        Vec3 WindAt(int part, out float drop)
        {
            int o = part * StructureModel.NodesPerPart; int[] idx = M.NodeIndex; float[] wt = M.NodeWeight; float x = 0f, y = 0f, z = 0f; drop = 0f;
            for (int k = o; k < o + StructureModel.NodesPerPart; k++) { float w = wt[k]; if (w == 0f) continue; int i = idx[k]; Vec3 v = _nodeWind[i]; x += v.X * w; y += v.Y * w; z += v.Z * w; drop += _nodeDrop[i] * w; }
            return new Vec3(x, y, z);
        }

        // ------------------------------------------------------------ wind and room pressure on every part

        double _now;
        void Loads(float dt)
        {
            StructureWorkspace w = _w; int n = M.PartCount; AeroPatch[] aero = M.Blueprint.Aero; int[] behindOf = M.Blueprint.Behind, farRoom = M.Blueprint.FrontRoom; RoomState[] rooms = S.Rooms; int roomCount = Math.Min(rooms.Length, RoomAir.MaxRooms);
            Vec3 mean = Vec3.Zero; for (int i = 0; i < _nodeWind.Length; i++) mean += _nodeWind[i]; Vec2 flow = mean.XZ.Normalized; if (flow.SqrLength < 0.5f) flow = new Vec2(0f, -1f);
            float reach = MathF.Abs(flow.X) * M.ShellHalf.X + MathF.Abs(flow.Y) * M.ShellHalf.Z, wide = MathF.Abs(flow.Y) * M.ShellHalf.X + MathF.Abs(flow.X) * M.ShellHalf.Z, aspect = reach / MathF.Max(0.5f, wide), h = M.RoofHeight;

            for (int r = 0; r < roomCount; r++) { _roomOpen[r] = _roomShell[r] = _roomMean[r] = _roomWeight[r] = 0f; }
            foreach (int b in M.Boundary) { ComponentDef c = _parts[b]; if (farRoom[b] >= 0 || c.Room >= roomCount) continue; float open = _present[b] ? HoleArea(b) : c.OpeningArea; _roomOpen[c.Room] += open; _roomShell[c.Room] += MathF.Max(c.ExposedArea, c.OpeningArea); }
            for (int r = 0; r < roomCount; r++) _roomOpen[r] = MathX.Saturate(_roomOpen[r] / MathF.Max(1f, _roomShell[r] * 0.45f));

            for (int i = 0; i < n; i++)
            {
                w.PassLocal[i] = w.PassFrame[i] = w.TurnLocal[i] = w.TurnFrame[i] = Vec3.Zero; ComponentDef c = _parts[i]; if (M.Ground[i] || (!_present[i] && c.Room < 0)) continue;
                AeroKind kind = aero[i].Kind; if (kind == AeroKind.None) { w.Speed[i] = 0f; w.OutsideFrame[i] = w.OutsideLocal[i] = 0f; continue; }
                Vec3 v = WindAt(i, out float drop); float speed = v.Length, q = 0.5f * _density * speed * speed; w.Wind[i] = v; w.Speed[i] = speed; Vec3 dir = speed > 0.1f ? v / speed : Vec3.Zero; float frame = 0f, local = 0f;
                if (kind == AeroKind.Wall || kind == AeroKind.Roof)
                {
                    Vec2 t = dir.XZ.Normalized; float cosine = -Vec3.Dot(dir, M.Normal[i]), behind = MathF.Max(0f, (Vec2.Dot(M.Center[i].XZ, t) + reach) / h); WindPressure.Panel(aero[i], t, cosine, behind, aspect, c.ExposedArea, out frame, out local);
                    // over a wide hole in the roof the flow no longer hugs the surface
                    if (!_present[i] && kind == AeroKind.Roof) frame = MathX.Lerp(frame, -0.35f, MathX.Saturate(_roomOpen[c.Room] * 2f));
                }
                else if (kind == AeroKind.Canopy && c.Zone == CpZone.Overhang) frame = local = WindPressure.OnFace(-Vec2.Dot(dir.XZ.Normalized, aero[i].OverhangDir));
                w.OutsideFrame[i] = q * frame - drop; w.OutsideLocal[i] = q * local - drop;
            }

            RoomAir air = w.Air; air.Begin(); float still = 0f; for (int i = 0; i < _nodeDrop.Length; i++) still += _nodeDrop[i]; still = -still / _nodeDrop.Length;
            foreach (int b in M.Boundary)
            {
                ComponentDef c = _parts[b]; int far = farRoom[b]; float outside = w.OutsideFrame[b], area = _present[b] ? c.LeakArea + HoleArea(b) : MathF.Max(c.OpeningArea, c.LeakArea);
                // a partition whose far side has been torn open is an outside wall now
                float bareFar = Bare(far, roomCount), bareOwn = far >= 0 ? Bare(c.Room, roomCount) : 0f; if (bareFar > 0.5f || bareOwn > 0.5f) { if (bareFar <= 0.5f) air.Add(far, -1, area, Facing(b, -1f, w)); else if (bareOwn <= 0.5f) air.Add(c.Room, -1, area, Facing(b, 1f, w)); continue; }
                air.Add(c.Room, far, area, outside);
                if (far < 0 && c.Room < roomCount) { float weight = MathF.Max(0.1f, c.ExposedArea); _roomMean[c.Room] += outside * weight; _roomWeight[c.Room] += weight; }
            }
            RoomDef[] defs = S.Archetype.Rooms; for (int r = 0; r < roomCount; r++) air.Add(r, -1, defs[r].LeakArea, _roomWeight[r] > 0f ? _roomMean[r] / _roomWeight[r] : still);
            air.Solve(defs, rooms, _density, dt);
            // wind tumbling through a torn-open room pushes and pulls on the walls that are left, even those it runs along
            float eaveQ = 0.5f * _density * _peakNode * _peakNode; for (int r = 0; r < roomCount; r++) { float bare = Bare(r, roomCount); _roomAir[r] = rooms[r].Pressure + (bare > 0f ? bare * 0.45f * eaveQ * SimNoise.Time1(_now * 1.3, Seed ^ (0xB0F5u + (uint)r)) : 0f); }

            for (int i = 0; i < n; i++)
            {
                if (!_present[i] || M.Ground[i]) continue; ComponentDef c = _parts[i]; Vec3 weight = new Vec3(0f, -M.Weight[i], 0f), normal = M.Normal[i], local = Vec3.Zero, frame = Vec3.Zero; float area = c.ExposedArea; AeroPatch p = aero[i];
                if (p.Kind != AeroKind.None)
                {
                    WindAt(i, out float drop); float speed = w.Speed[i], q = 0.5f * _density * speed * speed; Vec3 dir = speed > 0.1f ? w.Wind[i] / speed : Vec3.Zero;
                    switch (p.Kind)
                    {
                        case AeroKind.Wall: case AeroKind.Roof:
                        {
                            float el = w.OutsideLocal[i] + drop, ef = w.OutsideFrame[i] + drop, share = p.Kind == AeroKind.Roof ? 1f : CladdingShare; bool covered = M.InFront[i] >= 0 && _present[M.InFront[i]];
                            if (c.Room >= 0)
                            {
                                float inside = _roomAir[c.Room] + drop; if (p.Overhang > 0f) inside = MathX.Lerp(inside, q * WindPressure.OnFace(-Vec2.Dot(dir.XZ.Normalized, p.OverhangDir)), p.Overhang);
                                float taken = covered ? 1f - share : 1f; local = normal * ((inside - taken * el) * area); frame = normal * ((inside - taken * ef) * area); if (!covered && _loose[i] > 0f) local += normal * (_loose[i] * q * area);
                            }
                            else if (!covered) { float felt = behindOf[i] >= 0 ? share : 1f; local = normal * ((_loose[i] * q - felt * el) * area); frame = normal * (-felt * ef * area); }
                            break;
                        }
                        case AeroKind.Canopy:
                            if (c.Zone == CpZone.Overhang) { float inside = c.Room >= 0 ? _roomAir[c.Room] + drop : 0f; local = normal * ((inside - w.OutsideLocal[i] - drop) * area); }
                            else { float into = -Vec2.Dot(dir.XZ.Normalized, p.OverhangDir); local = frame = normal * (q * p.Coefficient * (into > 0f ? MathX.Lerp(0.55f, 1f, into) : MathX.Lerp(0.55f, 0.35f, -into)) * area); }
                            break;
                        case AeroKind.Drag:
                        {
                            float bare = c.Sheltered ? Exposure(i) : 1f, across = p.MemberAxis.SqrLength > 0.5f ? 1f - MathX.Sq(Vec3.Dot(dir, p.MemberAxis)) : 1f; local = frame = dir * (q * p.Coefficient * area * across * bare); break;
                        }
                        case AeroKind.Interior:
                        {
                            int far = farRoom[i]; float bareOwn = Bare(c.Room, roomCount), bareFar = far == c.Room ? bareOwn : Bare(far, roomCount); if (c.Kind == ComponentKind.Furnishing) { local = frame = dir * (q * p.Coefficient * bareOwn * area); break; }
                            // each face feels the air of its room, or the wind once that room is torn open
                            float own = c.Room >= 0 ? _roomAir[c.Room] : -drop, other = far >= 0 ? _roomAir[far] : -drop; if (bareOwn > 0f) own = MathX.Lerp(own, Facing(i, -1f, w), bareOwn); if (bareFar > 0f) other = MathX.Lerp(other, Facing(i, 1f, w), bareFar); local = frame = normal * ((own - other) * area); break;
                        }
                    }
                }
                w.OwnLocal[i] = local + weight; w.OwnFrame[i] = frame + weight; S.Components[i].LocalWind = w.Speed[i]; S.Components[i].LastForce = S.Pose.TransformDirection(frame);
            }
            if (_flood > 0.3f) FloodLoads();
        }

        /// <summary>0 while a room is a room, 1 once so much of its shell has gone that the wind blows through it.</summary>
        float Bare(int room, int roomCount) => room >= 0 && room < roomCount ? MathX.SmoothStep(0.4f, 1f, _roomOpen[room]) : 0f;
        /// <summary>Pressure (relative to undisturbed air) on the face of an inner wall that the wind can reach. Side +1 is the face its normal points out of.</summary>
        float Facing(int part, float side, StructureWorkspace w)
        {
            Vec3 v = WindAt(part, out float drop); float s = v.Length; if (s < 0.1f) return -drop; return 0.5f * _density * s * s * WindPressure.OnFace(-side * Vec3.Dot(v, M.Normal[part]) / s) - drop;
        }

        /// <summary>How bare a truss, purlin or girt has become: share of the panels it carried that are gone.</summary>
        float Exposure(int part)
        {
            int all = M.CarriedLeaves[part]; if (all == 0) { int r = _parts[part].Room; return r >= 0 && r < RoomAir.MaxRooms ? _roomOpen[r] : 0.3f; }
            int live = 0; for (int k = M.PartJointStart[part]; k < M.PartJointStart[part + 1]; k++) { int j = M.PartJoints[k]; if (M.B[j] == part && !M.Structural[M.A[j]] && _acting[j] != 0) live++; }
            return 1f - live / (float)all;
        }

        // ------------------------------------------------------------ statics

        /// <summary>Passes loads from cladding inward, shares them through the frame and leaves the force and moment on every acting joint in the workspace.</summary>
        void Statics(StructureWorkspace w)
        {
            int[] order = M.LeafOrder; for (int k = 0; k < order.Length; k++) if (_present[order[k]]) LeafJoints(order[k], w);
            FrameSolver solver = M.Solver; double[] x = w.Frame.Rhs; w.Frame.Fit(solver.Size); x = w.Frame.Rhs;
            for (int s = 0; s < solver.Size; s++)
            {
                int i = solver.PartAt[s], o = s * 6; if (!_present[i]) { for (int k = 0; k < 6; k++) x[o + k] = 0.0; continue; }
                Vec3 f = w.OwnFrame[i] + w.PassFrame[i], t = w.TurnFrame[i]; x[o] = f.X; x[o + 1] = f.Y; x[o + 2] = f.Z; x[o + 3] = t.X; x[o + 4] = t.Y; x[o + 5] = t.Z;
            }
            solver.Solve(_factor, x);
            for (int s = 0; s < solver.Size; s++) { int i = solver.PartAt[s], o = s * 6; w.Move[i] = new Vec3((float)x[o], (float)x[o + 1], (float)x[o + 2]); w.Turn[i] = new Vec3((float)x[o + 3], (float)x[o + 4], (float)x[o + 5]); }
            for (int j = 0; j < M.JointCount; j++)
            {
                int a = M.A[j], b = M.B[j]; if (_acting[j] == 0 && _contact[j] != 2 || !M.Structural[a]) continue; Vec3 move = w.Move[a] + Vec3.Cross(w.Turn[a], M.P[j] - M.Center[a]), turn = w.Turn[a];
                if (b >= 0 && !M.Ground[b]) { move -= w.Move[b] + Vec3.Cross(w.Turn[b], M.P[j] - M.Center[b]); turn -= w.Turn[b]; }
                Springs(j, _acting[j] != 1, move, turn, out w.Force[j], out w.Moment[j]);
            }
        }
        void Springs(int j, bool resting, Vec3 move, Vec3 turn, out Vec3 force, out Vec3 moment)
        {
            Vec3 n = M.Axis[j], u = M.Along[j], v = M.Weak[j]; float shear = resting ? 0.4f : 1f, bend = resting ? 0.5f : 1f;
            force = n * (M.Kn[j] * Vec3.Dot(move, n)) + u * (M.Ks[j] * shear * Vec3.Dot(move, u)) + v * (M.Kw[j] * shear * Vec3.Dot(move, v)); moment = n * (M.Kt[j] * shear * Vec3.Dot(turn, n)) + u * (M.Kb[j] * bend * Vec3.Dot(turn, u)) + v * (M.Kb[j] * bend * Vec3.Dot(turn, v));
        }

        /// <summary>A part that only hangs on others: one joint takes everything; several share it by stiffness and position, like a nail group.</summary>
        void LeafJoints(int i, StructureWorkspace w)
        {
            int live = 0, only = -1; for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++) if (_acting[M.Hangs[k]] == 1) { live++; only = M.Hangs[k]; }
            if (live == 0) return; Vec3 fl = w.OwnLocal[i] + w.PassLocal[i], tl = w.TurnLocal[i], ff = w.OwnFrame[i] + w.PassFrame[i], tf = w.TurnFrame[i];
            if (live == 1) { Vec3 r = M.Center[i] - M.P[only]; Hand(only, fl, tl + Vec3.Cross(r, fl), ff, tf + Vec3.Cross(r, ff), w); return; }
            double[] inv = _leafInverse[i] ?? M.LeafInverse(i); Vec3 ul = Times(inv, 0, fl, tl), al = Times(inv, 18, fl, tl), uf = Times(inv, 0, ff, tf), af = Times(inv, 18, ff, tf);
            for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++)
            {
                int j = M.Hangs[k]; if (_acting[j] != 1) continue; Vec3 r = M.P[j] - M.Center[i]; Springs(j, false, ul + Vec3.Cross(al, r), al, out Vec3 f1, out Vec3 m1); Springs(j, false, uf + Vec3.Cross(af, r), af, out Vec3 f2, out Vec3 m2); Hand(j, f1, m1, f2, m2, w);
            }
        }
        static Vec3 Times(double[] m, int o, Vec3 f, Vec3 t) => new Vec3((float)(m[o] * f.X + m[o + 1] * f.Y + m[o + 2] * f.Z + m[o + 3] * t.X + m[o + 4] * t.Y + m[o + 5] * t.Z), (float)(m[o + 6] * f.X + m[o + 7] * f.Y + m[o + 8] * f.Z + m[o + 9] * t.X + m[o + 10] * t.Y + m[o + 11] * t.Z), (float)(m[o + 12] * f.X + m[o + 13] * f.Y + m[o + 14] * f.Z + m[o + 15] * t.X + m[o + 16] * t.Y + m[o + 17] * t.Z));
        void Hand(int j, Vec3 forceLocal, Vec3 momentLocal, Vec3 forceFrame, Vec3 momentFrame, StructureWorkspace w)
        {
            w.Force[j] = forceLocal; w.Moment[j] = momentLocal; int b = M.B[j]; if (b < 0) return; Vec3 r = M.P[j] - M.Center[b];
            w.PassLocal[b] += forceLocal; w.TurnLocal[b] += momentLocal + Vec3.Cross(r, forceLocal); w.PassFrame[b] += forceFrame; w.TurnFrame[b] += momentFrame + Vec3.Cross(r, forceFrame);
        }

        /// <summary>Demand over capacity for one joint under a force and moment. Positive pull is A coming away from B.</summary>
        float DemandOn(int j, Vec3 f, Vec3 m, float strength, out float pull)
        {
            Vec3 n = M.Axis[j]; pull = Vec3.Dot(f, n); float s1 = Vec3.Dot(f, M.Along[j]), s2 = Vec3.Dot(f, M.Weak[j]), twist = MathF.Abs(Vec3.Dot(m, n)), bend = MathF.Sqrt(MathF.Max(0f, m.SqrLength - twist * twist)), rg = M.Radius[j]; strength = MathF.Max(1e-4f, strength);
            float tc = M.Tension[j] * strength, sc = M.Shear[j] * strength, wc = M.WeakShear[j] * strength, t = MathF.Max(0f, pull + bend / rg) / tc, c = MathF.Max(0f, bend / rg - pull) / (M.Bearing[j] * tc), s = MathF.Sqrt(MathX.Sq(s1 / sc) + MathX.Sq(s2 / wc)) + twist / (rg * sc), axial = MathF.Max(t, c);
            return MathF.Sqrt(axial * axial + s * s);
        }
        /// <summary>Something that only rests on its support: friction holds it sideways, its width holds it upright, nothing holds it down.</summary>
        float RestingDemand(int j, Vec3 f, Vec3 m, out float pull)
        {
            const float friction = 0.55f; Vec3 n = M.Axis[j]; pull = Vec3.Dot(f, n); float press = MathF.Max(1f, -pull), side = (f - n * pull).Length, bend = (m - n * Vec3.Dot(m, n)).Length; return MathF.Max(side / (friction * press), bend / ((M.Radius[j] + 0.05f) * press));
        }
        /// <summary>Capacity relative to the median right now: how it was built, what gusts have already cost it, and heat in the parts it joins.</summary>
        float Strength(int j)
        {
            float s = S.Connections[j].CapacityScale * S.Connections[j].Integrity; if (!_heated) return s; int b = M.B[j]; return s * Softening(M.A[j]) * (b >= 0 ? Softening(b) : 1f);
        }
    }
}
