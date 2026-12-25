using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>Between simulation and engine types. The axes already agree (+X east, +Y up, +Z north, left-handed).</summary>
    public static class Conv
    {
        public static Vector3 V(in Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Vec3 S(in Vector3 v) => new Vec3(v.x, v.y, v.z);
        public static Vector2 V(in Vec2 v) => new Vector2(v.X, v.Y);
        /// <summary>(east, north) at a height.</summary>
        public static Vector3 Ground(in Vec2 v, float y) => new Vector3(v.X, y, v.Y);
        public static Quaternion Q(in Quat q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        public static Quat S(in Quaternion q) => new Quat(q.x, q.y, q.z, q.w);
        public static Matrix4x4 M(in Pose3 p) => Matrix4x4.TRS(V(p.Position), Q(p.Rotation), Vector3.one);

        /// <summary>Pose between two ticks.</summary>
        public static Pose3 Between(in MotionState previous, in MotionState current, float alpha)
        {
            // Far apart means a teleport or respawn: interpolating would streak across the map.
            if ((current.Position - previous.Position).SqrLength > 100f) return current.Pose;
            return new Pose3(Vec3.Lerp(previous.Position, current.Position, alpha), Quat.Nlerp(previous.Rotation, current.Rotation, alpha));
        }
        public static void Place(Transform t, in Pose3 p) => t.SetPositionAndRotation(V(p.Position), Q(p.Rotation));

        /// <summary>Compass radians to a horizontal unit vector.</summary>
        public static Vector3 Heading(float radians) => new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
        /// <summary>Frame-rate independent smoothing factor: share of the remaining distance covered in dt with the given time constant.</summary>
        public static float Follow(float dt, float timeConstant) => timeConstant <= 1e-5f ? 1f : 1f - Mathf.Exp(-dt / timeConstant);
    }
}
