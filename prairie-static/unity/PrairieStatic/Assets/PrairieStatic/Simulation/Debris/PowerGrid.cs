using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// The electrical side of the line: who is fed from where, what an arc does to the breaker in front of it, which lights go out, who has a
    /// generator, and how crews bring the rest back. Supply is always worked out by following the wires that are still up, never remembered.
    /// </summary>
    internal sealed class PowerGrid
    {
        const float PhaseVolts = 7200f, SourceOhms = 1.8f, OhmsPerKm = 0.75f; // 12.5 kV distribution fed by a small substation: 4 kA at the fence, 1.5 kA four kilometres out
        const float ArcVolts = 800f;             // drop along an arc of half a metre to a metre, V
        const float FirstDead = 2f, LaterDead = 5f; // s the recloser stays open before its first and its later tries
        const float Forget = 60f;                // s without a fault after which it counts from zero again
        const float Stable = 1f;                 // s supply must hold before anyone calls it restored
        const float BurnThrough = 1.5e6f;        // J at one place that melts a small conductor

        struct Zone
        {
            public int Feeder, Source, Gate, Attempts;
            public bool Open, Locked, Alive, Crew; public int Trips, Cause, Span, LastTrip, Lost, Back, Jobs, Done; public double TripAt, RecloseAt, ClosedAt, Good, RepairFrom, RepairBy;
        }
        struct Site
        {
            public int Node, Structure, Meter, Next; public EntityRef Serves; public bool Backup, Auto; public Vec2 Starter;
            public bool On, Running, Spent; public double Good, StartAt; public float Fuel; public int Lost;
        }

        readonly SimContext _ctx; readonly PowerLines _lines; readonly PowerNodeState[] _nodes; readonly PowerSpanState[] _spans; readonly FeederState[] _feeders; readonly FeederDef[] _defs;
        readonly Zone[] _z; readonly int[] _zoneOf, _parent, _order, _queue; readonly float[] _km, _burn; readonly List<int> _roots = new List<int>();
        readonly Site[] _sites; readonly Dictionary<EntityRef, int> _siteOf = new Dictionary<EntityRef, int>(); readonly Dictionary<int, int> _feederIndex = new Dictionary<int, int>(); readonly int[] _siteAt;
        readonly int[] _cameraNode; readonly bool[] _cameraLive; readonly int[] _cameraEvent; bool _changed; double _recheck;

        public PowerGrid(SimContext ctx, PowerLines lines, PowerNodeState[] nodes, PowerSpanState[] spans, FeederState[] feeders)
        {
            _ctx = ctx; _lines = lines; _nodes = nodes; _spans = spans; _feeders = feeders; _defs = ctx.District?.Feeders ?? Array.Empty<FeederDef>(); var nd = lines.NodeDefs; int n = nd.Length, m = spans.Length;
            _zoneOf = new int[m]; _parent = new int[n]; _order = new int[m]; _queue = new int[n]; _km = new float[n]; _burn = new float[m]; _z = new Zone[_defs.Length + 1]; _siteAt = new int[n];
            for (int i = 0; i < _defs.Length; i++) if (!_feederIndex.ContainsKey(_defs[i].Id)) _feederIndex.Add(_defs[i].Id, i);
            for (int i = 0; i < n; i++) { _parent[i] = -1; _siteAt[i] = -1; if (nd[i].Kind == PowerNodeKind.Source) _roots.Add(i); }
            if (_roots.Count == 0) for (int f = 0; f < _defs.Length; f++) if (lines.TryNode(_defs[f].SourceNode, out int r) && !_roots.Contains(r)) _roots.Add(r); // a district without a transmission tie starts at its substations

            // Walk outward once over the network as built. Order and parents never change; only what is still standing does.
            var seen = new bool[n]; var used = new bool[m]; int head = 0, tail = 0, k = 0; foreach (int r in _roots) { seen[r] = true; _queue[tail++] = r; }
            while (head < tail)
            {
                int a = _queue[head++];
                for (int j = 0; j < lines.Links(a); j++)
                {
                    int s = lines.Link(a, j); if (used[s]) continue; used[s] = true; _order[k++] = s; lines.EndsOf(s, out int x, out int y); int b = x == a ? y : x; if (seen[b]) continue; seen[b] = true; _parent[b] = s; _km[b] = _km[a] + lines.Length(s) * 0.001f; _queue[tail++] = b;
                }
            }
            for (int s = 0; s < m; s++) if (!used[s]) _order[k++] = s;

            int supply = _defs.Length; for (int s = 0; s < m; s++) _zoneOf[s] = _feederIndex.TryGetValue(lines.SpanDefs[s].Feeder, out int f) ? f : supply;
            for (int f = 0; f < _defs.Length; f++) // whatever lies between the tie and a feeder's own source belongs to the supply, whichever feeder it is filed under
                if (lines.TryNode(_defs[f].SourceNode, out int at)) for (int guard = 0; _parent[at] >= 0 && guard < n; guard++) { int s = _parent[at]; _zoneOf[s] = supply; at = Up(s, at); }
            for (int i = 0; i < _z.Length; i++)
            {
                int source = i < supply ? (lines.TryNode(_defs[i].SourceNode, out int q) ? q : -1) : _roots.Count > 0 ? _roots[0] : -1, gate = source;
                if (i < supply && source >= 0) for (int j = 0; j < lines.Links(source); j++) { int s = lines.Link(source, j), b = Up(s, source); if (_zoneOf[s] == i && nd[b].Kind == PowerNodeKind.Switch) gate = b; }
                _z[i] = new Zone { Feeder = i < supply ? i : -1, Source = source, Gate = gate, Attempts = i < supply ? Math.Max(0, _defs[i].RecloseAttempts) : 2, Alive = true, Good = 0.0 };
            }

            var sites = new List<Site>(); var props = ctx.District?.Props ?? Array.Empty<PropDef>(); var places = ctx.District?.Places ?? Array.Empty<PlaceDef>();
            for (int i = 0; i < n; i++)
            {
                PowerNodeDef d = nd[i]; if (d.Kind != PowerNodeKind.Consumer) continue;
                var site = new Site { Node = i, Serves = d.Serves.IsNone ? new EntityRef(EntityKind.PowerNode, d.Id) : new EntityRef(d.Serves.Kind, d.Serves.Id), Structure = d.Serves.Kind == EntityKind.Structure ? d.Serves.Id : -1, Meter = -1, Next = -1, Backup = d.Backup, Auto = true, Starter = d.Position.XZ, On = true, Fuel = MathF.Max(0f, d.BackupHours) * 3600f };
                foreach (PlaceDef p in places) if (p.Kind == PlaceKind.RelayStation && Vec2.Distance(p.Position.XZ, d.Position.XZ) < 60f) site.Auto = false; // the old set at the relay has no transfer switch: someone has to pull the cord
                float near = 60f; foreach (PropDef p in props) if (p.Model == "backup_generator" && Vec2.Distance(p.Pose.Position.XZ, d.Position.XZ) < near) { near = Vec2.Distance(p.Pose.Position.XZ, d.Position.XZ); site.Starter = p.Pose.Position.XZ; }
                _siteAt[i] = sites.Count; if (_siteOf.TryGetValue(site.Serves, out int first)) site.Next = first; _siteOf[site.Serves] = sites.Count; sites.Add(site);
            }
            _sites = sites.ToArray(); var cameras = ctx.District?.Cameras ?? Array.Empty<TowerCameraDef>(); _cameraNode = new int[cameras.Length]; _cameraLive = new bool[cameras.Length]; _cameraEvent = new int[cameras.Length];
            for (int i = 0; i < cameras.Length; i++) { _cameraLive[i] = true; _cameraNode[i] = lines.TryNode(cameras[i].PowerNode, out int c) ? c : _siteOf.TryGetValue(new EntityRef(EntityKind.TowerCamera, cameras[i].Id), out int q) ? _sites[q].Node : -1; }
            Energize(); Publish();
        }
        int Up(int span, int node) { _lines.EndsOf(span, out int a, out int b); return a == node ? b : a; }
        /// <summary>True when the first end of a span is the one nearer the substation.</summary>
        public bool FedFromA(int s) { _lines.EndsOf(s, out int a, out int b); return _parent[a] != s && (_parent[b] == s || _km[a] <= _km[b]); }
        public void Changed() => _changed = true;
        EntityRef Span(int s) => new EntityRef(EntityKind.PowerSpan, _lines.SpanDefs[s].Id);
        EntityRef Name(in Zone z) => z.Feeder >= 0 ? new EntityRef(EntityKind.Feeder, _defs[z.Feeder].Id) : z.Source >= 0 ? new EntityRef(EntityKind.PowerNode, _lines.NodeDefs[z.Source].Id) : EntityRef.None;
        Vec3 Place(in Zone z) => z.Gate >= 0 ? _lines.NodeDefs[z.Gate].Position : Vec3.Zero;
        int Log(SimEventType type, CauseKind cause, EntityRef subject, EntityRef source, int causeEvent, in Vec3 at, float v0 = 0f, float v1 = 0f, string note = null) =>
            _ctx.Events?.Add(new SimEvent { Type = type, Cause = cause, Subject = subject, Source = source, CauseId = causeEvent, Position = at, Value0 = v0, Value1 = v1, Note = note }) ?? 0;

        // faults

        /// <summary>
        /// Current finds a way it should not have. The arc burns until the breaker opens, throws molten metal at whatever is below, and may cut the
        /// wire it stands on. Dead lines do nothing here; a lasting fault on one is found when the breaker next closes.
        /// </summary>
        public void Fault(int s, in Vec3 at, EntityRef source, CauseKind cause, int causeEvent, float strength = 1f, string note = null)
        {
            ref PowerSpanState state = ref _spans[s]; double now = _ctx.Time; if (!state.Energized || now < state.ArcUntil) return;
            ref Zone z = ref _z[_zoneOf[s]]; bool service = _lines.IsService(s); _lines.EndsOf(s, out int a, out int b); float km = MathF.Min(_km[a], _km[b]); uint id = (uint)_lines.SpanDefs[s].Id;
            float amps = PhaseVolts / (SourceOhms + OhmsPerKm * km), clear = service ? 0.05f : 0.10f + 0.15f * SimRandom.Value01(id, 0xA2C0u + (uint)z.Trips), energy = amps * ArcVolts * clear * strength * (service ? 0.1f : 1f); // 240 V behind a transformer has little to give
            int e = Log(SimEventType.ElectricalArc, cause, Span(s), source, causeEvent, at, energy, clear, note); state.ArcUntil = now + clear; state.BreakPoint = at; if (state.Intact) state.LastEvent = e; _recheck = _recheck > now ? Math.Min(_recheck, state.ArcUntil) : state.ArcUntil;
            if (!service && !z.Open && z.TripAt == 0.0) { z.TripAt = state.ArcUntil; z.Cause = e; z.Span = s; }
            float ground = _ctx.Terrain != null ? _ctx.Terrain.Height(at.X, at.Z) : 0f; var below = new Vec3(at.X, ground, at.Z); // drops that fall ten metres arrive cooler than an arc in the grass
            _ctx.Fire?.TryIgnite(GroundCell.At(below), below, 1.1f * MathF.Sqrt(energy / 4e5f) * (at.Y - ground > 1.5f ? 0.55f : 1f), CauseKind.ElectricalFault, Span(s), e);
            _burn[s] += energy; if (state.Intact && !service && _burn[s] > BurnThrough) { _lines.Nearest(s, at, out float t, out _, out Vec3 p, out _); _lines.Break(s, t, p, Span(s), CauseKind.ElectricalFault, e, energy); }
        }

        void Trip(int i, double now)
        {
            ref Zone z = ref _z[i]; z.TripAt = 0.0; z.Open = true; z.Trips++; z.Locked = z.Trips > z.Attempts; z.RecloseAt = z.Locked ? 0.0 : now + (z.Trips == 1 ? FirstDead : LaterDead); _changed = true;
            z.LastTrip = Log(SimEventType.BreakerTripped, CauseKind.ElectricalFault, Name(z), Span(z.Span), z.Cause, Place(z), z.Trips, z.Locked ? 1f : 0f, z.Locked ? "locked out" : "will close again");
        }
        /// <summary>Closes and finds out the hard way whether the fault is gone. The one nearest the substation takes the current.</summary>
        void Reclose(int i, double now)
        {
            ref Zone z = ref _z[i]; z.Open = false; z.RecloseAt = 0.0; z.ClosedAt = now; Energize();
            for (int k = 0; k < _order.Length; k++) { int s = _order[k]; if (_zoneOf[s] == i && _spans[s].Energized && _lines.Shorted(s, out Vec3 at, out int origin)) { Fault(s, at, Span(s), CauseKind.ElectricalFault, origin, 1f, "closed onto the fault"); return; } }
        }

        // supply

        bool Conducts(int s, double now) => _spans[s].Intact || now < _spans[s].ArcUntil && _spans[s].Energized; // a parting wire draws its current out into an arc: what lies beyond goes dark when that dies
        void Energize()
        {
            _changed = false; double now = _ctx.Time; int head = 0, tail = 0; for (int i = 0; i < _nodes.Length; i++) _nodes[i].Energized = false; for (int i = 0; i < _roots.Count; i++) { _nodes[_roots[i]].Energized = true; _queue[tail++] = _roots[i]; }
            while (head < tail)
            {
                int a = _queue[head++];
                for (int j = 0; j < _lines.Links(a); j++) { int s = _lines.Link(a, j); if (_z[_zoneOf[s]].Open || !Conducts(s, now)) continue; int b = Up(s, a); if (_nodes[b].Energized) continue; _nodes[b].Energized = true; _queue[tail++] = b; }
            }
            for (int s = 0; s < _spans.Length; s++) { _lines.EndsOf(s, out int a, out int b); _spans[s].Energized = a >= 0 && !_z[_zoneOf[s]].Open && (_nodes[a].Energized || _nodes[b].Energized); }
        }

        /// <summary>What cut a node off, looking up the line it used to be fed by: an open breaker, else the first broken wire.</summary>
        void WhyDark(int node, out EntityRef source, out int cause)
        {
            source = EntityRef.None; cause = 0; int broken = -1;
            for (int guard = 0; _parent[node] >= 0 && guard <= _nodes.Length; guard++)
            {
                int s = _parent[node]; ref Zone z = ref _z[_zoneOf[s]]; if (z.Open) { source = Name(z); cause = z.Feeder >= 0 && z.Lost != 0 ? z.Lost : z.LastTrip; return; }
                if (broken < 0 && !_spans[s].Intact) broken = s; node = Up(s, node);
            }
            if (broken >= 0) { source = Span(broken); cause = _spans[broken].LastEvent; }
        }

        public void Tick(double now, float dt)
        {
            for (int i = 0; i < _z.Length; i++)
            {
                ref Zone z = ref _z[i]; if (z.TripAt > 0.0) { if (now >= z.TripAt) Trip(i, now); } else if (z.Open && !z.Locked && z.RecloseAt > 0.0 && now >= z.RecloseAt) Reclose(i, now); else if (!z.Open && z.Trips > 0 && now - z.ClosedAt > Forget) z.Trips = 0;
                if (z.RepairBy > 0.0) Work(i, now);
            }
            if (_recheck > 0.0 && now >= _recheck) { _changed = true; _recheck = 0.0; for (int s = 0; s < _spans.Length; s++) { double end = _spans[s].ArcUntil; if (end > now && (_recheck == 0.0 || end < _recheck)) _recheck = end; } }
            if (_changed) Energize();
            for (int i = 0; i < _z.Length; i++) if (_z[i].Feeder >= 0) Watch(ref _z[i], now);
            for (int i = 0; i < _sites.Length; i++) Serve(i, now, dt);
            Cameras(); if (_ctx.Tick % 60 == 17) { Meters(); Structures(); } Publish();
        }

        void Watch(ref Zone z, double now)
        {
            bool fed = !z.Open && z.Source >= 0 && _nodes[z.Source].Energized;
            if (!fed)
            {
                z.Good = -1.0; if (!z.Alive) return; z.Alive = false; EntityRef by = Name(z); int cause = z.LastTrip; if (!z.Open && z.Source >= 0) WhyDark(z.Source, out by, out cause);
                z.Lost = Log(SimEventType.FeederDeenergized, z.Crew ? CauseKind.Human : CauseKind.ElectricalFault, Name(z), by, cause, Place(z), z.Trips); return;
            }
            if (z.Good < 0.0) z.Good = now; if (z.Alive || now - z.Good < Stable) return;
            z.Alive = true; z.Back = Log(SimEventType.FeederRestored, z.Crew ? CauseKind.Human : CauseKind.Schedule, Name(z), z.Crew ? new EntityRef(EntityKind.Crew, 0) : Name(z), z.Lost, Place(z), z.Trips); z.Crew = false;
        }

        void Serve(int i, double now, float dt)
        {
            ref Site c = ref _sites[i]; ref PowerNodeState n = ref _nodes[c.Node]; Vec3 at = _lines.NodeDefs[c.Node].Position;
            if (n.Energized)
            {
                if (c.Good < 0.0) c.Good = now;
                if (!c.On && now - c.Good >= Stable)
                {
                    ref Zone z = ref _z[ZoneOfNode(c.Node)]; c.On = true; c.StartAt = 0.0; c.Spent = false; n.LastEvent = Log(SimEventType.ConsumerPowerRestored, CauseKind.Schedule, c.Serves, Name(z), Math.Max(z.Back, c.Lost), at); Light(c.Structure);
                }
                if (c.Running && now - c.Good > 5.0) { c.Running = false; n.OnBackup = false; } // sets run on for a moment before handing back
                return;
            }
            c.Good = -1.0;
            if (c.On)
            {
                c.On = false; WhyDark(c.Node, out EntityRef by, out int cause); c.Lost = n.LastEvent = Log(SimEventType.ConsumerLostPower, CauseKind.ElectricalFault, c.Serves, by, cause, at);
                c.StartAt = c.Backup && c.Auto && !c.Running ? now + 8.0 + 6.0 * SimRandom.Value01((uint)_lines.NodeDefs[c.Node].Id, 0xBACCu) : 0.0; Light(c.Structure); // sensing, cranking and warming up take eight to fourteen seconds
            }
            if (c.StartAt > 0.0 && now >= c.StartAt) { c.StartAt = 0.0; Start(i, new EntityRef(EntityKind.PowerNode, _lines.NodeDefs[c.Node].Id), CauseKind.Schedule); }
            if (!c.Running) return; c.Fuel -= dt; bool dry = c.Fuel <= 0f; if (!dry && (_ctx.Tick % 60 != 17 || Healthy(c))) return;
            c.Running = false; c.Spent = true; n.OnBackup = false; n.LastEvent = Log(SimEventType.ConsumerLostPower, dry ? CauseKind.Schedule : CauseKind.LossOfSupport, c.Serves, new EntityRef(EntityKind.PowerNode, _lines.NodeDefs[c.Node].Id), n.LastEvent, at, 0f, 0f, dry ? "generator out of fuel" : "generator lost with the building"); Light(c.Structure);
        }
        int ZoneOfNode(int node) => _parent[node] >= 0 ? _zoneOf[_parent[node]] : _z.Length - 1;

        // generators

        /// <summary>A neglected set does not start, nor does one under a collapsed building.</summary>
        bool Healthy(in Site c)
        {
            if (_lines.NodeDefs[c.Node].Condition < 0.5f) return false; if (c.Structure < 0) return true; StructureInstance b = _ctx.Structures?.Get(c.Structure); int parts = b?.Components?.Length ?? 0; return parts == 0 || !b.AnyDamage || b.RemainingComponents >= 0.6f * parts;
        }
        bool Start(int i, EntityRef by, CauseKind cause)
        {
            ref Site c = ref _sites[i]; if (!c.Backup || c.On || c.Running || c.Spent || !(c.Fuel > 0f) || !Healthy(c)) return false; ref PowerNodeState n = ref _nodes[c.Node];
            c.Running = true; n.OnBackup = true; n.LastEvent = Log(SimEventType.BackupPowerStarted, cause, c.Serves, by, c.Lost, _lines.NodeDefs[c.Node].Position, c.Fuel / 3600f); Light(c.Structure); return true;
        }
        public bool StartBackup(int node, EntityRef by) => node >= 0 && node < _siteAt.Length && _siteAt[node] >= 0 && Start(_siteAt[node], by, CauseKind.Human);
        /// <summary>Hand-started set within reach of a person, as a node index, or -1. Only those that would start now.</summary>
        public int StarterNear(Vec2 at, float reach)
        {
            for (int i = 0; i < _sites.Length; i++) { ref Site c = ref _sites[i]; if (c.Backup && !c.Auto && !c.On && !c.Running && !c.Spent && Vec2.Distance(at, c.Starter) < reach) return c.Node; } return -1;
        }

        // consumers

        public bool IsEnergized(EntityRef e)
        {
            switch (e.Kind)
            {
                case EntityKind.Pole: case EntityKind.PowerNode: return !_lines.TryNode(e.Id, out int n) || Live(n);
                case EntityKind.PowerSpan: return !_lines.TrySpan(e.Id, out int s) || _spans[s].Energized;
                case EntityKind.Feeder: return !_feederIndex.TryGetValue(e.Id, out int f) || _z[f].Alive;
            }
            if (_siteOf.TryGetValue(new EntityRef(e.Kind, e.Id), out int i)) { for (; i >= 0; i = _sites[i].Next) if (_sites[i].On || _sites[i].Running) return true; return false; }
            if (e.Kind == EntityKind.TowerCamera) { var cameras = _ctx.District.Cameras; for (int k = 0; k < _cameraNode.Length; k++) if (cameras[k].Id == e.Id) return _cameraNode[k] < 0 || Live(_cameraNode[k]); }
            return true; // not on this grid: whatever it runs on, a feeder cannot take it away
        }
        bool Live(int node) { int i = _siteAt[node]; return i < 0 ? _nodes[node].Energized : _sites[i].On || _sites[i].Running; }

        void Light(int structure)
        {
            if (structure < 0) return; StructureInstance b = _ctx.Structures?.Get(structure); if (b == null) return; b.Powered = IsEnergized(new EntityRef(EntityKind.Structure, structure));
        }
        void Structures() { for (int i = 0; i < _sites.Length; i++) Light(_sites[i].Structure); }

        /// <summary>The meter comes off with the wall it is screwed to and takes the service drop with it.</summary>
        void Meters()
        {
            for (int i = 0; i < _sites.Length; i++)
            {
                ref Site c = ref _sites[i]; int s = _parent[c.Node]; if (c.Structure < 0 || s < 0 || !_lines.IsService(s) || !_spans[s].Intact) continue; StructureInstance b = _ctx.Structures?.Get(c.Structure); if (b == null || !b.AnyDamage || b.Components == null || b.Archetype?.Components == null) continue;
                if (c.Meter < 0)
                {
                    Vec3 local = b.Pose.InverseTransformPoint(_lines.NodeDefs[c.Node].Position); float best = float.MaxValue; var parts = b.Archetype.Components;
                    for (int k = 0; k < parts.Length; k++) { if (parts[k].ExposedArea <= 0f) continue; Vec3 q = Shapes.Abs(parts[k].Local.InverseTransformPoint(local)) - parts[k].HalfExtents; float d = Vec3.Max(q, Vec3.Zero).SqrLength; if (d < best) { best = d; c.Meter = k; } }
                    if (c.Meter < 0) continue;
                }
                if (c.Meter >= b.Components.Length) continue; ComponentState state = b.Components[c.Meter]; if (state.Status < ComponentStatus.Detached) continue;
                float t = FedFromA(s) ? 0.97f : 0.03f; _lines.Break(s, t, _lines.WirePoint(s, t, 0), new EntityRef(EntityKind.StructureComponent, c.Structure, b.Archetype.Components[c.Meter].Id), CauseKind.LossOfSupport, state.LastEvent, 0f);
            }
        }

        /// <summary>The instrument system owns camera feeds. Until it knows any cameras, their loss is still put on record here.</summary>
        void Cameras()
        {
            bool owned = _ctx.Instruments?.Cameras != null && _ctx.Instruments.Cameras.Count > 0;
            for (int i = 0; i < _cameraNode.Length; i++)
            {
                int n = _cameraNode[i]; bool live = n < 0 || Live(n); if (live == _cameraLive[i]) continue; _cameraLive[i] = live; if (owned) continue; TowerCameraDef d = _ctx.District.Cameras[i]; int site = _siteAt[n], cause = live || site < 0 || _sites[site].Lost == 0 ? _nodes[n].LastEvent : _sites[site].Lost;
                int e = Log(live ? SimEventType.CameraFeedRestored : SimEventType.CameraFeedLost, CauseKind.ElectricalFault, new EntityRef(EntityKind.TowerCamera, d.Id), new EntityRef(EntityKind.PowerNode, _lines.NodeDefs[n].Id), cause, d.Position); _cameraEvent[i] = e;
            }
        }

        void Publish()
        {
            for (int i = 0; i < _feeders.Length; i++) { Zone z = _z[i]; _feeders[i] = new FeederState { Energized = !z.Open && (z.Source < 0 || _nodes[z.Source].Energized), Faulted = z.Locked, Trips = z.Trips, NextReclose = z.RecloseAt, LastEvent = Math.Max(z.LastTrip, Math.Max(z.Lost, z.Back)), RestoreAt = z.RepairBy }; }
        }

        // crews

        public void RequestRepair(int feederId, double completeAt)
        {
            if (!_feederIndex.TryGetValue(feederId, out int i)) return; ref Zone z = ref _z[i]; double now = _ctx.Time; if (double.IsNaN(completeAt)) completeAt = now; z.RepairFrom = now; z.RepairBy = Math.Max(completeAt, now + SimConstants.TickDt); z.Done = 0; z.Jobs = CountJobs(i);
            bool line = false; for (int s = 0; s < _zoneOf.Length; s++) line |= _zoneOf[s] == i && !_lines.IsService(s) && _lines.Broken(s);
            z.Crew = true; if (!line && !z.Open) return; // a house's own wire is mended with the rest of the feeder live
            if (!z.Open) { z.LastTrip = Log(SimEventType.BreakerTripped, CauseKind.Human, Name(z), new EntityRef(EntityKind.Crew, 0), z.Lost, Place(z), z.Trips, 0f, "opened for repair"); z.Open = true; _changed = true; }
            z.Locked = true; z.TripAt = z.RecloseAt = 0.0; // tagged open before anyone climbs
        }
        /// <summary>0..1 share of the damage on a feeder that crews have already put right; 1 when nothing is being repaired.</summary>
        public float Progress(int feederId) => !_feederIndex.TryGetValue(feederId, out int i) || _z[i].RepairBy <= 0.0 ? 1f : _z[i].Jobs == 0 ? 0f : MathX.Saturate(_z[i].Done / (float)_z[i].Jobs);

        bool Theirs(int s, int zone) => _zoneOf[s] == zone || _zoneOf[s] == _z.Length - 1; // whoever restores a feeder starts with what feeds it
        int CountJobs(int zone) { int n = 0; for (int k = 0; k < _order.Length; k++) { int s = _order[k]; if (!Theirs(s, zone)) continue; if (_lines.Broken(s)) n++; int far = FarEnd(s); if (far >= 0 && _parent[far] == s && _lines.NeedsWork(far)) n++; } return n; }
        int FarEnd(int s) { _lines.EndsOf(s, out int a, out int b); return a < 0 ? -1 : FedFromA(s) ? b : a; }
        bool FixNext(int zone, EntityRef crew, int cause)
        {
            for (int k = 0; k < _order.Length; k++)
            {
                int s = _order[k]; if (!Theirs(s, zone)) continue; int far = FarEnd(s); if (far >= 0 && _lines.NeedsWork(far)) { _lines.RepairPole(far, crew, cause); return true; }
                if (_lines.Broken(s)) { _lines.RepairSpan(s, crew, cause); _burn[s] = 0f; _changed = true; return true; }
            }
            return false;
        }
        /// <summary>Crews work outward from the substation, one pole or span after another, and close the breaker when the last is up.</summary>
        void Work(int i, double now)
        {
            ref Zone z = ref _z[i]; var crew = new EntityRef(EntityKind.Crew, 0); int cause = z.LastTrip != 0 ? z.LastTrip : z.Lost, due = (int)((now - z.RepairFrom) / (z.RepairBy - z.RepairFrom) * z.Jobs);
            while (z.Done < due && z.Done < z.Jobs - 1 && FixNext(i, crew, cause)) z.Done++;
            if (now < z.RepairBy) return; while (FixNext(i, crew, cause)) { }
            for (int s = 0; s < _burn.Length; s++) if (Theirs(s, i)) _burn[s] = 0f;
            Close(ref z, now); Close(ref _z[_z.Length - 1], now); z.RepairBy = z.RepairFrom = 0.0; z.Jobs = z.Done = 0; _changed = true;
        }
        static void Close(ref Zone z, double now) { z.Open = z.Locked = false; z.Trips = 0; z.TripAt = z.RecloseAt = 0.0; z.ClosedAt = now; }

        public void Save(SaveNode node)
        {
            var zones = node.Array_("zones"); var sites = node.Array_("sites"); node.SetFloats("burn", _burn).Set("recheck", _recheck).Set("changed", _changed);
            for (int i = 0; i < _z.Length; i++)
            {
                Zone z = _z[i]; zones.AddObject().Set("open", z.Open).Set("lock", z.Locked).Set("alive", z.Alive).Set("crew", z.Crew).Set("trips", z.Trips).Set("cause", z.Cause).Set("span", z.Span).Set("last", z.LastTrip).Set("lost", z.Lost).Set("back", z.Back).Set("jobs", z.Jobs).Set("done", z.Done)
                    .Set("trip", z.TripAt).Set("close", z.RecloseAt).Set("closed", z.ClosedAt).Set("good", z.Good).Set("from", z.RepairFrom).Set("by", z.RepairBy);
            }
            for (int i = 0; i < _sites.Length; i++)
            {
                Site c = _sites[i]; if (c.On && c.Good == 0.0 && !c.Running && c.Lost == 0) continue; PowerNodeState n = _nodes[c.Node];
                sites.AddObject().Set("i", i).Set("on", c.On).Set("run", c.Running).Set("spent", c.Spent).Set("good", c.Good).Set("start", c.StartAt).Set("fuel", c.Fuel).Set("lost", c.Lost).Set("e", n.LastEvent);
            }
            var cameras = node.Array_("cameras"); for (int i = 0; i < _cameraLive.Length; i++) { cameras.Add(_cameraLive[i] ? 1 : 0); cameras.Add(_cameraEvent[i]); }
        }
        public void Load(SaveNode node)
        {
            var zones = node["zones"]; var sites = node["sites"]; float[] burn = node.GetFloats("burn"); for (int s = 0; s < _burn.Length; s++) _burn[s] = burn != null && s < burn.Length ? burn[s] : 0f; _recheck = node.GetDouble("recheck");
            for (int i = 0; i < _z.Length; i++)
            {
                ref Zone z = ref _z[i]; var o = i < zones.Count ? zones[i] : SaveNode.NewObject(); z.Open = o.GetBool("open"); z.Locked = o.GetBool("lock"); z.Alive = o.GetBool("alive", true); z.Crew = o.GetBool("crew"); z.Trips = o.GetInt("trips"); z.Cause = o.GetInt("cause"); z.Span = o.GetInt("span"); z.LastTrip = o.GetInt("last"); z.Lost = o.GetInt("lost"); z.Back = o.GetInt("back"); z.Jobs = o.GetInt("jobs"); z.Done = o.GetInt("done");
                z.TripAt = o.GetDouble("trip"); z.RecloseAt = o.GetDouble("close"); z.ClosedAt = o.GetDouble("closed"); z.Good = o.GetDouble("good"); z.RepairFrom = o.GetDouble("from"); z.RepairBy = o.GetDouble("by");
            }
            for (int i = 0; i < _sites.Length; i++) { ref Site c = ref _sites[i]; c.On = true; c.Running = c.Spent = false; c.Good = c.StartAt = 0.0; c.Lost = 0; c.Meter = -1; c.Fuel = MathF.Max(0f, _lines.NodeDefs[c.Node].BackupHours) * 3600f; }
            for (int k = 0; k < sites.Count; k++)
            {
                var o = sites[k]; int i = o.GetInt("i", -1); if (i < 0 || i >= _sites.Length) continue; ref Site c = ref _sites[i]; c.On = o.GetBool("on"); c.Running = o.GetBool("run"); c.Spent = o.GetBool("spent"); c.Good = o.GetDouble("good"); c.StartAt = o.GetDouble("start"); c.Fuel = o.GetFloat("fuel"); c.Lost = o.GetInt("lost"); _nodes[c.Node].LastEvent = o.GetInt("e"); _nodes[c.Node].OnBackup = c.Running;
            }
            var cameras = node["cameras"]; for (int i = 0; i < _cameraLive.Length; i++) { bool has = cameras.Count > i * 2 + 1; _cameraLive[i] = !has || cameras[i * 2].AsInt != 0; _cameraEvent[i] = has ? cameras[i * 2 + 1].AsInt : 0; }
            Energize(); _changed = node.GetBool("changed"); Structures(); Publish();
        }
    }
}
