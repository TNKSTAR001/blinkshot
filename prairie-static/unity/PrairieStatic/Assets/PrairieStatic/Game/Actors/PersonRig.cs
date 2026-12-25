using System;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// The skeleton of one person: how long the limbs are, the pose worked out in body space (origin between the feet on the ground, +Z ahead), and the
    /// transforms of the drawn model the result is written to. Solvers work on W and P; Transforms are written once at the end of a frame, never read.
    /// </summary>
    public sealed class PersonRig
    {
        /// <summary>Place of each joint in its parent's axes, metres.</summary>
        public readonly Vector3[] Offset = new Vector3[PoseBones.Count];
        /// <summary>Rotation and place of each joint in body space, valid after Forward.</summary>
        public readonly Quaternion[] W = new Quaternion[PoseBones.Count]; public readonly Vector3[] P = new Vector3[PoseBones.Count];
        public readonly Pose Pose = new Pose();
        /// <summary>Hips above the sole when standing straight; the ankle above the sole; lengths of thigh, shin, upper arm, forearm and hand (wrist to the middle knuckle).</summary>
        public float HipHeight, Ankle, Thigh, Shin, UpperArm, Forearm, Palm;
        /// <summary>The two places of the sole that carry weight, from the ankle joint.</summary>
        public Vector3 Heel, Ball;
        /// <summary>This person against the one the clips were made for.</summary>
        public float Scale => HipHeight / ClipPack.HipHeight;
        Transform[] _bone; readonly Quaternion[] _written = new Quaternion[PoseBones.Count];

        public PersonRig(Vector3[] offsets) { Measure(offsets); }

        /// <summary>Reads the joints out of a model. Joints the model lacks keep the usual build and are simply not drawn.</summary>
        public PersonRig(ModelAsset asset) { Measure(JointsOf(asset)); }

        public static Vector3[] JointsOf(ModelAsset asset)
        {
            var o = (Vector3[])Usual.Clone(); if (asset != null) for (int b = 1; b < o.Length; b++) { int i = asset.Find(PoseBones.Names[b]); if (i >= 0) o[b] = asset.Nodes[i].Position; }
            return o;
        }

        void Measure(Vector3[] o)
        {
            Array.Copy(o, Offset, o.Length); const int ul = PoseBones.UpperLeg, ua = PoseBones.UpperArm; HipHeight = o[PoseBones.Hips].y; Ankle = Mathf.Max(0.04f, HipHeight + o[ul].y + o[ul + 2].y + o[ul + 3].y);
            Thigh = o[ul + 2].magnitude; Shin = o[ul + 3].magnitude; UpperArm = o[ua + 2].magnitude; Forearm = o[ua + 5].magnitude; Palm = o[PoseBones.Fingers + 6].magnitude;
            Heel = new Vector3(0f, -Ankle, -0.055f * Scale); Ball = new Vector3(0f, -Ankle, o[ul + 4].z);
        }

        /// <summary>Points the rig at the transforms of a drawn model. The arrays are kept; call again after a change of model.</summary>
        public void Bind(ModelInstance m)
        {
            if (_bone == null) _bone = new Transform[PoseBones.Count]; for (int b = 0; b < _bone.Length; b++) { _bone[b] = m?.Node(PoseBones.Names[b]); _written[b] = new Quaternion(9f, 0f, 0f, 0f); }
        }
        public Transform Bone(int b) => _bone?[b];

        /// <summary>Works out W and P for a run of bones from Pose. Parents come before children in the table, so a run may be a part of the body once its parents are done.</summary>
        public void Forward(int first = 0, int end = PoseBones.Count)
        {
            Quaternion[] q = Pose.Q; int[] parent = PoseBones.Parent;
            for (int b = first; b < end; b++)
            {
                int p = parent[b]; if (p < 0) { W[b] = q[b]; P[b] = Vector3.zero; continue; }
                W[b] = W[p] * q[b]; P[b] = b == PoseBones.Hips ? P[p] + W[p] * (Pose.Hips * HipHeight) : P[p] + W[p] * Offset[b];
            }
        }
        /// <summary>Turns a bone to a rotation given in body space. Its children keep their local rotations; run Forward over them when needed.</summary>
        public void Turn(int b, in Quaternion world) { W[b] = world; Pose.Q[b] = PoseMath.Unit(PoseMath.Conj(W[PoseBones.Parent[b]]) * world); }

        /// <summary>Fills the helper bones that spread the twist of shoulder, forearm and thigh over the skin.</summary>
        public void Twists()
        {
            Quaternion[] q = Pose.Q;
            for (int s = 0; s < 2; s++)
            {
                int a = s * PoseBones.ArmStep, l = s * PoseBones.LegStep; q[PoseBones.UpperArmTwist + a] = PoseMath.RotX(-PoseMath.TwistX(q[PoseBones.UpperArm + a])); q[PoseBones.UpperLegTwist + l] = PoseMath.RotY(-PoseMath.TwistY(q[PoseBones.UpperLeg + l]));
                float t = PoseMath.TwistX(q[PoseBones.Hand + a]); q[PoseBones.LowerArmTwist1 + a] = PoseMath.RotX(t * 0.45f); q[PoseBones.LowerArmTwist2 + a] = PoseMath.RotX(t * 0.88f);
            }
        }

        /// <summary>Hands the pose to the drawn model. Bones that did not move since the last call are skipped.</summary>
        public void Write()
        {
            if (_bone == null) return; Quaternion[] q = Pose.Q; Transform hips = _bone[PoseBones.Hips];
            if (hips != null) { hips.SetLocalPositionAndRotation(Pose.Hips * HipHeight, q[PoseBones.Hips]); _written[PoseBones.Hips] = q[PoseBones.Hips]; }
            for (int b = 2; b < q.Length; b++)
            {
                Quaternion a = q[b], w = _written[b]; if (a.x == w.x && a.y == w.y && a.z == w.z && a.w == w.w) continue; _written[b] = a; Transform t = _bone[b]; if (t != null) t.localRotation = a;
            }
        }

        /// <summary>The body the clips were made for: joints of rig.py's average adult, left side given, right side mirrored.</summary>
        public static readonly Vector3[] Usual = UsualJoints();
        static Vector3[] UsualJoints()
        {
            float[] middle = { 0f, 0f, 0f,  0f, 0.9561f, -0.0078f,  0f, 0.0785f, -0.0175f,  0f, 0.1278f, -0.0023f,  0f, 0.1368f, -0.021f,  0f, 0.2078f, 0.0628f,  0f, 0.0576f, 0.0138f,  0f, 0.037f, 0.0175f,  0f, 0.0068f, 0.017f };
            float[] face = { -0.0293f, 0.0386f, 0.0837f,  -0.0293f, 0.0386f, 0.0837f,  -0.0293f, 0.0386f, 0.0837f,  -0.0342f, 0.0594f, 0.1063f };
            float[] arm =
            {
                -0.0231f, 0.1322f, 0.0755f,  -0.17f, -0.0289f, -0.0072f,  0f, 0f, 0f,  -0.2509f, 0f, 0f,  -0.1081f, 0f, 0f,  -0.2213f, 0f, 0f,
                -0.2573f, 0f, 0f,  -0.0409f, -0.0038f, 0.0264f,  -0.0116f, -0.0238f, 0.0207f,  -0.0269f, -0.0201f, 0.0213f,  -0.1118f, -0.0059f, 0.028f,  -0.028f, 0f, 0.0039f,
                -0.0252f, 0f, 0.0035f,  -0.1112f, 0f, 0f,  -0.0368f, 0f, -0.0057f,  -0.0291f, 0f, -0.0045f,  -0.1045f, 0.0007f, -0.021f,  -0.0308f, 0f, -0.0107f,
                -0.0254f, 0f, -0.0088f,  -0.0942f, -0.005f, -0.0413f,  -0.0206f, 0f, -0.0101f,  -0.0152f, 0f, -0.0075f,
            };
            float[] leg = { -0.1109f, -0.018f, 0.004f,  0f, 0f, 0f,  0f, -0.4239f, 0f,  0f, -0.4427f, 0f,  -0.0107f, -0.0312f, 0.1353f };
            var o = new Vector3[PoseBones.Count]; void Fill(int first, float[] v, float side) { for (int i = 0; i < v.Length / 3; i++) o[first + i] = new Vector3(v[i * 3] * side, v[i * 3 + 1], v[i * 3 + 2]); }
            Fill(0, middle, 1f); Fill(PoseBones.Eye, face, 1f); Fill(PoseBones.Eye + PoseBones.FaceStep, face, -1f); Fill(PoseBones.Shoulder, arm, 1f); Fill(PoseBones.Shoulder + PoseBones.ArmStep, arm, -1f);
            Fill(PoseBones.UpperLeg, leg, 1f); Fill(PoseBones.UpperLeg + PoseBones.LegStep, leg, -1f); return o;
        }
    }
}
