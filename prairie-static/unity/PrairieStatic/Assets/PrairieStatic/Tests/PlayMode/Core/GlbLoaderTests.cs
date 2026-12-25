using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace PrairieStatic.Game.Tests
{
    /// <summary>Hand-made files with known answers, so a mirrored axis or an inside-out triangle cannot slip through.</summary>
    public sealed class GlbLoaderTests
    {
        /// <summary>Minimal writer: positions, optional streams, one primitive.</summary>
        sealed class Glb
        {
            public readonly List<byte> Bin = new List<byte>(); public readonly List<string> Views = new List<string>(), Accessors = new List<string>(); public string Nodes, Meshes, Skins = "", Extra = "", Materials = "\"materials\":[{\"name\":\"paint_red\"}],";
            public int Add(string type, int component, int count, byte[] data, string extra = "")
            {
                while (Bin.Count % 4 != 0) Bin.Add(0); Views.Add("{\"buffer\":0,\"byteOffset\":" + Bin.Count + ",\"byteLength\":" + data.Length + "}"); Bin.AddRange(data);
                Accessors.Add("{\"bufferView\":" + (Views.Count - 1) + ",\"componentType\":" + component + ",\"count\":" + count + ",\"type\":\"" + type + "\"" + extra + "}"); return Accessors.Count - 1;
            }
            public static byte[] F(params float[] v) { var b = new byte[v.Length * 4]; Buffer.BlockCopy(v, 0, b, 0, b.Length); return b; }
            public static byte[] U(params ushort[] v) { var b = new byte[v.Length * 2]; Buffer.BlockCopy(v, 0, b, 0, b.Length); return b; }
            public byte[] ToBytes()
            {
                string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[" + Nodes + "],\"meshes\":[" + Meshes + "]," + Materials + Skins + Extra + "\"buffers\":[{\"byteLength\":" + Bin.Count + "}],\"bufferViews\":[" + string.Join(",", Views) + "],\"accessors\":[" + string.Join(",", Accessors) + "]}";
                while (Encoding.UTF8.GetByteCount(json) % 4 != 0) json += " "; while (Bin.Count % 4 != 0) Bin.Add(0); byte[] j = Encoding.UTF8.GetBytes(json); var o = new List<byte>();
                void W(uint v) { o.Add((byte)v); o.Add((byte)(v >> 8)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 24)); }
                W(0x46546C67); W(2); W((uint)(12 + 8 + j.Length + 8 + Bin.Count)); W((uint)j.Length); W(0x4E4F534A); o.AddRange(j); W((uint)Bin.Count); W(0x004E4942); o.AddRange(Bin); return o.ToArray();
            }
        }

        // A triangle facing +Z in the file. Seen from in front (from +Z looking back) glTF winding is counter-clockwise.
        static Glb Triangle(string nodes = "{\"name\":\"tri\",\"mesh\":0}")
        {
            var g = new Glb { Nodes = nodes };
            int p = g.Add("VEC3", 5126, 3, Glb.F(1, 0, 2, 3, 0, 2, 1, 5, 2)), n = g.Add("VEC3", 5126, 3, Glb.F(0, 0, 1, 0, 0, 1, 0, 0, 1)), t = g.Add("VEC4", 5126, 3, Glb.F(1, 0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 1)), u = g.Add("VEC2", 5126, 3, Glb.F(0, 1, 1, 1, 0, 0)), i = g.Add("SCALAR", 5123, 3, Glb.U(0, 1, 2));
            g.Meshes = "{\"name\":\"m\",\"primitives\":[{\"attributes\":{\"POSITION\":" + p + ",\"NORMAL\":" + n + ",\"TANGENT\":" + t + ",\"TEXCOORD_0\":" + u + "},\"indices\":" + i + ",\"material\":0}]}"; return g;
        }

        [Test] public void Positions_are_mirrored_in_x_and_triangles_still_face_outward()
        {
            ModelAsset a = GlbLoader.Load("t", Triangle().ToBytes()); Mesh m = a.Meshes[0].Mesh; Vector3[] v = m.vertices; int[] t = m.triangles;
            Assert.That(v[0], Is.EqualTo(new Vector3(-1, 0, 2))); Assert.That(v[1], Is.EqualTo(new Vector3(-3, 0, 2)));
            Vector3 face = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]).normalized; Assert.That(Vector3.Dot(face, Vector3.forward), Is.EqualTo(1f).Within(1e-5f), "clockwise order must still give a face pointing where the normal points");
            Assert.That(m.normals[0], Is.EqualTo(new Vector3(0, 0, 1))); Assert.That(a.Meshes[0].Materials, Is.EqualTo(new[] { "paint_red" }));
        }

        [Test] public void Texture_v_is_flipped_and_the_bitangent_points_up_the_image()
        {
            Mesh m = GlbLoader.Load("t", Triangle().ToBytes()).Meshes[0].Mesh; Vector2[] uv = m.uv; Assert.That(uv[0], Is.EqualTo(new Vector2(0, 0))); Assert.That(uv[2], Is.EqualTo(new Vector2(0, 1)));
            Vector4 t = m.tangents[0]; Vector3 n = m.normals[0], tangent = new Vector3(t.x, t.y, t.z), bitangent = Vector3.Cross(n, tangent) * t.w;
            Vector3[] v = m.vertices; Vector3 alongU = (v[1] - v[0]).normalized, alongV = (v[2] - v[0]).normalized;   // vertex 1 has u = 1, vertex 2 has v = 1
            Assert.That(Vector3.Dot(tangent, alongU), Is.GreaterThan(0.99f)); Assert.That(Vector3.Dot(bitangent, alongV), Is.GreaterThan(0.99f));
        }

        [Test] public void Computed_tangents_agree_with_supplied_ones()
        {
            Glb g = Triangle(); Mesh given = GlbLoader.Load("a", g.ToBytes()).Meshes[0].Mesh; g.Meshes = System.Text.RegularExpressions.Regex.Replace(g.Meshes, "\"TANGENT\":\\d+,", ""); Mesh computed = GlbLoader.Load("b", g.ToBytes()).Meshes[0].Mesh;
            for (int i = 0; i < 3; i++) Assert.That((given.tangents[i] - computed.tangents[i]).magnitude, Is.LessThan(1e-4f));
        }

        [Test] public void Node_rotation_moves_points_the_same_way_as_in_the_file()
        {
            // 90 degrees about +Y in the file turns +Z into +X. File +X is engine -X.
            float s = Mathf.Sqrt(0.5f); ModelAsset a = GlbLoader.Load("t", Triangle("{\"name\":\"arm\",\"children\":[1],\"rotation\":[0," + s.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0," + s.ToString(System.Globalization.CultureInfo.InvariantCulture) + "],\"translation\":[4,5,6]},{\"name\":\"tri\",\"mesh\":0}").ToBytes());
            Assert.That(a.Nodes[1].Parent, Is.EqualTo(0)); Assert.That(a.Nodes[0].Position, Is.EqualTo(new Vector3(-4, 5, 6))); Vector3 z = a.Nodes[0].Rotation * Vector3.forward; Assert.That((z - Vector3.left).magnitude, Is.LessThan(1e-5f));
        }

        [Test] public void Skin_bind_pose_cancels_the_joint_at_rest()
        {
            float s = Mathf.Sqrt(0.5f); string q = s.ToString(System.Globalization.CultureInfo.InvariantCulture); Glb g = Triangle("{\"name\":\"tri\",\"mesh\":0,\"skin\":0},{\"name\":\"bone\",\"rotation\":[0,0," + q + "," + q + "],\"translation\":[1,2,3]}");
            int joints = g.Add("VEC4", 5121, 3, new byte[12]), weights = g.Add("VEC4", 5126, 3, Glb.F(2, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0)); g.Meshes = g.Meshes.Replace("\"TEXCOORD_0\"", "\"JOINTS_0\":" + joints + ",\"WEIGHTS_0\":" + weights + ",\"TEXCOORD_0\"");
            // Inverse of T(1,2,3) * Rz(90): rows [0 1 0 -2; -1 0 0 1; 0 0 1 -3; 0 0 0 1], stored by column.
            int bind = g.Add("MAT4", 5126, 1, Glb.F(0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, -2, 1, -3, 1)); g.Skins = "\"skins\":[{\"joints\":[1],\"inverseBindMatrices\":" + bind + "}],";
            ModelAsset a = GlbLoader.Load("t", g.ToBytes()); ModelNode bone = a.Nodes[1]; Matrix4x4 rest = Matrix4x4.TRS(bone.Position, bone.Rotation, bone.Scale) * a.Skins[0].BindPoses[0];
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) Assert.That(rest[r, c], Is.EqualTo(r == c ? 1f : 0f).Within(1e-5f)); Assert.That(a.Meshes[0].Mesh.boneWeights[0].weight0, Is.EqualTo(1f).Within(1e-5f), "weights are normalised");
        }

        [Test] public void Damaged_files_are_refused_with_a_reason()
        {
            byte[] good = Triangle().ToBytes(); Assert.Throws<FormatException>(() => GlbLoader.Load("t", null)); Assert.Throws<FormatException>(() => GlbLoader.Load("t", new byte[40]));
            for (int cut = 12; cut < good.Length; cut += 7) { var part = new byte[cut]; Array.Copy(good, part, cut); Assert.Throws<FormatException>(() => GlbLoader.Load("t", part), "cut at " + cut); }
            Glb g = Triangle(); g.Accessors[0] = g.Accessors[0].Replace("\"count\":3", "\"count\":3000"); Assert.Throws<FormatException>(() => GlbLoader.Load("t", g.ToBytes()));
            g = Triangle(); g.Extra = "\"extensionsRequired\":[\"KHR_draco_mesh_compression\"],"; Assert.Throws<FormatException>(() => GlbLoader.Load("t", g.ToBytes()));
        }

        [Test] public void Detail_suffixes_are_understood()
        {
            Assert.That(ModelAsset.LodOf("body_LOD2"), Is.EqualTo(2)); Assert.That(ModelAsset.LodBase("body_LOD2"), Is.EqualTo("body")); Assert.That(ModelAsset.LodOf("door_fl"), Is.EqualTo(-1)); Assert.That(ModelAsset.LodOf("x_LOD"), Is.EqualTo(-1));
        }
    }
}
