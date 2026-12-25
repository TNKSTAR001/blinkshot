using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One remote camera on a tower. Without power its last picture stays on the screen, stamped with the time it froze; when power returns it needs a few seconds to
    /// start again. Rain gathers on its glass, big hail and debris batter the housing, and it goes down with whatever it is bolted to.
    /// </summary>
    internal sealed class TowerFeed
    {
        const float RestartSeconds = 8f, PanRate = 14f * MathX.Deg2Rad, ZoomRate = 12f, GlassArea = 0.06f, HousingEnergy = 260f; const int PowerPeriod = 6;

        public TowerCameraState State; public readonly TowerCameraDef Def; readonly SimContext _ctx; float _heading, _pitch, _field; double _restart = -1.0; int _support = -1; bool _supported, _down; int _hitA, _hitB;

        public TowerFeed(SimContext ctx, TowerCameraDef def) { _ctx = ctx; Def = def; _heading = def.Heading; _pitch = def.Pitch; _field = def.FieldOfView > 1f ? def.FieldOfView : 46f; State = new TowerCameraState { Live = true, Heading = _heading, Pitch = _pitch, FieldOfView = _field }; }

        EntityRef Self => new EntityRef(EntityKind.TowerCamera, Def.Id);

        /// <summary>Turns and zooms at the speed of its motors. Heading and pitch in radians, field of view in degrees.</summary>
        public bool Aim(float heading, float pitch, float fieldOfView) { if (!State.Live || float.IsNaN(heading + pitch + fieldOfView)) return false; _heading = MathX.WrapTwoPi(heading); _pitch = MathX.Clamp(pitch, -0.7f, 0.7f); _field = MathX.Clamp(fieldOfView, 4f, 70f); return true; }

        public void Tick(double time, float dt, int tick)
        {
            if (_down) return;
            if (State.Live) { State.Heading = MathX.WrapTwoPi(State.Heading + MathX.Clamp(MathX.DeltaAngle(State.Heading, _heading), -PanRate * dt, PanRate * dt)); State.Pitch = MathX.MoveTowards(State.Pitch, _pitch, PanRate * dt); State.FieldOfView = MathX.MoveTowards(State.FieldOfView, _field, ZoomRate * dt); }
            if (tick % PowerPeriod == Def.Id % PowerPeriod) Power(time); if ((tick & 1) == (Def.Id & 1)) Strikes(2f * dt); if ((tick + 31 * Def.Id) % 60 == 0) Weather(1f);
        }

        // ---------------------------------------------------------------- power

        void Power(double time)
        {
            bool lit = _ctx.Power == null || _ctx.Power.IsEnergized(Self);
            if (State.Live && !lit) { _restart = -1.0; Freeze(time, CauseKind.ElectricalFault, EntityRef.None, 0); return; }
            if (State.Live || !lit) { _restart = -1.0; return; } if (_restart < 0.0) { _restart = time + RestartSeconds; return; } if (time < _restart) return;
            State.Live = true; _restart = -1.0; int cause = LatestSince(State.FrozenAt, false, out EntityRef by); int told = Told(SimEventType.CameraFeedRestored, State.FrozenAt);
            State.LastEvent = told != 0 ? told : _ctx.Events.Add(new SimEvent { Type = SimEventType.CameraFeedRestored, Cause = CauseKind.ElectricalFault, Subject = Self, Source = by, CauseId = cause != 0 ? cause : State.LastEvent, Position = Def.Position, Value0 = (float)(time - State.FrozenAt) });
        }

        void Freeze(double time, CauseKind cause, EntityRef by, int causeEvent)
        {
            State.Live = false; State.FrozenAt = time;
            // The grid may already have reported this camera. One loss, one event.
            int told = Told(SimEventType.CameraFeedLost, time - 1.0); if (told != 0) { State.LastEvent = told; return; } if (cause == CauseKind.ElectricalFault) causeEvent = LatestSince(time - 30.0, true, out by);
            State.LastEvent = _ctx.Events.Add(new SimEvent { Type = SimEventType.CameraFeedLost, Cause = cause, Subject = Self, Source = by, CauseId = causeEvent, Position = Def.Position, Value0 = State.Damage });
        }

        int Told(SimEventType type, double since) { var log = _ctx.Events; for (int i = log.Count - 1; i >= 0; i--) { SimEvent e = log[i]; if (e.Time < since) break; if (e.Type == type && e.Subject.Kind == EntityKind.TowerCamera && e.Subject.Id == Def.Id) return e.Id; } return 0; }

        /// <summary>The event that took the power away, or brought it back: this camera's own supply if it was named, else its feeder or whatever tripped.</summary>
        int LatestSince(double since, bool lost, out EntityRef by)
        {
            by = EntityRef.None; int general = 0; EntityRef generalBy = EntityRef.None; var log = _ctx.Events;
            for (int i = log.Count - 1; i >= 0; i--)
            {
                SimEvent e = log[i]; if (e.Time < since) break;
                if (e.Type == (lost ? SimEventType.ConsumerLostPower : SimEventType.ConsumerPowerRestored)) { if (e.Subject.Kind == EntityKind.PowerNode && e.Subject.Id == Def.PowerNode || Names(e.Subject) || Names(e.Source)) { by = e.Subject; return e.Id; } }
                else if (general == 0 && (lost ? e.Type == SimEventType.FeederDeenergized || e.Type == SimEventType.BreakerTripped || e.Type == SimEventType.ConductorFailed : e.Type == SimEventType.FeederRestored)) { general = e.Id; generalBy = e.Subject; }
            }
            by = generalBy; return general;
        }
        bool Names(EntityRef e) => e.Kind == EntityKind.TowerCamera && e.Id == Def.Id || Def.Structure >= 0 && e.Kind == EntityKind.Structure && e.Id == Def.Structure;

        // ---------------------------------------------------------------- weather and damage

        void Weather(float dt)
        {
            if (_ctx.Weather != null)
            {
                float above = _ctx.Terrain != null ? MathF.Max(1f, Def.Position.Y - _ctx.Terrain.Height(Def.Position.X, Def.Position.Z)) : 10f; AtmosphereSample a = _ctx.Weather.SampleAtmosphere(Def.Position, above, _ctx.Time); float s = a.Wind.XZ.Length;
                // Drops reach the glass when the wind drives them at it; a hood keeps off what falls straight down. Wind and warmth clear it again.
                float into = s > 0.5f ? MathX.Saturate(-Vec2.Dot(a.Wind.XZ / s, MathX.FromBearing(State.Heading))) : 0f, wet = a.RainRate / 40f * (0.06f + into * MathX.Saturate(s / 12f)); State.LensWater = MathX.Saturate(State.LensWater + (wet * (1f - State.LensWater) - State.LensWater / (45f / (1f + s / 10f))) * dt);
                if (a.HailRate > 0f && a.HailSize > 20f) Harm(GroundPod.HailWear(a, s) * GlassArea * dt / HousingEnergy, CauseKind.Hail, WindTruth.Storm(_ctx, Def.Position), 0); if (_down) return;
                if (a.DebrisLoad > 0f) { float grit = 0.5f * a.DebrisLoad * 0.001f * s * s * s * GlassArea * dt / (4f * HousingEnergy); if (grit > 0f) { WindTruth.Resolve(_ctx, a, Def.Position, out EntityRef by, out int cause); Harm(grit, CauseKind.DebrisImpact, by, cause); } } if (_down) return;
            }
            Support();
        }

        /// <summary>The camera hangs on one piece of the building. Losing that piece loses the camera, with the same cause.</summary>
        void Support()
        {
            StructureInstance b = Def.Structure >= 0 ? _ctx.Structures?.Get(Def.Structure) : null; if (b?.Components == null || b.Archetype?.Components == null) return;
            if (!_supported) { _supported = true; Vec3 local = b.Pose.InverseTransformPoint(Def.Position); float near = 6f * 6f; for (int i = 0; i < b.Components.Length && i < b.Archetype.Components.Length; i++) { ComponentDef c = b.Archetype.Components[i]; if (c == null) continue; Vec3 d = c.Local.InverseTransformPoint(local); d = new Vec3(MathF.Max(0f, MathF.Abs(d.X) - c.HalfExtents.X), MathF.Max(0f, MathF.Abs(d.Y) - c.HalfExtents.Y), MathF.Max(0f, MathF.Abs(d.Z) - c.HalfExtents.Z)); if (d.SqrLength < near) { near = d.SqrLength; _support = i; } } }
            if (_support < 0 || _support >= b.Components.Length) return; ComponentState s = b.Components[_support]; if (s.Status == ComponentStatus.Attached || s.Status == ComponentStatus.Loosened) return;
            State.Damage = 1f; Lose(CauseKind.LossOfSupport, new EntityRef(EntityKind.StructureComponent, b.Id, _support), s.LastEvent);
        }

        void Strikes(float span)
        {
            var bodies = _ctx.Debris?.Bodies; if (bodies == null) return;
            for (int i = 0; i < bodies.Count; i++)
            {
                DebrisBody b = bodies[i]; if (b.Resting) continue; Vec3 v = b.Body.Velocity, gap = b.Body.Position - Def.Position; float size = (b.HalfExtents.X + b.HalfExtents.Y + b.HalfExtents.Z) / 3f + 0.2f, near = size + v.Length * span; if (gap.SqrLength > near * near || b.Id == _hitA || b.Id == _hitB) continue;
                float d = MathX.DistanceToSegment(Def.Position, b.Body.Position - v * span, b.Body.Position, out _); if (d > size) continue; _hitB = _hitA; _hitA = b.Id; float energy = 0.5f * b.Mass * v.SqrLength * (1f - 0.6f * d / size); if (energy < 40f) continue; int cause = b.LastImpactEvent != 0 ? b.LastImpactEvent : b.CauseEvent; var by = new EntityRef(EntityKind.Debris, b.Id);
                cause = _ctx.Events.Add(new SimEvent { Type = SimEventType.DebrisImpact, Cause = CauseKind.Wind, Subject = by, Source = Self, CauseId = cause, Position = Def.Position, Value0 = energy, Value1 = v.Length }); Harm(1f - MathF.Exp(-energy / 1200f), CauseKind.DebrisImpact, by, cause); if (_down) return;
            }
        }

        void Harm(float amount, CauseKind cause, EntityRef by, int causeEvent) { if (amount <= 0f || _down) return; State.Damage = MathF.Min(1f, State.Damage + amount); if (State.Damage >= 0.995f) { State.Damage = 1f; Lose(cause, by, causeEvent); } }
        void Lose(CauseKind cause, EntityRef by, int causeEvent) { if (State.Live) Freeze(_ctx.Time, cause, by, causeEvent); _down = true; }
        /// <summary>A crew has put up a new housing.</summary>
        public void Repair() { State.Damage = 0f; State.LensWater = 0f; _down = false; _supported = false; _support = -1; _restart = -1.0; }

        public void Save(SaveNode n)
        {
            n.Set("id", Def.Id).Set("live", State.Live).Set("frozenAt", State.FrozenAt).Set("water", State.LensWater).Set("damage", State.Damage).Set("event", State.LastEvent).Set("heading", State.Heading).Set("pitch", State.Pitch).Set("field", State.FieldOfView);
            n.Set("toHeading", _heading).Set("toPitch", _pitch).Set("toField", _field).Set("restart", _restart).Set("support", _support).Set("supported", _supported).Set("down", _down).Set("hitA", _hitA).Set("hitB", _hitB);
        }
        public void Load(SaveNode n)
        {
            State = new TowerCameraState { Live = n.GetBool("live"), FrozenAt = n.GetDouble("frozenAt"), LensWater = n.GetFloat("water"), Damage = n.GetFloat("damage"), LastEvent = n.GetInt("event"), Heading = n.GetFloat("heading"), Pitch = n.GetFloat("pitch"), FieldOfView = n.GetFloat("field", 46f) };
            _heading = n.GetFloat("toHeading"); _pitch = n.GetFloat("toPitch"); _field = n.GetFloat("toField", 46f); _restart = n.GetDouble("restart", -1.0); _support = n.GetInt("support", -1); _supported = n.GetBool("supported"); _down = n.GetBool("down"); _hitA = n.GetInt("hitA"); _hitB = n.GetInt("hitB");
        }
    }
}
