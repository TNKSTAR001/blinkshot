using System;

namespace PrairieStatic.Sim
{
    /// <summary>Where a storm reports what just happened. Null while history is being rebuilt after a load, so nothing is logged twice.</summary>
    internal interface IStormLog
    {
        int Raise(SimEventType type, StormCellModel cell, Vec2 at, CauseKind cause, EntityRef source, int causeId, float value0, float value1, string note);
        /// <summary>Event that records a vortex reaching the ground, 0 when unknown.</summary>
        int TouchdownOf(int vortexId);
    }

    /// <summary>
    /// One storm as a small set of coupled quantities stepped at 10 Hz. Nothing here is scheduled: phases, wall cloud, collapse and
    /// re-formation are read off the quantities.
    ///
    ///   organisation -> updraft -> precipitation -> cold pool -> baroclinic (streamwise) vorticity supply
    ///   updraft x supply -> low-level vorticity, growing by stretching up to what the supply can sustain
    ///   low-level vorticity + precipitation -> rear-flank downdraft. Mild RFD air sharpens convergence and speeds the last stage of growth;
    ///   cold RFD air undercuts the updraft and kills it (Markowski et al. 2002).
    ///   RFD air wraps round the centre. Once it has closed the ring the centre is cut off (occlusion), decays while drifting to the left rear, and a new
    ///   centre forms where the gust front meets the inflow again.
    /// </summary>
    internal sealed class StormCellModel
    {
        public const float Dt = 0.1f;
        /// <summary>Low-level vorticity a strong storm sustains, 1/s. Used to normalise.</summary>
        const float RefVorticity = 0.02f;
        /// <summary>How long the RFD-assisted last stage of tightening takes, s (twice as long in dry storms with little rear-flank air). The slow stage before it is stretched or squeezed to honour CyclePeak.</summary>
        const float FastStage = 105f;

        // ---- identity, rebuilt from the definition and seed
        public readonly int Id; public readonly uint Seed; public readonly StormMode Mode; readonly StormSeedDef _def; readonly StormEnvironment _env; readonly SimRandom _rng;
        readonly float _vigour, _supplyTrait, _chill, _growth, _wetness, _speedTrait, _turnTrait, _sizeTrait; readonly uint _noise; readonly bool _supercell;

        // ---- evolving state
        int _steps; Vec2 _position, _motion; float _organisation, _updraft, _precip, _coldPool, _supply, _vorticity, _rfd, _undercut, _wrap, _occlusion, _circulation, _mesoRadius, _wall, _peakVorticity;
        double _mesoPhase; Spring1 _offsetX, _offsetZ; bool _occluding, _renewing, _fading; float _occludedFor, _cycleSupply = 1f, _cycleChill = 1f, _nextChill = 1f; int _cycle;
        float _feed, _shake; float _gapWait, _gapAge, _gapLength, _gapDepth, _surgeWait, _surgeAge, _surgeLength, _surgeSize; Burst _b0, _b1, _b2;
        StormPhase _phase; float _phaseFor; int _phaseEvent, _tightEvent; bool _tight, _wallShown, _tornadoSinceTight, _split; int _absorbedBy;

        struct Burst { public float X, Z, VX, VZ, Age, Life, Peak, Size; public bool Active => Life > 0f && Age < Life; }

        public StormCellModel(int id, StormSeedDef def, StormEnvironment env, SimRandom rng, string tornadoProfile)
        {
            Id = id; _def = Clean(def); _env = env; _rng = rng; Mode = _def.Mode; Seed = rng.NextUInt(); _noise = rng.NextUInt(); _supercell = Mode <= StormMode.HighPrecipitation;
            // Two storms in the same air differ. These are the reasons, drawn once.
            _vigour = MathX.Clamp(rng.Gaussian(1f, 0.05f), 0.85f, 1.12f); _supplyTrait = MathX.Clamp(rng.Gaussian(1f, 0.15f), 0.6f, 1.3f); _growth = MathX.Clamp(rng.LogNormal(1f, 0.08f), 0.82f, 1.22f);
            _wetness = MathX.Clamp(rng.Gaussian(1f, 0.10f), 0.75f, 1.25f); _speedTrait = MathX.Clamp(rng.Gaussian(1f, 0.02f), 0.95f, 1.05f); _turnTrait = MathX.Clamp(rng.Gaussian(0f, 1.6f), -4f, 4f) * MathX.Deg2Rad; _sizeTrait = MathX.Clamp(rng.Gaussian(1f, 0.08f), 0.82f, 1.2f);
            // Rear-flank temperature deficit is the least predictable ingredient, and the one that most often decides between a tornado and a bust.
            float median = Mode == StormMode.LowPrecipitation ? 2.3f : Mode == StormMode.HighPrecipitation ? 3.9f : 3.3f; _chill = MathX.Clamp(rng.LogNormal(median, 0.30f) * env.DownfallChill, 1.2f, 9f);
            BiasTowardProfile(tornadoProfile, ref _supplyTrait, ref _chill);
            _gapWait = rng.Range(15f, 60f); _surgeWait = rng.Range(40f, 160f);
            Begin();
        }

