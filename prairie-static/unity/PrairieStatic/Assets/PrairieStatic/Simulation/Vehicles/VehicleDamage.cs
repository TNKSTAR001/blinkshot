using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// What hits, hail, heat and water do to each part, what follows from it later, and what it costs. A hit spreads over the parts near it by its energy:
    /// a gravel stone chips one pane, a 200 kJ crash reaches the engine. Every step is an event whose cause is the hit, so a review can walk back from a
    /// dead engine to the radiator, the board, the roof it came from and the vortex.
    /// </summary>
    internal sealed partial class VehicleDamage
    {
        const int N = (int)VehiclePart.Count;
        /// <summary>For each part: the event that explains the worst of its damage, that worst step, and the damage last reported.</summary>
        readonly int[] _event = new int[N]; readonly float[] _worst = new float[N], _told = new float[N];
        /// <summary>Per wheel: share of the tyre pressure lost each second.</summary>
        readonly float[] _leak = new float[4];
        PartBox[] _boxes; readonly float[] _weight = new float[64];
        double _hitAt = -100, _causeUntil = -100; float _hitEnergy; int _hitEvent;

        static bool Lasting(SimContext ctx) => ctx?.Scenario?.Options == null || ctx.Scenario.Options.VehicleDamage;
        static EntityRef Me(Rig r, VehiclePart part) => new EntityRef(EntityKind.Vehicle, r.S.Id, (int)part);
        /// <summary>The event behind a part's damage, 0 when it is sound.</summary>
        public int EventOf(VehiclePart part) => _event[(int)part];

        /// <summary>A hit on the bodywork. The impulse has already been applied. Energy in J, sharpness 0 blunt .. 1 a pole or a board edge.</summary>
        public void Hit(Rig r, SimContext ctx, in Vec3 at, in Vec3 impulse, float energy, float sharpness, EntityRef source, CauseKind cause, int causeEvent)
        {
            if (!(energy > 0f) || ctx == null) return; sharpness = MathX.Saturate(sharpness); Vec3 p = r.ToLocal(at); if (_boxes == null) _boxes = VehicleDefs.PartBoxes(r.Def);
            if (cause == CauseKind.LightningStrike) { if (Lasting(ctx)) Struck(r, ctx, at, energy, source, causeEvent); return; }
            // Nearest part first; interior parts count as further away by the bodywork that covers them, less so for something pointed.
            int first = -1; float near = float.MaxValue, thin = 1f - 0.75f * sharpness;
            for (int i = 0; i < _boxes.Length; i++) { if (Absent(r.S, _boxes[i].Part)) { _weight[i] = -1f; continue; } float d = _boxes[i].Distance(p) + _boxes[i].Cover * thin; _weight[i] = d; if (d < near) { near = d; first = i; } }
            if (first < 0) return; int why = causeEvent != 0 ? causeEvent : r.CauseEvent;
            if (cause == CauseKind.Collision) why = Collided(r, ctx, _boxes[first].Part, at, impulse, energy, source, why); if (!Lasting(ctx)) return;
            float reach = (0.09f + 0.036f * MathF.Cbrt(energy)) * (1f - 0.55f * sharpness) + 0.03f, sum = 0f; for (int i = 0; i < _boxes.Length; i++) if (_weight[i] >= 0f) { float w = MathX.Saturate(1f - (_weight[i] - near) / reach); _weight[i] = w * w; sum += w * w; }
            for (int i = 0; i < _boxes.Length; i++)
            {
                if (_weight[i] <= 0f) continue; VehiclePart part = _boxes[i].Part; float share = energy * _weight[i] / sum; if (part >= VehiclePart.WheelFL && part <= VehiclePart.WheelRR && _weight[i] > 0.35f) Tyre(r, ctx, part - VehiclePart.WheelFL, share, sharpness, at, cause, source, why);
                Dent(r, ctx, part, share, sharpness, at, cause, source, why, p.X);
            }
        }

        /// <summary>One crash is many contacts over several ticks. It is reported once, and again only if it gets much worse.</summary>
        int Collided(Rig r, SimContext ctx, VehiclePart part, in Vec3 at, in Vec3 impulse, float energy, EntityRef source, int why)
        {
            bool same = ctx.Time - _hitAt < 0.3; if (energy < 400f || (same && energy < 3f * _hitEnergy)) { if (same) { _hitAt = ctx.Time; return _hitEvent != 0 ? _hitEvent : why; } return why; }
            _hitAt = ctx.Time; _hitEnergy = energy; if (ctx.Events == null) return why;
            _hitEvent = ctx.Events.Add(new SimEvent { Type = SimEventType.VehicleCollision, Cause = CauseKind.Collision, Subject = Me(r, part), Source = source, CauseId = why, Position = at, Value0 = energy, Value1 = 2f * energy / MathF.Max(1f, impulse.Length) });
            Explain(r, ctx, _hitEvent, 4f); return _hitEvent;
        }
        /// <summary>For the next seconds, whatever this vehicle does (roll, leave the road) is a consequence of this event.</summary>
        public void Explain(Rig r, SimContext ctx, int eventId, float seconds) { if (eventId == 0) return; r.CauseEvent = eventId; _causeUntil = ctx.Time + seconds; }

        /// <summary>Energy on one part becomes damage. Side is the local X of the hit, for what gets bent which way.</summary>
        void Dent(Rig r, SimContext ctx, VehiclePart part, float energy, float sharpness, in Vec3 at, CauseKind cause, EntityRef source, int why, float side)
        {
            ref readonly PartTrait t = ref VehicleDefs.TraitOf(part); float felt = energy * MathX.Lerp(MathF.Max(0.3f, 1f - 0.4f * t.Sharp), 1f + 1.5f * t.Sharp, sharpness) / Toughness(r.Def, part); if (felt <= t.Start) return;
            float step = MathF.Pow(MathX.Saturate((felt - t.Start) / (t.Ruin - t.Start)), 0.75f), old = r.S.PartDamage[(int)part];
            // Tempered panes do not crack: they are whole, or a heap of crumbs.
            if (IsGlass(part) && part != VehiclePart.Windshield) { if (step < 0.5f) return; step = 1f; old = 0f; }
            Raise(r, ctx, part, old + step * (1f - 0.3f * old), at, cause, source, why, null, side);
        }
        static float Toughness(VehicleDef d, VehiclePart part) => d.Model != "bulwark_6" ? 1f : part >= VehiclePart.Windshield && part <= VehiclePart.GlassRR && (part == VehiclePart.Windshield || part == VehiclePart.RearGlass || part >= VehiclePart.GlassFL) ? 14f : part <= VehiclePart.BumperR ? 6f : 2.5f;

        /// <summary>Sets a part's damage, reports it when it has grown enough to notice, and lets the consequences follow.</summary>
        public int Raise(Rig r, SimContext ctx, VehiclePart part, float to, in Vec3 at, CauseKind cause, EntityRef source, int why, string note, float side = 0f)
        {
            int i = (int)part; VehicleState s = r.S; float old = s.PartDamage[i]; to = MathX.Saturate(to); if (to <= old) return 0; s.PartDamage[i] = to; float step = to - _told[i]; int id = 0; bool glass = IsGlass(part), gone = to >= 0.999f;
            if (step >= 0.08f || (_told[i] <= 0f && step >= 0.02f) || (gone && _told[i] < 0.999f))
            {
                if (ctx.Events != null) id = ctx.Events.Add(new SimEvent { Type = glass && gone ? SimEventType.VehicleGlassBroken : SimEventType.VehiclePartDamaged, Cause = cause, Subject = Me(r, part), Source = source, CauseId = why, Position = at, Value0 = to, Note = note ?? VehicleDefs.TraitOf(part).Name });
                if (step >= _worst[i] || _event[i] == 0) { _worst[i] = step; if (id != 0) _event[i] = id; } _told[i] = to; if (id != 0) s.LastDamageEvent = id;
            }
            Consequences(r, ctx, part, old, to, at, cause, source, id != 0 ? id : _event[i] != 0 ? _event[i] : why, side); return id;
        }

        public static bool IsGlass(VehiclePart p) => p == VehiclePart.Windshield || p == VehiclePart.RearGlass || (p >= VehiclePart.GlassFL && p <= VehiclePart.GlassRR);
        static bool Absent(VehicleState s, VehiclePart p)
        {
            int i = (int)p; if (s.PartMissing[i]) return true; if (!IsGlass(p)) return false; if (s.PartDamage[i] >= 0.999f) return true;
            return p >= VehiclePart.GlassFL && s.PartMissing[i - (int)VehiclePart.GlassFL + (int)VehiclePart.DoorFL];
        }

        public void Save(SaveNode n)
        {
            var parts = n.Array_("parts"); for (int i = 0; i < N; i++) { parts.Add(_event[i]); } n.SetFloats("worst", _worst); n.SetFloats("told", _told); n.SetFloats("leak", _leak);
            n.Set("hitAt", _hitAt).Set("hitEnergy", _hitEnergy).Set("hitEvent", _hitEvent).Set("causeUntil", _causeUntil).Set("hail", _hail).Set("engine", _engineSeen).Set("hatch", _hoodSprung);
        }
        public void Load(SaveNode n)
        {
            var parts = n["parts"]; for (int i = 0; i < N && i < parts.Count; i++) _event[i] = parts[i].AsInt; Copy(n.GetFloats("worst"), _worst); Copy(n.GetFloats("told"), _told); Copy(n.GetFloats("leak"), _leak);
            _hitAt = n.GetDouble("hitAt", -100); _hitEnergy = n.GetFloat("hitEnergy"); _hitEvent = n.GetInt("hitEvent"); _causeUntil = n.GetDouble("causeUntil", -100); _hail = n.GetFloat("hail"); _engineSeen = n.GetFloat("engine"); _hoodSprung = n.GetBool("hatch");
        }
        static void Copy(float[] from, float[] to) { if (from != null) Array.Copy(from, to, Math.Min(from.Length, to.Length)); }
    }
}
