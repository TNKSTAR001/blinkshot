using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public enum RadarTruckState : byte { Stowed, Raising, Operating, Lowering }

    /// <summary>
    /// Doppler radar sites. Each dish sweeps in simulated time, samples the shared atmosphere along its beam and publishes a sweep a moment after it
    /// is complete, so players always look at the recent past. See <see cref="RadarSweeper"/> for the measurement and <see cref="RadarDetector"/> for
    /// the markers. Markers come from the sweep alone; the event log separately notes what was really there, for the review afterwards.
    /// </summary>
    public sealed class RadarSystem : IRadar
    {
        /// <summary>A feature followed from sweep to sweep. Its motion is what lets a workstation draw a projected path.</summary>
        struct Track { public int Id, Hits, EventId; public RadarMarkerKind Kind; public Vec2 Position, Motion; public double Time, EventTime; public float Strength; public bool Taken; }

        sealed class Site
        {
            public RadarSiteDef Def; public RadarSweeper Sweeper; public RadarDetector Detector; public RadarHistory History; public RadarRainfall Rain; public RadarScan Pending; public byte[] PendingWhole, PendingStorm;
            public bool Online, Powered = true, OwnSupply = true, Started, Examined; public RadarTruckState Truck; public double TruckUntil; public int NextIndex, NextTilt, NextTrack = 1; public readonly List<Track> Tracks = new List<Track>(16);
        }

        /// <summary>Ticks over which a finished sweep is examined, so it reaches the screen a little over two seconds after the dish completes it.</summary>
        const int AnalysisTicks = 140;
        /// <summary>Float arrays kept ready for loops and maps, bytes over all sites. Older sweeps are decoded when asked for.</summary>
        const long ExpandedBudget = 24L << 20;
        /// <summary>Most gates in one sweep, 4.8 MB as floats. A finely divided circle gives up its outer range to stay within it: 720 rays of 250 m gates reach 104 km.</summary>
        const int MaxCells = 300000;

        /// <summary>The dish was already turning before the chase began, so a first picture arrives within a couple of seconds. Set before Init.</summary>
        public bool PrimeFirstSweep = true;

        public string Name => "Radar";
        SimContext _ctx; readonly List<Site> _sites = new List<Site>(); readonly List<RadarSiteDef> _defs = new List<RadarSiteDef>(); readonly VortexState[] _vortices = new VortexState[32]; readonly StormCellState[] _cells = new StormCellState[16];

        public IReadOnlyList<RadarSiteDef> Sites => _defs;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _sites.Clear(); _defs.Clear(); var radars = ctx.District?.Radars; if (radars == null) return; long bytes = 0;
            for (int i = 0; i < radars.Length; i++) if (radars[i] != null) { var d = Checked(radars[i]); _defs.Add(d); bytes += 16L * d.RaysPerScan * GateCount(d); }
            int expanded = bytes > 0 ? (int)MathF.Min(RadarHistory.MaxScans, ExpandedBudget / bytes) : 8;
            foreach (var d in _defs) _sites.Add(Build(d, expanded));
        }

        Site Build(RadarSiteDef d, int expanded)
        {
            int rays = d.RaysPerScan, gates = GateCount(d); var s = new Site { Def = d }; s.Sweeper = new RadarSweeper(d, rays, gates, _ctx); s.Detector = new RadarDetector(d, rays, gates);
            s.History = new RadarHistory(rays, gates, s.Sweeper.Receiver.VelocityStep, Math.Max(4, expanded)); s.Rain = new RadarRainfall(rays, gates, d.GateSpacing, (0.5f + RadarSweeper.FirstGateIndex(d)) * d.GateSpacing);
            s.History.Prewarm(s.History.Expanded + 2);
            // A site draws grid power only if the district wired one to it; otherwise it has its own generator like any real radar.
            var nodes = _ctx.District.PowerNodes; if (nodes != null) foreach (var n in nodes) if (n != null && n.Serves.Kind == EntityKind.RadarSite && n.Serves.Id == d.Id) s.OwnSupply = false;
            s.Online = !d.Mobile; return s;
        }

        /// <summary>Copy with every missing or impossible value replaced by that of an ordinary weather radar.</summary>
        static RadarSiteDef Checked(RadarSiteDef d)
        {
            float Or(float v, float lo, float hi, float fallback) => v > 0f ? MathX.Clamp(v, lo, hi) : fallback; var t = new List<float>(); if (d.Tilts != null) foreach (float x in d.Tilts) if (x >= -0.5f && x <= 60f) t.Add(x); if (t.Count == 0) t.Add(0.5f);
            var c = new RadarSiteDef
            {
                Id = d.Id, Code = d.Code, Name = d.Name, Position = d.Position, AntennaHeight = Or(d.AntennaHeight, 2f, 120f, d.Mobile ? 4f : 20f), BeamWidth = Or(d.BeamWidth, 0.2f, 5f, 0.95f), GateSpacing = Or(d.GateSpacing, 25f, 1000f, 250f), MaxRange = Or(d.MaxRange, 5000f, 300000f, 60000f),
                Nyquist = Or(d.Nyquist, 8f, 120f, 28f), SecondsPerTilt = Or(d.SecondsPerTilt, 1f, 300f, 14f), Tilts = t.ToArray(), RaysPerScan = d.RaysPerScan > 0 ? MathX.Clamp(d.RaysPerScan, 60, 1440) : 360, Mobile = d.Mobile
            };
            c.MaxRange = (GateCount(c) + RadarSweeper.FirstGateIndex(c)) * c.GateSpacing; return c;
        }
        static int GateCount(RadarSiteDef d) => MathX.Clamp((int)(d.MaxRange / d.GateSpacing + 0.01f) - RadarSweeper.FirstGateIndex(d), 16, MaxCells / d.RaysPerScan);

        Site Find(int siteId) { for (int i = 0; i < _sites.Count; i++) if (_sites[i].Def.Id == siteId) return _sites[i]; return null; }

        // ---------------------------------------------------------------- queries

        public IReadOnlyList<RadarScan> Scans(int siteId) { var s = Find(siteId); return s != null ? s.History : (IReadOnlyList<RadarScan>)Array.Empty<RadarScan>(); }

        /// <summary>Newest completed sweep at the tilt closest to the one asked for, or null.</summary>
        public RadarScan Latest(int siteId, float tilt) => LatestAt(siteId, tilt, double.MaxValue);

        /// <summary>What a player could have had on screen at a time: the newest sweep finished by then. Used by Chase Review.</summary>
        public RadarScan LatestAt(int siteId, float tilt, double time)
        {
            var s = Find(siteId); if (s == null) return null; int best = -1; float off = float.MaxValue;
            for (int i = s.History.Count - 1; i >= 0; i--) { var c = s.History.Peek(i); if (c.EndTime > time) continue; float d = MathF.Abs(c.Tilt - tilt); if (d < off - 1e-4f) { off = d; best = i; } }
            return best >= 0 ? s.History[best] : null;
        }

        public float BeamHeight(int siteId, float tilt, float range) { var s = Find(siteId); return s == null ? 0f : s.Def.AntennaHeight + RadarGeometry.Rise(tilt, MathF.Max(0f, range)); }
        public bool SiteOnline(int siteId) { var s = Find(siteId); return s != null && s.Online; }

        /// <summary>Compass bearing the dish points at now, radians, for a turning sweep line. -1 when it is not scanning.</summary>
        public float AntennaBearing(int siteId, double time)
        {
            var s = Find(siteId); if (s == null || !s.Online || !s.Sweeper.Active) return -1f; var c = s.Sweeper.Scan; double f = (time - c.StartTime) / Math.Max(1e-3, c.EndTime - c.StartTime); return (float)((f - Math.Floor(f)) * Math.PI * 2.0);
        }

        /// <summary>
        /// Storm motion as the workstation knows it, m/s: the best-followed rotation or hail core, else the forecast right-mover. Feeds the
        /// storm-relative velocity product and projected paths.
        /// </summary>
        public Vec2 StormMotion(int siteId)
        {
            var s = Find(siteId); int best = -1; if (s != null) for (int i = 0; i < s.Tracks.Count; i++) if (s.Tracks[i].Hits >= 3 && (best < 0 || s.Tracks[i].Hits > s.Tracks[best].Hits)) best = i;
            return best >= 0 ? s.Tracks[best].Motion : Forecast();
        }
        Vec2 Forecast() { var p = _ctx.Weather?.Sounding; return p != null ? p.StormMotionRight : Vec2.Zero; }

        /// <summary>Radar-estimated rain since the start, or null for an unknown site.</summary>
        public RadarRainMap RainMap(int siteId) => Find(siteId)?.Rain.Map;
        /// <summary>Radar-estimated rain at a map position, mm. NaN outside coverage.</summary>
        public float RainEstimate(int siteId, Vec2 position)
        {
            var s = Find(siteId); if (s == null) return float.NaN; var m = s.Rain.Map; Vec2 d = position - s.Def.Position.XZ; return m.Millimetres(RadarGeometry.RayAt(m.Rays, MathX.Bearing(d)), (int)MathF.Floor((d.Length - m.FirstGate) / m.GateSpacing + 0.5f));
        }
        static float LowestTilt(RadarSiteDef d) { float t = d.Tilts[0]; foreach (float x in d.Tilts) t = MathF.Min(t, x); return t; }

        // ---------------------------------------------------------------- operation

        public void Tick(double time, float dt)
        {
            if (_ctx?.Weather == null) return;
            for (int i = 0; i < _sites.Count; i++) Advance(_sites[i], time, i);
        }

        void Advance(Site s, double time, int phase)
        {
            if ((_ctx.Tick + phase * 7) % 15 == 0 || !s.Started) s.Powered = s.OwnSupply || _ctx.Power == null || _ctx.Power.IsEnergized(new EntityRef(EntityKind.RadarSite, s.Def.Id));
            if (s.Def.Mobile) TendTruck(s, time); bool online = s.Powered && (!s.Def.Mobile || s.Truck == RadarTruckState.Operating);
            if (!online) { if (s.Online || s.Sweeper.Active) Halt(s); s.Online = false; return; }
            if (!s.Sweeper.Active) { StartSweep(s, !s.Started && PrimeFirstSweep && !s.Def.Mobile ? time - s.Def.SecondsPerTilt : time); s.Started = true; } s.Online = true;

            // Extra samples once the processor is more than three seconds behind, so a scope full of storms still keeps up.
            float late = s.Sweeper.Ray < s.Sweeper.Rays ? (float)(time - s.Sweeper.Scan.RayTime(s.Sweeper.Ray)) : 0f; s.Sweeper.Work(time, (int)(s.Sweeper.Budget * (1f + MathX.Clamp(0.25f * (late - 3f), 0f, 3f))));
            if (s.Pending == null && s.Sweeper.SamplingDone && time >= s.Sweeper.Scan.EndTime)
            {
                s.Pending = s.Sweeper.Detach(); s.PendingWhole = s.Sweeper.Whole.ToArray(); s.PendingStorm = s.Sweeper.Storm.ToArray(); s.Detector.Begin(s.Pending); if (s.Pending.Tilt == LowestTilt(s.Def)) s.Rain.Begin(s.Pending); StartSweep(s, s.Pending.EndTime);
            }
            else if (s.Pending != null) { int rays = 1 + 2 * s.Def.RaysPerScan / AnalysisTicks; bool summed = s.Rain.Step(rays), read = s.Examined || (s.Examined = s.Detector.Step(rays)); if (summed && read) Publish(s, time); }
        }

        void StartSweep(Site s, double start) { if (s.NextTilt >= s.Def.Tilts.Length) s.NextTilt = 0; s.Sweeper.Begin(s.NextIndex++, s.NextTilt, start, s.History); s.NextTilt = (s.NextTilt + 1) % s.Def.Tilts.Length; }

        /// <summary>Power or mast lost: the sweep in progress never reaches anyone.</summary>
        void Halt(Site s)
        {
            if (s.Sweeper.Active) Return(s, s.Sweeper.Detach()); if (s.Pending != null) { Return(s, s.Pending); s.Pending = null; s.PendingWhole = s.PendingStorm = null; s.Examined = false; s.Detector.Cancel(); s.Rain.Cancel(); } s.NextTilt = 0;
        }
        static void Return(Site s, RadarScan c) { s.History.Return(c.Reflectivity); s.History.Return(c.Velocity); s.History.Return(c.Correlation); s.History.Return(c.Width); }

        void Publish(Site s, double time)
        {
            var scan = s.Pending; s.Pending = null; s.Examined = false; s.Detector.Finish(scan.Markers); var self = new EntityRef(EntityKind.RadarSite, s.Def.Id);
            int done = _ctx.Events.Add(new SimEvent { Type = SimEventType.RadarScanCompleted, Cause = CauseKind.Schedule, Subject = self, Position = s.Def.Position, Value0 = scan.Tilt, Value1 = scan.Markers.Count, Value2 = scan.Index });
            Follow(s, scan, time, self, done); s.History.Add(scan, s.PendingWhole, s.PendingStorm); s.PendingWhole = s.PendingStorm = null;
        }

        // ---------------------------------------------------------------- radar trucks

        /// <summary>Seconds to put the stabilisers down and raise the dish, and to pack it away again.</summary>
        public const float RaiseSeconds = 45f, StowSeconds = 20f;
        const float MaxTruckSlope = 5f, MaxRaiseWind = 20f, MaxDishWind = 32f;

        /// <summary>Whether a radar truck may set up here. The reason is a sentence for the player, null when nothing is wrong.</summary>
        public bool CanDeploy(int siteId, in Vec3 position, out string reason)
        {
            reason = null; var s = Find(siteId); if (s == null || !s.Def.Mobile) { reason = "Only a radar truck can be set up in the field."; return false; }
            if (s.Truck != RadarTruckState.Stowed) { reason = "Stow the dish and raise the stabilisers before moving the truck."; return false; }
            var t = _ctx.Terrain; if (t != null)
            {
                float slope = MathF.Acos(MathX.Clamp(t.Normal(position.X, position.Z).Y, -1f, 1f)) * MathX.Rad2Deg; if (slope > MaxTruckSlope) { reason = "The ground slopes " + (int)MathF.Round(slope) + " degrees here. The stabilisers can level the truck up to 5."; return false; }
                if (_ctx.Ground != null && _ctx.Ground.WaterDepth(position.X, position.Z) > 0.05f) { reason = "The stabilisers cannot stand in water."; return false; }
            }
            float wind = _ctx.Weather != null ? _ctx.Weather.SampleWind(position + new Vec3(0f, 5f, 0f), 5f, _ctx.Time).XZ.Length : 0f; if (wind > MaxRaiseWind) { reason = "Wind is " + (int)MathF.Round(wind) + " m/s here. The dish can only be raised below 20."; return false; }
            return true;
        }

        /// <summary>Starts setting up. The first sweep begins <see cref="RaiseSeconds"/> later. A new position starts a new loop.</summary>
        public bool Deploy(int siteId, in Vec3 position)
        {
            if (!CanDeploy(siteId, position, out _)) return false; var s = Find(siteId);
            if ((position - s.Def.Position).SqrLength > 2500f) { s.History.Clear(); s.Tracks.Clear(); } s.Def.Position = position; s.Sweeper.Place(position); s.Truck = RadarTruckState.Raising; s.TruckUntil = _ctx.Time + RaiseSeconds; return true;
        }
        /// <summary>Starts packing up. The truck may drive once <see cref="TruckState"/> reads Stowed.</summary>
        public bool Stow(int siteId)
        {
            var s = Find(siteId); if (s == null || !s.Def.Mobile || s.Truck == RadarTruckState.Stowed || s.Truck == RadarTruckState.Lowering) return false; s.Truck = RadarTruckState.Lowering; s.TruckUntil = _ctx.Time + StowSeconds; return true;
        }
        public RadarTruckState TruckState(int siteId) { var s = Find(siteId); return s != null ? s.Truck : RadarTruckState.Stowed; }

        void TendTruck(Site s, double time)
        {
            if (s.Truck == RadarTruckState.Raising && time >= s.TruckUntil) s.Truck = RadarTruckState.Operating; else if (s.Truck == RadarTruckState.Lowering && time >= s.TruckUntil) s.Truck = RadarTruckState.Stowed;
            // the drive gives up before the dish does
            else if ((s.Truck == RadarTruckState.Operating || s.Truck == RadarTruckState.Raising) && _ctx.Tick % 30 == 0 && _ctx.Weather.SampleWind(s.Def.Position + new Vec3(0f, 5f, 0f), 5f, time).XZ.Length > MaxDishWind) Stow(s.Def.Id);
        }

        // ---------------------------------------------------------------- following features

        static int Group(RadarMarkerKind k) => k == RadarMarkerKind.DebrisSignature ? 1 : k == RadarMarkerKind.HailCore ? 2 : 0;

        void Follow(Site s, RadarScan scan, double time, EntityRef self, int scanEvent)
        {
            var tracks = s.Tracks; for (int i = tracks.Count - 1; i >= 0; i--) { var t = tracks[i]; if (time - t.Time > 120.0) { tracks.RemoveAt(i); continue; } t.Taken = false; tracks[i] = t; }
            for (int m = 0; m < scan.Markers.Count; m++)
            {
                var k = scan.Markers[m]; int best = -1; float bestD = float.MaxValue;
                for (int i = 0; i < tracks.Count; i++)
                {
                    var t = tracks[i]; float gap = (float)(k.Time - t.Time); if (t.Taken || Group(t.Kind) != Group(k.Kind) || gap < 0f) continue;
                    float d = Vec2.Distance(k.Position, t.Position + t.Motion * gap); if (d < 1200f + 14f * MathF.Min(gap, 120f) && d < bestD) { bestD = d; best = i; }
                }
                if (best < 0)
                {
                    if (tracks.Count >= 32) continue; var t = new Track { Id = s.NextTrack++, Hits = 1, Kind = k.Kind, Position = k.Position, Motion = Forecast(), Time = k.Time, Strength = k.Strength, Taken = true };
                    k.Confidence *= 0.85f; k.Motion = t.Motion; Announce(ref t, k, self, scanEvent); tracks.Add(t); scan.Markers[m] = k; continue;
                }
                var u = tracks[best]; float dt = MathF.Max(1f, (float)(k.Time - u.Time)); u.Hits++;
                // Alpha-beta filter that behaves as if the forecast motion were already worth three looks: one jumpy fix cannot fling the arrow.
                int n = Math.Min(u.Hits + 3, 12); float alpha = 2f * (2f * n - 1f) / (n * (n + 1f)), beta = 6f / (n * (n + 1f)); Vec2 predicted = u.Position + u.Motion * dt, miss = k.Position - predicted;
                u.Position = predicted + miss * alpha; u.Motion += miss * (beta / dt); float speed = u.Motion.Length; if (speed > 40f) u.Motion *= 40f / speed;
                u.Time = k.Time; u.Taken = true; k.Motion = u.Motion; k.Confidence = MathX.Clamp(k.Confidence * (1f + 0.08f * MathF.Min(3f, u.Hits - 1f)), 0.05f, 0.95f); // a feature seen again is easier to believe
                Announce(ref u, k, self, scanEvent); u.Kind = k.Kind; u.Strength = k.Strength; tracks[best] = u; scan.Markers[m] = k;
            }
        }

        /// <summary>Logs a feature when it first looks real, when it becomes tornadic, and then only on a marked change.</summary>
        void Announce(ref Track t, in RadarMarker k, EntityRef self, int scanEvent)
        {
            if (k.Kind == RadarMarkerKind.HailCore) return; bool first = t.EventId == 0 && (t.Hits >= 2 ? k.Confidence >= 0.25f : k.Confidence >= 0.5f), upgrade = t.EventId != 0 && k.Kind == RadarMarkerKind.TornadicRotation && t.Kind == RadarMarkerKind.Rotation;
            bool changed = t.EventId != 0 && k.Time - t.EventTime >= 60.0 && MathF.Abs(k.Strength - t.Strength) > 0.25f * t.Strength; if (!first && !upgrade && !changed) return;
            var e = new SimEvent
            {
                Type = k.Kind == RadarMarkerKind.DebrisSignature ? SimEventType.DebrisSignature : SimEventType.RotationMarker, Subject = self, Position = Vec3.FromXZ(k.Position, k.BeamHeight), Value0 = k.Strength, Value1 = k.Confidence, Value2 = (float)k.Kind,
                Note = k.Kind == RadarMarkerKind.DebrisSignature ? "debris signature" : k.Kind == RadarMarkerKind.TornadicRotation ? "tight rotation" : "rotation"
            };
            Explain(ref e, k, scanEvent); t.EventId = _ctx.Events.Add(e); t.EventTime = k.Time;
        }

        /// <summary>
        /// Links a marker to what was really there: the vortex under it and its touchdown, else the parent storm. Done after the marker is final, so
        /// the truth can explain a marker but never shape it. A marker with nothing beneath it is recorded as the instrument's mistake.
        /// </summary>
        void Explain(ref SimEvent e, in RadarMarker k, int scanEvent)
        {
            double at = Math.Max(0.0, k.Time); e.CauseId = scanEvent; float best = 2500f + k.Diameter; int id = 0;
            if (_ctx.Vortices != null) { int n = _ctx.Vortices.GetVortices(at, _vortices); for (int i = 0; i < n; i++) { float d = Vec2.Distance(_vortices[i].Foot.XZ, k.Position); if (_vortices[i].NodeCount > 0 && _vortices[i].Kind != VortexKind.HorizontalTube && d < best) { best = d; id = _vortices[i].Id; } } }
            if (id != 0)
            {
                e.Source = new EntityRef(EntityKind.Vortex, id); e.Cause = CauseKind.Wind; int found = LastEvent(e.Source, SimEventType.TornadoTouchdown); if (found == 0) found = LastEvent(e.Source, SimEventType.VortexFormed); if (found != 0) e.CauseId = found; return;
            }
            best = 7000f; int c = _ctx.Weather.GetCells(at, _cells); for (int i = 0; i < c; i++) { float d = Vec2.Distance(_cells[i].MesoCenter, k.Position); if (d < best) { best = d; id = _cells[i].Id; e.Source = new EntityRef(EntityKind.StormCell, id); } }
            if (e.Source.IsNone) { e.Cause = CauseKind.SensorLimit; e.Note = "false marker: nothing was rotating there"; return; }
            e.Cause = CauseKind.Wind; int storm = LastEvent(e.Source, SimEventType.MesocycloneTightened); if (storm == 0) storm = LastEvent(e.Source, SimEventType.StormPhaseChanged); if (storm != 0) e.CauseId = storm;
        }
        int LastEvent(EntityRef subject, SimEventType type)
        {
            var log = _ctx.Events; for (int i = log.Count - 1, seen = 0; i >= 0 && seen < 20000; i--, seen++) { var e = log[i]; if (e.Type == type && e.Subject.Kind == subject.Kind && e.Subject.Id == subject.Id) return e.Id; } return 0;
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            var list = node.Array_("sites");
            foreach (var s in _sites)
            {
                var n = list.AddObject(); n.Set("id", s.Def.Id).Set("online", s.Online).Set("powered", s.Powered).Set("started", s.Started).Set("nextIndex", s.NextIndex).Set("nextTilt", s.NextTilt).Set("nextTrack", s.NextTrack); if (s.Def.Mobile) n.Set("truck", (int)s.Truck).Set("truckUntil", s.TruckUntil).Set("position", s.Def.Position);
                s.Sweeper.Save(n.Object("sweep")); s.Rain.Save(n.Object("rain"));
                if (s.Pending != null) { var p = n.Object("pending"); SaveScan(p, s.Pending, s.PendingWhole, s.PendingStorm); p.Set("steps", s.Detector.Steps); }
                var h = n.Array_("scans"); for (int i = 0; i < s.History.Count; i++) SaveScan(h.AddObject(), s.History.Peek(i), s.History.Whole(i), s.History.Storm(i));
                var tr = n.Array_("tracks"); foreach (var t in s.Tracks) tr.AddObject().Set("id", t.Id).Set("hits", t.Hits).Set("event", t.EventId).Set("kind", (int)t.Kind).Set("p", t.Position).Set("m", t.Motion).Set("t", t.Time).Set("et", t.EventTime).Set("s", t.Strength);
            }
        }
        static void SaveScan(SaveNode n, RadarScan c, byte[] whole, byte[] storm)
        {
            n.Set("index", c.Index).Set("tilt", c.Tilt).Set("start", c.StartTime).Set("end", c.EndTime).Set("storm", Convert.ToBase64String(storm)); if (whole != null) n.Set("whole", Convert.ToBase64String(whole)); if (c.Markers.Count == 0) return;
            var a = n.Array_("markers"); foreach (var m in c.Markers) a.AddObject().Set("k", (int)m.Kind).Set("p", m.Position).Set("h", m.BeamHeight).Set("s", m.Strength).Set("c", m.Confidence).Set("d", m.Diameter).Set("m", m.Motion).Set("t", m.Time);
        }

        public void Load(SaveNode node)
        {
            var list = node["sites"];
            for (int i = 0; i < list.Count; i++)
            {
                var n = list[i]; var s = Find(n.GetInt("id", -1)); if (s == null) continue; Halt(s); s.History.Clear(); s.Tracks.Clear();
                s.Online = n.GetBool("online"); s.Powered = n.GetBool("powered", true); s.Started = n.GetBool("started"); s.NextIndex = n.GetInt("nextIndex"); s.NextTrack = n.GetInt("nextTrack", 1);
                if (s.Def.Mobile) { s.Truck = (RadarTruckState)n.GetInt("truck"); s.TruckUntil = n.GetDouble("truckUntil"); s.Def.Position = n.GetVec3("position"); s.Sweeper.Place(s.Def.Position); }
                var h = n["scans"]; for (int k = 0; k < h.Count; k++) s.History.Add(LoadScan(s, h[k], out var whole, out var storm), whole, storm);
                s.Sweeper.Load(n["sweep"], s.History); s.NextTilt = n.GetInt("nextTilt");
                if (n.Has("pending"))
                {
                    var p = n["pending"]; s.Pending = LoadScan(s, p, out s.PendingWhole, out s.PendingStorm); byte[] codes = null; s.Pending.Reflectivity = s.History.Rent(); s.Pending.Velocity = s.History.Rent(); s.Pending.Correlation = s.History.Rent(); s.Pending.Width = s.History.Rent();
                    RadarHistory.Unpack(s.PendingWhole, s.Pending, s.Pending.Rays, s.Sweeper.Receiver.VelocityStep, ref codes); s.Detector.Begin(s.Pending); int rays = 1 + 2 * s.Def.RaysPerScan / AnalysisTicks; for (int k = p.GetInt("steps"); k > 0; k--) s.Examined = s.Detector.Step(rays);
                }
                s.Rain.Load(n["rain"], s.Pending);
                var tr = n["tracks"]; for (int k = 0; k < tr.Count; k++) { var t = tr[k]; s.Tracks.Add(new Track { Id = t.GetInt("id"), Hits = t.GetInt("hits"), EventId = t.GetInt("event"), Kind = (RadarMarkerKind)t.GetInt("kind"), Position = t.GetVec2("p"), Motion = t.GetVec2("m"), Time = t.GetDouble("t"), EventTime = t.GetDouble("et"), Strength = t.GetFloat("s") }); }
            }
        }
        static RadarScan LoadScan(Site s, SaveNode n, out byte[] whole, out byte[] storm)
        {
            var c = new RadarScan { SiteId = s.Def.Id, Index = n.GetInt("index"), Tilt = n.GetFloat("tilt"), StartTime = n.GetDouble("start"), EndTime = n.GetDouble("end"), Rays = s.Sweeper.Rays, Gates = s.Sweeper.Gates, GateSpacing = s.Def.GateSpacing, FirstGate = 0.5f * s.Def.GateSpacing + RadarSweeper.FirstGateIndex(s.Def) * s.Def.GateSpacing };
            storm = RadarHistory.Bytes(n.GetString("storm")); whole = n.Has("whole") ? RadarHistory.Bytes(n.GetString("whole")) : null; var a = n["markers"];
            for (int i = 0; i < a.Count; i++) { var m = a[i]; c.Markers.Add(new RadarMarker { Kind = (RadarMarkerKind)m.GetInt("k"), Position = m.GetVec2("p"), BeamHeight = m.GetFloat("h"), Strength = m.GetFloat("s"), Confidence = m.GetFloat("c"), Diameter = m.GetFloat("d"), Motion = m.GetVec2("m"), Time = m.GetDouble("t") }); }
            return c;
        }
    }
}