        /// <summary>A copy with authored numbers brought into a range the equations can live with.</summary>
        static StormSeedDef Clean(StormSeedDef d) => new StormSeedDef
        {
            Position = d.Position.SqrLength < 1e12f ? d.Position : Vec2.Zero, Motion = d.Motion.Length < 60f ? d.Motion : Vec2.Zero, // both tests also reject NaN
            Mode = d.Mode <= StormMode.SquallLine ? d.Mode : StormMode.Classic, Age = InRange(d.Age, 0f, 36000f, 0f), Intensity = InRange(d.Intensity, 0.02f, 1f, 0.6f),
            Lifetime = InRange(d.Lifetime, 600f, 36000f, 4800f), UpdraftRadius = InRange(d.UpdraftRadius, 600f, 7000f, 2600f), Seed = d.Seed, CyclePeak = InRange(d.CyclePeak, 60f, 7200f, 480f)
        };
        static float InRange(float v, float lo, float hi, float otherwise) => float.IsNaN(v) ? otherwise : MathX.Clamp(v, lo, hi);

        /// <summary>Scenario options may ask for a named kind of tornado. That only shifts ingredients; the same equations still decide.</summary>
        static void BiasTowardProfile(string profile, ref float supply, ref float chill)
        {
            switch (profile)
            {
                case "multiple-vortex": case "satellite": supply = MathF.Max(supply, 1.12f); chill = MathF.Min(chill, 3.2f); break;
                case "horizontal": case "gap": supply = MathF.Max(supply, 1.0f); chill = MathF.Min(chill, 3.6f); break;
                case "elevated": supply = MathX.Clamp(supply, 0.7f, 0.8f); chill = MathX.Clamp(chill, 3.6f, 4.4f); break;
                case "none": supply = MathF.Min(supply, 0.55f); chill = MathF.Max(chill, 5.5f); break;
            }
        }

        /// <summary>Starts in balance at the authored intensity, so the first seconds show a storm in progress and not one spinning up.</summary>
        void Begin()
        {
            float i = _def.Intensity; _organisation = i; _updraft = i; _precip = MathX.Clamp(i * MathX.SmoothStep(0.05f, 0.5f, i) * 1.3f, 0f, 1f) * PrecipScale(); _coldPool = _precip * 0.9f;
            _supply = SupplyTarget(); _vorticity = Floor(); _rfd = 0.2f * i * RfdScale(); _wrap = 0.10f; _mesoRadius = MesoRadiusTarget(); _circulation = CirculationTarget(); _phase = StormPhase.Towering; _phase = Classify(0, 1f); _phaseFor = 60f;
            _motion = MotionTarget(); Vec2 o = OffsetTarget(); _offsetX = new Spring1(o.X); _offsetZ = new Spring1(o.Y);
            // The authored position is where the low-level circulation is, because that is what a scenario author aims for on the map.
            _position = _def.Position - o; _wall = WallTarget();
        }

        // ---------------------------------------------------------------- parts of the balance

        float Seconds => _steps * Dt; float Age => _def.Age + Seconds;
        float PrecipScale() => _wetness * (Mode == StormMode.LowPrecipitation ? 0.42f : Mode == StormMode.HighPrecipitation ? 1.15f : 1f);
        float RfdScale() => Mode == StormMode.LowPrecipitation ? 0.8f : _supercell ? 1f : 0.25f;
        float RotationScale() => _supercell ? 1f : Mode == StormMode.Multicell ? 0.35f : 0.22f;
        float Norm => _vorticity / RefVorticity;
        float Ageing() => 1f - MathX.SmoothStep(0.80f, 1.10f, Age / _def.Lifetime);
        float CoreCooling() => _env.CoreCooling * (0.45f + 0.55f * MathX.Saturate(_coldPool)) * (Mode == StormMode.LowPrecipitation ? 0.75f : 1f);
        float RfdCooling() => _chill * _cycleChill * (0.55f + 0.45f * _rfd) * (0.75f + 0.25f * MathF.Min(1.2f, _precip));
        /// <summary>Vorticity generated along the forward-flank boundary: needs a cold pool, but one that is too cold for the inflow runs away from the updraft.</summary>
        float SupplyTarget()
        {
            float x = CoreCooling() / 8f, boundary = x * MathF.Exp(1f - x) * MathX.Saturate(1.3f * _coldPool);
            float ambient = Mode == StormMode.LowPrecipitation ? 0.68f : 0.45f; // dry storms live off the shear in the inflow, wet ones off their own outflow boundary
            return _supplyTrait * _cycleSupply * RotationScale() * MathF.Sqrt(_env.LowHelicity) * (ambient + (1f - ambient) * boundary) * MathF.Min(1.1f, 0.35f + 0.75f * _updraft) * (1f - 0.5f * _undercut) * (1f - _occlusion);
        }
        /// <summary>Rotation present from tilting alone, before any stretching.</summary>
        float Floor() => 0.0034f * _supply;
        /// <summary>
        /// What the present supply can sustain. The dependence is steep: air that made its rotation in outflow is heavy and only gets stretched if the low-level mesocyclone is
        /// strong enough to lift it (Markowski and Richardson 2014), so two storms with slightly different supply can end up as a tornado and a bust. High cloud bases and
        /// undercutting outflow lower it further.
        /// </summary>
        float Ceiling() => MathF.Max(1e-4f, 0.0275f * _supply * (0.30f + 0.70f * MathX.SmoothStep(0.55f, 0.98f, _supply)) * (0.35f + 0.65f * _env.LowBase) * (1f - 0.65f * _undercut));
        float CirculationTarget() => 41000f * RotationScale() * _organisation * MathF.Sqrt(_env.DeepHelicity) * (1f - 0.18f * _occlusion);
        float MesoRadiusTarget() => MathX.Lerp(1980f, 1270f, MathX.SmoothStep(0.15f, 0.95f, Norm)) * _sizeTrait;
        float WallTarget() => MathX.SmoothStep(0.28f, 0.62f, Norm) * (1f - 0.85f * _occlusion) * MathX.SmoothStep(0.35f, 0.7f, _updraft) * (0.55f + 0.45f * _env.LowBase);

