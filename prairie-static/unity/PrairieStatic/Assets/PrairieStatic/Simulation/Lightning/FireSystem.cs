using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Fire outdoors and in buildings. Nothing burns by script: a strike, an arc or an ember brings heat, the fuel at that spot decides what comes
    /// of it, and from there wind, moisture, slope, oxygen, rain and hoses decide where it goes.
    ///
    /// Outdoors a node is one 4 m cell that a line of flame crosses at the speed measured for that fuel and wind. In buildings a node is one
    /// component that lights from its neighbours or from hot gas, breathes through whatever openings the structure has, and is out of the rain
    /// until the parts above it are gone. This file holds the entry points; ground, buildings and saving are in the other parts.
    /// </summary>
    public sealed partial class FireSystem : IFire
    {
        /// <summary>Most cells and parts that can burn at once. A bigger front waits its turn instead of being dropped.</summary>
        public const int MaxNodes = 4096;
        const int GroundEvery = 6, BuildingEvery = 12, AirEvery = 30;
        const float BuildingDt = BuildingEvery / (float)SimConstants.TickRate;

        enum Place : byte { Ground, Building, Tree }
        /// <summary>Working data of a node that nobody else needs to see.</summary>
        struct BurnDetail
        {
            public Place Where; public int Slot, Building, Incident;
            /// <summary>Ground: share of the cell the flame front has crossed, heat of the fuel alight behind it (MJ), speed it last moved at, where it came in from (0 = a spark inside the cell), directions still to light.</summary>
            public float Front, Pool, Speed; public Vec2 Inbound; public ushort Open; public bool NearWall, Marked, Reborn;
            /// <summary>Ground: where flames entered the cell, and the head of the fire while it is inside: a point running straight downwind.</summary>
            public Vec2 Origin, Run; public bool Running;
            /// <summary>Buildings: 0..1 of full burning, heat and char not yet handed to the structure, and whether it only went dark for want of air.</summary>
            public float Vigour, Dose, Charred; public bool Starved;
            /// <summary>Seconds of smoulder left, seconds under more water than the flames can boil off.</summary>
            public float Delay, Soaked;
            /// <summary>When this run of flames began (a spot fire starts small again), when the node was last advanced, when it went out.</summary>
            public double Lit, Stepped, Out;
        }
        struct Incident { public int LastEvent; public double Started; public float Area, NextMark; public int Active, Parts; public bool Wet; public EntityRef WaterBy; public Vec3 At; }

        public string Name => "Fire";
        public IReadOnlyList<FireNode> Nodes => _nodes; public IReadOnlyList<EmberState> Embers => _embers.Flakes;
        public float TotalHeatRelease { get; private set; }
        public bool AnyActive => _active > 0;
        /// <summary>Ground burnt so far, m2, counting only what has actually been consumed.</summary>
        public float BurnedArea { get; private set; }

        SimContext _ctx; SimRandom _rng = new SimRandom(1UL, 1UL); int _tick, _nextId, _active;
        readonly PoolList<FireNode> _nodes = new PoolList<FireNode>(MaxNodes); readonly BurnDetail[] _more = new BurnDetail[MaxNodes];
        /// <summary>Per ground node and direction: way covered toward the neighbour 0..1, the neighbour's slot, 1/m scaled by slope, unit vector (east, north).</summary>
        readonly float[] _progress = new float[MaxNodes * FireGrid.Directions], _reach = new float[MaxNodes * FireGrid.Directions]; readonly int[] _next = new int[MaxNodes * FireGrid.Directions]; readonly Vec2[] _toward = new Vec2[MaxNodes * FireGrid.Directions];
        readonly PoolList<Incident> _incidents = new PoolList<Incident>(16); readonly FireGrid _grid = new FireGrid(); readonly List<BuildingFire> _buildings = new List<BuildingFire>();
        readonly EmberField _embers = new EmberField(); readonly SmokeField _smoke = new SmokeField(); bool _loose; Aabb _flames = Aabb.Empty;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _rng = ctx.Rng("Fire"); _tick = 0; _nextId = 1; _active = 0; TotalHeatRelease = 0f; BurnedArea = 0f; _nodes.Clear(); _incidents.Clear(); _buildings.Clear(); _embers.Clear(); _smoke.Clear(); _grid.Init(ctx); _loose = false; _flames = Aabb.Empty; _roads = Array.Empty<RoadWatch>();
        }

        public void Tick(double time, float dt)
        {
            if (_ctx == null) return; _tick++;
            if (_nodes.Count > 0)
            {
                for (int i = 0, n = _nodes.Count; i < n; i++) if (_more[i].Where != Place.Building && (_nodes.Items[i].Id + _tick) % GroundEvery == 0) StepOutdoors(i, time);
                for (int p = _tick % AirEvery; p < _grid.PageCount; p += AirEvery) if (_tick - (long)_grid.Pages[p].Touched < 3 * AirEvery) _grid.Sample(p, time, false);
            }
            for (int b = _buildings.Count - 1; b >= 0; b--) if ((_tick + 5 * b) % BuildingEvery == 0) StepBuilding(b, time);
            if (_loose && _tick % GroundEvery == 2) Sweep(time);
            StepEmbers(time, dt); StepSmoke(time); StepRoads(time);
            if (_tick % GroundEvery == 5) Tally();
        }

        /// <summary>Adds up the heat and notes where open flames are, for the road check.</summary>
        void Tally()
        {
            float sum = 0f; Aabb box = Aabb.Empty; for (int i = 0; i < _nodes.Count; i++) { ref FireNode n = ref _nodes.Items[i]; sum += n.HeatRelease; if (n.FlameHeight > 0.5f) box.Encapsulate(n.Position); } TotalHeatRelease = sum; _flames = box;
        }

        // ---------------------------------------------------------------- ignition

        /// <summary>What a heat source finds at a place: the part that takes it, how much heat that part needs, and what came of it.</summary>
        struct Finding
        {
            public bool Any; public Place Where; public int Index, Building; public EntityRef Fuel; public Vec3 At; public float Energy, Need, Share, Moisture, Extinction, Score; public IgnitionOutcome Outcome; public string Note;
        }

        /// <summary>
        /// Every ignition in the game passes through here. energyScore 1 is a 30 kA stroke with about 70 ms of continuing current; use
        /// FireFuel.ArcScore for an electrical arc in joules. A strike or arc also reaches dry parts behind the surface it hits; an ember only what it touches.
        /// </summary>
        public IgnitionOutcome TryIgnite(EntityRef target, in Vec3 position, float energyScore, CauseKind cause, EntityRef source, int causeEvent) => Ignite(target, position, energyScore, cause, source, causeEvent, -1);

        IgnitionOutcome Ignite(EntityRef target, Vec3 position, float energy, CauseKind cause, EntityRef source, int causeEvent, int incident)
        {
            if (_ctx == null || !position.IsFinite || !(energy > 0f)) return IgnitionOutcome.None; energy = MathF.Min(energy, 6f); double time = _ctx.Time;
            Finding f = Examine(target, position, energy, cause); if (f.Outcome != IgnitionOutcome.None && _nodes.Count >= MaxNodes) f.Outcome = IgnitionOutcome.None;
            bool burning = f.Where == Place.Ground && f.Any && f.Index >= 0 && _grid.Node[f.Index] >= 0; if (cause == CauseKind.Fire && (f.Outcome == IgnitionOutcome.None || burning)) return f.Outcome; // embers that come to nothing are not worth a line in the log
            int ev = Log(SimEventType.IgnitionEvaluated, cause, target.IsNone || target.Kind == EntityKind.World ? f.Fuel : target, source, causeEvent, position, energy, f.Moisture, (float)f.Outcome, f.Note); if (f.Outcome == IgnitionOutcome.None || burning) return f.Outcome;
            bool flame = f.Outcome == IgnitionOutcome.Flame, spread = incident >= 0; if (!spread) incident = _incidents.Add(new Incident { Started = time, NextMark = 250f, At = f.At });
            int id = Log(flame ? spread ? SimEventType.FireSpread : SimEventType.FireIgnited : SimEventType.FireSmoldering, cause, f.Fuel, source, ev, f.At, energy, f.Moisture, f.Need, f.Note); _incidents.Items[incident].LastEvent = id;
            BurnState state = flame ? BurnState.Flaming : BurnState.Smoldering;
            switch (f.Where)
            {
                case Place.Ground: StartGround(f.Index, Vec2.Zero, f.At.XZ, incident, time, time, state, id); break;
                case Place.Tree: StartTree(f.Index, incident, time, state, id); break;
                default: StartPart(f.Building, f.Index, incident, time, state, id); break;
            }
            return f.Outcome;
        }

        Finding Examine(EntityRef target, Vec3 position, float energy, CauseKind cause)
        {
            var best = new Finding { Note = "nothing here burns", Fuel = target, At = position };
            switch (target.Kind)
            {
                case EntityKind.StructureComponent: case EntityKind.Structure: ExamineBuilding(target.Id, position, energy, cause, ref best); return best;
                case EntityKind.Tree: ExamineTree(target.Id, position, energy, ref best); if (best.Outcome == IgnitionOutcome.None) ExamineGround(position, 0.6f * energy, ref best); return best;
                // the pole itself is hard to light; what matters is the current running into the grass around its foot
                case EntityKind.Pole: ExamineGround(position, 0.8f * energy, ref best); return best;
                case EntityKind.Vehicle: ExamineGround(position, 0.5f * energy, ref best); return best;
                default:
                    int slot = _grid.Find(GroundCells.Index(position.X), GroundCells.Index(position.Z)); if (slot < 0) slot = SlotOf(position.X, position.Z);
                    if (slot >= 0 && _grid.FuelAt(slot) == GroundFuel.Building) { int s = StructureAt(position); if (s >= 0) { ExamineBuilding(s, position, energy, cause, ref best); return best; } }
                    ExamineGround(position, energy, ref best); return best;
            }
        }

        /// <summary>Keeps the better of two findings: flames before a smoulder before nothing, then whichever is closer to lighting.</summary>
        static void Weigh(ref Finding best, ref Finding f)
        {
            f.Any = true; f.Outcome = FireFuel.Outcome(f.Energy, f.Need, f.Share, f.Moisture, f.Extinction); f.Score = (int)f.Outcome * 100f + (float.IsInfinity(f.Need) ? 0f : MathF.Min(50f, f.Energy / f.Need)); if (!best.Any || f.Score > best.Score) best = f;
        }

        void ExamineGround(Vec3 position, float energy, ref Finding best)
        {
            int slot = SlotOf(position.X, position.Z); if (slot < 0) return; GroundFuel fuel = _grid.FuelAt(slot); _grid.Cell(slot, out int ix, out int iz); var self = new EntityRef(EntityKind.GroundCell, GroundCells.Pack(ix, iz));
            if (!FireFuel.Burns(fuel)) { if (!best.Any) best.Fuel = self; return; }
            if (_grid.Node[slot] >= 0) { best = new Finding { Any = true, Where = Place.Ground, Index = slot, Fuel = self, At = _grid.Point(slot), Moisture = _nodes.Items[_grid.Node[slot]].Moisture, Outcome = _nodes.Items[_grid.Node[slot]].State == BurnState.Smoldering ? IgnitionOutcome.Smolder : _nodes.Items[_grid.Node[slot]].State == BurnState.Extinguished ? IgnitionOutcome.None : IgnitionOutcome.Flame, Note = "already burning" }; return; }
            if (_grid.Burned[slot] > 200) { if (!best.Any) { best.Fuel = self; best.Note = "already burnt"; } return; }
            FireFuel.GroundTraits t = FireFuel.Traits(fuel); float m = _grid.Moisture(slot), need = FireFuel.HeatToFlame(t.Heat, m, t.Extinction, _grid.Cured[slot]);
            var f = new Finding { Where = Place.Ground, Index = slot, Building = -1, Fuel = self, At = new Vec3(position.X, _grid.Height[slot], position.Z), Energy = energy, Need = need, Share = t.Smoulder, Moisture = m, Extinction = t.Extinction }; Weigh(ref best, ref f); if (best.Where != Place.Ground || best.Index != slot) return;
            best.Note = f.Outcome == IgnitionOutcome.Flame ? "dry grass and stems caught at once" : f.Outcome == IgnitionOutcome.Smolder ? "smouldering in the thatch" : m >= t.Extinction ? "too wet to burn" : FireFuel.CuringFactor(_grid.Cured[slot]) < 0.05f ? "too green to burn" : "not enough heat to light it";
        }

        int SlotOf(float x, float z) => SlotOf(GroundCells.Index(x), GroundCells.Index(z));
        int SlotOf(int ix, int iz) { int slot = _grid.Slot(ix, iz, out bool created); if (created) _grid.Sample(slot / FireGrid.Cells, _ctx.Time, true); return slot; }

        // ---------------------------------------------------------------- water

        /// <summary>
        /// Water from a hose or a tanker, called once per tick while it flows. litres is the flow in litres per second, as the contract says, so
        /// one call delivers a sixtieth of it. What lands on fuel wets it and has to be boiled off before that fuel can burn.
        /// </summary>
        public void ApplyWater(in Vec3 position, float radius, float litres, EntityRef by)
        {
            if (_ctx == null || !position.IsFinite || !(litres > 0f)) return; float r = radius > 0f ? MathX.Clamp(radius, 0.5f, 40f) : 1f, amount = MathF.Min(litres, 20000f) * SimConstants.TickDt;
            _ctx.Ground?.AddWater(position.X, position.Z, amount, r); if (_nodes.Count == 0) return;
            int x0 = GroundCells.Index(position.X - r - 2f), x1 = GroundCells.Index(position.X + r + 2f), z0 = GroundCells.Index(position.Z - r - 2f), z1 = GroundCells.Index(position.Z + r + 2f); float total = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int iz = z0; iz <= z1; iz++)
                    for (int ix = x0; ix <= x1; ix++)
                    {
                        float dx = (ix + 0.5f) * GroundCells.Size - position.X, dz = (iz + 0.5f) * GroundCells.Size - position.Z, share = MathX.Saturate((r + 2f - MathF.Sqrt(dx * dx + dz * dz)) / 4f); if (share <= 0f) continue; if (pass == 0) { total += share; continue; }
                        int slot = SlotOf(ix, iz); if (slot < 0 || !FireFuel.Burns(_grid.FuelAt(slot))) continue; _grid.Hose[slot] = MathF.Min(4f, _grid.Hose[slot] + amount * share / (total * GroundCells.Area)); _grid.Refresh(slot);
                        int node = _grid.Node[slot]; if (node >= 0) _incidents.Items[_more[node].Incident].WaterBy = by;
                    }
            WetBuildings(position, r, amount / (MathX.Pi * r * r), by);
        }

        // ---------------------------------------------------------------- queries

        /// <summary>Soot in the air at a point, g/m3, outdoors and inside rooms that have filled with smoke. Visibility in metres is about 0.45 divided by it.</summary>
        public float SmokeDensity(in Vec3 position)
        {
            if (!position.IsFinite) return 0f; float inside = 0f;
            for (int i = 0; i < _buildings.Count; i++) { BuildingFire h = _buildings[i]; Vec3 l = h.Home.Pose.InverseTransformPoint(position); if (l.X * l.X + l.Z * l.Z > h.Radius * h.Radius || l.Y > h.Top) continue; int room = h.RoomAt(l); if (room >= 0) inside = MathF.Max(inside, h.Smoke[room]); }
            return MathF.Max(inside, _smoke.Density(position));
        }

        // ---------------------------------------------------------------- shared bookkeeping

        int Log(SimEventType type, CauseKind cause, EntityRef subject, EntityRef source, int causeId, Vec3 at, float v0, float v1, float v2, string note) =>
            _ctx.Events == null ? 0 : _ctx.Events.Add(new SimEvent { Type = type, Cause = cause, Subject = subject, Source = source, CauseId = causeId, Position = at, Value0 = v0, Value1 = v1, Value2 = v2, Note = note });

        static bool Alight(BurnState s) => s == BurnState.Smoldering || s == BurnState.Flaming || s == BurnState.Decaying;

        int AddNode(in FireNode n, in BurnDetail b) { int i = _nodes.Add(n); _nodes.Items[i].Id = _nextId++; _more[i] = b; _active++; _incidents.Items[b.Incident].Active++; return i; }

        /// <summary>Every change of state goes through here, so the counts and the end of an incident can never disagree with the nodes.</summary>
        void Change(int i, BurnState to, double time)
        {
            ref FireNode n = ref _nodes.Items[i]; bool was = Alight(n.State), now = Alight(to); n.State = to; if (was == now) return; ref Incident c = ref _incidents.Items[_more[i].Incident];
            if (now) { _active++; c.Active++; return; }
            _active--; c.Active--; _more[i].Out = time; n.HeatRelease = 0f; n.FlameHeight = 0f; if (to == BurnState.BurnedOut) n.Smoke = 0f; _loose = true; if (c.Active > 0) return;
            bool wet = to == BurnState.Extinguished || c.Wet; float lasted = (float)(time - c.Started);
            c.LastEvent = Log(wet ? SimEventType.FireExtinguished : SimEventType.FireBurnedOut, wet ? CauseKind.Water : CauseKind.Fire, n.Fuel, wet ? c.WaterBy : EntityRef.None, c.LastEvent, n.Position, c.Area, lasted, c.Parts, wet ? c.WaterBy.IsNone ? "rain and wet fuel stopped it" : "water put it out" : "ran out of fuel");
        }

        /// <summary>Takes away nodes that have gone cold. Burnt ground is remembered by the grid, burnt parts by the building.</summary>
        void Sweep(double time)
        {
            _loose = false;
            for (int i = _nodes.Count - 1; i >= 0; i--)
            {
                ref FireNode n = ref _nodes.Items[i]; if (Alight(n.State)) continue; bool cold = n.State == BurnState.BurnedOut ? time - _more[i].Out > (_nodes.Count > MaxNodes / 2 ? 0.5 : _more[i].Where == Place.Building ? 45.0 : 12.0) : n.Temperature < 55f; if (!cold) { _loose = true; continue; }
                RemoveNode(i);
            }
        }
        void RemoveNode(int i)
        {
            Unlink(i); int last = _nodes.Count - 1; _nodes.RemoveSwap(i); if (i != last) { _more[i] = _more[last]; Array.Copy(_progress, last * FireGrid.Directions, _progress, i * FireGrid.Directions, FireGrid.Directions); Array.Copy(_reach, last * FireGrid.Directions, _reach, i * FireGrid.Directions, FireGrid.Directions); Array.Copy(_next, last * FireGrid.Directions, _next, i * FireGrid.Directions, FireGrid.Directions); Array.Copy(_toward, last * FireGrid.Directions, _toward, i * FireGrid.Directions, FireGrid.Directions); Link(i); }
            _more[last] = default;
        }
        void Unlink(int i)
        {
            ref BurnDetail b = ref _more[i]; if (b.Where == Place.Ground) _grid.Node[b.Slot] = -1; else if (b.Where == Place.Building) _buildings[b.Building].Node[b.Slot] = _nodes.Items[i].State == BurnState.BurnedOut ? BuildingFire.Spent : BuildingFire.Idle;
        }
        void Link(int i) { ref BurnDetail b = ref _more[i]; if (b.Where == Place.Ground) _grid.Node[b.Slot] = i; else if (b.Where == Place.Building) _buildings[b.Building].Node[b.Slot] = i; }

        int NodeById(int id) { for (int i = 0; i < _nodes.Count; i++) if (_nodes.Items[i].Id == id) return i; return -1; }

        // ---------------------------------------------------------------- embers

        /// <param name="chance">Expected embers this step.</param><param name="grams">Typical flake; a heavy one burns longer and lands hotter.</param>
        void MaybeThrow(int i, Vec3 at, Vec3 air, float chance, float lift, float grams)
        {
            if (_embers.Full || !(chance > 0f) || _rng.Next01() >= chance) return; float mass = MathX.Clamp(_rng.LogNormal(grams, 0.8f), 0.02f, 4f), life = MathX.Clamp(9f * MathF.Pow(mass / 0.35f, 0.35f) * _rng.LogNormal(1f, 0.4f), 2f, 45f);
            var drift = new Vec3(_rng.Gaussian() * 1.2f, 0f, _rng.Gaussian() * 1.2f); _embers.Throw(at + new Vec3(_rng.Range(-1.6f, 1.6f), 0f, _rng.Range(-1.6f, 1.6f)), air * 0.5f + drift + new Vec3(0f, lift, 0f), air, lift * _rng.Range(0.8f, 1.5f), mass, life, _nodes.Items[i].Id, _more[i].Incident, _nodes.Items[i].CauseEvent);
        }

        void StepEmbers(double time, float dt)
        {
            for (int i = _embers.Flakes.Count - 1; i >= 0; i--)
            {
                bool alive = _embers.Move(i, dt); Vec3 p = _embers.Flakes.Items[i].Position; if (!alive || !p.IsFinite) { _embers.Remove(i); continue; }
                if ((i + _tick) % 6 != 0) continue; float ground = _ctx.Terrain != null ? _ctx.Terrain.Height(p.X, p.Z) : 0f, h = p.Y - ground;
                if (h <= 0.25f) { Land(i, new Vec3(p.X, ground, p.Z), EntityRef.None); continue; }
                if (h < 40f) { int s = StructureAt(p); if (s >= 0) { Land(i, p, new EntityRef(EntityKind.Structure, s)); continue; } }
                if (_ctx.Weather != null) { Vec3 w = _ctx.Weather.SampleWind(p, h, time); if (w.IsFinite) _embers.From[i].Air = w; }
            }
        }

        /// <summary>
        /// A landed ember goes through the same ignition rule as a strike, with far less heat: what is left of its mass, fanned by the wind.
        /// Only the drier fuels catch, and only from the larger flakes.
        /// </summary>
        void Land(int i, Vec3 at, EntityRef target)
        {
            EmberState e = _embers.Flakes.Items[i]; EmberField.Origin o = _embers.From[i]; _embers.Remove(i); float wind = o.Air.Flat.Length, energy = 0.52f * MathF.Pow(MathF.Max(0.01f, e.Mass) / 0.35f, 0.30f) * (1f + 0.02f * MathF.Min(wind, 25f)) * MathX.Saturate(0.4f + 0.2f * e.Life);
            Ignite(target, at, energy, CauseKind.Fire, new EntityRef(EntityKind.Fire, o.Node), o.Event, o.Incident);
        }

        /// <summary>Id of the structure whose outline contains a point at or below its roof line, -1 when there is none.</summary>
        int StructureAt(Vec3 p)
        {
            var all = _ctx.Structures?.All; if (all == null) return -1;
            for (int i = 0; i < all.Count; i++)
            {
                StructureInstance s = all[i]; if (s?.Archetype == null) continue; Vec3 h = s.Archetype.HalfExtents, d = p - s.Pose.Position; float r = h.X + h.Z; if (d.X * d.X + d.Z * d.Z > r * r) continue;
                Vec3 l = s.Pose.InverseTransformPoint(p); if (MathF.Abs(l.X) > h.X + 0.3f || MathF.Abs(l.Z) > h.Z + 0.3f) continue; float eave = s.Archetype.EaveHeight > 0f ? s.Archetype.EaveHeight : h.Y, ridge = MathF.Max(s.Archetype.RidgeHeight, eave), across = MathF.Min(MathF.Abs(l.X) / MathF.Max(0.1f, h.X), MathF.Abs(l.Z) / MathF.Max(0.1f, h.Z));
                if (l.Y <= MathX.Lerp(ridge, eave, MathX.Saturate(across)) + 0.3f) return s.Id;
            }
            return -1;
        }

        // ---------------------------------------------------------------- smoke

        /// <summary>Smoke leaving a fire, g, with the heat that carries it up, MJ. It is gathered by page and let go as puffs a few times a second.</summary>
        void AddSmoke(int page, float grams, float heat, Vec3 at)
        {
            if (!(grams > 0f)) return; ref FireGrid.Page p = ref _grid.Pages[page]; if (p.SmokeMass <= 0f) { p.SmokeAt = at; p.SmokeMass = grams; p.SmokeHeat = heat; if (_ctx.Time - p.SmokeSince > 1.0) p.SmokeSince = _ctx.Time - 0.1; return; }
            p.SmokeMass += grams; p.SmokeHeat += heat; p.SmokeAt += (at - p.SmokeAt) * (grams / p.SmokeMass);
        }

        void StepSmoke(double time)
        {
            if (_tick % 15 == 7) ReleaseSmoke(time); if (_tick % 6 != 3 || _smoke.Puffs.Count == 0) return;
            for (int i = _smoke.Puffs.Count - 1; i >= 0; i--)
            {
                if ((i + _tick / 6) % 5 == 0) { ref SmokeField.Puff p = ref _smoke.Puffs.Items[i]; p.Ground = _ctx.Terrain != null ? _ctx.Terrain.Height(p.Position.X, p.Position.Z) : 0f; if (_ctx.Weather != null) { Vec3 w = _ctx.Weather.SampleWind(p.Position, MathF.Max(2f, p.Position.Y - p.Ground), time); if (w.IsFinite) p.Air = w; } }
                if (!_smoke.Move(i, 0.1f)) _smoke.Remove(i);
            }
            _smoke.Measure();
        }

        /// <summary>
        /// Lets go one puff from wherever most smoke has gathered. A small fire therefore streams, and a kilometre of front shares the same number of
        /// puffs by making each of them wider.
        /// </summary>
        void ReleaseSmoke(double time)
        {
            int best = -1, smoking = 0; float most = 0.05f; for (int p = 0; p < _grid.PageCount; p++) { float m = _grid.Pages[p].SmokeMass; if (m <= 0f) continue; smoking++; if (m > most) { most = m; best = p; } }
            if (best < 0) return; int reach = smoking > 60 ? 2 : smoking > 9 ? 1 : 0; float mass = 0f, heat = 0f; Vec3 at = Vec3.Zero; double since = time - 0.25; int bx = _grid.Pages[best].X, bz = _grid.Pages[best].Z;
            for (int dz = -reach; dz <= reach; dz++) for (int dx = -reach; dx <= reach; dx++)
            {
                int slot = _grid.Find((bx + dx) << 3, (bz + dz) << 3); if (slot < 0) continue; ref FireGrid.Page p = ref _grid.Pages[slot / FireGrid.Cells]; if (p.SmokeMass <= 0f) continue;
                mass += p.SmokeMass; heat += p.SmokeHeat; at += p.SmokeAt * p.SmokeMass; since = Math.Min(since, Math.Max(p.SmokeSince, time - 30.0)); p.SmokeMass = p.SmokeHeat = 0f; p.SmokeSince = time;
            }
            at = at / mass; float ground = _ctx.Terrain != null ? _ctx.Terrain.Height(at.X, at.Z) : 0f, power = heat * 1e6f / (float)(time - since); Vec3 air = _ctx.Weather != null ? _ctx.Weather.SampleWind(at, MathF.Max(2f, at.Y - ground), time) : Vec3.Zero; if (!air.IsFinite) air = Vec3.Zero;
            // buoyancy flux g Q / (pi rho cp T) for the 65 % of the heat that goes up with the smoke
            float width = reach == 0 ? 3.5f : 16f * reach; _smoke.Release(new SmokeField.Puff { Position = at, Width = width, Depth = 0.6f * MathF.Min(width, 8f), Mass = mass, Buoyancy = 9.4e-6f * 0.65f * power, Ground = ground, Air = air }); _smoke.Measure();
        }
    }
}
