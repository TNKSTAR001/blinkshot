using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>What the body is asked to do on its feet this frame. Place, heading and velocity are in the world; everything comes from the simulation.</summary>
    public struct GaitWish
    {
        public Vector3 Place, Velocity; public float Heading, Turning;
        /// <summary>0..1: carries a probe with both hands; crouches.</summary>
        public bool Carrying; public float Crouch;
        /// <summary>Metres each foot stands wider than usual, and how far the whole stance is set off from under the body, in body space.</summary>
        public float Wide; public Vector3 Brace;
        /// <summary>0 at ease .. 1 fighting for balance: quicker and shorter steps.</summary>
        public float Hurry;
        /// <summary>False while something else owns the feet (a cab, the ground).</summary>
        public bool Feet;
    }

    /// <summary>
    /// Standing, walking, jogging and running as one motion with one phase: 0 when the left foot lands. Speed decides which clips play and how far they
    /// stretch; direction turns the legs under a chest that keeps looking ahead. Fills a pose and drives PersonFeet.
    /// </summary>
    public sealed class PersonGait
    {
        enum Way { Ahead, Back, Left, Right }
        readonly Clip _idle, _crouch, _carryIdle; readonly ClipFeet _idleFeet, _crouchFeet, _carryIdleFeet; readonly ClipFeet[] _ahead, _back, _left, _right, _carry; readonly float[] _w = new float[3];
        readonly Pose _a = new Pose(), _b = new Pose(), _c = new Pose(); Way _way; float _leg, _legSpeed, _pace, _paceSpeed, _amount, _amountSpeed, _carrying, _carryingSpeed, _time; bool _moving, _known;
        ClipFeet[] _set; float _cycle, _natural; Quaternion _turned;

        public float Phase, Rate, Stretch;
        /// <summary>0 standing .. 1 walking or faster.</summary>
        public float Amount => _amount;
        public bool Moving => _moving;
        /// <summary>Angle of the legs against the chest, radians.</summary>
        public float LegTurn => _leg;
        /// <summary>True in the frame in which another set of clips took over; blend the seam.</summary>
        public bool Changed { get; private set; }
        public float ChangeTime { get; private set; }
        /// <summary>Seconds of idling so far; lets callers start people at different moments.</summary>
        public float IdleTime { get => _time; set => _time = value; }

        public PersonGait(ClipPack p)
        {
            ClipFeet Of(string n) => ClipFeet.Of(p.Get(n)); _idle = p.Get("idle"); _crouch = p.Get("crouch_idle"); _carryIdle = p.Get("carry_probe_idle"); _idleFeet = ClipFeet.Of(_idle); _crouchFeet = ClipFeet.Of(_crouch); _carryIdleFeet = ClipFeet.Of(_carryIdle);
            _ahead = new[] { Of("walk"), Of("jog"), Of("run") }; _back = new[] { Of("walk_back") }; _left = new[] { Of("strafe_left") }; _right = new[] { Of("strafe_right") }; _carry = new[] { Of("carry_probe_walk") }; _set = _ahead;
        }

        /// <summary>Stands still at once, for a new scene or after a jump in place.</summary>
        public void Reset(in GaitWish g, PersonRig rig, PersonFeet feet) { _moving = false; _known = true; _leg = _legSpeed = _pace = _paceSpeed = _amount = _amountSpeed = 0f; _carrying = g.Carrying ? 1f : 0f; _carryingSpeed = 0f; for (int i = 0; i < 2; i++) feet.Place(i, Home(i, g, rig, g.Place, g.Heading), g.Place.y); }

        public void Play(in GaitWish g, PersonRig rig, PersonFeet feet, Pose pose, float dt)
        {
            Changed = false; if (!_known) Reset(g, rig, feet); _time += dt; Vector3 v = g.Velocity; v.y = 0f; float speed = v.magnitude, to = speed > 0.05f ? PoseMath.Wrap(Mathf.Atan2(v.x, v.z) - g.Heading) : 0f;
            if (!_moving && speed > 0.30f && g.Feet) { _moving = true; Choose(speed, to, g.Carrying, true); _pace = speed; _paceSpeed = 0f; Weights(speed, rig); Begin(g, rig, feet, to); Changed = true; ChangeTime = 0.085f; }
            else if (_moving && (speed < 0.17f || !g.Feet)) { _moving = false; Changed = true; ChangeTime = 0.11f; }
            else if (_moving && Choose(speed, to, g.Carrying, false)) { Changed = true; ChangeTime = 0.075f; }
            PoseMath.Spring(ref _carrying, ref _carryingSpeed, g.Carrying ? 1f : 0f, 0.08f, dt); PoseMath.Spring(ref _pace, ref _paceSpeed, speed, 0.045f, dt); PoseMath.Spring(ref _amount, ref _amountSpeed, _moving ? Mathf.Lerp(0.35f, 1f, PoseMath.Smooth(speed / 1.15f)) : 0f, _moving ? 0.07f : 0.06f, dt); _amount = Mathf.Clamp01(_amount);
            if (_moving)
            {
                PoseMath.Spring(ref _leg, ref _legSpeed, Mathf.Clamp(LegGoal(to), -1.4f, 1.4f), 0.07f, dt); Weights(_pace, rig); float ratio = Mathf.Max(0.02f, _pace) / _natural; Rate = Mathf.Clamp(Mathf.Sqrt(ratio), 0.62f + 0.35f * g.Hurry, 1.38f); Stretch = Mathf.Clamp(ratio / Rate, 0.05f, 1.6f); Phase = PoseMath.Frac(Phase + dt * Rate / _cycle);
                Walk(g, v, rig, feet, dt);
            }
            else { PoseMath.Spring(ref _leg, ref _legSpeed, 0f, 0.09f, dt); if (g.Feet) Stand(g, v, rig, feet, dt); }
            Body(g, pose);
        }

        // ---------------------------------------------------------------- choice

        bool Choose(float speed, float to, bool carrying, bool fresh)
        {
            float a = Mathf.Abs(to) / PoseMath.Deg; Way w = _way;
            if (speed > 0.25f || fresh)
            {
                float side = speed > 2.3f || carrying ? 12f : 0f; bool ahead = w == Way.Ahead && !fresh, back = w == Way.Back && !fresh;
                if (a < (ahead ? 76f : 60f) + side) w = Way.Ahead; else if (a > (back ? 104f : 120f) - side) w = Way.Back; else if (side > 0f) w = a < 90f ? Way.Ahead : Way.Back; else w = to < 0f ? Way.Left : Way.Right;
            }
            ClipFeet[] set = w == Way.Ahead ? (carrying ? _carry : _ahead) : w == Way.Back ? _back : w == Way.Left ? _left : _right; bool other = set != _set; if (other || fresh) { _way = w; _set = set; _leg = Mathf.Clamp(LegGoal(to), -1.4f, 1.4f); _legSpeed = 0f; }
            return other && !fresh;
        }
        float LegGoal(float to) => _way == Way.Ahead ? to : _way == Way.Back ? PoseMath.Wrap(to - Mathf.PI) : _way == Way.Right ? PoseMath.Wrap(to - Mathf.PI * 0.5f) : PoseMath.Wrap(to + Mathf.PI * 0.5f);
        void Weights(float speed, PersonRig rig)
        {
            _w[0] = 1f; _w[1] = _w[2] = 0f; float s = speed / Mathf.Sqrt(rig.Scale);
            if (_set == _ahead) { float j = PoseMath.Ramp(s, 1.95f, 2.75f), r = PoseMath.Ramp(s, 3.7f, 4.9f); _w[0] = 1f - j; _w[1] = j * (1f - r); _w[2] = j * r; }
            _cycle = _natural = 0f; for (int i = 0; i < _set.Length; i++) { _cycle += _w[i] * _set[i].Clip.Duration; _natural += _w[i] * _set[i].Clip.Speed.magnitude * rig.Scale; }
            if (_natural < 0.1f) _natural = 1.4f; if (_cycle < 0.1f) _cycle = 1f;
        }

        /// <summary>Which foot goes first: the one left behind. The cycle starts where the other foot really stands under the body.</summary>
        void Begin(in GaitWish g, PersonRig rig, PersonFeet feet, float to)
        {
            Vector3 dir = PoseMath.RotY(g.Heading + to) * Vector3.forward, l = feet.F[0].Now.Place - g.Place, r = feet.F[1].Now.Place - g.Place; float behindL = -Vector3.Dot(l, dir), behindR = -Vector3.Dot(r, dir), side = Mathf.Sin(to); // moving to the right, the right foot leads
            int swing = behindL - side * 0.12f > behindR + side * 0.12f - 0.004f ? 0 : 1; if (!feet.F[0].Planted) swing = 0; else if (!feet.F[1].Planted) swing = 1; float stands = swing == 0 ? -behindR : -behindL;
            Marks(1 - swing, out float start, out float stay); float reach = 0.24f * rig.HipHeight; Phase = PoseMath.Frac(start + Mathf.Clamp(0.5f - stands / (2f * reach), 0.3f, 0.7f) * stay);
        }
        void Marks(int foot, out float start, out float stay) { start = stay = 0f; for (int i = 0; i < _set.Length; i++) { start += _w[i] * (foot == 0 ? 0f : _set[i].RightStart); stay += _w[i] * (foot == 0 ? _set[i].LeftStay : _set[i].RightStay); } }

        // ---------------------------------------------------------------- feet

        void Walk(in GaitWish g, in Vector3 v, PersonRig rig, PersonFeet feet, float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                Marks(i, out float start, out float stay); float rel = PoseMath.Frac(Phase - start), share = rel < stay ? rel / stay : 1f + (rel - stay) / (1f - stay), left = (1f - Mathf.Clamp01(share - 1f)) * (1f - stay) * _cycle / Rate;
                FootPose now = Track(i, share), land = Track(i, 0f); Fit(ref now, i, g, rig); Fit(ref land, i, g, rig); float turn = Mathf.Clamp(g.Turning * left, -0.5f, 0.5f); feet.Walk(i, World(now, g.Place, g.Heading), share, World(land, g.Place + v * left, g.Heading + turn), left, g.Place.y, dt);
            }
        }
        FootPose Track(int foot, float share) { var p = new FootPose(); for (int i = 0; i < _set.Length; i++) if (_w[i] > 0.001f) p.Add(_set[i].Step(foot == 0, share), _w[i]); return p; }
        void Fit(ref FootPose p, int foot, in GaitWish g, PersonRig rig)
        {
            float h = rig.HipHeight, small = Mathf.Clamp01(Stretch); p.Place *= h; p.Lift *= h * Mathf.Lerp(0.5f, 1f, small); p.Pitch *= Mathf.Lerp(0.45f, 1f, small); if (_way == Way.Left || _way == Way.Right) p.Place.x *= Stretch; else p.Place.z *= Stretch; p.Place.x += (foot == 0 ? -1f : 1f) * g.Wide * 0.6f;
            Quaternion q = PoseMath.RotY(_leg); p.Place = q * p.Place + g.Brace; p.Yaw += _leg;
        }
        static FootPose World(FootPose p, in Vector3 place, float heading) { p.Place = place + PoseMath.RotY(heading) * p.Place; p.Yaw += heading; return p; }

        FootPose Home(int i, in GaitWish g, PersonRig rig, in Vector3 place, float heading)
        {
            FootPose p = _idleFeet.At(i == 0, 0f); if (_carrying > 0.01f) p = FootPose.Mix(p, _carryIdleFeet.At(i == 0, 0f), _carrying); if (g.Crouch > 0.01f) p = FootPose.Mix(p, _crouchFeet.At(i == 0, 0f), g.Crouch);
            p.Place *= rig.HipHeight; p.Place.x += (i == 0 ? -1f : 1f) * g.Wide; p.Yaw += (i == 0 ? -1f : 1f) * g.Wide * 0.9f; p.Place += g.Brace; p.Lift = 0f; p.Toe = 0f; if (g.Crouch < 0.3f) p.Pitch = 0f; return World(p, place, heading);
        }
        void Stand(in GaitWish g, in Vector3 v, PersonRig rig, PersonFeet feet, float dt)
        {
            float seconds = Mathf.Lerp(0.42f, 0.25f, g.Hurry); Vector3 soon = g.Place + v * (seconds * 0.8f); float turn = Mathf.Clamp(g.Turning * seconds * 0.6f, -0.6f, 0.6f); FootPose l = Home(0, g, rig, soon, g.Heading + turn), r = Home(1, g, rig, soon, g.Heading + turn);
            if (!feet.AnyInAir || (g.Hurry > 0.85f && !feet.Stepping))
            {
                float a = feet.Want(0, l), b = feet.Want(1, r); int i = a > b ? 0 : 1; float most = Mathf.Max(a, b);
                if (most > 1f) feet.Lift(i, seconds * Mathf.Lerp(0.9f, 1.12f, Mathf.Clamp01(most / 3f)), (0.035f + 0.02f * Mathf.Min(most, 3f)) * rig.HipHeight);
            }
            feet.Stand(0, l, g.Place.y, dt); feet.Stand(1, r, g.Place.y, dt);
        }

        // ---------------------------------------------------------------- body

        void Body(in GaitWish g, Pose pose)
        {
            _idle.Sample(_time, pose); if (_carrying > 0.01f) { _carryIdle.Sample(_time, _c); pose.Blend(_c, _carrying); }
            if (g.Crouch > 0.01f) { _crouch.Sample(_time, _c); pose.Blend(_c, g.Crouch * (1f - 0.45f * _amount)); }
            if (_amount < 0.004f) return; _a.Clear(); float total = 0f; for (int i = 0; i < _set.Length; i++) if (_w[i] > 0.002f) { Clip c = _set[i].Clip; c.Sample((_set[i].LeftStart + Phase) * c.Duration, _b); _a.Add(_b, _w[i]); total += _w[i]; }
            _a.Finish(total); if (g.Crouch > 0.01f) _a.Hips.y -= 0.24f * g.Crouch;
            if (Mathf.Abs(_leg) > 0.002f)
            { // legs toward the way, chest ahead: the spine unwinds what the hips turned
                Quaternion q = PoseMath.RotY(_leg), back = PoseMath.RotY(-_leg / 3f); _a.Hips = q * _a.Hips; _a.Q[PoseBones.Hips] = q * _a.Q[PoseBones.Hips]; for (int b = PoseBones.Spine; b <= PoseBones.UpperChest; b++) _a.Q[b] = back * _a.Q[b];
            }
            pose.Blend(_a, _amount);
        }
    }
}
