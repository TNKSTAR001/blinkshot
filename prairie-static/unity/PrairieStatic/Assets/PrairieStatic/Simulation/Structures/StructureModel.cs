using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The archetype laid out for the load solver: flat arrays, joint stiffness, which parts belong to the frame and which only hang on it.
    /// Immutable and shared by every building of the archetype. Stiffness comes from median capacities, so weak or strong copies of a house
    /// share load the same way and differ only in what they can take.
    /// </summary>
    internal sealed class StructureModel
    {
        public readonly StructureBlueprint Blueprint; public readonly StructureArchetype Archetype; public readonly int PartCount, JointCount, RoomCount;

        // ---- joints
        public readonly int[] A, B;
        /// <summary>Position, pull-out axis, strong shear direction and the remaining direction. For a skin joint the last one is the panel's normal, in which a sheet has little strength or stiffness.</summary>
        public readonly Vec3[] P, Axis, Along, Weak;
        /// <summary>Stiffness: pull-out, shear, weak shear (N/m); bending and twist (N m/rad).</summary>
        public readonly float[] Kn, Ks, Kw, Kb, Kt;
        /// <summary>Median capacity: pull-out, shear, weak shear (N), fastener group radius (m), push-together multiple.</summary>
        public readonly float[] Tension, Shear, WeakShear, Radius, Bearing, Variability, Fatigue;
        public readonly JointRole[] Role; public readonly int[] Provider;
        /// <summary>A failed joint that can still carry weight by resting: A sits on top of B and both are part of the frame.</summary>
        public readonly bool[] CanRest;

        // ---- parts
        public readonly bool[] Structural, Ground; public readonly Vec3[] Center, Normal; public readonly float[] Weight;
        /// <summary>Joints of each part, ascending; those it hangs by (A side) come through Hangs.</summary>
        public readonly int[] PartJointStart, PartJoints, HangStart, Hangs;
        /// <summary>Parts that only hang on others, outermost first, so reactions can be passed inward in one sweep.</summary>
        public readonly int[] LeafOrder;
        /// <summary>First layer in front of each part (siding over sheathing), -1 when it faces the weather.</summary>
        public readonly int[] InFront;
        /// <summary>How many panels each part carries when new; tells how exposed a bare truss or purlin has become.</summary>
        public readonly int[] CarriedLeaves;
        /// <summary>Skin joints that exist only while a given panel does.</summary>
        public readonly int[] LentStart, Lent;
        /// <summary>Panels of the same layer that lie edge to edge with each part. When one goes, the next has a loose edge the wind can get under.</summary>
        public readonly int[] BesideStart, Beside;
        /// <summary>Panels that close rooms.</summary>
        public readonly int[] Boundary;
        public readonly bool HasRoof;

        // ---- wind sampling lattice, structure space
        public readonly Vec3[] Nodes; public readonly int[] NodeIndex; public readonly float[] NodeWeight; public const int NodesPerPart = 8;
        public readonly FrameSolver Solver; readonly FrameSolver.Factor _pristine; readonly byte[] _allLive; readonly bool[] _allPresent;
        /// <summary>Factor of the undamaged frame, shared. Copy before changing it.</summary>
        public FrameSolver.Factor Pristine => _pristine;
        /// <summary>Bounding box of the shell and the length scale h for how far suction reaches downwind.</summary>
        public readonly Vec3 ShellHalf; public readonly float RoofHeight;

        public StructureModel(StructureBlueprint bp, FrameSolver.Workspace work)
        {
            Blueprint = bp; Archetype = bp.Archetype; ComponentDef[] parts = Archetype.Components; ConnectionDef[] joints = Archetype.Connections; int n = PartCount = parts.Length, m = JointCount = joints.Length; RoomCount = Archetype.Rooms.Length;
            RoofHeight = MathF.Max(2f, bp.MeanRoofHeight); ShellHalf = new Vec3(Archetype.Footprint.X * 0.5f, 0f, Archetype.Footprint.Y * 0.5f);
            A = new int[m]; B = new int[m]; P = new Vec3[m]; Axis = new Vec3[m]; Along = new Vec3[m]; Weak = new Vec3[m]; Kn = new float[m]; Ks = new float[m]; Kw = new float[m]; Kb = new float[m]; Kt = new float[m];
            Tension = new float[m]; Shear = new float[m]; WeakShear = new float[m]; Radius = new float[m]; Bearing = new float[m]; Variability = new float[m]; Fatigue = new float[m]; Role = bp.Roles; Provider = bp.Provider; CanRest = new bool[m];
            Structural = new bool[n]; Ground = new bool[n]; Center = new Vec3[n]; Normal = new Vec3[n]; Weight = new float[n]; InFront = new int[n]; CarriedLeaves = new int[n];
            for (int i = 0; i < n; i++)
            {
                ComponentDef c = parts[i]; Center[i] = c.Local.Position; Normal[i] = c.Local.Rotation.Forward; Ground[i] = c.Kind == ComponentKind.Foundation || c.Kind == ComponentKind.Pier; Structural[i] = Ground[i] || IsFrame(c.Kind); Weight[i] = c.Mass * SimConstants.Gravity; InFront[i] = -1; HasRoof |= c.Kind == ComponentKind.RoofDeck || c.Kind == ComponentKind.MetalRoofPanel;
            }
            for (int i = 0; i < n; i++) if (bp.Behind[i] >= 0 && InFront[bp.Behind[i]] < 0) InFront[bp.Behind[i]] = i;
            // anything that holds a frame part is part of the frame itself
            for (bool again = true; again;) { again = false; for (int j = 0; j < m; j++) { int a = joints[j].A, b = joints[j].B; if (b >= 0 && Structural[a] && !Ground[a] && !Structural[b]) { Structural[b] = true; again = true; } } }

            for (int j = 0; j < m; j++)
            {
                ConnectionDef c = joints[j]; JointTraits t = JointTraits.Of(c.Kind); A[j] = c.A; B[j] = c.B; P[j] = c.LocalPosition; Axis[j] = c.Axis; Tension[j] = MathF.Max(1f, c.Tension); Shear[j] = MathF.Max(1f, c.Shear); Variability[j] = c.Variability; Fatigue[j] = c.FatigueExponent; Bearing[j] = t.Bearing;
                Radius[j] = bp.Radius[j]; bool skin = Role[j] == JointRole.Skin; Vec3 w = skin && Provider[j] >= 0 ? Normal[Provider[j]] : Perpendicular(c.Axis); w = (w - c.Axis * Vec3.Dot(w, c.Axis)).Normalized; if (w.SqrLength < 0.5f) w = Perpendicular(c.Axis); Weak[j] = w; Along[j] = Vec3.Cross(w, c.Axis).Normalized;
                // things that sit on something bear on it far more stiffly than they would pull away from it
                bool bears = c.Kind == ConnectionKind.Mortar || c.Kind == ConnectionKind.Gravity; float kn = Tension[j] * (bears ? 25f : 1f) / (t.SlipTension * bp.Give[j]), ks = Shear[j] / (t.SlipShear * bp.Give[j]); WeakShear[j] = Shear[j] * (skin ? SkinWeakness : 1f);
                Kn[j] = kn; Ks[j] = ks; Kw[j] = skin ? ks * SkinWeakness * 0.5f : ks; Kb[j] = kn * Radius[j] * Radius[j]; Kt[j] = ks * Radius[j] * Radius[j];
                CanRest[j] = !skin && Role[j] == JointRole.Support && c.Axis.Y > 0.7f && Structural[c.A] && !Ground[c.A] && (c.B < 0 || Structural[c.B]);
            }
            (PartJointStart, PartJoints) = Index(n, m, j => A[j], j => B[j]); (HangStart, Hangs) = Index(n, m, j => A[j], j => -1);
            for (int j = 0; j < m; j++) if (B[j] >= 0 && !Structural[A[j]]) CarriedLeaves[B[j]]++;
            LentStart = new int[n + 1]; for (int j = 0; j < m; j++) if (Provider[j] >= 0) LentStart[Provider[j] + 1]++; for (int i = 0; i < n; i++) LentStart[i + 1] += LentStart[i]; Lent = new int[LentStart[n]]; var lent = new int[n]; for (int j = 0; j < m; j++) if (Provider[j] >= 0) Lent[LentStart[Provider[j]] + lent[Provider[j]]++] = j;
            (BesideStart, Beside) = EdgeToEdge(parts);
            LeafOrder = OrderLeaves(); var boundary = new List<int>(); for (int i = 0; i < n; i++) if (parts[i].Room >= 0 && (parts[i].OpeningArea > 0f || parts[i].LeakArea > 0f) && parts[i].Kind != ComponentKind.Furnishing) boundary.Add(i); Boundary = boundary.ToArray();
            (Nodes, NodeIndex, NodeWeight) = Lattice(); _allLive = new byte[m]; for (int j = 0; j < m; j++) _allLive[j] = 1;
            _leafInverse = new double[n][]; foreach (int i in LeafOrder) if (HangStart[i + 1] - HangStart[i] > 1) _leafInverse[i] = ComputeLeafInverse(i, _allLive);
            Solver = new FrameSolver(this); work.Fit(Solver.Size); _allPresent = new bool[n]; for (int i = 0; i < n; i++) _allPresent[i] = true;
            _pristine = Solver.NewFactor(); _pristine.Shared = true; Solver.Update(_pristine, _allLive, _allPresent, work);
        }

        // ------------------------------------------------------------ parts held by several joints

        readonly double[][] _leafInverse;
        /// <summary>Flexibility (6x6, movement per load about the part's centre) of an undamaged hanging part with more than one joint.</summary>
        public double[] LeafInverse(int part) => _leafInverse[part];
        /// <summary>Same for whatever joints still act. Allocates; only used when a joint changes.</summary>
        public double[] ComputeLeafInverse(int part, byte[] acting)
        {
            var k = new double[36]; for (int i = 0; i < 6; i++) k[i * 7] = 1.0;
            for (int q = HangStart[part]; q < HangStart[part + 1]; q++)
            {
                int j = Hangs[q]; if (acting[j] != 1) continue; JointStiffness(j, false, out Sym3 f, out Sym3 t); FrameSolver.AddDiagonal(k, 0, f, t, P[j] - Center[part]);
            }
            FrameSolver.InvertSpd(k); return k;
        }

        /// <summary>A sheet lends strength in its own plane; across it a 2.4 m panel bends with about a twelfth of that.</summary>
        const float SkinWeakness = 0.08f;

        static bool IsFrame(ComponentKind k)
        {
            switch (k)
            {
                case ComponentKind.SillPlate: case ComponentKind.FloorDeck: case ComponentKind.FloorJoists: case ComponentKind.WallFrame: case ComponentKind.Truss: case ComponentKind.Chimney: case ComponentKind.PorchPost: case ComponentKind.PorchRoof: case ComponentKind.Post: case ComponentKind.Girt:
                case ComponentKind.Purlin: case ComponentKind.SiloShell: case ComponentKind.HeadHouse: case ComponentKind.ConveyorLeg: case ComponentKind.BridgeTrussMember: case ComponentKind.BridgeDeckPanel: case ComponentKind.Mast: case ComponentKind.InteriorWall: case ComponentKind.Brace: case ComponentKind.Beam: case ComponentKind.Tank: return true;
                default: return false;
            }
        }
        static Vec3 Perpendicular(Vec3 a) => (MathF.Abs(a.Y) < 0.9f ? Vec3.Cross(Vec3.Up, a) : Vec3.Cross(Vec3.Right, a)).Normalized;

        static (int[], int[]) Index(int n, int m, Func<int, int> first, Func<int, int> second)
        {
            var start = new int[n + 1]; for (int j = 0; j < m; j++) { start[first(j) + 1]++; int s = second(j); if (s >= 0) start[s + 1]++; }
            for (int i = 0; i < n; i++) start[i + 1] += start[i]; var list = new int[start[n]]; var at = new int[n]; for (int j = 0; j < m; j++) { int a = first(j), s = second(j); list[start[a] + at[a]++] = j; if (s >= 0) list[start[s] + at[s]++] = j; }
            return (start, list);
        }

        static bool Sheet(ComponentKind k) => k == ComponentKind.RoofCover || k == ComponentKind.RoofDeck || k == ComponentKind.MetalRoofPanel || k == ComponentKind.MetalWallPanel || k == ComponentKind.Siding;
        static (int[], int[]) EdgeToEdge(ComponentDef[] parts)
        {
            int n = parts.Length; var start = new int[n + 1]; var list = new List<int>();
            for (int i = 0; i < n; i++)
            {
                start[i] = list.Count; ComponentDef a = parts[i]; if (!Sheet(a.Kind)) continue; Vec3 na = a.Local.Rotation.Forward;
                for (int k = 0; k < n; k++)
                {
                    ComponentDef b = parts[k]; if (k == i || b.Kind != a.Kind || Vec3.Dot(na, b.Local.Rotation.Forward) < 0.99f) continue; Vec3 d = a.Local.InverseTransformPoint(b.Local.Position); if (MathF.Abs(d.Z) > 0.08f) continue;
                    float gx = MathF.Abs(d.X) - a.HalfExtents.X - b.HalfExtents.X, gy = MathF.Abs(d.Y) - a.HalfExtents.Y - b.HalfExtents.Y; if (gx < 0.06f && gy < -0.3f || gy < 0.06f && gx < -0.3f) list.Add(k);
                }
            }
            start[n] = list.Count; return (start, list.ToArray());
        }

        int[] OrderLeaves()
        {
            // depth = how many leaves carry this one; deeper leaves (siding) are solved before what they hang on (sheathing)
            var depth = new int[PartCount]; for (int i = 0; i < PartCount; i++) depth[i] = Structural[i] ? 0 : 1;
            for (int pass = 0; pass < 8; pass++) { bool changed = false; for (int j = 0; j < JointCount; j++) { int a = A[j], b = B[j]; if (b < 0 || Structural[a] || Structural[b]) continue; if (depth[a] < depth[b] + 1) { depth[a] = depth[b] + 1; changed = true; } } if (!changed) break; }
            var order = new List<int>(); for (int d = 9; d >= 1; d--) for (int i = 0; i < PartCount; i++) if (!Structural[i] && depth[i] == d) order.Add(i); return order.ToArray();
        }

        /// <summary>Points where the air is sampled: two or more across each plan direction and two or more heights, with trilinear weights for every part.</summary>
        (Vec3[], int[], float[]) Lattice()
        {
            Vec3 h = Archetype.HalfExtents; float top = h.Y * 2f; float[] Line(float half, float spacing) { int n = half < 2f ? 1 : MathX.Clamp(1 + (int)MathF.Ceiling(2f * half / spacing), 2, 5); var v = new float[n]; for (int i = 0; i < n; i++) v[i] = n == 1 ? 0f : MathX.Lerp(-half, half, i / (float)(n - 1)) * 0.92f; return v; }
            float[] xs = Line(h.X, 24f), zs = Line(h.Z, 24f), ys = top > 25f ? new[] { 4f, top * 0.35f, top * 0.68f, top } : top > 9f ? new[] { 2f, top * 0.5f, top } : new[] { MathF.Min(1.5f, top * 0.4f), top * 0.95f };
            if (Archetype.SurveyFamily == "bridge") ys = new[] { 0.5f, top }; var nodes = new Vec3[xs.Length * ys.Length * zs.Length]; int Id(int x, int y, int z) => (y * zs.Length + z) * xs.Length + x;
            for (int y = 0; y < ys.Length; y++) for (int z = 0; z < zs.Length; z++) for (int x = 0; x < xs.Length; x++) nodes[Id(x, y, z)] = new Vec3(xs[x], ys[y], zs[z]);
            var index = new int[PartCount * NodesPerPart]; var weight = new float[PartCount * NodesPerPart]; void Bracket(float[] g, float v, out int i, out float t) { i = 0; while (i < g.Length - 2 && v > g[i + 1]) i++; t = g.Length == 1 ? 0f : MathX.Saturate((v - g[i]) / (g[i + 1] - g[i])); }
            for (int p = 0; p < PartCount; p++)
            {
                Vec3 c = Center[p]; Bracket(xs, c.X, out int ix, out float tx); Bracket(ys, c.Y, out int iy, out float ty); Bracket(zs, c.Z, out int iz, out float tz);
                for (int k = 0; k < NodesPerPart; k++)
                {
                    int dx = k & 1, dy = (k >> 1) & 1, dz = (k >> 2) & 1; index[p * NodesPerPart + k] = Id(Math.Min(ix + dx, xs.Length - 1), Math.Min(iy + dy, ys.Length - 1), Math.Min(iz + dz, zs.Length - 1));
                    weight[p * NodesPerPart + k] = (dx == 0 ? 1f - tx : tx) * (dy == 0 ? 1f - ty : ty) * (dz == 0 ? 1f - tz : tz);
                }
            }
            return (nodes, index, weight);
        }

        /// <summary>Force and moment a joint hands from A to B for a relative movement and turn at the joint.</summary>
        public void Springs(int j, bool resting, Vec3 move, Vec3 turn, out Vec3 force, out Vec3 moment)
        {
            Vec3 n = Axis[j], u = Along[j], v = Weak[j]; float shear = resting ? 0.4f : 1f, bend = resting ? 0.5f : 1f;
            force = n * (Kn[j] * Vec3.Dot(move, n)) + u * (Ks[j] * shear * Vec3.Dot(move, u)) + v * (Kw[j] * shear * Vec3.Dot(move, v)); moment = n * (Kt[j] * shear * Vec3.Dot(turn, n)) + u * (Kb[j] * bend * Vec3.Dot(turn, u)) + v * (Kb[j] * bend * Vec3.Dot(turn, v));
        }

        /// <summary>Stiffness of a joint in structure axes about its own position. A resting contact keeps its bearing but slides more easily and resists tipping only over the width it sits on.</summary>
        public void JointStiffness(int j, bool resting, out Sym3 force, out Sym3 turn)
        {
            force = default; turn = default; float shear = resting ? 0.4f : 1f, bend = resting ? 0.5f : 1f;
            force.Add(Axis[j], Kn[j]); force.Add(Along[j], Ks[j] * shear); force.Add(Weak[j], Kw[j] * shear); turn.Add(Axis[j], Kt[j] * shear); turn.Add(Along[j], Kb[j] * bend); turn.Add(Weak[j], Kb[j] * bend);
        }
    }
}
