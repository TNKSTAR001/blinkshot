using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// A plain car in code for definitions whose model file is not in the build: right size, right stance, doors that open, glass that breaks, wheels that turn, under the same node names as the real models. It
    /// is what stands in the yard until the asset arrives, never something to be proud of.
    /// </summary>
    internal static class VehicleStandIn
    {
        /// <summary>Lines of a body seen from the side, metres from the origin.</summary>
        struct Lines { public float Front, Rear, Cowl, WindTop, RoofRear, BackFoot, Sill, Belt, HoodFront, HoodBack, Roof, Deck, Half, DoorSplit, DoorRear; public bool Pickup; }
        static readonly Dictionary<string, ModelAsset> Made = new Dictionary<string, ModelAsset>(StringComparer.Ordinal);
        /// <summary>Lets a lab compare a model with its stand-in.</summary>
        public static string Forced; public static bool Prefer(string model) => Forced == model;

        sealed class Builder { public readonly List<ModelNode> Nodes = new List<ModelNode>(); public readonly List<ModelMesh> Meshes = new List<ModelMesh>(); public Lines L; public float R; }

        public static ModelAsset For(VehicleDef d)
        {
            if (Made.TryGetValue(d.Model, out ModelAsset a) && a.Meshes.Length > 0 && a.Meshes[0].Mesh != null) return a; var b = new Builder { L = Draw(d), R = d.Wheels[0].Radius }; Body(b, d); Wheels(b, d); Cab(b, d); var roots = new List<int>(); for (int i = 0; i < b.Nodes.Count; i++) if (b.Nodes[i].Parent < 0) roots.Add(i);
            return Made[d.Model] = new ModelAsset { Name = "standin_" + d.Model, Nodes = b.Nodes.ToArray(), Roots = roots.ToArray(), Meshes = b.Meshes.ToArray(), Skins = Array.Empty<ModelSkin>() };
        }

        static Lines Draw(VehicleDef d)
        {
            float f = Mathf.Max(d.Wheels[0].HubLocal.Z + 0.85f, d.Length * 0.5f + 0.02f), r = f - d.Length; bool pickup = d.Model.StartsWith("harrow") || (d.Class ?? "").IndexOf("ickup", StringComparison.Ordinal) >= 0; float h = d.Height, front = d.Wheels[0].HubLocal.Z;
            if (pickup) return new Lines { Front = f, Rear = r, Cowl = front - 0.55f, WindTop = front - 1.30f, RoofRear = -0.95f, BackFoot = -1.08f, Sill = 0.50f, Belt = h * 0.69f, HoodFront = h * 0.60f, HoodBack = h * 0.68f, Roof = h * 0.99f, Deck = h * 0.71f, Half = d.Width * 0.5f, DoorSplit = 0.09f, DoorRear = -0.88f, Pickup = true };
            bool box = h > 1.75f; return new Lines { Front = f, Rear = r, Cowl = front - 0.42f, WindTop = front - (box ? 0.95f : 1.20f), RoofRear = box ? r + 0.35f : -0.95f, BackFoot = box ? r + 0.16f : -1.62f, Sill = box ? 0.45f : 0.27f, Belt = h * (box ? 0.58f : 0.645f), HoodFront = h * (box ? 0.52f : 0.50f), HoodBack = h * (box ? 0.60f : 0.655f), Roof = h * 0.99f, Deck = h * (box ? 0.58f : 0.665f), Half = d.Width * 0.5f, DoorSplit = -0.02f, DoorRear = box ? -1.05f : -0.98f };
        }

        static int Node(Builder b, string name, Vector3 pivot, int parent, Action<MeshBuilder> draw)
        {
            Vector3 origin = pivot; var node = new ModelNode { Name = name, Parent = parent, Position = pivot - Pivot(b, parent) }; b.Nodes.Add(node); if (draw == null) return b.Nodes.Count - 1; var m = new MeshBuilder { Position = -origin, Color = new Color32(255, 60, 30, 255) }; draw(m); if (m.Empty) return b.Nodes.Count - 1;
            node.Mesh = b.Meshes.Count; b.Meshes.Add(new ModelMesh { Name = name, Mesh = m.ToMesh(name), Materials = m.Materials }); return b.Nodes.Count - 1;
        }
        static Vector3 Pivot(Builder b, int node) { Vector3 p = Vector3.zero; for (; node >= 0; node = b.Nodes[node].Parent) p += b.Nodes[node].Position; return p; }

        /// <summary>Half width of the body at a height and a place along it: tucked in at the sill, fullest at the hub line, leaning in above the belt, narrowed at both ends.</summary>
        static float Side(in Lines l, float y, float z)
        {
            float w = l.Half, low = Mathf.Max(0f, l.Sill + 0.18f - y), mid = y - (l.Sill + l.Belt) * 0.5f, up = Mathf.Max(0f, y - l.Belt), end = Mathf.Max(0f, Mathf.Abs(z - (l.Front + l.Rear) * 0.5f) / ((l.Front - l.Rear) * 0.5f) - 0.62f); return w - low * low * 1.3f - mid * mid * 0.13f - up * 0.36f - up * up * 0.10f - end * end * 0.62f;
        }
        /// <summary>A piece of the side between two lines, with the arch cut out of its lower edge.</summary>
        static void Skin(MeshBuilder m, Lines l, float side, float z0, float z1, Func<float, float> low, Func<float, float> high, float proud, int nz = 12, int ny = 7)
        {
            var p = new int[nz + 1, ny + 1]; Vector3 At(float y, float z) => new Vector3(side * (Side(in l, y, z) + proud), y, z);
            for (int i = 0; i <= nz; i++) for (int k = 0; k <= ny; k++) { float z = Mathf.Lerp(z0, z1, i / (float)nz), y = Mathf.Lerp(low(z), high(z), k / (float)ny); Vector3 q = At(y, z), n = Vector3.Cross(At(y + 0.01f, z) - q, At(y, z + 0.01f) - q) * side; float dirt = Mathf.Clamp01((l.Belt - y) / (l.Belt - l.Sill)); m.Color = new Color32(255, (byte)(40 + 200 * dirt * dirt), 30, 255); p[i, k] = m.Vertex(q, n.normalized, new Vector2(z, y)); }
            for (int i = 0; i < nz; i++) for (int k = 0; k < ny; k++) { if (side > 0f) { m.Triangle(p[i, k], p[i + 1, k + 1], p[i, k + 1]); m.Triangle(p[i, k], p[i + 1, k], p[i + 1, k + 1]); } else { m.Triangle(p[i, k], p[i, k + 1], p[i + 1, k + 1]); m.Triangle(p[i, k], p[i + 1, k + 1], p[i + 1, k]); } } m.Color = new Color32(255, 60, 30, 255);
        }
        /// <summary>A sheet over x and z, seen from above.</summary>
        static void Top(MeshBuilder m, float z0, float z1, Func<float, float> half, Func<float, float, float> y, int nx = 10, int nz = 10)
        {
            var p = new int[nx + 1, nz + 1]; for (int i = 0; i <= nx; i++) for (int k = 0; k <= nz; k++) { float z = Mathf.Lerp(z0, z1, k / (float)nz), x = Mathf.Lerp(-1f, 1f, i / (float)nx) * half(z); Vector3 n = new Vector3(y(x - 0.01f, z) - y(x + 0.01f, z), 0.02f, y(x, z - 0.01f) - y(x, z + 0.01f)); p[i, k] = m.Vertex(new Vector3(x, y(x, z), z), n.normalized, new Vector2(x, z)); }
            for (int i = 0; i < nx; i++) for (int k = 0; k < nz; k++) { bool up = z1 > z0; int a = p[i, k], b = p[i, k + 1], c = p[i + 1, k + 1], e = p[i + 1, k]; if (up) { m.Triangle(a, b, c); m.Triangle(a, c, e); } else { m.Triangle(a, c, b); m.Triangle(a, e, c); } }
        }
        static void Pane(MeshBuilder m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { m.Material("veh_glass"); m.Quad(a, b, c, d); }

        static void Body(Builder b, VehicleDef d)
        {
            Lines l = b.L; float arch = b.R + 0.09f, zf = d.Wheels[0].HubLocal.Z, zr = d.Wheels[d.Wheels.Length - 1].HubLocal.Z, hub = d.Wheels[0].HubLocal.Y; const string P = "veh_paint", T = "veh_trim", G = "veh_dark";
            Func<float, float> low = z => { float y = l.Sill, a = Mathf.Abs(z - zf) < Mathf.Abs(z - zr) ? z - zf : z - zr; return Mathf.Abs(a) < arch ? Mathf.Max(y, hub + Mathf.Sqrt(arch * arch - a * a)) : y; };
            Func<float, float> hoodEdge = z => Mathf.Lerp(l.HoodBack, l.HoodFront, Mathf.Clamp01((z - l.Cowl) / (l.Front - l.Cowl))) - 0.04f; Func<float, float> belt = z => l.Belt; float doorTop = l.Belt - 0.004f, hinge = l.Cowl - 0.07f; Func<float, float, float> hoodY = (x, z) => { float t = Mathf.Clamp01((z - l.Cowl) / (l.Front - l.Cowl)); return Mathf.Lerp(l.HoodBack, l.HoodFront, t * t * 0.7f + t * 0.3f) - 0.05f * x * x - 0.10f * Mathf.Max(0f, t - 0.93f) * 10f * 0.4f; };
            Func<float, float> roofHalf = z => Side(in l, l.Roof - 0.05f, z) - 0.01f; Func<float, float, float> roofY = (x, z) => l.Roof - 0.055f * x * x - 0.05f * Mathf.Pow(Mathf.Abs((z - (l.WindTop + l.RoofRear) * 0.5f) / (0.5f * (l.WindTop - l.RoofRear))), 3f);
            int cab = Node(b, "cab", Vector3.zero, -1, m =>
            {
                m.Material(P); for (int s = -1; s <= 1; s += 2) { Skin(m, l, s, l.Rear * 0f + l.BackFoot + (l.Pickup ? 0f : 0f), l.DoorRear, low, belt, 0f, 8); Skin(m, l, s, l.BackFoot, hinge, z => l.Sill - 0.12f, z => l.Sill + 0.03f, -0.02f, 8, 2); }
                // Posts between the panes, floor and firewall.
                for (int s = -1; s <= 1; s += 2) { Post(m, l, s, l.Cowl, l.Belt, l.WindTop, l.Roof - 0.05f, 0.035f); Post(m, l, s, l.DoorSplit, l.Belt, l.DoorSplit - 0.03f, l.Roof - 0.05f, 0.04f); Post(m, l, s, l.BackFoot, l.Belt, l.RoofRear, l.Roof - 0.05f, l.Pickup ? 0.10f : 0.05f); }
                m.Material(G); m.Box(new Vector3(0f, l.Sill, (l.Front + l.Rear) * 0.5f), new Vector3(l.Half - 0.10f, 0.05f, (l.Front - l.Rear) * 0.5f - 0.12f)); m.Box(new Vector3(0f, (l.Sill + l.HoodBack) * 0.5f, l.Cowl + 0.02f), new Vector3(l.Half - 0.12f, (l.HoodBack - l.Sill) * 0.5f - 0.02f, 0.02f)); if (l.Pickup) { m.Material(P); m.Box(new Vector3(0f, (l.Sill + l.Belt) * 0.5f, l.BackFoot), new Vector3(l.Half - 0.05f, (l.Belt - l.Sill) * 0.5f, 0.02f)); }
                m.Material(T); m.Box(new Vector3(0f, l.HoodBack - 0.015f, l.Cowl + 0.05f), new Vector3(l.Half - 0.14f, 0.012f, 0.09f), BoxFaces.All, 0.006f);
            });
            Node(b, "roof", new Vector3(0f, l.Roof, 0f), cab, m => { m.Material(P); Top(m, l.RoofRear, l.WindTop, roofHalf, roofY); m.Material("veh_headliner"); Top(m, l.WindTop, l.RoofRear, z => roofHalf(z) - 0.02f, (x, z) => roofY(x, z) - 0.03f, 4, 4); });
            float wx = l.Half - 0.10f, tx = Side(in l, l.Roof - 0.06f, l.WindTop) - 0.05f; Node(b, "glass_windshield", new Vector3(0f, l.HoodBack, l.Cowl), cab, m => Pane(m, new Vector3(wx, l.HoodBack + 0.01f, l.Cowl), new Vector3(tx, l.Roof - 0.06f, l.WindTop), new Vector3(-tx, l.Roof - 0.06f, l.WindTop), new Vector3(-wx, l.HoodBack + 0.01f, l.Cowl)));
            float bx = l.Half - 0.13f, by = l.Pickup ? l.Belt : l.Deck; Node(b, "glass_rear", new Vector3(0f, by, l.BackFoot), cab, m => Pane(m, new Vector3(-bx, by + 0.02f, l.BackFoot), new Vector3(-tx, l.Roof - 0.07f, l.RoofRear), new Vector3(tx, l.Roof - 0.07f, l.RoofRear), new Vector3(bx, by + 0.02f, l.BackFoot)));
            Node(b, "hood", new Vector3(0f, l.HoodBack, l.Cowl), -1, m => { m.Material(P); Top(m, l.Cowl + 0.04f, l.Front - 0.05f, z => Side(in l, l.HoodFront - 0.1f, z) - 0.05f, hoodY); });
            for (int s = -1; s <= 1; s += 2)
            {
                float sd = s; string c = s < 0 ? "l" : "r"; Node(b, "fender_" + c, new Vector3(sd * l.Half, l.Belt, l.Cowl), -1, m => { m.Material(P); Skin(m, l, sd, hinge, l.Front - 0.05f, low, hoodEdge, 0f, 16); m.Material(G); m.Box(new Vector3(sd * (l.Half - 0.26f), 0.72f, zf), new Vector3(0.02f, 0.26f, arch)); });
                Door(b, l, sd, "f" + c, hinge, l.DoorSplit, doorTop, true); Door(b, l, sd, "r" + c, l.DoorSplit, l.DoorRear, doorTop, false, low);
                int head = Node(b, "headlamp_" + c, new Vector3(sd * (l.Half - 0.28f), l.HoodFront - 0.13f, l.Front - 0.10f), -1, m => { m.Material("veh_reflector"); m.Box(new Vector3(sd * (l.Half - 0.28f), l.HoodFront - 0.13f, l.Front - 0.11f), new Vector3(0.12f, 0.065f, 0.02f)); m.Material("veh_bulb"); m.Cylinder(new Vector3(sd * (l.Half - 0.28f), l.HoodFront - 0.13f, l.Front - 0.09f), new Vector3(sd * (l.Half - 0.28f), l.HoodFront - 0.13f, l.Front - 0.06f), 0.012f, 0.012f, 8); });
                Node(b, "lens_head_" + c, new Vector3(sd * (l.Half - 0.28f), l.HoodFront - 0.13f, l.Front - 0.04f), head, m => { m.Material("veh_lens_clear"); m.Box(new Vector3(sd * (l.Half - 0.28f), l.HoodFront - 0.13f, l.Front - 0.05f), new Vector3(0.13f, 0.075f, 0.012f), BoxFaces.All, 0.008f); }); Node(b, "lens_turn_f" + c, new Vector3(sd * (l.Half - 0.10f), l.HoodFront - 0.13f, l.Front - 0.09f), head, m => { m.Material("veh_lens_amber"); m.Box(new Vector3(sd * (l.Half - 0.10f), l.HoodFront - 0.13f, l.Front - 0.10f), new Vector3(0.045f, 0.075f, 0.03f), BoxFaces.All, 0.012f); });
                float ty = l.Deck - 0.20f, tz = l.Rear + 0.05f; int tail = Node(b, "taillamp_" + c, new Vector3(sd * (l.Half - 0.13f), ty, tz), -1, m => { m.Material(T); m.Box(new Vector3(sd * (l.Half - 0.13f), ty, tz + 0.02f), new Vector3(0.09f, 0.17f, 0.02f)); }); Node(b, "lens_brake_" + c, new Vector3(sd * (l.Half - 0.13f), ty + 0.06f, tz), tail, m => { m.Material("veh_lens_red"); m.Box(new Vector3(sd * (l.Half - 0.13f), ty + 0.06f, tz - 0.01f), new Vector3(0.085f, 0.10f, 0.014f), BoxFaces.All, 0.008f); });
                Node(b, "lens_turn_r" + c, new Vector3(sd * (l.Half - 0.13f), ty - 0.08f, tz), tail, m => { m.Material("veh_lens_amber"); m.Box(new Vector3(sd * (l.Half - 0.13f), ty - 0.08f, tz - 0.01f), new Vector3(0.085f, 0.03f, 0.014f), BoxFaces.All, 0.008f); }); Node(b, "lens_reverse_" + c, new Vector3(sd * (l.Half - 0.13f), ty - 0.14f, tz), tail, m => { m.Material("veh_lens_clear"); m.Box(new Vector3(sd * (l.Half - 0.13f), ty - 0.14f, tz - 0.01f), new Vector3(0.085f, 0.025f, 0.014f), BoxFaces.All, 0.008f); });
            }
            Node(b, "bed", new Vector3(0f, l.Deck, l.BackFoot), -1, m =>
            {
                m.Material(P); for (int s = -1; s <= 1; s += 2) Skin(m, l, s, l.Rear + 0.06f, l.BackFoot - (l.Pickup ? 0.03f : 0f), low, z => l.Pickup ? l.Deck : Mathf.Min(l.Belt, l.Deck - 0.02f), 0f, 18); if (!l.Pickup) { Top(m, l.Rear + 0.10f, l.BackFoot + 0.02f, z => Side(in l, l.Deck - 0.04f, z) - 0.03f, (x, z) => l.Deck - 0.04f * x * x - 0.05f * Mathf.Clamp01((l.Rear + 0.35f - z) * 3f)); m.Box(new Vector3(0f, (l.Sill + l.Deck) * 0.5f - 0.03f, l.Rear + 0.09f), new Vector3(l.Half - 0.10f, (l.Deck - l.Sill) * 0.5f - 0.04f, 0.02f), BoxFaces.All, 0.015f); }
                else { m.Material(T); m.Box(new Vector3(0f, 0.80f, (l.Rear + l.BackFoot) * 0.5f), new Vector3(l.Half - 0.22f, 0.02f, (l.BackFoot - l.Rear) * 0.5f - 0.05f)); for (int s = -1; s <= 1; s += 2) m.Box(new Vector3(s * (l.Half - 0.14f), (0.80f + l.Deck) * 0.5f, (l.Rear + l.BackFoot) * 0.5f), new Vector3(0.05f, (l.Deck - 0.80f) * 0.5f, (l.BackFoot - l.Rear) * 0.5f - 0.05f), BoxFaces.All, 0.01f); } m.Material(G); for (int s = -1; s <= 1; s += 2) m.Box(new Vector3(s * (l.Half - 0.26f), 0.70f, zr), new Vector3(0.02f, 0.24f, arch));
            });
            if (l.Pickup) Node(b, "tailgate", new Vector3(0f, 0.82f, l.Rear + 0.03f), -1, m => { m.Material(P); m.Box(new Vector3(0f, (0.82f + l.Deck) * 0.5f, l.Rear + 0.05f), new Vector3(l.Half - 0.24f, (l.Deck - 0.82f) * 0.5f, 0.022f), BoxFaces.All, 0.012f); });
            Node(b, "bumper_f", new Vector3(0f, l.Sill + 0.05f, l.Front), -1, m => { m.Material(l.Pickup ? "veh_chrome" : P); m.Box(new Vector3(0f, l.Sill + 0.07f, l.Front - 0.03f), new Vector3(l.Half - 0.06f, 0.11f, 0.07f), BoxFaces.All, 0.03f); m.Material(T); m.Box(new Vector3(0f, l.HoodFront - 0.13f, l.Front - 0.10f), new Vector3(l.Half - 0.44f, 0.08f, 0.02f)); m.Box(new Vector3(0f, l.Sill + 0.20f, l.Front - 0.13f), new Vector3(l.Half - 0.14f, 0.12f, 0.02f)); });
            Node(b, "bumper_r", new Vector3(0f, l.Sill + 0.05f, l.Rear), -1, m => { m.Material(l.Pickup ? "veh_chrome" : P); m.Box(new Vector3(0f, l.Sill + 0.07f, l.Rear + 0.03f), new Vector3(l.Half - 0.06f, 0.11f, 0.07f), BoxFaces.All, 0.03f); });
        }

        static void Post(MeshBuilder m, Lines l, float s, float z0, float y0, float z1, float y1, float w)
        {
            Vector3 a = new Vector3(s * (Side(in l, y0, z0) - 0.02f), y0, z0), c = new Vector3(s * (Side(in l, y1, z1) - 0.02f), y1, z1); m.Material("veh_paint"); Vector3 d = c - a; m.Box((a + c) * 0.5f, new Vector3(0.022f, d.magnitude * 0.5f, w), Quaternion.FromToRotation(Vector3.up, d.normalized), BoxFaces.All, 0.01f);
        }

        static void Door(Builder b, Lines l, float s, string at, float z0, float z1, float top, bool front, Func<float, float> low = null)
        {
            low = low ?? (z => l.Sill + 0.02f); Func<float, float> bottom = z => Mathf.Max(l.Sill + 0.02f, low(z)); int door = Node(b, "door_" + at, new Vector3(s * (l.Half - 0.05f), l.Belt - 0.15f, z0), -1, m =>
            {
                m.Material("veh_paint"); Skin(m, l, s, z1 + 0.006f, z0 - 0.006f, bottom, z => top, 0.003f, 10); m.Material("veh_plastic"); Skin(m, l, -s, z1 + 0.02f, z0 - 0.02f, bottom, z => top, 0f, 6, 3); Inner(m, l, s, z0, z1, bottom, top); m.Material("veh_trim"); m.Box(new Vector3(s * (Side(in l, top - 0.12f, z1 + 0.13f) + 0.012f), top - 0.12f, z1 + 0.13f), new Vector3(0.012f, 0.014f, 0.055f), BoxFaces.All, 0.006f);
            });
            float yt = l.Roof - 0.09f, za = z0, zb = z1 - 0.02f, zt = front ? Mathf.Lerp(l.Cowl, l.WindTop, 0.92f) - 0.10f : l.DoorSplit - 0.05f, zu = front ? z1 + 0.03f : l.RoofRear + 0.12f; Vector3 G(float y, float z) => new Vector3(s * (Side(in l, y, z) - 0.015f), y, z);
            Node(b, "glass_" + at, new Vector3(s * (l.Half - 0.05f), l.Belt, z0), door, m => { if (s > 0f) Pane(m, G(l.Belt, zb + 0.03f), G(yt, zu), G(yt, zt), G(l.Belt, za - 0.02f)); else Pane(m, G(l.Belt, za - 0.02f), G(yt, zt), G(yt, zu), G(l.Belt, zb + 0.03f)); }); if (!front) return;
            string c = at.Substring(1); Vector3 foot = new Vector3(s * (l.Half - 0.04f), l.Belt + 0.03f, z0 - 0.18f), head = foot + new Vector3(s * 0.17f, 0.10f, -0.02f); int mirror = Node(b, "mirror_" + c, foot, door, m => { m.Material("veh_trim"); m.Cylinder(foot, head, 0.018f, 0.018f, 8); m.Box(head + new Vector3(0f, 0.02f, 0.03f), new Vector3(0.10f, 0.085f, 0.045f), BoxFaces.All, 0.03f); });
            Node(b, "mirror_glass_" + c, head + new Vector3(0f, 0.02f, -0.017f), mirror, m => { m.Material("veh_mirror"); Vector3 q = head + new Vector3(0f, 0.02f, -0.018f); int i = m.Vertex(q + new Vector3(-0.088f, -0.07f, 0f), Vector3.back, new Vector2(0f, 0f)); m.Vertex(q + new Vector3(-0.088f, 0.07f, 0f), Vector3.back, new Vector2(0f, 1f)); m.Vertex(q + new Vector3(0.088f, 0.07f, 0f), Vector3.back, new Vector2(1f, 1f)); m.Vertex(q + new Vector3(0.088f, -0.07f, 0f), Vector3.back, new Vector2(1f, 0f)); m.Triangle(i, i + 1, i + 2); m.Triangle(i, i + 2, i + 3); });
        }
        /// <summary>The trim side of a door, facing the cab.</summary>
        static void Inner(MeshBuilder m, Lines l, float s, float z0, float z1, Func<float, float> low, float top)
        {
            const int n = 6; m.Material("veh_plastic"); for (int i = 0; i < n; i++) { float a = Mathf.Lerp(z1 + 0.02f, z0 - 0.02f, i / (float)n), c = Mathf.Lerp(z1 + 0.02f, z0 - 0.02f, (i + 1f) / n); Vector3 P(float y, float z) => new Vector3(s * (Side(in l, y, z) - 0.07f), y, z); if (s > 0f) m.Quad(P(low(c), c), P(top, c), P(top, a), P(low(a), a)); else m.Quad(P(low(a), a), P(top, a), P(top, c), P(low(c), c)); }
        }

        static void Wheels(Builder b, VehicleDef d)
        {
            for (int i = 0; i < 4 && i < d.Wheels.Length; i++)
            {
                WheelDef w = d.Wheels[i]; Vector3 h = Conv.V(w.HubLocal); float s = h.x < 0f ? -1f : 1f, half = w.Width * 0.5f, r = w.Radius, rim = r * 0.60f;
                Node(b, "wheel_" + VehicleParts.Corner[i], h, -1, m =>
                {
                    Vector3 X(float x, float y, float a) => h + new Vector3(s * x, y * Mathf.Cos(a), y * Mathf.Sin(a)); const int n = 40; Vector2[] prof = { new Vector2(half * 0.70f, rim), new Vector2(half, rim + 0.03f), new Vector2(half * 1.03f, (rim + r) * 0.5f), new Vector2(half * 0.90f, r - 0.012f), new Vector2(half * 0.72f, r), new Vector2(-half * 0.72f, r), new Vector2(-half * 0.9f, r - 0.012f), new Vector2(-half, rim) }; Ring(m, "veh_tyre", prof, h, s, n);
                    Ring(m, "veh_alloy", new[] { new Vector2(half * 0.30f, 0.0001f), new Vector2(half * 0.30f, rim * 0.28f), new Vector2(half * 0.05f, rim * 0.38f), new Vector2(half * 0.10f, rim * 0.90f), new Vector2(half * 0.72f, rim * 0.93f), new Vector2(half * 0.74f, rim * 1.0f) }, h, s, n); m.Material("veh_dark"); for (int k = 0; k < 5; k++) { float a = k * Mathf.PI * 0.4f; m.Cylinder(X(half * 0.085f, rim * 0.64f, a), X(half * 0.105f, rim * 0.64f, a), rim * 0.17f, rim * 0.17f, 12); }
                });
            }
        }
        static void Ring(MeshBuilder m, string material, Vector2[] p, Vector3 c, float s, int n)
        {
            m.Material(material); for (int k = 0; k + 1 < p.Length; k++)
            {
                Vector2 e = p[k + 1] - p[k], nn = new Vector2(e.y, -e.x).normalized; if (nn.sqrMagnitude < 0.5f) continue; int f = m.VertexCount; for (int i = 0; i <= n; i++) { float a = i * 2f * Mathf.PI / n, cs = Mathf.Cos(a), sn = Mathf.Sin(a); for (int j = 0; j < 2; j++) { Vector2 q = p[k + j]; m.Vertex(c + new Vector3(s * q.x, q.y * cs, q.y * sn), new Vector3(s * nn.x, nn.y * cs, nn.y * sn), new Vector2(a * 0.4f, q.x + q.y)); } }
                for (int i = 0; i < n; i++) { int a = f + i * 2; if (s > 0f) { m.Triangle(a, a + 1, a + 3); m.Triangle(a, a + 3, a + 2); } else { m.Triangle(a, a + 3, a + 1); m.Triangle(a, a + 2, a + 3); } }
            }
        }

        static void Cab(Builder b, VehicleDef d)
        {
            Lines l = b.L; int inside = Node(b, "interior", Vector3.zero, -1, null); float hip = d.Seats.Length > 0 ? d.Seats[0].HipLocal.Y : l.Sill + 0.3f, eyeZ = d.Seats.Length > 0 ? d.Seats[0].EyeLocal.Z : 0.1f, x = d.Seats.Length > 0 ? d.Seats[0].EyeLocal.X : -0.4f, dash = l.HoodBack - 0.10f;
            Node(b, "dash", new Vector3(0f, dash, eyeZ + 0.62f), inside, m => { m.Material("veh_dash"); m.Box(new Vector3(0f, dash - 0.12f, (eyeZ + 0.66f + l.Cowl) * 0.5f), new Vector3(l.Half - 0.13f, 0.12f, Mathf.Max(0.08f, (l.Cowl - eyeZ - 0.66f) * 0.5f)), BoxFaces.All, 0.05f); m.Box(new Vector3(x, dash + 0.03f, eyeZ + 0.64f), new Vector3(0.20f, 0.05f, 0.08f), BoxFaces.All, 0.03f); m.Material("veh_gauge"); m.Quad(new Vector3(x - 0.17f, dash - 0.05f, eyeZ + 0.555f), new Vector3(x - 0.17f, dash + 0.055f, eyeZ + 0.557f), new Vector3(x + 0.17f, dash + 0.055f, eyeZ + 0.557f), new Vector3(x + 0.17f, dash - 0.05f, eyeZ + 0.555f)); });
            for (int i = 0; i < d.Seats.Length; i++) { Vector3 h = Conv.V(d.Seats[i].HipLocal); Node(b, "seat_" + i, h, inside, m => { m.Material("veh_seat"); m.Box(h + new Vector3(0f, -0.13f, 0.12f), new Vector3(0.24f, 0.07f, 0.26f), BoxFaces.All, 0.04f); m.Box(h + new Vector3(0f, 0.24f, -0.19f), new Vector3(0.23f, 0.33f, 0.06f), Quaternion.Euler(-14f, 0f, 0f), BoxFaces.All, 0.04f); m.Box(h + new Vector3(0f, 0.63f, -0.30f), new Vector3(0.13f, 0.08f, 0.04f), BoxFaces.All, 0.03f); }); }
            Vector3 hub = new Vector3(x, dash - 0.03f, eyeZ + 0.38f); int wheel = Node(b, "steering_wheel", hub, inside, m => { m.Position = Vector3.zero; m.Rotation = Quaternion.identity; var path = new Vector3[33]; for (int i = 0; i < 33; i++) { float a = i * Mathf.PI / 16f; path[i] = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * 0.185f; } var o = new Vector2[8]; for (int i = 0; i < 8; i++) { float a = -i * Mathf.PI / 4f; o[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.014f; } m.Material("veh_wrap"); m.Sweep(o, true, path, Vector3.forward, true); m.Material("veh_dash"); m.Box(Vector3.zero, new Vector3(0.07f, 0.055f, 0.025f), BoxFaces.All, 0.02f); m.Box(Vector3.zero, new Vector3(0.18f, 0.016f, 0.008f), BoxFaces.All, 0.006f); m.Box(new Vector3(0f, -0.09f, 0f), new Vector3(0.016f, 0.09f, 0.008f), BoxFaces.All, 0.006f); });
            b.Nodes[wheel].Rotation = Quaternion.Euler(24f, 0f, 0f);
        }
    }
}
