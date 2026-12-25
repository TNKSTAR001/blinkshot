using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Weather station on a vehicle roof, or on a mast that stands still. On a moving vehicle it feels the apparent wind; its electronics add the satellite speed back
    /// to get the real one. That repair is never perfect: air speeds up over a cab, the satellite speed is half a second old, and the compass is a few degrees off.
    /// Parked and level it is a good instrument, on the move it is a rough one.
    /// </summary>
    internal sealed class RoofMast
    {
        /// <summary>Age of the satellite speed, s, and the slow wander of the compass next to all that steel, rad and s.</summary>
        const float SpeedLag = 0.6f, CompassWander = 2.5f * MathX.Deg2Rad, CompassTime = 40f;

        public readonly StationState State; readonly SimContext _ctx; readonly SimRandom _rng; readonly SensorHead _head; readonly Vec3 _fixed; Vec2 _speed; float _compass, _wake = 1f; int _count; bool _near = true, _broken;
        public bool OnVehicle => State.Mount.Kind == EntityKind.Vehicle;

        public RoofMast(SimContext ctx, int id, EntityRef mount, Vec3 local, Vec3 worldIfFixed)
        {
            _ctx = ctx; _rng = ctx.Rng("Instruments.Station." + id); _fixed = worldIfFixed; State = new StationState { Id = id, Mount = mount, LocalPosition = local, Log = new List<InstrumentSample>(2048) }; _head = new SensorHead(OnVehicle ? SensorSpec.Roof() : SensorSpec.Tower(), _rng);
        }

        VehicleState Vehicle() { var all = _ctx.Vehicles?.All; if (all != null) for (int i = 0; i < all.Count; i++) if (all[i].Id == State.Mount.Id) return all[i]; return null; }

        public void Tick(double time, int tick)
        {
            const int part = SimConstants.TickRate / SensorHead.Rate; if (tick % part != (State.Id + 1) % part || _ctx.Weather == null) return; VehicleState v = null; Vec3 at = _fixed; Vec2 moving = Vec2.Zero; SampleFlags flags = SampleFlags.None;
            if (OnVehicle)
            {
                v = Vehicle(); if (v == null) { State.Latest.Flags |= SampleFlags.Stale; return; } at = v.Body.Pose.TransformPoint(State.LocalPosition); moving = v.Body.PointVelocity(at).XZ; if (!v.Upright || v.Rolled) flags |= SampleFlags.WindSensorFailed;
                float harm = v.PartDamage[(int)VehiclePart.RoofStation]; bool gone = v.PartMissing[(int)VehiclePart.RoofStation]; if (!State.Failed && (gone || harm >= 0.85f)) Fail(v, gone); else if (State.Failed && !_broken && !gone && harm < 0.5f) State.Failed = false;
            }
            if (State.Failed) { State.Latest.Flags |= SampleFlags.Stale | SampleFlags.WindSensorFailed; return; }

            float ground = _ctx.Terrain != null ? _ctx.Terrain.Height(at.X, at.Z) : 0f; AtmosphereSample air = _ctx.Weather.SampleAtmosphere(at, MathF.Max(0.2f, at.Y - ground), time); Vec2 past = air.Wind.XZ * _wake - moving; float s = past.Length;
            if (v != null)
            {
                // Faster over the roof, most of all from ahead; warmed by the engine when there is little wind to carry the heat away.
                Vec2 nose = v.Body.Rotation.Forward.XZ.Normalized; float ahead = s > 0.1f ? MathX.Sq(Vec2.Dot(past, nose) / s) : 0f; past *= 1.05f + 0.06f * ahead; if (v.EngineRunning) air.Temperature += 0.9f * MathF.Exp(-s / 3f);
                float k = MathF.Exp(-SensorHead.Step / CompassTime); _compass = _compass * k + CompassWander * MathF.Sqrt(1f - k * k) * _rng.Gaussian(); float c = MathF.Cos(_compass), n = MathF.Sin(_compass); past = new Vec2(past.X * c + past.Y * n, past.Y * c - past.X * n);
                _speed += (moving - _speed) * MathX.Approach(SensorHead.Step, SpeedLag);
            }
            _head.Sample(air, past, _speed, time, _rng); if (_head.Ready && (flags & SampleFlags.WindSensorFailed) == 0 && _head.Mean3 > State.PeakGust) State.PeakGust = MathF.Round(_head.Mean3 * 10f) / 10f;
            if (_count++ % SensorHead.Rate != 0 || !_head.Ready) return; _wake = moving.SqrLength < 16f ? PlacementRules.Wake(_ctx, at, air.Wind.XZ) : 1f; InstrumentSample r = _head.Read(time, at, flags); State.Log.Add(r); if ((r.Flags & SampleFlags.WindSensorFailed) == 0) State.LastGood = r;
            // The recorder in the vehicle always has the data. Someone who has walked off sees it only as far as the radio carries.
            PlayerState p = _ctx.Player?.State; bool riding = p != null && v != null && p.Vehicle == v.Id; _near = p == null || riding || (p.Position - at).SqrLength < 40000f || RadioLink.Between(_ctx, at, _ctx.Player.EyePosition, 6f).Quality > RadioLink.Dropped; if (_near) State.Latest = r; else State.Latest.Flags |= SampleFlags.Stale | SampleFlags.OutOfRange;
        }

        void Fail(VehicleState v, bool gone)
        {
            State.Failed = true; int cause = v.LastDamageEvent; EntityRef by = new EntityRef(EntityKind.Vehicle, v.Id); CauseKind kind = CauseKind.Collision; if (cause != 0 && _ctx.Events.TryGet(cause, out SimEvent e)) { kind = e.Cause; if (!e.Source.IsNone) by = e.Source; }
            _ctx.Events.Add(new SimEvent { Type = SimEventType.SensorFailed, Cause = kind, Subject = new EntityRef(EntityKind.WeatherStation, State.Id), Source = by, CauseId = cause, Position = v.Body.Pose.TransformPoint(State.LocalPosition), Note = gone ? "roof station torn off" : "roof station broken" });
        }
        /// <summary>A fixed mast has no owner to break it, so its own loss is told here.</summary>
        public void Break() { State.Failed = _broken = true; }
        public void Repair() { State.Failed = _broken = false; _head.Restart(); }

        public void Save(SaveNode n)
        {
            n.Set("id", State.Id).Set("mount", State.Mount).Set("local", State.LocalPosition).Set("fixed", _fixed).Set("peak", State.PeakGust).Set("failed", State.Failed).Set("broken", _broken).Set("near", _near).Set("count", _count).Set("speed", _speed).Set("compass", _compass).Set("wake", _wake).Set("rng", _rng);
            SampleCodec.Save(n, "latest", State.Latest); SampleCodec.Save(n, "good", State.LastGood); SampleCodec.Save(n, "log", State.Log); _head.Save(n.Object("head"));
        }
        public void Load(SaveNode n)
        {
            State.PeakGust = n.GetFloat("peak"); State.Failed = n.GetBool("failed"); _broken = n.GetBool("broken"); _near = n.GetBool("near", true); _count = n.GetInt("count"); _speed = n.GetVec2("speed"); _compass = n.GetFloat("compass"); _wake = n.GetFloat("wake", 1f); n.GetRandom("rng", _rng);
            State.Latest = SampleCodec.Load(n, "latest"); State.LastGood = SampleCodec.Load(n, "good"); SampleCodec.Load(n, "log", State.Log); _head.Load(n["head"]);
        }
    }
}
