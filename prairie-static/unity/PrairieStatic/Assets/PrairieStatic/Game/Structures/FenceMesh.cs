using PrairieStatic.Sim;
using UnityEngine;
using M = PrairieStatic.Game.Structures.PropMaterials;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Turns a stretch of fence into two meshes: posts and rails as solid things for close by, strands and everything far off as lines.</summary>
    internal static class FenceMesh
    {
        static readonly Vector3[] _strand = new Vector3[256]; static readonly float[] Wires = { 0.33f, 0.50f, 0.67f, 0.83f, 0.985f };
        static float R(uint a, uint b) => SimRandom.Value01(a, b);
        static Color32 Shade(float ao, float dirt, float wet = 0.4f) => new Color32((byte)(ao * 255f), (byte)(dirt * 255f), (byte)(wet * 255f), 255);

        public static void Build(FenceRun run, int from, int to, float down, MeshBuilder solid, WireSheet lines)
        {
            solid.Clear(); lines.Clear(); FencePost last = default;
            for (int i = from; i <= to; i++)
            {
                FencePost p = run.Post(i, down); if (i < to || i == run.Posts) Post(solid, lines, p, run.Kind == FenceKind.Barbed);
                if (i > from) { if (run.Kind == FenceKind.Pipe) Rails(run, solid, lines, last, p); else if (run.Kind == FenceKind.ChainLink) Fabric(run, solid, lines, last, p, i); } last = p;
            }
            if (run.Kind != FenceKind.Barbed) return; for (int s = 0; s < Wires.Length; s++) Strand(run, from, to, down, s, lines);
            if (from == 0) Brace(run, 0, 1, down, solid, lines); if (to == run.Posts && run.Posts > 2) Brace(run, run.Posts, run.Posts - 1, down, solid, lines); Trash(run, from, to, down, solid, lines);
        }

        static void Post(MeshBuilder b, WireSheet lines, in FencePost p, bool barbed)
        {
            float h = p.Height, r = p.Radius; bool wood = p.Kind == FencePostKind.Wood || p.Kind == FencePostKind.Corner; lines.Line(p.At(-0.05f), p.At(h), r, r * (wood ? 0.85f : 1f), p.Kind == FencePostKind.Pipe ? WireBatch.Aluminium : wood ? WireBatch.Timber : WireBatch.Rust, 0.9f, true);
            b.At(p.Foot, p.Turn); b.UvOffset = new Vector2(R(p.Seed, 51u) * 2f, R(p.Seed, 52u) * 2f);
            if (p.Kind == FencePostKind.Steel)
            {
                // A driven T-post: face, stem and the row of studs the wire is clipped to.
                b.Material(M.Rust); b.Color = Shade(0.85f, 0.35f); b.Box(new Vector3(0f, h * 0.5f - 0.05f, 0f), new Vector3(0.004f, h * 0.5f + 0.05f, 0.0175f), BoxFaces.Sides | BoxFaces.Top); b.Box(new Vector3(-0.018f, h * 0.5f - 0.05f, 0f), new Vector3(0.016f, h * 0.5f + 0.05f, 0.0035f), BoxFaces.Sides | BoxFaces.Top); lines.Line(p.At(h - 0.11f), p.At(h + 0.002f), 0.021f, 0.021f, WireBatch.White, 0.9f);
            }
            else if (wood)
            {
                b.Material(M.Timber); int rings = p.Kind == FencePostKind.Corner ? 2 : 3, sides = 8, first = b.VertexCount; float bend = p.Kind == FencePostKind.Corner ? 0f : 0.07f; float a0 = R(p.Seed, 53u) * 6.28f;
                for (int k = 0; k <= rings; k++)
                {
                    float t = (float)k / rings, y = Mathf.Lerp(-0.06f, h, t), q = Mathf.Sin(t * Mathf.PI * (1f + R(p.Seed, 54u))) * bend; var c = new Vector3(Mathf.Cos(a0) * q, y, Mathf.Sin(a0) * q); float rr = r * (1.08f - 0.24f * t) * (0.93f + 0.14f * R(p.Seed, (uint)(60 + k))); b.Color = Shade(0.6f + 0.4f * Mathf.Clamp01(t * 3f), 0.5f - 0.35f * t);
                    for (int s = 0; s <= sides; s++) { float a = s * Mathf.PI * 2f / sides; var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); b.Vertex(c + o * (rr * (1f + 0.10f * Mathf.Sin(a * 2f + a0))), o, new Vector2((float)s / sides * r * 6.28f, y)); }
                }
                for (int k = 0; k < rings; k++) for (int s = 0; s < sides; s++) { int v = first + k * (sides + 1) + s, u = v + sides + 1; b.Triangle(v, u, u + 1); b.Triangle(v, u + 1, v + 1); }
                b.Color = Shade(1f, 0.4f, 0.8f); int e = first + rings * (sides + 1), m = b.VertexCount; for (int s = 0; s < sides; s++) { float a = s * Mathf.PI * 2f / sides, q = Mathf.Sin(Mathf.PI * (1f + R(p.Seed, 54u))) * bend; b.Vertex(new Vector3(Mathf.Cos(a0) * q + Mathf.Cos(a) * r * 0.82f, h - 0.012f * Mathf.Cos(a - a0), Mathf.Sin(a0) * q + Mathf.Sin(a) * r * 0.82f), Vector3.up, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r); } for (int s = 1; s + 1 < sides; s++) b.Triangle(m, m + s + 1, m + s);
            }
            else { b.Material(M.Galvanised); b.Color = Shade(0.9f, 0.3f); b.Cylinder(new Vector3(0f, -0.05f, 0f), new Vector3(0f, h, 0f), r, r, 8); }
            b.UvOffset = Vector2.zero; b.At(Vector3.zero, Quaternion.identity);
        }

        static void Strand(FenceRun run, int from, int to, float down, int s, WireSheet lines)
        {
            int n = 0; float rel = Wires[s]; Vector3 last = Vector3.zero; float lastDown = 0f;
            for (int i = from; i <= to && n + 3 < _strand.Length; i++)
            {
                FencePost p = run.Post(i, down); float y = run.Height * rel + (R(p.Seed, (uint)(20 + s)) - 0.5f) * 0.03f; Vector3 at = p.At(y, p.Radius + 0.004f); float floor = run.Floor(at) + 0.02f; if (at.y < floor) at.y = floor;
                if (i > from)
                {
                    // Two bends between posts. Standing wire hangs a finger's breadth, wire on the ground wanders.
                    float slack = Mathf.Max(p.Down, lastDown); uint k = run.Seed(i) + (uint)s * 71u; for (int j = 1; j <= 2; j++) { float t = j / 3f; Vector3 q = Vector3.Lerp(last, at, t); q.y -= 0.010f + 0.030f * R(k, 1u) + slack * 0.25f * R(k, (uint)(4 + j)); q += (run.Across * (R(k, (uint)(8 + j)) - 0.5f) + Vector3.up * (0.4f * R(k, (uint)(12 + j)))) * (slack * 0.7f); floor = run.Floor(q) + 0.015f; if (q.y < floor) q.y = floor; _strand[n++] = q; }
                }
                _strand[n++] = at; last = at; lastDown = p.Down;
            }
            lines.Strand(_strand, n, 0.0021f, s == 4 ? 0.3f : 1.65f, 0.9f);
        }

        /// <summary>The H of heavy posts at an end or corner, with its rail and the twisted wire that keeps it square.</summary>
        static void Brace(FenceRun run, int corner, int next, float down, MeshBuilder b, WireSheet lines)
        {
            FencePost c = run.Post(corner, down), n = run.Post(next, down); Vector3 d = n.Foot - c.Foot; float l = d.magnitude; if (l < 3f) return; FencePost p = c; p.Foot = Vector3.Lerp(c.Foot, n.Foot, 2.35f / l); p.Foot.y = run.Floor(p.Foot); p.Seed += 7u; p.Radius *= 0.88f; p.Height -= 0.05f; p.Turn = Quaternion.Slerp(c.Turn, n.Turn, 0.35f); Post(b, lines, p, true);
            Vector3 u = c.At(run.Height * 0.80f), v = p.At(run.Height * 0.80f); b.Material(M.Timber); b.Color = Shade(0.9f, 0.2f); b.Cylinder(u, v, 0.052f, 0.047f, 7, false); lines.Line(u, v, 0.05f, 0.05f, WireBatch.Timber, 0.9f, true);
            lines.Line(c.At(0.12f, 0.1f), p.At(run.Height * 0.86f, 0.09f), 0.004f, 0.004f, 1.5f); lines.Line(c.At(0.12f, -0.1f), p.At(run.Height * 0.86f, -0.09f), 0.004f, 0.004f, 1.5f);
        }

        static void Rails(FenceRun run, MeshBuilder b, WireSheet lines, in FencePost p, in FencePost q)
        {
            b.Color = Shade(0.9f, 0.35f); for (int k = 0; k < 5; k++)
            {
                float y = run.Height * (0.22f + 0.185f * k), r = k == 4 ? 0.030f : 0.0125f; Vector3 u = p.At(y), v = q.At(y); float fu = run.Floor(u) + r, fv = run.Floor(v) + r; if (u.y < fu) u.y = fu; if (v.y < fv) v.y = fv; b.Material(k == 4 ? M.Galvanised : M.Rust); b.Cylinder(u, v, r, r, k == 4 ? 7 : 4, false); lines.Line(u, v, r, r, k == 4 ? WireBatch.Aluminium : WireBatch.Rust, 0.9f, true);
            }
        }

        static void Fabric(FenceRun run, MeshBuilder b, WireSheet lines, in FencePost p, in FencePost q, int i)
        {
            float h = run.Height; Vector3 u = p.At(h), v = q.At(h); b.Material(M.Galvanised); b.Color = Shade(0.95f, 0.2f); b.Cylinder(u, v, 0.021f, 0.021f, 6, false); lines.Line(u, v, 0.021f, 0.021f, WireBatch.Aluminium, 0.9f, true); float off = 0.03f; lines.Fabric(p.At(0.05f, off), q.At(0.05f, off), p.At(h, off), q.At(h, off), (i - 1) * run.Spacing, h - 0.05f);
            for (int k = 0; k < 3; k++) { float out_ = 0.10f + 0.11f * k, up = h + 0.10f + 0.09f * k; lines.Line(p.At(up, out_), q.At(up, out_), 0.0021f, 0.0021f, 0.4f, 0.9f); } b.Cylinder(p.At(h - 0.02f, 0.02f), p.At(h + 0.31f, 0.35f), 0.010f, 0.007f, 4, false);
        }

        /// <summary>What the wind has hung up in the wire: straw and weeds in bunches, now and then a shopping bag.</summary>
        static void Trash(FenceRun run, int from, int to, float down, MeshBuilder b, WireSheet lines)
        {
            for (int i = from; i < to; i++)
            {
                uint k = run.Seed(i) + 9000u; float gate = 0.34f + 0.5f * Mathf.Clamp01(down * 2f); if (R(k, 1u) > gate) continue; FencePost p = run.Post(i, down), q = run.Post(i + 1, down); int s = (int)(R(k, 2u) * 3.99f); float y = run.Height * Wires[s]; int bunches = 1 + (int)(R(k, 3u) * 3f);
                for (int j = 0; j < bunches; j++)
                {
                    Vector3 c = Vector3.Lerp(p.At(y, p.Radius), q.At(y, q.Radius), 0.08f + 0.84f * R(k, (uint)(10 + j))); int blades = 7 + (int)(R(k, (uint)(20 + j)) * 9f); float size = 0.10f + 0.16f * R(k, (uint)(30 + j));
                    for (int n = 0; n < blades; n++) { uint z = k + (uint)(j * 100 + n * 7); Vector3 a = new Vector3(R(z, 40u) - 0.5f, R(z, 41u) - 0.62f, R(z, 42u) - 0.5f) * 2f, e = run.Along * (a.x * size) + Vector3.up * (a.y * size) + run.Across * (a.z * size * 0.5f), o = run.Along * ((R(z, 43u) - 0.5f) * size * 1.4f); lines.Line(c + o - e * 0.4f, c + o + e, 0.0032f, 0.0016f, WireBatch.Straw, 0.9f); }
                }
                if (R(k, 5u) > 0.10f) continue; Vector3 bag = Vector3.Lerp(p.At(y, p.Radius), q.At(y, q.Radius), 0.3f + 0.4f * R(k, 6u)); b.Material(M.Plastic); b.Color = Shade(0.95f, 0.25f); float w = 0.10f + 0.08f * R(k, 7u); Vector3 blow = run.Across * w;
                Vector3 b0 = bag - run.Along * w * 0.7f, b1 = bag + run.Along * w * 0.7f, b2 = bag + blow * 1.6f + Vector3.up * w * 0.6f - run.Along * w * 0.5f, b3 = bag + blow * 1.9f - Vector3.up * w * 0.4f + run.Along * w * 0.6f, b4 = bag + blow * 0.9f - Vector3.up * w * 1.2f; Tri(b, b0, b1, b2); Tri(b, b1, b3, b2); Tri(b, b0, b2, b4); Tri(b, b4, b2, b3); Tri(b, b4, b3, b1);
            }
        }
        static void Tri(MeshBuilder b, Vector3 p, Vector3 q, Vector3 r) { Vector3 n = Vector3.Cross(q - p, r - p).normalized; int i = b.Vertex(p, n, Vector2.zero); b.Vertex(q, n, new Vector2(0.2f, 0f)); b.Vertex(r, n, new Vector2(0f, 0.2f)); b.Triangle(i, i + 1, i + 2); }
    }
}
