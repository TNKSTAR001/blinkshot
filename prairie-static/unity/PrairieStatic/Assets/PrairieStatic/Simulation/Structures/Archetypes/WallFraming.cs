using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Window, door or gap in a wall. U is measured along the wall from its centre, to the right for someone inside looking out.</summary>
    internal sealed class WallOpening
    {
        /// <summary>"Kitchen window". Used in sentences too: "wall under the kitchen window".</summary>
        public string Name; public float U, Width, Sill, Height;
        public ComponentKind Kind = ComponentKind.Window; public MaterialKind Material = MaterialKind.Glass; public string Style = "window-double-hung";
        /// <summary>Pressure the unit holds as installed, kPa, and how it is held.</summary>
        public float Strength = 1.7f; public ConnectionKind Fixing = ConnectionKind.GlazingFrame;
        public float Thickness = 0.09f, Proud = 0.012f, AreaMass = 18f, Leak = 0.0012f, Breach, Hail;
        /// <summary>Hangs behind the framing instead of in the wall plane (sectional garage doors).</summary>
        public bool Behind;
        /// <summary>Opens inward, so inward pressure works on the latch and outward pressure on the stop.</summary>
        public bool SwingsIn;
        /// <summary>A hole with nothing in it: open bays of a shed.</summary>
        public bool Open;
        public float U0 => U - Width * 0.5f; public float U1 => U + Width * 0.5f; public float Y0 => Sill; public float Y1 => Sill + Height;
    }

    /// <summary>One straight run of framed wall with its outer layers. Heights are absolute in the builder frame.</summary>
    internal sealed class WallSpec
    {
        public string Name = "Wall", SheathName, CladName; public Vec3 Normal = Vec3.Forward;
        /// <summary>Distance of the outer face of the framing from the frame origin along Normal, and the run along the wall.</summary>
        public float Plane, U0, U1, Y0, Y1;
        public float StudDepth = ArchetypeBuilder.Depth2x4, DrywallDepth = ArchetypeBuilder.Drywall, StudSpacing = 0.406f, MaxBay = 2.5f;
        public MaterialKind FrameMaterial = MaterialKind.Softwood; public string FrameStyle = "stud-wall"; public float FrameMass = 20f;
        public float SheathThickness = 0.011f; public MaterialKind SheathMaterial = MaterialKind.Osb; public string SheathStyle = "osb"; public float SheathMass = 7f;
        public float CladThickness = 0.012f, CladGap; public MaterialKind CladMaterial = MaterialKind.VinylSiding; public string CladStyle = "lap-siding exposure=0.1"; public float CladMass = 2.6f; public ComponentKind CladKind = ComponentKind.Siding;
        /// <summary>Outer layers run past the framing to cover the sill and the plates, and past the ends to close the corner.</summary>
        public float SheathY0, SheathY1, CladY0, CladY1, SheathReach, CladReach;
        /// <summary>Small pieces over and under openings carry sheathing and cladding as one part.</summary>
        public bool MergeSmall = true, HasSheathing = true, HasCladding = true;
        public bool LeftCornerFree = true, RightCornerFree = true;
        public Func<float, float, int> Room = (u, y) => -1; public float LeakPerArea = 0.00012f;
        /// <summary>
        /// Ties between neighbouring pieces. Lap: the double top plate, a beam that hands sideways load along the wall. Seam: sheathing nailed to the
        /// common stud, which is what makes a row of bays act as one shear wall. Header and Cripple: framing over and under openings.
        /// </summary>
        public JointSpec Lap = new JointSpec(ConnectionKind.CommonNail, 8f, 8f, 0.35f), Seam = new JointSpec(ConnectionKind.CommonNail, 6f, 18f, 0.5f), Header = new JointSpec(ConnectionKind.CommonNail, 6f, 7f), Cripple = new JointSpec(ConnectionKind.CommonNail, 3f, 5f);
        /// <summary>Pull-off strength of the layers, kPa.</summary>
        public float SheathStrength = 4.2f, CladStrength = 1.7f; public ConnectionKind SheathFixing = ConnectionKind.CommonNail, CladFixing = ConnectionKind.CommonNail;
        /// <summary>Masonry veneer stands on this part.</summary>
        public int CladBase = -1;
        public readonly List<WallOpening> Openings = new List<WallOpening>();
        /// <summary>Extra places to split long bays, e.g. where a partition meets the wall.</summary>
        public float[] Breaks = Array.Empty<float>();
        public float FrameDepth => StudDepth + DrywallDepth;
        public float OuterFace => Plane + (HasSheathing ? SheathThickness : 0f) + (HasCladding ? CladGap + CladThickness : 0f);
    }

    internal enum WallPieceKind : byte { Pier, Header, Cripple }
    internal struct WallPiece { public WallPieceKind Kind; public float U0, U1, Y0, Y1; public int Frame, Sheath, Clad; public string Label; public float Mid => (U0 + U1) * 0.5f; public float Width => U1 - U0; }

    internal sealed class WallResult
    {
        public readonly WallSpec Spec; public readonly List<WallPiece> Pieces = new List<WallPiece>(); public readonly List<int> OpeningParts = new List<int>();
        public WallResult(WallSpec spec) { Spec = spec; }
        /// <summary>Framing part at a point on the wall, clamped to the wall ends.</summary>
        public int FrameAt(float u, float y)
        {
            u = MathX.Clamp(u, Spec.U0 + 0.005f, Spec.U1 - 0.005f); y = MathX.Clamp(y, Spec.Y0 + 0.005f, Spec.Y1 - 0.005f); int best = -1; float bestGap = float.MaxValue;
            for (int i = 0; i < Pieces.Count; i++)
            {
                WallPiece p = Pieces[i]; float gu = MathF.Max(0f, MathF.Max(p.U0 - u, u - p.U1)), gy = MathF.Max(0f, MathF.Max(p.Y0 - y, y - p.Y1)), g = gu + gy;
                if (g < bestGap) { bestGap = g; best = p.Frame; }
            }
            return best;
        }
        public Vec3 Point(float u, float y, float depthFromOuterFace = 0f) => Spec.Normal * (Spec.Plane - depthFromOuterFace) + ArchetypeBuilder.RightOf(Spec.Normal) * u + new Vec3(0f, y, 0f);
        public int EndFrame(bool right, float y) => FrameAt(right ? Spec.U1 : Spec.U0, y);
    }

    internal sealed partial class ArchetypeBuilder
    {
        /// <summary>
        /// Frames a wall: full-height bays between openings, a header over and a cripple under each opening, sheathing and cladding cut to the
        /// same lines, and the window or door itself. Neighbouring pieces are tied by the lapped top plate and by stud nailing.
        /// </summary>
        public WallResult Wall(WallSpec w)
        {
            var r = new WallResult(w); var openings = new List<WallOpening>(w.Openings); openings.Sort((a, b) => a.U.CompareTo(b.U)); float at = w.U0; int bay = 0;
            foreach (WallOpening o in openings)
            {
                Piers(r, at, o.U0, ref bay); at = o.U1;
                if (w.Y1 - o.Y1 > 0.03f) Piece(r, WallPieceKind.Header, o.U0, o.U1, o.Y1, w.Y1, w.Name + " over the " + Lower(o.Name));
                if (o.Y0 - w.Y0 > 0.03f) Piece(r, WallPieceKind.Cripple, o.U0, o.U1, w.Y0, o.Y0, w.Name + " under the " + Lower(o.Name));
            }
            Piers(r, at, w.U1, ref bay); TiePieces(r);
            foreach (WallOpening o in openings) r.OpeningParts.Add(Fill(r, o));
            return r;
        }
        static string Lower(string s) => string.IsNullOrEmpty(s) || s[0] == '{' ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        void Piers(WallResult r, float from, float to, ref int bay)
        {
            WallSpec w = r.Spec; if (to - from < 0.02f) return; var cuts = new List<float> { from };
            foreach (float b in w.Breaks) if (b > from + 0.25f && b < to - 0.25f) cuts.Add(b);
            cuts.Add(to); cuts.Sort();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], b = cuts[i + 1]; int n = Math.Max(1, (int)MathF.Ceiling((b - a) / w.MaxBay - 0.02f));
                for (int k = 0; k < n; k++) Piece(r, WallPieceKind.Pier, MathX.Lerp(a, b, k / (float)n), MathX.Lerp(a, b, (k + 1) / (float)n), w.Y0, w.Y1, w.Name + ", bay " + (++bay));
            }
        }

        void Piece(WallResult r, WallPieceKind kind, float u0, float u1, float y0, float y1, string label)
        {
            WallSpec w = r.Spec; Quat face = Facing(w.Normal); float width = u1 - u0, height = y1 - y0, area = width * height, mid = (u0 + u1) * 0.5f, ym = (y0 + y1) * 0.5f; int room = w.Room(mid, ym);
            var p = new WallPiece { Kind = kind, U0 = u0, U1 = u1, Y0 = y0, Y1 = y1, Frame = -1, Sheath = -1, Clad = -1, Label = label };
            string frameStyle = kind == WallPieceKind.Pier || w.FrameStyle != "stud-wall" ? w.FrameStyle : kind == WallPieceKind.Header ? "stud-wall-header" : "stud-wall-cripple";
            p.Frame = Part(label, ComponentKind.WallFrame, w.FrameMaterial, r.Point(mid, ym, w.FrameDepth * 0.5f), face, new Vec3(width * 0.5f, height * 0.5f, w.FrameDepth * 0.5f), area * w.FrameMass, frameStyle + ComponentStyle.Num("spacing", w.StudSpacing) + ComponentStyle.Num("drywall", w.DrywallDepth));
            // outer layers: reach the corner and cover plates where this piece touches the wall's edges
            bool left = u0 <= w.U0 + 1e-3f, right = u1 >= w.U1 - 1e-3f, bottom = y0 <= w.Y0 + 1e-3f, top = y1 >= w.Y1 - 1e-3f, split = w.HasSheathing && (kind == WallPieceKind.Pier || !w.MergeSmall || !w.HasCladding);
            if (split)
            {
                float a = u0 - (left ? w.SheathReach : 0f), b = u1 + (right ? w.SheathReach : 0f), lo = bottom ? w.SheathY0 : y0, hi = top ? w.SheathY1 : y1;
                p.Sheath = Part((w.SheathName ?? w.Name + " sheathing") + label.Substring(w.Name.Length), ComponentKind.WallSheathing, w.SheathMaterial, r.Point((a + b) * 0.5f, (lo + hi) * 0.5f, -w.SheathThickness * 0.5f), face, new Vec3((b - a) * 0.5f, (hi - lo) * 0.5f, w.SheathThickness * 0.5f), (b - a) * (hi - lo) * w.SheathMass, w.SheathStyle);
                SetBehind(p.Sheath, p.Frame); Join(p.Sheath, p.Frame, new JointSpec(w.SheathFixing, w.SheathStrength * area, 2.5f * area, 0.45f), r.Point(mid, ym), w.Normal);
            }
            if (w.HasCladding)
            {
                float a = u0 - (left ? w.CladReach : 0f), b = u1 + (right ? w.CladReach : 0f), lo = bottom ? w.CladY0 : y0, hi = top ? w.CladY1 : y1, back = split ? w.CladGap : (w.HasSheathing ? w.SheathThickness : 0f) + w.CladGap;
                float inner = split ? w.SheathThickness + w.CladGap : 0f, t = split ? w.CladThickness : back + w.CladThickness;
                p.Clad = Part((w.CladName ?? w.Name + " siding") + label.Substring(w.Name.Length), w.CladKind, w.CladMaterial, r.Point((a + b) * 0.5f, (lo + hi) * 0.5f, -(inner + t * 0.5f)), face, new Vec3((b - a) * 0.5f, (hi - lo) * 0.5f, t * 0.5f), (b - a) * (hi - lo) * (w.CladMass + (split ? 0f : w.SheathMass)), w.CladStyle + (split ? "" : ComponentStyle.Num("back", back)));
                int onto = split ? p.Sheath : p.Frame; SetBehind(p.Clad, onto); float strength = split ? w.CladStrength : MathF.Max(w.CladStrength, w.SheathStrength * 0.7f);
                float weight = this[p.Clad].Mass * SimConstants.Gravity * 0.001f; bool stands = w.CladBase >= 0 && bottom;
                // ties of a veneer that stands on its own ledge bend easily up and down; anything else hangs by them
                var tie = new JointSpec(w.CladFixing, strength * area, stands ? 0.4f * area : MathF.Max(1.2f * area, 2.5f * weight), 0.4f);
                Join(p.Clad, onto, tie, r.Point(mid, stands ? y0 + height * 0.62f : ym, -inner), w.Normal);
                if (stands) Join(p.Clad, w.CladBase, new JointSpec(ConnectionKind.Mortar, 0.25f * width, 0.5f * weight + 0.6f * width, w.CladThickness * 0.5f), r.Point(mid, lo, -(inner + t * 0.5f)), Vec3.Up);
            }
            var patch = new AeroPatch { Kind = AeroKind.Wall, AxisA = RightOf(w.Normal).XZ, EdgeAMinus = w.LeftCornerFree ? LowStrip(u0, u1, w.U0) : 0f, EdgeAPlus = w.RightCornerFree ? HighStrip(u0, u1, w.U1) : 0f };
            CpZone zone = patch.EdgeAMinus + patch.EdgeAPlus > 0.5f ? CpZone.WallCorner : CpZone.WallField; int boundary = p.Sheath >= 0 ? p.Sheath : p.Clad >= 0 ? p.Clad : p.Frame;
            if (p.Clad >= 0) Expose(p.Clad, area, zone, patch); if (p.Sheath >= 0) Expose(p.Sheath, area, zone, patch);
            // studs with the skin gone still catch wind on their own faces and on the wallboard behind them
            Expose(p.Frame, boundary == p.Frame ? area : area * 0.5f, zone, patch);
            Close(boundary, room, boundary == p.Frame ? area : area * 0.45f, area * w.LeakPerArea);
            r.Pieces.Add(p);
        }

        void TiePieces(WallResult r)
        {
            WallSpec w = r.Spec; Vec3 along = RightOf(w.Normal); float d = w.FrameDepth * 0.5f;
            for (int i = 0; i < r.Pieces.Count; i++) for (int k = 0; k < r.Pieces.Count; k++)
            {
                WallPiece a = r.Pieces[i], b = r.Pieces[k]; if (i == k || MathF.Abs(a.U1 - b.U0) > 1e-3f) continue; float lo = MathF.Max(a.Y0, b.Y0), hi = MathF.Min(a.Y1, b.Y1); if (hi - lo < 0.02f) continue;
                bool plate = a.Y1 >= w.Y1 - 1e-3f && b.Y1 >= w.Y1 - 1e-3f, piers = a.Kind == WallPieceKind.Pier && b.Kind == WallPieceKind.Pier; float u = a.U1;
                if (piers) { Join(b.Frame, a.Frame, w.Lap, r.Point(u, w.Y1 - 0.04f, d), along, JointRole.Lateral); Join(b.Frame, a.Frame, w.Seam, r.Point(u, MathX.Lerp(w.Y0, w.Y1, 0.4f), d), along, JointRole.Lateral); continue; }
                // a header or cripple hangs between its neighbours: they carry it
                bool aIsPier = a.Kind == WallPieceKind.Pier; int carried = aIsPier ? b.Frame : a.Frame, holder = aIsPier ? a.Frame : b.Frame; Vec3 axis = aIsPier ? along : -along; WallPieceKind kind = aIsPier ? b.Kind : a.Kind;
                // a header bears down on the jack studs beside the opening and is only nailed against going up
                if (kind == WallPieceKind.Header) Join(carried, holder, w.Header, r.Point(u, lo + 0.05f, d), Vec3.Up); else Join(carried, holder, w.Cripple, r.Point(u, (lo + hi) * 0.5f, d), axis, JointRole.Lateral);
                if (plate) Join(carried, holder, w.Lap, r.Point(u, w.Y1 - 0.04f, d), axis, JointRole.Lateral);
            }
        }

        int Fill(WallResult r, WallOpening o)
        {
            WallSpec w = r.Spec; float area = o.Width * o.Height, ym = o.Sill + o.Height * 0.5f; int room = w.Room(o.U, ym);
            if (o.Open)
            {
                // the hole belongs to the piece over it: always open, felt by the room behind
                foreach (WallPiece p in r.Pieces) if (p.Kind == WallPieceKind.Header && p.U0 <= o.U && p.U1 >= o.U) { int over = p.Sheath >= 0 ? p.Sheath : p.Clad >= 0 ? p.Clad : p.Frame; this[over].LeakArea += area; }
                return -1;
            }
            float outer = o.Behind ? -w.FrameDepth * 0.35f : w.OuterFace - w.Plane + o.Proud; float depth = o.Thickness * 0.5f - outer;
            int id = Part(o.Name, o.Kind, o.Material, r.Point(o.U, ym, depth), Facing(w.Normal), new Vec3(o.Width * 0.5f, o.Height * 0.5f, o.Thickness * 0.5f), area * o.AreaMass, o.Style);
            var patch = new AeroPatch { Kind = AeroKind.Wall, AxisA = RightOf(w.Normal).XZ, EdgeAMinus = w.LeftCornerFree ? LowStrip(o.U0, o.U1, w.U0) : 0f, EdgeAPlus = w.RightCornerFree ? HighStrip(o.U0, o.U1, w.U1) : 0f };
            Expose(id, area, patch.EdgeAMinus + patch.EdgeAPlus > 0.5f ? CpZone.WallCorner : CpZone.WallField, patch); Close(id, room, area, o.Leak * 2f * (o.Width + o.Height)); this[id].BreachEnergy = o.Breach; this[id].HailResistance = o.Hail;
            int left = r.FrameAt(o.U0 - 0.02f, ym), right = r.FrameAt(o.U1 + 0.02f, ym); float half = o.Strength * area * 0.5f; Vec3 axis = o.SwingsIn ? -w.Normal : w.Normal;
            // the latch side of a hinged door is the weak one
            bool hinged = o.Fixing == ConnectionKind.HingeLatch; var a = new JointSpec(o.Fixing, half * (hinged ? 1.25f : 1f), MathF.Max(1.2f, half * 0.8f)); var b = new JointSpec(o.Fixing, half * (hinged ? 0.9f : 1f), MathF.Max(1f, half * 0.7f));
            Join(id, left, a, r.Point(o.U0, ym, w.FrameDepth * 0.5f), axis); Join(id, right, b, r.Point(o.U1, ym, w.FrameDepth * 0.5f), axis);
            if (o.Kind == ComponentKind.GarageDoor || o.Kind == ComponentKind.Window) this[id].MinSupports = 2; return id;
        }

        /// <summary>
        /// Sill plates under every part of the wall that reaches the floor, bolted or nailed down at the given spacing, with the framing
        /// nailed to them. Returns the plate parts.
        /// </summary>
        public List<int> Sills(WallResult r, int foundation, string name, float thickness, float width, in JointSpec anchor, float spacing, in JointSpec baseJoint, float maxLength = 4.9f)
        {
            WallSpec w = r.Spec; var runs = new List<Vec2>(); var ids = new List<int>(); var ordered = new List<WallPiece>(r.Pieces); ordered.Sort((a, b) => a.U0.CompareTo(b.U0)); int number = 0;
            foreach (WallPiece p in ordered)
            {
                if (p.Y0 > w.Y0 + 1e-3f) continue;
                if (runs.Count > 0 && MathF.Abs(runs[runs.Count - 1].Y - p.U0) < 1e-3f) runs[runs.Count - 1] = new Vec2(runs[runs.Count - 1].X, p.U1); else runs.Add(new Vec2(p.U0, p.U1));
            }
            Vec3 along = RightOf(w.Normal); var spans = new List<Vec2>();
            foreach (Vec2 run in runs)
            {
                int n = Math.Max(1, (int)MathF.Ceiling((run.Y - run.X) / maxLength - 0.01f));
                for (int k = 0; k < n; k++)
                {
                    float a = MathX.Lerp(run.X, run.Y, k / (float)n), b = MathX.Lerp(run.X, run.Y, (k + 1) / (float)n), len = b - a; Quat face = Facing(w.Normal);
                    int id = Part(name + " " + (++number), ComponentKind.SillPlate, MaterialKind.Softwood, r.Point((a + b) * 0.5f, w.Y0 - thickness * 0.5f, width * 0.5f), face, new Vec3(len * 0.5f, thickness * 0.5f, width * 0.5f), len * thickness * width * 500f, "plate");
                    ids.Add(id); spans.Add(new Vec2(a, b)); int bolts = Math.Max(len > 0.45f ? 2 : 1, 1 + (int)MathF.Ceiling((len - 0.6f) / spacing));
                    for (int q = 0; q < bolts; q++) { float u = bolts == 1 ? (a + b) * 0.5f : MathX.Lerp(a + MathF.Min(0.3f, len * 0.2f), b - MathF.Min(0.3f, len * 0.2f), q / (float)(bolts - 1)); Join(id, foundation, anchor, r.Point(u, w.Y0 - thickness, width * 0.5f), Vec3.Up); }
                    if (k > 0) Join(id, ids[ids.Count - 2], new JointSpec(ConnectionKind.CommonNail, 1.5f, 1.5f), r.Point(a, w.Y0 - thickness * 0.5f, width * 0.5f), along, JointRole.Lateral);
                }
            }
            for (int i = 0; i < ordered.Count; i++)
            {
                WallPiece p = ordered[i]; if (p.Y0 > w.Y0 + 1e-3f) continue; float inset = MathF.Min(0.45f, p.Width * 0.2f), share = MathX.Clamp(p.Width / 2.4f, 0.35f, 1.1f);
                for (int e = 0; e < 2; e++)
                {
                    float u = e == 0 ? p.U0 + inset : p.U1 - inset; int sill = -1; for (int s = 0; s < spans.Count; s++) if (u >= spans[s].X - 1e-3f && u <= spans[s].Y + 1e-3f) { sill = ids[s]; break; }
                    Join(p.Frame, sill >= 0 ? sill : foundation, baseJoint.Scaled(share), r.Point(u, w.Y0, w.StudDepth * 0.5f), Vec3.Up);
                }
            }
            return ids;
        }

        /// <summary>Nails the end of wall a into the corner post of wall b at two heights.</summary>
        public void Corner(WallResult a, bool aRight, WallResult b, bool bRight, in JointSpec spec)
        {
            float lo = MathF.Max(a.Spec.Y0, b.Spec.Y0), hi = MathF.Min(a.Spec.Y1, b.Spec.Y1);
            for (int k = 0; k < 2; k++)
            {
                float y = k == 0 ? hi - 0.05f : MathX.Lerp(lo, hi, 0.3f); int fa = a.EndFrame(aRight, y), fb = b.EndFrame(bRight, y);
                Join(fa, fb, k == 0 ? spec : spec.Scaled(0.75f), a.Point(aRight ? a.Spec.U1 : a.Spec.U0, y, a.Spec.FrameDepth * 0.5f), -b.Spec.Normal, JointRole.Lateral);
            }
        }

        /// <summary>Interior wall between two points in plan. Bears on the floor, props whatever it touches, and splits rooms. The +Z face looks to the left of from-to.</summary>
        public int Partition(string name, Vec2 from, Vec2 to, float y0, float y1, float thickness, int floor, int roomFront, int roomBack, in JointSpec baseJoint, float areaMass = 28f, string style = "interior-wall")
        {
            int id = InnerWall(name, from, to, y0, y1, thickness, roomFront, roomBack, areaMass, style); ComponentDef c = this[id]; float len = c.HalfExtents.X * 2f, inset = MathF.Min(0.5f, len * 0.22f), share = MathX.Clamp(len / 3f, 0.35f, 1.3f); Vec2 dir = (to - from).Normalized;
            for (int e = 0; e < 2; e++) { Vec2 q = e == 0 ? from + dir * inset : to - dir * inset; Join(id, floor, baseJoint.Scaled(share), new Vec3(q.X, y0, q.Y), Vec3.Up); }
            return id;
        }
        int InnerWall(string name, Vec2 from, Vec2 to, float y0, float y1, float thickness, int roomFront, int roomBack, float areaMass, string style)
        {
            Vec2 d = to - from; float len = d.Length; Vec2 dir = d / MathF.Max(1e-4f, len); var n = new Vec3(-dir.Y, 0f, dir.X); Vec3 mid = new Vec3((from.X + to.X) * 0.5f, (y0 + y1) * 0.5f, (from.Y + to.Y) * 0.5f); float area = len * (y1 - y0);
            int id = Part(name, ComponentKind.InteriorWall, MaterialKind.Drywall, mid, Facing(n), new Vec3(len * 0.5f, (y1 - y0) * 0.5f, thickness * 0.5f), area * areaMass, style); this[id].FuelLoad = area * 9f * 17f; ExposeInterior(id, area); Close(id, roomBack, 0f, 0f, roomFront); return id;
        }
        /// <summary>Wall over a doorway between two partition ends. The doorway stays open, so air passes between the rooms.</summary>
        public int Doorway(string name, Vec2 from, Vec2 to, float head, float y1, float thickness, int left, int right, int roomFront, int roomBack, in JointSpec joint, float areaMass = 28f)
        {
            int id = InnerWall(name, from, to, head, y1, thickness, roomFront, roomBack, areaMass, "interior-wall"); Vec2 dir = (to - from).Normalized; float ym = (head + y1) * 0.5f;
            Join(id, left, joint, new Vec3(from.X, ym, from.Y), new Vec3(dir.X, 0f, dir.Y)); Join(id, right, joint, new Vec3(to.X, ym, to.Y), new Vec3(-dir.X, 0f, -dir.Y)); this[id].LeakArea = roomFront == roomBack ? 0f : (to - from).Length * (head - FloorLevel); return id;
        }
        /// <summary>Horizontal panel whose outward face looks up: ceilings, floors, flat roofs.</summary>
        public int Flat(string name, ComponentKind kind, MaterialKind material, Vec3 min, Vec3 max, float mass, string style)
            => Part(name, kind, material, (min + max) * 0.5f, Quat.LookRotation(Vec3.Up, -Vec3.Forward), new Vec3((max.X - min.X) * 0.5f, (max.Z - min.Z) * 0.5f, (max.Y - min.Y) * 0.5f), mass, style);
    }
}
