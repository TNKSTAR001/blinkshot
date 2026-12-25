using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class StructureRuntime
    {
        /// <summary>Writes what the scenario, district and seed cannot rebuild. Strengths, geometry, stiffness and colliders are derived again on load.</summary>
        public void Save(SaveNode n)
        {
            n.Set("id", S.Id).Set("ver", S.Version).Set("dmg", S.AnyDamage).Set("pow", S.Powered).Set("pg", S.PeakGust).Set("pgv", S.PeakGustVortex).Set("pgt", S.PeakGustTime);
            n.Set("next", (double)_next).Set("last", (double)_last).Set("awake", _awake).Set("chg", _changed).Set("quiet", _quietSince).Set("brk", _lastBreak).Set("brkE", _lastBreakEvent).Set("settled", _settled).Set("rho", _density).Set("g3", _gust3).Set("shel", _shelter).Set("pk", _peakNode).Set("vx", _vortex).Set("min", _minute);
            n.Set("redis", _redistributed).Set("push", _lastPush).Set("hot", _heated).Set("wet", _wet).Set("fl", _flood).Set("fli", _floodInside).Set("pile", _pile);
            var wind = new float[_nodeWind.Length * 4]; for (int i = 0; i < _nodeWind.Length; i++) { wind[i * 4] = _nodeWind[i].X; wind[i * 4 + 1] = _nodeWind[i].Y; wind[i * 4 + 2] = _nodeWind[i].Z; wind[i * 4 + 3] = _nodeDrop[i]; } PackedFloats.Set(n, "wind", wind, 4);
            int rooms = M.RoomCount; var room = new float[rooms * 14]; for (int r = 0; r < rooms; r++) { RoomState s = S.Rooms[r]; int o = r * 14; room[o] = s.Pressure; room[o + 1] = s.OpeningWindward; room[o + 2] = s.OpeningLeeward; room[o + 3] = s.Smoke; room[o + 4] = s.Temperature; room[o + 5] = s.Breached ? 1f : 0f; room[o + 6] = _breachPart[r]; room[o + 7] = _breachPressure[r]; room[o + 8] = _roomOpen[r]; Split(_breachEvent[r], out room[o + 9], out room[o + 10]); Split(_jumpEvent[r], out room[o + 11], out room[o + 12]); room[o + 13] = (float)(_breachTime[r] < 0 ? -1 : 0); }
            PackedFloats.Set(n, "room", room, 14); var times = n.Array_("roomT"); for (int r = 0; r < rooms; r++) times.Add(_breachTime[r]);
            int parts = M.PartCount; var c = new float[parts * PartFloats]; var flags = new byte[parts * 3]; bool falling = _falling > 0; var fall = falling ? new float[parts * 18] : null; SaveNode starts = falling ? n.Array_("fallT") : null;
            for (int i = 0; i < parts; i++)
            {
                ComponentState s = S.Components[i]; flags[i * 3] = (byte)s.Status; flags[i * 3 + 1] = (byte)s.Cause; flags[i * 3 + 2] = (byte)((_present[i] ? 1 : 0) | (_open[i] ? 2 : 0)); int k = i * PartFloats; c[k++] = s.Damage; Put(c, ref k, s.Offset); c[k++] = s.Demand; c[k++] = s.LocalWind; c[k++] = s.LastForce.X; c[k++] = s.LastForce.Y; c[k++] = s.LastForce.Z; c[k++] = s.Heat; c[k++] = s.Char; c[k++] = s.Wetness; Split(s.DebrisId, out c[k], out c[k + 1]); k += 2; Split(s.LastEvent, out c[k], out c[k + 1]);
                if (!falling) continue; k = i * 18; Put(fall, ref k, _fallFrom[i]); Put(fall, ref k, _fallTo[i]); fall[k++] = _fallPivot[i].X; fall[k++] = _fallPivot[i].Y; fall[k++] = _fallPivot[i].Z; fall[k] = _fallTime[i]; starts.Add(_fallStart[i]);
            }
            PackedFloats.Set(n, "part", c, PartFloats); n.SetBytes("partF", flags); if (falling) PackedFloats.Set(n, "fall", fall, 18);
            int joints = M.JointCount; var j4 = new float[joints * JointFloats]; var jf = new byte[joints * 3]; for (int j = 0; j < joints; j++) { ConnectionState s = S.Connections[j]; int k = j * JointFloats; j4[k] = s.Integrity; j4[k + 1] = s.Demand; j4[k + 2] = s.PeakDemand; j4[k + 3] = _shifted[j]; j4[k + 4] = _scale[j]; Split(s.FailEvent, out j4[k + 5], out j4[k + 6]); jf[j * 3] = (byte)(s.Failed ? 1 : 0); jf[j * 3 + 1] = _contact[j]; jf[j * 3 + 2] = _acting[j]; }
            PackedFloats.Set(n, "joint", j4, JointFloats); n.SetBytes("jointF", jf);
        }
        const int PartFloats = 20, JointFloats = 7;
        // event and debris ids go through float arrays in two halves so they survive exactly at any size
        static void Split(int v, out float lo, out float hi) { lo = v & 0xFFFF; hi = v >> 16; }
        static int Join(float lo, float hi) => ((int)hi << 16) | (int)lo;
        static void Put(float[] a, ref int k, Pose3 p) { a[k++] = p.Position.X; a[k++] = p.Position.Y; a[k++] = p.Position.Z; a[k++] = p.Rotation.X; a[k++] = p.Rotation.Y; a[k++] = p.Rotation.Z; a[k++] = p.Rotation.W; }
        static Pose3 Take(float[] a, ref int k) { var p = new Vec3(a[k], a[k + 1], a[k + 2]); var q = new Quat(a[k + 3], a[k + 4], a[k + 5], a[k + 6]); k += 7; return new Pose3(p, q); }

        public void Load(SaveNode n)
        {
            S.Version = n.GetInt("ver"); S.AnyDamage = n.GetBool("dmg"); S.Powered = n.GetBool("pow", true); S.PeakGust = n.GetFloat("pg"); S.PeakGustVortex = n.GetInt("pgv"); S.PeakGustTime = n.GetDouble("pgt");
            _next = (long)n.GetDouble("next"); _last = (long)n.GetDouble("last", -1); _awake = n.GetBool("awake"); _changed = n.GetBool("chg"); _quietSince = n.GetDouble("quiet"); _lastBreak = n.GetDouble("brk", -1e9); _lastBreakEvent = n.GetInt("brkE"); _settled = n.GetBool("settled"); _density = n.GetFloat("rho", SimConstants.RhoSurface); _gust3 = n.GetFloat("g3"); _shelter = n.GetFloat("shel", 1f); _peakNode = n.GetFloat("pk"); _vortex = n.GetInt("vx"); _minute = n.GetFloat("min");
            _redistributed = n.GetBool("redis"); _lastPush = n.GetFloat("push", 1f); _heated = n.GetBool("hot"); _wet = n.GetBool("wet"); _flood = n.GetFloat("fl"); _floodInside = n.GetFloat("fli"); _pile = n.GetInt("pile");
            float[] wind = PackedFloats.Get(n, "wind", _nodeWind.Length, 4); if (wind != null) for (int i = 0; i < _nodeWind.Length; i++) { _nodeWind[i] = new Vec3(wind[i * 4], wind[i * 4 + 1], wind[i * 4 + 2]); _nodeDrop[i] = wind[i * 4 + 3]; }
            float[] room = PackedFloats.Get(n, "room", M.RoomCount, 14); SaveNode times = n["roomT"]; if (room != null && times.Count == M.RoomCount) for (int r = 0; r < M.RoomCount; r++)
            {
                int o = r * 14; S.Rooms[r] = new RoomState { Pressure = room[o], OpeningWindward = room[o + 1], OpeningLeeward = room[o + 2], Smoke = room[o + 3], Temperature = room[o + 4], Breached = room[o + 5] > 0.5f }; _breachPart[r] = (int)room[o + 6]; _breachPressure[r] = room[o + 7]; _roomOpen[r] = room[o + 8]; _breachEvent[r] = Join(room[o + 9], room[o + 10]); _jumpEvent[r] = Join(room[o + 11], room[o + 12]); _breachTime[r] = times[r].AsDouble;
            }
            int parts = M.PartCount; float[] c = PackedFloats.Get(n, "part", parts, PartFloats), fall = PackedFloats.Get(n, "fall", parts, 18); byte[] flags = n.GetBytes("partF"); SaveNode starts = n["fallT"]; _falling = 0; S.RemainingComponents = 0; if (c == null || flags == null || flags.Length != parts * 3) throw new FormatException("Saved building " + S.Id + " does not match archetype " + S.Archetype.Id);
            for (int i = 0; i < parts; i++)
            {
                ref ComponentState s = ref S.Components[i]; s.Status = (ComponentStatus)flags[i * 3]; s.Cause = (CauseKind)flags[i * 3 + 1]; _present[i] = (flags[i * 3 + 2] & 1) != 0; _open[i] = (flags[i * 3 + 2] & 2) != 0; if (_present[i]) S.RemainingComponents++; int k = i * PartFloats; s.Damage = c[k++]; s.Offset = Take(c, ref k); s.Demand = c[k++]; s.LocalWind = c[k++]; s.LastForce = new Vec3(c[k], c[k + 1], c[k + 2]); k += 3; s.Heat = c[k++]; s.Char = c[k++]; s.Wetness = c[k++]; s.DebrisId = Join(c[k], c[k + 1]); k += 2; s.LastEvent = Join(c[k], c[k + 1]);
                _fallTime[i] = 0f; if (fall == null || starts.Count != parts) continue; k = i * 18; _fallFrom[i] = Take(fall, ref k); _fallTo[i] = Take(fall, ref k); _fallPivot[i] = new Vec3(fall[k], fall[k + 1], fall[k + 2]); _fallTime[i] = fall[k + 3]; _fallStart[i] = starts[i].AsDouble; if (_fallTime[i] > 0f) _falling++;
            }
            int joints = M.JointCount; float[] j4 = PackedFloats.Get(n, "joint", joints, JointFloats); byte[] jf = n.GetBytes("jointF"); if (j4 == null || jf == null || jf.Length != joints * 3) throw new FormatException("Saved joints of building " + S.Id + " do not match archetype " + S.Archetype.Id); bool pristine = true;
            for (int j = 0; j < joints; j++)
            {
                int k = j * JointFloats; ref ConnectionState s = ref S.Connections[j]; s.Integrity = j4[k]; s.Demand = j4[k + 1]; s.PeakDemand = j4[k + 2]; _shifted[j] = j4[k + 3]; _scale[j] = j4[k + 4]; s.CapacityScale = _asBuilt[j] * _scale[j]; s.FailEvent = Join(j4[k + 5], j4[k + 6]); s.Failed = jf[j * 3] != 0; _contact[j] = jf[j * 3 + 1]; _acting[j] = jf[j * 3 + 2]; pristine &= _acting[j] == 1;
            }
            for (int i = 0; i < parts; i++) { _loose[i] = 0f; for (int k = M.BesideStart[i]; k < M.BesideStart[i + 1]; k++) if (!_present[M.Beside[k]]) _loose[i] = MathF.Min(PeelMost, _loose[i] + PeelPerEdge); }
            // rebuild what depends on which joints still act; the arithmetic is the same as after a live change, so results match to the last bit
            for (int i = 0; i < parts; i++) { _leafInverse[i] = null; if (M.Structural[i] || !_present[i]) continue; bool whole = true; for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++) whole &= _acting[M.Hangs[k]] == 1; if (!whole && LiveHangers(i) > 1) _leafInverse[i] = M.ComputeLeafInverse(i, _acting); }
            if (pristine) { _factor = M.Pristine; _factorDirty = false; } else { _factor = M.Solver.NewFactor(); _factorDirty = true; }
        }
    }
}
