using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Everything on a vehicle that hangs or stands free: the coiled cord of the radio, a brass bob under the mirror, the whips of the antennas, the mast of the weather station with its cups and vane. All of it
    /// is moved by what the body really does and by the air that really goes past, so it tells the player what the truck feels before anything else does.
    /// </summary>
    internal sealed class CockpitSwing
    {
        /// <summary>A mesh that is bent on the processor: rest points and how much each follows the free end.</summary>
        sealed class Bent { public Mesh Mesh; public Vector3[] Rest, Now; public float[] Share; public Vector3 Sent = new Vector3(9f, 0f, 0f); public Transform Node; public MeshRenderer Renderer; }
        struct Whip { public VehicleJoint Joint; public Bent Near; public float Length, Omega, Give; public Spring1 X, Z; public Vector3 At; public VehiclePart Part; }

        readonly Whip[] _whips; readonly Bent _cord; readonly VehicleJoint _mast, _cups, _vane, _bob; Spring1 _mastX, _mastZ, _bobX, _bobZ, _bobTwist, _vaneTurn, _cordX, _cordY, _cordZ; float _cupAngle, _cupRate, _vaneAt; bool _started; readonly List<Object> _made = new List<Object>(); Vector3 _bobAt;

        public CockpitSwing(VehicleRig rig, GameContext g)
        {
            var w = new List<Whip>(); foreach (string name in new[] { "whip_1", "whip_2" }) { VehicleJoint j = rig.Joint(name); if (j == null) continue; MeshRenderer r = VehicleRig.Main(j); if (r == null) continue; float top = r.GetComponent<MeshFilter>().sharedMesh.bounds.max.y; if (top < 0.2f) continue; Bent b = Own(r, true, p => Mathf.Pow(Mathf.Clamp01(p.y / top), 1.7f)); w.Add(new Whip { Joint = j, Near = b, Length = top, Omega = 2f * Mathf.PI * (top > 1.2f ? 1.7f : 2.6f), Give = top > 1.2f ? 0.00052f : 0.00036f, At = rig.Node.InverseTransformPoint(j.Node.position), Part = name == "whip_1" ? VehiclePart.Antenna : VehiclePart.Bed }); }
            _whips = w.ToArray(); _mast = rig.Parts[(int)VehiclePart.RoofStation]; _cups = rig.Joint("anemometer_cups"); _vane = rig.Joint("wind_vane"); VehicleJoint inside = rig.Joint("interior"), handset = rig.Joint("radio_handset"), mirror = rig.Joint("mirror_inner"); if (inside == null) return; if (handset != null) _cord = Cord(rig, inside); if (mirror != null) { _bob = Bob(rig, g, mirror); _bobAt = mirror.RestPosition; }
        }

        Bent Own(MeshRenderer r, bool swap, System.Func<Vector3, float> share)
        {
            var f = r.GetComponent<MeshFilter>(); if (!f.sharedMesh.isReadable) return null; Mesh from = f.sharedMesh, m = Copy(from); f.sharedMesh = m; _made.Add(m); var b = new Bent { Mesh = m, Rest = from.vertices, Now = from.vertices, Node = r.transform, Renderer = r }; b.Share = new float[b.Rest.Length]; for (int i = 0; i < b.Share.Length; i++) b.Share[i] = share(b.Rest[i]); Bounds box = m.bounds; box.Expand(1.2f); m.bounds = box; return b;
        }
        static Mesh Copy(Mesh a)
        {
            var m = new Mesh { name = a.name + " (free)", indexFormat = a.indexFormat }; m.vertices = a.vertices; m.normals = a.normals; if (a.tangents.Length > 0) m.tangents = a.tangents; if (a.uv.Length > 0) m.uv = a.uv; if (a.colors32.Length > 0) m.colors32 = a.colors32; m.subMeshCount = a.subMeshCount; for (int i = 0; i < a.subMeshCount; i++) m.SetTriangles(a.GetTriangles(i), i); m.bounds = a.bounds; m.MarkDynamic(); return m;
        }

        /// <summary>
        /// The cord is modelled as part of the cab. It is cut out here into a mesh of its own: the triangles of the rubber that lie within a few centimetres of its run. The cab keeps the rest.
        /// </summary>
        Bent Cord(VehicleRig rig, VehicleJoint inside)
        {
            MeshRenderer cab = VehicleRig.Main(inside); if (cab == null) return null; var filter = cab.GetComponent<MeshFilter>(); Mesh a = filter.sharedMesh; if (!a.isReadable) return null; int node = System.Array.FindIndex(rig.Model.Nodes, t => t == cab.transform); string[] names = rig.Materials.Names(node); int slot = System.Array.IndexOf(names, "veh_rubber"); if (slot < 0) return null;
            Vector3[] run = { new Vector3(-0.036f, 0.772f, 0.752f), new Vector3(0.010f, 0.700f, 0.700f), new Vector3(0.105f, 0.665f, 0.690f), new Vector3(0.185f, 0.760f, 0.700f), new Vector3(0.165f, 0.890f, 0.708f), new Vector3(0.158f, 0.930f, 0.716f) }; Vector3 origin = rig.Node.InverseTransformPoint(cab.transform.position);
            Vector3[] pos = a.vertices, nrm = a.normals; Vector2[] uv = a.uv; Color32[] col = a.colors32; int[] tris = a.GetTriangles(slot); var keep = new List<int>(); var map = new Dictionary<int, int>(); var p = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var c = new List<Color32>(); var t2 = new List<int>(); var share = new List<float>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                bool on = true; for (int k = 0; k < 3 && on; k++) on = Near(run, pos[tris[i + k]] + origin, out _) < 0.0145f; if (!on) { keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]); continue; }
                for (int k = 0; k < 3; k++) { int v = tris[i + k]; if (!map.TryGetValue(v, out int to)) { to = p.Count; map[v] = to; Near(run, pos[v] + origin, out float at); p.Add(pos[v]); n.Add(nrm[v]); if (uv.Length > v) u.Add(uv[v]); if (col.Length > v) c.Add(col[v]); share.Add(4f * at * (1f - at)); } t2.Add(to); }
            }
            if (t2.Count < 90) return null; Mesh rest = Copy(a); rest.SetTriangles(keep, slot); filter.sharedMesh = rest; _made.Add(rest); var m = new Mesh { name = "radio cord" }; m.SetVertices(p); m.SetNormals(n); if (u.Count == p.Count) m.SetUVs(0, u); if (c.Count == p.Count) m.SetColors(c); m.SetTriangles(t2, 0); m.RecalculateBounds(); Bounds box = m.bounds; box.Expand(0.3f); m.bounds = box; m.MarkDynamic(); _made.Add(m);
            var go = new GameObject("radio_cord"); go.transform.SetParent(cab.transform, false); go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = cab.sharedMaterials[slot]; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return new Bent { Mesh = m, Rest = p.ToArray(), Now = p.ToArray(), Share = share.ToArray(), Node = go.transform, Renderer = r };
        }
        /// <summary>Distance of a point from the run and how far along it, 0..1, it lies.</summary>
        static float Near(Vector3[] run, Vector3 p, out float along)
        {
            float best = 9f; along = 0f; float total = 0f; for (int i = 0; i + 1 < run.Length; i++) total += (run[i + 1] - run[i]).magnitude; float done = 0f; const int n = 8;
            for (int i = 0; i + 1 < run.Length; i++)
            {
                // The run is a smooth curve through these points; eight chords a stretch are close enough.
                Vector3 a = run[Mathf.Max(0, i - 1)], b = run[i], c = run[i + 1], d = run[Mathf.Min(run.Length - 1, i + 2)], from = b; float l = (c - b).magnitude;
                for (int k = 1; k <= n; k++) { float t = k / (float)n; Vector3 to = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t), e = to - from; float s = Mathf.Clamp01(Vector3.Dot(p - from, e) / Mathf.Max(1e-8f, e.sqrMagnitude)), q = (p - from - e * s).magnitude; if (q < best) { best = q; along = (done + l * (k - 1 + s) / n) / total; } from = to; } done += l;
            }
            return best;
        }

        /// <summary>A surveyor's brass bob on a waxed string. It hangs from the stem of the mirror and points down when the truck does not.</summary>
        VehicleJoint Bob(VehicleRig rig, GameContext g, VehicleJoint mirror)
        {
            var b = new MeshBuilder { Color = new Color32(255, 40, 0, 255) }; b.Material("bob_string"); b.Cylinder(Vector3.zero, new Vector3(0f, -0.098f, 0f), 0.0007f, 0.0007f, 5, false); b.Cylinder(new Vector3(0f, -0.094f, 0f), new Vector3(0f, -0.101f, 0f), 0.0016f, 0.0016f, 7);
            b.Material("bob_brass"); b.Cylinder(new Vector3(0f, -0.100f, 0f), new Vector3(0f, -0.108f, 0f), 0.0034f, 0.0040f, 14); b.Cylinder(new Vector3(0f, -0.108f, 0f), new Vector3(0f, -0.111f, 0f), 0.0040f, 0.0088f, 18, false); b.Cylinder(new Vector3(0f, -0.111f, 0f), new Vector3(0f, -0.124f, 0f), 0.0088f, 0.0088f, 18, false); b.Cylinder(new Vector3(0f, -0.124f, 0f), new Vector3(0f, -0.146f, 0f), 0.0088f, 0.0014f, 18, false); b.Material("bob_string"); b.Cylinder(new Vector3(0f, -0.146f, 0f), new Vector3(0f, -0.149f, 0f), 0.0014f, 0.0003f, 8);
            Mesh m = b.ToMesh("brass bob"); _made.Add(m); Material brass = g.Materials.Clone("veh_chrome"), string_ = g.Materials.Clone("veh_rubber"); brass.SetColor("_BaseColor", new Color(0.80f, 0.56f, 0.25f).gamma); brass.SetFloat("_Smoothness", 0.74f); brass.SetFloat("_Metallic", 1f); string_.SetColor("_BaseColor", new Color(0.30f, 0.045f, 0.03f).gamma); _made.Add(brass); _made.Add(string_);
            var go = new GameObject("brass_bob"); go.transform.SetParent(mirror.Node.parent, false); go.transform.localPosition = mirror.RestPosition + new Vector3(0.012f, -0.034f, 0.012f); go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); var mats = new Material[b.Materials.Length]; for (int i = 0; i < mats.Length; i++) mats[i] = b.Materials[i] == "bob_brass" ? brass : string_; r.sharedMaterials = mats; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return VehicleJoint.Of(go.transform);
        }

        public void Frame(VehicleRig rig, GameContext g, in FrameInfo f, bool seated)
        {
            VehicleMotion m = rig.Motion; VehicleState s = rig.State; float dt = f.SimDt; if (m.Jumped || !_started) { _started = true; _mastX = _mastZ = _bobX = _bobZ = _bobTwist = _cordX = _cordY = _cordZ = default; for (int i = 0; i < _whips.Length; i++) { _whips[i].X = _whips[i].Z = default; } _vaneAt = Mathf.Atan2(-m.Wind.x, -m.Wind.z) * Mathf.Rad2Deg; }
            Vector3 wind = m.Wind; float u = wind.magnitude; if (!seated) Outside(rig, in f, wind, u); if (!seated && rig.Distance > 9f) return; float tremble = rig.Tremble;
            if (_bob != null)
            {
                // A pendulum in the axes of the truck: it wants to hang along the felt gravity. String 0.13 m, 1.4 Hz, hardly damped.
                Vector3 felt = m.FeltAt(_bobAt); float down = Mathf.Max(3f, felt.y); if (dt > 0f) { int n = dt > 0.012f ? 3 : 2; for (int i = 0; i < n; i++) { _bobX.Step(Mathf.Atan2(-felt.x, down), 8.7f, 0.035f, dt / n); _bobZ.Step(Mathf.Atan2(-felt.z, down), 8.7f, 0.035f, dt / n); _bobTwist.Step(_bobX.Velocity * 0.4f, 2.2f, 0.05f, dt / n); } }
                float limit = 1.25f, ax = Mathf.Clamp(_bobX.Value, -limit, limit), az = Mathf.Clamp(_bobZ.Value, -limit, limit); ax += tremble * 0.004f * SimNoise.Time1(f.Time * 11.0, 3u); _bob.Turn(Quaternion.Euler(-az * Mathf.Rad2Deg, _bobTwist.Value * Mathf.Rad2Deg, ax * Mathf.Rad2Deg));
            }
            if (_cord != null && dt > 0f)
            {
                Vector3 felt = m.FeltAt(new Vector3(0.1f, 0.7f, 0.7f)); _cordX.Step(-felt.x * 0.0042f, 13f, 0.09f, dt); _cordZ.Step(-felt.z * 0.0042f, 12f, 0.09f, dt); _cordY.Step(-(felt.y - 9.81f) * 0.0030f, 19f, 0.10f, dt); Vector3 d = Vector3.ClampMagnitude(new Vector3(_cordX.Value, _cordY.Value, _cordZ.Value), 0.045f); if (tremble > 0f) d.y += tremble * 0.0006f * SimNoise.Time1(f.Time * 14.0, 8u);
                if ((d - _cord.Sent).sqrMagnitude > 2e-8f) { _cord.Sent = d; for (int i = 0; i < _cord.Now.Length; i++) _cord.Now[i] = _cord.Rest[i] + d * _cord.Share[i]; _cord.Mesh.vertices = _cord.Now; }
            }
        }

        void Outside(VehicleRig rig, in FrameInfo f, Vector3 wind, float u)
        {
            VehicleState s = rig.State; float dt = f.SimDt;
            for (int i = 0; i < _whips.Length; i++)
            {
                ref Whip w = ref _whips[i]; float d = s.PartDamage[(int)VehiclePart.Antenna], bad = w.Part == VehiclePart.Antenna ? d : 0f; w.Joint.Show(!s.PartMissing[(int)w.Part] && bad < 0.95f); if (!w.Joint.Shown) continue;
                // Drag bends it with the square of the wind; the wind's own roughness and the body's jolts keep it moving at its own pitch.
                Vector3 felt = rig.Motion.FeltAt(w.At + new Vector3(0f, w.Length * 0.7f, 0f)); float gust = 1f + 0.16f * SimNoise.Time1(f.Time * 2.7 + i * 31.0, 61u); Vector3 push = wind * (u * w.Give * gust * w.Length) - new Vector3(felt.x, 0f, felt.z) * (0.62f / (w.Omega * w.Omega)); float lim = w.Length * 0.62f; push = Vector3.ClampMagnitude(push, lim);
                if (dt > 0f) { int n = dt > 0.012f ? 2 : 1; for (int k = 0; k < n; k++) { w.X.Step(push.x, w.Omega, 0.055f, dt / n); w.Z.Step(push.z, w.Omega, 0.055f, dt / n); } } Vector3 tip = Vector3.ClampMagnitude(new Vector3(w.X.Value, 0f, w.Z.Value), lim); if (bad > 0.3f) tip += new Vector3((rig.Hash(31) - 0.5f) * w.Length, 0f, -0.35f * w.Length) * (bad - 0.3f);
                if (w.Near == null || rig.Distance > 45f || rig.Model.Lod > 0) { w.Joint.Turn(Quaternion.FromToRotation(Vector3.up, (Vector3.up * w.Length + tip * 0.8f).normalized)); continue; }
                w.Joint.Turn(Quaternion.identity); if ((tip - w.Near.Sent).sqrMagnitude < 1e-7f) continue; w.Near.Sent = tip; float drop = tip.sqrMagnitude / (2f * w.Length) * 0.95f; Vector3[] now = w.Near.Now, rest = w.Near.Rest; float[] share = w.Near.Share; for (int k = 0; k < now.Length; k++) { float a = share[k]; now[k] = new Vector3(rest[k].x + tip.x * a, rest[k].y - drop * a * a, rest[k].z + tip.z * a); } w.Near.Mesh.vertices = now;
            }
            if (_mast != null)
            {
                Vector3 felt = rig.Motion.FeltAt(_mast.RestPosition + Vector3.up * 0.6f); Vector3 push = wind * (u * 1.6e-5f * (1f + 0.2f * SimNoise.Time1(f.Time * 3.3, 62u))) - new Vector3(felt.x, 0f, felt.z) * 0.0011f; if (dt > 0f) { int n = dt > 0.012f ? 2 : 1; for (int k = 0; k < n; k++) { _mastX.Step(push.x, 36f, 0.07f, dt / n); _mastZ.Step(push.z, 36f, 0.07f, dt / n); } }
                float d = s.PartDamage[(int)VehiclePart.RoofStation]; _mast.Show(!s.PartMissing[(int)VehiclePart.RoofStation]); float bend = Mathf.Max(0f, d - 0.25f); _mast.Turn(Quaternion.Euler((_mastZ.Value - bend * 0.75f) * Mathf.Rad2Deg, 0f, (-_mastX.Value + bend * (rig.Hash(32) - 0.5f) * 1.3f) * Mathf.Rad2Deg));
                bool jam = d > 0.7f; float flat = Mathf.Sqrt(wind.x * wind.x + wind.z * wind.z); if (dt > 0f) { _cupRate += ((jam ? 0f : flat * 0.36f / 0.075f) - _cupRate) * (1f - Mathf.Exp(-dt * (0.35f + flat * 0.22f))); _cupAngle = Mathf.Repeat(_cupAngle + Mathf.Min(_cupRate * Mathf.Rad2Deg * dt, 97f), 360f); } _cups?.Turn(Vector3.up, -_cupAngle);
                if (_vane != null) { if (flat > 0.4f && !jam && dt > 0f) { float want = Mathf.Atan2(-wind.x, -wind.z) * Mathf.Rad2Deg, off = Mathf.DeltaAngle(_vaneAt, want), k = 0.55f * flat; _vaneTurn.Velocity += (off * k * k - _vaneTurn.Velocity * 0.5f * k) * dt; _vaneTurn.Velocity = Mathf.Clamp(_vaneTurn.Velocity, -900f, 900f); _vaneAt += _vaneTurn.Velocity * dt; } _vane.Turn(Vector3.up, _vaneAt); }
            }
        }

        /// <summary>Where the bob hangs now, for tests: radians to the right and forward.</summary>
        public Vector2 BobAngles => new Vector2(_bobX.Value, _bobZ.Value);
        public void Destroy() { foreach (Object o in _made) if (o != null) Object.Destroy(o); _made.Clear(); }
    }
}
