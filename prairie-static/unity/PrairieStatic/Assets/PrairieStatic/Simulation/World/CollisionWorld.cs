using System;
using System.Collections.Generic;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Everything solid that stands still or moves slowly, plus the ground itself. Systems register what they own; this class adds what nobody else
    /// speaks for: props, fences and, until a structure system builds the real one, a plain bridge deck.
    ///
    /// Queries change nothing and may run on several threads between ticks. Results come out in an order that depends on the owners and never on
    /// the history of the grid, so a loaded game sums the same contacts in the same order as one that never stopped.
    /// </summary>
    public sealed class CollisionWorld : ICollisionWorld, ISimSystem
    {
        struct Shape { public int Id, X0, X1, Z0, Z1; public bool Huge; public ColliderDef Def; public Solid Solid; public Vec3 Min, Max; }
        const int HugeCells = 1024;

        readonly ITerrain _terrain; readonly Terrain _land; readonly IGround _ground; readonly GroundSystem _soil; readonly GroundRay _ray; SimContext _ctx;
        Shape[] _s = new Shape[1024]; int _used; int[] _free = new int[64]; int _freeCount; readonly CellTable _all = new CellTable(), _floors = new CellTable(); readonly List<int> _huge = new List<int>();
        /// <summary>Slot of each id. Ids only ever go up, so a number that a truck or a save remembers can never come to mean something else.</summary>
        int[] _slot = new int[1024]; int _nextId = 1;
        readonly List<ImpactReport> _impacts = new List<ImpactReport>(64); readonly Fixtures _fixtures;
        // What a save knew about ids, used while the other systems rebuild their shapes.
        int _initial = -1; List<(EntityRef owner, int id)> _resume; bool[] _keptAtSave; int _resumeTicks;

        public CollisionWorld(ITerrain terrain, IGround ground, DistrictDef district)
        {
            _terrain = terrain; _land = terrain as Terrain; _ground = ground; _soil = ground as GroundSystem; _ray = new GroundRay(terrain, district != null ? district.Bounds.Expanded(160f) : default); Array.Fill(_slot, -1); _fixtures = new Fixtures(district, terrain); _fixtures.Register(this);
        }

        public string Name => "Collision";
        public IReadOnlyList<ImpactReport> Impacts => _impacts;
        /// <summary>Shapes registered now.</summary>
        public int Count => _used - _freeCount;

        public void Init(SimContext ctx) { _ctx = ctx; }

        /// <summary>Runs before every other system: forgets old impacts and lets go of fences and props that are no longer there.</summary>
        public void Tick(double time, float dt)
        {
            if (_initial < 0) _initial = _nextId - 1; if (_resume != null && ++_resumeTicks > 1) { _resume = null; _keptAtSave = null; }
            Forget(); _fixtures.Tick(this, _ctx);
        }
        void Forget() { int oldest = (_ctx?.Tick ?? int.MaxValue) - 1, keep = 0; for (int i = 0; i < _impacts.Count; i++) if (_impacts[i].Tick >= oldest) _impacts[keep++] = _impacts[i]; if (keep < _impacts.Count) _impacts.RemoveRange(keep, _impacts.Count - keep); }

        // ---------------------------------------------------------------- registry

        public int Add(in ColliderDef def) { _fixtures.Yield(this, def); return Insert(def); }
        internal int Insert(in ColliderDef def)
        {
            int id = Resume(def.Owner); if (id == 0) id = _nextId++; if (id >= _slot.Length) { int n = _slot.Length; Array.Resize(ref _slot, Math.Max(n * 2, id + 1)); Array.Fill(_slot, -1, n, _slot.Length - n); }
            int slot; if (_freeCount > 0) slot = _free[--_freeCount]; else { if (_used == _s.Length) Array.Resize(ref _s, _used * 2); slot = _used++; }
            _slot[id] = slot; _s[slot] = new Shape { Id = id, Def = def }; Place(slot); return id;
        }
        public void Remove(int collider)
        {
            if (!Find(collider, out int slot)) return; Lift(slot); if (_resume != null && collider <= _initial && (_keptAtSave == null || collider >= _keptAtSave.Length || _keptAtSave[collider])) _resume.Add((_s[slot].Def.Owner, collider));
            _s[slot] = default; _slot[collider] = -1; if (_freeCount == _free.Length) Array.Resize(ref _free, _freeCount * 2); _free[_freeCount++] = slot;
        }
        public void Move(int collider, in Pose3 pose)
        {
            if (!Find(collider, out int slot)) return; Lift(slot); _s[slot].Def.Pose = pose; Place(slot);
        }
        public bool TryGet(int collider, out ColliderDef def) { if (Find(collider, out int slot)) { def = _s[slot].Def; return true; } def = default; return false; }
        bool Find(int id, out int slot) { slot = id > 0 && id < _slot.Length ? _slot[id] : -1; return slot >= 0; }

        void Place(int slot)
        {
            ref Shape s = ref _s[slot]; s.Solid = new Solid(s.Def.Shape, s.Def.Pose, s.Def.HalfExtents); Aabb b = s.Solid.Bounds(); s.Min = b.Min; s.Max = b.Max; s.Huge = false; s.X0 = 1; s.X1 = 0; if (!b.Min.IsFinite || !b.Max.IsFinite) return; // a shape without a place collides with nothing
            int x0 = CellTable.Cell(b.Min.X), x1 = CellTable.Cell(b.Max.X), z0 = CellTable.Cell(b.Min.Z), z1 = CellTable.Cell(b.Max.Z); if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > HugeCells) { s.Huge = true; _huge.Add(slot); return; }
            s.X0 = x0; s.X1 = x1; s.Z0 = z0; s.Z1 = z1; bool floor = (s.Def.Flags & ColliderFlags.Walkable) != 0; for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { _all.Add(slot, x, z); if (floor) _floors.Add(slot, x, z); }
        }
        void Lift(int slot)
        {
            ref Shape s = ref _s[slot]; if (s.Huge) { _huge.Remove(slot); return; } bool floor = (s.Def.Flags & ColliderFlags.Walkable) != 0;
            for (int z = s.Z0; z <= s.Z1; z++) for (int x = s.X0; x <= s.X1; x++) { _all.Remove(slot, x, z); if (floor) _floors.Remove(slot, x, z); }
        }

        /// <summary>Total order of shapes that does not mention ids: owner first, then where the shape is.</summary>
        int Compare(int a, int b)
        {
            if (a == b) return 0; ref Shape p = ref _s[a], q = ref _s[b]; EntityRef o = p.Def.Owner, r = q.Def.Owner; if (o.Kind != r.Kind) return o.Kind < r.Kind ? -1 : 1; if (o.Id != r.Id) return o.Id < r.Id ? -1 : 1; if (o.Sub != r.Sub) return o.Sub < r.Sub ? -1 : 1;
            int c = ((int)p.Def.Shape).CompareTo((int)q.Def.Shape); if (c != 0) return c; for (int i = 0; i < 3; i++) { c = p.Solid.C[i].CompareTo(q.Solid.C[i]); if (c != 0) return c; } for (int i = 0; i < 3; i++) { c = p.Solid.H[i].CompareTo(q.Solid.H[i]); if (c != 0) return c; } return p.Id.CompareTo(q.Id);
        }

        // ---------------------------------------------------------------- ground

        public bool ProbeGround(in Vec3 from, float maxRise, float maxDrop, out GroundHit hit)
        {
            hit = default; float high = from.Y + maxRise, low = from.Y - maxDrop; if (!(high >= low) || float.IsNaN(from.X + from.Z)) return false; int best = -1; float top = float.NegativeInfinity; Vec3 up = Vec3.Up;
            int cx = CellTable.Cell(from.X), cz = CellTable.Cell(from.Z); for (int n = _floors.First(cx, cz); n >= 0; n = _floors.Next(n, cx, cz)) TryFloor(_floors.Item(n), from, high, low, ref best, ref top, ref up);
            for (int i = 0; i < _huge.Count; i++) if ((_s[_huge[i]].Def.Flags & ColliderFlags.Walkable) != 0) TryFloor(_huge[i], from, high, low, ref best, ref top, ref up);

            if (_land != null)
            {
                // Under a floor only the height matters; otherwise ask for everything at once.
                if (best >= 0) { float h = _land.Height(from.X, from.Z); if (h <= top || h > high) return Floor(best, top, up, from, h, out hit); }
                _land.Probe(from.X, from.Z, out Terrain.Detail d, out Vec3 n); if (d.Height > high || d.Height < low) return false; hit.Height = d.Height; hit.Normal = n; hit.Surface = d.Surface; hit.Owner = new EntityRef(EntityKind.World, 0);
                if (_soil != null) _soil.Sample(from.X, from.Z, d, out hit.Wetness, out hit.WaterDepth, out hit.SoilMoisture); else Water(from, ref hit); return true;
            }
            if (_terrain == null) return best >= 0 && Floor(best, top, up, from, float.NegativeInfinity, out hit); float ground = _terrain.Height(from.X, from.Z);
            if (best >= 0 && (ground <= top || ground > high)) return Floor(best, top, up, from, ground, out hit); if (ground > high || ground < low) return false;
            hit = new GroundHit { Height = ground, Normal = _terrain.Normal(from.X, from.Z), Surface = _terrain.Surface(from.X, from.Z), Owner = new EntityRef(EntityKind.World, 0) }; Water(from, ref hit); return true;
        }
        void Water(in Vec3 at, ref GroundHit hit) { if (_ground == null) return; hit.Wetness = _ground.Wetness(at.X, at.Z); hit.WaterDepth = _ground.WaterDepth(at.X, at.Z); hit.SoilMoisture = _ground.SoilMoisture(at.X, at.Z); }

        /// <summary>Highest point of a walkable shape on the vertical through (x, z), if someone could stand there.</summary>
        void TryFloor(int slot, in Vec3 from, float high, float low, ref int best, ref float top, ref Vec3 up)
        {
            ref Shape s = ref _s[slot]; if (from.X < s.Min.X || from.X > s.Max.X || from.Z < s.Min.Z || from.Z > s.Max.Z || s.Max.Y < low || s.Min.Y > high || s.Max.Y < top) return;
            float start = s.Max.Y + 1f; if (!s.Solid.Ray(new Vec3(from.X, start, from.Z), -Vec3.Up, float.MaxValue, out float t, out Vec3 n)) return; float y = start - t; if (y > high || y < low || n.Y < 0.2f) return;
            if (y > top || (y == top && Compare(slot, best) < 0)) { top = y; best = slot; up = n; }
        }
        /// <summary>Decks under open sky are as wet as the road; floors in buildings stay dry until the river stands above them.</summary>
        bool Floor(int slot, float height, in Vec3 normal, in Vec3 at, float ground, out GroundHit hit)
        {
            ColliderDef d = _s[slot].Def; hit = new GroundHit { Height = height, Normal = normal, Surface = d.Surface, Owner = d.Owner }; bool open = d.Surface == SurfaceType.BridgeDeck || (d.Owner.Kind != EntityKind.StructureComponent && d.Surface != SurfaceType.WoodFloor);
            if (_soil != null) { if (open) _soil.OpenDeck(at.X, at.Z, out hit.Wetness, out hit.WaterDepth); float level = _soil.StandingLevel(at.X, at.Z, ground); if (level > height) { hit.WaterDepth = level - height; hit.Wetness = 1f; } }
            else if (_ground != null) { if (open) hit.Wetness = _ground.Wetness(at.X, at.Z); float over = ground + _ground.WaterDepth(at.X, at.Z) - height; if (over > 0f) { hit.WaterDepth = over; hit.Wetness = 1f; } } return true;
        }

        // ---------------------------------------------------------------- overlaps

        public int OverlapSphere(in Vec3 center, float radius, ColliderFlags mask, ContactHit[] results)
        {
            if (results == null || results.Length == 0 || !(radius > 0f) || !center.IsFinite) return 0; var e = new Vec3(radius, radius, radius); var ball = new Solid { Kind = ColliderShape.Sphere, C = center, X = Vec3.Right, Y = Vec3.Up, Z = Vec3.Forward, H = e }; return Overlap(ball, center - e, center + e, mask, results);
        }
        public int OverlapBox(in Pose3 pose, in Vec3 halfExtents, ColliderFlags mask, ContactHit[] results)
        {
            if (results == null || results.Length == 0) return 0; var box = new Solid(ColliderShape.Box, pose, halfExtents); Aabb b = box.Bounds(); return b.Min.IsFinite && b.Max.IsFinite ? Overlap(box, b.Min, b.Max, mask, results) : 0;
        }
        int Overlap(in Solid q, in Vec3 min, in Vec3 max, ColliderFlags mask, ContactHit[] results)
        {
            int count = 0, x0 = CellTable.Cell(min.X), x1 = CellTable.Cell(max.X), z0 = CellTable.Cell(min.Z), z1 = CellTable.Cell(max.Z);
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 4096) { for (int i = 0; i < _used; i++) if (_s[i].Id != 0) Test(i, q, min, max, mask, results, ref count); }
            else
            {
                // A shape lies in several squares; it is tested in the first one it shares with the query and nowhere else.
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) for (int n = _all.First(x, z); n >= 0; n = _all.Next(n, x, z)) { int i = _all.Item(n); if (x == Math.Max(x0, _s[i].X0) && z == Math.Max(z0, _s[i].Z0)) Test(i, q, min, max, mask, results, ref count); }
                for (int i = 0; i < _huge.Count; i++) Test(_huge[i], q, min, max, mask, results, ref count);
            }
            for (int i = 1; i < count; i++) { ContactHit h = results[i]; int k = i - 1; for (; k >= 0 && Compare(_slot[results[k].Collider], _slot[h.Collider]) > 0; k--) results[k + 1] = results[k]; results[k + 1] = h; }
            return count;
        }
        void Test(int slot, in Solid q, in Vec3 min, in Vec3 max, ColliderFlags mask, ContactHit[] results, ref int count)
        {
            ref Shape s = ref _s[slot]; if ((s.Def.Flags & mask) == 0 || s.Min.X > max.X || s.Max.X < min.X || s.Min.Y > max.Y || s.Max.Y < min.Y || s.Min.Z > max.Z || s.Max.Z < min.Z) return;
            Vec3 point, normal; float depth; if (q.Kind == ColliderShape.Sphere) { depth = q.H.X - s.Solid.Nearest(q.C, out point, out normal); if (depth <= 0f) return; } else if (!s.Solid.Meets(q, out normal, out depth, out point)) return;
            var hit = new ContactHit { Collider = s.Id, Owner = s.Def.Owner, Point = point, Normal = normal, Depth = depth, Flags = s.Def.Flags, BreakEnergy = s.Def.BreakEnergy }; if (count < results.Length) { results[count++] = hit; return; }
            // Full: the shallowest contact gives up its place.
            int weak = 0; for (int i = 1; i < count; i++) if (Weaker(results[i], results[weak])) weak = i; if (Weaker(results[weak], hit)) results[weak] = hit;
        }
        bool Weaker(in ContactHit a, in ContactHit b) => a.Depth < b.Depth || (a.Depth == b.Depth && Compare(_slot[a.Collider], _slot[b.Collider]) > 0);

        // ---------------------------------------------------------------- rays

        public bool Raycast(in Vec3 origin, in Vec3 direction, float maxDistance, ColliderFlags mask, out RayHit hit)
        {
            hit = default; Vec3 dir = direction.Normalized; if (!origin.IsFinite || !dir.IsFinite || dir.SqrLength < 0.5f || !(maxDistance > 0f)) return false; int best = Walk(origin, dir, maxDistance, mask, false, out float t, out Vec3 normal);
            float reach = best >= 0 ? t : maxDistance; if (_terrain != null && _ray.Cast(origin, dir, reach, out float ground)) { Vec3 p = origin + dir * ground; hit = new RayHit { Distance = ground, Point = p, Normal = _terrain.Normal(p.X, p.Z), Owner = new EntityRef(EntityKind.World, 0), Surface = _terrain.Surface(p.X, p.Z), Terrain = true }; return true; }
            if (best < 0) return false; ref Shape s = ref _s[best]; hit = new RayHit { Distance = t, Point = origin + dir * t, Normal = normal, Owner = s.Def.Owner, Collider = s.Id, Surface = s.Def.Surface }; return true;
        }

        /// <summary>
        /// Whether light passes from a to b. Shapes around either end do not count: someone under a tree can look out, and a tree does not hide itself.
        /// </summary>
        public bool LineOfSight(in Vec3 a, in Vec3 b)
        {
            Vec3 d = b - a; float l = d.Length; if (!(l > 0.02f)) return true; if (!d.IsFinite) return false; d = d / l; if (Walk(a, d, l, ColliderFlags.BlocksSight, true, out _, out _) >= 0) return false;
            // Ends that rest on the ground are lifted a hand's breadth, or a probe could never see its own surroundings.
            const float lift = 0.05f; Vec3 from = a, to = b; if (_terrain == null) return true; from.Y = MathF.Max(a.Y, _terrain.Height(a.X, a.Z) + lift); to.Y = MathF.Max(b.Y, _terrain.Height(b.X, b.Z) + lift); d = to - from; l = d.Length; return l < 0.05f || !_ray.Cast(from, d / l, l - 0.02f, out _);
        }

        /// <summary>First shape along a ray, by squares. With sight set, any blocking shape will do and those holding an end of the line are ignored.</summary>
        int Walk(in Vec3 o, in Vec3 d, float max, ColliderFlags mask, bool sight, out float t, out Vec3 normal)
        {
            int best = -1; t = max; normal = -d; Vec3 end = o + d * max; for (int i = 0; i < _huge.Count; i++) { Along(_huge[i], o, d, end, mask, sight, ref best, ref t, ref normal); if (sight && best >= 0) return best; }
            const float size = CellTable.Size; int x = CellTable.Cell(o.X), z = CellTable.Cell(o.Z), px = int.MinValue, pz = 0, sx = d.X > 0f ? 1 : -1, sz = d.Z > 0f ? 1 : -1; float tx = MathF.Abs(d.X) > 1e-9f ? ((x + (sx > 0 ? 1 : 0)) * size - o.X) / d.X : float.MaxValue, tz = MathF.Abs(d.Z) > 1e-9f ? ((z + (sz > 0 ? 1 : 0)) * size - o.Z) / d.Z : float.MaxValue, stepX = MathF.Abs(d.X) > 1e-9f ? size / MathF.Abs(d.X) : float.MaxValue, stepZ = MathF.Abs(d.Z) > 1e-9f ? size / MathF.Abs(d.Z) : float.MaxValue;
            for (int guard = 0; guard < 200000; guard++)
            {
                for (int n = _all.First(x, z); n >= 0; n = _all.Next(n, x, z))
                {
                    int i = _all.Item(n); ref Shape s = ref _s[i]; if (px != int.MinValue && px >= s.X0 && px <= s.X1 && pz >= s.Z0 && pz <= s.Z1) continue; // already tested when the ray entered its squares
                    Along(i, o, d, end, mask, sight, ref best, ref t, ref normal); if (sight && best >= 0) return best;
                }
                px = x; pz = z; float leave = MathF.Min(tx, tz); if (leave >= t) break; if (tx <= tz) { x += sx; tx += stepX; } else { z += sz; tz += stepZ; }
            }
            return best;
        }
        void Along(int slot, in Vec3 o, in Vec3 d, in Vec3 end, ColliderFlags mask, bool sight, ref int best, ref float t, ref Vec3 normal)
        {
            ref Shape s = ref _s[slot]; if ((s.Def.Flags & mask) == 0 || !s.Solid.Ray(o, d, t, out float at, out Vec3 n)) return; if (sight && (s.Solid.Nearest(o, out _, out _) <= 0f || s.Solid.Nearest(end, out _, out _) <= 0f)) return;
            if (best < 0 || at < t || (at == t && Compare(slot, best) < 0)) { best = slot; t = at; normal = n; }
        }

        // ---------------------------------------------------------------- impacts

        public void ReportImpact(int collider, in Vec3 point, in Vec3 impulse, float energy, EntityRef source, int causeEvent)
        {
            if (!Find(collider, out int slot)) return; int tick = _ctx?.Tick ?? 0; if (_impacts.Count >= 256) { Forget(); if (_impacts.Count >= 256) _impacts.RemoveAt(0); } // nobody is ticking this world: keep the latest
            _impacts.Add(new ImpactReport { Tick = tick, Collider = collider, Owner = _s[slot].Def.Owner, Source = source, Point = point, Impulse = impulse, Energy = energy, CauseEvent = causeEvent });
        }

        // ---------------------------------------------------------------- saves

        /// <summary>
        /// Shapes themselves are rebuilt by their owners. What is kept is which props and fences have gone, the impacts still waiting to be read, and
        /// who held which id, because trucks remember what they are touching by id.
        /// </summary>
        public void Save(SaveNode node)
        {
            int initial = _initial < 0 ? _nextId - 1 : _initial; node.Set("next", _nextId).Set("initial", initial); var kept = new byte[initial + 1]; for (int id = 1; id <= initial; id++) if (_slot[id] >= 0) kept[id] = 1; node.SetBytes("kept", kept);
            SaveNode late = node.Array_("late"); for (int id = initial + 1; id < _nextId; id++) if (Find(id, out int slot)) { EntityRef o = _s[slot].Def.Owner; late.Add(id); late.Add((int)o.Kind); late.Add(o.Id); late.Add(o.Sub); }
            SaveNode a = node.Array_("impacts"); foreach (ImpactReport r in _impacts) a.AddObject().Set("t", r.Tick).Set("c", r.Collider).Set("o", r.Owner).Set("s", r.Source).Set("p", r.Point).Set("i", r.Impulse).Set("e", r.Energy).Set("v", r.CauseEvent);
            _fixtures.Save(node);
        }
        public void Load(SaveNode node)
        {
            _initial = node.GetInt("initial", _nextId - 1); byte[] kept = node.GetBytes("kept"); _keptAtSave = null; if (kept != null) { _keptAtSave = new bool[kept.Length]; for (int i = 0; i < kept.Length; i++) _keptAtSave[i] = kept[i] != 0; }
            _resume = new List<(EntityRef, int)>(); _resumeTicks = 0; SaveNode late = node["late"]; for (int i = 0; i + 3 < late.Count; i += 4) _resume.Add((new EntityRef((EntityKind)late[i + 1].AsInt, late[i + 2].AsInt, late[i + 3].AsInt), late[i].AsInt)); _nextId = Math.Max(_nextId, node.GetInt("next", _nextId));
            _impacts.Clear(); SaveNode a = node["impacts"]; for (int i = 0; i < a.Count; i++) { SaveNode r = a[i]; _impacts.Add(new ImpactReport { Tick = r.GetInt("t"), Collider = r.GetInt("c"), Owner = r.GetEntity("o"), Source = r.GetEntity("s"), Point = r.GetVec3("p"), Impulse = r.GetVec3("i"), Energy = r.GetFloat("e"), CauseEvent = r.GetInt("v") }); }
            _fixtures.Load(this, node);
        }
        /// <summary>While a save is being restored, gives an owner the id its shape had. 0 = hand out a new one.</summary>
        int Resume(in EntityRef owner)
        {
            if (_resume == null) return 0; int at = -1; for (int i = 0; i < _resume.Count; i++) if (_resume[i].owner.Equals(owner) && (at < 0 || _resume[i].id < _resume[at].id) && (_resume[i].id >= _slot.Length || _slot[_resume[i].id] < 0)) at = i; if (at < 0) return 0; int id = _resume[at].id; _resume.RemoveAt(at); return id;
        }
    }
}
