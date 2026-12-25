using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// A foot told by where its sole would lie if it were flat, instead of by its ankle. While the numbers of place and heading stand still, the foot
    /// rolls from heel to ball without sliding, whatever the pitch does.
    /// </summary>
    public struct FootPose
    {
        /// <summary>Point of the flat sole under the ankle, metres; y is unused.</summary>
        public Vector3 Place;
        /// <summary>Heading, toes down (positive) or up, roll, all radians; clear height of the lowest point; bend of the toes, negative = tips up.</summary>
        public float Yaw, Pitch, Roll, Lift, Toe;

        public static FootPose Mix(in FootPose a, in FootPose b, float t) => new FootPose
        {
            Place = Vector3.LerpUnclamped(a.Place, b.Place, t), Yaw = a.Yaw + PoseMath.Wrap(b.Yaw - a.Yaw) * t, Pitch = Mathf.LerpUnclamped(a.Pitch, b.Pitch, t),
            Roll = Mathf.LerpUnclamped(a.Roll, b.Roll, t), Lift = Mathf.LerpUnclamped(a.Lift, b.Lift, t), Toe = Mathf.LerpUnclamped(a.Toe, b.Toe, t)
        };
        public void Add(in FootPose b, float w) { Place += b.Place * w; Yaw += b.Yaw * w; Pitch += b.Pitch * w; Roll += b.Roll * w; Lift += b.Lift * w; Toe += b.Toe * w; }

        /// <summary>Ankle from the point under the flat sole, before heading and slope: the foot rolls about its heel or its ball.</summary>
        public static Vector3 Ankle(PersonRig rig, float pitch)
        {
            Vector3 pivot = pitch > 0f ? new Vector3(0f, 0f, rig.Ball.z) : new Vector3(0f, 0f, rig.Heel.z); return pivot + PoseMath.RotX(pitch) * (new Vector3(0f, rig.Ankle, 0f) - pivot);
        }
        /// <summary>Reads a foot out of a worked-out pose.</summary>
        public static FootPose Of(PersonRig rig, int foot)
        {
            Quaternion w = rig.W[foot]; Vector3 f = w * Vector3.forward, r = w * Vector3.right; var p = new FootPose { Yaw = Mathf.Atan2(f.x, f.z), Pitch = Mathf.Asin(Mathf.Clamp(-f.y, -1f, 1f)), Roll = Mathf.Asin(Mathf.Clamp(r.y, -1f, 1f)), Toe = PoseMath.TwistX(rig.Pose.Q[foot + 1]) };
            Vector3 a = rig.P[foot] - PoseMath.RotY(p.Yaw) * Ankle(rig, p.Pitch); p.Lift = a.y; a.y = 0f; p.Place = a; return p;
        }
    }

    /// <summary>The paths of both feet through one clip, worked out once on the body the clip was made for. Lengths are in hip heights.</summary>
    public sealed class ClipFeet
    {
        public readonly Clip Clip; readonly FootPose[] _left, _right;
        /// <summary>For walking clips: moments of a cycle at which the left foot lands (0 by definition), the right foot lands, and how long each stays, as shares of the cycle.</summary>
        public readonly float LeftStart, RightStart, LeftStay, RightStay;
        static readonly Dictionary<Clip, ClipFeet> Known = new Dictionary<Clip, ClipFeet>();

        public static ClipFeet Of(Clip clip) { if (!Known.TryGetValue(clip, out ClipFeet f)) Known[clip] = f = new ClipFeet(clip); return f; }

        ClipFeet(Clip clip)
        {
            Clip = clip; var rig = new PersonRig(PersonRig.Usual); int n = Mathf.Max(2, clip.Frames); _left = new FootPose[n]; _right = new FootPose[n]; float k = 1f / rig.HipHeight, turnL = 0f, turnR = 0f;
            for (int i = 0; i < n; i++)
            {
                clip.Sample(Mathf.Min(i / clip.Fps, clip.Duration * 0.99999f), rig.Pose); rig.Forward(0, PoseBones.Spine); rig.Forward(PoseBones.UpperLeg); FootPose l = FootPose.Of(rig, PoseBones.Foot), r = FootPose.Of(rig, PoseBones.Foot + PoseBones.LegStep);
                if (i > 0) { l.Yaw = turnL + PoseMath.Wrap(l.Yaw - turnL); r.Yaw = turnR + PoseMath.Wrap(r.Yaw - turnR); } turnL = l.Yaw; turnR = r.Yaw;
                l.Place *= k; l.Lift *= k; r.Place *= k; r.Lift *= k; _left[i] = l; _right[i] = r;
            }
            if (clip.LeftContacts.Length >= 2 && clip.RightContacts.Length >= 2)
            {
                LeftStart = clip.LeftContacts[0] / clip.Duration; LeftStay = Mathf.Min(0.95f, (clip.LeftContacts[1] - clip.LeftContacts[0]) / clip.Duration);
                RightStart = PoseMath.Frac((clip.RightContacts[0] - clip.LeftContacts[0]) / clip.Duration); RightStay = Mathf.Min(0.95f, (clip.RightContacts[1] - clip.RightContacts[0]) / clip.Duration);
            }
            else { RightStart = 0.5f; LeftStay = RightStay = 0.5f; }
        }

        public FootPose At(bool left, float time)
        {
            FootPose[] t = left ? _left : _right; float f = (Clip.Loop ? Mathf.Repeat(time, Clip.Duration) : Mathf.Clamp(time, 0f, Clip.Duration)) * Clip.Fps; int i = Mathf.Clamp((int)f, 0, t.Length - 2); return FootPose.Mix(t[i], t[i + 1], Mathf.Clamp01(f - i));
        }
        /// <summary>
        /// The foot at a share of its own step: 0 to 1 over the time it stands, 1 to 2 over the time it swings. This lines up clips whose feet stand for
        /// different shares of the cycle.
        /// </summary>
        public FootPose Step(bool left, float step)
        {
            float start = left ? LeftStart : LeftStart + RightStart, stay = left ? LeftStay : RightStay, at = step < 1f ? step * stay : stay + (step - 1f) * (1f - stay); return At(left, (start + at) * Clip.Duration);
        }
    }
}
