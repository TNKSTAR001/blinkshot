using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Four wheels on their own springs: hubs, control arms, the live rear axle, spin and steering, the tyre pressed flat where it stands, a dead tyre folded round its rim, a wheel that is gone. The stance
    /// comes from Compression alone, so what moves on screen is what the simulation pushes with.
    /// </summary>
    internal sealed class VehicleWheels
    {
        sealed class Corner { public VehicleJoint Wheel, Hub, Arm; public float Radius, Width, Rim, ArmLength, Side; public Vector3 HubLocal; public bool WheelOnHub; public Material Tyre; public Renderer[] Sharp; public GameObject Soft, Half; public Material SoftTyre, HalfTyre; public Vector4 Ground; public float Look; public int Shown = -1; }

        static readonly int GroundId = Shader.PropertyToID("_TyreGround"), RadiusId = Shader.PropertyToID("_TyreRadius"), RimId = Shader.PropertyToID("_TyreRim");
        /// <summary>Spin, rad/s, at which the drawn holes start to strobe at sixty pictures a second, and at which nothing but a disc is left of them.</summary>
        const float HalfSpin = 11f, SoftSpin = 26f;

        readonly Corner[] _corners = new Corner[4]; readonly VehicleJoint _axle; readonly VehicleStance _stance; readonly float _track; readonly Vector3 _axleRest;
        /// <summary>Middle of each hub on screen, in the vehicle's axes, and how far the tyre is pressed in, m.</summary>
        public readonly Vector3[] Hubs = new Vector3[4]; public readonly float[] Squash = new float[4];

        public VehicleWheels(VehicleRig rig)
        {
            VehicleDef d = rig.State.Def; _stance = new VehicleStance(d); Shader shader = Shader.Find("PrairieStatic/VehicleTyre");
            for (int i = 0; i < 4 && i < d.Wheels.Length; i++)
            {
                WheelDef w = d.Wheels[i]; string at = VehicleParts.Corner[i]; var c = _corners[i] = new Corner { Wheel = rig.Joint("wheel_" + at), Hub = rig.Joint("hub_" + at), Arm = rig.Joint("susp_" + at), Radius = w.Radius, Width = w.Width, Rim = w.Radius * 0.545f, HubLocal = Conv.V(w.HubLocal), Side = w.HubLocal.X < 0f ? -1f : 1f };
                if (c.Arm != null) c.ArmLength = Mathf.Max(0.1f, Mathf.Abs(c.HubLocal.x) - Mathf.Abs(c.Arm.RestPosition.x)) * 0.76f; if (c.Wheel == null) continue;
                c.WheelOnHub = c.Hub != null && c.Wheel.Node.parent == c.Hub.Node; c.Sharp = c.Wheel.Node.GetComponentsInChildren<Renderer>(true); c.Tyre = Tyre(rig, c, shader); rig.Materials.Give(c.Wheel.Node, "veh_tyre", c.Tyre);
                VehicleWheelBlur blur = VehicleWheelBlur.Of(rig.Model, c.Wheel.Node.name, w.Radius); if (blur == null) continue;
                c.HalfTyre = Tyre(rig, c, shader); c.SoftTyre = Tyre(rig, c, shader); c.Half = blur.Place(rig.Materials, c.Wheel.Node, true, c.HalfTyre); c.Soft = blur.Place(rig.Materials, c.Wheel.Node, false, c.SoftTyre);
            }
            _axle = rig.Joint("axle_rear"); if (_axle != null) _axleRest = _axle.RestPosition; _track = d.Track > 0.1f ? d.Track : 1.7f;
        }

        static Material Tyre(VehicleRig rig, Corner c, Shader shader)
        {
            Material m = rig.Materials.Another("veh_tyre", shader); m.SetFloat(RadiusId, c.Radius); m.SetFloat(RimId, c.Rim); m.SetVector(GroundId, new Vector4(0f, -1f, 0f, c.Radius)); return m;
        }

        public void Frame(VehicleRig rig, in FrameInfo f, float distance)
        {
            VehicleMotion m = rig.Motion; VehicleState s = rig.State; float left = 0f, right = 0f;
            for (int i = 0; i < 4; i++) if (_corners[i] != null) { float up = _stance.Lift(i, m.Wheels[i].Compression); Hubs[i] = _corners[i].HubLocal + new Vector3(0f, up, 0f); if (i == 2) left = up; else if (i == 3) right = up; }
            float roll = 0f;
            if (_axle != null) { roll = Mathf.Atan2(right - left, 2f * Mathf.Abs(_corners[3].HubLocal.x)) * Mathf.Rad2Deg; _axle.Pose(new Vector3(0f, (left + right) * 0.5f, 0f), Quaternion.Euler(0f, 0f, roll)); }
            for (int i = 0; i < 4; i++)
            {
                Corner c = _corners[i]; if (c == null) continue; ref VehicleMotion.Wheel w = ref m.Wheels[i]; bool gone = w.Detached || s.PartMissing[(int)VehiclePart.WheelFL + i]; Vector3 up = Hubs[i] - c.HubLocal; float bent = s.PartDamage[(int)VehiclePart.WheelFL + i];
                if (c.Arm != null) c.Arm.Turn(Vector3.forward, c.Side * Mathf.Asin(Mathf.Clamp(up.y / c.ArmLength, -0.8f, 0.8f)) * Mathf.Rad2Deg);
                // A bent wheel leans in or out by a few degrees and runs out of true.
                float lean = (rig.Hash(400 + i) < 0.5f ? -1f : 1f) * bent * 5f; Quaternion turn = Quaternion.Euler(0f, w.Steer * Mathf.Rad2Deg, lean + (_axle != null && i >= 2 ? roll : 0f)); c.Hub?.Pose(up, turn); if (c.Wheel == null) continue;
                c.Wheel.Show(!gone); if (gone) { Squash[i] = 0f; continue; }
                float spin = (float)(w.Spin % (2.0 * System.Math.PI)); Quaternion wobble = bent > 0.15f ? Quaternion.Euler(0f, 0f, (bent - 0.15f) * 3.5f) : Quaternion.identity, q = turn * Quaternion.AngleAxis(spin * Mathf.Rad2Deg, Vector3.right) * wobble;
                if (c.WheelOnHub) c.Wheel.Turn(Quaternion.AngleAxis(spin * Mathf.Rad2Deg, Vector3.right) * wobble); else c.Wheel.Pose(up, q);
                Press(rig, c, ref w, ref s.Wheels[i], i, q); Look(c, w.SpinRate, distance);
            }
        }

        /// <summary>Where the ground cuts into the tyre, handed to its shader in the wheel's own turning axes.</summary>
        void Press(VehicleRig rig, Corner c, ref VehicleMotion.Wheel w, ref WheelState now, int i, Quaternion wheel)
        {
            Vector4 g; float reach = c.Radius;
            if (now.Contact)
            {
                Vector3 n = Conv.V(now.ContactNormal), hub = rig.Motion.ToWorld(Hubs[i]); if (n.sqrMagnitude < 0.5f) n = Vector3.up; reach = Mathf.Clamp(Vector3.Dot(hub - Conv.V(now.ContactPoint), n), c.Rim * 0.96f, c.Radius);
                Vector3 local = Quaternion.Inverse(rig.Motion.Rotation * wheel) * -n; local.x = 0f; local = local.sqrMagnitude > 0.01f ? local.normalized : Vector3.down; g = new Vector4(local.x, local.y, local.z, reach);
            }
            else { Vector3 local = Quaternion.Inverse(wheel) * Vector3.down; g = new Vector4(0f, local.y, local.z, c.Radius); }
            Squash[i] = c.Radius - reach; if ((g - c.Ground).sqrMagnitude < 1e-7f) return; c.Ground = g; Material m = c.Shown == 2 ? c.SoftTyre : c.Shown == 1 ? c.HalfTyre : c.Tyre; if (m != null) m.SetVector(GroundId, g);
        }

        /// <summary>Holes and tread blocks up to a walking pace, a smear above that, a clean disc at road speed.</summary>
        void Look(Corner c, float spinRate, float distance)
        {
            if (c.Soft == null) return; float spin = Mathf.Abs(spinRate); int want = c.Shown < 0 ? 0 : c.Shown; if (spin > SoftSpin * 1.06f || distance > 90f) want = 2; else if (spin < SoftSpin * 0.94f && spin > HalfSpin * 1.06f) want = 1; else if (spin < HalfSpin * 0.94f) want = 0;
            if (want == c.Shown) return; c.Shown = want; for (int i = 0; i < c.Sharp.Length; i++) c.Sharp[i].enabled = want == 0; c.Half.SetActive(want == 1); c.Soft.SetActive(want == 2); Material m = want == 2 ? c.SoftTyre : want == 1 ? c.HalfTyre : c.Tyre; m.SetVector(GroundId, c.Ground);
        }
    }
}