        float MotionBearing => MathX.Bearing(BaseMotion()); Vec2 BaseMotion() => _def.Motion.SqrLength > 0.25f ? _def.Motion : _env.RightMover.SqrLength > 0.25f ? _env.RightMover : new Vec2(12.6f, 3.4f);
        Vec2 MotionTarget()
        {
            // Rotating storms lean to the right of the mean wind and slow a little as they tighten.
            Vec2 b = BaseMotion(); float rot = MathX.SmoothStep(0.3f, 1f, Norm), t = Seconds, turn = _turnTrait + 2.5f * MathX.Deg2Rad * rot; Vec2 w = SimNoise.Wander2(t / 170.0, _noise ^ 0x51u) * 0.9f;
            return MathX.FromBearing(MathX.Bearing(b) + turn) * (b.Length * _speedTrait * (1f - 0.05f * rot)) + w;
        }
        /// <summary>Low-level centre relative to the updraft: right rear of the updraft, or carried to the left rear once occluded.</summary>
        Vec2 OffsetTarget()
        {
            float b = MotionBearing, r = _def.UpdraftRadius * _sizeTrait; Vec2 o = MathX.FromBearing(b + 118f * MathX.Deg2Rad) * (0.30f * r) + SimNoise.Wander2(Seconds / 95.0, _noise ^ 0xA7u) * 130f;
            return _occluding ? o + MathX.FromBearing(b + 218f * MathX.Deg2Rad) * (1350f * MathX.SmoothStep(0f, 150f, _occludedFor)) : o;
        }

        // ---------------------------------------------------------------- step

        /// <param name="tornado">Id of a tornado from this storm that is on the ground, 0 for none, as of the last tick.</param>
        public void Step(int tornado, IStormLog log)
        {
            _steps++; float dt = Dt, t = Seconds;

            // Organisation climbs toward what the environment allows and falls away with age or when a neighbour swallows the inflow.
            float potential = _env.Organisation * _vigour * Ageing(); if (Mode == StormMode.Multicell) potential *= 0.80f + 0.20f * MathF.Sin(MathX.TwoPi * (t / 860f + SimRandom.Value01(_noise, 3)));
            if (_absorbedBy != 0) potential = 0f; _fading = potential < _organisation; _organisation += (potential - _organisation) * MathX.Approach(dt, _absorbedBy != 0 ? 55f : potential > _organisation ? 560f : 620f);
            if (_feed > 0f) { float g = _feed * MathX.Approach(dt, 45f); _feed -= g; _precip = MathF.Min(1.2f, _precip + 0.18f * g); _organisation = MathF.Min(1f, _organisation + 0.08f * g); }
            float pulse = 1f + 0.09f * SimNoise.Time1(t / 110.0, _noise ^ 0x33u); _updraft += (_organisation * pulse * (1f - 0.22f * _occlusion - 0.30f * _undercut) - _updraft) * MathX.Approach(dt, 120f); _updraft = MathX.Clamp(_updraft, 0f, 1.2f);
            _precip += (MathF.Min(1.15f, _updraft * 1.15f) * PrecipScale() - _precip) * MathX.Approach(dt, 430f); _coldPool += (_precip - _coldPool) * MathX.Approach(dt, 420f);
            _supply += (SupplyTarget() - _supply) * MathX.Approach(dt, _occluding ? 70f : 170f); if (_shake != 0f) { float g = _shake * MathX.Approach(dt, 30f); _shake -= g; _supply *= 1f + g; }

            // Rear-flank downdraft: always a little, much more once low-level rotation drags air down around it. Internal surges come and go.
            float surge = StepSurge(dt), drive = MathX.SmoothStep(0.30f, 0.78f, Norm), wet = 0.6f + 0.4f * MathF.Min(1.1f, _precip);
            float rfdTarget = MathX.Saturate((0.20f * _organisation + 0.78f * drive + (tornado != 0 ? 0.06f : 0f)) * wet * RfdScale() + surge * (0.25f + 0.75f * drive)); _rfd += (rfdTarget - _rfd) * MathX.Approach(dt, rfdTarget > _rfd ? 45f : 120f);
            _cycleChill += (_nextChill - _cycleChill) * MathX.Approach(dt, 60f); float cooling = RfdCooling(); _undercut += (MathX.SmoothStep(3.2f, 5.3f, cooling) * MathX.SmoothStep(0.25f, 0.7f, _rfd) - _undercut) * MathX.Approach(dt, 75f);

            // Stretching. The slow stage is tuned by the scenario's CyclePeak; the last stage is quick because mild RFD air converges on the centre.
            float assist = _rfd * (1f - MathX.SmoothStep(3.0f, 5.0f, cooling)), slow = MathX.Clamp(SlowStageGain / MathF.Max(60f, _def.CyclePeak - (Mode == StormMode.LowPrecipitation ? 2f : 1f) * FastStage), 0.0025f, 0.02f); if (_cycle > 0) slow = MathX.Clamp(slow, 0.0040f, 0.0085f);
            float stretch = slow * _growth * MathF.Min(1.15f, _updraft / 0.75f) * (1f + 5.5f * assist * drive) * (1f - _undercut) * (1f - _occlusion);
            float gust = 1f + 0.16f * SimNoise.Time1(t / 48.0, _noise ^ 0x77u), ceiling = Ceiling() * gust, floor = Floor();
            float dz = stretch * _vorticity * (1f - _vorticity / ceiling) + MathF.Max(0f, floor - _vorticity) * 0.02f - _vorticity * (_occlusion / 85f + _undercut / 130f); _vorticity = MathX.Clamp(_vorticity + dz * dt, 0f, 0.05f);

            StepOcclusion(dt, cooling, drive);
            float circulation = CirculationTarget(), radius = MesoRadiusTarget(); _circulation += (circulation - _circulation) * MathX.Approach(dt, 150f); _mesoRadius += (radius - _mesoRadius) * MathX.Approach(dt, 35f); _mesoPhase += MesoVmax / _mesoRadius * dt;
            _wall += (WallTarget() - _wall) * MathX.Approach(dt, 45f);

            Vec2 m = MotionTarget(), before = _motion; _motion += (m - _motion) * MathX.Approach(dt, 40f); _position += (before + _motion) * (0.5f * dt);
            // A critically damped follower keeps the centre's velocity continuous when a new centre takes over: the jump becomes a glide of about 100 s at low vorticity.
            Vec2 o = OffsetTarget(); _offsetX.Step(o.X, 0.045f, 1f, dt); _offsetZ.Step(o.Y, 0.045f, 1f, dt);
            StepHook(dt); StepBursts(dt, log); StepPhase(dt, tornado, log);
        }
        /// <summary>e-foldings of the slow growth stage, fitted so a nominal storm reaches 90 % of its peak at CyclePeak.</summary>
        const float SlowStageGain = 2.2f;

