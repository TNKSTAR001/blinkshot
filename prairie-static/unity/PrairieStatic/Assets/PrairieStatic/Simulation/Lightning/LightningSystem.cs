using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Turns the flash rates of each storm cell into individual flashes, decides where ground flashes connect, and hands the strike to whatever
    /// it hit. One LightningFlash record drives the lit cloud, the channel, the strike point, the thunder and any fire, so they always match.
    ///
    /// Timing: each cell runs a clock that advances with its own rate. The gap to the next flash is drawn from a mixture of a short and a long
    /// exponential, so flashes come in bunches with quiet spells between them while the long-run count still equals the rate.
    /// Nothing here knows where the player is.
    /// </summary>
    public sealed class LightningSystem : ILightning
    {
        /// <summary>Beyond this, thunder is lost to refraction and background noise, m.</summary>
        public const float ThunderRange = 20000f;
        const int ThunderCache = 4;

        public string Name => "Lightning";
        public IReadOnlyList<LightningFlash> Flashes => _flashes;

        /// <summary>Progress toward the next flash of one storm cell, in expected flashes.</summary>
        struct CellClock { public int CellId; public float Progress, Next; }

        SimContext _ctx; SimRandom _rng = new SimRandom(1UL, 1UL);
        readonly List<LightningFlash> _flashes = new List<LightningFlash>(1024);
        CellClock[] _clocks = new CellClock[16]; int _clockCount;
        readonly LightningChannel _channel = new LightningChannel();

        // Heights of the charge layers, from the sounding; derived, so not saved.
        Sounding _soundingUsed; bool _layersKnown; float _negativeLayer, _positiveLayer;

        // Recently built channels for thunder queries, which audio may ask for every frame. A cache of a pure function: not state.
        readonly List<ChannelSegment>[] _heard = new List<ChannelSegment>[ThunderCache]; readonly LightningFlash[] _heardFlash = new LightningFlash[ThunderCache]; int _heardNext;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _rng = ctx.Rng("Lightning.flashes"); _flashes.Clear(); _clockCount = 0; _layersKnown = false; _soundingUsed = null; _heardNext = 0;
            for (int i = 0; i < ThunderCache; i++) { if (_heard[i] == null) _heard[i] = new List<ChannelSegment>(LightningChannel.MaxSegments); _heard[i].Clear(); _heardFlash[i] = default; }
        }

        // ---------------------------------------------------------------- when

        public void Tick(double time, float dt)
        {
            var cells = _ctx?.Weather?.Cells; if (cells == null) return;
            for (int i = 0; i < cells.Count; i++)
            {
                StormCellState cell = cells[i]; float perMinute = MathF.Max(cell.FlashRate, cell.GroundFlashRate); if (!(perMinute > 0f)) continue;
                int k = ClockFor(cell.Id); if (k < 0) continue;
                // Electrification waxes and wanes over tens of seconds as hail cores pulse. Zero-mean, so the average rate is untouched.
                float surge = 1f + 0.45f * SimNoise.Time1(time / 24.0, SimRandom.Combine(cell.Seed, 0x51A5u + (uint)cell.Id));
                _clocks[k].Progress += MathF.Min(perMinute, 600f) / 60f * dt * surge;
                for (int guard = 0; guard < 4 && _clocks[k].Progress >= _clocks[k].Next; guard++)
                {
                    _clocks[k].Progress -= _clocks[k].Next; _clocks[k].Next = DrawGap(); StormFlash(cell, perMinute, time);
                }
            }
        }

        /// <summary>
        /// Gap to the next flash in units of the mean gap. 30 % of gaps are short (mean 0.15), the rest long enough to bring the mean back to 1.
        /// </summary>
        float DrawGap() { float mean = _rng.Chance(0.30f) ? 0.15f : (1f - 0.30f * 0.15f) / 0.70f; return _rng.Exponential(mean); }

        int ClockFor(int cellId)
        {
            for (int i = 0; i < _clockCount; i++) if (_clocks[i].CellId == cellId) return i;
            if (_clockCount == _clocks.Length) Array.Resize(ref _clocks, _clocks.Length * 2);
            _clocks[_clockCount] = new CellClock { CellId = cellId, Progress = 0f, Next = DrawGap() }; return _clockCount++;
        }

        // ---------------------------------------------------------------- where

        void StormFlash(in StormCellState cell, float perMinute, double time)
        {
            FindLayers(cell); var f = new LightningFlash { Time = time, CellId = cell.Id, Seed = _rng.NextUInt() };
            float radius = cell.UpdraftRadius > 100f ? cell.UpdraftRadius : 2500f, top = cell.TopHeight > 2000f ? cell.TopHeight : 12500f;
            if (_rng.Next01() * perMinute < cell.GroundFlashRate) GroundFlash(cell, radius, top, ref f);
            else CloudFlash(cell, radius, top, ref f);
            FlashWaveform.Shape(ref f); Commit(ref f, new EntityRef(EntityKind.StormCell, cell.Id), CauseKind.None);
        }

        void GroundFlash(in StormCellState cell, float radius, float top, ref LightningFlash f)
        {
            f.Kind = FlashKind.CloudToGround;
            // Share of positive flashes: small in ordinary and rain-heavy storms, much larger in low-precipitation storms of the high plains.
            float positive = cell.Mode == StormMode.LowPrecipitation ? 0.35f : cell.Mode == StormMode.HighPrecipitation ? 0.09f : 0.14f; f.Positive = _rng.Chance(positive);
            Vec2 from, to;
            if (f.Positive)
            {
                // Positive ground flashes start in the upper charge, most often where the anvil has sheared it out over clear air.
                f.PeakCurrentKa = MathX.Clamp(_rng.LogNormal(45f, 0.65f), 8f, 260f); bool anvil = cell.AnvilRadius > 1000f && _rng.Chance(0.65f);
                from = anvil ? InAnvil(cell, 0.25f, 0.95f) : ChargeCentre(cell, radius, _positiveLayer);
                f.Origin = new Vec3(from.X, (anvil ? MathF.Min(top - 0.6f * cell.AnvilDepth, _positiveLayer + 800f) : _positiveLayer) + _rng.Gaussian() * 350f, from.Y);
                to = from + new Vec2(_rng.Gaussian(), _rng.Gaussian()) * 2200f;
            }
            else
            {
                f.PeakCurrentKa = MathX.Clamp(_rng.LogNormal(30f, 0.50f), 5f, 200f); from = ChargeCentre(cell, radius, _negativeLayer);
                f.Origin = new Vec3(from.X, _negativeLayer + _rng.Gaussian() * 450f, from.Y);
                // Most leaders come down within a couple of kilometres. About one in eight leaves through the side of the cloud and
                // reaches ground well away from the rain.
                if (_rng.Chance(0.12f)) { Vec2 outward = (from - cell.Position).Normalized; if (outward.SqrLength < 0.5f) outward = MathX.FromBearing(_rng.Range(0f, MathX.TwoPi)); to = from + (outward + _rng.InsideUnitCircle() * 0.6f).Normalized * _rng.Range(4000f, 9000f); }
                else to = from + new Vec2(_rng.Gaussian(), _rng.Gaussian()) * 1100f;
            }
            StrikeAttachment.Find(_ctx, to.X, to.Y, f.PeakCurrentKa, float.PositiveInfinity, out f.Struck, out f.End);
            f.Origin.Y = MathF.Max(f.Origin.Y, f.End.Y + 1500f);
        }

        void CloudFlash(in StormCellState cell, float radius, float top, ref LightningFlash f)
        {
            float pick = _rng.Next01(); bool anvil = cell.AnvilRadius > 4000f; Vec2 from, to;
            if (anvil && pick < 0.13f)
            {
                f.Kind = FlashKind.AnvilCrawler; f.PeakCurrentKa = MathX.Clamp(_rng.LogNormal(16f, 0.4f), 5f, 60f);
                // creeps along the underside of the anvil, away from the updraft
                float under = top - MathF.Max(1200f, cell.AnvilDepth) * _rng.Range(0.75f, 1f); Vec2 along = cell.AnvilOffset.Normalized; if (along.SqrLength < 0.5f) along = MathX.FromBearing(_rng.Range(0f, MathX.TwoPi));
                float bearing = MathX.Bearing(along) + _rng.Gaussian() * 0.45f; from = cell.Position + cell.AnvilOffset * 0.25f + new Vec2(_rng.Gaussian(), _rng.Gaussian()) * 0.5f * radius;
                to = from + MathX.FromBearing(bearing) * MathX.Clamp(cell.AnvilRadius * _rng.Range(0.45f, 1.1f), 5000f, 26000f); f.Origin = new Vec3(from.X, under, from.Y); f.End = new Vec3(to.X, under + _rng.Gaussian() * 200f, to.Y); return;
            }
            from = ChargeCentre(cell, radius, _negativeLayer);
            if (pick < 0.24f)
            {
                f.Kind = FlashKind.CloudToCloud; f.PeakCurrentKa = MathX.Clamp(_rng.LogNormal(14f, 0.45f), 4f, 60f);
                float y = _negativeLayer + _rng.Range(-900f, 700f); f.Origin = new Vec3(from.X, y, from.Y);
                // toward a neighbouring storm when there is one in range, else out along the flanking line or into clear air
                if (Neighbour(cell, out Vec2 other)) { Vec2 gap = other - from; float reach = MathF.Min(gap.Length * _rng.Range(0.45f, 0.95f), 14000f); to = from + gap.Normalized * reach; }
                else { float b = cell.FlankLength > 500f && _rng.Chance(0.5f) ? cell.FlankBearing + _rng.Gaussian() * 0.3f : _rng.Range(0f, MathX.TwoPi); to = from + MathX.FromBearing(b) * _rng.Range(3500f, 8500f); }
                f.End = new Vec3(to.X, y - _rng.Range(-300f, 900f), to.Y); return;
            }
            f.Kind = FlashKind.IntraCloud; f.PeakCurrentKa = MathX.Clamp(_rng.LogNormal(12f, 0.45f), 3f, 60f);
            f.Origin = new Vec3(from.X, _negativeLayer + _rng.Gaussian() * 400f, from.Y); f.End = new Vec3(from.X + _rng.Gaussian() * 1100f, MathF.Min(top - 500f, _positiveLayer + _rng.Gaussian() * 450f), from.Y + _rng.Gaussian() * 1100f);
            if (f.End.Y < f.Origin.Y + 900f) f.End.Y = f.Origin.Y + 900f;
        }

        /// <summary>
        /// A place inside the charged part of the storm: over the precipitation core, or in the ring around the updraft. The updraft itself is
        /// nearly free of flashes because its particles are too young to be charged.
        /// </summary>
        Vec2 ChargeCentre(in StormCellState cell, float radius, float height)
        {
            if (cell.CoreHalfLength > 200f && _rng.Chance(0.55f))
            {
                Vec2 along = MathX.FromBearing(cell.CoreBearing), across = along.Perp;
                return cell.Position + cell.CoreOffset + along * (_rng.Gaussian() * 0.42f * cell.CoreHalfLength) + across * (_rng.Gaussian() * 0.42f * MathF.Max(400f, cell.CoreHalfWidth));
            }
            float ring = radius * (0.65f + 0.75f * _rng.Next01()); return cell.Position + cell.Tilt * height + MathX.FromBearing(_rng.Range(0f, MathX.TwoPi)) * ring;
        }

        Vec2 InAnvil(in StormCellState cell, float near, float far) => cell.Position + cell.AnvilOffset * _rng.Range(near, far) + _rng.InsideUnitCircle() * (0.5f * cell.AnvilRadius);

        bool Neighbour(in StormCellState cell, out Vec2 position)
        {
            var cells = _ctx.Weather.Cells; float best = 30000f; position = default; bool found = false;
            for (int i = 0; i < cells.Count; i++) { if (cells[i].Id == cell.Id || cells[i].Intensity <= 0.05f) continue; float d = Vec2.Distance(cells[i].Position, cell.Position); if (d < best) { best = d; position = cells[i].Position; found = true; } }
            return found;
        }

        /// <summary>
        /// Main negative charge sits where the cloud is about -13 C and the upper positive charge near -38 C, whatever the season, so the
        /// layers are read off the sounding. Without one, typical fractions of the storm top are used.
        /// </summary>
        void FindLayers(in StormCellState cell)
        {
            Sounding s = _ctx.Weather.Sounding; if (_layersKnown && ReferenceEquals(s, _soundingUsed)) return;
            _soundingUsed = s; float top = cell.TopHeight > 2000f ? cell.TopHeight : 12500f; SoundingLevel[] l = s?.Levels;
            _negativeLayer = HeightOf(l, -13f, 0.50f * top); _positiveLayer = MathF.Max(HeightOf(l, -38f, 0.79f * top), _negativeLayer + 1800f); _layersKnown = l != null && l.Length > 2;
        }
        static float HeightOf(SoundingLevel[] l, float celsius, float fallback)
        {
            if (l != null) for (int i = 1; i < l.Length; i++) if (l[i - 1].Temperature > celsius && l[i].Temperature <= celsius) return MathX.Remap(celsius, l[i - 1].Temperature, l[i].Temperature, l[i - 1].Height, l[i].Height);
            return fallback;
        }

        /// <summary>
        /// What a leader descending over a point would connect to, and where. Public so a strike map or a lightning-safety display can ask the
        /// same question the storm does.
        /// </summary>
        public static void FindAttachment(SimContext ctx, Vec2 over, float peakCurrentKa, out EntityRef struck, out Vec3 point) => StrikeAttachment.Find(ctx, over.X, over.Y, peakCurrentKa, float.PositiveInfinity, out struck, out point);

        // ---------------------------------------------------------------- what it does

        /// <summary>
        /// Forces a negative ground flash that hits whatever stands at the point: a roof, a tree crown, a pole within 2.5 m, or bare ground.
        /// The sign of the current is ignored. Current and seed fix the strokes, continuing current and energy, so the same pair is the same strike anywhere.
        /// </summary>
        public int Trigger(in Vec3 groundPoint, float peakCurrentKa, uint seed)
        {
            if (_ctx == null || !groundPoint.IsFinite) return 0;
            float amps = float.IsNaN(peakCurrentKa) ? 30f : MathX.Clamp(MathF.Abs(peakCurrentKa), 3f, 300f);
            var f = new LightningFlash { Time = _ctx.Time, CellId = FlashWaveform.TriggeredCell, Seed = seed, Kind = FlashKind.CloudToGround, PeakCurrentKa = amps };
            StrikeAttachment.Find(_ctx, groundPoint.X, groundPoint.Z, amps, 2.5f, out f.Struck, out f.End);
            float bearing = MathX.TwoPi * SimRandom.Value01(seed, 21), away = 500f + 1300f * SimRandom.Value01(seed, 22); Vec2 h = MathX.FromBearing(bearing) * away;
            f.Origin = new Vec3(f.End.X + h.X, f.End.Y + 5600f + 900f * SimRandom.Value01(seed, 23), f.End.Z + h.Y);
            FlashWaveform.Shape(ref f); return Commit(ref f, EntityRef.None, CauseKind.Schedule);
        }

        /// <summary>Numbers the flash, logs it, applies its effects and stores it. Returns the flash id.</summary>
        int Commit(ref LightningFlash f, EntityRef source, CauseKind cause)
        {
            f.Id = _flashes.Count + 1; bool ground = f.Kind == FlashKind.CloudToGround;
            f.EventId = _ctx.Events != null ? _ctx.Events.Add(new SimEvent
            {
                Type = SimEventType.LightningFlash, Cause = cause, Subject = new EntityRef(EntityKind.Lightning, f.Id), Source = source,
                Position = ground ? f.End : f.Origin, Value0 = f.PeakCurrentKa, Value1 = (float)f.Kind, Value2 = FlashWaveform.ContinuingCurrent(f), Note = Describe(f)
            }) : 0;
            _flashes.Add(f); if (ground) Strike(f); return f.Id;
        }

        static string Describe(in LightningFlash f)
        {
            switch (f.Kind)
            {
                case FlashKind.CloudToGround: return f.CellId == FlashWaveform.TriggeredCell ? "triggered ground flash" : f.Positive ? "positive ground flash" : "negative ground flash";
                case FlashKind.CloudToCloud: return "cloud-to-cloud flash"; case FlashKind.AnvilCrawler: return "anvil crawler"; default: return "in-cloud flash";
            }
        }

        void Strike(in LightningFlash f)
        {
            // Nothing outside the district exists to be damaged, so distant strikes end as light and sound.
            DistrictDef d = _ctx.District; if (d != null && d.Bounds.Width > 0f && !d.Bounds.Contains(f.End.X, f.End.Z)) return;
            var self = new EntityRef(EntityKind.Lightning, f.Id); float kA = f.PeakCurrentKa;
            switch (f.Struck.Kind)
            {
                case EntityKind.StructureComponent: Shatter(f, self); break;
                // A strike boils the sap: bark and limbs fly at ordinary currents, and very strong ones split the trunk.
                case EntityKind.Tree: _ctx.Crops?.DamageTree(f.Struck.Id, kA > 110f ? TreeDamage.TrunkSnapped : TreeDamage.LimbsBroken, f.Origin.XZ.Equals(f.End.XZ) ? 0f : MathX.Bearing(f.End.XZ - f.Origin.XZ), self, CauseKind.LightningStrike, f.EventId); break;
                // Wood poles usually survive with a scar; splitting one takes a rare stroke well above 130 kA.
                case EntityKind.Pole: _ctx.Power?.DamagePole(f.Struck.Id, 0.2f + 0.006f * kA, 0f, self, CauseKind.LightningStrike, f.EventId); break;
                case EntityKind.Vehicle: _ctx.Vehicles?.ApplyImpact(f.Struck.Id, f.End, Vec3.Zero, 20f * kA, 1f, self, f.EventId); break;
                // bare ground keeps a small scorched spot even when nothing catches
                case EntityKind.GroundCell: _ctx.Crops?.MarkBurned(f.End.X, f.End.Z, 1.2f, 0.3f); break;
            }
            _ctx.Fire?.TryIgnite(f.Struck, f.End, FlashWaveform.IgnitionEnergy(f), CauseKind.LightningStrike, self, f.EventId);
        }

        /// <summary>
        /// Moisture inside masonry and glass flashes to steam, which is why chimneys burst while a timber or metal roof is only pierced.
        /// Brittle parts get a blow of tens of joules per kiloampere; everything else gets a scorch mark.
        /// </summary>
        void Shatter(in LightningFlash f, EntityRef self)
        {
            IStructures all = _ctx.Structures; if (all == null) return; StructureInstance s = Find(all, f.Struck.Id); ComponentDef[] defs = s?.Archetype?.Components; int c = f.Struck.Sub;
            if (defs == null || c < 0 || c >= defs.Length || defs[c] == null) return; MaterialKind m = defs[c].Material;
            if (m == MaterialKind.Brick || m == MaterialKind.Glass) all.ApplyImpact(f.Struck.Id, c, f.End, Vec3.Zero, 40f * f.PeakCurrentKa, self, f.EventId);
            else if (defs[c].FuelLoad > 0f) all.ApplyHeat(f.Struck.Id, c, 0.02f, 0.05f, f.EventId);
        }
        static StructureInstance Find(IStructures all, int id) { var list = all.All; if (list != null) for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].Id == id) return list[i]; return null; }

        // ---------------------------------------------------------------- queries

        public void BuildChannel(in LightningFlash flash, List<ChannelSegment> segments) => _channel.Build(flash, segments);
        public float Brightness(in LightningFlash flash, double time) => FlashWaveform.Brightness(flash, time);

        /// <summary>
        /// Every part of the channel cracks at the same instant and the sound arrives in order of distance: the nearest part first, the far
        /// end last. A strike next to the listener is a sharp crack followed by the upper channel; a distant one is a long roll.
        /// Loudness 1 is a strike about 100 m away; it falls with perceived loudness (halving per 10 dB) and is 0 past 20 km.
        /// </summary>
        public void ThunderDelay(in LightningFlash flash, in Vec3 listener, out float first, out float last, out float loudness)
        {
            first = last = loudness = 0f; if (!listener.IsFinite || !flash.Origin.IsFinite || !flash.End.IsFinite) return;
            List<ChannelSegment> channel = Heard(flash); float near = float.MaxValue, far = 0f;
            for (int i = 0; i < channel.Count; i++)
            {
                ChannelSegment s = channel[i]; if (s.Generation > 1) break; // twigs carry too little current to be heard on their own
                float d = MathX.DistanceToSegment(listener, s.A, s.B, out _); if (d < near) near = d; if (d > far && d <= ThunderRange) far = d;
            }
            if (near == float.MaxValue) near = MathX.DistanceToSegment(listener, flash.Origin, flash.End, out _);
            far = MathF.Max(far, near); first = near / SimConstants.SpeedOfSound; last = far / SimConstants.SpeedOfSound + 0.15f;
            float power = flash.Kind == FlashKind.CloudToGround ? MathX.Clamp(MathF.Pow(MathF.Max(1f, MathF.Abs(flash.PeakCurrentKa)) / 30f, 0.3f), 0.6f, 1.6f) : flash.Kind == FlashKind.AnvilCrawler ? 0.45f : 0.65f;
            loudness = power * MathF.Pow(MathF.Max(near, 60f) / 100f, -0.6f) * (1f - MathX.SmoothStep(0.6f * ThunderRange, ThunderRange, near));
        }

        List<ChannelSegment> Heard(in LightningFlash flash)
        {
            for (int i = 0; i < ThunderCache; i++) { ref LightningFlash h = ref _heardFlash[i]; if (_heard[i] != null && _heard[i].Count > 0 && h.Seed == flash.Seed && h.Kind == flash.Kind && h.Positive == flash.Positive && h.PeakCurrentKa == flash.PeakCurrentKa && h.Origin.Equals(flash.Origin) && h.End.Equals(flash.End)) return _heard[i]; }
            int k = _heardNext; _heardNext = (k + 1) % ThunderCache; if (_heard[k] == null) _heard[k] = new List<ChannelSegment>(LightningChannel.MaxSegments);
            _heardFlash[k] = flash; _channel.Build(flash, _heard[k]); return _heard[k];
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            node.Set("version", 1).Set("rng", _rng); var w = new PackWriter();
            for (int i = 0; i < _clockCount; i++) { w.Int(_clocks[i].CellId); w.Float(_clocks[i].Progress); w.Float(_clocks[i].Next); }
            node.Set("clockCount", _clockCount).SetBytes("clocks", w.ToArray()); w = new PackWriter();
            // strokes, timing and geometry all follow from the seed and are worked out again on load
            for (int i = 0; i < _flashes.Count; i++)
            {
                LightningFlash f = _flashes[i]; w.Byte((byte)((int)f.Kind | (f.Positive ? 16 : 0))); w.Double(f.Time); w.Int(f.CellId); w.UInt(f.Seed); w.Vec(f.Origin); w.Vec(f.End); w.Float(f.PeakCurrentKa); w.Entity(f.Struck); w.Int(f.EventId);
            }
            node.Set("flashCount", _flashes.Count).SetBytes("flashes", w.ToArray());
        }

        public void Load(SaveNode node)
        {
            node.GetRandom("rng", _rng); _clockCount = Math.Max(0, node.GetInt("clockCount")); if (_clocks.Length < _clockCount) _clocks = new CellClock[_clockCount]; var r = new PackReader(node.GetBytes("clocks"));
            for (int i = 0; i < _clockCount; i++) { _clocks[i].CellId = r.Int(); _clocks[i].Progress = r.Float(); _clocks[i].Next = r.Float(); }
            _flashes.Clear(); int n = node.GetInt("flashCount"); r = new PackReader(node.GetBytes("flashes"));
            for (int i = 0; i < n; i++)
            {
                byte kind = r.Byte(); var f = new LightningFlash { Id = i + 1, Kind = (FlashKind)(kind & 15), Positive = (kind & 16) != 0, Time = r.Double(), CellId = r.Int(), Seed = r.UInt(), Origin = r.Vec(), End = r.Vec(), PeakCurrentKa = r.Float(), Struck = r.Entity(), EventId = r.Int() };
                FlashWaveform.Shape(ref f); _flashes.Add(f);
            }
            _layersKnown = false; _soundingUsed = null; for (int i = 0; i < ThunderCache; i++) _heard[i]?.Clear();
        }
    }
}
