using System;
using System.Collections.Generic;
using System.Threading;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The one authoritative atmosphere. Owns the environment, the storms, their history and the combined query.
    ///
    /// Storm models step at 10 Hz and are run on to the next entry of the 2 Hz archive, so there is always one entry behind the clock and one ahead of it. The present and the past are
    /// both read between two such entries, which never change once written: a question about time t has the same answer whenever and in whatever order it is asked.
    /// Each tick prepares a FlowFrame that all samples at the current time share; samples at earlier times build one from the archive. Nothing here knows where the player or
    /// the camera is, except that a gust front reaching the player is logged like one reaching any other watched place.
    /// </summary>
    public sealed class WeatherSystem : IWeather, IStormLog
    {
        const int PastFrames = 6, EntriesPerSecond = 2; const float MergeRange = 0.72f;
        public string Name => "Weather";

        SimContext _ctx; SoundingColumn _column; Sounding _sounding = new Sounding(); StormEnvironment _environment; EnvironmentProfile _profile; SurfaceGrid _surface; RainGrid _rain; StormArchive _archive; float _gustiness, _dryGround; uint _gustSeed; GustTile _gustTile;
        StormCellModel[] _models = Array.Empty<StormCellModel>(); CellSnapshot[] _fresh = Array.Empty<CellSnapshot>(); int _count, _nextId, _tick; readonly List<StormCellState> _live = new List<StormCellState>();
        FlowFrame _now = new FlowFrame(0); readonly FlowFrame[] _past = new FlowFrame[PastFrames]; readonly object _pastLock = new object(); long _use;
        // Tornado contact per storm as it changed. The only outside input storms react to, so with it the history can be recomputed instead of saved.
        struct Contact { public int Entry, Cell, Vortex; } readonly List<Contact> _contacts = new List<Contact>(16); GustFrontWatch _watch; Vec3 _debrisMin, _debrisMax; bool _anyDebris;

        public Sounding Sounding => _sounding;
        public IReadOnlyList<StormCellState> Cells => _live;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; ScenarioDef sc = ctx.Scenario ?? new ScenarioDef(); EnvironmentDef env = sc.Environment ?? new EnvironmentDef(); _column = SoundingBuilder.Column(env); _sounding = _column.ToSounding(string.IsNullOrEmpty(sc.Title) ? null : sc.Title); _environment = new StormEnvironment(_column, _sounding);
            _profile = new EnvironmentProfile(_column); _surface = new SurfaceGrid(ctx.Terrain, ctx.District); _gustiness = MathX.Clamp(env.Gustiness, 0f, 0.4f); _dryGround = 1f - MathX.SmoothStep(0.18f, 0.5f, sc.SoilMoisture); _gustSeed = Stream("Weather.Gusts").NextUInt(); _gustTile = new GustTile(_gustSeed); _watch = new GustFrontWatch(ctx.District);
            Restart();
        }

        /// <summary>Puts storms, history and rain back to t = 0.</summary>
        void Restart()
        {
            StormSeedDef[] storms = _ctx.Scenario?.Storms ?? Array.Empty<StormSeedDef>(); int room = Math.Max(4, storms.Length * 2 + 2); _models = new StormCellModel[room]; _fresh = new CellSnapshot[room]; _count = 0; _nextId = 1; _tick = 0; _contacts.Clear(); _live.Clear(); if (_live.Capacity < room) _live.Capacity = room;
            foreach (StormSeedDef d in storms) if (d != null) Spawn(d); _rain = new RainGrid(_ctx.District); _archive = new StormArchive(_ctx.Scenario?.MaxDuration ?? 0, _count + 1); _now = new FlowFrame(room); lock (_pastLock) for (int i = 0; i < _past.Length; i++) _past[i] = new FlowFrame(room);
            Record(); Present(0.0); _watch.Reset(); _anyDebris = false;
        }
        StormCellModel Create(int id, StormSeedDef d) => new StormCellModel(id, d, _environment, Stream("Weather.Cell." + id + "." + d.Seed), _ctx.Scenario?.Options?.TornadoProfile);
        SimRandom Stream(string name) => SimRandom.ForStream(_ctx.Scenario?.Seed ?? 0, name);
        StormCellModel Spawn(StormSeedDef d)
        {
            if (_count == _models.Length) { Array.Resize(ref _models, _count * 2); Array.Resize(ref _fresh, _count * 2); }
            StormCellModel m = Create(_nextId++, d); _models[_count++] = m; return m;
        }

        // ---------------------------------------------------------------- tick

        public void Tick(double time, float dt)
        {
            _tick++; while (_archive.LastTime < time) Advance(this);
            Present(time); _rain.Tick(_now, dt); TrackDebris();
            if (_tick % 30 == 11) _watch.Scan(_ctx, _now, this, time, this);
        }

        /// <summary>Runs every storm half a second on, to the next archive entry.</summary>
        void Advance(IStormLog log)
        {
            for (int i = _count - 1; i >= 0; i--) if (_models[i].Gone) { for (int k = i; k < _count - 1; k++) _models[k] = _models[k + 1]; _models[--_count] = null; }
            for (int i = 0; i < _count; i++) { int tornado = ContactOf(_models[i].Id, log != null); for (int k = 0; k < StormArchive.StepsPerEntry; k++) _models[i].Step(tornado, log); }
            if (_archive.Entries % EntriesPerSecond == 0) { Merge(); Split(); }
            Record();
        }
        /// <summary>Storm model with this id, null when it has gone.</summary>
        internal StormCellModel Model(int id) { for (int i = 0; i < _count; i++) if (_models[i].Id == id) return _models[i]; return null; }
        void Record() { for (int i = 0; i < _count; i++) _models[i].Snapshot(out _fresh[i]); _archive.Add(_fresh, _count); }

        /// <summary>Id of the tornado this storm has on the ground. Live play reads last tick's vortices and notes changes; a rebuild reads the notes.</summary>
        int ContactOf(int cell, bool live)
        {
            int entry = _archive.Entries, noted = 0; for (int i = _contacts.Count - 1; i >= 0; i--) if (_contacts[i].Cell == cell && _contacts[i].Entry <= entry) { noted = _contacts[i].Vortex; break; } if (!live) return noted;
            int found = 0; float strongest = 0f; IReadOnlyList<VortexState> vortices = _ctx.Vortices?.Live; if (vortices != null) for (int i = 0; i < vortices.Count; i++) { VortexState v = vortices[i]; if (v.CellId == cell && v.Kind == VortexKind.Tornado && v.ReachesSurface && v.SurfaceVmax > strongest) { strongest = v.SurfaceVmax; found = v.Id; } }
            if (found != noted) _contacts.Add(new Contact { Entry = entry, Cell = cell, Vortex = found }); return found;
        }

        /// <summary>Updrafts that close to within reach of each other share one inflow; the weaker one loses it and fades while the stronger is fed. Twins drifting apart after a split are left alone.</summary>
        void Merge()
        {
            for (int i = 0; i < _count; i++) for (int j = i + 1; j < _count; j++)
            {
                StormCellModel a = _models[i], b = _models[j]; Vec2 apart = b.Position - a.Position; if (a.Absorbed || b.Absorbed || apart.Length > MergeRange * (a.Radius + b.Radius) || Vec2.Dot(apart, b.Motion - a.Motion) >= 0f) continue;
                StormCellModel keep = b.Strength > a.Strength ? b : a, lose = keep == a ? b : a; float share = MathX.Saturate(lose.Strength / MathF.Max(0.05f, keep.Strength)); lose.AbsorbInto(keep.Id); keep.Absorb(share);
            }
        }
        /// <summary>A young storm in strong deep shear splits: the right mover carries on, the left mover leaves along the other Bunkers motion.</summary>
        void Split()
        {
            int n = _count; for (int i = 0; i < n; i++) { StormSeedDef left = _models[i].TrySplit(); if (left != null) Spawn(left); }
        }

        /// <summary>Moves the shared frame and the public storm list to the given time.</summary>
        void Present(double time) { _live.Clear(); Fill(_now, time, _live); }

        /// <summary>Prepares a frame for one instant from the two archive entries around it.</summary>
        void Fill(FlowFrame f, double time, List<StormCellState> states)
        {
            int entry = _archive.Find(time, out float t), count = _archive.CountAt(entry); if (f.Cells.Length < count) f.Cells = new CellFlow[count];
            for (int i = 0; i < count; i++) { _archive.Read(entry, i, t, out CellSnapshot s); f.Cells[i].Build(s, _profile.Surface, time); states?.Add(s.S); }
            f.Count = count; f.Gust = GustField.At(_gustTile, time, _gustSeed); f.Time = time;
        }

        /// <summary>Box around airborne debris so almost every sample can skip the debris query.</summary>
        void TrackDebris()
        {
            IReadOnlyList<DebrisBody> bodies = _ctx.Debris?.Bodies; _anyDebris = false; if (bodies == null || bodies.Count == 0) return; Vec3 lo = new Vec3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < bodies.Count; i++) { DebrisBody b = bodies[i]; if (b.Resting) continue; lo = Vec3.Min(lo, b.Body.Position); hi = Vec3.Max(hi, b.Body.Position); _anyDebris = true; }
            Vec3 pad = new Vec3(DebrisRadius, DebrisRadius, DebrisRadius); _debrisMin = lo - pad; _debrisMax = hi + pad;
        }
        const float DebrisRadius = 60f;

        // ---------------------------------------------------------------- history

        public int GetCells(double time, StormCellState[] buffer)
        {
            if (buffer == null) return 0; if (!(time < _now.Time)) { int k = Math.Min(buffer.Length, _live.Count); for (int i = 0; i < k; i++) buffer[i] = _live[i]; return k; }
            int entry = _archive.Find(time, out float t), n = Math.Min(buffer.Length, _archive.CountAt(entry)); for (int i = 0; i < n; i++) { _archive.Read(entry, i, t, out CellSnapshot s); buffer[i] = s.S; } return n;
        }

        /// <summary>Frame for a query time. The current frame needs no locking; older ones come from a small cache that several readers may share.</summary>
        FlowFrame Rent(double time)
        {
            if (!(time < _now.Time)) return _now; if (!(time > 0.0)) time = 0.0;
            lock (_pastLock)
            {
                FlowFrame pick = null; for (int i = 0; i < _past.Length; i++) { FlowFrame f = _past[i]; if (f.Time == time) { f.Readers++; f.LastUse = ++_use; return f; } if (f.Readers == 0 && (pick == null || f.LastUse < pick.LastUse)) pick = f; }
                if (pick == null) pick = new FlowFrame(_models.Length); // more threads than cached frames
                Fill(pick, time, null); pick.Readers = 1; pick.LastUse = ++_use; return pick;
            }
        }
        void Return(FlowFrame f) { if (f != _now) lock (_pastLock) f.Readers--; }

        // ---------------------------------------------------------------- wind

        public Vec3 SampleWind(in Vec3 worldPosition, float heightAboveGround, double simulationTime)
        {
            Vec3 b = SampleBackgroundWind(worldPosition, heightAboveGround, simulationTime); IVortices v = _ctx.Vortices; if (v == null) return b;
            var i = VortexInfluence.None; v.Accumulate(worldPosition, heightAboveGround, simulationTime, ref i); return new Vec3(b.X * i.BackgroundWeight + i.Wind.X, b.Y * i.BackgroundWeight + i.Wind.Y, b.Z * i.BackgroundWeight + i.Wind.Z);
        }

        public Vec3 SampleBackgroundWind(in Vec3 worldPosition, float heightAboveGround, double simulationTime)
        {
            FlowFrame f = Rent(simulationTime); float x = worldPosition.X, z = worldPosition.Z, h = heightAboveGround > 0f ? heightAboveGround : 0f; Altitude alt = Altitude.At(h); FlowSum s = FlowSum.Start;
            for (int i = 0; i < f.Count; i++) f.Cells[i].AddFlow(ref s, x, z, alt, out _); Vec3 w = Mix(f, x, z, h, s, out _); Return(f); return w;
        }

        /// <summary>Turns the storm sum into wind at this height: environment and inflow in the warm share, outflow in the cold share, gusts carried by each.</summary>
        Vec3 Mix(FlowFrame f, float x, float z, float h, in FlowSum s, out float speed)
        {
            const float k = EnvironmentProfile.TenToSixty; float ex, ez, profile = 1f, carry = 1f, gustScale;
            if (h < EnvironmentProfile.SurfaceLayer)
            {
                // Logarithmic law over the local surface. Gust patterns are carried by the wind near 25 m at every height below that, so one gust stays one gust from crop to eave.
                _surface.Sample(x, z, out float invZ0, out float invLog, out float shelter); profile = MathF.Log(1f + h * invZ0) * invLog * (shelter + (1f - shelter) * (h * (1f / EnvironmentProfile.SurfaceLayer)));
                carry = h > 25f ? 0.885f + 0.115f * (h - 25f) * (1f / 35f) : 0.885f; ex = _profile.Sixty.X; ez = _profile.Sixty.Y; gustScale = MathF.Sqrt(profile * k);
            }
            else { _profile.Wind(h, out ex, out ez); gustScale = GustAloft * (1f - 0.65f * MathX.SmoothStep(EnvironmentProfile.SurfaceLayer, 1500f, h)); }
            float warm = s.Warm, cold = 1f - warm, wx = ex + (s.InflowX + s.SharedX) * k, wz = ez + (s.InflowZ + s.SharedZ) * k, vx = wx * warm, vz = wz * warm, gx = 0f, gz = 0f, gy = 0f; const float skip = 0.02f, unit = 1f / (k * (1f - skip));
            if (warm > skip)
            {
                f.Gust.Warm(x, z, wx * carry, wz * carry, out float a, out float c); float g = _gustiness * unit * gustScale * (warm - skip); a = Peak(a) * g; c = Peak(c) * 0.62f * g; gx += wx * a - wz * c; gz += wz * a + wx * c; gy -= a * MathF.Sqrt(wx * wx + wz * wz);
            }
            if (cold > skip && s.ColdWeight > 1e-4f)
            {
                float inv = 1f / s.ColdWeight, cx = (s.ColdX * inv + 0.35f * s.InflowX + s.SharedX) * k, cz = (s.ColdZ * inv + 0.35f * s.InflowZ + s.SharedZ) * k; vx += cx * cold; vz += cz * cold; f.Gust.Cold(x, z, cx * carry, cz * carry, out float a, out float c); float g = (s.ColdGust * inv + 0.05f * s.Edge) * unit * gustScale * (cold - skip); a = Peak(a) * g; c = Peak(c) * 0.62f * g; gx += cx * a - cz * c; gz += cz * a + cx * c; gy -= a * MathF.Sqrt(cx * cx + cz * cz);
            }
            else if (cold > 0f && s.ColdWeight > 1e-6f) { float inv = cold / s.ColdWeight * k; vx += s.ColdX * inv + cold * (0.35f * s.InflowX + s.SharedX) * k; vz += s.ColdZ * inv + cold * (0.35f * s.InflowZ + s.SharedZ) * k; }
            float ox = vx * profile + gx, oz = vz * profile + gz; speed = MathF.Sqrt(ox * ox + oz * oz); return new Vec3(ox, s.Up + 0.25f * gy * MathF.Min(1f, h * (1f / 40f)), oz);
        }
        /// <summary>Real gust peaks sit 2.5 to 3 standard deviations above the mean. The raw pattern has a longer tail, so its crests are eased toward 3.2.</summary>
        static float Peak(float a) => a > 1.5f ? 1.5f + (a - 1.5f) / (1f + (a - 1.5f) * (1f / 1.7f)) : a < -1.5f ? -1.5f + (a + 1.5f) / (1f - (a + 1.5f) * (1f / 1.7f)) : a;
        /// <summary>sqrt(TenToSixty): keeps gust strength continuous at the top of the surface layer.</summary>
        const float GustAloft = 1.14381f;

        // ---------------------------------------------------------------- full sample

        public AtmosphereSample SampleAtmosphere(in Vec3 worldPosition, float heightAboveGround, double simulationTime)
        {
            FlowFrame f = Rent(simulationTime); float x = worldPosition.X, z = worldPosition.Z, h = heightAboveGround > 0f ? heightAboveGround : 0f; Altitude alt = Altitude.At(h); FlowSum s = FlowSum.Start; float rain = 0f, hail = 0f, stones = 0f, drop = 0f, water = 0f, loss = 0f, spread = 0f, mixed = 0f;
            for (int i = 0; i < f.Count; i++)
            {
                ref readonly CellFlow c = ref f.Cells[i]; float cooled = s.Cooling, weighed = s.ColdWeight; c.AddFlow(ref s, x, z, alt, out CellPlace p); if (!p.Inside) continue; float cw = s.ColdWeight - weighed; c.AddPrecipitation(x, z, h, true, ref rain, ref hail, ref stones); drop += c.PressureDrop(p, cw > 1e-4f ? (s.Cooling - cooled) / cw : 0f, alt); c.AddHumidity(p, ref loss, ref spread, ref mixed); if (h > c.LowestCloud) water += c.CloudWater(x, z, h);
            }
            Vec3 b = Mix(f, x, z, h, s, out float background); Return(f);

            var a = new AtmosphereSample { Wind = b, RainRate = rain, HailRate = hail, HailSize = stones, CloudWater = water, PressureDeficit = drop }; float share = 1f - s.Warm, cooling = s.ColdWeight > 1e-4f ? s.Cooling / s.ColdWeight * share : 0f, t = _profile.Temperature(h) - cooling, td = _profile.Dewpoint(h), coreDrop = 0f;
            if (mixed > 1e-4f) td = MathX.Lerp(td, MathF.Min(td - loss / mixed, t - spread / mixed), share); a.Turbulence = 0.35f + (0.055f + 0.02f * share) * background + 1.6f * s.Edge * alt.Outflow;
            float open = h < 250f ? _surface.Erodible(x, z) : 0f; if (open > 0.01f)
            {
                // Saltation starts near 13 m/s at 10 m over loose dry soil. Blowing dust in strong outflow runs 5 to 50 mg/m3; rain and wet ground stop it.
                float over = background - 13f * MathX.Lerp(0.7f, 1f, MathX.Saturate(h * 0.1f)); if (over > 0f) a.Dust = open * _dryGround * 0.00015f * over * over * (0.35f + 0.65f * share) / (1f + 0.6f * rain) * MathF.Exp(-h * (1f / 35f));
            }

            IVortices v = _ctx.Vortices; if (v != null)
            {
                var i = VortexInfluence.None; v.Accumulate(worldPosition, heightAboveGround, simulationTime, ref i); a.Wind = new Vec3(b.X * i.BackgroundWeight + i.Wind.X, b.Y * i.BackgroundWeight + i.Wind.Y, b.Z * i.BackgroundWeight + i.Wind.Z); a.PressureDeficit += i.PressureDeficit; coreDrop = i.PressureDeficit; a.Dust += i.Dust; a.DebrisLoad = i.DebrisLoad; a.CloudWater += i.CloudWater; a.Turbulence += i.Turbulence;
                if (i.Dominant != 0 && i.DominantSpeed > background * i.BackgroundWeight) { a.DominantVortex = i.Dominant; a.VortexSpeed = i.DominantSpeed; }
            }
            // Ground elevation enters through world height so a station carried uphill reads lower, as it should. Callers that pass inconsistent heights get at most a 200 m correction.
            float ground = MathX.Clamp(worldPosition.Y - h, -200f, 200f); float pressure = MathF.Max(1000f, _profile.Pressure(h + ground) - a.PressureDeficit);
            // Air drawn into a vortex core expands on the way in and cools dry-adiabatically: 0.286 x T x dp / p.
            t -= 0.2857f * (t + SimConstants.KelvinOffset) * MathX.Clamp(coreDrop, 0f, 20000f) / pressure; a.Temperature = t; a.Dewpoint = MathF.Min(td, t); a.Pressure = pressure;
            float e = 611.2f * MathF.Exp(17.67f * a.Dewpoint / (a.Dewpoint + 243.5f)), tv = (t + SimConstants.KelvinOffset) / (1f - 0.378f * MathF.Min(0.5f, e / pressure)); a.Density = pressure / (SimConstants.Rd * tv);
            if (_anyDebris && simulationTime > _now.Time - 0.05 && worldPosition.X > _debrisMin.X && worldPosition.X < _debrisMax.X && worldPosition.Z > _debrisMin.Z && worldPosition.Z < _debrisMax.Z && worldPosition.Y > _debrisMin.Y && worldPosition.Y < _debrisMax.Y) a.DebrisLoad += _ctx.Debris.AirborneLoad(worldPosition, DebrisRadius);
            return a;
        }

        // ---------------------------------------------------------------- slow fields

        public float RainTotal(float x, float z) => _rain.Total(x, z);

        public float CloudShade(float x, float z, double time)
        {
            FlowFrame f = Rent(time); if (f.Count == 0) { Return(f); return 0f; }
            // Skylight: how much of the sky overhead is covered. Direct light: the ray to the sun, sampled where it passes rain, base, tower and anvil.
            float sky = 1f, sun = 1f; for (int i = 0; i < f.Count; i++) { ref readonly CellFlow c = ref f.Cells[i]; float over = MathF.Max(c.CloudBlock(x, z, c.Base + 700f), c.CloudBlock(x, z, c.AnvilHeight)), rain = 0f, hail = 0f, size = 0f; c.AddPrecipitation(x, z, 300f, false, ref rain, ref hail, ref size); sky *= (1f - 0.94f * over) * (1f - 0.55f * rain / (rain + 25f)); }
            bool day = false; if (_ctx.District != null && _ctx.Scenario != null)
            {
                SolarPosition.Compute(_ctx.District, _ctx.Scenario.StartClock + Math.Max(0.0, Math.Min(time, _now.Time)), out float az, out float el); day = el > 0.003f; if (day)
                {
                    Vec2 toward = MathX.FromBearing(az); float run = 1f / MathF.Tan(el);
                    for (int i = 0; i < f.Count; i++)
                    {
                        ref readonly CellFlow c = ref f.Cells[i]; float clear = 1f; for (int k = 0; k < 5; k++) { float h = k == 0 ? c.Base + 50f : k == 1 ? c.Base + 900f : k == 2 ? c.Base + 0.35f * (c.AnvilHeight - c.Base) : k == 3 ? c.Base + 0.7f * (c.AnvilHeight - c.Base) : c.AnvilHeight; clear = MathF.Min(clear, 1f - 0.96f * c.CloudBlock(x + toward.X * run * h, z + toward.Y * run * h, h)); }
                        for (int k = 1; k <= 4; k++) { float d = 1500f * k, rain = 0f, hail = 0f, size = 0f; c.AddPrecipitation(x + toward.X * d, z + toward.Y * d, d / run, false, ref rain, ref hail, ref size); clear *= MathF.Exp(-rain * 0.016f); } sun *= clear;
                    }
                }
            }
            Return(f); return MathX.Saturate(1f - (day ? 0.5f * sun + 0.5f * sky : sky));
        }

        // ---------------------------------------------------------------- events

        int IStormLog.Raise(SimEventType type, StormCellModel cell, Vec2 at, CauseKind cause, EntityRef source, int causeId, float value0, float value1, string note) =>
            _ctx.Events == null ? 0 : _ctx.Events.Add(new SimEvent { Type = type, Subject = new EntityRef(EntityKind.StormCell, cell.Id), Source = source, Cause = cause, CauseId = causeId, Position = new Vec3(at.X, _ctx.Terrain?.Height(at.X, at.Y) ?? 0f, at.Y), Value0 = value0, Value1 = value1, Note = note });
        int IStormLog.TouchdownOf(int vortex)
        {
            IEventLog log = _ctx.Events; if (log == null) return 0; for (int i = log.Count - 1; i >= 0; i--) { SimEvent e = log[i]; if (e.Type == SimEventType.TornadoTouchdown && e.Subject.Kind == EntityKind.Vortex && e.Subject.Id == vortex) return e.Id; } return 0;
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            node.Set("entry", _archive.Entries - 1).Set("tick", _tick).Set("time", _now.Time).Set("nextId", _nextId); SaveNode cells = node.Array_("cells"); for (int i = 0; i < _count; i++) { SaveNode c = cells.AddObject(); c.Set("id", _models[i].Id); _models[i].SaveDefinition(c.Object("def")); _models[i].Sync(new StateSync(c.Object("state"), true)); }
            SaveNode contacts = node.Array_("contacts"); foreach (Contact c in _contacts) { contacts.Add(c.Entry); contacts.Add(c.Cell); contacts.Add(c.Vortex); } _rain.Save(node.Object("rain")); _watch.Save(node.Object("watch"));
        }

        /// <summary>
        /// Storm history is recomputed from the seed and the recorded tornado contacts instead of being stored, which takes a few milliseconds per simulated ten minutes. The present state is then
        /// restored exactly, so a save made on another device or an older build still continues from the storm the player left.
        /// </summary>
        public void Load(SaveNode node)
        {
            const int longest = 6 * 3600 * EntriesPerSecond; int entry = MathX.Clamp(node.GetInt("entry"), 0, longest); Restart();
            SaveNode contacts = node["contacts"]; for (int i = 0; i + 2 < contacts.Count; i += 3) _contacts.Add(new Contact { Entry = contacts[i].AsInt, Cell = contacts[i + 1].AsInt, Vortex = contacts[i + 2].AsInt }); while (_archive.Entries - 1 < entry) Advance(null);
            SaveNode cells = node["cells"]; if (cells.Kind == SaveNodeKind.Array)
            {
                var kept = new StormCellModel[Math.Max(_models.Length, cells.Count)]; for (int i = 0; i < cells.Count; i++)
                {
                    SaveNode c = cells[i]; int id = c.GetInt("id"); StormCellModel m = Model(id) ?? Create(id, StormCellModel.LoadDefinition(c["def"])); m.Sync(new StateSync(c["state"], false)); kept[i] = m;
                }
                _models = kept; _count = cells.Count; if (_fresh.Length < kept.Length) _fresh = new CellSnapshot[kept.Length]; _archive.RemoveLast(); Record();
            }
            _nextId = node.GetInt("nextId", _nextId); _tick = node.GetInt("tick"); _rain.Load(node["rain"]); _watch.Load(node["watch"]); double time = node.GetDouble("time"); Present(time > 0.0 ? Math.Min(time, _archive.LastTime) : 0.0); TrackDebris();
        }
    }
}
