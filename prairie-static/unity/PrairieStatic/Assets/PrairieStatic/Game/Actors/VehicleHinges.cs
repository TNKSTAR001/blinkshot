using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Doors, hood and tailgate. The simulation says how far each stands open; this adds what steel does on top of it: a door that runs into its check strap springs back a little, one that slams shivers, an
    /// open one flutters with the gusts that load it, and one that no longer latches chatters in its frame. Also the fittings that hang off a damaged truck: bumpers, mirrors, light bar, mast.
    /// </summary>
    internal sealed class VehicleHinges
    {
        struct Panel { public VehiclePart Part; public VehicleJoint Joint; public Vector3 Axis; public float Degrees, Area, Mass; public Spring1 Give; public float Last, Phase; }
        struct Loose { public VehiclePart Part; public VehicleJoint Joint; public Spring1 Sag; public Spring1 SwingX, SwingZ; }

        readonly Panel[] _panels; readonly Loose[] _loose; static readonly VehiclePart[] Hangers = { VehiclePart.BumperF, VehiclePart.BumperR, VehiclePart.MirrorL, VehiclePart.MirrorR, VehiclePart.HeadlampL, VehiclePart.HeadlampR, VehiclePart.TaillampL, VehiclePart.TaillampR, VehiclePart.LightBar, VehiclePart.ProbeRack, VehiclePart.FenderL, VehiclePart.FenderR };

        public VehicleHinges(VehicleRig rig)
        {
            int n = 0; _panels = new Panel[VehicleParts.Hinged.Length];
            foreach (VehiclePart p in VehicleParts.Hinged)
            {
                VehicleJoint j = rig.Parts[(int)p]; if (j == null) continue; VehicleParts.Hinge(p, out Vector3 axis, out float open); bool door = VehicleParts.IsDoor(p);
                _panels[n++] = new Panel { Part = p, Joint = j, Axis = axis, Degrees = open, Area = door ? 1.15f : p == VehiclePart.Hood ? 2.2f : 0.78f, Mass = door ? 36f : 25f, Phase = rig.Hash(10 + (int)p) * 40f };
            }
            System.Array.Resize(ref _panels, n); n = 0; _loose = new Loose[Hangers.Length]; foreach (VehiclePart p in Hangers) if (rig.Parts[(int)p] != null) _loose[n++] = new Loose { Part = p, Joint = rig.Parts[(int)p] }; System.Array.Resize(ref _loose, n);
        }

        /// <summary>Opening on screen, 0..1, for the parts that react to it.</summary>
        public float Open(VehiclePart p) { for (int i = 0; i < _panels.Length; i++) if (_panels[i].Part == p) return _panels[i].Last; return 0f; }

        public void Frame(VehicleRig rig, in FrameInfo f)
        {
            VehicleMotion m = rig.Motion; VehicleState s = rig.State; float dt = f.SimDt, wind = m.Wind.magnitude, q = 0.55f * wind * wind;
            for (int i = 0; i < _panels.Length; i++)
            {
                ref Panel p = ref _panels[i]; int k = (int)p.Part; bool gone = s.PartMissing[k]; p.Joint.Show(!gone); if (gone) { p.Last = 1f; continue; }
                float open = m.Open[k], d = s.PartDamage[k], angle;
                // The check strap, the seal and the sheet itself give: the panel follows its hinge like a weight on a stiff spring and overshoots when it is stopped.
                if (m.Jumped || dt <= 0f && p.Give.Value == 0f && p.Give.Velocity == 0f) { p.Give.Value = open; p.Give.Velocity = 0f; } else if (dt > 0f) { int steps = dt > 0.012f ? 2 : 1; for (int n = 0; n < steps; n++) p.Give.Step(open, 58f, 0.30f, dt / steps); }
                angle = open + Mathf.Clamp(p.Give.Value - open, -0.030f, 0.030f); if (open < 0.004f) angle = Mathf.Max(-0.0015f, (angle - open) * 0.12f); else angle = Mathf.Max(0f, angle);
                // A gust pushes an open panel about on its stop; one that is bent out of its latch taps against the frame.
                float loose = open > 0.02f ? Mathf.Min(1f, open * 3f) : Mathf.Clamp01((d - 0.35f) * 2f); if (loose > 0f) angle += loose * Mathf.Min(0.028f, q * p.Area / p.Mass * 0.00055f) * (Noise(f.Time, 7.3f, p.Phase) + 0.6f * Noise(f.Time, 17f, p.Phase + 9f));
                if (d > 0.35f && open < 0.02f) angle += (d - 0.35f) * (p.Part == VehiclePart.Hood ? 0.10f : p.Part == VehiclePart.Tailgate ? 0.09f : 0.045f);                    // sprung: it does not close any more
                p.Last = angle; float droop = d > 0.5f && VehicleParts.IsDoor(p.Part) ? (d - 0.5f) * 5f : 0f; p.Joint.Turn(Quaternion.AngleAxis(angle * p.Degrees, p.Axis) * (droop > 0f ? Quaternion.Euler(droop, 0f, 0f) : Quaternion.identity));
            }
            for (int i = 0; i < _loose.Length; i++) Hang(rig, ref _loose[i], in f, q);
        }

        /// <summary>Which end lets go first, how far it drops and how it swings there. The end is a property of the vehicle and the part, so a saved wreck looks the same when it is loaded.</summary>
        void Hang(VehicleRig rig, ref Loose l, in FrameInfo f, float q)
        {
            VehicleState s = rig.State; int k = (int)l.Part; bool gone = s.PartMissing[k]; l.Joint.Show(!gone); float d = s.PartDamage[k]; if (gone || d < 0.12f) { if (!gone && l.Sag.Value != 0f) { l = new Loose { Part = l.Part, Joint = l.Joint }; l.Joint.Pose(Vector3.zero, Quaternion.identity); } return; }
            float side = rig.Hash(60 + k) < 0.5f ? -1f : 1f, a = Mathf.Clamp01((d - 0.12f) / 0.88f), much = a * a; Vector3 felt = rig.Motion.FeltAt(l.Joint.RestPosition), offset = Vector3.zero, turn = Vector3.zero; float swing = Mathf.Clamp01((d - 0.45f) * 2.2f), dt = f.SimDt;
            if (rig.Motion.Jumped || l.Sag.Value == 0f) l.Sag.Value = much; else if (dt > 0f) l.Sag.Step(much, 9f, 0.32f, dt); much = l.Sag.Value;
            if (dt > 0f && swing > 0f) { l.SwingX.Step(Mathf.Clamp(felt.z * 0.9f, -14f, 14f) + Noise(f.Time, 2.1f, k * 3f) * Mathf.Min(6f, q * 0.012f), 8f, 0.10f, dt); l.SwingZ.Step(Mathf.Clamp(-felt.x * 0.9f, -14f, 14f), 8.6f, 0.10f, dt); }
            switch (l.Part)
            {
                case VehiclePart.BumperF: case VehiclePart.BumperR: offset = new Vector3(side * 0.02f, -0.10f * much, (l.Part == VehiclePart.BumperF ? -1f : 1f) * 0.05f * a); turn = new Vector3((l.Part == VehiclePart.BumperF ? 1f : -1f) * 9f * much + l.SwingX.Value * swing * 0.25f, side * 4f * a, side * 13f * much); break;
                case VehiclePart.MirrorL: case VehiclePart.MirrorR: { float o = l.Part == VehiclePart.MirrorL ? 1f : -1f; offset = new Vector3(o * 0.03f, -0.10f, -0.02f) * much; turn = new Vector3(18f * a + l.SwingX.Value * swing, o * 34f * a, o * 62f * much + l.SwingZ.Value * swing); break; }
                case VehiclePart.LightBar: case VehiclePart.ProbeRack: offset = new Vector3(0f, -0.015f * a, -0.04f * a); turn = new Vector3(-4f * much, side * 7f * much, side * 5f * much); break;
                case VehiclePart.FenderL: case VehiclePart.FenderR: turn = new Vector3(0f, (l.Part == VehiclePart.FenderL ? 1f : -1f) * 3.2f * much, 0f); break;
                default: { float o = l.Joint.RestPosition.x < 0f ? 1f : -1f; offset = new Vector3(0f, -0.03f * much, (l.Joint.RestPosition.z > 0f ? -1f : 1f) * 0.05f * a); turn = new Vector3((l.Joint.RestPosition.z > 0f ? 1f : -1f) * 16f * much + l.SwingX.Value * swing * 0.4f, o * 9f * much, side * 12f * much); break; }
            }
            l.Joint.Pose(offset, Quaternion.Euler(turn));
        }

        /// <summary>Pressure fluctuation of the wind at a frequency: slow gusts carry it, so two panels never flutter in step.</summary>
        static float Noise(double time, float hertz, float phase) => SimNoise.Time1(time * hertz + phase, 771u);
    }
}
