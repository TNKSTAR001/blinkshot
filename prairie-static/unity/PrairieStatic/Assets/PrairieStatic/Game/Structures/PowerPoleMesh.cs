using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;
using M = PrairieStatic.Game.Structures.PropMaterials;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Builds a line pole from its kit in the pole's frame: x right of the heading, y up from the ground line, z along the heading. from and to cut it at the break of a
    /// snapped pole, and whatever is bolted on goes with the piece it is bolted to.
    /// </summary>
    internal static class PowerPoleMesh
    {
        const float Buried = 0.55f;
        static uint _seed; static int _draw;
        static float Rnd(float a, float b) => Mathf.Lerp(a, b, SimRandom.Value01(_seed, (uint)_draw++));
        static Color32 Shade(float ao, float dirt = 0.2f, float wet = 0.3f) => new Color32((byte)(Mathf.Clamp01(ao) * 255f), (byte)(Mathf.Clamp01(dirt) * 255f), (byte)(Mathf.Clamp01(wet) * 255f), 255);

        public static MeshBuilder Build(PoleKit kit, int lod, float from = -1f, float to = 1000f)
        {
            var b = new MeshBuilder(); PowerNodeDef n = kit.Def; _seed = (uint)(kit.Variant * 7919 + 13); _draw = 0; bool whole = from < 0f && to > n.Height; float low = whole || from < 0f ? -Buried : from, high = Mathf.Min(to, n.Height);
            if (kit.Rack) Rack(b, kit, lod); else if (kit.Steel) Steel(b, kit, lod, low, high); else Shaft(b, kit, lod, low, high);
            if (from >= 0f) Splinters(b, kit, from, -1f, lod); if (to < n.Height) Splinters(b, kit, to, 1f, lod);
            bool On(float y) => y >= from && y <= to;
            foreach (PoleArm a in kit.Arms) if (On(a.Y)) Arm(b, kit, a, lod);
            foreach (WireHold h in kit.Holds) if (On(h.Root.y)) Hold(b, kit, h, lod);
            if (kit.Transformer && On(n.Height - 2.4f)) Tanks(b, kit, lod); if (kit.Recloser && On(n.Height - 2.2f)) Recloser(b, kit, lod);
            if (lod == 0 && !kit.Steel) Hardware(b, kit, from, to); return b;
        }

        // ---- the pole itself

        /// <summary>Trees are not turned on a lathe: the axis wanders a little, the taper is uneven, and the ends are true so that the arm still fits.</summary>
        static Vector3 Axis(PoleKit kit, float y) { float t = Mathf.Clamp01(y / kit.Def.Height), k = t * (1f - t) * 4f, a = kit.Variant * 2.1f; return new Vector3(Mathf.Sin(a) * k + 0.4f * Mathf.Sin(t * 9f + a) * k, 0f, Mathf.Cos(a) * k + 0.3f * Mathf.Cos(t * 7f + a * 2f) * k) * 0.03f; }
        static void Shaft(MeshBuilder b, PoleKit kit, int lod, float low, float high)
        {
            PowerNodeDef n = kit.Def; int sides = lod == 0 ? 14 : lod == 1 ? 8 : 5, rings = lod == 0 ? 9 : lod == 1 ? 4 : 1; b.Material(M.Pole); int first = b.VertexCount; float around = Mathf.PI * n.ButtDiameter;
            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings, y = Mathf.Lerp(low, high, t), rad = PowerNet.RadiusAt(n, y) * (y < 0.5f ? 1.05f : 1f); Vector3 c = Axis(kit, y); float dirt = Mathf.Clamp01(1f - y / 1.6f), ao = Mathf.Clamp01(0.55f + y * 1.4f);
                for (int s = 0; s <= sides; s++)
                {
                    float a = (float)s / sides * Mathf.PI * 2f, rr = rad * (1f + (lod == 0 ? 0.025f * Mathf.Sin(a * 3f + kit.Variant) + 0.02f * Mathf.Sin(a * 2f + y * 0.9f) : 0f)); var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    b.Color = Shade(ao, 0.15f + 0.7f * dirt, 0.2f + 0.4f * dirt); Vector3 p = new Vector3(c.x, y, c.z) + o * rr; if (r == rings && high >= n.Height - 0.01f) p.y -= 0.10f * (o.x * 0.5f + 0.5f);   // roofed top sheds rain
                    b.Vertex(p, (o + new Vector3(0f, 0.012f, 0f)).normalized, new Vector2((float)s / sides * around + kit.Variant * 0.37f, y));
                }
            }
            for (int r = 0; r < rings; r++) for (int s = 0; s < sides; s++) { int k = first + r * (sides + 1) + s, u = k + sides + 1; b.Triangle(k, u, u + 1); b.Triangle(k, u + 1, k + 1); }
            if (high >= n.Height - 0.01f)
            {
                b.Color = Shade(1f, 0.5f, 0.8f); b.Material(M.Pole); Vector3 c = Axis(kit, high), nrm = new Vector3(0.28f, 1f, 0f).normalized; int m = b.Vertex(new Vector3(c.x, high - 0.05f, c.z), nrm, Vector2.zero), top = first + rings * (sides + 1); float rad = PowerNet.RadiusAt(n, high);
                int e = b.VertexCount; for (int s = 0; s <= sides; s++) { float a = (float)s / sides * Mathf.PI * 2f; var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); b.Vertex(new Vector3(c.x + o.x * rad, high - 0.10f * (o.x * 0.5f + 0.5f), c.z + o.z * rad), nrm, new Vector2(o.x * rad, o.z * rad)); }
                for (int s = 0; s < sides; s++) b.Triangle(m, e + s + 1, e + s);
            }
        }

        /// <summary>Wood under bending does not break across: it tears along the grain and leaves slivers up to an arm long. way is where they point, +1 up.</summary>
        static void Splinters(MeshBuilder b, PoleKit kit, float y, float way, int lod)
        {
            float rad = kit.Steel ? kit.Def.ButtDiameter * 0.4f : PowerNet.RadiusAt(kit.Def, y); Vector3 c = Axis(kit, y); if (kit.Steel) return; int n = lod == 0 ? 22 : lod == 1 ? 12 : 6; b.Color = Shade(0.85f, 0.1f, 0.5f);
            // The torn face, ragged and hollow.
            b.Material(M.Torn); int m = b.Vertex(new Vector3(c.x, y - way * 0.05f, c.z), Vector3.up * way, Vector2.zero), first = b.VertexCount; int sides = lod == 0 ? 14 : 8; for (int s = 0; s < sides; s++) { float a = s * Mathf.PI * 2f / sides; var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); b.Vertex(new Vector3(c.x + o.x * rad, y + way * Rnd(-0.02f, 0.09f), c.z + o.z * rad), (Vector3.up * way + o * 0.4f).normalized, new Vector2(o.x * rad, o.z * rad)); }
            for (int s = 0; s < sides; s++) { int p = first + s, q = first + (s + 1) % sides; if (way > 0f) b.Triangle(m, q, p); else b.Triangle(m, p, q); }
            for (int i = 0; i < n; i++)
            {
                float a = Rnd(0f, 6.283f), d = Mathf.Sqrt(Rnd(0.05f, 1f)) * 0.9f, w = Rnd(0.018f, 0.055f) * (rad / 0.14f), len = Rnd(0.10f, 0.34f) + (Rnd(0f, 1f) > 0.72f ? Rnd(0.15f, 0.5f) : 0f), th = w * Rnd(0.25f, 0.6f); var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var side = new Vector3(-o.z, 0f, o.x);
                Vector3 foot = new Vector3(c.x, y - way * 0.06f, c.z) + o * (rad * d - th), tip = foot + new Vector3(0f, way * len, 0f) + o * (len * Rnd(-0.05f, 0.22f)) + side * (len * Rnd(-0.12f, 0.12f)); Vector3 p0 = foot + side * w + o * th, p1 = foot - side * w + o * th, p2 = foot - o * th; float u = Rnd(0f, 0.4f);
                Sliver(b, p0, p1, tip, o, u, len); Sliver(b, p1, p2, tip, -o - side, u, len); Sliver(b, p2, p0, tip, -o + side, u, len);
            }
        }
        static void Sliver(MeshBuilder b, Vector3 p, Vector3 q, Vector3 tip, Vector3 toward, float u, float len)
        {
            Vector3 n = Vector3.Cross(q - p, tip - p).normalized; bool flip = Vector3.Dot(n, toward) < 0f; if (flip) n = -n; int i = b.Vertex(p, n, new Vector2(u, 0f)); b.Vertex(q, n, new Vector2(u + 0.05f, 0f)); b.Vertex(tip, n, new Vector2(u + 0.02f, len)); if (flip) b.Triangle(i, i + 2, i + 1); else b.Triangle(i, i + 1, i + 2);
        }

        /// <summary>Tapered eight-sided steel, on a bolted base plate.</summary>
        static void Steel(MeshBuilder b, PoleKit kit, int lod, float low, float high)
        {
            PowerNodeDef n = kit.Def; b.Material(M.Galvanised); b.Color = Shade(0.95f, 0.15f, 0.2f); float r0 = n.ButtDiameter * 0.5f, r1 = r0 * 0.55f; b.Cylinder(new Vector3(0f, Mathf.Max(0.02f, low), 0f), new Vector3(0f, high, 0f), r0, r1, lod < 2 ? 8 : 5);
            if (lod < 2) { b.Material(M.Concrete); b.Color = Shade(0.9f, 0.5f, 0.5f); b.Cylinder(new Vector3(0f, -0.3f, 0f), new Vector3(0f, 0.18f, 0f), r0 + 0.32f, r0 + 0.30f, 14); b.Material(M.Galvanised); b.Box(new Vector3(0f, 0.205f, 0f), new Vector3(r0 + 0.16f, 0.025f, r0 + 0.16f)); for (int i = 0; i < 8 && lod == 0; i++) { float a = (i + 0.5f) * Mathf.PI * 0.25f; b.Cylinder(new Vector3(Mathf.Cos(a) * (r0 + 0.1f), 0.2f, Mathf.Sin(a) * (r0 + 0.1f)), new Vector3(Mathf.Cos(a) * (r0 + 0.1f), 0.32f, Mathf.Sin(a) * (r0 + 0.1f)), 0.02f, 0.02f, 6); } }
        }

        /// <summary>Take-off structure of a substation: two tubular legs on footings and the beam the lines are dead-ended on.</summary>
        static void Rack(MeshBuilder b, PoleKit kit, int lod)
        {
            float h = kit.Def.Height, x = 1.75f; int sides = lod == 0 ? 10 : lod == 1 ? 6 : 4;
            for (int s = -1; s <= 1; s += 2)
            {
                b.Material(M.Concrete); b.Color = Shade(0.9f, 0.5f, 0.5f); if (lod < 2) b.Cylinder(new Vector3(s * x, -0.3f, 0f), new Vector3(s * x, 0.16f, 0f), 0.36f, 0.36f, sides + 2); b.Material(M.Galvanised); b.Color = Shade(0.95f, 0.2f, 0.2f);
                b.Cylinder(new Vector3(s * x, 0.1f, 0f), new Vector3(s * x, h + 0.5f, 0f), 0.105f, 0.085f, sides); if (lod < 2) { b.Box(new Vector3(s * x, 0.185f, 0f), new Vector3(0.22f, 0.02f, 0.22f)); b.Cylinder(new Vector3(s * x, h + 0.5f, 0f), new Vector3(s * x, h + 1.9f, 0f), 0.02f, 0.008f, 4); }
            }
            b.Box(new Vector3(0f, h - 0.02f, 0f), new Vector3(x, 0.10f, 0.075f)); if (lod < 2) for (int s = -1; s <= 1; s += 2) Strap(b, new Vector3(s * x, h - 1.1f, 0f), new Vector3(s * (x - 1f), h - 0.1f, 0f), 0.035f, 0.02f);
        }

        // ---- what it carries

        static void Arm(MeshBuilder b, PoleKit kit, PoleArm a, int lod)
        {
            Quaternion turn = Quaternion.AngleAxis(a.Yaw * Mathf.Rad2Deg, Vector3.up); b.At(new Vector3(0f, a.Y, 0f), turn); b.Material(M.Timber); b.Color = Shade(0.9f, 0.3f, 0.6f); b.UvOffset = new Vector2(kit.Variant * 0.31f + a.Z, 0f);
            // Grain runs along the arm: the box is built standing up and laid over.
            var half = new Vector3(PoleKit.ArmHalfHeight, a.Half, PoleKit.ArmHalfDepth); b.Box(new Vector3(0f, 0f, a.Z), half, Quaternion.Euler(0f, 0f, 90f), BoxFaces.All, lod == 0 ? 0.008f : 0f); b.UvOffset = Vector2.zero;
            if (lod < 2)
            {
                b.Material(M.Galvanised); b.Color = Shade(0.85f, 0.35f, 0.3f); float zf = a.Z + Mathf.Sign(a.Z) * (PoleKit.ArmHalfDepth + 0.004f), reach = Mathf.Min(0.72f, a.Half * 0.62f), drop = 0.62f; if (kit.Def.Height < 3f) drop = 0.3f;
                for (int s = -1; s <= 1; s += 2) Strap(b, new Vector3(s * reach, -0.01f, zf), new Vector3(s * 0.02f, -drop, Mathf.Sign(a.Z) * (PowerNet.RadiusAt(kit.Def, a.Y - drop) + 0.006f)), 0.017f, 0.004f);
                if (lod == 0) { b.Cylinder(new Vector3(0f, 0f, zf + Mathf.Sign(a.Z) * 0.03f), new Vector3(0f, 0f, -Mathf.Sign(a.Z) * (PowerNet.RadiusAt(kit.Def, a.Y) + 0.04f)), 0.012f, 0.012f, 6); b.Box(new Vector3(0f, 0f, zf + Mathf.Sign(a.Z) * 0.006f), new Vector3(0.03f, 0.03f, 0.004f)); }
            }
            b.At(Vector3.zero, Quaternion.identity);
        }
        static void Strap(MeshBuilder b, Vector3 p, Vector3 q, float halfWidth, float halfThick)
        {
            Vector3 d = q - p; float len = d.magnitude; b.Box((p + q) * 0.5f, new Vector3(halfWidth, len * 0.5f, halfThick), Quaternion.FromToRotation(Vector3.up, d / Mathf.Max(1e-4f, len)));
        }

        static readonly Vector2[] PinShape = { new Vector2(0.020f, 0f), new Vector2(0.058f, 0.010f), new Vector2(0.062f, 0.022f), new Vector2(0.036f, 0.040f), new Vector2(0.050f, 0.058f), new Vector2(0.052f, 0.070f), new Vector2(0.028f, 0.088f), new Vector2(0.034f, 0.104f), new Vector2(0.034f, 0.114f), new Vector2(0.022f, 0.122f), new Vector2(0.030f, 0.134f), new Vector2(0.018f, 0.146f), new Vector2(0f, 0.148f) };
        /// <summary>Turned body: radius and height pairs along an axis.</summary>
        static void Turned(MeshBuilder b, Vector2[] shape, Vector3 foot, Vector3 axis, float scale, int sides)
        {
            Vector3 x = Vector3.Cross(Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right, axis).normalized, y = Vector3.Cross(axis, x); int first = b.VertexCount, n = shape.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 t = shape[Mathf.Min(i + 1, n - 1)] - shape[Mathf.Max(i - 1, 0)]; for (int s = 0; s <= sides; s++) { float a = s * Mathf.PI * 2f / sides; Vector3 o = x * Mathf.Cos(a) + y * Mathf.Sin(a); b.Vertex(foot + (o * shape[i].x + axis * shape[i].y) * scale, (o * t.y - axis * t.x + o * 1e-4f).normalized, new Vector2(a * 0.05f, shape[i].y)); }
            }
            for (int i = 0; i + 1 < n; i++) for (int s = 0; s < sides; s++) { int k = first + i * (sides + 1) + s, u = k + sides + 1; b.Triangle(k, u + 1, u); b.Triangle(k, k + 1, u + 1); }
        }

        static void Hold(MeshBuilder b, PoleKit kit, in WireHold h, int lod)
        {
            Vector3 d = h.Wire - h.Root; float len = d.magnitude; if (len < 1e-3f) return; d /= len; int sides = lod == 0 ? 12 : lod == 1 ? 6 : 4;
            switch (h.Kind)
            {
                case WireGrip.Pin: case WireGrip.Ridge:
                    if (h.End == 1 && Shared(kit, h)) return; float glass = 0.148f, pin = len - glass + 0.026f;   // the wire lies in the groove just under the head
                    b.Material(M.Galvanised); b.Color = Shade(0.8f, 0.3f, 0.3f); if (lod < 2) { if (h.Kind == WireGrip.Ridge) Strap(b, h.Root + new Vector3(0.085f, -0.28f, 0f), h.Root + new Vector3(0.02f, 0.10f, 0f), 0.02f, 0.006f); b.Cylinder(h.Root - d * (h.Kind == WireGrip.Ridge ? 0.02f : 0.13f), h.Root + d * (pin + 0.02f), 0.010f, 0.010f, lod == 0 ? 8 : 4, false); }
                    b.Material(M.Porcelain); b.Color = Shade(1f, 0.25f, 0.2f); if (lod < 2) Turned(b, PinShape, h.Root + d * pin, d, 1f, sides); else b.Cylinder(h.Root, h.Wire, 0.05f, 0.03f, 4, false);
                    break;
                case WireGrip.Strain:
                    if (len < 0.25f) { b.Material(M.Galvanised); b.Color = Shade(0.8f, 0.3f, 0.3f); b.Cylinder(h.Root - d * 0.04f, h.Wire, 0.012f, 0.008f, lod == 0 ? 6 : 3); break; }
                    b.Material(M.Porcelain); b.Color = Shade(1f, 0.25f, 0.2f); int bells = lod == 0 ? 3 : 1; for (int i = 0; i < 3 && lod < 2; i++) Bell(b, h.Root + d * (0.07f + i * 0.095f), d, sides); if (lod == 2) b.Cylinder(h.Root + d * 0.05f, h.Root + d * 0.34f, 0.05f, 0.05f, 4, false);
                    b.Material(M.Galvanised); b.Color = Shade(0.8f, 0.3f, 0.3f); if (lod < 2) b.Cylinder(h.Root - d * 0.05f, h.Wire + d * 0.10f, 0.011f, 0.009f, bells + 2, false); break;
                case WireGrip.Spool:
                    if (h.End == 1 && Shared(kit, h)) return; b.Material(M.Galvanised); b.Color = Shade(0.8f, 0.3f, 0.3f); if (lod < 2) { Strap(b, h.Root + new Vector3(0f, 0.055f, 0f) - d * 0.03f, h.Wire + new Vector3(0f, 0.055f, 0f) + d * 0.02f, 0.016f, 0.004f); Strap(b, h.Root + new Vector3(0f, -0.055f, 0f) - d * 0.03f, h.Wire + new Vector3(0f, -0.055f, 0f) + d * 0.02f, 0.016f, 0.004f); }
                    b.Material(M.Porcelain); b.Color = Shade(1f, 0.25f, 0.2f); Vector3 c = h.Wire - new Vector3(Mathf.Sign(d.x) * 0.034f, 0f, 0f); if (lod < 2) { b.Cylinder(c + Vector3.down * 0.05f, c + Vector3.down * 0.004f, 0.042f, 0.030f, sides, false); b.Cylinder(c + Vector3.up * 0.004f, c + Vector3.up * 0.05f, 0.030f, 0.042f, sides, false); } break;
                default: if (lod == 2) return; b.Material(M.Galvanised); b.Color = Shade(0.8f, 0.3f, 0.3f); b.Cylinder(h.Root - d * 0.05f, h.Wire, 0.009f, 0.009f, lod == 0 ? 6 : 3); if (lod == 0) b.Box(h.Wire, new Vector3(0.018f, 0.03f, 0.05f), Quaternion.LookRotation(d)); break;
            }
        }
        static bool Shared(PoleKit kit, in WireHold h) { foreach (WireHold o in kit.Holds) if (o.End == 0 && o.Kind == h.Kind && (o.Wire - h.Wire).sqrMagnitude < 0.0025f) return true; return false; }
        static readonly Vector2[] BellShape = { new Vector2(0.022f, -0.045f), new Vector2(0.030f, -0.02f), new Vector2(0.034f, -0.006f), new Vector2(0.076f, 0.004f), new Vector2(0.080f, 0.014f), new Vector2(0.060f, 0.018f), new Vector2(0.030f, 0.016f), new Vector2(0.018f, 0.03f), new Vector2(0.016f, 0.05f) };
        static void Bell(MeshBuilder b, Vector3 at, Vector3 axis, int sides) => Turned(b, BellShape, at, axis, 1f, sides);

        // ---- equipment

        static void Tanks(MeshBuilder b, PoleKit kit, int lod)
        {
            float h = kit.Def.Height, r = PowerNet.RadiusAt(kit.Def, h - 2.3f); int n = kit.Bank && kit.Def.Name != null && kit.Def.Name.Contains("bank") ? 3 : 1;
            for (int i = 0; i < n; i++)
            {
                float yaw = n == 1 ? 90f * kit.TankSide : -90f + 90f * i; Quaternion q = Quaternion.AngleAxis(yaw, Vector3.up); float rad = n == 1 ? 0.235f : 0.27f, tall = n == 1 ? 0.82f : 0.98f; b.At(q * new Vector3(0f, 0f, r + rad + 0.09f) + new Vector3(0f, h - 2.95f, 0f), q); Tank(b, rad, tall, lod); b.At(Vector3.zero, Quaternion.identity);
            }
        }
        /// <summary>Pole-top transformer: rolled steel can, domed lid with its high-voltage bushing, low-voltage lugs, hanger lugs to the pole, pressure plug, rating figures.</summary>
        static void Tank(MeshBuilder b, float r, float h, int lod)
        {
            int sides = lod == 0 ? 22 : lod == 1 ? 12 : 6; b.Material(M.Tank); b.Color = Shade(0.92f, 0.35f, 0.4f); b.Cylinder(Vector3.zero, new Vector3(0f, h, 0f), r, r, sides); if (lod == 2) return;
            b.Cylinder(new Vector3(0f, h - 0.035f, 0f), new Vector3(0f, h + 0.015f, 0f), r + 0.022f, r + 0.022f, sides); b.Cylinder(new Vector3(0f, h + 0.015f, 0f), new Vector3(0f, h + 0.075f, 0f), r + 0.015f, r * 0.35f, sides); b.Cylinder(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.03f, 0f), r + 0.012f, r + 0.012f, sides, false);
            b.Material(M.Galvanised); b.Box(new Vector3(0f, h * 0.78f, -r - 0.05f), new Vector3(0.05f, 0.09f, 0.06f)); b.Box(new Vector3(0f, h * 0.22f, -r - 0.05f), new Vector3(0.05f, 0.05f, 0.06f));
            b.Material(M.Porcelain); b.Color = Shade(1f, 0.25f, 0.2f); int k = lod == 0 ? 12 : 6; for (int i = 0; i < 4; i++) { float y = h + 0.07f + i * 0.055f; b.Cylinder(new Vector3(0.02f, y, 0.02f), new Vector3(0.02f, y + 0.022f, 0.02f), 0.052f, 0.030f, k, false); b.Cylinder(new Vector3(0.02f, y + 0.022f, 0.02f), new Vector3(0.02f, y + 0.055f, 0.02f), 0.026f, 0.026f, k, false); }
            for (int s = -1; s <= 1 && lod == 0; s++) { b.Material(M.Porcelain); b.Cylinder(new Vector3(s * 0.11f, h * 0.70f, r - 0.02f), new Vector3(s * 0.11f, h * 0.70f, r + 0.05f), 0.032f, 0.026f, 8); b.Material(M.Galvanised); b.Cylinder(new Vector3(s * 0.11f, h * 0.70f, r + 0.04f), new Vector3(s * 0.11f, h * 0.70f, r + 0.10f), 0.010f, 0.010f, 6); }
            if (lod > 0) return; b.Material(M.Galvanised); b.Cylinder(new Vector3(0.02f, h + 0.28f, 0.02f), new Vector3(0.02f, h + 0.33f, 0.02f), 0.012f, 0.012f, 6); b.Cylinder(new Vector3(-0.13f, h * 0.88f, r - 0.01f), new Vector3(-0.13f, h * 0.88f, r + 0.03f), 0.014f, 0.014f, 6);
            // Fused cutout beside it, on a bracket to the pole.
            b.Material(M.Galvanised); Vector3 c = new Vector3(0.30f, h + 0.42f, -r - 0.02f); b.Cylinder(c + new Vector3(-0.28f, -0.05f, -0.06f), c, 0.012f, 0.012f, 5); b.Material(M.Porcelain); b.Cylinder(c + new Vector3(0f, -0.16f, 0.02f), c + new Vector3(0f, 0.16f, 0.02f), 0.032f, 0.032f, 8); b.Material(M.Black); b.Cylinder(c + new Vector3(0.05f, -0.17f, 0.09f), c + new Vector3(0.03f, 0.18f, 0.06f), 0.014f, 0.014f, 6);
        }
        /// <summary>Three-phase recloser on a frame, with the control box a lineman can reach, and the conduit between them.</summary>
        static void Recloser(MeshBuilder b, PoleKit kit, int lod)
        {
            float h = kit.Def.Height, r = PowerNet.RadiusAt(kit.Def, h - 2f); b.Material(M.Tank); b.Color = Shade(0.92f, 0.3f, 0.4f); var c = new Vector3(0f, h - 2.35f, r + 0.36f); b.Box(c, new Vector3(0.34f, 0.30f, 0.24f), BoxFaces.All, lod == 0 ? 0.03f : 0f); if (lod == 2) return;
            b.Material(M.Galvanised); b.Box(c + new Vector3(0f, -0.33f, -0.1f), new Vector3(0.38f, 0.03f, 0.30f)); Strap(b, c + new Vector3(-0.3f, -0.34f, 0.1f), new Vector3(-0.05f, h - 3.2f, r), 0.02f, 0.005f); Strap(b, c + new Vector3(0.3f, -0.34f, 0.1f), new Vector3(0.05f, h - 3.2f, r), 0.02f, 0.005f);
            for (int i = 0; i < 6; i++) { float x = -0.22f + 0.22f * (i % 3), z = i < 3 ? 0.12f : -0.12f; Vector3 up = new Vector3(0f, 1f, i < 3 ? 0.35f : -0.35f).normalized, p = c + new Vector3(x, 0.30f, z); b.Material(M.Porcelain); b.Color = Shade(1f, 0.25f, 0.2f); for (int k = 0; k < 4; k++) b.Cylinder(p + up * (k * 0.07f), p + up * (k * 0.07f + 0.05f), 0.05f, 0.028f, lod == 0 ? 10 : 5, false); }
            b.Material(M.Tank); b.Color = Shade(0.92f, 0.3f, 0.4f); b.Box(new Vector3(0f, 1.75f, r + 0.17f), new Vector3(0.24f, 0.36f, 0.15f), BoxFaces.All, lod == 0 ? 0.015f : 0f); b.Material(M.Galvanised); b.Cylinder(new Vector3(0.12f, 2.1f, r + 0.03f), new Vector3(0.12f, h - 2.7f, r * 0.9f + 0.03f), 0.02f, 0.02f, lod == 0 ? 8 : 4, false);
        }

        /// <summary>Small things seen from beside the pole: ground wire, number tag, inspection nail, guard on the guy side.</summary>
        static void Hardware(MeshBuilder b, PoleKit kit, float from, float to)
        {
            float h = kit.Def.Height, a = kit.Variant * 1.3f + 0.6f, top = Mathf.Min(h - 1.6f, to), low = Mathf.Max(0f, from); b.Material(M.Copper); b.Color = Shade(0.9f, 0.4f, 0.2f); var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); Vector3 last = Vector3.zero;
            for (int i = 0; i <= 5; i++) { float y = Mathf.Lerp(low, top, i / 5f); Vector3 c = Axis(kit, y), p = new Vector3(c.x, y, c.z) + o * (PowerNet.RadiusAt(kit.Def, y) * (y < 0.5f ? 1.05f : 1f) + 0.002f); if (i > 0 && top > low + 0.2f) b.Cylinder(last, p, 0.006f, 0.006f, 4, false); last = p; }
            if (from > 1.5f || to < 2f) return; b.Material(M.Galvanised); b.Color = Shade(1f, 0.3f, 0.2f); float r = PowerNet.RadiusAt(kit.Def, 1.9f) + 0.004f; b.Box(new Vector3(0f, 1.9f, 0f) + Axis(kit, 1.9f) + Vector3.forward * r, new Vector3(0.045f, 0.03f, 0.002f)); b.Box(new Vector3(0f, 1.78f, 0f) + Axis(kit, 1.78f) + Vector3.forward * r, new Vector3(0.02f, 0.02f, 0.002f));
        }

        /// <summary>Earth heaved up where a pole has gone over at the root: a low broken ring, deeper on the side it left.</summary>
        public static MeshBuilder Heave(uint seed)
        {
            var b = new MeshBuilder(); _seed = seed; _draw = 0; b.Material(M.Soil); int n = 14; b.Color = Shade(0.75f, 0.6f, 0.6f); int rings = 4, first = b.VertexCount; float[] rr = { 0.10f, 0.32f, 0.55f, 0.95f }, yy = { -0.18f, 0.13f, 0.10f, -0.06f };
            for (int r = 0; r < rings; r++) for (int s = 0; s <= n; s++) { float a = s % n * Mathf.PI * 2f / n, j = 1f + 0.28f * (SimRandom.Value01(seed, (uint)(r * 31 + s % n)) - 0.5f), y = yy[r] * (0.5f + SimRandom.Value01(seed, (uint)(400 + r * 31 + s % n))); var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); b.Vertex(o * (rr[r] * j) + Vector3.up * y, (Vector3.up + o * (r < 2 ? -0.5f : 0.6f)).normalized, new Vector2(o.x, o.z) * rr[r] * j); }
            for (int r = 0; r + 1 < rings; r++) for (int s = 0; s < n; s++) { int k = first + r * (n + 1) + s, u = k + n + 1; b.Triangle(k, u + 1, u); b.Triangle(k, k + 1, u + 1); } return b;
        }
    }
}
