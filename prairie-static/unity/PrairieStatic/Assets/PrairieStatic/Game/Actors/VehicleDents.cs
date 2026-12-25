using System.Collections.Generic;
using System.Diagnostics;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>One place where something hit a panel: a bowl with a stretched rim, a crease along the line of force and the paint scraped off along it. Everything in the axes of the mesh, metres.</summary>
    internal struct VehicleBlow
    {
        public Vector3 At, Into, Along, Across; public float Radius, Depth, Starts, Sharp; public int Row;

        /// <summary>How far a point of the sheet is pushed. force is 0..1, how much of this blow has happened yet.</summary>
        public Vector3 Push(Vector3 p, float force)
        {
            Vector3 v = p - At; float h = Vector3.Dot(v, Into); if (h < -0.22f || h > 0.22f) return Vector3.zero; Vector3 l = v - Into * h; float r2 = l.sqrMagnitude / (Radius * Radius); if (r2 > 4f) return Vector3.zero;
            float r = Mathf.Sqrt(r2), depth = Depth * force, d = 0f; if (r < 1f) { float w = 1f - r2; d = w * w; } else if (r < 1.7f) { float s = Mathf.Sin((r - 1f) * 4.488f); d = -0.14f * s * s; }
            float a = Vector3.Dot(l, Along) / (Radius * 1.9f), c = Mathf.Abs(Vector3.Dot(l, Across)) / Radius; if (a > -1f && a < 1f && c < 0.9f) { float w = 1f - a * a, e = Mathf.Max(0f, 1f - c / 0.42f); d += Sharp * w * w * (e * Mathf.Sqrt(e) - 0.22f * Mathf.Clamp01(1f - Mathf.Abs(c - 0.55f) * 4f)); }
            // Sheet steel folds rather than flows: small buckles where it has gone furthest in.
            if (depth > 0.02f && d > 0.05f) d += 0.30f * d * SimNoise.Perlin2(Vector3.Dot(l, Along) * 17f + Row * 7.1f, Vector3.Dot(l, Across) * 11f, 91u) * Mathf.Min(1f, depth * 14f);
            return Into * (depth * d);
        }
    }

    /// <summary>
    /// Bent sheet metal. A panel's dents follow from the vehicle, the part and its damage and from nothing else, so they are the same after a save, in the review and on every device. Damage is counted in steps;
    /// each step up adds blows and deepens the ones that are there. The work on a mesh is cut into slices of well under a millisecond and the finished mesh is swapped in at the end.
    /// </summary>
    internal sealed class VehicleDents
    {
        const int Steps = 14; const float Edge = 0.042f;
        sealed class Piece { public VehiclePart Part; public Transform Node; public MeshFilter Filter; public MeshRenderer Renderer; public Mesh Source, Bent; public MeshFilter Scars; public VehicleBlow[] Blows; public float Size; public int Shown, Seed; }

        readonly List<Piece> _pieces = new List<Piece>(); readonly VehicleRig _rig; readonly Stopwatch _clock = new Stopwatch(); Piece _job; int _jobStep, _at, _stage; float _jobDamage;
        readonly List<Vector3> _pos = new List<Vector3>(), _nrm = new List<Vector3>(), _outPos = new List<Vector3>(), _outNrm = new List<Vector3>(); readonly List<Vector4> _tan = new List<Vector4>(); readonly List<Vector2> _uv = new List<Vector2>(), _uv2 = new List<Vector2>(); readonly List<Color32> _col = new List<Color32>(); readonly List<List<int>> _tris = new List<List<int>>(); readonly Dictionary<long, int> _mid = new Dictionary<long, int>();
        static Material _scar; static Texture2D _scarMap;

        public VehicleDents(VehicleRig rig)
        {
            _rig = rig; ModelInstance m = rig.Model;
            for (int k = 0; k < (int)VehiclePart.Count; k++)
            {
                var part = (VehiclePart)k; if (!VehicleParts.Dents(part)) continue; if (rig.Parts[k] != null) Add(part, rig.Parts[k].Node); foreach (string extra in VehicleParts.SkinsOf(part)) { VehicleJoint j = rig.Joint(extra); if (j != null) Add(part, j.Node); }
            }
        }

        /// <summary>The part's own mesh and the pieces screwed to it, but not what counts as another part or turns by itself.</summary>
        void Add(VehiclePart part, Transform node)
        {
            MeshFilter f = node.GetComponent<MeshFilter>(); var r = node.GetComponent<MeshRenderer>(); int lod = node.name.LastIndexOf("_LOD"); if (f != null && r != null && f.sharedMesh != null && f.sharedMesh.isReadable && (lod < 0 || node.name[lod + 4] < '2')) _pieces.Add(new Piece { Part = part, Node = node, Filter = f, Renderer = r, Source = f.sharedMesh, Size = f.sharedMesh.bounds.size.magnitude, Seed = 2000 + _pieces.Count * 97 });
            for (int i = 0; i < node.childCount; i++) { Transform c = node.GetChild(i); if (c.name.StartsWith(node.name + "_LOD") || c.name.StartsWith("fitting")) Add(part, c); }
        }

        public bool Busy => _job != null || Next() != null;
        Piece Next() { for (int i = 0; i < _pieces.Count; i++) if (_pieces[i].Shown != Step(_pieces[i].Part)) return _pieces[i]; return null; }
        int Step(VehiclePart part) { float d = _rig.State.PartMissing[(int)part] ? 0f : _rig.State.PartDamage[(int)part]; return d < 0.03f ? 0 : 1 + Mathf.FloorToInt(Mathf.Clamp01(d) * (Steps - 1.001f)); }

        /// <summary>Works for at most this many milliseconds. Returns true when something is left to do.</summary>
        public bool Work(float milliseconds)
        {
            if (_job == null && Next() == null) return false; _clock.Restart(); double limit = milliseconds;
            do { if (_job == null) { _job = Next(); if (_job == null) return false; _jobStep = Step(_job.Part); _jobDamage = (_jobStep - 0.5f) / (Steps - 1f); _stage = 0; _at = 0; } Go(); } while (_clock.Elapsed.TotalMilliseconds < limit);
            return true;
        }

        void Go()
        {
            Piece p = _job; if (_jobStep == 0) { p.Filter.sharedMesh = p.Source; if (p.Scars != null) p.Scars.gameObject.SetActive(false); p.Shown = 0; _job = null; return; }
            switch (_stage)
            {
                case 0: Read(p.Source); if (p.Blows == null) p.Blows = Aim(p); _stage = 1; _at = 0; return;
                case 1: case 2: Refine(p); _stage++; if (_stage == 3) { _outPos.Clear(); _outNrm.Clear(); _at = 0; } return;
                case 3:
                {
                    int to = Mathf.Min(_pos.Count, _at + 420); for (; _at < to; _at++) Bend(p, _pos[_at], _nrm[_at]); if (_at < _pos.Count) return; _stage = 4; return;
                }
                default:
                {
                    if (p.Bent == null) p.Bent = new Mesh { name = p.Source.name + " (bent)" }; Mesh m = p.Bent; m.Clear(); if (_pos.Count > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; m.SetVertices(_outPos); m.SetNormals(_outNrm); if (_tan.Count == _pos.Count) m.SetTangents(_tan); if (_uv.Count == _pos.Count) m.SetUVs(0, _uv); if (_uv2.Count == _pos.Count) m.SetUVs(1, _uv2); if (_col.Count == _pos.Count) m.SetColors(_col);
                    m.subMeshCount = _tris.Count; for (int i = 0; i < _tris.Count; i++) m.SetTriangles(_tris[i], i); m.RecalculateBounds(); p.Filter.sharedMesh = m; Scrape(p); p.Shown = _jobStep; _job = null; return;
                }
            }
        }

        void Read(Mesh m)
        {
            m.GetVertices(_pos); m.GetNormals(_nrm); m.GetTangents(_tan); m.GetUVs(0, _uv); m.GetUVs(1, _uv2); m.GetColors(_col); while (_tris.Count > m.subMeshCount) _tris.RemoveAt(_tris.Count - 1); while (_tris.Count < m.subMeshCount) _tris.Add(new List<int>()); for (int i = 0; i < m.subMeshCount; i++) m.GetTriangles(_tris[i], i);
        }

        /// <summary>Chooses where the blows land: on the outer skin, spread out, most of them from one side, because a truck meets the world from somewhere.</summary>
        VehicleBlow[] Aim(Piece p)
        {
            int n = p.Size > 1.6f ? 8 : p.Size > 0.8f ? 6 : p.Size > 0.35f ? 4 : 2; var blows = new VehicleBlow[n]; Bounds b = p.Source.bounds; var ends = new List<float>(); var from = new List<int>(); var list = new List<int>(); float total = 0f; Vector3 middle = _rig.Node == null ? Vector3.zero : p.Node.InverseTransformPoint(_rig.Node.TransformPoint(new Vector3(0f, 0.85f, 0f)));
            for (int k = 0; k < _tris.Count; k++) for (int i = 0; i + 2 < _tris[k].Count; i += 3)
            {
                Vector3 a = _pos[_tris[k][i]], c = _pos[_tris[k][i + 1]], e = _pos[_tris[k][i + 2]], x = Vector3.Cross(c - a, e - a); float area = x.magnitude; if (area < 1e-7f) continue; Vector3 at = (a + c + e) / 3f, up = _nrm[_tris[k][i]]; Vector3 away = at - middle; if (Vector3.Dot(up, away) < 0.35f * away.magnitude) continue; total += area; ends.Add(total); from.Add(k); list.Add(i);
            }
            Vector3 force = new Vector3(_rig.Hash(p.Seed + 1) - 0.5f, -0.25f, _rig.Hash(p.Seed + 2) - 0.65f).normalized;
            for (int i = 0; i < n; i++)
            {
                VehicleBlow w = default; int seed = p.Seed + 10 + i * 13;
                for (int tries = 0; tries < 6; tries++)
                {
                    if (ends.Count == 0) { w.At = b.center; w.Into = Vector3.down; break; } float want = _rig.Hash(seed + tries * 7) * total; int t = ends.BinarySearch(want); if (t < 0) t = ~t; t = Mathf.Min(t, ends.Count - 1); List<int> l = _tris[from[t]]; int v0 = l[list[t]], v1 = l[list[t] + 1], v2 = l[list[t] + 2]; float u = _rig.Hash(seed + 40 + tries), v = _rig.Hash(seed + 50 + tries) * (1f - u);
                    w.At = _pos[v0] * (1f - u - v) + _pos[v1] * u + _pos[v2] * v; w.Into = -_nrm[v0].normalized; bool clear = true; for (int k = 0; k < i; k++) if ((blows[k].At - w.At).sqrMagnitude < 0.05f * p.Size * p.Size) clear = false; if (clear) break;
                }
                Vector3 along = force - w.Into * Vector3.Dot(force, w.Into); along += Vector3.Cross(w.Into, force) * (_rig.Hash(seed + 60) - 0.5f) * 0.8f; w.Along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.Cross(w.Into, Mathf.Abs(w.Into.y) < 0.9f ? Vector3.up : Vector3.right).normalized; w.Into = (w.Into + w.Along * 0.25f).normalized; w.Along = (w.Along - w.Into * Vector3.Dot(w.Along, w.Into)).normalized; w.Across = Vector3.Cross(w.Into, w.Along);
                float size = Mathf.Clamp(p.Size * 0.20f, 0.05f, 0.34f); w.Radius = size * Mathf.Lerp(0.42f, 1.15f, _rig.Hash(seed + 61)); w.Depth = w.Radius * Mathf.Lerp(0.16f, 0.42f, _rig.Hash(seed + 62)); w.Sharp = Mathf.Lerp(0.10f, 0.75f, _rig.Hash(seed + 63)); w.Starts = i * 0.80f / n; w.Row = (int)(_rig.Hash(seed + 64) * 3.99f); blows[i] = w;
            }
            return blows;
        }
        float Force(in VehicleBlow b) => Mathf.Clamp01((_jobDamage - b.Starts) / 0.42f + (_jobDamage > b.Starts ? 0.12f : 0f));

        Vector3 Bent(Piece p, Vector3 at)
        {
            Vector3 sum = at; for (int i = 0; i < p.Blows.Length; i++) { float f = Force(in p.Blows[i]); if (f > 0f) sum += p.Blows[i].Push(at, f); }
            // Past the middle of the scale the whole panel loses its shape as well.
            float far = _jobDamage - 0.45f; if (far > 0f && p.Size > 0.5f) { float s = 2.2f / p.Size; sum += new Vector3(SimNoise.Perlin2(at.z * s + 3f, at.y * s, 11u), SimNoise.Perlin2(at.x * s, at.z * s + 7f, 12u) - 0.35f, SimNoise.Perlin2(at.x * s + 5f, at.y * s, 13u)) * (far * 0.055f * Mathf.Min(1f, p.Size)); }
            return sum;
        }

        /// <summary>Moves one vertex and turns its normal with the sheet: the field is asked three times, so shared edges stay closed and no neighbours have to be known.</summary>
        void Bend(Piece p, Vector3 at, Vector3 n)
        {
            Vector3 q = Bent(p, at); if ((q - at).sqrMagnitude < 1e-10f && _jobDamage <= 0.45f && !Near(p, at)) { _outPos.Add(at); _outNrm.Add(n); return; }
            Vector3 a = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(n, a); const float e = 0.006f; Vector3 x = Vector3.Cross(Bent(p, at + a * e) - q, Bent(p, at + b * e) - q); _outPos.Add(q); _outNrm.Add(x.sqrMagnitude > 1e-14f ? x.normalized : n);
        }
        bool Near(Piece p, Vector3 at) { for (int i = 0; i < p.Blows.Length; i++) if (Force(in p.Blows[i]) > 0f && (at - p.Blows[i].At).sqrMagnitude < p.Blows[i].Radius * p.Blows[i].Radius * 4f) return true; return false; }

        /// <summary>Splits long edges under the blows in the middle, so that a flat door skin has something to bend.</summary>
        void Refine(Piece p)
        {
            _mid.Clear(); int before = _pos.Count; if (before > 60000) return;
            for (int k = 0; k < _tris.Count; k++)
            {
                List<int> t = _tris[k]; int n = t.Count;
                for (int i = 0; i + 2 < n; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2]; int ab = Middle(p, a, b), bc = Middle(p, b, c), ca = Middle(p, c, a); int cut = (ab >= 0 ? 1 : 0) + (bc >= 0 ? 1 : 0) + (ca >= 0 ? 1 : 0); if (cut == 0) continue;
                    if (cut == 3) { t[i + 1] = ab; t[i + 2] = ca; Tri(t, ab, b, bc); Tri(t, ca, bc, c); Tri(t, ab, bc, ca); continue; }
                    while (cut == 1 ? ab < 0 : ca >= 0) { int s = a; a = b; b = c; c = s; s = ab; ab = bc; bc = ca; ca = s; }      // turn the triangle until its cuts come first
                    if (cut == 1) { t[i] = a; t[i + 1] = ab; t[i + 2] = c; Tri(t, ab, b, c); } else { t[i] = ab; t[i + 1] = b; t[i + 2] = bc; Tri(t, a, ab, bc); Tri(t, a, bc, c); }
                }
            }
        }
        static void Tri(List<int> t, int a, int b, int c) { t.Add(a); t.Add(b); t.Add(c); }

        int Middle(Piece p, int a, int b)
        {
            Vector3 pa = _pos[a], pb = _pos[b]; if ((pa - pb).sqrMagnitude < Edge * Edge) return -1; long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a; if (_mid.TryGetValue(key, out int m)) return m; Vector3 at = (pa + pb) * 0.5f; float len = (pa - pb).magnitude; bool near = false;
            for (int i = 0; i < p.Blows.Length && !near; i++) { float r = p.Blows[i].Radius * 1.9f + len * 0.5f; near = p.Blows[i].Starts < _jobDamage && (at - p.Blows[i].At).sqrMagnitude < r * r; }
            m = -1; if (near) { m = _pos.Count; _pos.Add(at); _nrm.Add((_nrm[a] + _nrm[b]).normalized); if (_tan.Count == m) { Vector4 t = _tan[a] + _tan[b]; t.w = _tan[a].w; _tan.Add(t); } if (_uv.Count == m) _uv.Add((_uv[a] + _uv[b]) * 0.5f); if (_uv2.Count == m) _uv2.Add((_uv2[a] + _uv2[b]) * 0.5f); if (_col.Count == m) _col.Add(Color32.Lerp(_col[a], _col[b], 0.5f)); }
            _mid[key] = m; return m;
        }

        // ---------------------------------------------------------------- scraped paint

        static readonly List<Vector3> ScarPos = new List<Vector3>(), ScarNrm = new List<Vector3>(); static readonly List<Vector4> ScarTan = new List<Vector4>(); static readonly List<Vector2> ScarUv = new List<Vector2>(); static readonly List<Color32> ScarCol = new List<Color32>(); static readonly List<int> ScarTri = new List<int>();

        /// <summary>A second thin skin over each crease, with a picture of scratches down to primer and steel.</summary>
        void Scrape(Piece p)
        {
            ScarPos.Clear(); ScarNrm.Clear(); ScarTan.Clear(); ScarUv.Clear(); ScarCol.Clear(); ScarTri.Clear();
            for (int w = 0; w < p.Blows.Length; w++)
            {
                VehicleBlow b = p.Blows[w]; float force = Force(in b); if (force < 0.10f) continue; float la = b.Radius * 1.75f, lc = b.Radius * Mathf.Lerp(0.30f, 0.62f, force);
                for (int k = 0; k < _tris.Count; k++) for (int i = 0; i + 2 < _tris[k].Count; i += 3)
                {
                    int v0 = _tris[k][i], v1 = _tris[k][i + 1], v2 = _tris[k][i + 2]; Vector3 d = (_pos[v0] + _pos[v1] + _pos[v2]) / 3f - b.At; float h = Vector3.Dot(d, b.Into), a = Vector3.Dot(d, b.Along), c = Vector3.Dot(d, b.Across); if (h < -0.05f || h > 0.05f || Mathf.Abs(a) > la || Mathf.Abs(c) > lc || Vector3.Dot(_nrm[v0], b.Into) > -0.3f) continue;
                    for (int j = 0; j < 3; j++) { int v = _tris[k][i + j]; Vector3 e = _pos[v] - b.At; ScarTri.Add(ScarPos.Count); ScarPos.Add(_outPos[v] + _outNrm[v] * 0.0009f); ScarNrm.Add(_outNrm[v]); Vector3 t = b.Along; ScarTan.Add(new Vector4(t.x, t.y, t.z, 1f)); ScarUv.Add(new Vector2(Mathf.Clamp01(Vector3.Dot(e, b.Along) / la * 0.5f + 0.5f), (Mathf.Clamp(Vector3.Dot(e, b.Across) / lc, -0.96f, 0.96f) * 0.5f + 0.5f + b.Row) * 0.25f)); ScarCol.Add(_col.Count > v ? _col[v] : new Color32(255, 60, 0, 255)); }
                }
            }
            if (ScarTri.Count == 0) { if (p.Scars != null) p.Scars.gameObject.SetActive(false); return; }
            if (p.Scars == null) { var go = new GameObject("scratches"); go.transform.SetParent(p.Node, false); p.Scars = go.AddComponent<MeshFilter>(); p.Scars.sharedMesh = new Mesh { name = p.Source.name + " (scratches)" }; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = Scar(_rig); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            Mesh m = p.Scars.sharedMesh; m.Clear(); if (ScarPos.Count > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; m.SetVertices(ScarPos); m.SetNormals(ScarNrm); m.SetTangents(ScarTan); m.SetUVs(0, ScarUv); m.SetColors(ScarCol); m.SetTriangles(ScarTri, 0); m.RecalculateBounds(); p.Scars.gameObject.SetActive(true);
        }

        /// <summary>Four strips of scratches: long and thin, scuffed, gouged to the steel, rusted at the edges. Painted once from noise.</summary>
        static Material Scar(VehicleRig rig)
        {
            if (_scar != null) return _scar; const int w = 256, h = 256; var px = new Color32[w * h]; Color32 primer = new Color32(118, 112, 104, 255), steel = new Color32(150, 150, 152, 255), rust = new Color32(112, 58, 34, 255), dark = new Color32(46, 40, 38, 255);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int row = y / 64; float u = x / (float)w, v = (y % 64) / 64f, side = 1f - Mathf.Abs(v * 2f - 1f), end = Mathf.Min(1f, Mathf.Min(u, 1f - u) * 5f), body = Mathf.Sqrt(Mathf.Max(0f, side)) * end;
                float lines = SimNoise.Perlin2(u * (row == 1 ? 14f : 4.5f), v * (row == 0 ? 46f : row == 1 ? 26f : 34f) + row * 31f, 5u + (uint)row), fine = SimNoise.Perlin2(u * 11f, v * 90f + row * 11f, 41u), patch = SimNoise.Perlin2(u * 6f + row * 5f, v * 4f, 77u);
                float cover = body * 1.15f + lines * 0.95f + fine * 0.4f + patch * 0.35f - (row == 0 ? 0.92f : row == 1 ? 0.74f : 0.62f), deep = cover - 0.22f + fine * 0.25f; Color32 c = deep > 0.12f ? Color32.Lerp(steel, dark, Mathf.Clamp01(0.4f + fine)) : row == 3 ? Color32.Lerp(rust, primer, Mathf.Clamp01(0.5f + patch)) : primer; c.a = (byte)Mathf.Clamp(128f + cover * 420f, 0f, 255f); px[y * w + x] = c;
            }
            _scarMap = new Texture2D(w, h, TextureFormat.RGBA32, true, false) { name = "scratches", wrapMode = TextureWrapMode.Clamp }; _scarMap.SetPixels32(px); _scarMap.Apply(true, false);
            Shader s = Shader.Find("PrairieStatic/LitCutout"); _scar = s != null ? new Material(s) { name = "scratches" } : new Material(rig.Materials.Shared("veh_steel")); _scar.SetTexture("_BaseMap", _scarMap); _scar.SetColor("_BaseColor", Color.white); _scar.SetFloat("_Cutoff", 0.5f); _scar.SetFloat("_Metallic", 0.25f); _scar.SetFloat("_Smoothness", 0.42f); _scar.SetFloat("_Porosity", 0.1f); return _scar;
        }

        public void Destroy() { foreach (Piece p in _pieces) { if (p.Bent != null) Object.Destroy(p.Bent); if (p.Scars != null) Object.Destroy(p.Scars.sharedMesh); } _pieces.Clear(); }
    }
}
