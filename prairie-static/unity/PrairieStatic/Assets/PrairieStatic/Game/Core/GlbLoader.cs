using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>
    /// Reads glTF 2.0 binary files: nodes, triangle meshes, vertex colours, skins and material names. Images, cameras, animations and extensions
    /// that change geometry are not supported and are refused rather than half-read. glTF is right-handed with +X to the left of a model facing
    /// +Z, so X is mirrored on the way in, which also turns triangle winding round.
    /// </summary>
    public static class GlbLoader
    {
        const uint Magic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942;

        public static ModelAsset Load(string name, byte[] file)
        {
            if (file == null || file.Length < 20 || U32(file, 0) != Magic || U32(file, 4) != 2) throw new FormatException("not a glTF 2 binary file");
            SaveNode root = null; int binStart = -1, binLength = 0, at = 12;
            while (at + 8 <= file.Length)
            {
                int length = (int)U32(file, at); uint kind = U32(file, at + 4); at += 8; if (length < 0 || at + length > file.Length) throw new FormatException("truncated");
                if (kind == JsonChunk) root = SaveNode.Parse(Encoding.UTF8.GetString(file, at, length).TrimEnd('\0', ' ', '\n')); else if (kind == BinChunk && binStart < 0) { binStart = at; binLength = length; }
                at += (length + 3) & ~3;
            }
            if (root == null) throw new FormatException("no JSON chunk");
            if (root["extensionsRequired"].Count > 0) throw new FormatException("needs extension " + root["extensionsRequired"][0].AsString + "; export without compression");
            var r = new Reader(root, file, binStart, binLength);
            var a = new ModelAsset { Name = name, Nodes = Nodes(root), Meshes = Meshes(name, root, r), Skins = Skins(root, r) };
            SaveNode scene = root["scenes"].Count > 0 ? root["scenes"][root.GetInt("scene")] : null;
            a.Roots = scene != null ? Ints(scene["nodes"]) : Array.Empty<int>();
            foreach (ModelNode n in a.Nodes) { int lod = ModelAsset.LodOf(n.Name); if (lod > a.LastLod) a.LastLod = lod; }
            for (int i = 0; i < a.Skins.Length; i++) foreach (ModelNode n in a.Nodes) if (n.Skin == i && n.Mesh >= 0) a.Meshes[n.Mesh].Mesh.bindposes = a.Skins[i].BindPoses;
            return a;
        }

        static ModelNode[] Nodes(SaveNode root)
        {
            SaveNode list = root["nodes"]; var nodes = new ModelNode[list.Count];
            for (int i = 0; i < nodes.Length; i++)
            {
                SaveNode n = list[i]; var d = new ModelNode { Name = n.GetString("name", "node" + i), Mesh = n.GetInt("mesh", -1), Skin = n.GetInt("skin", -1), Children = Ints(n["children"]) }; nodes[i] = d;
                if (n["matrix"].Count == 16) throw new FormatException("node " + d.Name + " uses a matrix; export translation, rotation and scale");
                SaveNode t = n["translation"], q = n["rotation"], s = n["scale"];
                if (t.Count == 3) d.Position = new Vector3(-t[0].AsFloat, t[1].AsFloat, t[2].AsFloat);
                if (q.Count == 4) d.Rotation = new Quaternion(q[0].AsFloat, -q[1].AsFloat, -q[2].AsFloat, q[3].AsFloat);
                if (s.Count == 3) d.Scale = new Vector3(s[0].AsFloat, s[1].AsFloat, s[2].AsFloat);
            }
            for (int i = 0; i < nodes.Length; i++) foreach (int c in nodes[i].Children) nodes[c].Parent = i;
            return nodes;
        }

        static ModelSkin[] Skins(SaveNode root, Reader r)
        {
            SaveNode list = root["skins"]; var skins = new ModelSkin[list.Count];
            for (int i = 0; i < skins.Length; i++)
            {
                SaveNode s = list[i]; int[] joints = Ints(s["joints"]); var bind = new Matrix4x4[joints.Length]; int accessor = s.GetInt("inverseBindMatrices", -1); float[] m = accessor >= 0 ? r.Floats(accessor, 16) : null;
                for (int k = 0; k < bind.Length; k++)
                {
                    if (m == null) { bind[k] = Matrix4x4.identity; continue; }
                    // Column-major in the file; mirror X on both sides (negate the first row and the first column, the corner cancels).
                    var b = new Matrix4x4(); for (int c = 0; c < 4; c++) for (int row = 0; row < 4; row++) b[row, c] = m[k * 16 + c * 4 + row] * ((row == 0) != (c == 0) ? -1f : 1f); bind[k] = b;
                }
                skins[i] = new ModelSkin { Joints = joints, BindPoses = bind, Root = s.GetInt("skeleton", -1) };
            }
            return skins;
        }

        static ModelMesh[] Meshes(string model, SaveNode root, Reader r)
        {
            SaveNode list = root["meshes"], materials = root["materials"]; var meshes = new ModelMesh[list.Count];
            for (int i = 0; i < meshes.Length; i++)
            {
                SaveNode m = list[i], prims = m["primitives"]; string name = m.GetString("name", model + "_" + i);
                var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tan = new List<Vector4>(); var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var col = new List<Color32>(); var bw = new List<BoneWeight>();
                var tris = new int[prims.Count][]; var names = new string[prims.Count]; bool allTangents = true, anyUv1 = false, anyColor = false, anySkin = false, needNormals = false;
                for (int p = 0; p < prims.Count; p++)
                {
                    SaveNode prim = prims[p], attr = prim["attributes"]; if (prim.GetInt("mode", 4) != 4) throw new FormatException(name + " has a primitive that is not a triangle list");
                    int mat = prim.GetInt("material", -1); names[p] = mat >= 0 ? materials[mat].GetString("name", "material" + mat) : "default";
                    int first = pos.Count, posAccessor = attr.GetInt("POSITION", -1); if (posAccessor < 0) throw new FormatException(name + " has no positions");
                    float[] f = r.Floats(posAccessor, 3); int count = f.Length / 3; for (int v = 0; v < count; v++) pos.Add(new Vector3(-f[v * 3], f[v * 3 + 1], f[v * 3 + 2]));
                    f = r.Optional(attr, "NORMAL", 3, count); needNormals |= f == null; for (int v = 0; v < count; v++) nrm.Add(f == null ? Vector3.up : new Vector3(-f[v * 3], f[v * 3 + 1], f[v * 3 + 2]));
                    // cross(normal, tangent) changes sign under the mirror, so w does too; the bitangent then still points up the image.
                    f = r.Optional(attr, "TANGENT", 4, count); allTangents &= f != null; for (int v = 0; v < count; v++) tan.Add(f == null ? new Vector4(1f, 0f, 0f, -1f) : new Vector4(-f[v * 4], f[v * 4 + 1], f[v * 4 + 2], -f[v * 4 + 3]));
                    f = r.Optional(attr, "TEXCOORD_0", 2, count); for (int v = 0; v < count; v++) uv0.Add(f == null ? Vector2.zero : new Vector2(f[v * 2], 1f - f[v * 2 + 1]));
                    f = r.Optional(attr, "TEXCOORD_1", 2, count); anyUv1 |= f != null; for (int v = 0; v < count; v++) uv1.Add(f == null ? Vector2.zero : new Vector2(f[v * 2], 1f - f[v * 2 + 1]));
                    int colAccessor = attr.GetInt("COLOR_0", -1), channels = colAccessor >= 0 ? r.Channels(colAccessor) : 0; f = colAccessor >= 0 ? r.Floats(colAccessor, channels) : null; anyColor |= f != null;
                    for (int v = 0; v < count; v++) col.Add(f == null ? new Color32(255, 255, 255, 255) : new Color32(B(f[v * channels]), B(f[v * channels + 1]), B(f[v * channels + 2]), channels == 4 ? B(f[v * channels + 3]) : (byte)255));
                    float[] w = r.Optional(attr, "WEIGHTS_0", 4, count), j = r.Optional(attr, "JOINTS_0", 4, count); anySkin |= w != null && j != null;
                    for (int v = 0; v < count; v++) bw.Add(w == null || j == null ? new BoneWeight { weight0 = 1f } : Weight(w, j, v * 4));
                    int idx = prim.GetInt("indices", -1); int[] t = idx >= 0 ? r.Indices(idx) : Sequence(count);
                    for (int k = 0; k < t.Length; k++) { if ((uint)t[k] >= (uint)count) throw new FormatException(name + " has an index out of range"); t[k] += first; }
                    for (int k = 0; k + 2 < t.Length; k += 3) { int s = t[k + 1]; t[k + 1] = t[k + 2]; t[k + 2] = s; }
                    tris[p] = t;
                }
                var mesh = new Mesh { name = name }; if (pos.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(pos); mesh.SetUVs(0, uv0); if (anyUv1) mesh.SetUVs(1, uv1); if (anyColor) mesh.SetColors(col); if (anySkin) mesh.boneWeights = bw.ToArray();
                if (needNormals) nrm = Shading.Normals(pos, tris); mesh.SetNormals(nrm); mesh.SetTangents(allTangents && !needNormals ? tan : Shading.Tangents(pos, nrm, uv0, tris));
                mesh.subMeshCount = tris.Length; for (int p = 0; p < tris.Length; p++) mesh.SetTriangles(tris[p], p); mesh.RecalculateBounds();
                meshes[i] = new ModelMesh { Name = name, Mesh = mesh, Materials = names };
            }
            return meshes;
        }

        static BoneWeight Weight(float[] w, float[] j, int i)
        {
            float sum = w[i] + w[i + 1] + w[i + 2] + w[i + 3]; float k = sum > 1e-6f ? 1f / sum : 0f; if (k == 0f) return new BoneWeight { boneIndex0 = (int)j[i], weight0 = 1f };
            return new BoneWeight { boneIndex0 = (int)j[i], boneIndex1 = (int)j[i + 1], boneIndex2 = (int)j[i + 2], boneIndex3 = (int)j[i + 3], weight0 = w[i] * k, weight1 = w[i + 1] * k, weight2 = w[i + 2] * k, weight3 = w[i + 3] * k };
        }
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
        static int[] Sequence(int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = i; return a; }
        static int[] Ints(SaveNode n) { var a = new int[n.Count]; for (int i = 0; i < a.Length; i++) a[i] = n[i].AsInt; return a; }
        static uint U32(byte[] b, int i) => (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24);

        /// <summary>Typed access to the binary chunk with every range checked: a damaged file gives an error, not garbage geometry.</summary>
        sealed class Reader
        {
            readonly SaveNode _accessors, _views; readonly byte[] _file; readonly int _start, _length;
            public Reader(SaveNode root, byte[] file, int start, int length) { _accessors = root["accessors"]; _views = root["bufferViews"]; _file = file; _start = start; _length = length; }
            public int Channels(int accessor) => Components(_accessors[accessor].GetString("type"));
            public float[] Optional(SaveNode attributes, string key, int channels, int count)
            {
                int a = attributes.GetInt(key, -1); if (a < 0) return null; float[] f = Floats(a, channels); if (f.Length != count * channels) throw new FormatException(key + " has a different vertex count"); return f;
            }
            public float[] Floats(int accessor, int channels)
            {
                Locate(accessor, channels, out int at, out int stride, out int count, out int type, out bool normalized); var f = new float[count * channels]; ReadOnlySpan<byte> d = _file; int size = Size(type);
                for (int i = 0; i < count; i++)
                    for (int c = 0; c < channels; c++)
                    {
                        ReadOnlySpan<byte> e = d.Slice(at + i * stride + c * size, size); float v;
                        switch (type)
                        {
                            case 5126: v = MemoryMarshal.Read<float>(e); if (float.IsNaN(v) || float.IsInfinity(v)) throw new FormatException("accessor " + accessor + " holds a value that is not a number"); break;
                            case 5121: v = normalized ? e[0] / 255f : e[0]; break;
                            case 5123: { ushort u = MemoryMarshal.Read<ushort>(e); v = normalized ? u / 65535f : u; break; }
                            case 5120: v = normalized ? Mathf.Max(-1f, (sbyte)e[0] / 127f) : (sbyte)e[0]; break;
                            case 5122: { short s = MemoryMarshal.Read<short>(e); v = normalized ? Mathf.Max(-1f, s / 32767f) : s; break; }
                            default: v = MemoryMarshal.Read<uint>(e); break;
                        }
                        f[i * channels + c] = v;
                    }
                return f;
            }
            public int[] Indices(int accessor)
            {
                Locate(accessor, 1, out int at, out int stride, out int count, out int type, out _); var t = new int[count]; ReadOnlySpan<byte> d = _file;
                for (int i = 0; i < count; i++) { ReadOnlySpan<byte> e = d.Slice(at + i * stride, Size(type)); t[i] = type == 5125 ? (int)MemoryMarshal.Read<uint>(e) : type == 5123 ? MemoryMarshal.Read<ushort>(e) : e[0]; }
                return t;
            }
            void Locate(int accessor, int channels, out int at, out int stride, out int count, out int type, out bool normalized)
            {
                if ((uint)accessor >= (uint)_accessors.Count) throw new FormatException("missing accessor " + accessor);
                SaveNode a = _accessors[accessor]; if (a.Has("sparse")) throw new FormatException("sparse accessors are not supported"); if (Components(a.GetString("type")) != channels) throw new FormatException("accessor " + accessor + " is " + a.GetString("type"));
                count = a.GetInt("count"); type = a.GetInt("componentType"); normalized = a.GetBool("normalized"); int view = a.GetInt("bufferView", -1); if ((uint)view >= (uint)_views.Count) throw new FormatException("accessor " + accessor + " has no data");
                SaveNode v = _views[view]; if (v.GetInt("buffer") != 0) throw new FormatException("external buffers are not supported"); int packed = Size(type) * channels; stride = v.GetInt("byteStride", packed); if (stride == 0) stride = packed;
                int offset = v.GetInt("byteOffset") + a.GetInt("byteOffset"); long end = (long)offset + (count > 0 ? (long)(count - 1) * stride + packed : 0); if (_start < 0 || count < 0 || offset < 0 || end > _length) throw new FormatException("accessor " + accessor + " runs past the end of the data");
                at = _start + offset;
            }
            static int Size(int type) => type == 5120 || type == 5121 ? 1 : type == 5122 || type == 5123 ? 2 : type == 5125 || type == 5126 ? 4 : throw new FormatException("unknown component type " + type);
            static int Components(string type) => type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : type == "MAT4" ? 16 : throw new FormatException("unsupported accessor type " + type);
        }
    }

    /// <summary>Normals and tangents for meshes that come without them.</summary>
    public static class Shading
    {
        /// <summary>Area-weighted vertex normals. Vertices are not merged, so hard edges stay where vertices are split.</summary>
        public static List<Vector3> Normals(List<Vector3> pos, int[][] tris)
        {
            var n = new Vector3[pos.Count];
            foreach (int[] t in tris) for (int k = 0; k + 2 < t.Length; k += 3) { Vector3 f = Vector3.Cross(pos[t[k + 1]] - pos[t[k]], pos[t[k + 2]] - pos[t[k]]); n[t[k]] += f; n[t[k + 1]] += f; n[t[k + 2]] += f; }
            for (int i = 0; i < n.Length; i++) { float l = n[i].magnitude; n[i] = l > 1e-12f ? n[i] / l : Vector3.up; }
            return new List<Vector3>(n);
        }

        /// <summary>Tangents along +U, w chosen so that cross(normal, tangent) * w points along +V.</summary>
        public static List<Vector4> Tangents(List<Vector3> pos, List<Vector3> nrm, List<Vector2> uv, int[][] tris)
        {
            var u = new Vector3[pos.Count]; var v = new Vector3[pos.Count];
            foreach (int[] t in tris)
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    int a = t[k], b = t[k + 1], c = t[k + 2]; Vector3 e1 = pos[b] - pos[a], e2 = pos[c] - pos[a]; Vector2 d1 = uv[b] - uv[a], d2 = uv[c] - uv[a]; float det = d1.x * d2.y - d2.x * d1.y; if (Mathf.Abs(det) < 1e-14f) continue;
                    float r = 1f / det; Vector3 su = (e1 * d2.y - e2 * d1.y) * r, sv = (e2 * d1.x - e1 * d2.x) * r; u[a] += su; u[b] += su; u[c] += su; v[a] += sv; v[b] += sv; v[c] += sv;
                }
            var o = new List<Vector4>(pos.Count);
            for (int i = 0; i < pos.Count; i++)
            {
                Vector3 n = nrm[i], t = u[i] - n * Vector3.Dot(n, u[i]); float l = t.magnitude; if (l < 1e-12f) { t = Vector3.Cross(Mathf.Abs(n.y) < 0.99f ? Vector3.up : Vector3.right, n); l = t.magnitude; }
                t /= l; o.Add(new Vector4(t.x, t.y, t.z, Vector3.Dot(Vector3.Cross(n, t), v[i]) < 0f ? -1f : 1f));
            }
            return o;
        }
    }
}
