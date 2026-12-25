using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim.Content
{
    /// <summary>
    /// Bookkeeping for building a district in code. Work in two passes: first everything that shapes the ground (river, roads, pads, fields),
    /// then GradeLand, then everything that stands on it, so heights written into the definition come from the finished terrain.
    /// </summary>
    public sealed class DistrictBuilder
    {
        struct Gap { public Vec2 At; public float Half; }

        public readonly DistrictDef D; public readonly SimRandom Rng; public Terrain Land { get; private set; }
        readonly List<RoadNodeDef> _nodes = new List<RoadNodeDef>(); readonly List<RoadDef> _roads = new List<RoadDef>(); readonly List<BridgeDef> _bridges = new List<BridgeDef>(); readonly List<FieldDef> _fields = new List<FieldDef>(); readonly List<PadDef> _pads = new List<PadDef>();
        readonly List<StructurePlacement> _structures = new List<StructurePlacement>(); readonly List<TreeDef> _trees = new List<TreeDef>(); readonly List<FenceDef> _fences = new List<FenceDef>(); readonly List<PropDef> _props = new List<PropDef>();
        readonly List<PowerNodeDef> _power = new List<PowerNodeDef>(); readonly List<PowerSpanDef> _spans = new List<PowerSpanDef>(); readonly List<FeederDef> _feeders = new List<FeederDef>(); readonly List<TowerCameraDef> _cameras = new List<TowerCameraDef>(); readonly List<SirenDef> _sirens = new List<SirenDef>();
        readonly List<ResidentDef> _residents = new List<ResidentDef>(); readonly List<PlaceDef> _places = new List<PlaceDef>(); readonly List<VehicleSpawnDef> _vehicles = new List<VehicleSpawnDef>(); readonly List<Gap> _gaps = new List<Gap>(); readonly List<Vec2> _gateAt = new List<Vec2>(); readonly List<float> _gateBearing = new List<float>();
        /// <summary>Footprint radius of each structure, m, so nothing is planted against a wall.</summary>
        readonly List<float> _footprint = new List<float>();

        public DistrictBuilder(string id, string name, uint terrainSeed, ulong contentSeed) { D = new DistrictDef { Id = id, Name = name, TerrainSeed = terrainSeed, BaseElevation = 412f }; Rng = SimRandom.ForStream(contentSeed, "Districts." + id); }

        // ---------------------------------------------------------------- ground-shaping pass

        public int Node(float x, float z, string name) { _nodes.Add(new RoadNodeDef { Id = _nodes.Count + 1, Position = new Vec2(x, z), Name = name }); return _nodes.Count; }
        public RoadDef Road(string name, SurfaceType surface, float width, float limit, float ditch, int from, int to, params Vec2[] via)
        {
            var pts = new Vec2[via.Length + 2]; pts[0] = _nodes[from - 1].Position; for (int i = 0; i < via.Length; i++) pts[i + 1] = via[i]; pts[pts.Length - 1] = _nodes[to - 1].Position;
            var r = new RoadDef { Id = _roads.Count + 1, Name = name, From = from, To = to, Points = pts, Width = width, Surface = surface, SpeedLimit = limit, DitchDepth = ditch, HasMarkings = surface == SurfaceType.Asphalt && width > 7f }; _roads.Add(r); return r;
        }
        public BridgeDef Bridge(string name, string archetype, Vec3 start, Vec3 end, float width, float deckThickness, float loadLimitKg) { var b = new BridgeDef { Id = _bridges.Count + 1, Name = name, Archetype = archetype, Start = start, End = end, Width = width, DeckThickness = deckThickness, LoadLimitKg = loadLimitKg }; _bridges.Add(b); return b; }
        public void Pad(float x, float z, float halfX, float halfZ, SurfaceType surface, float blend = 6f, float headingDeg = 0f, float raise = 0f) => _pads.Add(new PadDef { Center = new Vec2(x, z), HalfSize = new Vec2(halfX, halfZ), Heading = headingDeg * MathX.Deg2Rad, AutoElevation = true, Elevation = raise, Surface = surface, Blend = blend });
        public FieldDef Field(float minX, float minZ, float maxX, float maxZ, CropType crop, string owner, float rowDeg = 0f, float height = -1f, float moisture = -1f)
        {
            float h = height >= 0f ? height : crop == CropType.WinterWheat ? 0.85f : crop == CropType.Stubble ? 0.24f : crop == CropType.Pasture ? 0.32f : crop == CropType.Milo ? 0.11f : crop == CropType.Lawn ? 0.07f : 0.03f;
            float m = moisture >= 0f ? moisture : crop == CropType.WinterWheat ? 0.38f : crop == CropType.Stubble ? 0.13f : crop == CropType.Pasture ? 0.42f : crop == CropType.Lawn ? 0.5f : 0.3f;
            var f = new FieldDef { Id = _fields.Count + 1, Area = new Rect2(minX, minZ, maxX, maxZ), Crop = crop, Owner = owner, RowHeading = rowDeg * MathX.Deg2Rad, Height = h, Moisture = m }; _fields.Add(f); return f;
        }

        /// <summary>
        /// Structure on its own level pad. The archetype decides the mesh; halfX and halfZ only reserve and level the ground in the
        /// structure's own frame (X across the front, Z front to back).
        /// </summary>
        public StructurePlacement Structure(string archetype, string name, float x, float z, float headingDeg, float halfX, float halfZ, float workmanship, float condition, string paint, SurfaceType padSurface = SurfaceType.Grass, float raise = 0.15f, params string[] options)
        {
            var s = new StructurePlacement { Id = _structures.Count + 1, Archetype = archetype, Name = name, Position = new Vec3(x, 0f, z), Heading = headingDeg * MathX.Deg2Rad, Workmanship = workmanship, Condition = condition, Paint = paint, Seed = SimRandom.Combine((uint)_structures.Count + 1u, D.TerrainSeed + 77u), Options = options };
            _structures.Add(s); _footprint.Add(MathF.Sqrt(halfX * halfX + halfZ * halfZ)); if (halfX > 0f) Pad(x, z, halfX, halfZ, padSurface, 5f, headingDeg, raise); return s;
        }

        /// <summary>House drive: a strip of gravel from the street to the building, 3.2 m wide.</summary>
        public void Driveway(float x0, float z0, float x1, float z1) { Vec2 d = new Vec2(x1 - x0, z1 - z0); Pad(0.5f * (x0 + x1), 0.5f * (z0 + z1), 1.6f, 0.5f * d.Length, SurfaceType.Gravel, 2.2f, MathX.Bearing(d) * MathX.Rad2Deg); }
        /// <summary>
        /// Field entrance: a dirt ramp over the ditch from the road edge to the fence line, a culvert under it, and a gate in the fence.
        /// The outward bearing points from the road into the field.
        /// </summary>
        public void Approach(float roadX, float roadZ, float outwardDeg, float roadHalf, float fenceOffset, bool gate, SurfaceType surface = SurfaceType.Dirt)
        {
            Vec2 n = MathX.FromBearing(outwardDeg * MathX.Deg2Rad), p = new Vec2(roadX, roadZ); float inner = roadHalf - 0.4f, outer = fenceOffset + 1.5f; Vec2 c = p + n * (0.5f * (inner + outer)); Pad(c.X, c.Y, 3.1f, 0.5f * (outer - inner), surface, 2.6f, outwardDeg);
            Vec2 g = p + n * fenceOffset; _gaps.Add(new Gap { At = g, Half = 2.7f }); if (gate) { _gateAt.Add(g); _gateBearing.Add(outwardDeg * MathX.Deg2Rad); } _approaches.Add(new Vec3(p.X, outwardDeg, p.Y)); _approachDitch.Add(roadHalf + 2.7f);
        }
        readonly List<Vec3> _approaches = new List<Vec3>(); readonly List<float> _approachDitch = new List<float>();

        /// <summary>Freezes roads, pads, fields and bridges and builds the land they shape.</summary>
        public void GradeLand()
        {
            D.RoadNodes = _nodes.ToArray(); D.Roads = _roads.ToArray(); D.Bridges = _bridges.ToArray(); D.Pads = _pads.ToArray(); D.Fields = _fields.ToArray(); Land = new Terrain(D);
            foreach (var s in _structures) if (s.SnapToGround) s.Position = At(s.Position.X, s.Position.Z);
            for (int i = 0; i < _approaches.Count; i++)
            {
                Vec2 n = MathX.FromBearing(_approaches[i].Y * MathX.Deg2Rad), along = n.Perp, p = new Vec2(_approaches[i].X, _approaches[i].Z) + n * _approachDitch[i];
                for (int side = -1; side <= 1; side += 2) { Vec2 q = p + along * (side * 4.6f); Prop("culvert_pipe", q.X, q.Y, MathX.Bearing(along) * MathX.Rad2Deg); }
            }
            for (int i = 0; i < _gateAt.Count; i++) Prop("farm_gate", _gateAt[i].X, _gateAt[i].Y, _gateBearing[i] * MathX.Rad2Deg);
        }
        public Vec3 At(float x, float z) => new Vec3(x, Land.Height(x, z), z);
        public Vec3 At(float x, float z, float up) => new Vec3(x, Land.Height(x, z) + up, z);

        // ---------------------------------------------------------------- things that stand on the ground

        public PropDef Prop(string model, float x, float z, float headingDeg = 0f)
        {
            PropKind k = PropCatalog.Get(model); var p = new PropDef { Id = _props.Count + 1, Model = model, Pose = new Pose3(At(x, z), Quat.Yaw(headingDeg * MathX.Deg2Rad)), Mass = k.Mass, HalfExtents = k.Half, Solid = k.Solid, Anchored = k.Anchored, DragArea = k.DragArea }; _props.Add(p); return p;
        }
        /// <summary>A sign planted at the right-hand shoulder for traffic travelling on the given bearing.</summary>
        public PropDef Sign(string model, float x, float z, float travelDeg) => Prop(model, x, z, travelDeg + 180f);

        /// <summary>
        /// Runs a fence along a line. It breaks at every corner, where a real one has its brace posts, and wherever it meets a road, a gate or
        /// the river, so each FenceDef is one straight stretch.
        /// </summary>
        public void Fence(bool barbed, float height, float spacing, params Vec2[] line)
        {
            for (int k = 1; k < line.Length; k++)
            {
                Vec2 a = line[k - 1], b = line[k]; float length = Vec2.Distance(a, b); int n = Math.Max(1, (int)MathF.Ceiling(length)), from = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool open = Blocked(Vec2.Lerp(a, b, i / (float)n), barbed); if (!open && from < 0) from = i; if (from < 0 || (!open && i < n)) continue; int to = open ? i - 1 : i;
                    Vec2 p = Vec2.Lerp(a, b, from / (float)n), q = Vec2.Lerp(a, b, to / (float)n); if (Vec2.Distance(p, q) > 5f) _fences.Add(new FenceDef { Id = _fences.Count + 1, Points = new[] { p, q }, BarbedWire = barbed, Height = height, PostSpacing = spacing }); from = -1;
                }
            }
        }
        bool Blocked(Vec2 p, bool barbed)
        {
            foreach (Gap g in _gaps) if (Vec2.Distance(g.At, p) < g.Half) return true;
            if (Land.River != null && Land.River.Project(p.X, p.Y, Land.River.HalfWidth + 9f, out _)) return true; if (!barbed) return false;
            foreach (RoadDef r in _roads) for (int k = 1; k < r.Points.Length; k++) if (MathX.DistanceToSegment(p, r.Points[k - 1], r.Points[k], out _) < r.Width * 0.5f + 2.2f) return true;
            return false;
        }

        // ---- trees

        static readonly float[][] TreeSize = // min and max height, crown radius, trunk radius by species, m
        {
            new[] { 14f, 22f, 5.6f, 8.8f, 0.34f, 0.6f }, new[] { 9.5f, 14.5f, 4.2f, 6.2f, 0.21f, 0.35f }, new[] { 4.5f, 8.5f, 1.5f, 2.6f, 0.11f, 0.2f }, new[] { 9f, 14f, 4.4f, 6.4f, 0.24f, 0.4f }, new[] { 8.5f, 13.5f, 3.8f, 5.8f, 0.19f, 0.32f }, new[] { 1.4f, 2.6f, 0.9f, 1.6f, 0.03f, 0.05f }, new[] { 8f, 13f, 1.3f, 2.4f, 0.22f, 0.36f }
        };
        public void Tree(TreeSpecies species, float x, float z, float size = -1f)
        {
            float[] t = TreeSize[(int)species]; float u = size >= 0f ? size : Rng.Next01(); int id = _trees.Count + 1;
            _trees.Add(new TreeDef { Id = id, Species = species, Position = new Vec2(x, z), Height = MathX.Lerp(t[0], t[1], u), CrownRadius = MathX.Lerp(t[2], t[3], MathX.Saturate(u + Rng.Range(-0.2f, 0.2f))), TrunkRadius = MathX.Lerp(t[4], t[5], u), Yaw = Rng.Range(0f, MathX.TwoPi), Seed = SimRandom.Combine((uint)id, D.TerrainSeed) });
        }
        /// <summary>Plants only where a tree could have survived: off roads and yards, clear of walls, wires and water, and not on top of another tree.</summary>
        public bool TryTree(TreeSpecies species, float x, float z, float spacing, float size = -1f)
        {
            var p = new Vec2(x, z); float crown = TreeSize[(int)species][3]; bool tall = TreeSize[(int)species][1] > 6f;
            SurfaceType s = Land.Surface(x, z); if (s != SurfaceType.Grass && s != SurfaceType.Mud) return false;
            foreach (RoadDef r in _roads) for (int k = 1; k < r.Points.Length; k++) if (MathX.DistanceToSegment(p, r.Points[k - 1], r.Points[k], out _) < r.Width * 0.5f + (tall ? 6f : 4.5f)) return false;
            foreach (PadDef q in _pads) { Vec2 f = MathX.FromBearing(q.Heading), d = p - q.Center; if (MathF.Abs(Vec2.Dot(d, new Vec2(f.Y, -f.X))) < q.HalfSize.X + 3f && MathF.Abs(Vec2.Dot(d, f)) < q.HalfSize.Y + 3f) return false; }
            for (int i = 0; i < _structures.Count; i++) if (Vec2.Distance(p, _structures[i].Position.XZ) < _footprint[i] + crown * 0.6f + 1.5f) return false;
            foreach (PowerSpanDef w in _spans) if (MathX.DistanceToSegment(p, _power[w.From - 1].Position.XZ, _power[w.To - 1].Position.XZ, out _) < (tall ? crown * 0.75f + 2f : 1.5f)) return false;
            foreach (FenceDef f in _fences) for (int k = 1; k < f.Points.Length; k++) if (MathX.DistanceToSegment(p, f.Points[k - 1], f.Points[k], out _) < 0.8f) return false;
            foreach (PropDef q in _props) if (Vec2.Distance(p, q.Pose.Position.XZ) < 1.5f + MathF.Max(q.HalfExtents.X, q.HalfExtents.Z)) return false;
            if (Land.River != null && Land.River.Project(x, z, Land.River.HalfWidth + 2.5f, out _)) return false;
            foreach (TreeDef t in _trees) if (Vec2.Distance(p, t.Position) < spacing) return false;
            Tree(species, x, z, size); return true;
        }

        // ---- power

        public int Feeder(string name, int sourceNode) { _feeders.Add(new FeederDef { Id = _feeders.Count + 1, Name = name, SourceNode = sourceNode }); return _feeders.Count; }
        public PowerNodeDef PowerNode(PowerNodeKind kind, float x, float z, float headingDeg, float height, float butt, string name, int feeder)
        {
            var n = new PowerNodeDef { Id = _power.Count + 1, Kind = kind, Position = At(x, z), Heading = MathX.WrapTwoPi(headingDeg * MathX.Deg2Rad), Height = height, ButtDiameter = butt, Name = name, Feeder = feeder }; _power.Add(n); return n;
        }
        public PowerNodeDef PowerNodeById(int id) => _power[id - 1];
        public IReadOnlyList<PowerNodeDef> PowerNodes => _power;
        /// <summary>Conductors sag about 2 % of the span; breaking load is for small ACSR and for triplex service cable.</summary>
        public void Span(int from, int to, int feeder, int wires = 3, bool service = false)
        {
            float l = Vec2.Distance(_power[from - 1].Position.XZ, _power[to - 1].Position.XZ); _spans.Add(new PowerSpanDef { Id = _spans.Count + 1, From = from, To = to, Feeder = feeder, Wires = wires, Service = service, Sag = l * (service ? 0.03f : 0.018f) + 0.1f, BreakTension = service ? 5500f : wires >= 3 ? 19000f : 14500f });
        }
        public PowerNodeDef Consumer(string name, Vec3 position, EntityRef serves, int feeder, int fromPole, bool backup = false, float hours = 0f)
        {
            var n = new PowerNodeDef { Id = _power.Count + 1, Kind = PowerNodeKind.Consumer, Position = position, Height = 0f, Name = name, Feeder = feeder, Serves = serves, Backup = backup, BackupHours = hours }; _power.Add(n); Span(fromPole, n.Id, feeder, 1, true); return n;
        }
        /// <summary>Siren feed. The contract has no siren entity kind, so the node names itself and SirenDef.PowerNode points here.</summary>
        public void SirenSupply(string name, Vec3 position, int feeder, int fromPole, bool backup = false, float hours = 0f) { var n = Consumer(name, position, EntityRef.None, feeder, fromPole, backup, hours); n.Serves = new EntityRef(EntityKind.PowerNode, n.Id); }
        /// <summary>
        /// Sets poles from the end of an existing pole (or none) to a point, evenly spaced near the target span. Any pole that would land on a
        /// road, drive or yard slides along the line to the nearest clear ground.
        /// </summary>
        public int PoleRun(int startNode, float x0, float z0, float x1, float z1, int feeder, int wires, float height = 10.4f, float butt = 0.31f, bool includeStart = true)
        {
            Vec2 a = new Vec2(x0, z0), b = new Vec2(x1, z1), dir = (b - a).Normalized; float length = Vec2.Distance(a, b), heading = MathX.Bearing(dir) * MathX.Rad2Deg; int n = Math.Max(1, (int)MathF.Round(length / 52f)), previous = startNode; float at = 0f;
            for (int i = includeStart ? 0 : 1; i <= n; i++)
            {
                float s = i * length / n; if (i > 0 && i < n) for (int k = 0; k < 15; k++) { float t = s + (k % 2 == 0 ? k / 2 : -(k + 1) / 2) * 1.5f; if (ClearForPole(a + dir * t)) { s = t; break; } }
                Vec2 p = a + dir * s; var node = PowerNode(PowerNodeKind.WoodPole, p.X, p.Y, heading, height, butt, null, feeder); node.Condition = Rng.Range(0.72f, 1f); if (previous > 0) Span(previous, node.Id, feeder, wires); previous = node.Id; at = s;
            }
            return previous;
        }
        public bool ClearForPole(Vec2 p)
        {
            for (int k = 0; k < 9; k++) { Vec2 q = k == 0 ? p : p + MathX.FromBearing(k * MathX.TwoPi / 8f) * 2.2f; SurfaceType s = Land.Surface(q.X, q.Y); if (s == SurfaceType.Asphalt || s == SurfaceType.Gravel || s == SurfaceType.Concrete || s == SurfaceType.BridgeDeck || s == SurfaceType.Clay || s == SurfaceType.RiverBed) return false; }
            foreach (RoadDef r in _roads) for (int k = 1; k < r.Points.Length; k++) if (MathX.DistanceToSegment(p, r.Points[k - 1], r.Points[k], out _) < r.Width * 0.5f + 2.4f) return false;
            foreach (Vec3 e in _approaches) { Vec2 n = MathX.FromBearing(e.Y * MathX.Deg2Rad), d = p - new Vec2(e.X, e.Z); if (Vec2.Dot(d, n) > 0f && Vec2.Dot(d, n) < 25f && MathF.Abs(Vec2.Cross(n, d)) < 5.5f) return false; }
            return true;
        }

        // ---- people and places

        public void Camera(TowerCameraDef c) { c.Id = _cameras.Count + 1; _cameras.Add(c); }
        public void Siren(string name, float x, float z, float mast, float radius) { PowerNodeDef feed = _power.Find(n => n.Name == name && n.Kind == PowerNodeKind.Consumer); _sirens.Add(new SirenDef { Id = _sirens.Count + 1, Name = name, Position = At(x, z, mast), Radius = radius, PowerNode = feed != null ? feed.Id : 0, Backup = feed != null && feed.Backup }); }
        public void Resident(string name, int home, float x, float z, float attention, float mobility, bool radio, string role) => _residents.Add(new ResidentDef { Id = _residents.Count + 1, Name = name, HomeStructure = home, Position = At(x, z), Attention = attention, Mobility = mobility, HasWeatherRadio = radio, Role = role });
        public void Place(string id, string name, PlaceKind kind, float x, float z, float headingDeg, float radius) => _places.Add(new PlaceDef { Id = id, Name = name, Kind = kind, Position = At(x, z), Heading = headingDeg * MathX.Deg2Rad, Radius = radius });
        public void Vehicle(string model, float x, float z, float headingDeg, string livery, bool owned, params string[] gear) => _vehicles.Add(new VehicleSpawnDef { Id = _vehicles.Count + 1, Model = model, Position = At(x, z), Heading = headingDeg * MathX.Deg2Rad, Livery = livery, PlayerOwned = owned, Gear = gear });

        public IReadOnlyList<RoadDef> Roads => _roads;
        public IReadOnlyList<TreeDef> Trees => _trees;
        public DistrictDef Finish()
        {
            D.Structures = _structures.ToArray(); D.Trees = _trees.ToArray(); D.Fences = _fences.ToArray(); D.Props = _props.ToArray(); D.PowerNodes = _power.ToArray(); D.PowerSpans = _spans.ToArray(); D.Feeders = _feeders.ToArray();
            D.Cameras = _cameras.ToArray(); D.Sirens = _sirens.ToArray(); D.Residents = _residents.ToArray(); D.Places = _places.ToArray(); D.Vehicles = _vehicles.ToArray(); return D;
        }
    }
}
