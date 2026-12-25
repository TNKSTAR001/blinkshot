using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// What a turning wheel looks like: the wheel of the model looked at from outside, averaged round the axle and turned on a lathe. Holes become a grey ring, spokes a shimmer, tread blocks a dull band.
    /// Made once per wheel model from the model itself, in two strengths: smeared by a sixth of a radian for town speed, and round for the road.
    /// </summary>
    internal sealed class VehicleWheelBlur
    {
        const int Rings = 34, Sectors = 72, Grid = 176, Across = 7;
        static readonly Dictionary<Mesh, VehicleWheelBlur> Made = new Dictionary<Mesh, VehicleWheelBlur>();
        Mesh _half, _soft; readonly List<string> _names = new List<string>();

        struct Texel { public float Depth, Shade; public Vector3 Normal; public Vector2 Uv; public short Material; }

        public static VehicleWheelBlur Of(ModelInstance model, string node, float radius)
        {
            Renderer r = model.RendererOf(node) ?? model.RendererOf(node + "_LOD0"); MeshFilter f = r != null ? r.GetComponent<MeshFilter>() : null; Mesh mesh = f != null ? f.sharedMesh : null; if (mesh == null) return null;
            if (Made.TryGetValue(mesh, out VehicleWheelBlur b)) return b; int at = model.Asset.Find(node); if (at < 0 || model.Asset.Nodes[at].Mesh < 0) at = model.Asset.Find(node + "_LOD0"); if (!mesh.isReadable || at < 0) return Made[mesh] = null;
            b = new VehicleWheelBlur(); return Made[mesh] = b.Turn(mesh, model.Asset.Meshes[model.Asset.Nodes[at].Mesh].Materials, radius, node.EndsWith("l") ? -1f : 1f) ? b : null;
        }

        public GameObject Place(VehicleMaterials materials, Transform wheel, bool half, Material tyre)
        {
            var go = new GameObject(half ? "smeared" : "turned"); go.transform.SetParent(wheel, false); go.AddComponent<MeshFilter>().sharedMesh = half ? _half : _soft; var m = new Material[_names.Count]; for (int i = 0; i < m.Length; i++) m[i] = _names[i] == "veh_tyre" ? tyre : materials.Shared(_names[i]);
            go.AddComponent<MeshRenderer>().sharedMaterials = m; go.SetActive(false); return go;
        }

        bool Turn(Mesh mesh, string[] materials, float radius, float side)
        {
            Vector3[] pos = mesh.vertices, nrm = mesh.normals; Vector2[] uv = mesh.uv; Color32[] col = mesh.colors32; if (pos.Length == 0 || nrm.Length != pos.Length || uv.Length != pos.Length) return false;
            float edge = 0f, width = 0f; for (int i = 0; i < pos.Length; i++) { edge = Mathf.Max(edge, pos[i].y * pos[i].y + pos[i].z * pos[i].z); width = Mathf.Max(width, Mathf.Abs(pos[i].x)); } edge = Mathf.Sqrt(edge); if (edge < 0.05f) return false;
            var g = new Texel[Grid * Grid]; for (int i = 0; i < g.Length; i++) { g[i].Depth = -1e3f; g[i].Material = -1; } float cell = 2f * edge / Grid;
            for (int k = 0; k < mesh.subMeshCount && k < materials.Length; k++)
            {
                int[] t = mesh.GetTriangles(k);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = pos[t[i]], b = pos[t[i + 1]], c = pos[t[i + 2]], n = nrm[t[i]] + nrm[t[i + 1]] + nrm[t[i + 2]]; if (n.x * side < 0.02f) continue; n.Normalize(); float shade = col.Length > 0 ? (col[t[i]].r + col[t[i + 1]].r + col[t[i + 2]].r) / 765f : 1f;
                    float ay = (a.y + edge) / cell, az = (a.z + edge) / cell, by = (b.y + edge) / cell, bz = (b.z + edge) / cell, cy = (c.y + edge) / cell, cz = (c.z + edge) / cell, area = (by - ay) * (cz - az) - (cy - ay) * (bz - az); if (Mathf.Abs(area) < 1e-6f) continue;
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy)))), y1 = Mathf.Min(Grid - 1, Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy)))), z0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(az, Mathf.Min(bz, cz)))), z1 = Mathf.Min(Grid - 1, Mathf.CeilToInt(Mathf.Max(az, Mathf.Max(bz, cz))));
                    for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++)
                    {
                        float py = y + 0.5f, pz = z + 0.5f, u = ((by - py) * (cz - pz) - (cy - py) * (bz - pz)) / area, v = ((cy - py) * (az - pz) - (ay - py) * (cz - pz)) / area, w = 1f - u - v; if (u < -0.01f || v < -0.01f || w < -0.01f) continue;
                        float d = side * (a.x * u + b.x * v + c.x * w); ref Texel q = ref g[y * Grid + z]; if (d <= q.Depth) continue; q.Depth = d; q.Material = (short)k; q.Normal = n; q.Shade = shade; q.Uv = uv[t[i]] * u + uv[t[i + 1]] * v + uv[t[i + 2]] * w;
                    }
                }
            }
            return Lathe(g, cell, edge, width, side, pos, materials);
        }

        bool Lathe(Texel[] g, float cell, float edge, float width, float side, Vector3[] pos, string[] materials)
        {
            var depth = new float[Rings]; var axial = new float[Rings]; var radial = new float[Rings]; var mean = new float[Rings]; var stuff = new int[Rings]; var uvs = new Vector2[Rings]; var shade = new float[Rings, Sectors]; var count = new int[materials.Length]; float face = edge * 0.985f;
            for (int r = 0; r < Rings; r++)
            {
                float at = face * (r + 0.35f) / (Rings - 0.65f), top = -1e3f; System.Array.Clear(count, 0, count.Length); int seen = 0; for (int s = 0; s < Sectors; s++) { Texel q = Read(g, at, s, cell, edge); if (q.Material < 0) continue; count[q.Material]++; seen++; top = Mathf.Max(top, q.Depth); }
                if (seen == 0) { stuff[r] = r > 0 ? stuff[r - 1] : 0; depth[r] = r > 0 ? depth[r - 1] : 0f; mean[r] = 0.2f; axial[r] = 1f; continue; }
                // The material that shows most, but never the darkness behind a hole while there is metal in front of it.
                int best = 0; for (int k = 1; k < count.Length; k++) if (count[k] > count[best]) best = k; stuff[r] = best; int n = 0; float sum = 0f; bool picked = false;
                for (int s = 0; s < Sectors; s++)
                {
                    Texel q = Read(g, at, s, cell, edge); float front = q.Material < 0 ? 0f : Mathf.Clamp01(1f - (top - q.Depth - 0.012f) / 0.045f); shade[r, s] = Mathf.Lerp(0.10f, 1f, front) * q.Shade; sum += shade[r, s]; if (front < 0.5f) continue;
                    float an = s * 2f * Mathf.PI / Sectors; axial[r] += q.Normal.x * side; radial[r] += q.Normal.y * Mathf.Cos(an) + q.Normal.z * Mathf.Sin(an); depth[r] += q.Depth; n++; if (!picked && q.Material == best && front > 0.95f) { uvs[r] = q.Uv; picked = true; }
                }
                mean[r] = sum / Sectors; if (n > 0) { depth[r] /= n; axial[r] /= n; radial[r] /= n; } else { depth[r] = top; axial[r] = 1f; }
            }
            // Tread: average height of blocks and grooves in slices across the tyre.
            var height = new float[Across]; var hits = new int[Across]; foreach (Vector3 p in pos) { float r = Mathf.Sqrt(p.y * p.y + p.z * p.z); if (r < edge * 0.945f) continue; int i = Mathf.Clamp((int)((p.x * side / width * 0.5f + 0.5f) * Across), 0, Across - 1); height[i] += r; hits[i]++; }
            for (int i = 0; i < Across; i++) height[i] = hits[i] > 0 ? height[i] / hits[i] : edge * 0.95f; int tyre = System.Array.IndexOf(materials, "veh_tyre"); if (tyre < 0) tyre = stuff[Rings - 1];
            for (int r = 0; r < Rings; r++) if (!_names.Contains(materials[stuff[r]])) _names.Add(materials[stuff[r]]); if (!_names.Contains(materials[tyre])) _names.Add(materials[tyre]);

            for (int pass = 0; pass < 2; pass++)
            {
                bool half = pass == 0; int around = half ? Sectors : 40, rows = Rings + Across + 3; var p = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var u = new List<Vector2>(); var c = new List<Color32>(); var tris = new List<int>[_names.Count]; for (int i = 0; i < tris.Length; i++) tris[i] = new List<int>();
                for (int k = 0; k < rows; k++)
                    for (int s = 0; s <= around; s++)
                    {
                        float an = s * 2f * Mathf.PI / around, cs = Mathf.Cos(an), sn = Mathf.Sin(an), r, x, nx, nr, light; Vector2 uv;
                        if (k < Rings) { r = face * (k + 0.35f) / (Rings - 0.65f); if (k == 0) r = 0f; x = depth[k]; nx = axial[k]; nr = radial[k]; light = half ? Smear(shade, k, s % Sectors) : mean[k]; uv = uvs[k]; }
                        else if (k < Rings + Across) { int i = Across - 1 - (k - Rings); r = height[i]; x = width * ((i + 0.5f) / Across * 2f - 1f); nx = i == Across - 1 ? 0.5f : i == 0 ? -0.5f : 0f; nr = 1f; light = 0.72f; uv = uvs[Rings - 1]; }
                        else { int i = k - Rings - Across; r = edge * (i == 0 ? 0.93f : i == 1 ? 0.60f : 0.02f); x = -width * (i == 2 ? 0.35f : 0.96f); nx = -1f; nr = 0f; light = i == 0 ? 0.6f : 0.12f; uv = uvs[Rings - 1]; }
                        p.Add(new Vector3(x * side, r * cs, r * sn)); var normal = new Vector3(nx * side, nr * cs, nr * sn); n.Add(normal.sqrMagnitude > 1e-6f ? normal.normalized : new Vector3(side, 0f, 0f)); t.Add(new Vector4(0f, -sn, cs, 1f)); u.Add(uv); byte b = (byte)Mathf.Clamp(light * 255f, 0f, 255f); c.Add(new Color32(b, 40, 0, 255));
                    }
                int row = around + 1;
                for (int k = 0; k + 1 < rows; k++)
                {
                    List<int> to = tris[_names.IndexOf(materials[k < Rings - 1 ? stuff[k + 1] : tyre])];
                    for (int s = 0; s < around; s++) { int a = k * row + s, b = a + 1, d = a + row, e = d + 1; if (side > 0f) { Add(to, a, d, e); Add(to, a, e, b); } else { Add(to, a, e, d); Add(to, a, b, e); } }
                }
                var mesh = new Mesh { name = half ? "wheel smeared" : "wheel turned" }; mesh.SetVertices(p); mesh.SetNormals(n); mesh.SetTangents(t); mesh.SetUVs(0, u); mesh.SetColors(c); mesh.subMeshCount = tris.Length; for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i); mesh.RecalculateBounds(); if (half) _half = mesh; else _soft = mesh;
            }
            return true;
        }
        static void Add(List<int> l, int a, int b, int c) { l.Add(a); l.Add(b); l.Add(c); }
        static float Smear(float[,] v, int r, int s) { float sum = 0f; for (int k = -3; k <= 3; k++) sum += v[r, (s + k + Sectors) % Sectors]; return sum / 7f; }
        static Texel Read(Texel[] g, float r, int sector, float cell, float edge)
        {
            float a = sector * 2f * Mathf.PI / Sectors; int y = Mathf.Clamp((int)((r * Mathf.Cos(a) + edge) / cell), 0, Grid - 1), z = Mathf.Clamp((int)((r * Mathf.Sin(a) + edge) / cell), 0, Grid - 1); return g[y * Grid + z];
        }
    }
}
