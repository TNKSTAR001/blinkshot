using System;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// The 71 bones every person shares, in the order of tools/assetpipe/characters/rig.py. In the T-pose all rotations are identity and the bone axes are
    /// the body's own: +X to the person's right, +Y up, +Z forward. People differ only in the distances between joints, so any clip fits anybody.
    /// </summary>
    public static class PoseBones
    {
        public const int Count = 71;
        public const int Root = 0, Hips = 1, Spine = 2, Chest = 3, UpperChest = 4, Neck = 5, NeckUpper = 6, Head = 7, Jaw = 8;
        /// <summary>Left side; add the matching step for the right.</summary>
        public const int Eye = 9, UpperLid = 10, LowerLid = 11, Brow = 12, FaceStep = 4;
        public const int Shoulder = 17, UpperArm = 18, UpperArmTwist = 19, LowerArm = 20, LowerArmTwist1 = 21, LowerArmTwist2 = 22, Hand = 23, Fingers = 24, ArmStep = 22;
        public const int UpperLeg = 61, UpperLegTwist = 62, LowerLeg = 63, Foot = 64, Toes = 65, LegStep = 5;
        /// <summary>Joints of one hand: thumb, index, middle, ring, little; three each from the palm outward.</summary>
        public const int FingerJoints = 15;

        public static readonly string[] Names = new string[Count];
        public static readonly int[] Parent = new int[Count];

        static PoseBones()
        {
            int n = 0; void Add(string name, int parent) { Names[n] = name; Parent[n++] = parent; }
            Add("Root", -1); Add("Hips", Root); Add("Spine", Hips); Add("Chest", Spine); Add("UpperChest", Chest); Add("Neck", UpperChest); Add("NeckUpper", Neck); Add("Head", NeckUpper); Add("Jaw", Head);
            foreach (string s in Sides) { Add(s + "Eye", Head); Add(s + "UpperLid", Head); Add(s + "LowerLid", Head); Add(s + "Brow", Head); }
            foreach (string s in Sides)
            {
                int sh = n; Add(s + "Shoulder", UpperChest); Add(s + "UpperArm", sh); Add(s + "UpperArmTwist", sh + 1); Add(s + "LowerArm", sh + 1); Add(s + "LowerArmTwist1", sh + 3); Add(s + "LowerArmTwist2", sh + 3); Add(s + "Hand", sh + 3);
                int hand = n - 1; foreach (string f in FingerNames) { int p = hand; foreach (string j in JointNames) { Add(s + f + j, p); p = n - 1; } }
            }
            foreach (string s in Sides) { int u = n; Add(s + "UpperLeg", Hips); Add(s + "UpperLegTwist", u); Add(s + "LowerLeg", u); Add(s + "Foot", u + 2); Add(s + "Toes", u + 3); }
            if (n != Count) throw new InvalidOperationException("bone table");
        }
        static string[] Sides => new[] { "Left", "Right" };
        static string[] FingerNames => new[] { "Thumb", "Index", "Middle", "Ring", "Little" };
        static string[] JointNames => new[] { "Proximal", "Intermediate", "Distal" };

        public static int IndexOf(string name) => Array.IndexOf(Names, name);

        /// <summary>1 for the bones of the upper body, easing in over the spine so that a gesture bends the back a little too.</summary>
        public static readonly float[] UpperMask = Mask(b => b == Spine ? 0.25f : b == Chest ? 0.55f : b == UpperChest ? 0.8f : (b >= Neck && b < UpperLeg) ? 1f : 0f);
        /// <summary>Only the arms with their shoulders.</summary>
        public static readonly float[] ArmsMask = Mask(b => b >= Shoulder && b < UpperLeg ? 1f : 0f);
        public static readonly float[] LeftArmMask = Mask(b => b >= Shoulder && b < Shoulder + ArmStep ? 1f : 0f);
        public static readonly float[] RightArmMask = Mask(b => b >= Shoulder + ArmStep && b < UpperLeg ? 1f : 0f);
        static float[] Mask(Func<int, float> weight) { var m = new float[Count]; for (int i = 0; i < Count; i++) m[i] = weight(i); return m; }
    }
}
