using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace PrairieStatic.Runner.ActorsLab
{
    /// <summary>A few hundred lines of software drawing: triangles with depth, soft light, a flat floor with a grid and one hard shadow on it. Quick enough for strips.</summary>
    public sealed class Raster
    {
        public readonly int W, H; const int S = 2; readonly float[] _z; readonly Vector3[] _c; readonly bool[] _floor, _shade; Matrix4x4 _vp; Vector3 _eye;
        public Vector3 Sun = new Vector3(0.45f, 0.62f, 0.45f).normalized, SunColor = new Vector3(1.05f, 0.92f, 0.76f), Sky = new Vector3(0.42f, 0.48f, 0.55f), Ground = new Vector3(0.20f, 0.18f, 0.14f), Back = new Vector3(0.60f, 0.66f, 0.72f);
        public Func<float, float, float> FloorHeight;
        public Raster(int w, int h) { W = w; H = h; int n = w * h * S * S; _z = new float[n]; _c = new Vector3[n]; _floor = new bool[n]; _shade = new bool[n]; }

        public void Look(Vector3 eye, Vector3 at, float fov, float near = 0.03f)
        {
            _eye = eye; Matrix4x4 view = Matrix4x4.TRS(eye, Quaternion.LookRotation(at - eye, Vector3.up), new Vector3(1f, 1f, -1f)).inverse; _vp = Matrix4x4.Perspective(fov, (float)W / H, near, 200f) * view; _near = near;
            for (int i = 0; i < _z.Length; i++) { _z[i] = float.MaxValue; _c[i] = Back * (0.85f + 0.3f * (1f - (i / (W * S)) / (float)(H * S))); _floor[i] = _shade[i] = false; }
        }
        float _near;
        public void Look(Matrix4x4 viewProjection, Vector3 eye) { Look(eye, eye + Vector3.forward, 60f); _vp = viewProjection; }

        /// <summary>A patch of floor, as small quads that follow FloorHeight when it is set.</summary>
        public void Floor(Vector3 centre, float half, float cell = 0.5f)
        {
            int n = Mathf.CeilToInt(half / cell); float ox = Mathf.Floor(centre.x / cell) * cell, oz = Mathf.Floor(centre.z / cell) * cell; var v = new Vector3[4]; float Hh(float x, float z) => FloorHeight == null ? 0f : FloorHeight(x, z);
            for (int i = -n; i < n; i++) for (int j = -n; j < n; j++)
            {
                float x = ox + i * cell, z = oz + j * cell; int kx = Mathf.RoundToInt(x / cell), kz = Mathf.RoundToInt(z / cell); float tone = ((kx + kz) & 1) == 0 ? 0.30f : 0.35f; if (kx % 10 == 0 || kz % 10 == 0) tone *= 0.9f; Vector3 c = new Vector3(tone, tone * 0.97f, tone * 0.86f); const float e = 1e-3f;
                v[0] = new Vector3(x, Hh(x + e, z + e), z); v[1] = new Vector3(x + cell, Hh(x + cell - e, z + e), z); v[2] = new Vector3(x + cell, Hh(x + cell - e, z + cell - e), z + cell); v[3] = new Vector3(x, Hh(x + e, z + cell - e), z + cell);
                Vector3 nn = Vector3.Cross(v[2] - v[0], v[1] - v[0]).normalized; if (nn.y < 0f) nn = -nn; Tri(v[0], v[1], v[2], nn, nn, nn, c, c, c, true); Tri(v[0], v[2], v[3], nn, nn, nn, c, c, c, true);
            }
        }

        public void Box(Matrix4x4 m, Vector3 half, Vector3 color)
        {
            for (int f = 0; f < 6; f++)
            {
                int a = f / 2, b = (a + 1) % 3, d = (a + 2) % 3; float s = (f & 1) == 0 ? 1f : -1f; Vector3 P(float x, float y) { Vector3 p = Vector3.zero; p[a] = half[a] * s; p[b] = half[b] * x; p[d] = half[d] * y; return m.MultiplyPoint3x4(p); }
                Vector3 n0 = Vector3.zero; n0[a] = s; Vector3 n = m.MultiplyVector(n0).normalized; Tri(P(-1, -1), P(1, -1), P(1, 1), n, n, n, color, color, color, false); Tri(P(-1, -1), P(1, 1), P(-1, 1), n, n, n, color, color, color, false);
            }
        }

        public void Mesh(Mesh mesh, Matrix4x4 m, Func<int, Vector3> tint, bool shadow = true)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals; Color[] c = mesh.colors; var w = new Vector3[v.Length]; var wn = new Vector3[v.Length]; var wc = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) { w[i] = m.MultiplyPoint3x4(v[i]); wn[i] = m.MultiplyVector(n[i]).normalized; }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                Vector3 t = tint == null ? Vector3.one : tint(s); int[] tri = mesh.GetTriangles(s); for (int i = 0; i < tri.Length; i++) { int k = tri[i]; Color q = c.Length > 0 ? c[k] : Color.white; wc[k] = new Vector3(q.r * t.x, q.g * t.y, q.b * t.z); }
                for (int i = 0; i + 2 < tri.Length; i += 3) Tri(w[tri[i]], w[tri[i + 1]], w[tri[i + 2]], wn[tri[i]], wn[tri[i + 1]], wn[tri[i + 2]], wc[tri[i]], wc[tri[i + 1]], wc[tri[i + 2]], false);
                if (shadow) for (int i = 0; i + 2 < tri.Length; i += 3) Shadow(w[tri[i]], w[tri[i + 1]], w[tri[i + 2]]);
            }
        }
        Vector3 Down(Vector3 p) { float y = FloorHeight == null ? 0f : FloorHeight(p.x, p.z); float t = Mathf.Max(0f, p.y - y) / Sun.y; Vector3 q = p - Sun * t; if (FloorHeight != null) q.y = FloorHeight(q.x, q.z); else q.y = 0f; return q; }
        void Shadow(Vector3 a, Vector3 b, Vector3 c) => Fill(Down(a), Down(b), Down(c), default, default, default, default, default, default, 2);
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector3 ca, Vector3 cb, Vector3 cc, bool floor) => Fill(a, b, c, na, nb, nc, ca, cb, cc, floor ? 1 : 0);

        void Fill(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector3 ca, Vector3 cb, Vector3 cc, int kind)
        {
            Vector4 pa = _vp * new Vector4(a.x, a.y, a.z, 1f), pb = _vp * new Vector4(b.x, b.y, b.z, 1f), pc = _vp * new Vector4(c.x, c.y, c.z, 1f); if (pa.w < _near && pb.w < _near && pc.w < _near) return;
            if (pa.w < _near || pb.w < _near || pc.w < _near) { Clip(a, b, c, na, nb, nc, ca, cb, cc, kind, pa.w, pb.w, pc.w); return; }
            int w = W * S, h = H * S; float ia = 1f / pa.w, ib = 1f / pb.w, ic = 1f / pc.w; float ax = (pa.x * ia * 0.5f + 0.5f) * w, ay = (0.5f - pa.y * ia * 0.5f) * h, bx = (pb.x * ib * 0.5f + 0.5f) * w, by = (0.5f - pb.y * ib * 0.5f) * h, cx = (pc.x * ic * 0.5f + 0.5f) * w, cy = (0.5f - pc.y * ic * 0.5f) * h;
            float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax); if (Mathf.Abs(area) < 1e-6f) return; float inv = 1f / area; int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)))), y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy))));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f, py = y + 0.5f, u = ((bx - px) * (cy - py) - (by - py) * (cx - px)) * inv, v = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) * inv, t = 1f - u - v; if (u < 0f || v < 0f || t < 0f) continue;
                float iz = u * ia + v * ib + t * ic, z = 1f / iz; int k = y * w + x; if (kind == 2) { if (_floor[k] && z < _z[k] * 1.01f + 0.01f && z > _z[k] * 0.985f - 0.02f) _shade[k] = true; continue; }
                if (z >= _z[k]) continue; float qa = u * ia * z, qb = v * ib * z, qc = t * ic * z; Vector3 n = (na * qa + nb * qb + nc * qc).normalized, col = ca * qa + cb * qb + cc * qc, p = a * qa + b * qb + c * qc; _z[k] = z; _floor[k] = kind == 1; _shade[k] = false;
                Vector3 eye = (_eye - p).normalized; if (Vector3.Dot(n, eye) < 0f && kind != 1) n = -n; float nl = Vector3.Dot(n, Sun), sun = Mathf.Clamp01((nl + 0.12f) / 1.12f), up = n.y * 0.5f + 0.5f; Vector3 light = SunColor * sun + Vector3.Lerp(Ground, Sky, up); float rim = Mathf.Pow(1f - Mathf.Clamp01(Vector3.Dot(n, eye)), 4f) * 0.18f, spec = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(n, (Sun + eye).normalized)), 24f) * 0.10f * sun;
                _c[k] = new Vector3(col.x * light.x, col.y * light.y, col.z * light.z) + Sky * (rim * 0.5f) + SunColor * spec;
            }
        }
        void Clip(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector3 ca, Vector3 cb, Vector3 cc, int kind, float wa, float wb, float wc)
        { // cut at the near plane
            var p = new[] { a, b, c }; var n = new[] { na, nb, nc }; var k = new[] { ca, cb, cc }; var w = new[] { wa, wb, wc }; var op = new Vector3[4]; var on = new Vector3[4]; var oc = new Vector3[4]; int m = 0; float cut = _near * 1.02f;
            for (int i = 0; i < 3; i++) { int j = (i + 1) % 3; if (w[i] >= cut) { op[m] = p[i]; on[m] = n[i]; oc[m++] = k[i]; } if ((w[i] >= cut) != (w[j] >= cut)) { float t = (cut - w[i]) / (w[j] - w[i]); op[m] = Vector3.Lerp(p[i], p[j], t); on[m] = Vector3.Lerp(n[i], n[j], t); oc[m++] = Vector3.Lerp(k[i], k[j], t); } }
            for (int i = 1; i + 1 < m; i++) Fill(op[0], op[i], op[i + 1], on[0], on[i], on[i + 1], oc[0], oc[i], oc[i + 1], kind);
        }

        public void To(Sheet sheet, int column, int row, string label = null)
        {
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                Vector3 s = Vector3.zero; for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) { int k = (y * S + j) * W * S + x * S + i; s += _shade[k] ? _c[k] * 0.42f : _c[k]; }
                s /= S * S; sheet.Set(column * W + x, row * H + y, Tone(s.x), Tone(s.y), Tone(s.z));
            }
            if (label != null) sheet.Text(column * W + 4, row * H + 4, label);
        }
        static byte Tone(float v) { v = v * (1f + v * 0.12f) / (1f + v * 0.35f); return (byte)Mathf.Clamp(Mathf.Pow(Mathf.Max(0f, v), 0.4545f) * 255f, 0f, 255f); }
    }

    public sealed class Sheet
    {
        public readonly int W, H; readonly byte[] _p; public Sheet(int w, int h) { W = w; H = h; _p = new byte[w * h * 3]; }
        public void Set(int x, int y, byte r, byte g, byte b) { int i = (y * W + x) * 3; _p[i] = r; _p[i + 1] = g; _p[i + 2] = b; }
        public void Dot(int x, int y, byte r, byte g, byte b) { if (x >= 0 && y >= 0 && x < W && y < H) Set(x, y, r, g, b); }
        const string Known = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-./:_+ ";
        static readonly byte[] Font = Convert.FromHexString("3E5149453E00427F4000426151494621414549311814127F1027454545393C4A49493001710905033649494936064949291E7E1111117E7F494949363E414141227F4141221C7F494949417F090909013E4149497A7F0808087F00417F41002040413F017F081422417F404040407F020C027F7F0408107F3E4141413E7F090909063E4151215E7F09192946464949493101017F01013F4040403F1F2040201F3F4038403F6314081463070870080761514945430808080808006060000020100804020036360000404040404008083E08080000000000");
        public void Text(int x, int y, string t)
        {
            foreach (char ch in t.ToUpperInvariant()) { int g = Known.IndexOf(ch); if (g >= 0) for (int i = 0; i < 5; i++) for (int j = 0; j < 7; j++) if ((Font[g * 5 + i] >> j & 1) != 0) { Dot(x + i + 1, y + j + 1, 255, 255, 255); Dot(x + i, y + j, 20, 20, 30); } x += 6; }
        }
        public void Save(string path)
        {
            using var f = File.Create(path); f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); var head = new byte[13]; Big(head, 0, W); Big(head, 4, H); head[8] = 8; head[9] = 2; Chunk(f, "IHDR", head);
            var raw = new byte[(W * 3 + 1) * H]; for (int y = 0; y < H; y++) Array.Copy(_p, y * W * 3, raw, y * (W * 3 + 1) + 1, W * 3); using var ms = new MemoryStream(); using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true)) z.Write(raw); Chunk(f, "IDAT", ms.ToArray()); Chunk(f, "IEND", Array.Empty<byte>());
        }
        static void Big(byte[] b, int i, int v) { b[i] = (byte)(v >> 24); b[i + 1] = (byte)(v >> 16); b[i + 2] = (byte)(v >> 8); b[i + 3] = (byte)v; }
        static void Chunk(Stream f, string type, byte[] data)
        {
            var b = new byte[4]; Big(b, 0, data.Length); f.Write(b); var t = new byte[4 + data.Length]; for (int i = 0; i < 4; i++) t[i] = (byte)type[i]; data.CopyTo(t, 4); f.Write(t); uint c = 0xFFFFFFFF; foreach (byte x in t) { c ^= x; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320u : c >> 1; } Big(b, 0, (int)~c); f.Write(b);
        }
    }
}
