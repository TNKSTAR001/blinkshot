using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PrairieStatic.Game.Tests
{
    public sealed class MeshBuilderTests
    {
        static float Volume(Mesh m) { Vector3[] v = m.vertices; int[] t = m.triangles; float s = 0f; for (int i = 0; i < t.Length; i += 3) s += Vector3.Dot(v[t[i]], Vector3.Cross(v[t[i + 1]], v[t[i + 2]])) / 6f; return s; }

        static void AssertFacesAgreeWithNormals(Mesh m)
        {
            Vector3[] v = m.vertices, n = m.normals; int[] t = m.triangles;
            for (int i = 0; i < t.Length; i += 3) { Vector3 f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); if (f.sqrMagnitude < 1e-14f) continue; Assert.That(Vector3.Dot(f.normalized, (n[t[i]] + n[t[i + 1]] + n[t[i + 2]]).normalized), Is.GreaterThan(0.6f), "triangle " + i / 3); }
        }

        /// <summary>Every edge, matched by position, is used once in each direction.</summary>
        static void AssertWatertight(Mesh m)
        {
            Vector3[] v = m.vertices; int[] t = m.triangles; var edges = new Dictionary<(Vector3Int, Vector3Int), int>(); Vector3Int K(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1e4f), Mathf.RoundToInt(p.y * 1e4f), Mathf.RoundToInt(p.z * 1e4f));
            for (int i = 0; i < t.Length; i += 3) for (int k = 0; k < 3; k++) { var a = K(v[t[i + k]]); var b = K(v[t[i + (k + 1) % 3]]); if (a == b) continue; edges.TryGetValue((a, b), out int c); edges[(a, b)] = c + 1; }
            foreach (var e in edges) { edges.TryGetValue((e.Key.Item2, e.Key.Item1), out int back); Assert.That(back, Is.EqualTo(e.Value), "open edge " + e.Key); }
        }

        [Test] public void Box_is_closed_faces_out_and_has_the_right_volume()
        {
            var b = new MeshBuilder().Material("tin"); b.Box(new Vector3(3, 1, -2), new Vector3(1, 0.5f, 2)); Mesh m = b.ToMesh("box"); AssertFacesAgreeWithNormals(m); AssertWatertight(m); Assert.That(Volume(m), Is.EqualTo(8f).Within(1e-3f)); Assert.That(m.bounds.center, Is.EqualTo(new Vector3(3, 1, -2)));
        }

        [Test] public void Bevelled_and_rotated_box_is_closed_and_slightly_smaller()
        {
            var b = new MeshBuilder().Material("tin"); b.At(new Vector3(10, 0, 0), new Quaternion(0f, Mathf.Sin(0.3f), 0f, Mathf.Cos(0.3f))); b.Box(Vector3.zero, new Vector3(1, 1, 1), BoxFaces.All, 0.1f); Mesh m = b.ToMesh("box"); AssertFacesAgreeWithNormals(m); AssertWatertight(m); Assert.That(Volume(m), Is.InRange(7.5f, 7.99f));
        }

        [Test] public void Texture_reads_left_to_right_and_upright_on_every_side_face()
        {
            var b = new MeshBuilder().Material("sign"); b.Box(Vector3.zero, Vector3.one); Mesh m = b.ToMesh("box"); Vector3[] v = m.vertices, n = m.normals; Vector2[] uv = m.uv; Vector4[] t = m.tangents;
            for (int f = 0; f < v.Length; f += 4)
            {
                Vector3 look = -n[f], right = Vector3.Cross(Vector3.up, look); if (Mathf.Abs(n[f].y) > 0.5f) continue;
                Assert.That(Vector3.Dot(v[f + 3] - v[f], right), Is.GreaterThan(1.9f), "u runs to the viewer's right"); Assert.That(uv[f + 3].x, Is.GreaterThan(uv[f].x)); Assert.That(v[f + 1].y, Is.GreaterThan(v[f].y)); Assert.That(uv[f + 1].y, Is.GreaterThan(uv[f].y));
                var tangent = new Vector3(t[f].x, t[f].y, t[f].z); Assert.That(Vector3.Dot(tangent, right), Is.GreaterThan(0.99f)); Assert.That(Vector3.Dot(Vector3.Cross(n[f], tangent) * t[f].w, Vector3.up), Is.GreaterThan(0.99f));
            }
        }

        [Test] public void Cylinder_is_closed_in_any_direction()
        {
            foreach (Vector3 end in new[] { new Vector3(0, 6, 0), new Vector3(4, 0, 0), new Vector3(1, -3, 2) })
            {
                var b = new MeshBuilder().Material("pole"); b.Cylinder(Vector3.zero, end, 0.2f, 0.2f, 24); Mesh m = b.ToMesh("pole"); AssertFacesAgreeWithNormals(m); AssertWatertight(m); Assert.That(Volume(m), Is.EqualTo(Mathf.PI * 0.04f * end.magnitude).Within(0.02f * end.magnitude));
            }
        }

        [Test] public void Swept_road_faces_up_and_runs_in_metres()
        {
            var b = new MeshBuilder().Material("road"); b.Sweep(new[] { new Vector2(-3.7f, 0f), new Vector2(0f, 0.08f), new Vector2(3.7f, 0f) }, false, new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 50), new Vector3(30, 0, 90) }, Vector3.up);
            Mesh m = b.ToMesh("road"); AssertFacesAgreeWithNormals(m); foreach (Vector3 n in m.normals) Assert.That(n.y, Is.GreaterThan(0.9f)); float far = 0f; foreach (Vector2 uv in m.uv) far = Mathf.Max(far, uv.y); Assert.That(far, Is.EqualTo(100f).Within(0.01f));
        }

        [Test] public void Closed_sweep_puts_the_surface_outside()
        {
            var b = new MeshBuilder().Material("beam"); b.Sweep(new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) }, true, new[] { Vector3.zero, new Vector3(0, 0, 10) }, Vector3.up); Mesh m = b.ToMesh("beam"); Vector3[] v = m.vertices, n = m.normals;
            AssertFacesAgreeWithNormals(m); for (int i = 0; i < v.Length; i++) Assert.That(Vector3.Dot(new Vector3(v[i].x, v[i].y, 0f), n[i]), Is.GreaterThan(0.9f));
        }

        [Test] public void Materials_become_submeshes_in_order_and_empty_ones_disappear()
        {
            var b = new MeshBuilder(); b.Material("a").Box(Vector3.zero, Vector3.one); b.Material("unused"); b.Material("c").Box(Vector3.up * 3f, Vector3.one); b.Material("a").Box(Vector3.up * 6f, Vector3.one); Assert.That(b.Materials, Is.EqualTo(new[] { "a", "c" })); Mesh m = b.ToMesh("x"); Assert.That(m.subMeshCount, Is.EqualTo(2)); Assert.That(m.GetTriangles(0).Length, Is.EqualTo(72));
        }
    }
}
