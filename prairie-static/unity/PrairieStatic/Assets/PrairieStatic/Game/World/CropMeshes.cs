using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// Collects plant geometry whose shape is finished in the vertex shader. A vertex does not hold a place in the world but a place on a stem: how far
    /// along it, and the offset from it in the stem's own frame, so one short function in Crop.shader bends every leaf, head and awn together.
    ///
    ///   position   offset from the stem, m: x to its side, y along it, z to its front
    ///   normal     in the same frame; for ribbons that turn toward the eye half a unit vector along the ribbon
    ///   uv0        x, y root inside the tile (across the rows, along them), m; z how far along the stem 0..1; w signed half width of a ribbon that turns toward the eye, m
    ///   uv1        x number of the stem in its tile, y and z tile step inside a patch of several tiles, w order in which stems leave with distance 0..1
    ///   colour     r height in the stand 0..1, g part (see PartOf), b how loosely it hangs on the stem 0..1, a order in which awns leave with distance 0..1
    /// </summary>
    public sealed class PlantMesh
    {
        public enum Part : byte { Stem = 0, Leaf = 51, Husk = 102, Awn = 153, Seed = 204, Flower = 255 }

        readonly List<Vector3> _pos = new List<Vector3>(); readonly List<Vector3> _nrm = new List<Vector3>(); readonly List<Vector4> _uv0 = new List<Vector4>(); readonly List<Vector4> _uv1 = new List<Vector4>(); readonly List<Color32> _col = new List<Color32>(); readonly List<int> _tri = new List<int>();
        /// <summary>Applied to every vertex written until changed.</summary>
        public Vector2 Root; public Vector4 Stem;

        public int Triangles => _tri.Count / 3;
        public int Vertices => _pos.Count;
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);

        public int Add(Vector3 offset, Vector3 normal, float along, float halfWidth, float height, Part part, float loose, float through)
        {
            _pos.Add(offset); _nrm.Add(normal); _uv0.Add(new Vector4(Root.x, Root.y, along, halfWidth)); _uv1.Add(Stem); _col.Add(new Color32(B(height), (byte)part, B(loose), B(through))); return _pos.Count - 1;
        }
        public void Tri(int a, int b, int c) { _tri.Add(a); _tri.Add(b); _tri.Add(c); }
        public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        /// <summary>Strip that turns toward the eye, through the given stations (offset, along, half width, height).</summary>
        public void Ribbon(int count, Vector3 axis, System.Func<int, (Vector3 offset, float along, float half, float height)> at, Part part, float loose, float order)
        {
            int last = -1; axis = axis.normalized * 0.5f;
            for (int i = 0; i < count; i++)
            {
                var s = at(i); bool tip = s.half <= 0f; int a = Add(s.offset, axis, s.along, tip ? 0f : -s.half, s.height, part, loose, order); if (!tip) Add(s.offset, axis, s.along, s.half, s.height, part, loose, order);
                if (i > 0) { if (tip) Tri(last, a, last + 1); else Quad(last, a, a + 1, last + 1); } last = a;
            }
        }

        public Mesh ToMesh(string name, Bounds bounds)
        {
            var m = new Mesh { name = name }; if (_pos.Count > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(_pos); m.SetNormals(_nrm); m.SetUVs(0, _uv0); m.SetUVs(1, _uv1); m.SetColors(_col); m.SetTriangles(_tri, 0); m.bounds = bounds; m.UploadMeshData(true); return m;
        }
    }

    /// <summary>
    /// Wheat at four distances, made from the same stand: every coarser tile repeats the root pattern of the finest one, so a stem keeps its place when
    /// its geometry gets simpler. Which stems lean, nod, stick out or are missing is decided in the shader from the world position; the tiles therefore repeat without looking repeated.
    /// </summary>
    public static class CropMeshes
    {
        /// <summary>Drill rows 19 cm apart; the basic tile holds three of them.</summary>
        public const float RowSpacing = 0.1905f, Tile = RowSpacing * 3f;
        /// <summary>Stems per tile: 155 to 0.327 m2 is 475 heads per square metre, a good dryland stand.</summary>
        public const int StemsPerTile = 155;
        public const float HeadLength = 0.092f, FullHeight = 0.85f;
        /// <summary>Half width of an awn at its foot in the two kinds of head. The plain one has fewer, each standing for several.</summary>
        public const float AwnFine = 0.00026f, AwnPlain = 0.0010f;

        struct Stalk { public Vector2 Root; public float Order, Turn, Size; }

        static Stalk[] Stand()
        {
            var rng = new SimRandom(0x57EA7UL, 11UL); var s = new Stalk[StemsPerTile];
            for (int i = 0; i < s.Length; i++)
            {
                // Plants stand every few centimetres along the row, each with three or four tillers round it.
                int row = i % 3; float along = (i / 3 + 0.5f + rng.Range(-0.7f, 0.7f)) / (s.Length / 3f) * Tile, across = (row + 0.5f) * RowSpacing + rng.Gaussian(0f, 0.021f);
                s[i] = new Stalk { Root = new Vector2(across, Mathf.Repeat(along, Tile)), Turn = rng.Range(0f, Mathf.PI * 2f), Size = rng.Range(0.9f, 1.1f) };
            }
            // Spread the leaving order so that any share of the stems still covers the tile evenly.
            var order = new int[s.Length]; for (int i = 0; i < order.Length; i++) order[i] = i; for (int i = order.Length - 1; i > 0; i--) { int k = rng.Range(0, i + 1); (order[i], order[k]) = (order[k], order[i]); }
            for (int i = 0; i < s.Length; i++) s[order[i]].Order = (i + 0.5f) / s.Length;
            return s;
        }

        static Vector3 Around(float angle, float r, float y) => new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
        const float HeadFoot = 1f - HeadLength / FullHeight;

        /// <summary>
        /// detail 0: every spikelet and awn. 1: the outline of the same head and six awns. 2: stem, spindle and two awns. 3: a spindle of three triangles.
        /// 4: one triangle for the top of a head. tiles: basic tiles per side. share: only the stems that leave last, so a coarser mesh holds a true subset of a finer one.
        /// </summary>
        public static Mesh Stalks(string name, int detail, int tiles, float share)
        {
            var stand = Stand(); var m = new PlantMesh(); var rng = new SimRandom(77UL, 5UL);
            for (int tz = 0; tz < tiles; tz++) for (int tx = 0; tx < tiles; tx++) for (int i = 0; i < stand.Length; i++)
            {
                Stalk s = stand[i]; if (s.Order > share) continue; m.Root = s.Root + new Vector2(tx, tz) * Tile; m.Stem = new Vector4(i, tx, tz, s.Order);
                switch (detail)
                {
                    case 0: FineStem(m, 5); FineHead(m, s, rng); Leaf(m, s.Turn + 0.4f, 0.60f, 0.21f, 0.0066f, 4); Leaf(m, s.Turn + 3.3f, 0.40f, 0.24f, 0.0062f, 3); break;
                    case 1: FineStem(m, 3); PlainHead(m, s, 7, 6); Leaf(m, s.Turn + 0.4f, 0.60f, 0.21f, 0.0072f, 2); break;
                    case 2: FineStem(m, 1); PlainHead(m, s, 4, 2); break;
                    case 3: Spindle(m, 0.42f); break;
                    default: Spindle(m, -1f); break;
                }
            }
            return m.ToMesh(name, new Bounds(new Vector3(tiles * Tile * 0.5f, 0.5f, tiles * Tile * 0.5f), new Vector3(tiles * Tile + 1.6f, 2f, tiles * Tile + 1.6f)));
        }

        /// <summary>Stem and head in one: a narrow foot, the belly of the head, its tip with the awns. Without a foot only the head is left.</summary>
        static void Spindle(PlantMesh m, float foot) => m.Ribbon(foot > 0f ? 3 : 2, Vector3.up, k =>
        {
            if (foot < 0f) k++; return k == 0 ? (Vector3.zero, foot, 0.0016f, foot * 0.88f) : k == 1 ? (Vector3.zero, HeadFoot + 0.035f, 0.0068f, 0.93f) : (Vector3.up * 0.045f, 1f, 0f, 1f);
        }, PlantMesh.Part.Husk, 0f, 0.4f);

        static void FineStem(PlantMesh m, int parts) => m.Ribbon(parts + 1, Vector3.up, k => { float t = Mathf.Pow((float)k / parts, 0.75f) * (HeadFoot + 0.004f); return (new Vector3(0f, 0f, 0f), t, Mathf.Lerp(0.0021f, 0.00115f, t), t * 0.88f); }, PlantMesh.Part.Stem, 0f, 0.15f);

        /// <summary>Blade that rises from its node, arches over and hangs. It keeps its own width direction, so it goes thin when seen edge on.</summary>
        static void Leaf(PlantMesh m, float turn, float node, float length, float half, int parts)
        {
            Vector3 dir = Around(turn, 1f, 0f), side = Around(turn + 1.5708f, 1f, 0f); int last = -1;
            for (int k = 0; k <= parts; k++)
            {
                float t = (float)k / parts, reach = length * (0.62f * t + 0.10f * t * t), rise = length * (0.72f * t - 1.02f * t * t), w = half * Mathf.Sin(Mathf.PI * Mathf.Clamp01(0.16f + 0.84f * t)) * 1.05f; Vector3 n = (Vector3.up * (0.62f + 0.1f * t) - dir * (0.72f - 2.04f * t)).normalized, p = dir * reach + Vector3.up * rise; float h = node + rise / FullHeight;
                side = Around(turn + 1.5708f + 0.9f * t, 1f, 0f); int a = m.Add(p - side * w, n, node, 0f, h, PlantMesh.Part.Leaf, t, 0.75f); if (k < parts) m.Add(p + side * w, n, node, 0f, h, PlantMesh.Part.Leaf, t, 0.75f);
                if (k > 0) { if (k < parts) m.Quad(last, a, a + 1, last + 1); else m.Tri(last, a, last + 1); } last = a;
            }
        }

        /// <summary>Two rows of overlapping spikelets on a zigzag rachis, each a ridged scale of four faces, and an awn from the tip of each.</summary>
        static void FineHead(PlantMesh m, Stalk s, SimRandom rng)
        {
            const int n = 16; float cs = Mathf.Cos(s.Turn), sn = Mathf.Sin(s.Turn); Vector3 u = new Vector3(cs, 0f, sn), v = new Vector3(-sn, 0f, cs), up = Vector3.up;
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.2f) / n, side = (i & 1) == 0 ? 1f : -1f, y0 = HeadLength * 0.90f * t, fat = Mathf.Sin(Mathf.PI * Mathf.Lerp(0.20f, 0.90f, t)) * s.Size; if (i == n - 1) side *= 0.2f;
                float w = 0.0054f * fat, len = 0.0150f * (0.72f + 0.28f * fat), along = HeadFoot + y0 / FullHeight; Vector3 o = u * (side * 0.0012f), out_ = (u * side + up * 0.42f).normalized;
                float h = 0.90f + 0.10f * t; Vector3 at(float x, float y, float z) => o + v * x + up * y + u * (side * z);
                int b = m.Add(at(0f, -0.001f, 0f), (out_ - up * 0.6f).normalized, along, 0f, h - 0.03f, PlantMesh.Part.Husk, 0f, 0.35f), l = m.Add(at(-w, len * 0.42f, 0.0008f), (out_ - v * 1.3f).normalized, along, 0f, h, PlantMesh.Part.Husk, 0f, 0.4f), r = m.Add(at(w, len * 0.42f, 0.0008f), (out_ + v * 1.3f).normalized, along, 0f, h, PlantMesh.Part.Husk, 0f, 0.4f);
                int p = m.Add(at(0f, len, 0.0034f * fat), (out_ + up * 0.7f).normalized, along, 0f, h + 0.02f, PlantMesh.Part.Husk, 0f, 0.5f), c = m.Add(at(0f, len * 0.38f, 0.0058f * fat), out_, along, 0f, h, PlantMesh.Part.Husk, 0f, 0.3f);
                m.Tri(b, l, c); m.Tri(b, c, r); m.Tri(l, p, c); m.Tri(c, p, r);
                // Awns fan out about twenty degrees at the foot of the head and close up toward its tip.
                for (int k = 0; k < 2; k++)
                {
                    float sway = k == 0 ? -1f : 1f, spread = Mathf.Lerp(0.36f, 0.10f, t) * rng.Range(0.75f, 1.3f), reach = 0.068f * rng.Range(0.75f, 1.12f); Vector3 dir = (up + u * (side * spread) + v * (sway * spread * 0.62f)).normalized, foot = at(sway * w * 0.35f, len * 0.86f, 0.0030f * fat);
                    m.Ribbon(2, dir, q => q == 0 ? (foot, along, AwnFine, h) : (foot + dir * reach, along, 0f, 1f), PlantMesh.Part.Awn, 0.15f, rng.Range(0.02f, 1f));
                }
            }
        }

        /// <summary>The same head as a strip with a scalloped outline that faces the eye, and a few awns that each stand for several.</summary>
        static void PlainHead(PlantMesh m, Stalk s, int stations, int awns)
        {
            m.Ribbon(stations, Vector3.up, k =>
            {
                float t = k / (stations - 1f), half = (k == 0 ? 0.0016f : k == stations - 1 ? 0f : Mathf.Sin(Mathf.PI * Mathf.Lerp(0.20f, 0.92f, t)) * (stations < 6 ? 0.0066f : (k & 1) == 0 ? 0.0052f : 0.0070f)) * s.Size; return (Vector3.up * (HeadLength * 1.06f * t), HeadFoot, half, 0.89f + 0.11f * t);
            }, PlantMesh.Part.Husk, 0f, 0.4f);
            for (int k = 0; k < awns; k++)
            {
                float t = (k + 0.5f) / awns, a = s.Turn + k * 2.4f, spread = Mathf.Lerp(0.34f, 0.08f, t); Vector3 foot = Vector3.up * (HeadLength * (0.2f + 0.7f * t)), dir = (Vector3.up + Around(a, spread, 0f)).normalized;
                m.Ribbon(2, dir, q => q == 0 ? (foot, HeadFoot, AwnPlain, 0.93f) : (foot + dir * 0.074f, HeadFoot, 0f, 1f), PlantMesh.Part.Awn, 0.15f, (k * 5 % awns + 0.5f) / awns);
            }
        }

        /// <summary>Flat square of cells x cells, 1 x 1 with its corner at the origin; the shader scales, bends and raises it.</summary>
        public static Mesh Sheet(string name, int cells)
        {
            var v = new Vector3[(cells + 1) * (cells + 1)]; var t = new int[cells * cells * 6]; int n = 0;
            for (int z = 0; z <= cells; z++) for (int x = 0; x <= cells; x++) v[z * (cells + 1) + x] = new Vector3((float)x / cells, 0f, (float)z / cells);
            for (int z = 0; z < cells; z++) for (int x = 0; x < cells; x++)
            {
                int a = z * (cells + 1) + x, b = a + cells + 1; bool turn = ((x ^ z) & 1) != 0;
                if (turn) { t[n++] = a; t[n++] = b; t[n++] = b + 1; t[n++] = a; t[n++] = b + 1; t[n++] = a + 1; } else { t[n++] = a; t[n++] = b; t[n++] = a + 1; t[n++] = b; t[n++] = b + 1; t[n++] = a + 1; }
            }
            var m = new Mesh { name = name, vertices = v, triangles = t, bounds = new Bounds(new Vector3(0.5f, 0f, 0.5f), new Vector3(1f, 4f, 1f)) }; m.UploadMeshData(true); return m;
        }
    }
}