        float MesoVmax => _circulation / _mesoRadius;

        void StepOcclusion(float dt, float cooling, float drive)
        {
            if (_occluding)
            {
                _occludedFor += dt; _occlusion += (1f - _occlusion) * MathX.Approach(dt, 45f); if (_occludedFor < 100f || _vorticity > 0.35f * RefVorticity) return;
                // The old centre is spent and its outflow no longer blocks the inflow: a new centre starts where the gust front meets warm air again, with ingredients that are related to the first but not the same.
                _occluding = false; _renewing = true; _cycle++; _peakVorticity = 0f; _cycleSupply = MathX.Clamp(_rng.Gaussian(0.96f, 0.10f), 0.7f, 1.2f); _nextChill = MathX.Clamp(_rng.LogNormal(1f, 0.2f), 0.65f, 1.5f); return;
            }
            _occlusion += (0f - _occlusion) * MathX.Approach(dt, 45f); if (_renewing) { _wrap += (0.12f - _wrap) * MathX.Approach(dt, 45f); if (_wrap < 0.2f) _renewing = false; return; }
            // Outflow air travels round the centre at a rate set by its own speed and by the rotation that carries it. Air cold enough to undercut the updraft does not follow it round:
            // it surges straight across the inflow and cuts the centre off within a couple of minutes, which is how most promising storms fail.
            _wrap += (_rfd * (0.55f + 0.10f * cooling) * (0.25f + 0.75f * drive) * 0.0056f + 0.011f * _undercut - _wrap * 0.0006f) * dt; _wrap = MathX.Clamp(_wrap, 0.05f, 1.05f); if (_wrap >= 1f) { _occluding = true; _occludedFor = 0f; }
        }

        float StepSurge(float dt)
        {
            _surgeWait -= dt; if (_surgeWait <= 0f) { _surgeAge = 0f; _surgeLength = _rng.Range(45f, 100f); _surgeSize = _rng.Range(0.12f, 0.38f); _surgeWait = _surgeLength + _rng.Range(50f, 170f); }
            if (_surgeLength <= 0f || _surgeAge >= _surgeLength) return 0f; _surgeAge += dt; float s = MathF.Sin(MathX.Pi * MathX.Saturate(_surgeAge / _surgeLength)); return _surgeSize * s * s;
        }
        /// <summary>Rain curtains part for a few seconds at a time.</summary>
        void StepHook(float dt)
        {
            _gapWait -= dt; if (_gapWait <= 0f) { _gapAge = 0f; _gapLength = _rng.Range(7f, 17f); _gapDepth = _rng.Range(0.55f, 0.96f); _gapWait = _gapLength + _rng.Range(18f, 75f); }
            if (_gapAge < _gapLength) _gapAge += dt;
        }
        float Gap() { if (_gapLength <= 0f || _gapAge >= _gapLength) return 0f; float s = MathF.Sin(MathX.Pi * _gapAge / _gapLength); return _gapDepth * MathF.Min(1f, 1.35f * s * s); }

        // ---------------------------------------------------------------- downbursts

