using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Doors with mass and wind on them, wipers, fog, water and dirt on the glass, lamps and battery. A door is a real pendulum: a hand of limited strength
    /// pushes it, detents and a strap hold it, the wind, the slope and the truck's own acceleration move it, and past what the hinge takes it leaves.
    /// </summary>
    internal sealed partial class Cabin
    {
        /// <summary>What an adult pushes at the edge of a door, as a torque share of its width: N at the handle.</summary>
        const float HandForce = 150f;
        /// <summary>Per hinged part: swing rate, rad/s; where the hand wants it, 0..1, or -1 when nobody holds it; how long the hand has been at it, s.</summary>
        readonly float[] _rate = new float[8], _want = { -1f, -1f, -1f, -1f, -1f, -1f, -1f, -1f }, _held = new float[8];
        /// <summary>How far a panel is past its stop right now, and how far the hinge has been bent for good, rad.</summary>
        readonly float[] _give = new float[8], _bent = new float[8];
        /// <summary>Stiffness of the check strap, N m/rad, and the plastic angle at which a hinge tears out, rad.</summary>
        const float Strap = 9000f, TearAngle = 0.6f;
        Vec3 _lastVel; bool _known;
        /// <summary>The cabin saves the air around it as well; loaded values wait here until the first tick hands over the vehicle they belong to.</summary>
        AirLoads _air; SaveNode _airSaved;

        static int IndexOf(Rig r, VehiclePart part) { for (int i = 0; i < r.Hinges.Length; i++) if (r.Hinges[i].Part == part) return i; return -1; }

        /// <summary>
        /// Someone takes the handle and swings the panel toward an opening. It gets there if the wind allows: a windward door may not open at all, and a lee one
        /// is pulled out of the hand.
        /// </summary>
        public void SetDoor(Rig r, VehiclePart door, float open01) { int k = IndexOf(r, door); if (k < 0 || r.S.PartMissing[(int)door]) return; _want[k] = MathX.Saturate(open01); _held[k] = 0f; }

        public void Tick(Rig r, SimContext ctx, double time, float dt)
        {
            _air = r.Air; if (_airSaved != null) { _air.Load(_airSaved); _airSaved = null; }
            Vec3 pull = _known ? (r.Vel - _lastVel) / dt : Vec3.Zero; _lastVel = r.Vel; _known = true; float g = pull.Length; if (g > 120f) pull *= 120f / g;
            // Weight and inertia of everything that hangs loose, in body axes.
            Vec3 load = r.Rot.InverseRotate(new Vec3(0f, -SimConstants.Gravity, 0f) - pull);
            for (int k = 0; k < r.Hinges.Length; k++) Swing(r, ctx, k, load, dt);
            Glass(r, ctx, time, dt);
        }

        void Swing(Rig r, SimContext ctx, int k, in Vec3 load, float dt)
        {
            ref HingeDef h = ref r.Hinges[k]; int part = (int)h.Part; VehicleState s = r.S; if (s.PartMissing[part]) { _rate[k] = _give[k] = _bent[k] = 0f; _want[k] = -1f; return; }
            bool hood = h.Part == VehiclePart.Hood, sprung = hood && r.Damage.HoodSprung, lasting = ctx?.Scenario?.Options == null || ctx.Scenario.Options.VehicleDamage; if (s.PartDamage[part] <= 0f) _bent[k] = 0f;
            float arm = h.Arm.Length, weight = h.Mass * arm * (1f - h.Balance), air = r.Air.HingeTorque[part], angle = s.DoorOpen[part] * h.MaxAngle + _give[k], rate = _rate[k], yield = 22f * h.Mass;
            // Shut: the latch holds against anything the air does, unless it is broken or someone lifts the handle.
            if (angle <= 0f && _want[k] <= 0f && (!sprung || air + weight * Vec3.Dot(load, h.Normal(0f)) < 0f)) { _want[k] = -1f; _rate[k] = 0f; return; }
            const int steps = 4; float step = dt / steps; _held[k] += dt; if (_held[k] > 3f) _want[k] = -1f;
            for (int n = 0; n < steps; n++)
            {
                float open = angle / h.MaxAngle, torque = air + weight * Vec3.Dot(load, h.Normal(open)) - 1.5f * rate;
                if (_want[k] >= 0f)
                {
                    // The hand aims at walking pace, carries the load as far as its strength goes; a door moving faster than an arm can follow is let go.
                    bool shut = _want[k] <= 0f; float away = _want[k] * h.MaxAngle - angle, aim = shut ? -MathX.Clamp(angle * 4f, 0.8f, 1.7f) : MathX.Clamp(away * 4f, -1.7f, 1.7f), reach = HandForce * 1.84f * arm;
                    torque += MathX.Clamp((aim - rate) * h.Inertia * 30f - torque, -reach, reach); if (MathF.Abs(rate) > 3.2f || (!shut && MathF.Abs(away) < 0.02f && MathF.Abs(rate) < 0.2f)) _want[k] = -1f;
                }
                else { if (h.Detent1 >= 0f) Hold(ref torque, angle, h.Detent1 * h.MaxAngle, h.Grip); if (h.Detent2 >= 0f) Hold(ref torque, angle, h.Detent2 * h.MaxAngle, h.Grip); }
                float over = angle - h.MaxAngle - _bent[k];
                if (over > 0f)
                {
                    // Strap and hinge are elastic up to a point, then the metal folds and the door goes on until it tears out.
                    if (n == 0 && hood && rate > 3f) r.Damage.HoodSlam(r, ctx, 0.5f * h.Inertia * rate * rate); float stop = Strap * over + 110f * MathF.Max(0f, rate);
                    if (lasting && stop > yield) { _bent[k] += MathF.Max(0f, MathF.Min(rate * step, over)); stop = yield; if (_bent[k] > TearAngle) { _rate[k] = _give[k] = _bent[k] = 0f; _want[k] = -1f; r.Damage.Torn(r, ctx, h.Part, 1f); return; } }
                    torque -= stop;
                }
                float before = rate, rub = 4f / h.Inertia * step; rate += torque / h.Inertia * step; if (_want[k] < 0f && MathF.Abs(torque) < 4f + 0.02f * h.Mass && before * rate <= 0f) rate = 0f; else rate -= MathX.Clamp(rate, -rub, rub);
                angle += rate * step; if (angle > 0f) continue;
                // Slammed or pushed home it latches; a gentle touch leaves it ajar, and a sprung hood only falls back into place.
                bool latched = hood ? !sprung : _want[k] >= 0f || rate < -0.35f; angle = latched || hood ? 0f : 0.015f; rate = 0f; if (_want[k] <= 0f) _want[k] = -1f; if (latched || hood) break;
            }
            if (_bent[k] > 0.02f && lasting) r.Damage.Torn(r, ctx, h.Part, MathF.Min(0.9f, 0.12f + 0.78f * _bent[k] / TearAngle));
            s.DoorOpen[part] = MathX.Clamp(angle / h.MaxAngle, 0f, 1f); _give[k] = MathF.Max(0f, angle - h.MaxAngle); _rate[k] = rate;
        }
        /// <summary>A detent is a shallow well: this many N m to leave it, felt over the last few degrees.</summary>
        static void Hold(ref float torque, float angle, float at, float grip) { float x = (angle - at) / 0.09f; if (MathF.Abs(x) < 1f) torque -= grip * x * (1f - x * x) * 2.6f; }

        public void Save(SaveNode n)
        {
            n.SetFloats("rate", _rate); n.SetFloats("want", _want); n.SetFloats("held", _held); n.SetFloats("give", _give); n.SetFloats("bent", _bent); n.Set("lastVel", _lastVel).Set("known", _known); SaveGlass(n); _air?.Save(n.Object("air"));
        }
        public void Load(SaveNode n)
        {
            Copy(n.GetFloats("rate"), _rate); Copy(n.GetFloats("want"), _want); Copy(n.GetFloats("held"), _held); Copy(n.GetFloats("give"), _give); Copy(n.GetFloats("bent"), _bent); _lastVel = n.GetVec3("lastVel"); _known = n.GetBool("known"); LoadGlass(n); _airSaved = n.Has("air") ? n["air"] : null;
        }
        static void Copy(float[] from, float[] to) { if (from != null) Array.Copy(from, to, Math.Min(from.Length, to.Length)); }
    }
}
