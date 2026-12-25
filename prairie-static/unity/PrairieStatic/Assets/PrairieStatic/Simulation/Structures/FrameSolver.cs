using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Shares load through a frame. Every structural part is a rigid body with six freedoms, every joint a set of springs (pull-out, two shears,
    /// bending, twist) at the joint position. K x = f is solved by block Cholesky on 6x6 blocks. The elimination order and fill pattern belong to
    /// the archetype and are computed once; when joints fail only the columns that depend on them are factored again, so a building that is
    /// coming apart costs a fraction of a full factorisation and an intact one costs only a back-substitution.
    /// Columns are always rebuilt from the live joints in ascending order. A factor updated step by step is therefore bit-for-bit the one a
    /// reloaded save computes from scratch.
    /// </summary>
    internal sealed class FrameSolver
    {
        const int B = 6, BB = 36;
        readonly StructureModel _m; readonly int _n;
        /// <summary>Elimination position to part, and part to position (-1 for ground and for parts solved locally).</summary>
        public readonly int[] PartAt, SlotOf;
        // lower-triangular pattern by columns; the first entry of each column is its diagonal block
        readonly int[] _colStart, _rowIndex;
        // for each row j: the earlier columns k that touch it and where block (j,k) sits
        readonly int[] _rowStart, _rowCol, _rowPos;
        readonly int _blocks;

        public int Size => _n;
        public int BlockCount => _blocks;

        /// <summary>Numeric factor. Undamaged buildings of one archetype share a single instance.</summary>
        public sealed class Factor { public double[] L; public bool[] Dirty; public bool Shared; }

        /// <summary>Scratch reused between buildings; owned by the system, never by static state.</summary>
        public sealed class Workspace
        {
            public int[] Position = Array.Empty<int>(); public double[] Block = new double[BB], Rhs = Array.Empty<double>(), Rhs2 = Array.Empty<double>();
            public void Fit(int n) { if (Position.Length < n) { Position = new int[n]; Rhs = new double[n * B]; Rhs2 = new double[n * B]; } }
        }

        public FrameSolver(StructureModel model)
        {
            _m = model; int parts = model.PartCount; SlotOf = new int[parts]; var ids = new List<int>();
            for (int i = 0; i < parts; i++) { SlotOf[i] = -1; if (model.Structural[i] && !model.Ground[i]) ids.Add(i); }
            _n = ids.Count; PartAt = new int[_n]; var local = new int[parts]; for (int i = 0; i < _n; i++) local[ids[i]] = i;
            // graph of parts that share a joint
            var adj = new List<int>[_n]; for (int i = 0; i < _n; i++) adj[i] = new List<int>();
            for (int j = 0; j < model.JointCount; j++)
            {
                int a = model.A[j], b = model.B[j]; if (b < 0 || !InSystem(a) || !InSystem(b)) continue; int x = local[a], y = local[b]; if (!adj[x].Contains(y)) { adj[x].Add(y); adj[y].Add(x); }
            }
            // minimum degree elimination, lowest index first among equals so the order never depends on container internals
            var live = new bool[_n]; var link = new bool[_n, _n]; var degree = new int[_n]; var columns = new List<int>[_n];
            for (int i = 0; i < _n; i++) { live[i] = true; foreach (int k in adj[i]) link[i, k] = true; degree[i] = adj[i].Count; }
            var order = new int[_n]; var place = new int[_n];
            for (int step = 0; step < _n; step++)
            {
                int best = -1; for (int i = 0; i < _n; i++) if (live[i] && (best < 0 || degree[i] < degree[best])) best = i;
                live[best] = false; order[step] = best; place[best] = step; var around = new List<int>(); for (int k = 0; k < _n; k++) if (live[k] && link[best, k]) around.Add(k); columns[step] = around;
                foreach (int p in around) { foreach (int q in around) if (p != q && !link[p, q]) { link[p, q] = true; degree[p]++; } degree[p]--; }
            }
            _colStart = new int[_n + 1]; var rows = new List<int>();
            for (int s = 0; s < _n; s++) { PartAt[s] = ids[order[s]]; SlotOf[PartAt[s]] = s; _colStart[s] = rows.Count; rows.Add(s); var r = columns[s]; for (int i = 0; i < r.Count; i++) r[i] = place[r[i]]; r.Sort(); rows.AddRange(r); }
            _colStart[_n] = rows.Count; _rowIndex = rows.ToArray(); _blocks = rows.Count;
            _rowStart = new int[_n + 1]; for (int c = 0; c < _n; c++) for (int p = _colStart[c] + 1; p < _colStart[c + 1]; p++) _rowStart[_rowIndex[p] + 1]++;
            for (int i = 0; i < _n; i++) _rowStart[i + 1] += _rowStart[i]; _rowCol = new int[_rowStart[_n]]; _rowPos = new int[_rowStart[_n]]; var fill = new int[_n];
            for (int c = 0; c < _n; c++) for (int p = _colStart[c] + 1; p < _colStart[c + 1]; p++) { int r = _rowIndex[p], at = _rowStart[r] + fill[r]++; _rowCol[at] = c; _rowPos[at] = p; }
        }
        bool InSystem(int part) => _m.Structural[part] && !_m.Ground[part];

        public Factor NewFactor() { var f = new Factor { L = new double[_blocks * BB], Dirty = new bool[_n] }; for (int i = 0; i < _n; i++) f.Dirty[i] = true; return f; }
        public Factor CopyOf(Factor source) { var f = new Factor { L = (double[])source.L.Clone(), Dirty = new bool[_n] }; return f; }
        public void MarkDirty(Factor f, int part) { if (part >= 0 && SlotOf[part] >= 0) f.Dirty[SlotOf[part]] = true; }

        /// <summary>Refactors every column that changed or depends on one that did. Returns how many were rebuilt.</summary>
        /// <param name="stiffness">Per joint: 0 = not acting, 1 = fastened, 2 = resting contact after the fastening let go.</param>
        /// <param name="present">Parts still in the building.</param>
        public int Update(Factor f, byte[] stiffness, bool[] present, Workspace w)
        {
            w.Fit(_n); int done = 0; double[] L = f.L; int[] pos = w.Position;
            for (int j = 0; j < _n; j++)
            {
                bool dirty = f.Dirty[j]; for (int r = _rowStart[j]; !dirty && r < _rowStart[j + 1]; r++) dirty = f.Dirty[_rowCol[r]]; if (!dirty) continue;
                f.Dirty[j] = true; done++; int start = _colStart[j], end = _colStart[j + 1]; Array.Clear(L, start * BB, (end - start) * BB); for (int p = start; p < end; p++) pos[_rowIndex[p]] = p;
                Assemble(j, stiffness, present, L, pos);
                for (int r = _rowStart[j]; r < _rowStart[j + 1]; r++)
                {
                    int k = _rowCol[r], at = _rowPos[r]; for (int p = at; p < _colStart[k + 1]; p++) SubtractProduct(L, pos[_rowIndex[p]] * BB, p * BB, at * BB);
                }
                InvertCholesky(L, start * BB); for (int p = start + 1; p < end; p++) TimesInverseTransposed(L, p * BB, start * BB, w.Block);
            }
            for (int j = 0; j < _n; j++) f.Dirty[j] = false; return done;
        }

        void Assemble(int slot, byte[] stiffness, bool[] present, double[] L, int[] pos)
        {
            int part = PartAt[slot], diag = pos[slot] * BB;
            // a part that has left keeps its place in the pattern with a unit diagonal; the 1 N/m floor stops a part on its last loose joint from being singular
            double floor = present[part] ? 1.0 : 1e3; for (int i = 0; i < B; i++) L[diag + i * 7] = floor; if (!present[part]) return;
            for (int q = _m.PartJointStart[part]; q < _m.PartJointStart[part + 1]; q++)
            {
                int j = _m.PartJoints[q]; byte s = stiffness[j]; if (s == 0) continue; int a = _m.A[j], b = _m.B[j]; if (!_m.Structural[a]) continue; bool isA = a == part; int other = isA ? b : a;
                _m.JointStiffness(j, s == 2, out Sym3 force, out Sym3 turn); Vec3 r = _m.P[j] - _m.Center[part]; AddDiagonal(L, diag, force, turn, r);
                if (other < 0 || _m.Ground[other] || !present[other]) continue; int os = SlotOf[other]; if (os > slot) AddCoupling(L, pos[os] * BB, force, turn, _m.P[j] - _m.Center[other], r);
            }
        }

        // Rigid-body kinematics: movement at the joint = u + theta x r = u - [r] theta, so K = G^T diag(Kf, Kt) G with G = [I, -[r]; 0, I].
        public static void AddDiagonal(double[] L, int o, in Sym3 k, in Sym3 t, Vec3 r) => AddBlock(L, o, k, t, r, r, 1.0);
        /// <summary>Block (row = other part, column = this part), sign -1 because the parts pull on each other.</summary>
        static void AddCoupling(double[] L, int o, in Sym3 k, in Sym3 t, Vec3 rRow, Vec3 rCol) => AddBlock(L, o, k, t, rRow, rCol, -1.0);
        static void AddBlock(double[] L, int o, in Sym3 k, in Sym3 t, Vec3 rr, Vec3 rc, double s)
        {
            // C = -K [rc]   (force from column rotation)
            double kxx = k.XX, kxy = k.XY, kxz = k.XZ, kyy = k.YY, kyz = k.YZ, kzz = k.ZZ, cx = rc.X, cy = rc.Y, cz = rc.Z, x = rr.X, y = rr.Y, z = rr.Z;
            // -[rc] = [[0, cz, -cy], [-cz, 0, cx], [cy, -cx, 0]]
            double c00 = -kxy * cz + kxz * cy, c01 = kxx * cz - kxz * cx, c02 = -kxx * cy + kxy * cx;
            double c10 = -kyy * cz + kyz * cy, c11 = kxy * cz - kyz * cx, c12 = -kxy * cy + kyy * cx;
            double c20 = -kyz * cz + kzz * cy, c21 = kxz * cz - kzz * cx, c22 = -kxz * cy + kyz * cx;
            L[o] += s * kxx; L[o + 1] += s * kxy; L[o + 2] += s * kxz; L[o + 3] += s * c00; L[o + 4] += s * c01; L[o + 5] += s * c02;
            L[o + 6] += s * kxy; L[o + 7] += s * kyy; L[o + 8] += s * kyz; L[o + 9] += s * c10; L[o + 10] += s * c11; L[o + 11] += s * c12;
            L[o + 12] += s * kxz; L[o + 13] += s * kyz; L[o + 14] += s * kzz; L[o + 15] += s * c20; L[o + 16] += s * c21; L[o + 17] += s * c22;
            // rows 3..5: [rr] applied to the force rows, plus the rotational springs
            L[o + 18] += s * (-z * kxy + y * kxz); L[o + 19] += s * (-z * kyy + y * kyz); L[o + 20] += s * (-z * kyz + y * kzz);
            L[o + 21] += s * (-z * c10 + y * c20 + t.XX); L[o + 22] += s * (-z * c11 + y * c21 + t.XY); L[o + 23] += s * (-z * c12 + y * c22 + t.XZ);
            L[o + 24] += s * (z * kxx - x * kxz); L[o + 25] += s * (z * kxy - x * kyz); L[o + 26] += s * (z * kxz - x * kzz);
            L[o + 27] += s * (z * c00 - x * c20 + t.XY); L[o + 28] += s * (z * c01 - x * c21 + t.YY); L[o + 29] += s * (z * c02 - x * c22 + t.YZ);
            L[o + 30] += s * (-y * kxx + x * kxy); L[o + 31] += s * (-y * kxy + x * kyy); L[o + 32] += s * (-y * kxz + x * kyz);
            L[o + 33] += s * (-y * c00 + x * c10 + t.XZ); L[o + 34] += s * (-y * c01 + x * c11 + t.YZ); L[o + 35] += s * (-y * c02 + x * c12 + t.ZZ);
        }

        /// <summary>C -= P Q^T.</summary>
        static void SubtractProduct(double[] L, int c, int p, int q)
        {
            for (int i = 0; i < B; i++)
            {
                double p0 = L[p], p1 = L[p + 1], p2 = L[p + 2], p3 = L[p + 3], p4 = L[p + 4], p5 = L[p + 5];
                for (int j = 0, k = q; j < B; j++, k += B) L[c + j] -= p0 * L[k] + p1 * L[k + 1] + p2 * L[k + 2] + p3 * L[k + 3] + p4 * L[k + 4] + p5 * L[k + 5];
                p += B; c += B;
            }
        }
        /// <summary>Replaces a symmetric block by the inverse of its lower Cholesky factor.</summary>
        static void InvertCholesky(double[] L, int o)
        {
            for (int j = 0; j < B; j++)
            {
                double d = L[o + j * 7]; for (int k = 0; k < j; k++) d -= L[o + j * B + k] * L[o + j * B + k]; d = Math.Sqrt(d > 1e-9 ? d : 1e-9); double inv = 1.0 / d; L[o + j * 7] = d;
                for (int i = j + 1; i < B; i++) { double v = L[o + i * B + j]; for (int k = 0; k < j; k++) v -= L[o + i * B + k] * L[o + j * B + k]; L[o + i * B + j] = v * inv; }
                for (int i = 0; i < j; i++) L[o + i * B + j] = 0.0;
            }
            for (int j = 0; j < B; j++)
            {
                double inv = 1.0 / L[o + j * 7]; L[o + j * 7] = inv;
                for (int i = j + 1; i < B; i++) { double v = 0.0; for (int k = j; k < i; k++) v -= L[o + i * B + k] * L[o + k * B + j]; L[o + i * B + j] = v / L[o + i * 7]; }
            }
        }
        /// <summary>Full inverse of one symmetric positive 6x6 matrix.</summary>
        public static void InvertSpd(double[] k)
        {
            InvertCholesky(k, 0); var r = new double[BB];
            for (int i = 0; i < B; i++) for (int j = 0; j < B; j++) { double v = 0.0; for (int q = Math.Max(i, j); q < B; q++) v += k[q * B + i] * k[q * B + j]; r[i * B + j] = v; }
            Array.Copy(r, k, BB);
        }
        /// <summary>P = P Linv^T with Linv lower triangular.</summary>
        static void TimesInverseTransposed(double[] L, int p, int d, double[] tmp)
        {
            for (int i = 0; i < B; i++)
            {
                int row = p + i * B; for (int j = 0; j < B; j++) { double v = 0.0; for (int k = 0; k <= j; k++) v += L[row + k] * L[d + j * B + k]; tmp[j] = v; }
                for (int j = 0; j < B; j++) L[row + j] = tmp[j];
            }
        }

        /// <summary>Solves in place. Entries are ordered by elimination position, six per part: force then moment about the part's centre in, movement then rotation out.</summary>
        public void Solve(Factor f, double[] x)
        {
            double[] L = f.L;
            for (int j = 0; j < _n; j++)
            {
                int o = j * B, d = _colStart[j] * BB;
                for (int i = B - 1; i >= 0; i--) { double v = 0.0; int r = d + i * B; for (int k = 0; k <= i; k++) v += L[r + k] * x[o + k]; x[o + i] = v; }
                double y0 = x[o], y1 = x[o + 1], y2 = x[o + 2], y3 = x[o + 3], y4 = x[o + 4], y5 = x[o + 5];
                for (int p = _colStart[j] + 1; p < _colStart[j + 1]; p++) { int t = _rowIndex[p] * B, b = p * BB; for (int i = 0; i < B; i++, b += B) x[t + i] -= L[b] * y0 + L[b + 1] * y1 + L[b + 2] * y2 + L[b + 3] * y3 + L[b + 4] * y4 + L[b + 5] * y5; }
            }
            for (int j = _n - 1; j >= 0; j--)
            {
                int o = j * B, d = _colStart[j] * BB; double z0 = x[o], z1 = x[o + 1], z2 = x[o + 2], z3 = x[o + 3], z4 = x[o + 4], z5 = x[o + 5];
                for (int p = _colStart[j] + 1; p < _colStart[j + 1]; p++) { int t = _rowIndex[p] * B, b = p * BB; for (int i = 0; i < B; i++, b += B) { double v = x[t + i]; z0 -= L[b] * v; z1 -= L[b + 1] * v; z2 -= L[b + 2] * v; z3 -= L[b + 3] * v; z4 -= L[b + 4] * v; z5 -= L[b + 5] * v; } }
                x[o] = L[d] * z0 + L[d + 6] * z1 + L[d + 12] * z2 + L[d + 18] * z3 + L[d + 24] * z4 + L[d + 30] * z5; x[o + 1] = L[d + 7] * z1 + L[d + 13] * z2 + L[d + 19] * z3 + L[d + 25] * z4 + L[d + 31] * z5;
                x[o + 2] = L[d + 14] * z2 + L[d + 20] * z3 + L[d + 26] * z4 + L[d + 32] * z5; x[o + 3] = L[d + 21] * z3 + L[d + 27] * z4 + L[d + 33] * z5; x[o + 4] = L[d + 28] * z4 + L[d + 34] * z5; x[o + 5] = L[d + 35] * z5;
            }
        }
    }

    /// <summary>Symmetric 3x3 matrix.</summary>
    internal struct Sym3
    {
        public double XX, XY, XZ, YY, YZ, ZZ;
        public void Add(Vec3 n, double k) { double x = n.X, y = n.Y, z = n.Z; XX += k * x * x; XY += k * x * y; XZ += k * x * z; YY += k * y * y; YZ += k * y * z; ZZ += k * z * z; }
    }
}