        void StepBursts(float dt, IStormLog log)
        {
            StepBurst(ref _b0, dt); StepBurst(ref _b1, dt); StepBurst(ref _b2, dt);
            // Water-loaded cores collapse in pulses, more often in pulse-type storms than in steady supercells.
            float perSecond = _precip * _updraft / (Mode switch { StormMode.LowPrecipitation => 700f, StormMode.HighPrecipitation => 240f, StormMode.Multicell => 170f, StormMode.SquallLine => 150f, _ => 290f }); if (!_rng.Chance(perSecond * dt)) return;
            float x = _rng.Gaussian() * 0.30f, z = _rng.Gaussian() * 0.35f, life = _rng.Range(210f, 380f), peak = _rng.Range(11f, 21f) * MathX.Clamp(0.6f + 0.5f * _precip, 0.6f, 1.2f), size = _rng.Range(750f, 1350f);
            Geometry(out Vec2 core, out float bearing, out float half, out float width); Vec2 a = MathX.FromBearing(bearing), l = new Vec2(-a.Y, a.X), at = _position + core + a * ((-0.18f + x) * half) + l * ((-0.05f + z) * width);
            var b = new Burst { X = at.X, Z = at.Y, VX = _motion.X * 0.75f, VZ = _motion.Y * 0.75f, Life = life, Peak = peak, Size = size };
            if (!_b0.Active) _b0 = b; else if (!_b1.Active) _b1 = b; else if (!_b2.Active) _b2 = b; else return;
            log?.Raise(SimEventType.DownburstStarted, this, at, CauseKind.Wind, new EntityRef(EntityKind.StormCell, Id), _phaseEvent, peak + GustSpeed() * 0.5f, size, "wet downburst in the core");
        }
        static void StepBurst(ref Burst b, float dt) { if (!b.Active) { b = default; return; } b.Age += dt; b.X += b.VX * dt; b.Z += b.VZ * dt; }
        static DownburstState Sample(in Burst b)
        {
            if (!(b.Life > 0f)) return default; float k = MathX.Saturate(b.Age / b.Life), rise = MathX.SmoothStep(0f, 0.28f, k), fade = 1f - MathX.SmoothStep(0.5f, 1f, k);
            return new DownburstState { X = b.X, Z = b.Z, Radius = b.Size * (0.55f + 1.9f * k), Speed = b.Peak * rise * fade };
        }

        // ---------------------------------------------------------------- phase and events

        /// <summary>Names the state from its quantities. Thresholds are a little lower to stay in a phase than to enter it.</summary>
        StormPhase Classify(int tornado, float ageing)
        {
            float hold = 0.88f; bool In(StormPhase p) => _phase == p;
            if (_organisation < 0.035f && _fading) return StormPhase.Dissipated;
            if (_absorbedBy != 0 || (ageing < 0.75f && _organisation < 0.62f) || (_organisation < 0.30f && _precip > 1.35f * _organisation && Age > 1500f)) return StormPhase.Weakening;
            if (_occluding) return StormPhase.Occluding; if (tornado != 0) return StormPhase.Tornadic;
            if (_wall > (In(StormPhase.WallCloud) || In(StormPhase.Tornadic) ? 0.5f * hold : 0.5f)) return StormPhase.WallCloud;
            if (_supercell && MesoVmax > (In(StormPhase.Mesocyclone) || In(StormPhase.WallCloud) ? 13.5f : 15f)) return StormPhase.Mesocyclone;
            return _organisation > (In(StormPhase.Organizing) ? 0.22f : 0.26f) ? StormPhase.Organizing : StormPhase.Towering;
        }

        void StepPhase(float dt, int tornado, IStormLog log)
        {
            _phaseFor += dt; var self = new EntityRef(EntityKind.StormCell, Id); Vec2 centre = _position + new Vec2(_offsetX.Value, _offsetZ.Value); StormPhase next = Classify(tornado, Ageing());
            if (next != _phase && (_phaseFor > 8f || next == StormPhase.Tornadic || next == StormPhase.Dissipated))
            {
                EntityRef source = next == StormPhase.Tornadic ? new EntityRef(EntityKind.Vortex, tornado) : _absorbedBy != 0 ? new EntityRef(EntityKind.StormCell, _absorbedBy) : self;
                if (log != null)
                {
                    int cause = next == StormPhase.Tornadic ? log.TouchdownOf(tornado) : next == StormPhase.WallCloud && _tightEvent != 0 ? _tightEvent : _phaseEvent; if (cause == 0) cause = _phaseEvent;
                    _phaseEvent = log.Raise(SimEventType.StormPhaseChanged, this, centre, CauseKind.None, source, cause, (float)next, (float)_phase, Describe(next));
                }
                _phase = next; _phaseFor = 0f;
            }

            _peakVorticity = MathF.Max(_peakVorticity, _vorticity);
            if (!_tight && _supercell && MesoVmax > 18.5f && Norm > 0.42f && !_occluding)
            {
                _tight = true; _tornadoSinceTight = false; _peakVorticity = _vorticity; if (log != null) _tightEvent = log.Raise(SimEventType.MesocycloneTightened, this, centre, CauseKind.None, self, _phaseEvent, MesoVmax, _vorticity, "rotation tightening near cloud base");
            }
            if (_tight)
            {
                if (tornado != 0) _tornadoSinceTight = true;
                if (_vorticity < 0.55f * _peakVorticity && tornado == 0)
                {
                    if (!_tornadoSinceTight && log != null) RaiseCollapse(log, centre, self);
                    _tight = false; _peakVorticity = 0f;
                }
            }
            bool wall = _wall > (_wallShown ? 0.30f : 0.5f); if (wall && !_wallShown) log?.Raise(SimEventType.WallCloudFormed, this, centre, CauseKind.None, self, _tightEvent != 0 ? _tightEvent : _phaseEvent, WallDepth(), WallRadius(), "rain-cooled inflow condensing below the base"); _wallShown = wall;
        }
        void RaiseCollapse(IStormLog log, Vec2 centre, EntityRef self) =>
            log.Raise(SimEventType.RotationCollapsed, this, centre, CauseKind.None, self, _tightEvent, MesoVmax, _undercut, _undercut > 0.3f ? "cold outflow undercut the updraft" : _occluding ? "wrapped in outflow before it could tighten" : "supply of rotation ran short");
        static string Describe(StormPhase p) => p switch
        {
            StormPhase.Towering => "young tower", StormPhase.Organizing => "updraft organising", StormPhase.Mesocyclone => "persistent rotation aloft", StormPhase.WallCloud => "lowered rotating base", StormPhase.Tornadic => "circulation on the ground",
            StormPhase.Occluding => "outflow has wrapped round the old centre", StormPhase.Weakening => "losing its inflow", _ => "storm has dissipated"
        };

