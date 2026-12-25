using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Gable roof with its ridge along the builder frame's X axis. All lengths in metres; Pitch is rise over run. The plane of the roof is the upper
    /// edge of the truss chords, so decking sits on it and covering on the decking without sharing faces.
    /// </summary>
    internal sealed class GableRoofSpec
    {
        public string Front = "{F}", Back = "{B}", Left = "{L}", Right = "{R}";
        public float Length, Depth, PlateY, Heel = 0.11f, Pitch = 5f / 12f, EaveOverhang = 0.45f, RakeOverhang = 0.3f;
        public float TrussSpacing = 0.61f, ChordDepth = 0.089f, TrussThickness = 0.038f, TrussMassPerMetre = 7.5f; public string TrussName = "Truss", TrussStyle = "truss-fink", EndTrussStyle = "truss-gable";
        public float PanelLength = 2.44f, PanelWidth = 1.22f; public int Rows = 4;
        public MaterialKind DeckMaterial = MaterialKind.Osb; public string DeckName = "roof deck", DeckStyle = "osb"; public float DeckThickness = 0.011f, DeckMass = 7f; public JointSpec DeckLine = new JointSpec(ConnectionKind.CommonNail, 2f, 2.4f, 0.35f);
        public MaterialKind CoverMaterial = MaterialKind.AsphaltShingle; public string CoverName = "shingles", CoverStyle = "shingles"; public float CoverThickness = 0.009f, CoverMass = 12f, CoverStrength = 1.3f; public ConnectionKind CoverFixing = ConnectionKind.CommonNail; public float CoverVariability = 0.3f;
        public JointSpec HeelJoint = new JointSpec(ConnectionKind.HurricaneClip, 5f, 2.8f);
        /// <summary>Room under the roof at x, and the wall part that carries a heel at (x, side) with side +1 front, -1 back.</summary>
        public Func<float, int> Room = x => -1; public Func<float, int, int> Bearing;
        public float LeakPerArea = 0.0002f;
        /// <summary>In-plane strength of the decking, kN per metre of its width. 11 mm OSB with 8d nails breaks near 9, board sheathing near 3.</summary>
        public float DiaphragmShear = 8f;
        public bool RidgeCap = true; public string RidgeStyle = "ridge-vent"; public float RidgeLeak;
        public float Tan => Pitch; public float Cos => 1f / MathF.Sqrt(1f + Pitch * Pitch); public float Sin => Pitch * Cos;
        public float ApexY => PlateY + Heel + Depth * 0.5f * Pitch; public float SlopeLength => Rows * PanelWidth;
        /// <summary>Height of the chord's upper edge at a distance from the ridge line.</summary>
        public float ChordTop(float z) => ApexY - MathF.Abs(z) * Pitch;
        public float SoffitY => ChordTop(Depth * 0.5f + EaveOverhang) - ChordDepth / Cos;
    }

    internal sealed class GableRoofResult
    {
        public GableRoofSpec Spec; public int[] Trusses; public float[] TrussX; public int Columns;
        public int NearestTruss(float x) { int best = 0; for (int i = 1; i < TrussX.Length; i++) if (MathF.Abs(TrussX[i] - x) < MathF.Abs(TrussX[best] - x)) best = i; return best; }
        /// <summary>[slope 0 front / 1 back][row * Columns + column]; columns run toward +X, rows from eave to ridge.</summary>
        public readonly int[][] Deck = new int[2][], Cover = new int[2][];
        public int TrussNear(float x) => Trusses[NearestTruss(x)];
    }

    /// <summary>Position on one roof slope: x along the ridge, s up the slope from the eave edge, h above the chord plane.</summary>
    internal readonly struct RoofSlope
    {
        public readonly Vec3 Origin, Up, Normal; public readonly Quat Facing; public readonly int Side;
        public RoofSlope(GableRoofSpec r, int side)
        {
            Side = side; float z = r.Depth * 0.5f + r.EaveOverhang; Origin = new Vec3(0f, r.ChordTop(z), side * z); Up = new Vec3(0f, r.Sin, -side * r.Cos); Normal = new Vec3(0f, r.Cos, side * r.Sin); Facing = Quat.LookRotation(Normal, Up);
        }
        public Vec3 At(float x, float s, float h = 0f) => Origin + new Vec3(x, 0f, 0f) + Up * s + Normal * h;
    }

    internal sealed partial class ArchetypeBuilder
    {
        /// <summary>Trusses or rafter pairs, sheet decking in rows and columns, and one covering part per sheet.</summary>
        public GableRoofResult GableRoof(GableRoofSpec r)
        {
            int spaces = (int)MathF.Round(r.Length / r.TrussSpacing); var res = new GableRoofResult { Spec = r, Trusses = new int[spaces + 1], TrussX = new float[spaces + 1] };
            float top = r.ApexY, tail = r.SoffitY, bottom = MathF.Min(r.PlateY, tail), halfSpan = r.Depth * 0.5f + r.EaveOverhang, half = r.TrussThickness * 0.5f;
            for (int i = 0; i <= spaces; i++)
            {
                bool end = i == 0 || i == spaces; float x = MathX.Lerp(-r.Length * 0.5f + half, r.Length * 0.5f - half, i / (float)spaces); res.TrussX[i] = x;
                string style = (end ? r.EndTrussStyle : r.TrussStyle) + ComponentStyle.Num("span", r.Depth) + ComponentStyle.Num("pitch", r.Pitch) + ComponentStyle.Num("tail", r.EaveOverhang) + ComponentStyle.Num("heel", r.Heel) + ComponentStyle.Num("chord", r.ChordDepth) + ComponentStyle.Num("base", r.PlateY - (top + bottom) * 0.5f);
                int id = Part(r.TrussName + " " + (i + 1), ComponentKind.Truss, MaterialKind.Softwood, new Vec3(x, (top + bottom) * 0.5f, 0f), Facing(i == 0 ? -Vec3.Right : Vec3.Right), new Vec3(halfSpan, (top - bottom) * 0.5f, half), r.TrussMassPerMetre * r.Depth, style);
                res.Trusses[i] = id; this[id].MinSupports = 2; ExposeDrag(id, 0.22f * r.Depth * (top - r.PlateY), 1.6f);
                if (r.Bearing == null) continue;
                for (int side = 1; side >= -1; side -= 2) { int wall = r.Bearing(x, side); if (wall >= 0) Join(id, wall, r.HeelJoint, new Vec3(x, r.PlateY, side * (r.Depth * 0.5f - 0.045f)), Vec3.Up); }
            }
            float total = r.Length + 2f * r.RakeOverhang; int cols = (int)MathF.Round(total / r.PanelLength); float len = total / cols; res.Columns = cols;
            for (int k = 0; k < 2; k++)
            {
                var slope = new RoofSlope(r, k == 0 ? 1 : -1); string face = k == 0 ? r.Front : r.Back; res.Deck[k] = new int[r.Rows * cols]; res.Cover[k] = new int[r.Rows * cols];
                for (int row = 0; row < r.Rows; row++) for (int c = 0; c < cols; c++)
                {
                    float x0 = -total * 0.5f + c * len, x1 = x0 + len, s0 = row * r.PanelWidth, s1 = s0 + r.PanelWidth, xm = (x0 + x1) * 0.5f, sm = (s0 + s1) * 0.5f, area = len * r.PanelWidth; string tag = (char)('A' + c) + (row + 1).ToString();
                    int deck = Part(face + " " + r.DeckName + ", panel " + tag, ComponentKind.RoofDeck, r.DeckMaterial, slope.At(xm, sm, r.DeckThickness * 0.5f), slope.Facing, new Vec3(len * 0.5f, r.PanelWidth * 0.5f, r.DeckThickness * 0.5f), area * r.DeckMass, r.DeckStyle);
                    int cover = Part(face + " " + r.CoverName + ", " + tag, ComponentKind.RoofCover, r.CoverMaterial, slope.At(xm, sm, r.DeckThickness + r.CoverThickness * 0.5f), slope.Facing, new Vec3(len * 0.5f, r.PanelWidth * 0.5f, r.CoverThickness * 0.5f), area * r.CoverMass, r.CoverStyle);
                    res.Deck[k][row * cols + c] = deck; res.Cover[k][row * cols + c] = cover; SetBehind(cover, deck);
                    AeroPatch patch = RoofPatch(r, slope, x0, x1, s0, s1); CpZone zone = RoofZone(patch); Expose(cover, area, zone, patch); Expose(deck, area, zone, patch); Close(deck, r.Room(xm), area * (1f - patch.Overhang) * 0.95f, area * r.LeakPerArea);
                    Join(cover, deck, new JointSpec(r.CoverFixing, r.CoverStrength * area, r.CoverStrength * area, 0.4f, r.CoverVariability), slope.At(xm, sm, r.DeckThickness), slope.Normal);
                    for (int t = 0; t < res.TrussX.Length; t++)
                    {
                        float x = res.TrussX[t]; if (x < x0 - 0.03f || x > x1 + 0.03f) continue; bool seam = x < x0 + 0.05f || x > x1 - 0.05f; bool outer = t == 0 || t == res.TrussX.Length - 1;
                        Join(deck, res.Trusses[t], r.DeckLine.Scaled(seam && !outer ? 0.8f : 1f), slope.At(x, sm), slope.Normal);
                    }
                }
            }
            // sheathing nailed across neighbouring trusses is a stiff sheet in its own plane: it walks sideways load to the end walls and keeps an eave together after one heel lets go
            if (r.DiaphragmShear > 0f)
                for (int k = 0; k < 2; k++)
                {
                    var slope = new RoofSlope(r, k == 0 ? 1 : -1);
                    for (int t = 0; t + 1 < res.TrussX.Length; t++) for (int band = 0; band < 2; band++)
                    {
                        float x = (res.TrussX[t] + res.TrussX[t + 1]) * 0.5f, s = r.SlopeLength * (band == 0 ? 0.27f : 0.77f); int row = MathX.Clamp((int)(s / r.PanelWidth), 0, r.Rows - 1), col = MathX.Clamp((int)((x + total * 0.5f) / len), 0, cols - 1); float width = r.SlopeLength * 0.5f;
                        Join(res.Trusses[t + 1], res.Trusses[t], new JointSpec(ConnectionKind.CommonNail, r.DiaphragmShear * width * 1.2f, r.DiaphragmShear * width, 0.35f), slope.At(x, s, -r.ChordDepth * 0.5f), Vec3.Right, JointRole.Skin, res.Deck[k][row * cols + col]);
                    }
                }
            if (r.RidgeCap) RidgeCaps(r, res, total); return res;
        }

        AeroPatch RoofPatch(GableRoofSpec r, in RoofSlope slope, float x0, float x1, float s0, float s1)
        {
            float half = r.Length * 0.5f + r.RakeOverhang, slopeStrip = EdgeStrip / r.Cos; float Low(float a, float b, float lo) => MathX.Saturate((MathF.Min(b, lo + slopeStrip) - a) / (b - a)); float High(float a, float b, float hi) => MathX.Saturate((b - MathF.Max(a, hi - slopeStrip)) / (b - a));
            float eave = MathX.Saturate((r.EaveOverhang / r.Cos - s0) / (s1 - s0)), rakeLow = MathX.Saturate((-r.Length * 0.5f - x0) / (x1 - x0)), rakeHigh = MathX.Saturate((x1 - r.Length * 0.5f) / (x1 - x0)), rake = MathF.Max(rakeLow, rakeHigh);
            Vec2 over = new Vec2(rakeHigh > 0f ? rake : rakeLow > 0f ? -rake : 0f, eave > 0f ? slope.Side * eave : 0f);
            return new AeroPatch
            {
                Kind = AeroKind.Roof, AxisA = new Vec2(1f, 0f), AxisB = new Vec2(0f, slope.Side), EdgeAMinus = LowStrip(x0, x1, -half), EdgeAPlus = HighStrip(x0, x1, half), EdgeBPlus = Low(s0, s1, 0f), EdgeBMinus = High(s0, s1, r.SlopeLength), RidgeAtB = true,
                Overhang = 1f - (1f - eave) * (1f - rake), OverhangDir = over.Normalized
            };
        }
        static CpZone RoofZone(in AeroPatch p)
        {
            float a = MathF.Max(p.EdgeAPlus, p.EdgeAMinus), b = p.RidgeAtB ? p.EdgeBPlus : MathF.Max(p.EdgeBPlus, p.EdgeBMinus);
            if (a > 0.3f && b > 0.3f) return CpZone.RoofCorner; if (a > 0.3f || b > 0.3f) return CpZone.RoofEdge; return p.RidgeAtB && p.EdgeBMinus > 0.3f ? CpZone.RoofRidge : CpZone.RoofField;
        }

        void RidgeCaps(GableRoofSpec r, GableRoofResult res, float total)
        {
            int n = Math.Max(2, (int)MathF.Round(total / 4.9f)); float len = total / n, lift = (r.DeckThickness + r.CoverThickness) / r.Cos, y = r.ApexY + lift, wing = 0.15f, t = 0.012f;
            for (int i = 0; i < n; i++)
            {
                float x0 = -total * 0.5f + i * len, xm = x0 + len * 0.5f; float hy = (wing * r.Tan + t + 0.006f) * 0.5f;
                int id = Part("Ridge cap " + (i + 1), ComponentKind.RoofCover, r.CoverMaterial, new Vec3(xm, y + t + 0.006f - hy, 0f), Quat.Identity, new Vec3(len * 0.5f, hy, wing), len * wing * 2f * r.CoverMass * 1.2f, r.RidgeStyle + ComponentStyle.Num("pitch", r.Pitch) + ComponentStyle.Num("thick", t));
                Expose(id, len * wing * 2f, CpZone.RoofRidge, new AeroPatch { Kind = AeroKind.Roof, AxisA = new Vec2(1f, 0f), AxisB = new Vec2(0f, 1f), EdgeBMinus = 1f, RidgeAtB = true, EdgeAMinus = i == 0 ? 0.2f : 0f, EdgeAPlus = i == n - 1 ? 0.2f : 0f });
                int col = MathX.Clamp((int)((xm + total * 0.5f) / (total / res.Columns)), 0, res.Columns - 1); float area = len * wing * 2f;
                Join(id, res.Deck[0][(r.Rows - 1) * res.Columns + col], new JointSpec(r.CoverFixing, r.CoverStrength * area * 0.6f, area, 0.2f, r.CoverVariability), new Vec3(xm, y, 0.05f), Vec3.Up); Join(id, res.Deck[1][(r.Rows - 1) * res.Columns + col], new JointSpec(r.CoverFixing, r.CoverStrength * area * 0.6f, area, 0.2f, r.CoverVariability), new Vec3(xm, y, -0.05f), Vec3.Up);
                if (r.RidgeLeak > 0f) Close(id, r.Room(xm), r.RidgeLeak / n * 1.5f, r.RidgeLeak / n);
            }
        }

        /// <summary>Boxed eaves: a fascia with gutter and a vented soffit in runs, plus rake boards up the gables.</summary>
        public void Eaves(GableRoofSpec r, GableRoofResult roof, float frontFace, float backFace, int runs, bool soffit, bool gutter, float soffitLeak, float strength = 1.6f)
        {
            float total = r.Length + 2f * r.RakeOverhang, zEdge = r.Depth * 0.5f + r.EaveOverhang, edgeTop = r.ChordTop(zEdge); const float board = 0.022f; float h = r.ChordDepth / r.Cos + 0.02f;
            for (int side = 1; side >= -1; side -= 2) for (int i = 0; i < runs; i++)
            {
                string face = side > 0 ? r.Front : r.Back; float x0 = -total * 0.5f + total * i / runs, x1 = x0 + total / runs, xm = (x0 + x1) * 0.5f, len = x1 - x0; Vec3 n = new Vec3(0f, 0f, side);
                string tag = runs == 1 ? "" : " " + (i + 1); float depth = gutter ? 0.115f : 0f;
                int fascia = Part(face + (gutter ? " gutter and fascia" : " fascia") + tag, ComponentKind.Fascia, gutter ? MaterialKind.Aluminium : MaterialKind.Softwood, new Vec3(xm, edgeTop - h * 0.5f - 0.004f, side * (zEdge + (board + depth) * 0.5f)), Facing(n), new Vec3(len * 0.5f, h * 0.5f, (board + depth) * 0.5f), len * (gutter ? 2.6f : 1.8f), gutter ? "fascia-gutter board=0.022" : "fascia-board");
                Expose(fascia, len * h, CpZone.RoofEdge, new AeroPatch { Kind = AeroKind.Wall, AxisA = new Vec2(side, 0f), EdgeAMinus = 0f });
                int k = side > 0 ? 0 : 1; for (int e = 0; e < 2; e++) { int t = roof.NearestTruss(e == 0 ? x0 + len * 0.2f : x1 - len * 0.2f); Join(fascia, roof.Trusses[t], new JointSpec(ConnectionKind.CommonNail, strength * len * 0.5f, strength * len * 0.6f, 0.15f, 0.3f), new Vec3(roof.TrussX[t], edgeTop - h * 0.5f, side * zEdge), n); }
                if (!soffit) continue; float inner = side > 0 ? frontFace : backFace, width = zEdge - inner, y = edgeTop - h - 0.004f;
                int panel = Part(face + " soffit" + tag, ComponentKind.Fascia, MaterialKind.VinylSiding, new Vec3(xm, y + 0.006f, side * (inner + width * 0.5f)), Quat.LookRotation(-Vec3.Up, n), new Vec3((len - 2f * r.RakeOverhang * (runs == 1 ? 1f : i == 0 || i == runs - 1 ? 0.5f : 0f)) * 0.5f, width * 0.5f, 0.006f), len * width * 2.5f, "soffit-vented");
                Expose(panel, len * width, CpZone.Overhang, new AeroPatch { Kind = AeroKind.Canopy, Coefficient = 0.9f, OverhangDir = new Vec2(0f, side), Overhang = 1f }); Close(panel, r.Room(xm), len * width * 0.6f, soffitLeak * len / (2f * total));
                int hung = roof.NearestTruss(xm); Join(panel, roof.Trusses[hung], new JointSpec(ConnectionKind.Staple, strength * len * width * 1.1f, 1.5f, 0.2f), new Vec3(roof.TrussX[hung], y, side * (inner + width * 0.5f)), -Vec3.Up);
            }
            for (int end = 1; end >= -1; end -= 2) for (int side = 1; side >= -1; side -= 2)
            {
                var slope = new RoofSlope(r, side); float x = end * (total * 0.5f + board * 0.5f), len = r.SlopeLength; string name = (end > 0 ? r.Right : r.Left) + " rake board, " + (side > 0 ? Low(r.Front) : Low(r.Back)) + " side";
                Vec3 n = new Vec3(end, 0f, 0f); int id = Part(name, ComponentKind.Fascia, MaterialKind.Softwood, slope.At(x, len * 0.5f, 0.012f - 0.07f), Quat.LookRotation(n, slope.Normal), new Vec3(len * 0.5f, 0.07f, board * 0.5f), len * 1.6f, "rake-board");
                Expose(id, len * 0.14f, CpZone.RoofEdge, new AeroPatch { Kind = AeroKind.Wall, AxisA = new Vec2(0f, 1f) }); int col = end > 0 ? roof.Columns - 1 : 0;
                for (int q = 0; q < 2; q++) { int row = q == 0 ? 0 : r.Rows - 1; Join(id, roof.Deck[side > 0 ? 0 : 1][row * roof.Columns + col], new JointSpec(ConnectionKind.CommonNail, 1.1f, 1.4f, 0.2f, 0.3f), slope.At(end * total * 0.5f, (row + 0.5f) * r.PanelWidth), n); }
            }
        }
        static string Low(string token) => token.Length == 3 && token[0] == '{' ? "{" + char.ToLowerInvariant(token[1]) + "}" : token.ToLowerInvariant();

        // ------------------------------------------------------------ gable ends

        /// <summary>One outer or framing layer of a gable triangle.</summary>
        internal struct GableLayer { public string Name; public ComponentKind Kind; public MaterialKind Material; public string Style; public float Inner, Thickness, AreaMass, Strength, SideReach; public ConnectionKind Fixing; }

        static List<Vec2> GableOutline(GableRoofSpec r, float u0, float u1, float y0, float drop)
        {
            // region between y0 and the underside of the roof, cut at u0 and u1
            var p = new List<Vec2>(6); float Limit(float u) => r.ChordTop(u) - drop; p.Add(new Vec2(u0, y0)); p.Add(new Vec2(u1, y0)); if (Limit(u1) > y0 + 1e-3f) p.Add(new Vec2(u1, Limit(u1))); if (u0 < -1e-3f && u1 > 1e-3f) p.Add(new Vec2(0f, Limit(0f))); if (Limit(u0) > y0 + 1e-3f) p.Add(new Vec2(u0, Limit(u0))); return p;
        }
        internal static float PolygonArea(List<Vec2> p, out Vec2 centroid)
        {
            float a = 0f, cx = 0f, cy = 0f; for (int i = 0; i < p.Count; i++) { Vec2 q = p[(i + 1) % p.Count]; float c = Vec2.Cross(p[i], q); a += c; cx += (p[i].X + q.X) * c; cy += (p[i].Y + q.Y) * c; }
            centroid = MathF.Abs(a) > 1e-9f ? new Vec2(cx / (3f * a), cy / (3f * a)) : p[0]; return MathF.Abs(a) * 0.5f;
        }

        /// <summary>
        /// Fills the triangle above an end wall with layers cut to the roof slope, split either side of the middle or around a window or vent.
        /// Layers are listed inside out; the first layer is held by <paramref name="holder"/> and each later one by the layer before it.
        /// Returns the first-layer parts.
        /// </summary>
        public List<int> GableEnd(GableRoofSpec r, int end, string name, GableLayer[] layers, WallOpening window, Func<float, int> holder, int room, float leak)
        {
            var first = new List<int>(); Vec3 n = new Vec3(end, 0f, 0f), right = RightOf(n); Quat face = Facing(n); float half = r.Depth * 0.5f, plane = r.Length * 0.5f; var cuts = new List<(float u0, float u1, float y0, float y1, string tag)>();
            if (window == null) { cuts.Add((-half, 0f, r.PlateY, -1f, end > 0 ? ", {f} half" : ", {b} half")); cuts.Add((0f, half, r.PlateY, -1f, end > 0 ? ", {b} half" : ", {f} half")); }
            else
            {
                cuts.Add((-half, window.U0, r.PlateY, -1f, end > 0 ? ", {f} side" : ", {b} side")); cuts.Add((window.U1, half, r.PlateY, -1f, end > 0 ? ", {b} side" : ", {f} side")); cuts.Add((window.U0, window.U1, window.Y1, -1f, " over the " + Lower(window.Name)));
                if (window.Y0 - r.PlateY > 0.04f) cuts.Add((window.U0, window.U1, r.PlateY, window.Y0, " under the " + Lower(window.Name)));
            }
            float outerFace = 0f; int[] boundary = new int[cuts.Count];
            for (int c = 0; c < cuts.Count; c++)
            {
                var cut = cuts[c]; int below = -1;
                for (int l = 0; l < layers.Length; l++)
                {
                    GableLayer layer = layers[l]; float u0 = cut.u0 <= -half + 1e-3f ? cut.u0 - layer.SideReach : cut.u0, u1 = cut.u1 >= half - 1e-3f ? cut.u1 + layer.SideReach : cut.u1;
                    List<Vec2> poly = cut.y1 > 0f ? new List<Vec2> { new Vec2(u0, cut.y0), new Vec2(u1, cut.y0), new Vec2(u1, cut.y1), new Vec2(u0, cut.y1) } : GableOutline(r, u0, u1, cut.y0, 0.002f);
                    float area = PolygonArea(poly, out Vec2 centroid); Vec2 lo = poly[0], hi = poly[0]; foreach (Vec2 q in poly) { lo = new Vec2(MathF.Min(lo.X, q.X), MathF.Min(lo.Y, q.Y)); hi = new Vec2(MathF.Max(hi.X, q.X), MathF.Max(hi.Y, q.Y)); }
                    Vec2 mid = (lo + hi) * 0.5f; Vec3 center = n * (plane + layer.Inner + layer.Thickness * 0.5f) + right * mid.X + new Vec3(0f, mid.Y, 0f), grip = n * (plane + layer.Inner) + right * centroid.X + new Vec3(0f, centroid.Y, 0f);
                    int id = Part(name + " " + layer.Name + cut.tag, layer.Kind, layer.Material, center, face, new Vec3((hi.X - lo.X) * 0.5f, (hi.Y - lo.Y) * 0.5f, layer.Thickness * 0.5f), area * layer.AreaMass, layer.Style + ComponentStyle.Outline(poly, mid));
                    var patch = new AeroPatch { Kind = AeroKind.Wall, AxisA = right.XZ, EdgeAMinus = LowStrip(u0, u1, -half), EdgeAPlus = HighStrip(u0, u1, half) }; Expose(id, area, CpZone.WallField, patch);
                    if (l == 0) { first.Add(id); int h = holder(centroid.X); if (h >= 0) Join(id, h, new JointSpec(layer.Fixing, layer.Strength * area, layer.Strength * area, 0.4f), grip, n); }
                    else { Join(id, below, new JointSpec(layer.Fixing, layer.Strength * area, layer.Strength * area, 0.4f), grip, n); SetBehind(id, below); }
                    below = id; outerFace = layer.Inner + layer.Thickness; if (l == Math.Max(0, layers.Length - 2)) { Close(id, room, area * 0.5f, area * 0.0002f + leak / cuts.Count); boundary[c] = id; }
                }
            }
            if (window != null)
            {
                float area = window.Width * window.Height; int id = Part(window.Name, window.Kind, window.Material, n * (plane + outerFace + window.Proud - window.Thickness * 0.5f) + right * window.U + new Vec3(0f, window.Sill + window.Height * 0.5f, 0f), face, new Vec3(window.Width * 0.5f, window.Height * 0.5f, window.Thickness * 0.5f), area * window.AreaMass, window.Style);
                Expose(id, area, CpZone.WallField, new AeroPatch { Kind = AeroKind.Wall, AxisA = right.XZ }); Close(id, room, area, window.Leak * 2f * (window.Width + window.Height)); this[id].MinSupports = 2; this[id].BreachEnergy = window.Breach; this[id].HailResistance = window.Hail; var spec = new JointSpec(window.Fixing, window.Strength * area * 0.5f, window.Strength * area * 0.4f);
                Join(id, first[0], spec, n * plane + right * window.U0 + new Vec3(0f, window.Sill + window.Height * 0.5f, 0f), n); Join(id, first[1], spec, n * plane + right * window.U1 + new Vec3(0f, window.Sill + window.Height * 0.5f, 0f), n);
            }
            return first;
        }
    }
}
