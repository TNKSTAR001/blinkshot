using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.App
{
    [Flags] public enum DebugParts : byte { None = 0, Ground = 1, Structures = 2, Actors = 4, Air = 8, All = 15 }

    /// <summary>
    /// Plain shapes straight from the simulation: ground in ten metre squares, a box for every building part that still stands (red once it is loose or damaged), the truck, people, probes, debris, and
    /// hoops up every vortex at the radius of its strongest wind. Shows what the simulation knows while there is nothing better to look at, and later whether the better thing tells the truth.
    /// </summary>
    public sealed class DebugView : IGameView
    {
        const int Cells = 96, MostDebris = 240; const float Near = 10f, Far = 80f;
        readonly DebugParts _always; readonly Func<bool> _everything; GameContext _g; bool _dead;
        readonly Shapes _shapes = new Shapes(); readonly VortexState[] _vortices = new VortexState[16]; readonly List<Building> _buildings = new List<Building>();
        GameObject _near, _far, _things, _air; Mesh _nearMesh, _farMesh, _thingsMesh, _airMesh; Vector3 _nearAt = Vector3.positiveInfinity, _farAt = Vector3.positiveInfinity; Material[] _soil, _walls, _solid, _lines;
        sealed class Building { public StructureInstance S; public GameObject Go; public Mesh Mesh; public int Version = -1; }

        /// <summary>always: what has no view of its own in this build. everything: whether a developer wants to see all of it over the real views.</summary>
        public DebugView(DebugParts always, Func<bool> everything) { _always = always; _everything = everything; }
        public string Name => "Debug shapes"; public int Order => 55;
        public void OnEvent(in SimEvent e) { }

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; if (Shader.Find("PrairieStatic/Lit") == null || Shader.Find("PrairieStatic/Emissive") == null) { _dead = true; Debug.LogWarning("The debug view has no shaders and stays empty."); yield break; }
            _soil = new[] { Paint(0.24f, 0.22f, 0.14f), Paint(0.19f, 0.185f, 0.11f) }; _walls = new[] { Paint(0.62f, 0.58f, 0.50f), Paint(0.27f, 0.24f, 0.22f), Paint(0.16f, 0.22f, 0.26f), Paint(0.62f, 0.13f, 0.07f) };
            _solid = new[] { Paint(0.75f, 0.72f, 0.66f), Paint(0.82f, 0.42f, 0.10f), Paint(0.33f, 0.24f, 0.15f) }; _lines = new[] { Glow(1.6f, 0.55f, 0.10f), Glow(0.25f, 0.70f, 1.4f), Glow(1.1f, 1.0f, 0.35f) };
            yield return 1f;
        }

        /// <summary>Made when they are first wanted, so the view costs a product build nothing.</summary>
        void MakeAll()
        {
            _near = Make("Ground near", _soil, out _nearMesh); _far = Make("Ground far", _soil, out _farMesh); _things = Make("Things", _solid, out _thingsMesh); _air = Make("Air", _lines, out _airMesh); _air.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; _far.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            if (_g.Sim.Structures != null) foreach (StructureInstance s in _g.Sim.Structures.All) { var b = new Building { S = s }; b.Go = Make("Structure " + s.Id, _walls, out b.Mesh); b.Go.transform.SetPositionAndRotation(Conv.V(s.Pose.Position), Conv.Q(s.Pose.Rotation)); _buildings.Add(b); }
        }

        public void Teardown()
        {
            foreach (Building b in _buildings) UnityEngine.Object.Destroy(b.Mesh); _buildings.Clear(); foreach (Mesh m in new[] { _nearMesh, _farMesh, _thingsMesh, _airMesh }) if (m != null) UnityEngine.Object.Destroy(m);
            foreach (Material[] set in new[] { _soil, _walls, _solid, _lines }) if (set != null) foreach (Material m in set) UnityEngine.Object.Destroy(m); _g = null;
        }

        public void Frame(in FrameInfo f)
        {
            if (_dead) return; DebugParts parts = _everything() ? DebugParts.All : _always; bool ground = (parts & DebugParts.Ground) != 0 && _g.Sim.Terrain != null, houses = (parts & DebugParts.Structures) != 0, actors = (parts & DebugParts.Actors) != 0, air = (parts & DebugParts.Air) != 0;
            // Over the real ground the squares would only hide it.
            ground &= (_always & DebugParts.Ground) != 0; if (_near == null) { if (parts == DebugParts.None) return; MakeAll(); }
            _near.SetActive(ground); _far.SetActive(ground); _things.SetActive(actors); _air.SetActive(air);
            if (ground) { Lay(_nearMesh, ref _nearAt, Near, 0f); Lay(_farMesh, ref _farAt, Far, -1.5f); }
            int built = 0; foreach (Building b in _buildings) { if (b.Go.activeSelf != houses) b.Go.SetActive(houses); if (houses && b.Version != b.S.Version && built < 4) { built++; Raise(b); } }
            if (actors) Things(in f); if (air) Air(in f);
        }

        // ---------------------------------------------------------------- shapes

        void Lay(Mesh mesh, ref Vector3 laid, float cell, float sink)
        {
            Vector3 eye = _g.View.Position; float step = cell * 8f; var at = new Vector3(Mathf.Round(eye.x / step) * step, 0f, Mathf.Round(eye.z / step) * step); if ((at - laid).sqrMagnitude < 1f) return; laid = at; ITerrain t = _g.Sim.Terrain; _shapes.Clear(2);
            for (int z = 0; z <= Cells; z++) for (int x = 0; x <= Cells; x++) { float wx = at.x + (x - Cells / 2) * cell, wz = at.z + (z - Cells / 2) * cell; _shapes.Point(new Vector3(wx, t.Height(wx, wz) + sink, wz), Conv.V(t.Normal(wx, wz))); }
            for (int z = 0; z < Cells; z++) for (int x = 0; x < Cells; x++)
            {
                if (sink < 0f && Mathf.Abs((x - Cells / 2 + 0.5f) * cell) < Near * Cells * 0.36f && Mathf.Abs((z - Cells / 2 + 0.5f) * cell) < Near * Cells * 0.36f) continue;
                int a = z * (Cells + 1) + x; _shapes.Quad(x + z & 1, a, a + Cells + 1, a + Cells + 2, a + 1);
            }
            _shapes.Write(mesh);
        }

        void Raise(Building b)
        {
            b.Version = b.S.Version; _shapes.Clear(4); ComponentDef[] all = b.S.Archetype.Components;
            for (int i = 0; i < all.Length; i++)
            {
                ComponentStatus s = b.S.Components[i].Status; if (s != ComponentStatus.Attached && s != ComponentStatus.Loosened) continue; ComponentDef d = all[i]; Pose3 off = b.S.Components[i].Offset; if (d.Kind == ComponentKind.Furnishing) continue;
                bool roof = d.Kind == ComponentKind.RoofCover || d.Kind == ComponentKind.RoofDeck || d.Kind == ComponentKind.MetalRoofPanel, open = d.Kind == ComponentKind.Window || d.Kind == ComponentKind.Door || d.Kind == ComponentKind.GarageDoor || d.Kind == ComponentKind.SlidingDoor;
                int kind = s == ComponentStatus.Loosened || b.S.Components[i].Damage > 0.25f ? 3 : roof ? 1 : open ? 2 : 0; Vector3 half = Conv.V(d.HalfExtents); half = new Vector3(Mathf.Max(half.x, 0.02f), Mathf.Max(half.y, 0.02f), Mathf.Max(half.z, 0.02f));
                Quaternion q = Conv.Q(d.Local.Rotation), o = new Quaternion(off.Rotation.X, off.Rotation.Y, off.Rotation.Z, off.Rotation.W); if (o.x * o.x + o.y * o.y + o.z * o.z + o.w * o.w > 0.5f) q = o * q; _shapes.Box(kind, Conv.V(d.Local.Position) + Conv.V(off.Position), q, half);
            }
            _shapes.Write(b.Mesh);
        }

        void Things(in FrameInfo f)
        {
            SimContext s = _g.Sim; _shapes.Clear(3); bool inside = _g.View.InsideVehicle; int mine = s.Player?.State.Vehicle ?? -1;
            if (s.Vehicles != null) foreach (VehicleState v in s.Vehicles.All)
            {
                if (inside && v.Id == mine) continue; Pose3 at = Conv.Between(v.PreviousBody, v.Body, f.Alpha); Quaternion q = Conv.Q(at.Rotation); Vector3 p = Conv.V(at.Position); VehicleDef d = v.Def; float h = Mathf.Max(1f, d.Height), low = h * 0.28f, belt = h * 0.6f;
                _shapes.Box(0, p + q * new Vector3(0f, (low + belt) * 0.5f, 0f), q, new Vector3(d.Width * 0.5f, (belt - low) * 0.5f, d.Length * 0.5f)); _shapes.Box(2, p + q * new Vector3(0f, (belt + h) * 0.5f, d.Length * 0.06f), q, new Vector3(d.Width * 0.42f, (h - belt) * 0.5f, d.Length * 0.19f));
                for (int i = 0; i < 4; i++) _shapes.Box(2, p + q * new Vector3((i & 1) == 0 ? -d.Track * 0.5f : d.Track * 0.5f, 0.38f, (i & 2) == 0 ? d.Wheelbase * 0.5f : -d.Wheelbase * 0.5f), q, new Vector3(0.13f, 0.38f, 0.38f));
            }
            if (s.Player != null && s.Player.State.Mode == PlayerMode.OnFoot && _g.View.Active != CameraMode.FirstPerson && _g.View.Active != CameraMode.Viewfinder) { PlayerState p = s.Player.State; Person(1, Vector3.Lerp(Conv.V(p.PreviousPosition), Conv.V(p.Position), f.Alpha), p.BodyYaw); }
            if (s.Residents != null) foreach (ResidentState r in s.Residents.All) Person(0, Conv.V(r.Position), r.Heading);
            if (s.Instruments != null) foreach (ProbeState p in s.Instruments.Probes) _shapes.Box(1, Conv.V(p.Pose.Position) + Vector3.up * 0.25f, Conv.Q(p.Pose.Rotation), new Vector3(0.35f, 0.25f, 0.35f));
            if (s.Debris != null) { IReadOnlyList<DebrisBody> all = s.Debris.Bodies; for (int i = 0; i < all.Count && i < MostDebris; i++) { DebrisBody b = all[i]; Pose3 at = Conv.Between(b.PreviousBody, b.Body, f.Alpha); _shapes.Box(b.Resting ? 2 : 1, Conv.V(at.Position), Conv.Q(at.Rotation), Vector3.Max(Conv.V(b.HalfExtents), Vector3.one * 0.02f)); } }
            _shapes.Write(_thingsMesh);
        }
        void Person(int kind, Vector3 feet, float yaw) { Quaternion q = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f); _shapes.Box(kind, feet + Vector3.up * 0.75f, q, new Vector3(0.23f, 0.75f, 0.14f)); _shapes.Box(kind, feet + Vector3.up * 1.63f, q, new Vector3(0.09f, 0.12f, 0.11f)); }

        void Air(in FrameInfo f)
        {
            SimContext s = _g.Sim; _shapes.Clear(3); Vector3 eye = _g.View.Position; int n = s.Vortices != null ? s.Vortices.GetVortices(f.Time, _vortices) : 0;
            for (int i = 0; i < n; i++)
            {
                VortexState v = _vortices[i]; int colour = v.Kind == VortexKind.Tornado ? 0 : 1; if (v.NodeCount == 0) continue; int step = Mathf.Max(1, v.NodeCount / 24); Vector3 last = Conv.V(v.Nodes[0].Position);
                for (int k = 0; k < v.NodeCount; k += step) { VortexNode node = v.Nodes[k]; Vector3 at = Conv.V(node.Position); float thick = Mathf.Max(0.15f, (at - eye).magnitude * 0.0012f); if (k > 0) _shapes.Rod(colour, last, at, thick); if (node.Vtan > 5f) Hoop(colour, at, node.CoreRadius, thick * 0.7f, 20); last = at; }
            }
            if (s.Weather != null) for (int i = 0; i < s.Weather.Cells.Count; i++) { StormCellState c = s.Weather.Cells[i]; Vector3 at = Conv.Ground(c.MesoCenter, c.BaseHeight); Hoop(2, at, Mathf.Max(50f, c.MesoRadius), Mathf.Max(1f, (at - eye).magnitude * 0.0012f), 48); }
            _shapes.Write(_airMesh);
        }
        void Hoop(int colour, Vector3 at, float radius, float thick, int sides) { Vector3 a = at + new Vector3(0f, 0f, radius); for (int i = 1; i <= sides; i++) { float t = i * 2f * Mathf.PI / sides; Vector3 b = at + new Vector3(Mathf.Sin(t) * radius, 0f, Mathf.Cos(t) * radius); _shapes.Rod(colour, a, b, thick); a = b; } }

        // ---------------------------------------------------------------- engine objects

        static Material Paint(float r, float g, float b) { var m = new Material(Shader.Find("PrairieStatic/Lit")) { name = "Debug paint" }; m.SetColor("_BaseColor", new Color(r, g, b, 1f)); m.SetFloat("_Smoothness", 0.2f); m.SetFloat("_WetResponse", 0f); return m; }
        static Material Glow(float r, float g, float b) { var m = new Material(Shader.Find("PrairieStatic/Emissive")) { name = "Debug line" }; m.SetColor("_BaseColor", Color.black); m.SetColor("_Emission", new Color(r, g, b, 1f)); m.SetFloat("_Falloff", 0f); m.SetFloat("_Smoothness", 0f); return m; }
        GameObject Make(string name, Material[] materials, out Mesh mesh)
        {
            var go = new GameObject("Debug " + name); go.transform.SetParent(_g.Root, false); mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; mesh.MarkDynamic(); go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = materials; return go;
        }

        /// <summary>Boxes and rods collected into one mesh with a list of triangles per colour. Keeps its lists, so a rebuild every frame makes no garbage.</summary>
        sealed class Shapes
        {
            readonly List<Vector3> _points = new List<Vector3>(16384), _normals = new List<Vector3>(16384); readonly List<int>[] _triangles = { new List<int>(32768), new List<int>(8192), new List<int>(8192), new List<int>(1024) }; int _colours;
            static readonly Vector3[] Out = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back }, Up = { Vector3.up, Vector3.up, Vector3.forward, Vector3.forward, Vector3.up, Vector3.up };

            public void Clear(int colours) { _points.Clear(); _normals.Clear(); foreach (List<int> t in _triangles) t.Clear(); _colours = colours; }
            public void Point(Vector3 p, Vector3 n) { _points.Add(p); _normals.Add(n); }
            /// <summary>Clockwise seen from outside, as the engine wants it.</summary>
            public void Quad(int colour, int a, int b, int c, int d) { List<int> t = _triangles[colour]; t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            public void Box(int colour, Vector3 at, Quaternion q, Vector3 half)
            {
                for (int i = 0; i < 6; i++)
                {
                    Vector3 n = Out[i], u = Up[i], r = Vector3.Cross(u, n), c = Vector3.Scale(n, half), du = Vector3.Scale(u, half), dr = Vector3.Scale(r, half), turned = q * n; int k = _points.Count;
                    Point(at + q * (c - dr - du), turned); Point(at + q * (c - dr + du), turned); Point(at + q * (c + dr + du), turned); Point(at + q * (c + dr - du), turned); Quad(colour, k, k + 3, k + 2, k + 1);
                }
            }
            public void Rod(int colour, Vector3 a, Vector3 b, float radius)
            {
                Vector3 along = b - a; if (along.sqrMagnitude < 1e-6f) return; Vector3 side = Vector3.Cross(along, Mathf.Abs(along.y) > along.magnitude * 0.9f ? Vector3.right : Vector3.up).normalized, up = Vector3.Cross(side, along).normalized; int k = _points.Count;
                for (int i = 0; i < 3; i++) { float t = i * 2.0944f; Vector3 n = side * Mathf.Cos(t) + up * Mathf.Sin(t); Point(a + n * radius, n); Point(b + n * radius, n); }
                for (int i = 0; i < 3; i++) { int p = k + i * 2, o = k + (i + 1) % 3 * 2; Quad(colour, p, p + 1, o + 1, o); Quad(colour, p, o, o + 1, p + 1); }
            }
            public void Write(Mesh m)
            {
                m.Clear(); m.SetVertices(_points); m.SetNormals(_normals); m.subMeshCount = _colours; for (int i = 0; i < _colours; i++) m.SetTriangles(_triangles[i], i, false); m.RecalculateBounds();
            }
        }
    }
}