        // ---------------------------------------------------------------- what everyone else sees

        float WallRadius() => 330f + 0.36f * _mesoRadius; float WallDepth() => 130f + 230f * MathX.Saturate(Norm); float GustSpeed() => 7.5f + 1.05f * CoreCooling() * (0.4f + 0.6f * _coldPool);

        void Geometry(out Vec2 offset, out float bearing, out float halfLength, out float halfWidth)
        {
            float motion = MotionBearing, grow = 0.70f + 0.34f * MathF.Min(1.15f, _precip); Vec2 carry = _env.SteeringWind - BaseMotion(); float drift = carry.SqrLength > 4f ? MathX.Bearing(carry) : motion;
            // Hydrometeors leave the tower with the storm-relative wind at 3-8 km; keep that within 40 degrees of the storm's own heading so odd hodographs stay sane.
            bearing = motion + MathX.Clamp(MathX.DeltaAngle(motion, drift), -40f * MathX.Deg2Rad, 25f * MathX.Deg2Rad); float left = 21f * MathX.Deg2Rad, away = 8000f;
            switch (Mode)
            {
                case StormMode.LowPrecipitation: halfLength = 4600f; halfWidth = 1900f; away = 6700f; break;
                case StormMode.HighPrecipitation: halfLength = 7600f; halfWidth = 3900f; away = 6900f; left = 31f * MathX.Deg2Rad; break;
                case StormMode.Multicell: halfLength = 4200f; halfWidth = 3000f; away = 3300f; left = 0f; break;
                case StormMode.SquallLine: bearing = motion - MathX.HalfPi; halfLength = 15000f; halfWidth = 3600f; away = 3300f; left = MathX.HalfPi; break; // axis across the motion, rain behind the leading updrafts
                default: halfLength = 7000f; halfWidth = 3000f; break;
            }
            halfLength *= grow * _sizeTrait; halfWidth *= grow * _sizeTrait; offset = MathX.FromBearing(bearing - left) * (away * (0.86f + 0.14f * grow) * _sizeTrait);
        }

