using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Proportions engineered steel and concrete the way a designer would: work out what every joint carries under its own weight and a design
    /// wind from eight sides, then give it that times a safety factor. Wood houses were never designed like this and keep their nail counts.
    /// Stiffness follows capacity, so the pass is repeated until the shares settle.
    /// </summary>
    internal static class DesignSizing
    {
        /// <param name="wind">Design 3 s gust at 10 m, m/s.</param>
        /// <param name="least">Smallest joint anyone would build, kN.</param>
        public static void Proportion(StructureBlueprint bp, float wind, float factor, float least, Func<ConnectionDef, bool> engineered)
        {
            var work = new FrameSolver.Workspace(); ConnectionDef[] joints = bp.Archetype.Connections; int m = joints.Length;
            for (int pass = 0; pass < 4; pass++)
            {
                var model = new StructureModel(bp, work); var pull = new float[m]; var shear = new float[m]; for (int c = 0; c < 9; c++) Case(model, bp, c == 0 ? Vec2.Zero : MathX.FromBearing(MathX.TwoPi * c / 8f), wind, pull, shear);
                for (int j = 0; j < m; j++) if (engineered(joints[j])) { joints[j].Tension = MathF.Max(least * 1000f, factor * pull[j]); joints[j].Shear = MathF.Max(least * 1000f, factor * shear[j]); }
            }
        }

        static void Case(StructureModel m, StructureBlueprint bp, Vec2 dir, float wind, float[] pull, float[] shear)
        {
            int n = m.PartCount; var force = new Vec3[n]; var turn = new Vec3[n]; ComponentDef[] parts = bp.Archetype.Components; var flow = Vec3.FromXZ(dir, 0f); float reach = MathF.Abs(dir.X) * m.ShellHalf.X + MathF.Abs(dir.Y) * m.ShellHalf.Z, wide = MathF.Abs(dir.Y) * m.ShellHalf.X + MathF.Abs(dir.X) * m.ShellHalf.Z;
            for (int i = 0; i < n; i++)
            {
                if (m.Ground[i]) continue; force[i] = new Vec3(0f, -m.Weight[i], 0f); if (dir.SqrLength < 0.5f) continue; AeroPatch a = bp.Aero[i]; float v = wind * MathF.Pow(MathF.Max(4.5f, m.Center[i].Y) / 10f, 1f / 9.5f), q = 0.5f * SimConstants.RhoSurface * v * v;
                if (a.Kind == AeroKind.Drag) force[i] += flow * (q * a.Coefficient * parts[i].ExposedArea * (a.MemberAxis.SqrLength > 0.5f ? 1f - MathX.Sq(Vec3.Dot(flow, a.MemberAxis)) : 1f));
                else if ((a.Kind == AeroKind.Wall || a.Kind == AeroKind.Roof) && m.InFront[i] < 0) { WindPressure.Panel(a, dir, -Vec3.Dot(flow, m.Normal[i]), MathF.Max(0f, (Vec2.Dot(m.Center[i].XZ, dir) + reach) / m.RoofHeight), reach / MathF.Max(0.5f, wide), parts[i].ExposedArea, out float frame, out _); force[i] += m.Normal[i] * (-q * frame * parts[i].ExposedArea); }
            }
            foreach (int i in m.LeafOrder)
            {
                int k = m.HangStart[i + 1] - m.HangStart[i]; for (int h = m.HangStart[i]; h < m.HangStart[i + 1]; h++) { int j = m.Hangs[h], b = m.B[j]; if (b < 0) continue; Vec3 f = force[i] / k; force[b] += f; turn[b] += turn[i] / k + Vec3.Cross(m.Center[i] - m.P[j], f) + Vec3.Cross(m.P[j] - m.Center[b], f); }
            }
            FrameSolver s = m.Solver; var x = new double[s.Size * 6]; for (int at = 0; at < s.Size; at++) { int i = s.PartAt[at], o = at * 6; x[o] = force[i].X; x[o + 1] = force[i].Y; x[o + 2] = force[i].Z; x[o + 3] = turn[i].X; x[o + 4] = turn[i].Y; x[o + 5] = turn[i].Z; }
            s.Solve(m.Pristine, x); Vec3 Move(int part) { int o = s.SlotOf[part] * 6; return o < 0 ? Vec3.Zero : new Vec3((float)x[o], (float)x[o + 1], (float)x[o + 2]); } Vec3 Turn(int part) { int o = s.SlotOf[part] * 6; return o < 0 ? Vec3.Zero : new Vec3((float)x[o + 3], (float)x[o + 4], (float)x[o + 5]); }
            for (int j = 0; j < m.JointCount; j++)
            {
                int a = m.A[j], b = m.B[j]; if (!m.Structural[a] || m.Ground[a]) continue; Vec3 turned = Turn(a), moved = Move(a) + Vec3.Cross(turned, m.P[j] - m.Center[a]); if (b >= 0) { Vec3 tb = Turn(b); moved -= Move(b) + Vec3.Cross(tb, m.P[j] - m.Center[b]); turned -= tb; }
                m.Springs(j, false, moved, turned, out Vec3 f, out Vec3 t); float along = Vec3.Dot(f, m.Axis[j]), twist = MathF.Abs(Vec3.Dot(t, m.Axis[j])), bend = MathF.Sqrt(MathF.Max(0f, t.SqrLength - twist * twist)) / m.Radius[j];
                pull[j] = MathF.Max(pull[j], MathF.Max(bend + along, (bend - along) / m.Bearing[j])); shear[j] = MathF.Max(shear[j], (f - m.Axis[j] * along).Length + twist / m.Radius[j]);
            }
        }
    }
}
