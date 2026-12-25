using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// The poles: meshes near the camera, shared by all poles that carry the same things in the same places, and strips in the wire batch from where the wood
    /// gets thinner than two or three pixels, so the line of poles stays unbroken all the way to the horizon.
    /// </summary>
    internal sealed class PowerPoles
    {
        sealed class Look { public PoleKit Kit; public readonly PropBatch[] Lods = new PropBatch[3]; }
        struct Broken { public Look Stub, Rest; }
        /// <summary>A line whose ends ride on poles or are fixed in the ground.</summary>
        struct Rig { public int Id, NodeA, NodeB; public Vector3 A, B; public float Ra, Rb, Hang, Length, Tint, Visibility; public bool StandsIn, Snaps; }

        readonly PowerNet _net; readonly PropMaterials _materials; readonly WireBatch _lines; readonly Look[] _look; readonly Broken[] _broken; readonly bool[] _isBroken; readonly List<Look> _all = new List<Look>(); readonly Dictionary<string, Look> _byKey = new Dictionary<string, Look>();
        readonly List<Rig> _rigs = new List<Rig>(); readonly List<int>[] _rigsOf; readonly List<Mesh> _meshes = new List<Mesh>(); PropBatch _heave; public readonly PoleKit[] Kits; public int Drawn, Triangles, Calls;
        readonly float[] _distance;

        public PowerPoles(PowerNet net, PropMaterials materials, WireBatch lines)
        {
            _net = net; _materials = materials; _lines = lines; int n = net.Nodes.Length; _look = new Look[n]; _broken = new Broken[n]; _isBroken = new bool[n]; Kits = new PoleKit[n]; _rigsOf = new List<int>[n]; _distance = new float[n];
            for (int i = 0; i < n; i++) { _rigsOf[i] = new List<int>(6); if (PowerNet.IsPole(net.Nodes[i])) Kits[i] = PoleKit.Of(net, i); }
        }

        /// <summary>One pole's meshes; stepped by the caller so that loading keeps moving.</summary>
        public void Prepare(int i)
        {
            PoleKit kit = Kits[i]; if (kit == null) return; if (!_byKey.TryGetValue(kit.Key, out Look l)) _byKey[kit.Key] = l = Make(kit, -1f, 1000f); _look[i] = l; Rigging(i);
        }
        Look Make(PoleKit kit, float from, float to)
        {
            var l = new Look { Kit = kit }; for (int d = 0; d < 3; d++) { MeshBuilder b = PowerPoleMesh.Build(kit, d, from, to); Mesh m = b.ToMesh("pole " + d); _meshes.Add(m); l.Lods[d] = new PropBatch(m, _materials.Get(b.Materials), 8); l.Lods[d].Clear(); } _all.Add(l); return l;
        }

        // ---- lines that belong to poles

        void Line(int node, Vector3 a, float ra, int other, Vector3 b, float rb, float hang, float tint, float visibility, bool standsIn, int segments, bool snaps = false)
        {
            int id = _lines.Add(segments); if (id < 0) return; Vector3 wa = node < 0 ? a : _net.Pose(node).Point(a), wb = other < 0 ? b : _net.Pose(other).Point(b);
            _rigs.Add(new Rig { Id = id, NodeA = node, NodeB = other, A = a, B = b, Ra = ra, Rb = rb, Hang = hang, Length = Vector3.Distance(wa, wb), Tint = tint, Visibility = visibility, StandsIn = standsIn, Snaps = snaps }); if (node >= 0) _rigsOf[node].Add(_rigs.Count - 1); if (other >= 0 && other != node) _rigsOf[other].Add(_rigs.Count - 1);
        }
        void Rigging(int i)
        {
            PoleKit k = Kits[i]; PowerNodeDef n = k.Def; float h = n.Height, wood = k.Steel ? WireBatch.Aluminium : WireBatch.Timber, rTop = PowerNet.RadiusAt(n, h); PowerNodeState state = _net.State(i);
            // Far stand-ins. The pole in two pieces, so that a snapped one can break there.
            float cut = PowerSystem.BreakHeight(n); if (k.Rack) { for (int s = -1; s <= 1; s += 2) Line(i, new Vector3(s * 1.75f, 0f, 0f), 0.1f, i, new Vector3(s * 1.75f, h + 0.5f, 0f), 0.09f, 0f, wood, 0.8f, true, 1); Line(i, new Vector3(-1.75f, h, 0f), 0.09f, i, new Vector3(1.75f, h, 0f), 0.09f, 0f, wood, 0.8f, true, 1); }
            else { Line(i, new Vector3(0f, -0.3f, 0f), PowerNet.RadiusAt(n, 0f), i, new Vector3(0f, cut - 0.001f, 0f), PowerNet.RadiusAt(n, cut), 0f, wood, 0.8f, true, 1); Line(i, new Vector3(0f, cut + 0.001f, 0f), PowerNet.RadiusAt(n, cut), i, new Vector3(0f, h, 0f), rTop, 0f, wood, 0.8f, true, 1); }
            foreach (PoleArm a in k.Arms) { if (a.Z < 0f) continue; Vector3 x = Quaternion.AngleAxis(a.Yaw * Mathf.Rad2Deg, Vector3.up) * new Vector3(a.Half, 0f, 0f), c = new Vector3(0f, a.Y + 0.02f, 0f); Line(i, c - x, 0.085f, i, c + x, 0.085f, 0f, wood, 0.8f, true, 1); }
            if (n.Transformer) { float y = h - 2.95f; int tanks = k.Bank && n.Name != null && n.Name.Contains("bank") ? 2 : 1; for (int t = 0; t < tanks; t++) { float x = tanks == 1 ? k.TankSide * 0.5f : -0.5f + t; Line(i, new Vector3(x, y, 0f), 0.25f, i, new Vector3(x, y + 0.95f, 0f), 0.25f, 0f, WireBatch.Paint, 0.8f, true, 1); } }
            if (k.Recloser) Line(i, new Vector3(0f, h - 2.7f, 0.45f), 0.3f, i, new Vector3(0f, h - 2.05f, 0.45f), 0.3f, 0f, WireBatch.Paint, 0.8f, true, 1);
            // Guys down to an anchor, on the side away from the pull.
            foreach (Vector3 g in k.Guys)
            {
                float y = h - 0.75f; foreach (PoleArm a in k.Arms) y = Mathf.Min(y, a.Y - 0.25f); Vector3 top = new Vector3(0f, y, 0f) + g * PowerNet.RadiusAt(n, y), foot = Conv.V(n.Position) + Quaternion.Euler(0f, n.Heading * Mathf.Rad2Deg, 0f) * (g * (y * 0.62f)); foot.y = _net.Sim.Terrain != null ? _net.Sim.Terrain.Height(foot.x, foot.z) + 0.12f : Conv.V(n.Position).y;
                Line(i, top, 0.0052f, -1, foot, 0.0052f, 0f, WireBatch.Aluminium, 0.75f, false, 1, true); Vector3 up = (_net.Pose(i).Point(top) - foot).normalized; if (state.Status == PoleStatus.Standing) Line(-1, foot + up * 0.15f, 0.022f, -1, foot + up * 2.35f, 0.022f, 0f, WireBatch.Yellow, 1f, false, 1);
            }
            // Jumpers carry the current past strain insulators and down to the equipment.
            for (int a = 0; a < k.Holds.Count; a++) { WireHold p = k.Holds[a]; if (p.Kind != WireGrip.Strain) continue; for (int b = a + 1; b < k.Holds.Count; b++) { WireHold q = k.Holds[b]; if (q.Kind != WireGrip.Strain || q.WireIndex != p.WireIndex || q.Span == p.Span) continue; Line(i, p.Wire, 0.006f, i, q.Wire, 0.006f, 0.30f, WireBatch.Aluminium, 0.8f, false, 7); break; } }
            if (n.Transformer) { WireHold? feed = null; foreach (WireHold p in k.Holds) if (p.Kind != WireGrip.Clevis && (feed == null || p.Wire.x * k.TankSide > feed.Value.Wire.x * k.TankSide)) feed = p; if (feed != null) { Vector3 q = Quaternion.AngleAxis(k.Bank && k.Def.Name != null && k.Def.Name.Contains("bank") ? 0f : 90f * k.TankSide, Vector3.up) * new Vector3(0.02f, 0f, PowerNet.RadiusAt(n, h - 2.3f) + 0.345f); q.y = h - 1.82f; Line(i, feed.Value.Wire, 0.004f, i, q, 0.004f, 0.12f, WireBatch.Aluminium, 0.8f, false, 5); } }
        }

        /// <summary>Puts the lines of every pole that moved where the pole is now.</summary>
        public void Follow(bool[] moved)
        {
            for (int i = 0; i < _rigsOf.Length; i++) if (moved[i]) foreach (int r in _rigsOf[i]) Place(_rigs[r]);
            for (int i = 0; i < moved.Length; i++) if (moved[i]) Break(i);
        }
        public void PlaceAll() { foreach (Rig r in _rigs) Place(r); for (int i = 0; i < Kits.Length; i++) Break(i); }
        void Place(in Rig r)
        {
            Vector3 a = r.NodeA < 0 ? r.A : _net.Pose(r.NodeA).Point(r.A), b = r.NodeB < 0 ? r.B : _net.Pose(r.NodeB).Point(r.B); Vector3 hang = new Vector3(0f, -r.Hang, 0f);
            if (r.Snaps) { float d = Vector3.Distance(a, b); if (d > r.Length * 1.03f) { _lines.Hide(r.Id); return; } if (d < r.Length) { float slack = Mathf.Sqrt(0.375f * d * (r.Length - d)); hang.y = -Mathf.Min(slack, Mathf.Max(0f, (a.y + b.y) * 0.5f - Mathf.Min(a.y, b.y) + 0.05f)); } }
            _lines.Set(r.Id, a, r.Ra, b, r.Rb, hang, r.Tint, r.Visibility, r.StandsIn);
        }
        /// <summary>Cuts the mesh of a pole that has snapped, and joins it again when a crew has set a new one.</summary>
        void Break(int i)
        {
            if (Kits[i] == null) return; bool broken = _net.State(i).Status >= PoleStatus.Snapped && _net.BreakHeight(i) > 0f; if (broken == _isBroken[i]) return; _isBroken[i] = broken; if (!broken) return; float y = _net.BreakHeight(i); _broken[i] = new Broken { Stub = Make(Kits[i], -1f, y), Rest = Make(Kits[i], y, 1000f) };
        }

        // ---- drawing

        public float Distance(int node) => _distance[node];
        public void Draw(in PropView view, float detail)
        {
            for (int i = 0; i < _all.Count; i++) for (int d = 0; d < 3; d++) _all[i].Lods[d].Clear(); _heave?.Clear(); Drawn = Triangles = Calls = 0;
            for (int i = 0; i < _look.Length; i++)
            {
                if (_look[i] == null) continue; PoleKit k = Kits[i]; PolePose p = _net.Pose(i); Vector3 mid = p.Point(new Vector3(0f, k.Def.Height * 0.5f, 0f)); float dist = Vector3.Distance(mid, view.Eye); _distance[i] = dist; float wide = view.Pixels(k.Def.ButtDiameter * 0.8f, dist);
                if (wide < 1.35f || !view.Wants(mid, k.Def.Height * 0.62f)) continue;   // the strip has taken over well before this
                int lod = dist < 26f * detail ? 0 : dist < 75f * detail ? 1 : 2;
                if (_isBroken[i]) { _broken[i].Stub.Lods[lod].Add(p.Bottom); _broken[i].Rest.Lods[lod].Add(p.Top()); }
                else { _look[i].Lods[lod].Add(p.Top()); if (_net.State(i).Status >= PoleStatus.Snapped && dist < 120f * detail) Heave(p); }
                Drawn++;
            }
            for (int i = 0; i < _all.Count; i++) for (int d = 0; d < 3; d++) { PropBatch b = _all[i].Lods[d]; if (b.Count == 0) continue; Calls += b.Draw(true); Triangles += b.Triangles * b.Count; }
            if (_heave != null && _heave.Count > 0) { Calls += _heave.Draw(false); Triangles += _heave.Triangles * _heave.Count; }
        }
        void Heave(in PolePose p)
        {
            if (_heave == null) { MeshBuilder b = PowerPoleMesh.Heave(5u); Mesh m = b.ToMesh("heave"); _meshes.Add(m); _heave = new PropBatch(m, _materials.Get(b.Materials), 8); _heave.Clear(); } _heave.Add(p.Bottom);
        }
        public void Destroy() { foreach (Mesh m in _meshes) Object.Destroy(m); _meshes.Clear(); }
    }
}