        public void Snapshot(out CellSnapshot r)
        {
            r = default; ref StormCellState s = ref r.S; float motion = MotionBearing, wrap = MathX.Saturate(_wrap), show = MathX.SmoothStep(0.02f, 0.18f, _organisation), cooling = RfdCooling(); const float deg = MathX.Deg2Rad;
            s.Id = Id; s.Seed = Seed; s.Mode = Mode; s.Phase = _phase; s.Age = Age; s.Position = _position; s.Motion = _motion; s.Intensity = MathF.Min(1f, _organisation);

            float mature = Age + 2600f * MathX.Saturate(_def.Intensity), up = MathF.Min(1.1f, _updraft); s.BaseHeight = _env.BaseHeight - 40f * MathX.Saturate(_supply) + (Mode == StormMode.LowPrecipitation ? 90f : 0f); s.UpdraftRadius = _def.UpdraftRadius * _sizeTrait * (0.72f + 0.36f * up);
            s.UpdraftSpeed = _env.MaxUpdraft * MathF.Min(1.05f, 0.12f + 0.98f * up) * show; s.TopHeight = MathX.Lerp(_env.BaseHeight + 3000f, _env.TopHeight, MathX.SmoothStep(0.05f, 0.55f, _organisation)); s.Overshoot = 1700f * MathX.SmoothStep(0.45f, 1.05f, up);
            Vec2 lean = _env.SteeringWind - _motion; s.Tilt = lean * (1f / MathF.Max(14f, s.UpdraftSpeed * 0.9f)); if (s.Tilt.SqrLength > 0.49f) s.Tilt = s.Tilt.Normalized * 0.7f;
            Vec2 away = _env.AnvilWind - _motion; float reach = MathF.Min(30000f, 3500f + 0.30f * away.Length * mature); s.AnvilOffset = away.Normalized * (0.62f * reach) + s.Tilt * (s.TopHeight * 0.4f); s.AnvilRadius = MathX.Clamp(6500f + 5.2f * mature, 6500f, 34000f) * (0.35f + 0.65f * MathX.SmoothStep(0.1f, 0.6f, _organisation)); s.AnvilDepth = 700f + 1700f * MathX.Saturate(_organisation);

            s.MesoOffset = new Vec2(_offsetX.Value, _offsetZ.Value); s.MesoRadius = _mesoRadius; s.MesoVmax = MesoVmax; s.MesoPhase = _mesoPhase; s.LowLevelVorticity = _vorticity;
            Geometry(out s.CoreOffset, out float bearing, out s.CoreHalfLength, out s.CoreHalfWidth); s.CoreBearing = MathX.WrapTwoPi(bearing); Vec2 axis = MathX.FromBearing(bearing), centre = s.MesoOffset;
            s.WallCloudOffset = centre; s.WallCloudRadius = WallRadius(); s.WallCloudDepth = WallDepth(); s.WallCloudOpacity = MathX.Saturate(_wall);
            // Rain-cooled air drawn back from the near end of the core condenses on its way in: that ribbon is the tail cloud.
            Vec2 nearCore = s.CoreOffset - axis * (0.55f * s.CoreHalfLength) - centre; s.TailCloudBearing = nearCore.SqrLength > 1f ? MathX.Bearing(nearCore) : s.CoreBearing; float tail = _wall * MathX.SmoothStep(0.45f, 0.95f, _supply) * (1f - 0.7f * _occlusion); s.TailCloudOpacity = tail; s.TailCloudLength = 600f + 1900f * tail;
            Vec2 inflow = _env.InflowWind - _motion; s.InflowBearing = inflow.SqrLength > 1f ? MathX.Bearing(-inflow) : MathX.WrapTwoPi(motion + 50f * deg); s.InflowBandStrength = MathX.SmoothStep(0.4f, 0.85f, _updraft) * (0.45f + 0.55f * MathX.Saturate(_supply)); s.InflowSpeed = 8.5f + 13.5f * MathF.Min(1.05f, _updraft) * (0.72f + 0.28f * MathX.Saturate(Norm)) * (1f - 0.25f * _undercut);

            s.RfdStrength = _rfd * show; s.RfdSpeed = 13f + 8.5f * _rfd + 0.9f * cooling * _rfd; s.RfdCooling = cooling; s.RfdRadius = 1050f + 1500f * wrap + 130f * cooling * _rfd + 420f * _rfd; s.RfdBearing = MathX.WrapTwoPi(motion + MathX.Lerp(80f, 12f, wrap) * deg); r.NotchBearing = MathX.WrapTwoPi(motion + MathX.Lerp(28f, -28f, wrap) * deg); r.Wrap = _wrap;
            s.ClearSlotStrength = MathX.SmoothStep(0.25f, 0.75f, _rfd) * (Mode == StormMode.HighPrecipitation ? 0.4f : _supercell ? 1f : 0f); s.ClearSlotBearing = MathX.WrapTwoPi(motion + MathX.Lerp(165f, 62f, wrap) * deg); s.ClearSlotHalfWidth = MathX.Lerp(22f, 68f, wrap) * deg;
            s.FlankBearing = MathX.WrapTwoPi(motion + 157f * deg); s.FlankLength = 3500f + 8500f * MathX.SmoothStep(0.2f, 0.9f, _organisation);

            float rain = Mode switch { StormMode.LowPrecipitation => 70f, StormMode.HighPrecipitation => 135f, StormMode.SquallLine => 120f, _ => 115f }; s.PeakRain = rain * _precip; float ice = MathX.SmoothStep(16f, 46f, s.UpdraftSpeed); s.PeakHail = 38f * ice * MathF.Min(1f, _precip + 0.35f) * (Mode == StormMode.SquallLine ? 0.4f : 1f);
            s.MaxHailSize = 12f + 62f * ice * (Mode == StormMode.LowPrecipitation ? 1.1f : 1f) * _sizeTrait; s.CoreCooling = CoreCooling() * show; s.HookStrength = MathX.Saturate(MathX.SmoothStep(9f, 23f, MesoVmax) * (0.45f + 0.6f * _rfd) * MathF.Min(1.15f, _precip + 0.1f) * (_supercell ? 1f : 0f)) * (1f - Gap()); s.HookWrap = MathX.Lerp(125f, Mode == StormMode.HighPrecipitation ? 285f : 235f, MathX.SmoothStep(0.08f, 1f, wrap)) * deg;
            s.GustFrontSpeed = GustSpeed(); s.GustFrontRadius = OutflowHalfWidth(s, centre, axis); r.MesoLow = 220f * _updraft + 5.2f * MathF.Max(0f, MesoVmax - 8f) + 210f * MathX.Saturate(Norm); if (!_supercell) r.MesoLow = 150f * _updraft;
            float charge = _updraft * _updraft * MathF.Min(1.1f, 0.3f + _precip); s.FlashRate = (1.2f + 40f * charge) * show * (1f + 0.35f * SimNoise.Time1(Seconds / 75.0, _noise ^ 0x99u)); s.GroundFlashRate = s.FlashRate * (Mode == StormMode.LowPrecipitation ? 0.07f : Mode == StormMode.HighPrecipitation ? 0.19f : 0.14f);
            r.B0 = Sample(_b0); r.B1 = Sample(_b1); r.B2 = Sample(_b2);
        }

        /// <summary>
        /// Half width of the forward-flank cold pool measured across the core. In a balanced supercell its boundary runs into the low-level centre from the
        /// east-north-east; a young pool stops short of it and a very cold one pushes past.
        /// </summary>
        float OutflowHalfWidth(in StormCellState s, Vec2 centre, Vec2 axis)
        {
            float grown = MathX.Saturate(_coldPool); if (!_supercell) return s.CoreHalfWidth * (Mode == StormMode.SquallLine ? 1.08f + 0.22f * grown : 1.1f + 0.5f * grown);
            Vec2 d = centre - s.CoreOffset; float along = Vec2.Dot(d, axis) / (CellFlow.PoolLengthRatio * s.CoreHalfLength), across = MathF.Abs(Vec2.Cross(axis, d)), k = MathF.Sqrt(MathF.Max(0.12f, 1f - along * along)), reach = across - 420f - 900f * (1f - grown) + 700f * _undercut;
            return MathX.Clamp(reach / k, s.CoreHalfWidth * 1.08f, s.CoreHalfWidth * 2.6f);
        }

        public Vec2 Position => _position; public float Strength => _organisation; public float Radius => _def.UpdraftRadius * _sizeTrait; public Vec2 Motion => _motion; public bool Absorbed => _absorbedBy != 0; public int PhaseEvent => _phaseEvent;
        /// <summary>True once nothing of the storm can be seen or felt any more, so taking it off the list changes no sample.</summary>
        public bool Gone => _phase == StormPhase.Dissipated && _organisation < 0.02f && !_b0.Active && !_b1.Active && !_b2.Active;

