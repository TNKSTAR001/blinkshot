using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One low-profile probe from cradle to field and back. On the ground it measures 20 times a second, keeps a record every second (ten a second when something is
    /// happening), and sends each record by radio. What cannot be sent waits in its memory until the link returns or someone fetches the pod, so the screen, the log and
    /// the pod itself may each know a different amount. It can be pushed, tumbled, hit, run over, flooded or burned, and says what is wrong with it.
    /// </summary>
    internal sealed class GroundPod
    {
        const float BaselineSeconds = 10f, FastLogSeconds = 15f, FastLogWind = 25f, FastLogFall = 300f; const int HistoryRate = 2, HistoryLength = 60 * HistoryRate, MaxFastRecords = 12000;
        /// <summary>Pressure falls worth telling someone about, Pa within a minute. A strong mesocyclone reaches the second, a close tornado the third.</summary>
        static readonly float[] Falls = { 200f, 500f, 1000f, 2000f, 4000f, 8000f };
        /// <summary>Drain as a share of the battery per second: electronics alone last ten hours, a live picture four.</summary>
        const float QuietDrain = 1f / 36000f, PictureDrain = 1f / 14400f, ChargeRate = 1f / 7200f;
        /// <summary>Exposed area of the wind sensor, m2.</summary>
        const float SensorArea = 0.02f;

        public readonly ProbeState State; readonly SimContext _ctx; readonly SimRandom _rng; readonly SensorHead _head; readonly PodMotion _body = new PodMotion();
        readonly List<InstrumentSample> _unsent = new List<InstrumentSample>(2048); int _sent; readonly float[] _history = new float[HistoryLength]; int _historyCount; readonly int[] _hits = new int[4]; int _hitCursor;
        bool _windBroken, _portWet, _linkUp, _viaRelay, _weakRelay, _memoryLost, _peakOpen; int _home, _count, _fallLevel, _lostEvent, _movedEvent; float _peak1, _peak1From, _announced, _crop = 1f, _wake = 1f, _fade, _quality, _dose, _toughness, _baselineSum, _movedAt, _quietFor; double _peak1Time, _fastUntil, _weakSince = -1.0, _placedAt; int _baselineCount, _peakVortex;
        Vec3 _origin; Vec2 _gust; AtmosphereSample _air; GroundHit _ground; EntityRef _moverSource; CauseKind _moverCause; int _moverEvent; float _moverWind; string _linkReason;

        public GroundPod(SimContext ctx, int id, int vehicle)
        {
            _ctx = ctx; _rng = ctx.Rng("Instruments.Probe." + id); _head = new SensorHead(SensorSpec.Pod(), _rng); _home = vehicle; _toughness = _rng.LogNormal(500f, 0.5f);
            State = new ProbeState { Id = id, Model = "ground_pod", Name = "Probe " + id, Status = ProbeStatus.InVehicle, Vehicle = vehicle, Health = 1f, Battery = _rng.Range(0.92f, 1f), Pose = Pose3.Identity, Log = new List<InstrumentSample>(4096) };
        }

        public bool OnGround => State.Status == ProbeStatus.Deployed || State.Status == ProbeStatus.Displaced;
        public bool Wrecked => State.Health <= 0f;
        public PodMotion Body => _body;

        public ProbeDetail Detail()
        {
            var d = new ProbeDetail
            {
                PeakGust1s = _peak1, PeakGust1sFromDeg = _peak1From, PeakGust1sTime = _peak1Time, PressureFall = State.BaselinePressure > 0f && State.MinPressure > 0f ? MathF.Max(0f, State.BaselinePressure - State.MinPressure) : 0f, Moved = _body.Travelled, TiltDeg = _body.TiltDeg, PlacementQuality = _quality, Unsent = _unsent.Count - _sent,
                Received = State.Log.Count, WindSensorOk = !_windBroken && !Wrecked, PressureOk = !_portWet && !Wrecked, SignalUp = _linkUp, BatteryHours = State.Battery / (State.CameraLive ? PictureDrain : QuietDrain) / 3600f, LinkNote = _linkUp ? null : _linkReason
            };
            return d;
        }

        // ---------------------------------------------------------------- handling

        /// <summary>Puts it on the ground and starts a new set of records. The log keeps earlier deployments.</summary>
        public void PutDown(in Vec3 position, float heading, EntityRef by, float quality, int causeEvent)
        {
            GroundHit g = PodMotion.Ground(_ctx, position); _ground = g; var at = new Vec3(position.X, g.Height, position.Z); _body.PutDown(new Pose3(at, (Quat.FromTo(Vec3.Up, g.Normal) * Quat.Yaw(heading)).Normalized)); _origin = at; State.Pose = _body.Pose; State.Status = ProbeStatus.Deployed; State.Vehicle = -1; State.Slot = -1; _quality = quality;
            _head.Restart(); _head.Align(_rng); _historyCount = 0; _fallLevel = 0; _peakOpen = false; _announced = _peak1 = _peak1From = 0f; _peak1Time = 0.0; State.PeakGust = State.PeakGustFromDeg = State.MinPressure = State.BaselinePressure = 0f; State.PeakGustTime = State.MinPressureTime = 0.0; _baselineSum = 0f; _baselineCount = 0; _count = 0; _movedEvent = 0; _movedAt = 0f; _quietFor = 0f; _fastUntil = 0.0;
            State.DeployedAt = _placedAt = _ctx.Time; _air = default; Surroundings(_ctx.Time); State.Signal = LinkNow(out _); _linkUp = State.Signal >= RadioLink.Dropped; _weakSince = -1.0; _lostEvent = 0;
            State.DeployEvent = _ctx.Events.Add(new SimEvent { Type = SimEventType.ProbeDeployed, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Probe, State.Id), Source = by, CauseId = causeEvent, Position = at, Value0 = State.Signal, Value1 = quality });
        }
        /// <summary>Lifts it. From the ground this also copies its memory, which is the only way to recover what the radio never delivered.</summary>
        public void Lift(EntityRef by)
        {
            bool field = OnGround || State.Status == ProbeStatus.Destroyed; if (field) { if (_memoryLost) { _unsent.Clear(); _sent = 0; } else Download(); }
            _ctx.Events.Add(new SimEvent { Type = field ? SimEventType.ProbeRetrieved : SimEventType.ProbeCarried, Cause = CauseKind.Human, Subject = new EntityRef(EntityKind.Probe, State.Id), Source = by, CauseId = field ? State.DeployEvent : 0, Position = State.Pose.Position, Value0 = State.Health });
            State.Status = ProbeStatus.Carried; State.Vehicle = -1; State.Slot = -1; State.CameraLive = false; State.Signal = 0f; _linkUp = false; _body.PutDown(State.Pose);
        }
        public void Stow(int vehicle, int slot) { State.Status = ProbeStatus.InVehicle; State.Vehicle = _home = vehicle; State.Slot = slot; Follow(0f); }
        public void Bind(int vehicle, int slot) { State.Vehicle = _home = vehicle; State.Slot = slot; }
        public void Collect() { if (OnGround || State.Status == ProbeStatus.Destroyed) Lift(new EntityRef(EntityKind.Crew, 0)); State.Status = ProbeStatus.Retrieved; }
        public void Repair() { State.Health = 1f; State.Battery = 1f; _windBroken = _portWet = _memoryLost = false; _dose = 0f; _toughness = _rng.LogNormal(500f, 0.5f); State.FailReason = null; }
        /// <summary>Workshop price for what is actually wrong, in dollars. A wreck costs as much as a new one.</summary>
        public float RepairCost() => Wrecked ? 1900f : (_windBroken ? 260f : 0f) + (_portWet ? 90f : 0f) + (State.Health < 0.99f ? 40f + 900f * (1f - State.Health) : 0f);

        // ---------------------------------------------------------------- tick

        public void Tick(double time, float dt, int tick, ContactHit[] buffer)
        {
            if (!OnGround) { if (State.Status != ProbeStatus.Destroyed && State.Status != ProbeStatus.Retrieved) Follow(dt); return; }
            int id = State.Id; if (tick % (SimConstants.TickRate / SensorHead.Rate) == id % (SimConstants.TickRate / SensorHead.Rate)) Measure(time); if (_body.Moving) Move(time, dt, buffer); if ((tick & 1) == (id & 1)) { Strikes(time, 2f * dt); if (OnGround) Traffic(); } if (!OnGround) return;
            if ((tick + 17 * id) % 30 == 0) Link(time); if ((tick + 23 * id) % 60 == 0) { Surroundings(time); if (OnGround) Power(1f); } State.Pose = _body.Pose;
        }

        /// <summary>In someone's arms or in its cradle.</summary>
        void Follow(float dt)
        {
            if (State.Status == ProbeStatus.InVehicle)
            {
                VehicleState v = VehicleOf(State.Vehicle); if (v == null) return; if (v.EngineRunning && State.Battery < 1f) State.Battery = MathF.Min(1f, State.Battery + dt * ChargeRate); if (v.Def?.Slots == null || State.Slot < 0 || State.Slot >= v.Def.Slots.Length) { State.Pose = v.Body.Pose; return; }
                GearSlotDef s = v.Def.Slots[State.Slot]; State.Pose = v.Body.Pose.Transform(new Pose3(s.Local - new Vec3(0f, s.HalfExtents.Y, 0f), Quat.Identity)); return;
            }
            PlayerState p = _ctx.Player?.State; if (p == null || p.HeldProbe != State.Id && p.HeldProbe >= 0) return; bool placing = p.Busy == PlayerAction.PlaceProbe; State.Status = placing ? ProbeStatus.Placing : ProbeStatus.Carried;
            // Held in front at waist height; lowered to the ground and pushed forward while it is being set down.
            float t = placing ? MathX.SmoothStep(0.1f, 0.8f, p.BusyProgress) : 0f; Vec3 ahead = Vec3.FromXZ(MathX.FromBearing(p.BodyYaw), 0f); State.Pose = new Pose3(p.Position + ahead * MathX.Lerp(0.36f, 0.6f, t) + new Vec3(0f, MathX.Lerp(0.85f, 0f, t), 0f), Quat.Yaw(p.BodyYaw));
        }
        VehicleState VehicleOf(int id) { var all = _ctx.Vehicles?.All; if (all != null) for (int i = 0; i < all.Count; i++) if (all[i].Id == id) return all[i]; return null; }

        // ---------------------------------------------------------------- measuring

        void Measure(double time)
        {
            if (_ctx.Weather == null || State.Battery <= 0f) return; Vec3 at = Mast(); float under = _ctx.Terrain != null ? _ctx.Terrain.Height(at.X, at.Z) : 0f; _air = _ctx.Weather.SampleAtmosphere(at, MathF.Max(0.15f, at.Y - under), time);
            _head.Sample(_air, _air.Wind.XZ * (_crop * _wake) - _body.Velocity.XZ, Vec2.Zero, time, _rng); _gust = _head.Flow + _body.Velocity.XZ; if (!_body.Moving && _body.Try(_gust, _air.Density, _ground, _rng)) Pushed(CauseKind.Wind, _gust.Length); Wear(time); if (!OnGround || !_head.Ready) return;

            bool wind = WindUsable; float pressure = _head.Pressure; if (!_portWet) Pressures(time, pressure); if (wind) Gusts(time);
            float fall = _historyCount > 0 && !_portWet ? Highest(out _) - pressure : 0f; if (State.Log.Count < MaxFastRecords && (wind && _head.Mean3 > FastLogWind || fall > FastLogFall)) _fastUntil = time + FastLogSeconds;
            bool due = time < _fastUntil ? (_count & 1) == 0 : _count % SensorHead.Rate == 0; _count++; if (due) Record(time);
        }
        Vec3 Mast() => _body.Pose.Position + _body.Up * PodMotion.MastHeight;
        bool WindUsable => !_windBroken && _body.Upright;
        SampleFlags Faults => (WindUsable ? SampleFlags.None : SampleFlags.WindSensorFailed) | (_portWet ? SampleFlags.PressureFailed : SampleFlags.None);

        void Gusts(double time)
        {
            if (_head.Mean1 > _peak1) { _peak1 = MathF.Round(_head.Mean1 * 10f) / 10f; _peak1From = _head.FromDeg; _peak1Time = time; }
            if (_head.Mean3 > State.PeakGust) { State.PeakGust = MathF.Round(_head.Mean3 * 10f) / 10f; State.PeakGustFromDeg = MathF.Round(_head.FromDeg); State.PeakGustTime = time; _peakOpen = true; _peakVortex = WindTruth.OwnedByVortex(_air) ? _air.DominantVortex : 0; }
            // Told once the gust has passed its top, so one gust makes one report and not a string of them on the way up.
            if (!_peakOpen || _head.Mean3 > State.PeakGust - 0.7f && time - State.PeakGustTime < 2.0) return; _peakOpen = false; if (State.PeakGust < 15f || State.PeakGust < _announced + MathF.Max(1.5f, 0.05f * _announced)) return; _announced = State.PeakGust;
            var e = new SimEvent { Type = SimEventType.ProbePeakGust, Cause = CauseKind.Wind, Subject = new EntityRef(EntityKind.Probe, State.Id), Position = _body.Pose.Position, Value0 = State.PeakGust, Value1 = State.PeakGustFromDeg, Value2 = _peak1 };
            if (_peakVortex != 0) { e.Source = new EntityRef(EntityKind.Vortex, _peakVortex); e.CauseId = WindTruth.Touchdown(_ctx, _peakVortex); } else e.Source = WindTruth.Storm(_ctx, e.Position); _ctx.Events.Add(e);
        }

        void Pressures(double time, float now)
        {
            if (_baselineCount < BaselineSeconds * SensorHead.Rate) { _baselineSum += now; _baselineCount++; State.BaselinePressure = MathF.Round(_baselineSum / _baselineCount * 0.1f) * 10f; }
            if (State.MinPressure <= 0f || now < State.MinPressure) { State.MinPressure = now; State.MinPressureTime = time; }
            if (_count % (SensorHead.Rate / HistoryRate) != 0) return; _history[_historyCount % HistoryLength] = now; _historyCount++; float fall = Highest(out int ago) - now;
            _quietFor = fall < 0.5f * Falls[0] ? _quietFor + 1f / HistoryRate : 0f; if (_quietFor > 30f) _fallLevel = 0; int level = _fallLevel; while (level < Falls.Length && fall >= Falls[level]) level++; if (level == _fallLevel) return; _fallLevel = level;
            WindTruth.Resolve(_ctx, _air, _body.Pose.Position, out EntityRef source, out int cause);
            _ctx.Events.Add(new SimEvent { Type = SimEventType.ProbePressureFall, Cause = CauseKind.Wind, Subject = new EntityRef(EntityKind.Probe, State.Id), Source = source, CauseId = cause, Position = _body.Pose.Position, Value0 = fall, Value1 = ago / (float)HistoryRate, Value2 = now });
        }
        /// <summary>Highest pressure of the last minute and how many half-second steps ago it was.</summary>
        float Highest(out int ago) { int n = Math.Min(_historyCount, HistoryLength); float top = 0f; ago = 0; for (int i = 0; i < n; i++) { float p = _history[(_historyCount - 1 - i) % HistoryLength]; if (p > top) { top = p; ago = i; } } return top; }

        void Record(double time)
        {
            InstrumentSample s = _head.Read(time, _body.Pose.Position, Faults); bool sent = _linkUp && (State.Signal >= 0.5f || _rng.Next01() < MathX.SmoothStep(0.08f, 0.45f, State.Signal)); if (sent) { Receive(s); if (State.Signal > RadioLink.Picture) Backfill(4); return; }
            if (_sent > 1024) { _unsent.RemoveRange(0, _sent); _sent = 0; } _unsent.Add(s);
        }
        /// <summary>Files a record where it belongs in time and shows it if it is the newest.</summary>
        void Receive(in InstrumentSample s)
        {
            var log = State.Log; int at = log.Count; while (at > 0 && log[at - 1].Time > s.Time) at--; if (at == log.Count) log.Add(s); else log.Insert(at, s); if (s.Time < State.Latest.Time) return; State.Latest = s; if ((s.Flags & (SampleFlags.WindSensorFailed | SampleFlags.PressureFailed)) == 0) State.LastGood = s;
        }
        void Backfill(int most) { while (most-- > 0 && _sent < _unsent.Count) Receive(_unsent[_sent++]); if (_sent == _unsent.Count) { _unsent.Clear(); _sent = 0; } }
        void Download() { Backfill(int.MaxValue); }

        // ---------------------------------------------------------------- radio

        float LinkNow(out LinkBudget budget)
        {
            budget = default; PlayerState p = _ctx.Player?.State; Vec3 mast = Mast(); if (p == null) { _viaRelay = false; return _ctx.Comms != null ? _ctx.Comms.RelaySignal(mast) : 1f; } Vec3 eye = _ctx.Player.EyePosition; bool riding = p.Mode == PlayerMode.Driving || p.Mode == PlayerMode.Passenger;
            // Straight to the unit in someone's hand, or to the better aerial on the truck and across to them if they are near it.
            LinkBudget hand = RadioLink.Between(_ctx, mast, eye, riding ? 10f : 6f); budget = hand; float best = hand.Quality; VehicleState v = VehicleOf(_home); if (riding && v != null && p.Vehicle != v.Id) { VehicleState own = VehicleOf(p.Vehicle); if (own != null) v = own; }
            if (v?.Def != null && !v.PartMissing[(int)VehiclePart.Antenna] && v.PartDamage[(int)VehiclePart.Antenna] < 0.9f)
            {
                Vec3 aerial = v.Body.Pose.TransformPoint(new Vec3(0f, v.Def.Height + 0.5f, -0.4f)); float across = riding && p.Vehicle == v.Id ? 1f : 1f - MathX.SmoothStep(120f, 260f, (v.Body.Position - eye).Length); if (across > 0f) { LinkBudget truck = RadioLink.Between(_ctx, mast, aerial); if (truck.Quality >= best) { budget = truck; best = MathF.Max(best, MathF.Min(truck.Quality, across)); } }
            }
            if (best > 0f) best = MathX.Saturate(best + _fade * (1f / 24f)); float relay = _ctx.Comms != null ? 0.95f * MathF.Min(_ctx.Comms.RelaySignal(mast), _ctx.Comms.RelaySignal(eye)) : 0f; _viaRelay = relay > best; return State.Battery <= 0f ? 0f : MathF.Max(best, relay);
        }

        void Link(double time)
        {
            bool relayed = _viaRelay; float k = MathF.Exp(-0.5f / 6f); _fade = _fade * k + 2.5f * MathF.Sqrt(1f - k * k) * _rng.Gaussian(); float now = LinkNow(out LinkBudget budget); State.Signal += (now - State.Signal) * 0.6f; if (State.Signal < 1e-3f) State.Signal = 0f;
            if (_linkUp)
            {
                if (State.Signal >= RadioLink.Dropped) { _weakSince = -1.0; return; } if (_weakSince < 0.0) { _weakSince = time; _weakRelay = relayed; return; } if (time - _weakSince < 1.5) return; _linkUp = false; Lost(budget, _weakRelay);
            }
            else if (State.Signal > RadioLink.Restored)
            {
                _linkUp = true; _weakSince = -1.0; _linkReason = null; _ctx.Events.Add(new SimEvent { Type = SimEventType.ProbeSignalRestored, Cause = CauseKind.SensorLimit, Subject = new EntityRef(EntityKind.Probe, State.Id), CauseId = _lostEvent, Position = _body.Pose.Position, Value0 = _unsent.Count - _sent }); _lostEvent = 0;
            }
        }
        void Lost(in LinkBudget b, bool relayed)
        {
            // The last good reading stays exactly as it was; only the live one is marked.
            _linkReason = RadioLink.Reason(b); var e = new SimEvent { Type = SimEventType.ProbeSignalLost, Cause = CauseKind.SensorLimit, Subject = new EntityRef(EntityKind.Probe, State.Id), Position = _body.Pose.Position, Value0 = b.Distance }; bool blocked = b.Terrain > 6f || b.Buildings > 6f;
            if (relayed) { int outage = LastOutage(out EntityRef what); if (outage != 0) { e.Cause = CauseKind.ElectricalFault; e.CauseId = outage; e.Source = what; _linkReason = "No signal: the relay has lost power."; } else _linkReason = "No signal: the relay is out of reach."; }
            else if (!blocked && b.Rain > 5f && b.Distance < 3500f) { e.Cause = CauseKind.Water; e.Source = WindTruth.Storm(_ctx, _body.Pose.Position); }
            e.Note = _linkReason; State.Latest.Flags |= SampleFlags.Stale | (blocked && !relayed ? SampleFlags.Obstructed : SampleFlags.OutOfRange); State.CameraLive = false; State.FailReason = _linkReason; _lostEvent = _ctx.Events.Add(e);
        }
        /// <summary>The event that silenced the relay, looked for over the last ten minutes: the relay's own loss of supply if it was logged, else whatever took the grid down.</summary>
        int LastOutage(out EntityRef what)
        {
            what = EntityRef.None; int general = 0; var log = _ctx.Events;
            for (int i = log.Count - 1; i >= 0; i--)
            {
                SimEvent e = log[i]; if (_ctx.Time - e.Time > 600.0) break; if (e.Type == SimEventType.ConsumerLostPower && e.Subject.Kind == EntityKind.Structure && IsRelay(e.Subject.Id)) { what = e.Subject; return e.Id; }
                if (general == 0 && (e.Type == SimEventType.FeederDeenergized || e.Type == SimEventType.BreakerTripped || e.Type == SimEventType.ConsumerLostPower)) { general = e.Id; what = e.Subject; }
            }
            return general;
        }
        bool IsRelay(int structure) { var all = _ctx.District?.Structures; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].Id == structure) return all[i].Archetype != null && all[i].Archetype.Contains("relay"); return false; }

        // ---------------------------------------------------------------- what happens to it

        /// <summary>Once a second: ground, shelter, water, fire and the line of text that says what is wrong.</summary>
        void Surroundings(double time)
        {
            Vec3 p = _body.Pose.Position; _ground = PodMotion.Ground(_ctx, p); _crop = PlacementRules.CropCover(_ctx, p); _wake = PlacementRules.Wake(_ctx, Mast(), _air.Wind.XZ); float water = _ctx.Ground != null ? MathF.Max(_ground.WaterDepth, _ctx.Ground.WaterDepth(p.X, p.Z)) - MathF.Max(0f, p.Y - _ground.Height) : _ground.WaterDepth;
            if (water > 0.6f) { _memoryLost = true; Destroy("Drowned. The memory is gone too.", CauseKind.Water, new EntityRef(EntityKind.River, 0), 0); return; }
            if (water > 0.2f && !_portWet) { _portWet = true; Failed("pressure port under water", CauseKind.Water, new EntityRef(EntityKind.River, 0), 0); } else if (water < 0.1f) _portWet = false; // it drains and dries by itself
            if (_ctx.Fire != null && _ctx.Fire.AnyActive)
            {
                var nodes = _ctx.Fire.Nodes; for (int i = 0; i < nodes.Count; i++) { FireNode f = nodes[i]; if (f.State != BurnState.Flaming || (f.Position - p).SqrLength > MathX.Sq(f.Radius + 1f)) continue; State.Health -= 0.03f + 0.02f * MathF.Min(3f, f.FlameHeight); if (State.Health > 0f) break; _memoryLost = true; Destroy("Burned out. The memory is gone too.", CauseKind.Fire, new EntityRef(EntityKind.Fire, f.Id), f.CauseEvent); return; }
            }
            State.CameraLive = _linkUp && State.Signal > RadioLink.Picture && State.Health > 0.25f && State.Battery > 0.03f && _body.TiltDeg < 60f && time - _placedAt > 1.0;
            State.FailReason = State.Battery <= 0f ? "Battery flat. It is no longer recording." : !_body.Upright ? "Tipped over. Wind readings stop until someone sets it up again." : _windBroken ? "Wind sensor broken. Pressure is still good." : _portWet ? "Water over the pressure port." : _linkUp ? null : _linkReason;
        }
        void Power(float seconds) { State.Battery = MathF.Max(0f, State.Battery - seconds * (State.CameraLive ? PictureDrain : QuietDrain)); if (State.Battery <= 0f) { State.Signal = 0f; } }

        /// <summary>Grit and hail wear the wind sensor out: the energy they bring adds up until this unit has had enough.</summary>
        void Wear(double time)
        {
            if (_windBroken) return; float v = _head.Flow.Length, dose = 0f; if (_air.DebrisLoad > 0f) dose = 0.5f * _air.DebrisLoad * 0.001f * v * v * v * SensorArea;
            if (_air.HailRate > 0f && _air.HailSize > 20f) dose += HailWear(_air, v) * SensorArea; if (dose <= 0f) return; _dose += dose * SensorHead.Step; if (_dose < _toughness) return;
            if (_air.DebrisLoad > 0f) { WindTruth.Resolve(_ctx, _air, _body.Pose.Position, out EntityRef by, out int cause); Failed("wind sensor worn out by flying grit", CauseKind.DebrisImpact, by, cause); } else Failed("wind sensor broken by hail", CauseKind.Hail, WindTruth.Storm(_ctx, _body.Pose.Position), 0); _windBroken = true;
        }
        /// <summary>Damaging energy that hail brings to a surface, W/m2: stones per second times what each has beyond the 10 J that just bounce off.</summary>
        public static float HailWear(in AtmosphereSample a, float wind)
        {
            float d = a.HailSize * 0.001f, mass = 471f * d * d * d, fall = 126f * MathF.Sqrt(d), energy = 0.5f * mass * (fall * fall + wind * wind); return mass > 1e-6f ? MathF.Max(0f, energy - 10f) * a.HailRate / 3600f / mass : 0f;
        }

        void Strikes(double time, float span)
        {
            var bodies = _ctx.Debris?.Bodies; if (bodies == null) return; Vec3 foot = _body.Pose.Position, up = _body.Up;
            for (int i = 0; i < bodies.Count; i++)
            {
                DebrisBody b = bodies[i]; if (b.Resting) continue; Vec3 v = b.Body.Velocity - _body.Velocity, gap = b.Body.Position - foot; float size = (b.HalfExtents.X + b.HalfExtents.Y + b.HalfExtents.Z) / 3f, speed = v.Length, near = size + 1.5f + speed * span; if (gap.SqrLength > near * near || speed < 1f) continue;
                float d = MathX.SegmentSegmentDistance(b.Body.Position - v * span, b.Body.Position, foot, foot + up * PodMotion.MastHeight, out _, out float h); bool cone = h * PodMotion.MastHeight < 0.3f; float reach = size + (cone ? PodMotion.Radius : 0.05f); if (d > reach || Known(b.Id)) continue; _hits[_hitCursor++ & 3] = b.Id;
                // A glancing hit passes on less of itself.
                float square = 1f - 0.6f * d / reach, energy = 0.5f * b.Mass * speed * speed * square; int cause = b.LastImpactEvent != 0 ? b.LastImpactEvent : b.CauseEvent; var by = new EntityRef(EntityKind.Debris, b.Id);
                if (energy > 100f) cause = _ctx.Events.Add(new SimEvent { Type = SimEventType.DebrisImpact, Cause = CauseKind.Wind, Subject = by, Source = new EntityRef(EntityKind.Probe, State.Id), CauseId = cause, Position = foot + up * (h * PodMotion.MastHeight), Value0 = energy, Value1 = speed });
                if (!_windBroken && !cone && energy > 12f && _rng.Chance(1f - MathF.Exp(-energy / 40f))) { _windBroken = true; Failed("wind sensor broken by debris", CauseKind.DebrisImpact, by, cause); }
                if (cone || b.HalfExtents.X + b.HalfExtents.Z > 0.6f) { State.Health -= 1f - MathF.Exp(-energy / 6000f); bool still = !_body.Moving; _body.Strike(v * (0.6f * square * MathF.Min(b.Mass, 60f)), _rng); if (still && _body.Moving) { _moverCause = CauseKind.DebrisImpact; _moverSource = by; _moverEvent = cause; _moverWind = _gust.Length; } }
                if (State.Health <= 0f) { Destroy("Destroyed by debris.", CauseKind.DebrisImpact, by, cause); return; }
            }
        }
        bool Known(int id) => _hits[0] == id || _hits[1] == id || _hits[2] == id || _hits[3] == id;

        void Traffic()
        {
            var all = _ctx.Vehicles?.All; if (all == null) return; Vec3 p = _body.Pose.Position;
            for (int i = 0; i < all.Count; i++)
            {
                VehicleState v = all[i]; if (v.Def == null || (v.Body.Position - p).SqrLength > 36f || v.Body.Velocity.SqrLength < 0.5f) continue; Vec3 l = v.Body.Pose.InverseTransformPoint(p); if (MathF.Abs(l.X) > 0.5f * v.Def.Width + 0.1f || MathF.Abs(l.Z) > 0.5f * v.Def.Length + 0.1f || MathF.Abs(l.Y) > 0.8f) continue; var by = new EntityRef(EntityKind.Vehicle, v.Id);
                if (!_windBroken) { _windBroken = true; Failed("mast snapped off by a vehicle", CauseKind.Collision, by, 0); } if (v.Def.Wheels != null) foreach (WheelDef w in v.Def.Wheels) if (MathF.Abs(l.X - w.HubLocal.X) < 0.5f * w.Width + 0.2f && MathF.Abs(l.Z - w.HubLocal.Z) < 0.35f) { State.Health = 0f; Destroy("Run over by a vehicle.", CauseKind.Collision, by, 0); return; }
            }
        }

        void Pushed(CauseKind cause, float wind) { _moverCause = cause; _moverWind = wind; WindTruth.Resolve(_ctx, _air, _body.Pose.Position, out _moverSource, out _moverEvent); }

        void Move(double time, float dt, ContactHit[] buffer)
        {
            float hit = _body.Step(_ctx, new Vec3(_gust.X, _air.Wind.Y, _gust.Y), _air.Density > 0.1f ? _air.Density : SimConstants.RhoSurface, dt, buffer, _rng, out ContactHit struck); Vec3 p = _body.Pose.Position; float moved = Vec2.Distance(p.XZ, _origin.XZ); int why = _movedEvent != 0 ? _movedEvent : _moverEvent;
            // Every turn it makes knocks something loose: a few seconds at 15 m/s leave dents, ten at 30 m/s leave scrap.
            if (_body.Now == PodMotion.Phase.Tumbling) { float s = _body.Velocity.Length; State.Health -= 0.08f * dt * MathX.Sq(s / 30f); }
            if (hit > 2f) { float energy = 0.5f * PodMotion.Mass * hit * hit; State.Health -= 1f - MathF.Exp(-energy / 6000f); if (struck.Owner.Kind == EntityKind.StructureComponent) _ctx.Structures?.ApplyImpact(struck.Owner.Id, struck.Owner.Sub, struck.Point, struck.Normal * (-PodMotion.Mass * hit), energy, new EntityRef(EntityKind.Probe, State.Id), why); }
            if (_movedEvent == 0 && (moved > 1f || !_body.Upright)) { State.Status = ProbeStatus.Displaced; _movedAt = moved; _movedEvent = Displaced(moved, why, null); why = _movedEvent; }
            if (!_windBroken && _body.TiltDeg > 75f) { _windBroken = true; Failed("mast broken when it went over", _moverCause, _moverSource, why); }
            if (State.Health <= 0f) { Destroy("Broken up as it tumbled.", _moverCause, _moverSource, why); return; } if (_body.Moving) return;
            // At rest again. If it went much farther than when it was first reported, say where it ended up.
            Surroundings(time); if (_movedEvent != 0 && moved > _movedAt + 5f) { Displaced(moved, _movedEvent, "came to rest"); _movedAt = moved; }
        }
        int Displaced(float moved, int cause, string note) => _ctx.Events.Add(new SimEvent { Type = SimEventType.ProbeDisplaced, Cause = _moverCause, Subject = new EntityRef(EntityKind.Probe, State.Id), Source = _moverSource, CauseId = cause, Position = _body.Pose.Position, Value0 = _moverWind, Value1 = moved, Note = note });

        void Failed(string what, CauseKind cause, EntityRef by, int causeEvent) => _ctx.Events.Add(new SimEvent { Type = SimEventType.SensorFailed, Cause = cause, Subject = new EntityRef(EntityKind.Probe, State.Id), Source = by, CauseId = causeEvent, Position = _body.Pose.Position, Value0 = MathF.Max(0f, State.Health), Note = what });
        public void Destroy(string note, CauseKind cause, EntityRef by, int causeEvent)
        {
            State.Health = 0f; State.Status = ProbeStatus.Destroyed; State.FailReason = note; State.Signal = 0f; State.CameraLive = false; State.Latest.Flags |= SampleFlags.Stale; State.Pose = _body.Pose; _linkUp = false; Failed(note, cause, by, causeEvent);
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode n)
        {
            ProbeState s = State; n.Set("id", s.Id).Set("status", (int)s.Status).Set("p", s.Pose.Position).Set("q", s.Pose.Rotation).Set("vehicle", s.Vehicle).Set("slot", s.Slot).Set("deployedAt", s.DeployedAt).Set("battery", s.Battery).Set("signal", s.Signal).Set("health", s.Health).Set("camera", s.CameraLive).Set("fail", s.FailReason);
            n.Set("peak", s.PeakGust).Set("peakFrom", s.PeakGustFromDeg).Set("peakAt", s.PeakGustTime).Set("min", s.MinPressure).Set("minAt", s.MinPressureTime).Set("base", s.BaselinePressure).Set("deployEvent", s.DeployEvent); SampleCodec.Save(n, "latest", s.Latest); SampleCodec.Save(n, "good", s.LastGood); SampleCodec.Save(n, "log", s.Log); SampleCodec.Save(n, "unsent", _unsent, _sent);
            _head.Save(n.Object("head")); _body.Save(n.Object("body")); n.Set("rng", _rng).SetFloats("history", _history).Set("historyCount", _historyCount).Set("home", _home).Set("count", _count).Set("fallLevel", _fallLevel).Set("lostEvent", _lostEvent).Set("movedEvent", _movedEvent).Set("baselineCount", _baselineCount).Set("peakVortex", _peakVortex).Set("hitCursor", _hitCursor);
            n.Set("windBroken", _windBroken).Set("portWet", _portWet).Set("linkUp", _linkUp).Set("viaRelay", _viaRelay).Set("weakRelay", _weakRelay).Set("memoryLost", _memoryLost).Set("peakOpen", _peakOpen).Set("peak1At", _peak1Time).Set("fastUntil", _fastUntil).Set("weakSince", _weakSince).Set("placedAt", _placedAt).Set("linkReason", _linkReason);
            n.SetFloats("numbers", new[] { _peak1, _peak1From, _announced, _crop, _wake, _fade, _quality, _dose, _toughness, _baselineSum, _movedAt, _quietFor, _moverWind }); var hits = n.Array_("hits"); foreach (int h in _hits) hits.Add(h);
            n.Set("origin", _origin).Set("gust", _gust).Set("moverSource", _moverSource).Set("moverCause", (int)_moverCause).Set("moverEvent", _moverEvent).Set("groundNormal", _ground.Normal).SetFloats("ground", new[] { _ground.Height, (float)_ground.Surface, _ground.Wetness, _ground.WaterDepth, _ground.SoilMoisture });
            n.Set("airWind", _air.Wind).SetFloats("air", new[] { _air.Density, _air.VortexSpeed, _air.DominantVortex });
        }
        public void Load(SaveNode n)
        {
            ProbeState s = State; s.Status = (ProbeStatus)n.GetInt("status"); s.Pose = new Pose3(n.GetVec3("p"), n.GetQuat("q")); s.Vehicle = n.GetInt("vehicle", -1); s.Slot = n.GetInt("slot", -1); s.DeployedAt = n.GetDouble("deployedAt"); s.Battery = n.GetFloat("battery"); s.Signal = n.GetFloat("signal"); s.Health = n.GetFloat("health"); s.CameraLive = n.GetBool("camera"); s.FailReason = n.GetString("fail");
            s.PeakGust = n.GetFloat("peak"); s.PeakGustFromDeg = n.GetFloat("peakFrom"); s.PeakGustTime = n.GetDouble("peakAt"); s.MinPressure = n.GetFloat("min"); s.MinPressureTime = n.GetDouble("minAt"); s.BaselinePressure = n.GetFloat("base"); s.DeployEvent = n.GetInt("deployEvent"); s.Latest = SampleCodec.Load(n, "latest"); s.LastGood = SampleCodec.Load(n, "good"); SampleCodec.Load(n, "log", s.Log); SampleCodec.Load(n, "unsent", _unsent); _sent = 0;
            _head.Load(n["head"]); _body.Load(n["body"]); n.GetRandom("rng", _rng); float[] history = n.GetFloats("history"); if (history != null) Array.Copy(history, _history, Math.Min(history.Length, HistoryLength)); _historyCount = n.GetInt("historyCount"); _home = n.GetInt("home"); _count = n.GetInt("count"); _fallLevel = MathX.Clamp(n.GetInt("fallLevel"), 0, Falls.Length); _lostEvent = n.GetInt("lostEvent"); _movedEvent = n.GetInt("movedEvent"); _baselineCount = n.GetInt("baselineCount"); _peakVortex = n.GetInt("peakVortex"); _hitCursor = n.GetInt("hitCursor");
            _windBroken = n.GetBool("windBroken"); _portWet = n.GetBool("portWet"); _linkUp = n.GetBool("linkUp"); _viaRelay = n.GetBool("viaRelay"); _weakRelay = n.GetBool("weakRelay"); _memoryLost = n.GetBool("memoryLost"); _peakOpen = n.GetBool("peakOpen"); _peak1Time = n.GetDouble("peak1At"); _fastUntil = n.GetDouble("fastUntil"); _weakSince = n.GetDouble("weakSince", -1.0); _placedAt = n.GetDouble("placedAt"); _linkReason = n.GetString("linkReason");
            float[] v = n.GetFloats("numbers"); if (v != null && v.Length >= 13) { _peak1 = v[0]; _peak1From = v[1]; _announced = v[2]; _crop = v[3]; _wake = v[4]; _fade = v[5]; _quality = v[6]; _dose = v[7]; _toughness = v[8]; _baselineSum = v[9]; _movedAt = v[10]; _quietFor = v[11]; _moverWind = v[12]; } SaveNode hits = n["hits"]; for (int i = 0; i < _hits.Length; i++) _hits[i] = i < hits.Count ? hits[i].AsInt : 0;
            _origin = n.GetVec3("origin"); _gust = n.GetVec2("gust"); _moverSource = n.GetEntity("moverSource"); _moverCause = (CauseKind)n.GetInt("moverCause"); _moverEvent = n.GetInt("moverEvent"); float[] g = n.GetFloats("ground"); if (g != null && g.Length >= 5) _ground = new GroundHit { Normal = n.GetVec3("groundNormal", Vec3.Up), Height = g[0], Surface = (SurfaceType)(int)g[1], Wetness = g[2], WaterDepth = g[3], SoilMoisture = g[4] };
            float[] a = n.GetFloats("air"); _air = new AtmosphereSample { Wind = n.GetVec3("airWind") }; if (a != null && a.Length >= 3) { _air.Density = a[0]; _air.VortexSpeed = a[1]; _air.DominantVortex = (int)a[2]; }
        }
    }

    /// <summary>More about a probe than the shared state carries, for the equipment sheet, the payout and the review.</summary>
    public struct ProbeDetail
    {
        /// <summary>Highest one-second wind of this deployment, m/s, where it came from and when. The three-second gust in the shared state is the one surveys quote.</summary>
        public float PeakGust1s, PeakGust1sFromDeg; public double PeakGust1sTime;
        /// <summary>Baseline minus lowest pressure, Pa; metres it was moved; degrees off level; how good the spot was when it was set down, 0..1; hours of battery left at the present drain.</summary>
        public float PressureFall, Moved, TiltDeg, PlacementQuality, BatteryHours;
        /// <summary>Records still only in the pod's memory, and records received.</summary>
        public int Unsent, Received; public bool WindSensorOk, PressureOk, SignalUp;
        /// <summary>Why there is no signal, or null.</summary>
        public string LinkNote;
    }
}
