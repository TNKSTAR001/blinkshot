using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Joists front to back with decking in a grid and one covering part per deck panel.</summary>
    internal sealed class FlatRoofSpec
    {
        public string Name = "Roof", JoistName = "Roof joist", JoistStyle = "truss-parallel chord=0.05"; public float X0, X1, Z0, Z1, Y;
        /// <summary>Lines where the front and back walls carry the joists, and the first and last joist.</summary>
        public float BearFront, BearBack, FirstJoist, LastJoist; public float JoistDepth = 0.3f, JoistWidth = 0.09f, JoistSpacing = 1.2f, JoistMass = 11f; public MaterialKind JoistMaterial = MaterialKind.StructuralSteel;
        public int Columns = 4, Rows = 3; public MaterialKind DeckMaterial = MaterialKind.Plywood, CoverMaterial = MaterialKind.Rubber; public string DeckStyle = "plywood", CoverStyle = "membrane";
        public float DeckThickness = 0.019f, DeckMass = 11f, DeckStrength = 2.6f, CoverThickness = 0.012f, CoverMass = 7f, CoverStrength = 1.5f, LeakPerArea = 0.0001f, DiaphragmShear = 6f;
        public Func<float, float, int> Room = (x, z) => -1; public Func<float, int, int> Bearing; public JointSpec Seat = new JointSpec(ConnectionKind.Bolt, 6f, 6f);
        public float Top => Y + JoistDepth + DeckThickness + CoverThickness;
    }
    internal sealed class FlatRoofResult
    {
        public int[] Joists; public float[] JoistX; public int[] Deck, Cover;
        public int JoistNear(float x) { int best = 0; for (int i = 1; i < JoistX.Length; i++) if (MathF.Abs(JoistX[i] - x) < MathF.Abs(JoistX[best] - x)) best = i; return best; }
    }

    internal sealed partial class ArchetypeBuilder
    {
        /// <summary>Straight member from a to b. Local +X runs along it and +Y is as near to "up" as the direction allows.</summary>
        public int Bar(string name, ComponentKind kind, MaterialKind material, Vec3 a, Vec3 b, float halfDepth, float halfWidth, float mass, string style, Vec3 up = default)
        {
            Vec3 d = b - a; float len = d.Length; if (up.SqrLength < 0.1f) up = MathF.Abs(d.Y) > 0.98f * len ? Vec3.Forward : Vec3.Up; Vec3 z = Vec3.Cross(d, up).Normalized;
            return Part(name, kind, material, (a + b) * 0.5f, Quat.LookRotation(z, Vec3.Cross(z, d).Normalized), new Vec3(len * 0.5f, halfDepth, halfWidth), mass, style);
        }
        /// <summary>Round member: local +Y runs from a to b, which is how poles, pipes and shells are drawn.</summary>
        public int Pole(string name, ComponentKind kind, MaterialKind material, Vec3 a, Vec3 b, float radius, float mass, string style)
        {
            Vec3 d = b - a, y = d.Normalized, z = Vec3.Cross(MathF.Abs(y.X) > 0.9f ? Vec3.Forward : Vec3.Right, y).Normalized; return Part(name, kind, material, (a + b) * 0.5f, Quat.LookRotation(z, y), new Vec3(radius, d.Length * 0.5f, radius), mass, style);
        }
        /// <summary>Concrete under something. Never moves and has no joints to fail.</summary>
        public int Footing(string name, Vec3 min, Vec3 max, string style = "slab")
        {
            Vec3 s = max - min; int id = Box(name, ComponentKind.Foundation, MaterialKind.Concrete, min, max, s.X * s.Y * s.Z * 2350f, style); Join(id, -1, new JointSpec(ConnectionKind.Gravity, 4000f, 4000f), new Vec3((min.X + max.X) * 0.5f, min.Y, (min.Z + max.Z) * 0.5f), Vec3.Up); return id;
        }

        /// <summary>Masonry or panel walls that stand straight on concrete, tied by dowels. Capacity is per metre of wall.</summary>
        public void Stand(WallResult r, int foundation, in JointSpec perMetre)
        {
            WallSpec w = r.Spec; foreach (WallPiece p in r.Pieces)
            {
                if (p.Y0 > w.Y0 + 1e-3f) continue; float inset = MathF.Min(0.4f, p.Width * 0.2f); for (int e = 0; e < 2; e++) Join(p.Frame, foundation, perMetre.Scaled(p.Width * 0.5f), r.Point(e == 0 ? p.U0 + inset : p.U1 - inset, w.Y0, w.StudDepth * 0.5f), Vec3.Up);
            }
        }

        public FlatRoofResult FlatRoof(FlatRoofSpec r)
        {
            int spaces = Math.Max(1, (int)MathF.Round((r.LastJoist - r.FirstJoist) / r.JoistSpacing)); var res = new FlatRoofResult { Joists = new int[spaces + 1], JoistX = new float[spaces + 1], Deck = new int[r.Columns * r.Rows], Cover = new int[r.Columns * r.Rows] }; float ym = r.Y + r.JoistDepth * 0.5f;
            for (int i = 0; i <= spaces; i++)
            {
                float x = MathX.Lerp(r.FirstJoist, r.LastJoist, i / (float)spaces); res.JoistX[i] = x; int id = Bar(r.JoistName + " " + (i + 1), ComponentKind.Truss, r.JoistMaterial, new Vec3(x, ym, r.Z0 + 0.02f), new Vec3(x, ym, r.Z1 - 0.02f), r.JoistDepth * 0.5f, r.JoistWidth * 0.5f, (r.Z1 - r.Z0) * r.JoistMass, r.JoistStyle);
                res.Joists[i] = id; this[id].MinSupports = 2; ExposeDrag(id, 0.4f * r.JoistDepth * (r.Z1 - r.Z0), 1.8f, Vec3.Forward); for (int side = 1; side >= -1; side -= 2) { int wall = r.Bearing(x, side); if (wall >= 0) Join(id, wall, r.Seat, new Vec3(x, r.Y, side > 0 ? r.BearFront : r.BearBack), Vec3.Up); }
            }
            float w = (r.X1 - r.X0) / r.Columns, d = (r.Z1 - r.Z0) / r.Rows, y0 = r.Y + r.JoistDepth, y1 = y0 + r.DeckThickness;
            for (int row = 0; row < r.Rows; row++) for (int c = 0; c < r.Columns; c++)
            {
                float x0 = r.X0 + c * w, z0 = r.Z0 + row * d, xm = x0 + w * 0.5f, zm = z0 + d * 0.5f, area = w * d; string tag = (char)('A' + c) + (row + 1).ToString();
                int deck = Flat(r.Name + " deck, panel " + tag, ComponentKind.RoofDeck, r.DeckMaterial, new Vec3(x0, y0, z0), new Vec3(x0 + w, y1, z0 + d), area * r.DeckMass, r.DeckStyle), cover = Flat(r.Name + " covering, " + tag, ComponentKind.RoofCover, r.CoverMaterial, new Vec3(x0, y1, z0), new Vec3(x0 + w, y1 + r.CoverThickness, z0 + d), area * r.CoverMass, r.CoverStyle);
                res.Deck[row * r.Columns + c] = deck; res.Cover[row * r.Columns + c] = cover; SetBehind(cover, deck);
                var patch = new AeroPatch { Kind = AeroKind.Roof, AxisA = new Vec2(1f, 0f), AxisB = new Vec2(0f, 1f), EdgeAMinus = LowStrip(x0, x0 + w, r.X0), EdgeAPlus = HighStrip(x0, x0 + w, r.X1), EdgeBMinus = LowStrip(z0, z0 + d, r.Z0), EdgeBPlus = HighStrip(z0, z0 + d, r.Z1) }; CpZone zone = RoofZone(patch); Expose(cover, area, zone, patch); Expose(deck, area, zone, patch);
                Close(deck, r.Room(xm, zm), area * 0.9f, area * r.LeakPerArea); Join(cover, deck, new JointSpec(ConnectionKind.Staple, r.CoverStrength * area, r.CoverStrength * area, 0.5f, 0.2f), new Vec3(xm, y1, zm), Vec3.Up); int n = 0; for (int t = 0; t <= spaces; t++) if (res.JoistX[t] > x0 - 0.03f && res.JoistX[t] < x0 + w + 0.03f) n++;
                for (int t = 0; t <= spaces; t++) if (res.JoistX[t] > x0 - 0.03f && res.JoistX[t] < x0 + w + 0.03f) Join(deck, res.Joists[t], new JointSpec(ConnectionKind.Screw, r.DeckStrength * area / n, r.DeckStrength * area / n, 0.4f), new Vec3(res.JoistX[t], y0, zm), Vec3.Up);
            }
            for (int t = 0; t < spaces; t++) for (int row = 0; row < r.Rows; row += Math.Max(1, r.Rows - 1))
            {
                float x = (res.JoistX[t] + res.JoistX[t + 1]) * 0.5f; int c = MathX.Clamp((int)((x - r.X0) / w), 0, r.Columns - 1); Join(res.Joists[t + 1], res.Joists[t], new JointSpec(ConnectionKind.Screw, r.DiaphragmShear * d, r.DiaphragmShear * d, 0.35f), new Vec3(x, y0, r.Z0 + (row + 0.5f) * d), Vec3.Right, JointRole.Skin, res.Deck[row * r.Columns + c]); if (r.Rows == 1) break;
            }
            return res;
        }
    }
}
