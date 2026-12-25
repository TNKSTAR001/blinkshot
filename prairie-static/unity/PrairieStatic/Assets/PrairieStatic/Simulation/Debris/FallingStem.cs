using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>What a trunk or pole does to the vehicles it falls across.</summary>
    internal static class FallingStem
    {
        /// <summary>
        /// Strikes every hull the stem enters while turning about its pivot from one angle to the next, and returns the share of its spin that is
        /// left afterwards. Angles are from upright, toward the heading; energy is the kinetic energy of the whole stem, J.
        /// </summary>
        public static float StrikeVehicles(IVehicles vehicles, in Vec3 pivot, float length, float radius, float heading, float from, float to, float rate, float energy, EntityRef self, int cause)
        {
            var all = vehicles?.All; float left = 1f; if (all == null || !(energy > 0f)) return left;
            for (int k = 0; k < all.Count; k++)
            {
                VehicleState v = all[k]; if (v?.Def == null || (v.Body.Position - pivot).SqrLength > MathX.Sq(length + 8f)) continue;
                Vec3 half = v.Def.HullHalfExtents + new Vec3(radius, radius, radius); Pose3 pose = v.Body.Pose; Vec3 foot = pose.InverseTransformPoint(pivot) - v.Def.HullCenter;
                Vec3 now = pose.InverseTransformPoint(pivot + Shapes.Tipped(to, heading) * length) - v.Def.HullCenter, was = pose.InverseTransformPoint(pivot + Shapes.Tipped(from, heading) * length) - v.Def.HullCenter;
                if (!Shapes.SegmentBox(foot, now, half, out float t0, out float t1) || Shapes.SegmentBox(foot, was, half, out _, out _)) continue;
                float s = (t0 + t1) * 0.5f * length; Vec3 at = pivot + Shapes.Tipped(to, heading) * s, push = Shapes.Tipped(to + MathX.HalfPi, heading);
                vehicles.ApplyImpact(v.Id, at, push * (2f * energy / MathF.Max(0.5f, rate * s)), energy, 0.3f, self, cause); left *= 0.4f;
            }
            return left;
        }
    }
}
