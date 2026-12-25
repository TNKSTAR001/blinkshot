using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// How each style is actually put together: studs and plates, truss chords and webs, sashes and glass, lattice and rivet plates. Purely
    /// descriptive and deterministic, so mesh builders, exporters and tests agree on what a component looks like. Nothing in the
    /// simulation depends on it; collision and loads use the component's box.
    /// Pieces that meet in one plane are mitred or given slightly different thickness, so no two visible faces coincide.
    /// </summary>
    public static class ComponentShapes
    {
        const float S = 0.038f; // dressed thickness of two-by lumber

        /// <param name="fine">False merges boards, courses and hardware into single slabs for distant use.</param>
        public static void Build(ComponentDef c, ComponentShape o, bool fine = true)
        {
            o.Clear(); o.Material = c.Material; var st = new ComponentStyle(c.Style); Vec3 h = c.HalfExtents; bool poly = st.GetOutline(o.Panel);
            if (!poly) { o.Panel.Clear(); o.Panel.Add(new Vec2(-h.X, -h.Y)); o.Panel.Add(new Vec2(h.X, -h.Y)); o.Panel.Add(new Vec2(h.X, h.Y)); o.Panel.Add(new Vec2(-h.X, h.Y)); }
            switch (st.Name)
            {
                case "stud-wall": case "stud-wall-header": case "stud-wall-cripple": case "stud-gable": StudWall(o, st, h, fine); break;
                case "interior-wall": InteriorWall(o, h, fine); break;
                case "lap-siding": case "clapboard": Courses(o, h, st.Get("exposure", 0.1f), st.Get("back", 0f), st.Is("clapboard") ? 0.009f : 0.004f, fine); break;
                case "shingles": case "shingles-architectural": Courses(o, h, 0.14f, 0f, 0.005f, fine); break;
                case "plank-board": case "plank-deck": Planks(o, h, st.Get("board", 0.184f), fine); break;
                case "corrugated": Corrugated(o, h, st.Get("pitch", 0.23f), st.Get("flat", 0.55f), fine); break;
                case "ridge-vent": case "ridge-cap": RidgeCap(o, h, st.Get("pitch", 0.4f), st.Get("thick", 0.012f)); break;
                case "window-double-hung": case "window-slider": case "window-picture": case "window-storefront": case "window-industrial": Window(o, st, h, fine); break;
                case "door-panel": PanelDoor(o, st, h, fine); break;
                case "door-glass-slider": case "door-storefront": GlassDoor(o, st, h); break;
                case "garage-sectional": Sectional(o, st, h, fine); break;
                case "door-sliding-barn": BarnDoor(o, st, h, fine); break;
                case "door-bulkhead": Bulkhead(o, h); break;
                case "truss-fink": case "truss-howe": case "truss-gable": case "rafter-pair": GableTruss(o, st, h, fine); break;
                case "truss-parallel": ParallelTruss(o, st, h, fine); break;
                case "fascia-gutter": Gutter(o, st, h, fine); break;
                case "joists": Joists(o, st, h, fine); break;
                case "porch-rafters": PorchRafters(o, st, h, fine); break;
                case "railing": Railing(o, st, h, fine); break;
                case "steps": Steps(o, st, h); break;
                case "chimney": case "chimney-cap": o.Box(-h, st.Is("chimney-cap") ? new Vec3(h.X, h.Y - 0.12f, h.Z) : h); if (st.Is("chimney-cap")) { o.Box(new Vec3(-h.X - 0.05f, h.Y - 0.12f, -h.Z - 0.05f), new Vec3(h.X + 0.05f, h.Y - 0.05f, h.Z + 0.05f), SolidTone.Trim, MaterialKind.Concrete); o.Box(new Vec3(-h.X * 0.5f, h.Y - 0.05f, -h.Z * 0.5f), new Vec3(h.X * 0.5f, h.Y + 0.12f, h.Z * 0.5f), SolidTone.Dark, MaterialKind.Concrete); } break;
                case "pole": case "pipe": case "silo-ring": case "tank-shell": case "tank-riser": o.Rod(new Vec3(0, -h.Y, 0), new Vec3(0, h.Y, 0), h.X, h.X); if (fine && st.Has("bands")) Bands(o, h, st.GetInt("bands", 4)); break;
                case "cone": o.Rod(new Vec3(0, -h.Y, 0), new Vec3(0, h.Y, 0), h.X, st.Get("top", 0.05f)); break;
                case "tank-bowl": Bowl(o, h); break;
                case "guy-wire": case "tie-rod": o.Rod(new Vec3(-h.X, 0, 0), new Vec3(h.X, 0, 0), h.Y, h.Y, SolidTone.Dark); break;
                case "laced": case "laced-box": case "channel-pair": Laced(o, st, h, fine); break;
                case "i-beam": IBeam(o, st, h); break;
                case "angle": case "angle-pair": Angles(o, st, h); break;
                case "eyebar": o.Box(-h, h); break;
                case "rake-board": case "fascia-board": case "corner-board": case "belt-board": o.Box(-h, h, SolidTone.Trim); break;
                case "bridge-rail": BridgeRail(o, st, h, fine); break;
                case "mast-lattice": MastLattice(o, st, h, fine); break;
                case "leg-casing": LegCasing(o, h, fine); break;
                case "leg-head": o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(h.X, h.Y * 0.35f, h.Z)); { o.ClipA.Clear(); o.ClipA.Add(new Vec2(-h.X, h.Y * 0.35f)); o.ClipA.Add(new Vec2(h.X, h.Y * 0.35f)); o.ClipA.Add(new Vec2(h.X * 0.55f, h.Y)); o.ClipA.Add(new Vec2(-h.X * 0.55f, h.Y)); o.Prism(o.ClipA, -h.Z, h.Z); } break;
                case "catwalk": Catwalk(o, st, h, fine); break;
                case "ladder": Ladder(o, st, h, fine); break;
                case "dish": o.Rod(new Vec3(0, 0, -h.Z), new Vec3(0, 0, h.Z * 0.4f), h.X * 0.35f, h.X); o.Rod(new Vec3(0, 0, h.Z * 0.4f), new Vec3(0, 0, h.Z), h.X, h.X, SolidTone.Trim); break;
                case "whip": o.Rod(new Vec3(0, -h.Y, 0), new Vec3(0, h.Y, 0), h.X, h.X * 0.35f, SolidTone.Trim); break;
                case "dipoles": Dipoles(o, h); break;
                case "awning": Awning(o, h); break;
                case "sign-face": o.Box(new Vec3(-h.X, -h.Y, -h.Z * 0.8f), new Vec3(h.X, h.Y, h.Z * 0.8f)); o.Box(new Vec3(-h.X - 0.03f, -h.Y - 0.03f, -h.Z), new Vec3(h.X + 0.03f, -h.Y + 0.03f, h.Z), SolidTone.Trim, MaterialKind.Aluminium); o.Box(new Vec3(-h.X - 0.03f, h.Y - 0.03f, -h.Z), new Vec3(h.X + 0.03f, h.Y + 0.03f, h.Z), SolidTone.Trim, MaterialKind.Aluminium); break;
                case "louver": Louver(o, h, fine); break;
                case "hvac": o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(h.X, h.Y * 0.8f, h.Z)); o.Rod(new Vec3(0, h.Y * 0.8f, 0), new Vec3(0, h.Y, 0), MathF.Min(h.X, h.Z) * 0.62f, MathF.Min(h.X, h.Z) * 0.62f, SolidTone.Dark); break;
                case "generator": o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(h.X, -h.Y * 0.75f, h.Z), SolidTone.Dark, MaterialKind.StructuralSteel); o.Box(new Vec3(-h.X * 0.97f, -h.Y * 0.75f, -h.Z * 0.94f), new Vec3(h.X * 0.97f, h.Y * 0.9f, h.Z * 0.94f)); o.Rod(new Vec3(h.X * 0.6f, h.Y * 0.9f, 0), new Vec3(h.X * 0.6f, h.Y * 1.35f, 0), 0.045f, 0.045f, SolidTone.Dark); break;
                case "tank-horizontal": o.Rod(new Vec3(-h.X * 0.9f, 0, 0), new Vec3(h.X * 0.9f, 0, 0), h.Y, h.Y); o.Rod(new Vec3(h.X * 0.9f, 0, 0), new Vec3(h.X, 0, 0), h.Y, h.Y * 0.6f); o.Rod(new Vec3(-h.X * 0.9f, 0, 0), new Vec3(-h.X, 0, 0), h.Y, h.Y * 0.6f); break;
                default: if (!Furniture(o, st, h, fine)) { if (poly) o.Prism(o.Panel, -h.Z, h.Z); else o.Box(-h, h); } break;
            }
            if (o.Parts.Count == 0) o.Box(-h, h);
        }

        // ------------------------------------------------------------ wood framing

        static void StudWall(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float board = st.Get("drywall", 0f), z0 = -h.Z + board, z1 = h.Z, spacing = st.Get("spacing", 0.406f); if (board > 0f) o.Prism(o.Panel, -h.Z, z0, SolidTone.Trim, MaterialKind.Drywall);
            if (!fine) { o.Prism(o.Panel, z0, z1, SolidTone.Bare); return; }
            float bottom = -h.Y + S, top = h.Y - 2f * S; bool gable = st.Is("stud-gable"), header = st.Is("stud-wall-header"), cripple = st.Is("stud-wall-cripple");
            if (gable)
            {
                // sole plate, studs cut to the slope, and a raking plate along each upper edge
                o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, bottom, z1), SolidTone.Bare); int g = Math.Max(1, (int)MathF.Round(2f * h.X / spacing));
                for (int i = 0; i <= g; i++) { float x = MathX.Lerp(-h.X + S * 0.5f, h.X - S * 0.5f, i / (float)g); if (o.Column(x, out _, out float hi) && hi - S > bottom) o.Box(new Vec3(x - S * 0.5f, bottom, z0 + 0.001f), new Vec3(x + S * 0.5f, hi - S * 0.6f, z1 - 0.001f), SolidTone.Bare); }
                for (int i = 0; i < o.Panel.Count; i++) { Vec2 a = o.Panel[i], b = o.Panel[(i + 1) % o.Panel.Count]; if (MathF.Abs(a.Y - b.Y) < 0.02f || MathF.Abs(a.X - b.X) < 0.02f) continue; Vec2 d = (b - a).Normalized, inward = new Vec2(-d.Y, d.X); Vec2 m = (a + b) * 0.5f + inward * (S * 0.5f); o.Bar(new Vec3(a.X + inward.X * S * 0.5f, a.Y + inward.Y * S * 0.5f, (z0 + z1) * 0.5f), new Vec3(b.X + inward.X * S * 0.5f, b.Y + inward.Y * S * 0.5f, (z0 + z1) * 0.5f), S, z1 - z0 - 0.004f, new Vec3(inward.X, inward.Y, 0), SolidTone.Bare); }
                return;
            }
            if (header)
            {
                float beam = MathF.Min(0.29f, 2f * h.Y - 2f * S); if (beam < 0.05f) { o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, h.Y, z1), SolidTone.Bare); return; }
                o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, -h.Y + beam, z0 + S), SolidTone.Bare); o.Box(new Vec3(-h.X, -h.Y, z1 - S), new Vec3(h.X, -h.Y + beam, z1), SolidTone.Bare); bottom = -h.Y + beam;
            }
            else o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, bottom, z1), SolidTone.Bare);
            if (cripple) top = h.Y - S; if (cripple) o.Box(new Vec3(-h.X, top, z0), new Vec3(h.X, h.Y, z1), SolidTone.Bare); else { o.Box(new Vec3(-h.X, top, z0), new Vec3(h.X, top + S - 0.001f, z1), SolidTone.Bare); o.Box(new Vec3(-h.X, top + S, z0), new Vec3(h.X, h.Y, z1), SolidTone.Bare); }
            if (top - bottom < 0.03f) return; int n = Math.Max(1, (int)MathF.Round(2f * h.X / spacing));
            for (int i = 0; i <= n; i++) { float x = MathX.Lerp(-h.X + S * 0.5f, h.X - S * 0.5f, i / (float)n); o.Box(new Vec3(x - S * 0.5f, bottom, z0 + 0.001f), new Vec3(x + S * 0.5f, top, z1 - 0.001f), SolidTone.Bare); }
        }
        static void InteriorWall(ComponentShape o, Vec3 h, bool fine)
        {
            const float b = 0.0125f; o.Box(new Vec3(-h.X, -h.Y, h.Z - b), new Vec3(h.X, h.Y, h.Z)); o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(h.X, h.Y, -h.Z + b)); float z0 = -h.Z + b, z1 = h.Z - b;
            if (!fine || z1 - z0 < 0.02f) { o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, h.Y, z1), SolidTone.Bare, MaterialKind.Softwood); return; }
            o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, -h.Y + S, z1), SolidTone.Bare, MaterialKind.Softwood); o.Box(new Vec3(-h.X, h.Y - 2f * S, z0), new Vec3(h.X, h.Y, z1), SolidTone.Bare, MaterialKind.Softwood); int n = Math.Max(1, (int)MathF.Round(2f * h.X / 0.406f));
            for (int i = 0; i <= n; i++) { float x = MathX.Lerp(-h.X + S * 0.5f, h.X - S * 0.5f, i / (float)n); o.Box(new Vec3(x - S * 0.5f, -h.Y + S, z0), new Vec3(x + S * 0.5f, h.Y - 2f * S, z1), SolidTone.Bare, MaterialKind.Softwood); }
        }

        /// <summary>Overlapping courses: each board leans in at the top so its lower edge stands proud of the one below.</summary>
        static void Courses(ComponentShape o, Vec3 h, float exposure, float back, float board, bool fine)
        {
            if (back > 0f) o.Prism(o.Panel, -h.Z, -h.Z + back, SolidTone.Bare, MaterialKind.Osb); float t = 2f * h.Z - back, zc = -h.Z + back + t * 0.5f; if (!fine) { o.Prism(o.Panel, zc - t * 0.5f, zc + t * 0.5f); return; }
            int n = Math.Max(1, (int)MathF.Round(2f * h.Y / exposure)); float e = 2f * h.Y / n; board = MathF.Min(board, t * 0.6f); float lean = MathF.Atan2(t - board, e); Quat tilt = Quat.AxisAngle(Vec3.Right, -lean); float stretch = 1f / MathF.Cos(lean);
            for (int i = 0; i < n; i++)
            {
                float y0 = -h.Y + i * e, y1 = y0 + e, ym = (y0 + y1) * 0.5f; if (!o.Strip(y0, y1)) continue;
                for (int k = 0; k < o.ClipA.Count; k++) o.ClipA[k] = new Vec2(o.ClipA[k].X, (o.ClipA[k].Y - ym) * stretch); o.Prism(o.ClipA, new Pose3(new Vec3(0f, ym, zc), tilt), board * 0.5f);
            }
        }
        static void Planks(ComponentShape o, Vec3 h, float width, bool fine)
        {
            if (!fine) { o.Prism(o.Panel, -h.Z, h.Z); return; } int n = Math.Max(1, (int)MathF.Round(2f * h.Y / width)); float e = 2f * h.Y / n;
            for (int i = 0; i < n; i++) if (o.Strip(-h.Y + i * e + 0.0015f, -h.Y + (i + 1) * e - 0.0015f)) o.Prism(o.ClipA, -h.Z, h.Z);
        }
        /// <summary>Ribbed sheet with ribs running up the panel. Drawn as flats and ribs so it stays convex piece by piece.</summary>
        static void Corrugated(ComponentShape o, Vec3 h, float pitch, float flat, bool fine)
        {
            const float gauge = 0.0012f; if (!fine) { o.Prism(o.Panel, -h.Z, h.Z); return; } int n = Math.Max(1, (int)MathF.Round(2f * h.X / pitch)); float e = 2f * h.X / n, rib = e * (1f - flat);
            for (int i = 0; i < n; i++)
            {
                float x0 = -h.X + i * e, a = x0 + rib * 0.32f, b = x0 + rib * 0.68f, c = x0 + rib, x1 = x0 + e; Face(o, c, x1, -h.Z, -h.Z, gauge); Face(o, x0, a, -h.Z, h.Z - gauge, gauge); Face(o, a, b, h.Z - gauge, h.Z - gauge, gauge); Face(o, b, c, h.Z - gauge, -h.Z, gauge);
            }
        }
        /// <summary>One bent strip of sheet between two x positions, clipped to the panel outline.</summary>
        static void Face(ComponentShape o, float x0, float x1, float za, float zb, float gauge)
        {
            if (!o.Column(x0 + 1e-4f, out float lo0, out float hi0) || !o.Column(x1 - 1e-4f, out float lo1, out float hi1)) return; float dx = x1 - x0, dz = zb - za, len = MathF.Sqrt(dx * dx + dz * dz), xm = (x0 + x1) * 0.5f;
            o.ClipA.Clear(); o.ClipA.Add(new Vec2(-len * 0.5f, lo0)); o.ClipA.Add(new Vec2(len * 0.5f, lo1)); o.ClipA.Add(new Vec2(len * 0.5f, hi1)); o.ClipA.Add(new Vec2(-len * 0.5f, hi0));
            o.Prism(o.ClipA, new Pose3(new Vec3(xm, 0f, (za + zb) * 0.5f + gauge * 0.5f), Quat.AxisAngle(Vec3.Up, -MathF.Atan2(dz, dx))), gauge * 0.5f);
        }
        static void RidgeCap(ComponentShape o, Vec3 h, float pitch, float t)
        {
            // two leaves meeting at the crest; along local X, falling away to +-Z
            float a = MathF.Atan(pitch), l = h.Z / MathF.Cos(a); for (int s = 1; s >= -1; s -= 2) { Quat q = Quat.AxisAngle(Vec3.Right, s * a); Vec3 down = q.Rotate(new Vec3(0, 0, s)), up = q.Rotate(Vec3.Up); o.Oriented(new Vec3(0, h.Y - t / MathF.Cos(a), 0) + down * (l * 0.5f) + up * (t * 0.5f), q, new Vec3(h.X, t * 0.5f, l * 0.5f)); }
        }

        static void GableTruss(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float span = st.Get("span", 2f * h.X), p = st.Get("pitch", 0.4f), tail = st.Get("tail", 0f), chord = st.Get("chord", 0.089f), y0 = st.Get("base", -h.Y), cos = 1f / MathF.Sqrt(1f + p * p), plumb = chord / cos, top = h.Y, xe = span * 0.5f + tail, z = h.Z;
            for (int s = 1; s >= -1; s -= 2)
            {
                // top chord with a plumb cut at the crest and at the tail
                Vec2 a = new Vec2(0, top), b = new Vec2(s * xe, top - xe * p), c = new Vec2(s * xe, top - xe * p - plumb), d = new Vec2(0, top - plumb); if (s > 0) o.Quad(d, c, b, a, -z, z, SolidTone.Bare); else o.Quad(a, b, c, d, -z, z, SolidTone.Bare);
            }
            float zi = z * 0.94f;
            if (st.Is("rafter-pair"))
            {
                float yc = MathX.Lerp(y0, top, 0.55f), xc = (top - yc) / p - 0.05f; o.Box(new Vec3(-xc, yc - 0.07f, -zi), new Vec3(xc, yc + 0.07f, zi), SolidTone.Bare); return;
            }
            float x0 = (top - plumb - y0) / p, x1 = (top - plumb - y0 - chord) / p; o.Quad(new Vec2(-x0, y0), new Vec2(x0, y0), new Vec2(x1, y0 + chord), new Vec2(-x1, y0 + chord), -z, z, SolidTone.Bare);
            float Under(float x) => top - plumb - MathF.Abs(x) * p; float web = 0.07f, yb = y0 + chord * 0.5f;
            void Web(float xa, float ya, float xb, float yt) => o.Bar(new Vec3(xa, ya, 0), new Vec3(xb, yt, 0), web, 2f * zi, Vec3.Right, SolidTone.Bare);
            if (st.Is("truss-gable")) { int n = Math.Max(2, (int)MathF.Round(span / 0.61f)); for (int i = 1; i < n; i++) { float x = -span * 0.5f + span * i / n; if (Under(x) > y0 + chord + 0.05f) o.Box(new Vec3(x - 0.0445f, y0 + chord, -zi), new Vec3(x + 0.0445f, Under(x) + 0.02f, zi), SolidTone.Bare); } return; }
            if (st.Is("truss-fink")) { float third = span / 6f, quarter = span * 0.25f; for (int s = 1; s >= -1; s -= 2) { Web(s * third, yb, s * 0.03f, Under(0f) + 0.02f); Web(s * third, yb, s * quarter, Under(quarter) + 0.02f); if (fine) { Plate(o, s * third, yb, z, 0.16f, 0.09f); Plate(o, s * quarter, Under(quarter) + chord * 0.5f, z, 0.12f, 0.08f); Plate(o, s * (span * 0.5f - 0.18f), y0 + chord * 0.55f, z, 0.2f, 0.09f); } } if (fine) Plate(o, 0f, top - plumb * 0.75f, z, 0.16f, 0.1f); return; }
            // Howe: verticals with diagonals falling toward the middle
            int panels = 3; for (int s = 1; s >= -1; s -= 2) for (int i = 0; i < panels; i++) { float xa = s * span * 0.5f * i / panels, xb = s * span * 0.5f * (i + 1) / panels; if (i > 0 || s > 0) Web(xa, yb, xa, Under(xa) + 0.02f); if (i + 1 < panels) Web(xa, Under(xa), xb, yb); if (fine) { Plate(o, xa, yb, z, 0.18f, 0.1f); } }
        }
        static void Plate(ComponentShape o, float x, float y, float z, float w, float hgt) { o.Box(new Vec3(x - w * 0.5f, y - hgt * 0.5f, z), new Vec3(x + w * 0.5f, y + hgt * 0.5f, z + 0.0015f), SolidTone.Dark, MaterialKind.StructuralSteel); o.Box(new Vec3(x - w * 0.5f, y - hgt * 0.5f, -z - 0.0015f), new Vec3(x + w * 0.5f, y + hgt * 0.5f, -z), SolidTone.Dark, MaterialKind.StructuralSteel); }

        /// <summary>Flat truss or open-web joist: chords along X with zig-zag webs.</summary>
        static void ParallelTruss(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float c = st.Get("chord", 0.05f); o.Box(new Vec3(-h.X, h.Y - c, -h.Z), h); o.Box(-h, new Vec3(h.X, -h.Y + c, h.Z)); int n = Math.Max(2, (int)MathF.Round(h.X / h.Y)); float y0 = -h.Y + c * 0.5f, y1 = h.Y - c * 0.5f;
            for (int i = 0; i < n; i++) { float a = MathX.Lerp(-h.X, h.X, i / (float)n), b = MathX.Lerp(-h.X, h.X, (i + 0.5f) / n), d = MathX.Lerp(-h.X, h.X, (i + 1f) / n); o.Bar(new Vec3(a, y0, 0), new Vec3(b, y1, 0), c * 0.6f, h.Z * 1.6f, Vec3.Right); o.Bar(new Vec3(b, y1, 0), new Vec3(d, y0, 0), c * 0.6f, h.Z * 1.6f, Vec3.Right); }
        }
        static void Joists(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float deck = st.Get("deck", 0.019f), spacing = st.Get("spacing", 0.406f); bool alongX = st.GetInt("along", 0) == 0; if (!fine) { o.Box(-h, h); return; }
            int boards = Math.Max(1, (int)MathF.Round((alongX ? h.X : h.Z) * 2f / 0.14f)); // floor boards run across the joists
            for (int i = 0; i < boards; i++) { float a = MathX.Lerp(-1f, 1f, i / (float)boards), b = MathX.Lerp(-1f, 1f, (i + 1f) / boards); o.Box(alongX ? new Vec3(a * h.X + 0.001f, h.Y - deck, -h.Z) : new Vec3(-h.X, h.Y - deck, a * h.Z + 0.001f), alongX ? new Vec3(b * h.X - 0.001f, h.Y, h.Z) : new Vec3(h.X, h.Y, b * h.Z - 0.001f)); }
            float across = alongX ? h.Z : h.X; int n = Math.Max(1, (int)MathF.Round(2f * across / spacing)); for (int i = 0; i <= n; i++) { float q = MathX.Lerp(-across + S * 0.5f, across - S * 0.5f, i / (float)n); o.Box(alongX ? new Vec3(-h.X, -h.Y, q - S * 0.5f) : new Vec3(q - S * 0.5f, -h.Y, -h.Z), alongX ? new Vec3(h.X, h.Y - deck, q + S * 0.5f) : new Vec3(q + S * 0.5f, h.Y - deck, h.Z), SolidTone.Bare, MaterialKind.Softwood); }
        }
        static void PorchRafters(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float deck = 0.019f; o.Box(new Vec3(-h.X, -h.Y, h.Z - deck), h, SolidTone.Main, MaterialKind.PlankBoard); if (!fine) return; int n = Math.Max(1, (int)MathF.Round(2f * h.X / 0.61f)); for (int i = 0; i <= n; i++) { float x = MathX.Lerp(-h.X + S * 0.5f, h.X - S * 0.5f, i / (float)n); o.Box(new Vec3(x - S * 0.5f, -h.Y, -h.Z), new Vec3(x + S * 0.5f, h.Y, h.Z - deck), SolidTone.Trim, MaterialKind.Softwood); }
        }
        static void Gutter(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float board = st.Get("board", 0.022f), z0 = -h.Z + board, t = 0.004f, y1 = h.Y - 0.01f, y0 = y1 - 0.085f; o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(h.X, h.Y, z0), SolidTone.Trim, MaterialKind.Softwood); if (!fine) { o.Box(new Vec3(-h.X, y0, z0), new Vec3(h.X, y1, h.Z)); return; }
            o.Box(new Vec3(-h.X, y0, z0), new Vec3(h.X, y1, z0 + t)); o.Box(new Vec3(-h.X, y0, z0 + t), new Vec3(h.X, y0 + t, h.Z - 0.03f)); o.Bar(new Vec3(0, y0, h.Z - 0.03f), new Vec3(0, y1 - 0.02f, h.Z - t * 0.5f), 2f * h.X, t, Vec3.Right); o.Box(new Vec3(-h.X, y1 - 0.02f, h.Z - t), new Vec3(h.X, y1, h.Z)); for (int s = -1; s <= 1; s += 2) o.Box(new Vec3(s > 0 ? h.X - t : -h.X, y0 + t, z0 + t), new Vec3(s > 0 ? h.X : -h.X + t, y1, h.Z - t));
        }
        static void Railing(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            o.Box(new Vec3(-h.X, h.Y - 0.045f, -h.Z), h, SolidTone.Trim); o.Box(new Vec3(-h.X, -h.Y, -h.Z * 0.7f), new Vec3(h.X, -h.Y + 0.045f, h.Z * 0.7f), SolidTone.Trim); int n = Math.Max(1, (int)MathF.Round(2f * h.X / (fine ? 0.13f : 0.5f))); for (int i = 0; i <= n; i++) { float x = MathX.Lerp(-h.X + 0.016f, h.X - 0.016f, i / (float)n); o.Box(new Vec3(x - 0.016f, -h.Y + 0.045f, -0.016f), new Vec3(x + 0.016f, h.Y - 0.045f, 0.016f), SolidTone.Trim); }
        }
        /// <summary>Flight rising toward -Z.</summary>
        static void Steps(ComponentShape o, in ComponentStyle st, Vec3 h)
        {
            int n = st.GetInt("count", 3); for (int i = 0; i < n; i++) { float y1 = MathX.Lerp(-h.Y, h.Y, (i + 1f) / n), z0 = MathX.Lerp(h.Z, -h.Z, (i + 1f) / n), z1 = MathX.Lerp(h.Z, -h.Z, i / (float)n); if (st.GetInt("solid", 1) == 1) o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(h.X, y1, z1)); else o.Box(new Vec3(-h.X, y1 - 0.04f, z0), new Vec3(h.X, y1, z1 + 0.02f)); }
            if (st.GetInt("solid", 1) == 0) for (int s = -1; s <= 1; s += 2) o.Bar(new Vec3(s * (h.X - 0.02f), -h.Y, h.Z - 0.1f), new Vec3(s * (h.X - 0.02f), h.Y - 0.12f, -h.Z), 0.22f, 0.036f, Vec3.Up, SolidTone.Bare);
        }

        // ------------------------------------------------------------ openings

        static void Window(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            MaterialKind frame = st.Is("window-storefront") ? MaterialKind.Aluminium : st.Is("window-industrial") ? MaterialKind.StructuralSteel : MaterialKind.Softwood; float f = st.Is("window-industrial") ? 0.03f : 0.045f, z1 = h.Z, z0 = -h.Z;
            o.Box(new Vec3(-h.X, -h.Y, z0), new Vec3(-h.X + f, h.Y, z1), SolidTone.Trim, frame); o.Box(new Vec3(h.X - f, -h.Y, z0), new Vec3(h.X, h.Y, z1), SolidTone.Trim, frame); o.Box(new Vec3(-h.X + f, h.Y - f, z0), new Vec3(h.X - f, h.Y, z1), SolidTone.Trim, frame); o.Box(new Vec3(-h.X + f, -h.Y, z0), new Vec3(h.X - f, -h.Y + f, z1), SolidTone.Trim, frame);
            float x0 = -h.X + f, x1 = h.X - f, y0 = -h.Y + f, y1 = h.Y - f; void Pane(float a, float b, float c, float d, float z) => o.Box(new Vec3(a, c, z - 0.002f), new Vec3(b, d, z + 0.002f), SolidTone.Glass, MaterialKind.Glass);
            void Sash(float a, float b, float c, float d, float z, float r) { o.Box(new Vec3(a, c, z - 0.017f), new Vec3(a + r, d, z + 0.017f), SolidTone.Trim, frame); o.Box(new Vec3(b - r, c, z - 0.017f), new Vec3(b, d, z + 0.017f), SolidTone.Trim, frame); o.Box(new Vec3(a + r, d - r, z - 0.017f), new Vec3(b - r, d, z + 0.017f), SolidTone.Trim, frame); o.Box(new Vec3(a + r, c, z - 0.017f), new Vec3(b - r, c + r, z + 0.017f), SolidTone.Trim, frame); Pane(a + r, b - r, c + r, d - r, z); }
            if (!fine) { Pane(x0, x1, y0, y1, 0f); return; }
            int panes = Math.Max(1, st.GetInt("panes", 1));
            if (st.Is("window-double-hung")) { float m = (y0 + y1) * 0.5f; Sash(x0, x1, m - 0.018f, y1, 0.02f, 0.035f); Sash(x0, x1, y0, m + 0.018f, -0.018f, 0.035f); int lites = st.GetInt("lites", 0); if (lites > 0) { o.Box(new Vec3(-0.009f, m + 0.017f, 0.012f), new Vec3(0.009f, y1 - 0.035f, 0.028f), SolidTone.Trim, frame); o.Box(new Vec3(-0.009f, y0 + 0.035f, -0.026f), new Vec3(0.009f, m - 0.017f, -0.01f), SolidTone.Trim, frame); } }
            else if (st.Is("window-slider")) { float m = (x0 + x1) * 0.5f; Sash(x0, m + 0.018f, y0, y1, 0.02f, 0.035f); Sash(m - 0.018f, x1, y0, y1, -0.018f, 0.035f); }
            else if (st.Is("window-industrial")) { int cols = Math.Max(2, st.GetInt("cols", 3)), rows = Math.Max(2, st.GetInt("rows", 3)); Pane(x0, x1, y0, y1, 0f); for (int i = 1; i < cols; i++) { float x = MathX.Lerp(x0, x1, i / (float)cols); o.Box(new Vec3(x - 0.012f, y0, -0.015f), new Vec3(x + 0.012f, y1, 0.015f), SolidTone.Dark, frame); } for (int i = 1; i < rows; i++) { float y = MathX.Lerp(y0, y1, i / (float)rows); o.Box(new Vec3(x0, y - 0.012f, -0.014f), new Vec3(x1, y + 0.012f, 0.014f), SolidTone.Dark, frame); } }
            else for (int i = 0; i < panes; i++) { float a = MathX.Lerp(x0, x1, i / (float)panes), b = MathX.Lerp(x0, x1, (i + 1f) / panes); if (st.Is("window-storefront")) { Pane(a, b, y0, y1, 0.01f); if (i > 0) o.Box(new Vec3(a - 0.022f, y0, -0.045f), new Vec3(a + 0.022f, y1, 0.045f), SolidTone.Trim, frame); } else Sash(a, b, y0, y1, 0f, 0.035f); }
            // casing on the face of the siding
            float lip = st.Get("casing", 0.075f); if (lip <= 0f || st.Is("window-industrial")) return; float za = h.Z - 0.012f, zb = h.Z + 0.008f;
            o.Box(new Vec3(-h.X - lip, -h.Y - 0.03f, za), new Vec3(-h.X, h.Y + lip, zb), SolidTone.Trim, frame); o.Box(new Vec3(h.X, -h.Y - 0.03f, za), new Vec3(h.X + lip, h.Y + lip, zb), SolidTone.Trim, frame); o.Box(new Vec3(-h.X, h.Y, za), new Vec3(h.X, h.Y + lip, zb), SolidTone.Trim, frame); o.Box(new Vec3(-h.X, -h.Y - 0.045f, za), new Vec3(h.X, -h.Y, zb + 0.022f), SolidTone.Trim, frame);
        }
        static void DoorCase(ComponentShape o, Vec3 h, float f, MaterialKind m)
        {
            o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(-h.X + f, h.Y, h.Z), SolidTone.Trim, m); o.Box(new Vec3(h.X - f, -h.Y, -h.Z), new Vec3(h.X, h.Y, h.Z), SolidTone.Trim, m); o.Box(new Vec3(-h.X + f, h.Y - f, -h.Z), new Vec3(h.X - f, h.Y, h.Z), SolidTone.Trim, m); o.Box(new Vec3(-h.X + f, -h.Y, -h.Z), new Vec3(h.X - f, -h.Y + 0.02f, h.Z), SolidTone.Dark, MaterialKind.Aluminium);
            float lip = 0.075f, za = h.Z - 0.012f, zb = h.Z + 0.008f; o.Box(new Vec3(-h.X - lip, -h.Y, za), new Vec3(-h.X, h.Y + lip, zb), SolidTone.Trim, m); o.Box(new Vec3(h.X, -h.Y, za), new Vec3(h.X + lip, h.Y + lip, zb), SolidTone.Trim, m); o.Box(new Vec3(-h.X, h.Y, za), new Vec3(h.X, h.Y + lip, zb), SolidTone.Trim, m);
        }
        static void PanelDoor(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            const float f = 0.032f; DoorCase(o, h, f, MaterialKind.Softwood); float z = h.Z * 0.25f, x0 = -h.X + f, x1 = h.X - f, y0 = -h.Y + 0.02f, y1 = h.Y - f, t = 0.022f; bool lite = st.GetInt("lites", 0) > 0; float glass = lite ? MathX.Lerp(y0, y1, 0.55f) : y1; o.Box(new Vec3(x0, y0, z - t), new Vec3(x1, lite ? glass : y1, z + t));
            if (lite) { float r = 0.12f; o.Box(new Vec3(x0, glass, z - t), new Vec3(x0 + r, y1, z + t)); o.Box(new Vec3(x1 - r, glass, z - t), new Vec3(x1, y1, z + t)); o.Box(new Vec3(x0 + r, y1 - r, z - t), new Vec3(x1 - r, y1, z + t)); o.Box(new Vec3(x0 + r, glass, z - 0.003f), new Vec3(x1 - r, y1 - r, z + 0.003f), SolidTone.Glass, MaterialKind.Glass); }
            if (!fine) return; int rows = lite ? 1 : 3; float w = (x1 - x0 - 0.36f) * 0.5f; for (int r = 0; r < rows; r++) for (int c = 0; c < 2; c++) { float a = x0 + 0.12f + c * (w + 0.12f), ya = MathX.Lerp(y0 + 0.14f, (lite ? glass : y1) - 0.02f, r / (float)rows), yb = MathX.Lerp(y0 + 0.14f, (lite ? glass : y1) - 0.02f, (r + 1f) / rows) - 0.1f; o.Box(new Vec3(a, ya, z + t), new Vec3(a + w, yb, z + t + 0.006f)); }
            o.Rod(new Vec3(x1 - 0.07f, 0f, z + t), new Vec3(x1 - 0.07f, 0f, z + t + 0.055f), 0.027f, 0.027f, SolidTone.Dark, MaterialKind.Copper);
        }
        static void GlassDoor(ComponentShape o, in ComponentStyle st, Vec3 h)
        {
            bool store = st.Is("door-storefront"); MaterialKind m = MaterialKind.Aluminium; const float f = 0.04f; DoorCase(o, h, f, m); int n = store ? st.GetInt("leaves", 1) : 2; float x0 = -h.X + f, x1 = h.X - f, y0 = -h.Y + 0.02f, y1 = h.Y - f, r = 0.055f;
            for (int i = 0; i < n; i++)
            {
                float a = MathX.Lerp(x0, x1, i / (float)n) - (store ? 0f : i * r * 0.5f), b = MathX.Lerp(x0, x1, (i + 1f) / n) + (store || i > 0 ? 0f : r * 0.5f), z = store ? 0f : (i == 0 ? 0.02f : -0.022f);
                o.Box(new Vec3(a, y0, z - 0.018f), new Vec3(a + r, y1, z + 0.018f), SolidTone.Trim, m); o.Box(new Vec3(b - r, y0, z - 0.018f), new Vec3(b, y1, z + 0.018f), SolidTone.Trim, m); o.Box(new Vec3(a + r, y0, z - 0.018f), new Vec3(b - r, y0 + r * 1.6f, z + 0.018f), SolidTone.Trim, m); o.Box(new Vec3(a + r, y1 - r, z - 0.018f), new Vec3(b - r, y1, z + 0.018f), SolidTone.Trim, m); o.Box(new Vec3(a + r, y0 + r * 1.6f, z - 0.003f), new Vec3(b - r, y1 - r, z + 0.003f), SolidTone.Glass, MaterialKind.Glass);
                if (store) o.Rod(new Vec3(b - r * 0.5f, -0.25f, z + 0.05f), new Vec3(b - r * 0.5f, 0.15f, z + 0.05f), 0.012f, 0.012f, SolidTone.Dark, MaterialKind.StructuralSteel);
            }
        }
        static void Sectional(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            int rows = st.GetInt("rows", 4), cols = st.GetInt("cols", 8); bool lites = st.GetInt("lites", 0) > 0; float e = 2f * h.Y / rows, w = 2f * h.X / cols;
            for (int r = 0; r < rows; r++)
            {
                float y0 = -h.Y + r * e, y1 = y0 + e - 0.004f; bool glazed = lites && r == rows - 1; o.Box(new Vec3(-h.X, y0, -h.Z), new Vec3(h.X, y1, h.Z * 0.6f)); if (!fine) continue;
                for (int c = 0; c < cols; c++) { float a = -h.X + c * w + 0.06f, b = -h.X + (c + 1) * w - 0.06f; if (glazed) o.Box(new Vec3(a, y0 + 0.1f, h.Z * 0.6f), new Vec3(b, y1 - 0.1f, h.Z * 0.72f), SolidTone.Glass, MaterialKind.Glass); else o.Box(new Vec3(a, y0 + 0.08f, h.Z * 0.6f), new Vec3(b, y1 - 0.08f, h.Z)); }
            }
            // vertical tracks behind the leaf
            for (int s = -1; s <= 1; s += 2) o.Box(new Vec3(s > 0 ? h.X - 0.03f : -h.X - 0.02f, -h.Y, -h.Z - 0.06f), new Vec3(s > 0 ? h.X + 0.02f : -h.X + 0.03f, h.Y, -h.Z), SolidTone.Dark, MaterialKind.StructuralSteel);
        }
        static void BarnDoor(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float skin = 0.02f, z = h.Z - skin; for (int s = -1; s <= 1; s += 2) o.Box(new Vec3(s > 0 ? h.X - 0.14f : -h.X, -h.Y, -h.Z), new Vec3(s > 0 ? h.X : -h.X + 0.14f, h.Y, z), SolidTone.Bare, MaterialKind.Softwood);
            for (int i = 0; i < 3; i++) { float y = MathX.Lerp(-h.Y + 0.07f, h.Y - 0.07f, i * 0.5f); o.Box(new Vec3(-h.X + 0.14f, y - 0.07f, -h.Z), new Vec3(h.X - 0.14f, y + 0.07f, z), SolidTone.Bare, MaterialKind.Softwood); }
            int n = fine ? Math.Max(2, (int)MathF.Round(2f * h.X / 0.23f)) : 1; float e = 2f * h.X / n; for (int i = 0; i < n; i++) { float a = -h.X + i * e; o.Box(new Vec3(a, -h.Y, z), new Vec3(a + e * 0.75f, h.Y, z + skin * 0.35f)); if (fine) o.Box(new Vec3(a + e * 0.75f, -h.Y, z), new Vec3(a + e, h.Y, h.Z)); }
            for (int s = -1; s <= 1; s += 2) { o.Box(new Vec3(s * h.X * 0.6f - 0.03f, h.Y, z - 0.05f), new Vec3(s * h.X * 0.6f + 0.03f, h.Y + 0.16f, z), SolidTone.Dark, MaterialKind.StructuralSteel); }
        }
        static void Bulkhead(ComponentShape o, Vec3 h)
        {
            for (int s = -1; s <= 1; s += 2) { float a = s > 0 ? 0.006f : -h.X, b = s > 0 ? h.X : -0.006f; o.Box(new Vec3(a, -h.Y, -h.Z), new Vec3(b, h.Y, h.Z * 0.5f)); for (int i = 0; i < 2; i++) { float y = (i == 0 ? -0.55f : 0.55f) * h.Y; o.Box(new Vec3(a + 0.05f, y - 0.045f, h.Z * 0.5f), new Vec3(b - 0.05f, y + 0.045f, h.Z)); } o.Box(new Vec3(s * 0.08f - 0.015f, -0.08f, h.Z * 0.5f), new Vec3(s * 0.08f + 0.015f, 0.08f, h.Z * 1.5f), SolidTone.Dark, MaterialKind.StructuralSteel); }
        }
        static void Louver(ComponentShape o, Vec3 h, bool fine)
        {
            const float f = 0.04f; o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(-h.X + f, h.Y, h.Z), SolidTone.Trim); o.Box(new Vec3(h.X - f, -h.Y, -h.Z), new Vec3(h.X, h.Y, h.Z), SolidTone.Trim); o.Box(new Vec3(-h.X + f, h.Y - f, -h.Z), new Vec3(h.X - f, h.Y, h.Z), SolidTone.Trim); o.Box(new Vec3(-h.X + f, -h.Y, -h.Z), new Vec3(h.X - f, -h.Y + f, h.Z), SolidTone.Trim);
            int n = fine ? Math.Max(2, (int)(2f * h.Y / 0.09f)) : 3; for (int i = 0; i < n; i++) o.Oriented(new Vec3(0, MathX.Lerp(-h.Y + f, h.Y - f, (i + 0.5f) / n), 0), Quat.AxisAngle(Vec3.Right, -0.7f), new Vec3(h.X - f, 0.045f, 0.003f), SolidTone.Dark);
        }

        // ------------------------------------------------------------ steel

        static void Bands(ComponentShape o, Vec3 h, int n) { for (int i = 0; i < n; i++) { float y = MathX.Lerp(-h.Y, h.Y, (i + 0.5f) / n); o.Rod(new Vec3(0, y - 0.03f, 0), new Vec3(0, y + 0.03f, 0), h.X + 0.012f, h.X + 0.012f, SolidTone.Dark); } }
        static void Bowl(ComponentShape o, Vec3 h)
        {
            const int n = 5; for (int i = 0; i < n; i++) { float a = i / (float)n, b = (i + 1f) / n; o.Rod(new Vec3(0, -h.Y + 2f * h.Y * a, 0), new Vec3(0, -h.Y + 2f * h.Y * b, 0), h.X * MathF.Max(0.08f, MathF.Sqrt(1f - MathX.Sq(1f - a))), h.X * MathF.Sqrt(1f - MathX.Sq(1f - b))); }
        }
        /// <summary>Two channels (or angles) with lacing bars; long axis X, depth Y, width Z. "laced-box" adds a cover plate on top.</summary>
        static void Laced(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float web = st.Get("web", 0.012f), flange = MathF.Min(0.09f, h.Z * 0.45f), tf = st.Get("flange", 0.014f); bool cover = st.Is("laced-box");
            for (int s = -1; s <= 1; s += 2)
            {
                float zo = s * h.Z, zi = s * (h.Z - web), zf = s * (h.Z - flange); o.Box(new Vec3(-h.X, -h.Y, MathF.Min(zo, zi)), new Vec3(h.X, h.Y, MathF.Max(zo, zi)));
                o.Box(new Vec3(-h.X, -h.Y, MathF.Min(zi, zf)), new Vec3(h.X, -h.Y + tf, MathF.Max(zi, zf))); o.Box(new Vec3(-h.X, h.Y - tf, MathF.Min(zi, zf)), new Vec3(h.X, h.Y, MathF.Max(zi, zf)));
            }
            if (cover) o.Box(new Vec3(-h.X, h.Y, -h.Z - 0.02f), new Vec3(h.X, h.Y + 0.012f, h.Z + 0.02f)); if (!fine) { o.Box(new Vec3(-h.X, -h.Y - 0.008f, -h.Z), new Vec3(h.X, -h.Y, h.Z), SolidTone.Dark); return; }
            float gap = 2f * h.Z; int n = Math.Max(2, (int)MathF.Round(2f * h.X / (gap * 1.1f))); for (int face = cover ? 1 : 0; face < 2; face++) { float y = face == 0 ? h.Y + 0.005f : -h.Y - 0.005f; for (int i = 0; i < n; i++) { float a = MathX.Lerp(-h.X + 0.05f, h.X - 0.05f, i / (float)n), b = MathX.Lerp(-h.X + 0.05f, h.X - 0.05f, (i + 1f) / n); float za = ((i & 1) == 0 ? -1f : 1f) * (h.Z - 0.03f); o.Bar(new Vec3(a, y, za), new Vec3(b, y, -za), 0.055f, 0.009f, Vec3.Forward); } }
        }
        static void IBeam(ComponentShape o, in ComponentStyle st, Vec3 h)
        {
            float tw = st.Get("web", 0.012f), tf = st.Get("flange", 0.018f); o.Box(new Vec3(-h.X, h.Y - tf, -h.Z), h); o.Box(-h, new Vec3(h.X, -h.Y + tf, h.Z)); o.Box(new Vec3(-h.X, -h.Y + tf, -tw * 0.5f), new Vec3(h.X, h.Y - tf, tw * 0.5f));
        }
        static void Angles(ComponentShape o, in ComponentStyle st, Vec3 h)
        {
            float t = st.Get("thick", 0.01f); if (st.Is("angle")) { o.Box(-h, new Vec3(h.X, -h.Y + t, h.Z)); o.Box(new Vec3(-h.X, -h.Y + t, -h.Z), new Vec3(h.X, h.Y, -h.Z + t)); return; }
            for (int s = -1; s <= 1; s += 2) { float a = s * h.Z, b = s * 0.008f, c = s * (0.008f + t); o.Box(new Vec3(-h.X, -h.Y, MathF.Min(b, c)), new Vec3(h.X, h.Y, MathF.Max(b, c))); o.Box(new Vec3(-h.X, h.Y - t, MathF.Min(c, a)), new Vec3(h.X, h.Y, MathF.Max(c, a))); }
        }
        static void BridgeRail(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            for (int i = 0; i < 2; i++) { float y = i == 0 ? h.Y - 0.05f : 0.05f; o.Box(new Vec3(-h.X, y - 0.05f, -h.Z), new Vec3(h.X, y + 0.05f, -h.Z + 0.01f)); o.Box(new Vec3(-h.X, y - 0.05f, -h.Z + 0.01f), new Vec3(h.X, y - 0.04f, h.Z)); }
            int n = Math.Max(1, (int)MathF.Round(2f * h.X / 1.9f)); for (int i = 0; i <= n; i++) { float x = MathX.Lerp(-h.X + 0.04f, h.X - 0.04f, i / (float)n); o.Box(new Vec3(x - 0.035f, -h.Y, -h.Z + 0.011f), new Vec3(x + 0.035f, h.Y - 0.1f, h.Z * 0.6f), SolidTone.Dark); }
        }
        static void MastLattice(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            int bays = st.GetInt("bays", 3); float leg = st.Get("leg", 0.03f), r = h.X * 1.02f; var p = new Vec3[3]; for (int i = 0; i < 3; i++) { float a = MathX.TwoPi * i / 3f; p[i] = new Vec3(MathF.Sin(a) * r, 0, MathF.Cos(a) * r); }
            for (int i = 0; i < 3; i++) { Vec3 a = p[i], b = p[(i + 1) % 3]; o.Rod(a - new Vec3(0, h.Y, 0), a + new Vec3(0, h.Y, 0), leg, leg); for (int k = 0; k < bays; k++) { float y0 = MathX.Lerp(-h.Y, h.Y, k / (float)bays), y1 = MathX.Lerp(-h.Y, h.Y, (k + 1f) / bays); Vec3 lo = new Vec3(0, y0, 0), hi = new Vec3(0, y1, 0); o.Rod(((k & 1) == 0 ? a : b) + lo, ((k & 1) == 0 ? b : a) + hi, leg * 0.45f, leg * 0.45f); if (fine) o.Rod(a + lo, b + lo, leg * 0.45f, leg * 0.45f); } }
        }
        static void LegCasing(ComponentShape o, Vec3 h, bool fine)
        {
            // twin trunks of a bucket elevator with flanged joints
            float w = h.X * 0.42f; for (int s = -1; s <= 1; s += 2) { float x = s * (h.X - w); o.Box(new Vec3(x - w, -h.Y, -h.Z), new Vec3(x + w, h.Y, h.Z)); if (fine) { o.Box(new Vec3(x - w - 0.03f, h.Y - 0.05f, -h.Z - 0.03f), new Vec3(x + w + 0.03f, h.Y, h.Z + 0.03f), SolidTone.Dark); o.Box(new Vec3(x - w - 0.03f, -h.Y, -h.Z - 0.03f), new Vec3(x + w + 0.03f, -h.Y + 0.05f, h.Z + 0.03f), SolidTone.Dark); } }
        }
        static void Catwalk(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            float deck = -h.Y + 0.18f; o.Box(new Vec3(-h.X, deck - 0.03f, -h.Z + 0.04f), new Vec3(h.X, deck, h.Z - 0.04f), SolidTone.Dark); bool oneSide = st.GetInt("sides", 2) == 1;
            for (int s = oneSide ? 1 : -1; s <= 1; s += 2) { float z = s * (h.Z - 0.025f); o.Box(new Vec3(-h.X, -h.Y, z - 0.025f), new Vec3(h.X, deck - 0.0305f, z + 0.025f)); for (int i = 1; i <= 2; i++) { float y = MathX.Lerp(deck, h.Y - 0.02f, i * 0.5f); o.Box(new Vec3(-h.X, y - 0.02f, z - 0.02f), new Vec3(h.X, y + 0.02f, z + 0.02f)); } int n = Math.Max(1, (int)MathF.Round(2f * h.X / 1.5f)); for (int i = 0; i <= n; i++) { float x = MathX.Lerp(-h.X + 0.02f, h.X - 0.02f, i / (float)n); o.Box(new Vec3(x - 0.018f, deck, z - 0.018f), new Vec3(x + 0.018f, h.Y - 0.04f, z + 0.018f)); } }
        }
        static void Ladder(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            for (int s = -1; s <= 1; s += 2) o.Box(new Vec3(s * h.X - 0.012f, -h.Y, -0.03f), new Vec3(s * h.X + 0.012f, h.Y, 0.03f)); int n = Math.Max(2, (int)(2f * h.Y / (fine ? 0.3f : 1f))); for (int i = 0; i < n; i++) { float y = MathX.Lerp(-h.Y, h.Y, (i + 0.5f) / n); o.Rod(new Vec3(-h.X + 0.012f, y, 0), new Vec3(h.X - 0.012f, y, 0), 0.01f, 0.01f); }
        }
        static void Dipoles(ComponentShape o, Vec3 h)
        {
            o.Rod(new Vec3(0, -h.Y, 0), new Vec3(0, h.Y, 0), 0.03f, 0.03f, SolidTone.Trim); for (int i = 0; i < 4; i++) { float y = MathX.Lerp(-h.Y, h.Y, (i + 0.5f) / 4f), s = (i & 1) == 0 ? 1f : -1f; o.Rod(new Vec3(0, y, 0), new Vec3(s * h.X, y, 0), 0.012f, 0.012f, SolidTone.Trim); o.Rod(new Vec3(s * h.X, y - h.Y * 0.2f, 0), new Vec3(s * h.X, y + h.Y * 0.2f, 0), 0.02f, 0.02f, SolidTone.Trim); }
        }
        static void Awning(ComponentShape o, Vec3 h)
        {
            // striped fabric falling from the wall (-Z) to the front bar (+Z) with a short valance
            int n = Math.Max(2, (int)MathF.Round(2f * h.X / 0.3f)); float drop = 2f * h.Y - 0.18f; for (int i = 0; i < n; i++) { float a = MathX.Lerp(-h.X, h.X, i / (float)n), b = MathX.Lerp(-h.X, h.X, (i + 1f) / n); SolidTone tone = (i & 1) == 0 ? SolidTone.Main : SolidTone.Trim; o.Bar(new Vec3((a + b) * 0.5f, h.Y, -h.Z), new Vec3((a + b) * 0.5f, h.Y - drop, h.Z), b - a, 0.008f, Vec3.Right, tone); o.Box(new Vec3(a, -h.Y, h.Z - 0.008f), new Vec3(b, h.Y - drop, h.Z), tone); }
        }

        // ------------------------------------------------------------ contents

        static bool Furniture(ComponentShape o, in ComponentStyle st, Vec3 h, bool fine)
        {
            switch (st.Name)
            {
                case "bed": o.Box(new Vec3(-h.X, -h.Y, -h.Z), new Vec3(h.X, -h.Y + 0.28f, h.Z), SolidTone.Bare, MaterialKind.Hardwood); o.Box(new Vec3(-h.X + 0.03f, -h.Y + 0.28f, -h.Z + 0.03f), new Vec3(h.X - 0.03f, h.Y - 0.06f, h.Z - 0.03f)); o.Box(new Vec3(-h.X * 0.8f, h.Y - 0.06f, -h.Z + 0.08f), new Vec3(h.X * 0.8f, h.Y, -h.Z + 0.45f), SolidTone.Trim); return true;
                case "sofa": o.Box(-h, new Vec3(h.X, -h.Y + 0.42f, h.Z)); o.Box(new Vec3(-h.X, -h.Y + 0.42f, -h.Z), new Vec3(h.X, h.Y, -h.Z + 0.24f)); for (int s = -1; s <= 1; s += 2) o.Box(new Vec3(s > 0 ? h.X - 0.2f : -h.X, -h.Y + 0.42f, -h.Z + 0.24f), new Vec3(s > 0 ? h.X : -h.X + 0.2f, -h.Y + 0.62f, h.Z)); return true;
                case "table": o.Box(new Vec3(-h.X, h.Y - 0.035f, -h.Z), h); for (int i = 0; i < 4; i++) { float x = ((i & 1) == 0 ? -1f : 1f) * (h.X - 0.08f), z = ((i & 2) == 0 ? -1f : 1f) * (h.Z - 0.08f); o.Box(new Vec3(x - 0.03f, -h.Y, z - 0.03f), new Vec3(x + 0.03f, h.Y - 0.035f, z + 0.03f)); } return true;
                case "counter": o.Box(-h, new Vec3(h.X, h.Y - 0.04f, h.Z - 0.03f), SolidTone.Bare); o.Box(new Vec3(-h.X, h.Y - 0.04f, -h.Z), h, SolidTone.Trim, MaterialKind.Plastic); return true;
                case "fridge": o.Box(-h, new Vec3(h.X, h.Y, h.Z - 0.06f), SolidTone.Trim); o.Box(new Vec3(-h.X, -h.Y + 0.05f, h.Z - 0.055f), new Vec3(h.X, h.Y * 0.3f, h.Z), SolidTone.Trim); o.Box(new Vec3(-h.X, h.Y * 0.3f + 0.01f, h.Z - 0.055f), h, SolidTone.Trim); return true;
                case "stove": o.Box(-h, new Vec3(h.X, h.Y - 0.12f, h.Z), SolidTone.Trim); o.Box(new Vec3(-h.X, h.Y - 0.12f, -h.Z), new Vec3(h.X, h.Y, -h.Z + 0.08f), SolidTone.Trim); return true;
                case "tub": o.Box(-h, new Vec3(h.X, -h.Y + 0.1f, h.Z), SolidTone.Trim); for (int s = -1; s <= 1; s += 2) { o.Box(new Vec3(s > 0 ? h.X - 0.08f : -h.X, -h.Y + 0.1f, -h.Z), new Vec3(s > 0 ? h.X : -h.X + 0.08f, h.Y, h.Z), SolidTone.Trim); o.Box(new Vec3(-h.X + 0.08f, -h.Y + 0.1f, s > 0 ? h.Z - 0.07f : -h.Z), new Vec3(h.X - 0.08f, h.Y, s > 0 ? h.Z : -h.Z + 0.07f), SolidTone.Trim); } return true;
                case "water-heater": o.Rod(new Vec3(0, -h.Y, 0), new Vec3(0, h.Y, 0), MathF.Min(h.X, h.Z), MathF.Min(h.X, h.Z), SolidTone.Trim); return true;
                case "booth": for (int s = -1; s <= 1; s += 2) { o.Box(new Vec3(s > 0 ? h.X - 0.5f : -h.X, -h.Y, -h.Z), new Vec3(s > 0 ? h.X : -h.X + 0.5f, -h.Y + 0.45f, h.Z), SolidTone.Accent); o.Box(new Vec3(s > 0 ? h.X - 0.1f : -h.X, -h.Y + 0.45f, -h.Z), new Vec3(s > 0 ? h.X : -h.X + 0.1f, h.Y, h.Z), SolidTone.Accent); } o.Box(new Vec3(-0.35f, -h.Y + 0.72f, -h.Z), new Vec3(0.35f, -h.Y + 0.76f, h.Z), SolidTone.Trim, MaterialKind.Plastic); o.Box(new Vec3(-0.05f, -h.Y, -0.05f), new Vec3(0.05f, -h.Y + 0.72f, 0.05f), SolidTone.Dark, MaterialKind.StructuralSteel); return true;
                case "rack": for (int i = 0; i < 4; i++) { float x = (i & 1) == 0 ? -h.X : h.X - 0.04f, z = (i & 2) == 0 ? -h.Z : h.Z - 0.04f; o.Box(new Vec3(x, -h.Y, z), new Vec3(x + 0.04f, h.Y, z + 0.04f), SolidTone.Dark); } for (int i = 0; i < 5; i++) { float y = MathX.Lerp(-h.Y + 0.1f, h.Y - 0.3f, i / 4f); o.Box(new Vec3(-h.X + 0.04f, y, -h.Z + 0.03f), new Vec3(h.X - 0.04f, y + 0.2f, h.Z - 0.02f)); } return true;
                default: return false;
            }
        }
    }
}
