using UnityEngine;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Both feet in the world. A planted foot does not move: its place and heading are held from the moment it lands until it lifts, whatever the clip or
    /// the body does above it. A foot in the air travels from where it really stood to the spot where it will really land.
    /// </summary>
    public sealed class PersonFeet
    {
        public struct Foot
        {
            /// <summary>Place and Yaw are in the world here. Height of the ground under the foot and its slope.</summary>
            public FootPose Now; public float Ground; public Vector3 Normal; public bool Planted, Landed; public float Strength; public Footing On;
            internal FootPose From; internal float U0, Step, StepTime, High, GroundFrom, GroundTo; internal Vector3 NormalFrom, NormalTo, Land, Nudge; internal float LandYaw; internal bool Stepping, Fixed, Searched; internal Vector3 FromShift; internal float FromYaw, Air;
        }
        public readonly Foot[] F = new Foot[2];
        /// <summary>How far the hips come down so that both legs reach.</summary>
        public float Drop => _drop;
        PersonGround _ground; float _drop, _dropSpeed; readonly Vector3[] _ankle = new Vector3[2]; readonly Quaternion[] _turn = new Quaternion[2];

        public PersonFeet(PersonGround ground) { _ground = ground; }
        public void Use(PersonGround ground) { _ground = ground; }
        public bool AnyInAir => !F[0].Planted || !F[1].Planted;
        public bool Stepping => F[0].Stepping || F[1].Stepping;

        /// <summary>Puts both feet down at once, for a new scene or after a jump in place.</summary>
        public void Place(int i, in FootPose world, float near)
        {
            ref Foot f = ref F[i]; f = default; f.Now = world; f.Now.Lift = f.Now.Pitch = f.Now.Roll = f.Now.Toe = 0f; _ground.Probe(world.Place.x, world.Place.z, near, out f.On); f.Ground = f.On.Height; f.Normal = f.On.Normal; f.Planted = true; f.Air = 0f; _drop = _dropSpeed = 0f;
        }

        // ---------------------------------------------------------------- walking

        /// <summary>
        /// One foot of a walking body. clip: where the clip puts it now, in the world. share: progress of its step, 0 to 1 on the ground, 1 to 2 in the air.
        /// landing: where the clip will put it down, foreseen from the speed of the body. seconds: time left until then.
        /// </summary>
        public void Walk(int i, in FootPose clip, float share, in FootPose landing, float seconds, float near, float dt)
        {
            ref Foot f = ref F[i]; f.Landed = false; f.Stepping = false; f.StepTime = 0f;
            if (share < 1f)
            {
                if (!f.Planted) Touch(ref f, near, Mathf.Clamp(f.Air * 3f, 0.3f, 1f)); f.Now.Lift = Settle(f.Now.Lift, 0f, dt); f.Now.Pitch = Mathf.Lerp(f.Now.Pitch, clip.Pitch, PoseMath.Ease(dt, 0.018f)); f.Now.Roll = Settle(f.Now.Roll, 0f, dt);
                f.Now.Toe = -Mathf.Max(0f, f.Now.Pitch) * 0.92f; return;
            }
            float u = share - 1f;
            if (f.Planted) { f.Planted = false; f.U0 = u; f.From = f.Now; f.GroundFrom = f.Ground; f.NormalFrom = f.Normal; f.FromShift = f.Now.Place - clip.Place; f.FromYaw = PoseMath.Wrap(f.Now.Yaw - clip.Yaw); f.Fixed = false; f.Searched = false; f.Nudge = Vector3.zero; f.Air = 0f; f.GroundTo = f.Ground; f.NormalTo = f.Normal; }
            f.Air += dt; float k = Mathf.Clamp01((u - f.U0) / Mathf.Max(0.05f, 1f - f.U0));
            if (!f.Fixed)
            {
                if (!f.Searched && k > 0.35f) { f.Searched = true; f.Nudge = Seek(landing, near); }
                f.Land = landing.Place + f.Nudge; f.LandYaw = landing.Yaw; if (_ground.Probe(f.Land.x, f.Land.z, near, out Footing g)) { f.GroundTo = Mathf.Lerp(f.GroundTo, g.Height, k < 0.1f ? 1f : PoseMath.Ease(dt, 0.03f)); f.NormalTo = g.Normal; f.On = g; } if (k > 0.86f) { f.Fixed = true; f.GroundTo = f.On.Height; }
            }
            float s = PoseMath.Smooth(k); f.Now.Place = clip.Place + f.FromShift * (1f - s) + (f.Land - landing.Place) * s; f.Now.Yaw = clip.Yaw + f.FromYaw * (1f - s) + PoseMath.Wrap(f.LandYaw - landing.Yaw) * s;
            float early = PoseMath.Smooth(k * 4f); f.Now.Pitch = Mathf.Lerp(f.From.Pitch, clip.Pitch, early); f.Now.Roll = Mathf.Lerp(f.From.Roll, clip.Roll, early); f.Now.Toe = Mathf.Lerp(f.From.Toe, clip.Toe, early); f.Now.Lift = Mathf.Lerp(f.From.Lift, Mathf.Max(0f, clip.Lift), early);
            Over(ref f, k);
        }

        /// <summary>Height of the ground line under a foot in the air: up steps early, down steps late, over an edge with room to spare.</summary>
        static void Over(ref Foot f, float k)
        {
            float d = f.GroundTo - f.GroundFrom, s = d > 0f ? PoseMath.Smooth(k / 0.62f) : PoseMath.Smooth((k - 0.38f) / 0.62f); f.Ground = f.GroundFrom + d * s; f.Normal = Vector3.Lerp(f.NormalFrom, f.NormalTo, PoseMath.Smooth(k)).normalized;
            if (Mathf.Abs(d) > 0.04f) f.Now.Lift += Mathf.Min(0.07f, Mathf.Abs(d) * 0.45f) * Mathf.Sin(Mathf.PI * k);
        }
        void Touch(ref Foot f, float near, float strength)
        {
            f.Planted = true; f.Landed = true; f.Strength = strength; if (_ground.Probe(f.Now.Place.x, f.Now.Place.z, near, out Footing g)) { f.On = g; f.Ground = g.Height; f.Normal = g.Normal; } else f.Ground = f.GroundTo;
        }
        static float Settle(float x, float to, float dt) => Mathf.Lerp(x, to, PoseMath.Ease(dt, 0.02f));

        /// <summary>Looks for a place near the foreseen one where heel and ball rest on the same surface, so that nobody stands with half a foot off a step.</summary>
        Vector3 Seek(in FootPose at, float near)
        {
            Vector3 ahead = new Vector3(Mathf.Sin(at.Yaw), 0f, Mathf.Cos(at.Yaw)); if (Flat(at.Place, ahead, near)) return Vector3.zero;
            for (int i = 1; i <= 3; i++) for (int side = 1; side >= -1; side -= 2) { Vector3 n = ahead * (0.05f * i * side); if (Flat(at.Place + n, ahead, near)) return n; }
            return Vector3.zero;
        }
        bool Flat(in Vector3 p, in Vector3 ahead, float near)
        {
            if (!_ground.Probe(p.x + ahead.x * 0.17f, p.z + ahead.z * 0.17f, near, out Footing a) || !_ground.Probe(p.x - ahead.x * 0.06f, p.z - ahead.z * 0.06f, near, out Footing b)) return false;
            float slope = a.Normal.y > 0.3f ? -(a.Normal.x * ahead.x + a.Normal.z * ahead.z) / a.Normal.y : 0f; return Mathf.Abs(a.Height - b.Height - slope * 0.23f) < 0.035f;
        }

        // ---------------------------------------------------------------- standing

        /// <summary>
        /// One foot of a body that stays where it is. It keeps its place until that place is too far from home, then takes one step. Returns how badly it wants to.
        /// </summary>
        public float Want(int i, in FootPose home)
        {
            ref Foot f = ref F[i]; Vector3 d = f.Now.Place - home.Place; d.y = 0f; return d.magnitude / 0.105f + Mathf.Abs(PoseMath.Wrap(f.Now.Yaw - home.Yaw)) / 0.55f;
        }
        public void Lift(int i, float seconds, float high)
        {
            ref Foot f = ref F[i]; if (f.Stepping) return; f.From = f.Now; f.GroundFrom = f.Ground; f.NormalFrom = f.Normal; f.Stepping = true; f.Step = 0f; f.StepTime = Mathf.Max(0.12f, seconds); f.High = high; f.Planted = false; f.Air = 0f; f.GroundTo = f.Ground; f.NormalTo = f.Normal;
        }
        /// <summary>home: where the foot belongs now, in the world, seen a little ahead when the body still drifts.</summary>
        public void Stand(int i, in FootPose home, float near, float dt)
        {
            ref Foot f = ref F[i]; f.Landed = false; if (!f.Planted && !f.Stepping) { Lift(i, 0.26f, 0.03f); }
            if (!f.Stepping) { f.Now.Lift = Settle(f.Now.Lift, 0f, dt); f.Now.Pitch = Settle(f.Now.Pitch, home.Pitch, dt); f.Now.Roll = Settle(f.Now.Roll, 0f, dt); f.Now.Toe = -Mathf.Max(0f, f.Now.Pitch) * 0.92f; return; }
            f.Step += dt / f.StepTime; f.Air += dt; float k = Mathf.Clamp01(f.Step), s = PoseMath.Smooth(k); if (k < 0.8f || f.Land == Vector3.zero) { f.Land = home.Place; f.LandYaw = home.Yaw; if (_ground.Probe(f.Land.x, f.Land.z, near, out Footing g)) { f.On = g; f.GroundTo = g.Height; f.NormalTo = g.Normal; } }
            f.Now.Place = Vector3.Lerp(f.From.Place, f.Land, s); f.Now.Yaw = f.From.Yaw + PoseMath.Wrap(f.LandYaw - f.From.Yaw) * s; float reach = Mathf.Clamp01((f.Land - f.From.Place).magnitude / 0.35f);
            float off = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k / 0.55f)) * (0.22f + 0.30f * reach), on = Mathf.Sin(Mathf.PI * Mathf.Clamp01((k - 0.55f) / 0.45f)) * (0.05f + 0.16f * reach); f.Now.Pitch = f.From.Pitch * (1f - PoseMath.Smooth(k * 3f)) + off - on;
            f.Now.Roll = f.From.Roll * (1f - s); f.Now.Toe = -Mathf.Max(0f, f.Now.Pitch) * 0.7f * (1f - PoseMath.Smooth((k - 0.2f) * 4f)); f.Now.Lift = f.From.Lift * (1f - s) + f.High * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.85f)), 1.3f); Over(ref f, k);
            if (k >= 1f) { f.Stepping = false; Touch(ref f, near, 0.35f); f.Now.Lift = 0f; }
        }

        // ---------------------------------------------------------------- legs

        /// <summary>
        /// Bends the legs so that the soles lie as told. The rig's trunk must be worked out. origin and heading: the body's place in the world. weight: 0 leaves the
        /// legs of the pose alone.
        /// </summary>
        public void Solve(PersonRig rig, in Vector3 origin, float heading, float dt, float weight = 1f)
        {
            if (weight <= 0.001f) return; Quaternion back = PoseMath.RotY(-heading); float full = (rig.Thigh + rig.Shin) * 0.993f, need = 0f;
            for (int i = 0; i < 2; i++)
            {
                Aim(rig, i, origin, back); Vector3 hip = rig.P[PoseBones.Hips] + rig.W[PoseBones.Hips] * rig.Offset[PoseBones.UpperLeg + i * PoseBones.LegStep], d = _ankle[i] - hip; float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z), most = Mathf.Sqrt(Mathf.Max(0.04f, full * full - flat * flat)), low = hip.y - _ankle[i].y - most;
                need = Mathf.Max(need, F[i].Planted ? low : low * 0.6f);
            }
            need = Mathf.Clamp(need, 0f, 0.42f * rig.HipHeight); PoseMath.Spring(ref _drop, ref _dropSpeed, need, need > _drop ? 0.028f : 0.09f, dt); if (_drop < 0f) { _drop = 0f; _dropSpeed = 0f; }
            Vector3 sink = new Vector3(0f, -_drop * weight, 0f); rig.Pose.Hips += sink / rig.HipHeight; for (int b = PoseBones.Hips; b < PoseBones.UpperLeg; b++) rig.P[b] += sink;
            for (int i = 0; i < 2; i++)
            {
                int ul = PoseBones.UpperLeg + i * PoseBones.LegStep; Vector3 hip = rig.P[PoseBones.Hips] + rig.W[PoseBones.Hips] * rig.Offset[ul]; ref Foot f = ref F[i];
                for (int k = 0; k < 4; k++) { float over = (_ankle[i] - hip).magnitude - full; if (over <= 0.0005f || f.Now.Pitch > 1.0f) break; f.Now.Pitch = Mathf.Max(0f, f.Now.Pitch) + Mathf.Min(0.25f, over / (rig.Ball.z * 0.9f)); f.Now.Toe = -f.Now.Pitch * 0.92f; Aim(rig, i, origin, back); } // the heel comes up before the leg gets too long
                Quaternion thigh = rig.W[PoseBones.Hips] * rig.Pose.Q[ul]; Vector3 toes = _turn[i] * Vector3.forward; toes.y = 0f; Vector3 pole = thigh * Vector3.forward * 0.55f + toes.normalized * 0.45f, goal = _ankle[i]; Quaternion foot = _turn[i];
                if (weight < 0.999f) { rig.Forward(ul, ul + PoseBones.LegStep); goal = Vector3.Lerp(rig.P[ul + 3], goal, weight); foot = PoseMath.Blend(rig.W[ul + 3], foot, weight); }
                PoseMath.Limb(hip, goal, rig.Thigh, rig.Shin, pole, PoseMath.LegRest, 0.012f, out Quaternion upper, out Quaternion lower, out Vector3 knee, out Vector3 end);
                rig.P[ul] = rig.P[ul + 1] = hip; rig.Turn(ul, upper); rig.W[ul + 1] = upper; rig.P[ul + 2] = knee; rig.Turn(ul + 2, lower); rig.P[ul + 3] = end; rig.Turn(ul + 3, foot);
                Quaternion toe = PoseMath.RotX(f.Now.Toe); rig.Pose.Q[ul + 4] = weight < 0.999f ? PoseMath.Blend(rig.Pose.Q[ul + 4], toe, weight) : toe; rig.W[ul + 4] = rig.W[ul + 3] * rig.Pose.Q[ul + 4]; rig.P[ul + 4] = rig.P[ul + 3] + rig.W[ul + 3] * rig.Offset[ul + 4];
            }
        }

        void Aim(PersonRig rig, int i, in Vector3 origin, in Quaternion back)
        {
            ref Foot f = ref F[i]; Vector3 n = f.Normal; float ease = 1f / (1f + f.Now.Lift * 14f); n = Vector3.Lerp(Vector3.up, n, ease).normalized; Quaternion slope = n.y > 0.99999f ? Quaternion.identity : PoseMath.FromTo(Vector3.up, n), turn = PoseMath.RotY(f.Now.Yaw);
            Vector3 a = slope * (turn * FootPose.Ankle(rig, f.Now.Pitch) + new Vector3(0f, f.Now.Lift, 0f)) + new Vector3(f.Now.Place.x, f.Ground, f.Now.Place.z); _ankle[i] = back * (a - origin); _turn[i] = back * (slope * turn * PoseMath.RotX(f.Now.Pitch) * PoseMath.RotZ(f.Now.Roll));
        }

        /// <summary>World place of the sole point that carries the weight. For tests: while a foot is planted this must not move.</summary>
        public Vector3 Contact(PersonRig rig, int i) { ref Foot f = ref F[i]; Vector3 p = PoseMath.RotY(f.Now.Yaw) * new Vector3(0f, 0f, f.Now.Pitch > 0f ? rig.Ball.z : rig.Heel.z); return new Vector3(f.Now.Place.x + p.x, f.Ground, f.Now.Place.z + p.z); }
    }
}
