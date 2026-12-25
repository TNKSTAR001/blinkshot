using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// All buildings, towers and bridges of a district. Each is a set of parts held together by joints with real capacities; wind, room pressure,
    /// blows, heat and water load them, joints fail one after another and the load finds new ways until nothing more is overloaded.
    /// </summary>
    public sealed class StructureSystem : IStructures
    {
        internal SimContext Context; internal readonly StructureWorkspace Workspace = new StructureWorkspace();
        readonly List<StructureInstance> _all = new List<StructureInstance>(); readonly List<StructureRuntime> _run = new List<StructureRuntime>(); readonly Dictionary<int, int> _index = new Dictionary<int, int>();
        ArchetypeLibrary _library = new ArchetypeLibrary(); readonly Dictionary<string, StructureModel> _models = new Dictionary<string, StructureModel>(); readonly Dictionary<string, StructureArchetype> _plain = new Dictionary<string, StructureArchetype>();
        readonly List<int> _vortexOf = new List<int>(), _touchdown = new List<int>(); int _scanned; int _placed; readonly List<int> _closedBridges = new List<int>(); WindShelter _shelter;

        public string Name => "Structures";
        public IReadOnlyList<StructureInstance> All => _all;
        public StructureInstance Get(int id) => _index.TryGetValue(id, out int i) ? _all[i] : null;
        internal StructureRuntime Runtime(int id) => _index.TryGetValue(id, out int i) ? _run[i] : null;
        internal StructureModel Model(string archetype)
        {
            if (archetype == null) return null; if (_models.TryGetValue(archetype, out StructureModel m)) return m; StructureBlueprint bp = _library.Get(archetype); if (bp == null) return null; m = new StructureModel(bp, Workspace.Frame); _models[archetype] = m; return m;
        }

        public void Init(SimContext ctx)
        {
            Clear(); Context = ctx; _shelter = new WindShelter(this); DistrictDef d = ctx.District; if (d?.Structures != null) foreach (StructurePlacement p in d.Structures) if (p != null) Place(p); _placed = _all.Count; _shelter.Rebuild();
        }
        void Clear()
        {
            foreach (StructureRuntime r in _run) for (int p = 0; p < r.M.PartCount; p++) DropCollider(r, p); _all.Clear(); _run.Clear(); _index.Clear(); _vortexOf.Clear(); _touchdown.Clear(); _scanned = 0; _placed = 0; _closedBridges.Clear();
        }

        /// <summary>Framed description with plain "Front", "Left" names. Null for an unknown id.</summary>
        public StructureArchetype GetArchetype(string id)
        {
            if (id == null) return null; if (_plain.TryGetValue(id, out StructureArchetype a)) return a; StructureModel m = Model(id); if (m == null) return null; a = CompassNames.Apply(m.Archetype, null); _plain[id] = a; return a;
        }

        /// <summary>Adds a building while the simulation runs (wind lab, custom scenarios). Returns its id, or -1 for an unknown archetype.</summary>
        public int Spawn(StructurePlacement placement)
        {
            if (Context == null || placement == null) return -1; int id = Place(placement); if (id >= 0) _shelter.Rebuild(); return id;
        }
        int Place(StructurePlacement p)
        {
            StructureModel m = Model(p.Archetype); if (m == null) return -1; int id = p.Id; if (id <= 0 || _index.ContainsKey(id)) { id = 1; foreach (StructureInstance s in _all) id = Math.Max(id, s.Id + 1); }
            Vec3 at = p.Position; if (p.SnapToGround && Context.Terrain != null) at.Y = Context.Terrain.Height(at.X, at.Z); StructureArchetype a = CompassNames.Apply(m.Archetype, p.Heading);
            var s0 = new StructureInstance { Id = id, Archetype = a, Placement = p, Pose = new Pose3(at, Quat.Yaw(p.Heading)), Components = new ComponentState[m.PartCount], Connections = new ConnectionState[m.JointCount], Rooms = new RoomState[m.RoomCount], Colliders = new int[m.PartCount] };
            uint seed = p.Seed != 0 ? p.Seed : SimRandom.Combine(SimRandom.Combine((uint)(Context.Scenario != null ? Context.Scenario.Seed : 0UL), (uint)((Context.Scenario != null ? Context.Scenario.Seed : 0UL) >> 32)), (uint)id);
            _index[id] = _all.Count; _all.Add(s0); var r = new StructureRuntime(this, m, s0, seed, _all.Count * 7 % 60); _run.Add(r); StructureOptions.Apply(p.Options, a, r.SetScale); for (int i = 0; i < m.PartCount; i++) PlaceCollider(r, i); return id;
        }

        // ------------------------------------------------------------ tick

        public void Tick(double time, float dt)
        {
            if (Context == null) return; long tick = (long)Math.Round(time * SimConstants.TickRate);
            for (int i = 0; i < _run.Count; i++)
            {
                StructureRuntime r = _run[i]; if ((tick + i * 11) % 30 == 0) { _all[i].Powered = Context.Power == null || Context.Power.IsEnergized(new EntityRef(EntityKind.Structure, _all[i].Id)); if (r.Awake) r.Shelter = _shelter.At(i); }
                r.Tick(tick, time);
            }
            if (tick % 20 == 0) WatchBridges();
        }

        /// <summary>A bridge that has lost a member or a deck panel is shut, and the road it carries with it.</summary>
        void WatchBridges()
        {
            BridgeDef[] bridges = Context.District?.Bridges; if (bridges == null || Context.Roads == null) return;
            foreach (BridgeDef b in bridges)
            {
                StructureInstance s = Get(b.StructureId); if (s == null || !s.AnyDamage || _closedBridges.Contains(b.Id)) continue; int broken = -1; for (int i = 0; i < s.Components.Length && broken < 0; i++) { ComponentKind k = s.Archetype.Components[i].Kind; if (s.Components[i].Status != ComponentStatus.Attached && (k == ComponentKind.BridgeTrussMember || k == ComponentKind.BridgeDeckPanel || k == ComponentKind.Pier || k == ComponentKind.Beam)) broken = i; }
                if (broken < 0) continue; _closedBridges.Add(b.Id); Vec3 at = s.Pose.TransformPoint(s.Archetype.Components[broken].Local.Position); int cause = s.Components[broken].LastEvent;
                foreach (RoadDef road in Context.District.Roads) if (road.BridgeId == b.Id) Context.Roads.SetClosed(road.Id, true, ClosureReason.StructuralDamage, at.XZ, new EntityRef(EntityKind.StructureComponent, s.Id, broken), cause);
            }
        }

        // ------------------------------------------------------------ inputs

        public void ApplyImpact(int structure, int component, in Vec3 point, in Vec3 impulse, float energy, EntityRef source, int causeEvent) => Runtime(structure)?.Impact(component, point, energy, source, causeEvent);
        public void ApplyHeat(int structure, int component, float heat, float charAmount, int causeEvent) => Runtime(structure)?.ApplyHeat(component, heat, charAmount, causeEvent);
        public void SetOpening(int structure, int component, bool open, EntityRef by) => Runtime(structure)?.SetOpen(component, open);
        public void SetConnectionScale(int structure, int connection, float scale) => Runtime(structure)?.SetScale(connection, scale);

        public bool IsSheltered(in Vec3 worldPoint, out int structure, out int room)
        {
            for (int i = 0; i < _run.Count; i++) { StructureRuntime r = _run[i]; Vec3 l = r.ToLocal(worldPoint); Vec3 h = r.S.Archetype.HalfExtents; if (MathF.Abs(l.X) > h.X + 1f || MathF.Abs(l.Z) > h.Z + 1f || l.Y > h.Y * 2f + 1f || l.Y < -6f) continue; room = r.ShelterRoom(l); if (room >= 0) { structure = _all[i].Id; return true; } }
            structure = room = -1; return false;
        }
        public SurveyResult Survey(int structure) { StructureRuntime r = Runtime(structure); return r == null ? new SurveyResult { Structure = structure, Quality = "unknown", Summary = "No structure with this number." } : new DamageSurvey(r, Context).Assess(); }

        // ------------------------------------------------------------ services for the buildings

        internal int Log(SimEvent e) => Context.Events != null ? Context.Events.Add(e) : 0;
        internal int CountOf => _run.Count;
        internal StructureRuntime At(int index) => _run[index];

        /// <summary>Event of the first touchdown of a vortex, or of the parent circulation for a subvortex. 0 when none was logged.</summary>
        internal int TouchdownOf(int vortex)
        {
            IEventLog log = Context.Events; if (log == null) return 0; for (; _scanned < log.Count; _scanned++) { SimEvent e = log[_scanned]; if (e.Type != SimEventType.TornadoTouchdown) continue; _vortexOf.Add(e.Subject.Id); _touchdown.Add(e.Id); }
            for (int hop = 0; hop < 3 && vortex != 0; hop++)
            {
                for (int i = _vortexOf.Count - 1; i >= 0; i--) if (_vortexOf[i] == vortex) return _touchdown[i];
                int parent = 0; if (Context.Vortices?.Live != null) { IReadOnlyList<VortexState> live = Context.Vortices.Live; for (int i = 0; i < live.Count; i++) if (live[i].Id == vortex) { parent = live[i].ParentId; break; } } vortex = parent;
            }
            return 0;
        }
        internal EntityRef NearestCell(Vec3 p)
        {
            IReadOnlyList<StormCellState> cells = Context.Weather?.Cells; int best = -1; float near = float.MaxValue; if (cells != null) for (int i = 0; i < cells.Count; i++) { float d = Vec2.Distance(cells[i].Position, p.XZ); if (d < near) { near = d; best = i; } } return new EntityRef(EntityKind.StormCell, best >= 0 ? cells[best].Id : 0);
        }

        internal void DropCollider(StructureRuntime r, int part) { int id = r.S.Colliders[part]; if (id != 0) Context?.Collision?.Remove(id); r.S.Colliders[part] = 0; }
        /// <summary>Registers or moves the shape of a part to where the part is now.</summary>
        internal void PlaceCollider(StructureRuntime r, int part)
        {
            ICollisionWorld world = Context.Collision; if (world == null) return; bool there = r.IsPresent(part) || r.S.Components[part].Status == ComponentStatus.Collapsed; if (!there || !r.CollisionShape(part, out ColliderDef def)) { DropCollider(r, part); return; }
            int id = r.S.Colliders[part]; if (id != 0 && r.IsPresent(part)) { world.Move(id, def.Pose); return; } DropCollider(r, part); r.S.Colliders[part] = world.Add(def);
        }

        // ------------------------------------------------------------ save

        public void Save(SaveNode node)
        {
            node.Set("placed", _placed); SaveNode added = node.Array_("added"); for (int i = _placed; i < _all.Count; i++) WritePlacement(added.AddObject(), _all[i].Placement, _all[i].Id); SaveNode list = node.Array_("list"); foreach (StructureRuntime r in _run) r.Save(list.AddObject()); SaveNode closed = node.Array_("closed"); foreach (int b in _closedBridges) closed.Add(b);
        }
        public void Load(SaveNode node)
        {
            // anything placed after the start is recreated first, then every building takes its saved state
            while (_all.Count > _placed) { int last = _all.Count - 1; for (int p = 0; p < _run[last].M.PartCount; p++) DropCollider(_run[last], p); _index.Remove(_all[last].Id); _all.RemoveAt(last); _run.RemoveAt(last); }
            SaveNode added = node["added"]; for (int i = 0; i < added.Count; i++) Place(ReadPlacement(added[i])); _shelter.Rebuild(); SaveNode list = node["list"]; _scanned = 0; _vortexOf.Clear(); _touchdown.Clear();
            for (int i = 0; i < list.Count; i++) { StructureRuntime r = Runtime(list[i].GetInt("id")); if (r == null) continue; r.Load(list[i]); for (int p = 0; p < r.M.PartCount; p++) { DropCollider(r, p); if (r.IsPresent(p) || r.Landed(p)) PlaceCollider(r, p); } }
            _closedBridges.Clear(); SaveNode closed = node["closed"]; for (int i = 0; i < closed.Count; i++) _closedBridges.Add(closed[i].AsInt);
        }
        static void WritePlacement(SaveNode n, StructurePlacement p, int id)
        {
            n.Set("id", id).Set("arch", p.Archetype).Set("name", p.Name).Set("pos", p.Position).Set("head", p.Heading).Set("snap", p.SnapToGround).Set("work", p.Workmanship).Set("cond", p.Condition).Set("seed", (double)p.Seed).Set("paint", p.Paint); SaveNode o = n.Array_("opt"); if (p.Options != null) foreach (string s in p.Options) o.Add(s);
        }
        static StructurePlacement ReadPlacement(SaveNode n)
        {
            SaveNode o = n["opt"]; var options = new string[o.Count]; for (int i = 0; i < options.Length; i++) options[i] = o[i].AsString; return new StructurePlacement { Id = n.GetInt("id"), Archetype = n.GetString("arch"), Name = n.GetString("name"), Position = n.GetVec3("pos"), Heading = n.GetFloat("head"), SnapToGround = n.GetBool("snap"), Workmanship = n.GetFloat("work", 1f), Condition = n.GetFloat("cond", 1f), Seed = (uint)n.GetDouble("seed"), Paint = n.GetString("paint"), Options = options };
        }
    }
}