        /// <summary>
        /// Starting conditions of a left-moving twin when this storm splits, once, while it is young and organising in strong deep shear. Null otherwise. The twin starts as a bud
        /// on the left flank, too weak to see, and grows while it moves away.
        /// </summary>
        public StormSeedDef TrySplit()
        {
            if (_split || !_supercell || _absorbedBy != 0 || _def.Intensity > 0.35f || Age > 3000f || _env.Shear06 < 18f || _organisation < 0.42f) return null; _split = true; float b = MotionBearing;
            return new StormSeedDef { Position = _position + MathX.FromBearing(b - MathX.HalfPi) * (0.8f * Radius), Motion = _env.LeftMover, Mode = StormMode.Multicell, Age = Age, Intensity = 0.02f, Lifetime = Age + 2700f, UpdraftRadius = 0.8f * _def.UpdraftRadius, Seed = SimRandom.Combine(Seed, 0x4C454654u), CyclePeak = _def.CyclePeak };
        }
        /// <summary>A stronger neighbour has taken this storm's inflow; it fades over a couple of minutes.</summary>
        public void AbsorbInto(int other) { if (_absorbedBy == 0) _absorbedBy = other; }
        /// <summary>Merging feeds the survivor more rain and a stronger updraft over the next minute or two, and shakes up its low-level rotation for better or worse.</summary>
        public void Absorb(float strength) { _feed += strength; _shake += _rng.Range(-0.25f, 0.25f) * strength; }

        public void Sync(in StateSync s)
        {
            s.Sync("steps", ref _steps); s.Sync("position", ref _position); s.Sync("motion", ref _motion); s.Sync("organisation", ref _organisation); s.Sync("updraft", ref _updraft); s.Sync("precip", ref _precip); s.Sync("coldPool", ref _coldPool); s.Sync("supply", ref _supply);
            s.Sync("vorticity", ref _vorticity); s.Sync("rfd", ref _rfd); s.Sync("undercut", ref _undercut); s.Sync("wrap", ref _wrap); s.Sync("occlusion", ref _occlusion); s.Sync("circulation", ref _circulation); s.Sync("mesoRadius", ref _mesoRadius); s.Sync("wall", ref _wall); s.Sync("peakVorticity", ref _peakVorticity);
            s.Sync("mesoPhase", ref _mesoPhase); s.Sync("offsetX", ref _offsetX.Value); s.Sync("offsetXv", ref _offsetX.Velocity); s.Sync("offsetZ", ref _offsetZ.Value); s.Sync("offsetZv", ref _offsetZ.Velocity); s.Sync("occluding", ref _occluding); s.Sync("occludedFor", ref _occludedFor); s.Sync("cycle", ref _cycle); s.Sync("renewing", ref _renewing); s.Sync("fading", ref _fading); s.Sync("cycleSupply", ref _cycleSupply); s.Sync("cycleChill", ref _cycleChill); s.Sync("nextChill", ref _nextChill); s.Sync("feed", ref _feed); s.Sync("shake", ref _shake);
            s.Sync("gapWait", ref _gapWait); s.Sync("gapAge", ref _gapAge); s.Sync("gapLength", ref _gapLength); s.Sync("gapDepth", ref _gapDepth); s.Sync("surgeWait", ref _surgeWait); s.Sync("surgeAge", ref _surgeAge); s.Sync("surgeLength", ref _surgeLength); s.Sync("surgeSize", ref _surgeSize);
            SyncBurst(s.Child("burst0"), ref _b0); SyncBurst(s.Child("burst1"), ref _b1); SyncBurst(s.Child("burst2"), ref _b2);
            int phase = (int)_phase; s.Sync("phase", ref phase); _phase = (StormPhase)phase; s.Sync("phaseFor", ref _phaseFor); s.Sync("phaseEvent", ref _phaseEvent); s.Sync("tightEvent", ref _tightEvent); s.Sync("tight", ref _tight); s.Sync("wallShown", ref _wallShown); s.Sync("tornadoSinceTight", ref _tornadoSinceTight); s.Sync("absorbedBy", ref _absorbedBy); s.Sync("split", ref _split); s.Sync("rng", _rng);
        }
        public void SaveDefinition(SaveNode n) => n.Set("position", _def.Position).Set("motion", _def.Motion).Set("mode", (int)_def.Mode).Set("age", _def.Age).Set("intensity", _def.Intensity).Set("lifetime", _def.Lifetime).Set("radius", _def.UpdraftRadius).Set("seed", (double)_def.Seed).Set("cyclePeak", _def.CyclePeak);
        public static StormSeedDef LoadDefinition(SaveNode n) => new StormSeedDef { Position = n.GetVec2("position"), Motion = n.GetVec2("motion"), Mode = (StormMode)n.GetInt("mode", 1), Age = n.GetFloat("age"), Intensity = n.GetFloat("intensity", 0.6f), Lifetime = n.GetFloat("lifetime", 4800f), UpdraftRadius = n.GetFloat("radius", 2600f), Seed = (uint)n.GetDouble("seed"), CyclePeak = n.GetFloat("cyclePeak", 480f) };
        static void SyncBurst(in StateSync s, ref Burst b) { s.Sync("x", ref b.X); s.Sync("z", ref b.Z); s.Sync("vx", ref b.VX); s.Sync("vz", ref b.VZ); s.Sync("age", ref b.Age); s.Sync("life", ref b.Life); s.Sync("peak", ref b.Peak); s.Sync("size", ref b.Size); }
    }
}
