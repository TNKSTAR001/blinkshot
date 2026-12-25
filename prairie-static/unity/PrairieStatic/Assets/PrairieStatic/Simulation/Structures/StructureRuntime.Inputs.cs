using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class StructureRuntime
    {
        bool _heated; float _flood, _floodInside;

        // ------------------------------------------------------------ blows

        /// <summary>
        /// A missile, a falling limb or a vehicle. The outermost layer still there takes it first; what energy is left after going through reaches
        /// the next layer in. Panels get holed or knocked out, members lose joint strength and break when hit past their capacity.
        /// </summary>
        public void Impact(int part, in Vec3 point, float energy, EntityRef source, int causeEvent)
        {
            if (part < 0 || part >= M.PartCount || !(energy > 0f) || float.IsInfinity(energy)) return; int i = part; while (M.InFront[i] >= 0 && _present[M.InFront[i]]) i = M.InFront[i]; int[] behind = M.Blueprint.Behind; while (i >= 0 && !_present[i]) i = behind[i];
            CauseKind cause = source.Kind == EntityKind.Vehicle ? CauseKind.Collision : CauseKind.DebrisImpact; float left = energy; int chain = causeEvent;
            for (int depth = 0; depth < 4 && i >= 0 && left > 1f; depth++) { if (!_present[i] || M.Ground[i]) break; left = Strike(i, point, left, source, cause, ref chain); i = behind[i]; }
            if (_changed) Settle(_ctx.Time);
        }

        /// <summary>Returns the energy that gets through.</summary>
        float Strike(int i, in Vec3 point, float energy, EntityRef source, CauseKind cause, ref int chain)
        {
            ComponentDef c = _parts[i]; ref ComponentState s = ref S.Components[i]; float holds = MathF.Max(1f, c.BreachEnergy) * (0.8f + 0.4f * SimRandom.Value01(Seed, 40000u + (uint)i)) * MathX.Clamp(S.Placement.Workmanship, 0.5f, 1.5f) * (1f - 0.5f * MathF.Min(1f, s.Damage)), ratio = energy / holds; if (ratio < 0.12f) return 0f;
            bool wasHoled = s.Damage >= 1f; s.Damage = MathF.Min(1f, s.Damage + (ratio >= 1f ? 1f : 0.6f * ratio)); s.Cause = cause; S.AnyDamage = true; S.Version++; bool member = M.Structural[i] && c.Kind != ComponentKind.InteriorWall, glass = c.Kind == ComponentKind.Window;
            int id = _system.Log(new SimEvent { Type = SimEventType.ComponentDamaged, Subject = PartRef(i), Source = source, Cause = cause, CauseId = chain, Position = point, Value0 = s.Damage, Value1 = energy, Note = c.Name }); s.LastEvent = id; chain = id;
            if (member)
            {
                for (int k = M.HangStart[i]; k < M.HangStart[i + 1]; k++) { ref ConnectionState j = ref S.Connections[M.Hangs[k]]; if (!j.Failed) j.Integrity = MathF.Max(0.05f, j.Integrity - 0.5f * MathF.Min(1f, ratio)); }
                Wake(); if (ratio >= 1f) KnockOut(i, id); return 0f;
            }
            if (glass) { if (s.Damage >= 1f) { Shatter(i, id, cause, source); return energy * 0.9f; } return 0f; }
            if (ratio >= (c.Kind == ComponentKind.Door || c.Kind == ComponentKind.GarageDoor || c.Kind == ComponentKind.SlidingDoor ? 1.6f : 4f)) { KnockOut(i, id); return MathF.Max(0f, energy - holds * 2f); }
            if (s.Damage >= 1f && !wasHoled) Breach(i, HoleArea(i), id, cause, source); return ratio >= 1f ? energy - holds : 0f;
        }
        /// <summary>Every joint of a part goes at once because of one blow; support for its neighbours goes with it.</summary>
        void KnockOut(int part, int eventId) { for (int k = M.PartJointStart[part]; k < M.PartJointStart[part + 1]; k++) if (_acting[M.PartJoints[k]] != 0) Sever(M.PartJoints[k], eventId); _lastBreakEvent = eventId; Wake(); }
        void Shatter(int part, int eventId, CauseKind cause, EntityRef source)
        {
            Vacate(part, eventId); Finish(part, ComponentStatus.Destroyed, eventId); S.Components[part].Damage = 1f; S.Components[part].Cause = cause; Breach(part, _parts[part].OpeningArea, eventId, cause, source); Wake();
        }

        // ------------------------------------------------------------ fire

        /// <summary>Fraction of strength left in a part: wood loses section as it chars, steel yields when hot and recovers as it cools.</summary>
        float Softening(int part)
        {
            float heat = S.Components[part].Heat, ch = S.Components[part].Char; if (heat <= 0f && ch <= 0f) return 1f;
            switch (_parts[part].Material)
            {
                case MaterialKind.StructuralSteel: case MaterialKind.CorrugatedSteel: case MaterialKind.Tin: case MaterialKind.Aluminium: case MaterialKind.StandingSeam: return MathF.Max(0.15f, 1f - 1.3f * MathF.Max(0f, heat - 0.35f));
                case MaterialKind.Brick: case MaterialKind.Concrete: case MaterialKind.ReinforcedConcrete: return MathF.Max(0.5f, 1f - 0.3f * heat);
                default: return MathF.Max(0.03f, MathF.Pow(1f - MathF.Min(1f, ch), 1.5f) * (1f - 0.2f * MathF.Min(1f, heat)));
            }
        }
        public void ApplyHeat(int part, float heat, float charAmount, int causeEvent)
        {
            if (part < 0 || part >= M.PartCount || !_present[part] || !(heat >= 0f) || !(charAmount >= 0f)) return; ref ComponentState s = ref S.Components[part]; float before = Softening(part);
            s.Heat = MathF.Min(1f, s.Heat + heat); s.Char = MathF.Min(1f, s.Char + charAmount); s.Wetness = MathF.Max(0f, s.Wetness - heat * 0.5f); if (s.Heat > 0f || s.Char > 0f) _heated = true; float after = Softening(part);
            if (before > 0.7f && after <= 0.7f || before > 0.4f && after <= 0.4f) { SimEvent why = default; if (_ctx.Events != null) _ctx.Events.TryGet(causeEvent, out why); s.LastEvent = _system.Log(new SimEvent { Type = SimEventType.MemberWeakened, Subject = PartRef(part), Source = why.Subject, Cause = CauseKind.Fire, CauseId = causeEvent, Position = S.Pose.TransformPoint(M.Center[part]), Value0 = after, Note = _parts[part].Name }); s.Cause = CauseKind.Fire; S.AnyDamage = true; S.Version++; Wake(); }
            if (s.Char >= 1f && !Masonry(_parts[part].Material)) { int id = s.LastEvent != 0 ? s.LastEvent : causeEvent; _lastBreakEvent = id; Vacate(part, id); Finish(part, ComponentStatus.Burned, id); s.Cause = CauseKind.Fire; s.Damage = 1f; if (_parts[part].Room >= 0) Breach(part, _parts[part].OpeningArea, id, CauseKind.Fire, PartRef(part)); Wake(); }
        }
        static bool Masonry(MaterialKind m) => m == MaterialKind.Brick || m == MaterialKind.Concrete || m == MaterialKind.ReinforcedConcrete || m == MaterialKind.StructuralSteel || m == MaterialKind.CorrugatedSteel || m == MaterialKind.Tin || m == MaterialKind.Aluminium;

        // ------------------------------------------------------------ people

        static bool Opens(ComponentKind k) => k == ComponentKind.Door || k == ComponentKind.Window || k == ComponentKind.GarageDoor || k == ComponentKind.SlidingDoor;
        public bool IsOpen(int part) => _open[part];
        public bool SetOpen(int part, bool open)
        {
            if (part < 0 || part >= M.PartCount || !_present[part] || !Opens(_parts[part].Kind) || _open[part] == open) return false; _open[part] = open; S.Components[part].Offset = open ? OpenPose(part) : Pose3.Identity; S.Version++; _system.PlaceCollider(this, part); return true;
        }
        /// <summary>Where a leaf stands when open, as an offset from its closed place: hinged doors swing in, sectional doors run up under the ceiling, barn doors slide along the wall, sashes lift.</summary>
        Pose3 OpenPose(int part)
        {
            ComponentDef c = _parts[part]; Quat r = c.Local.Rotation; Vec3 h = c.HalfExtents, x = r.Right, z = r.Forward; var style = new ComponentStyle(c.Style);
            switch (c.Kind)
            {
                case ComponentKind.GarageDoor: { Quat q = Quat.AxisAngle(x, MathX.HalfPi); return new Pose3(new Vec3(0f, h.Y + 0.15f, 0f) - z * (h.Y + 0.1f), q); }
                case ComponentKind.SlidingDoor: return new Pose3(x * (style.Get("slide", 1f) * 2f * h.X * 0.97f) + z * 0.02f, Quat.Identity);
                case ComponentKind.Window: return new Pose3(new Vec3(0f, 0f, 0f), Quat.Identity);
                default:
                {
                    if (style.Is("door-glass-slider")) return new Pose3(x * (h.X * 0.9f), Quat.Identity); if (style.Is("door-bulkhead")) { Vec3 edge = r.Up * h.Y; Quat up = Quat.AxisAngle(x, -1.75f); return new Pose3(up.Rotate(edge) * -1f + edge, up); }
                    float hand = style.Get("hinge", -1f); Vec3 pin = x * (hand * h.X) - z * h.Z; Quat q = Quat.AxisAngle(Vec3.Up, hand * 1.65f); return new Pose3(pin - q.Rotate(pin), q);
                }
            }
        }

        public void SetScale(int joint, float scale)
        {
            if (joint < 0 || joint >= M.JointCount || float.IsNaN(scale)) return; scale = MathF.Max(0f, scale); _scale[joint] = scale; ref ConnectionState c = ref S.Connections[joint]; c.CapacityScale = _asBuilt[joint] * scale; if (c.Failed) return;
            if (scale <= 0f && _acting[joint] != 0) { SetActing(joint, 0); Wake(); }
            else if (scale > 0f && _acting[joint] == 0 && _contact[joint] == 0 && _present[M.A[joint]] && (M.B[joint] < 0 || _present[M.B[joint]])) { SetActing(joint, 1); Wake(); }
        }

        // ------------------------------------------------------------ once a second: rain, hail, water, cooling

        void Minute(double time, float dt)
        {
            float rain = MathF.Max(0f, _eave.RainRate), stones = _eave.HailSize; bool hail = _eave.HailRate > 0.5f && stones > 20f, any = false; ComponentState[] parts = S.Components; float x = S.Pose.Position.X, z = S.Pose.Position.Z;
            float depth = _ctx.Ground != null ? MathF.Max(0f, _ctx.Ground.WaterDepth(x, z)) : 0f; _flood = depth; float inside = MathF.Max(0f, depth - M.Blueprint.FloorLevel); _floodInside += (inside - _floodInside) * MathX.Approach(dt, 240f); if (depth > 0.5f && !_awake) Wake();
            if (rain <= 0f && !hail && !_wet && !_heated && depth <= 0f) return; Vec3 wind = S.Pose.InverseTransformDirection(_eave.Wind); float speed = wind.Length;
            for (int i = 0; i < M.PartCount; i++)
            {
                if (!_present[i] || M.Ground[i]) continue; ref ComponentState s = ref parts[i]; ComponentDef c = _parts[i]; if (s.Heat > 0f) { s.Heat = MathF.Max(0f, s.Heat - dt / 180f); any = true; }
                bool under = depth > c.Local.Position.Y - c.HalfExtents.Y + 0.05f && depth > 0.05f; if (rain > 0f || under) { if (under) s.Wetness = 1f; else if (Exposed(i)) s.Wetness = MathF.Min(1f, s.Wetness + rain * dt / (3600f * 4f)); } else if (s.Wetness > 0f) s.Wetness = MathF.Max(0f, s.Wetness - dt / 5400f); any |= s.Wetness > 0f;
                if (hail && Exposed(i)) Pelt(i, stones, _eave.HailRate, wind, speed, dt);
            }
            _wet = any; if (_changed) Settle(time);
        }
        bool _wet;
        bool Exposed(int i)
        {
            if (M.InFront[i] >= 0 && _present[M.InFront[i]]) return false; if (!_parts[i].Sheltered) return true; if (M.InFront[i] >= 0) return true; int r = _parts[i].Room; return r >= 0 && r < RoomAir.MaxRooms && _roomOpen[r] > 0.3f;
        }
        /// <summary>
        /// Hail. Stones fall at about 1.4 sqrt(d mm)... 12-25 m/s and drift with the wind, so roofs always face them and walls only when the wind drives
        /// them in. Damage accumulates once stones exceed what the material shrugs off.
        /// </summary>
        void Pelt(int i, float stones, float rate, Vec3 wind, float speed, float dt)
        {
            ComponentDef c = _parts[i]; if (c.HailResistance <= 0f || stones < 0.85f * c.HailResistance) return; float fall = 3.9f * MathF.Sqrt(stones * 0.1f) * 2f; Vec3 path = new Vec3(wind.X, -fall, wind.Z).Normalized, n = M.Normal[i]; float face = MathF.Max(0f, -Vec3.Dot(path, n)); if (face < 0.1f) return;
            float excess = stones / c.HailResistance - 0.85f, harm = 0.09f * MathF.Pow(excess, 1.6f) * MathF.Min(3f, rate / 15f) * face * dt * (0.5f + SimRandom.Value01(Seed, 60000u + (uint)i)); ref ComponentState s = ref S.Components[i]; float before = s.Damage; if (before >= 1f) return; s.Damage = MathF.Min(1f, before + harm); S.AnyDamage = true;
            bool glass = c.Kind == ComponentKind.Window; if (Step(before) == Step(s.Damage)) return; EntityRef storm = _system.NearestCell(S.Pose.Position); if (s.Cause == CauseKind.None) s.Cause = CauseKind.Hail;
            int id = _system.Log(new SimEvent { Type = SimEventType.ComponentDamaged, Subject = PartRef(i), Source = storm, Cause = CauseKind.Hail, Position = S.Pose.TransformPoint(M.Center[i]), Value0 = s.Damage, Note = c.Name }); s.LastEvent = id; S.Version++; if (glass && s.Damage >= 1f) Shatter(i, id, CauseKind.Hail, storm);
        }
        static int Step(float damage) => damage >= 1f ? 3 : damage >= 0.5f ? 2 : damage >= 0.2f ? 1 : 0;

        /// <summary>Standing water leans on walls until it has seeped in and stands as high inside. Pressure rises with depth, so the push is 1/2 rho g (outside^2 - inside^2) per metre of wall.</summary>
        void FloodLoads()
        {
            float floor = M.Blueprint.FloorLevel; for (int i = 0; i < M.PartCount; i++)
            {
                if (!_present[i] || M.Ground[i] || _parts[i].Kind != ComponentKind.WallFrame && _parts[i].Kind != ComponentKind.Door && _parts[i].Kind != ComponentKind.GarageDoor && _parts[i].Kind != ComponentKind.MetalWallPanel) continue; ComponentDef c = _parts[i]; float bottom = c.Local.Position.Y - c.HalfExtents.Y, top = bottom + 2f * c.HalfExtents.Y; if (_flood <= bottom) continue;
                float outside = MathF.Min(_flood, top) - bottom, inside = MathF.Min(MathF.Max(0f, floor + _floodInside - bottom), outside), push = 0.5f * 1000f * SimConstants.Gravity * (outside * outside - inside * inside) * 2f * c.HalfExtents.X; Vec3 f = M.Normal[i] * -push; _w.OwnLocal[i] += f; _w.OwnFrame[i] += f;
            }
        }
        /// <summary>True when water rather than wind is what loads the walls.</summary>
        bool Flooding => _flood - _floodInside - M.Blueprint.FloorLevel > 0.4f && _peakNode < 25f;
    }
}
