using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// Every bulb on a vehicle. A bulb is a filament that warms and cools, so indicators swell and fade instead of blinking; it dims with the battery, dies with its lamp, and is seen in two ways: its lens,
    /// reflector and glass glow, and the ones that matter light the world as spots. Intensities are candela divided by three thousand, the lux of the evening sky that the scene calls 1.
    /// </summary>
    internal sealed class VehicleLamps
    {
        enum Job : byte { Head, Turn, Marker, Brake, Tail, Reverse, Beacon, Fog, Dome }
        struct Bulb { public Job Job; public int Side; public VehiclePart Part; public Vector3 At, Facing; public Material Lens, Glass, Mirror; public Color Color; public float Heat, Sent, Peak; public Transform Node; }

        /// <summary>Halogen at 3200 K as seen by eyes used to the evening; amber and red behind their lenses.</summary>
        static readonly Color Halogen = new Color(1f, 0.735f, 0.445f), Amber = new Color(1f, 0.36f, 0.028f), Red = new Color(1f, 0.026f, 0.014f); static readonly int Emission = Shader.PropertyToID("_Emission");
        const float FlashRate = 1.4f;

        readonly List<Bulb> _bulbs = new List<Bulb>(); Bulb[] _b; readonly Vector3 _dome; float _domeTime; int _count; Vector3 _headL = new Vector3(-0.72f, 0.95f, 2.6f), _headR = new Vector3(0.72f, 0.95f, 2.6f);
        /// <summary>0..1 how brightly the lamps that belong to the driver's switches burn now, for the dashboard.</summary>
        public float Battery = 1f, Dash, DomeGlow; public bool FlashOn;

        public VehicleLamps(VehicleRig rig)
        {
            for (int i = 0; i < 2; i++)
            {
                string s = i == 0 ? "l" : "r"; VehiclePart head = VehiclePart.HeadlampL + i, tail = VehiclePart.TaillampL + i;
                Add(rig, Job.Head, i, head, "lens_head_" + s, Halogen, 30f, Vector3.forward); Add(rig, Job.Turn, i, head, "lens_turn_f" + s, Amber, 24f, Vector3.forward); Add(rig, Job.Marker, i, head, "lens_marker_f" + s, Amber, 2.2f, Vector3.forward); Add(rig, Job.Fog, i, VehiclePart.BumperF, "lens_fog_" + s, Halogen, 10f, Vector3.forward);
                Add(rig, Job.Brake, i, tail, "lens_brake_" + s, Red, 9f, Vector3.back); Add(rig, Job.Turn, i, tail, "lens_turn_r" + s, Amber, 20f, Vector3.back); Add(rig, Job.Reverse, i, tail, "lens_reverse_" + s, Halogen, 14f, Vector3.back); Add(rig, Job.Beacon, i, VehiclePart.LightBar, "lens_beacon_" + s, Amber, 46f, Vector3.up);
            }
            Add(rig, Job.Brake, 2, VehiclePart.Roof, "lens_brake_high", Red, 9f, Vector3.back); Add(rig, Job.Beacon, 2, VehiclePart.LightBar, "lens_beacon_c", new Color(1f, 0.62f, 0.25f), 12f, Vector3.up); Add(rig, Job.Dome, 0, VehiclePart.Roof, "lens_dome", new Color(1f, 0.80f, 0.55f), 3.0f, Vector3.down);
            _b = _bulbs.ToArray(); _count = _b.Length; for (int i = 0; i < _count; i++) { if (_b[i].Job == Job.Head) { if (_b[i].Side == 0) _headL = _b[i].At; else _headR = _b[i].At; } if (_b[i].Job == Job.Dome) _dome = _b[i].At; } if (_dome == Vector3.zero) _dome = new Vector3(0f, rig.State.Def.Height - 0.12f, 0f);
        }

        void Add(VehicleRig rig, Job job, int side, VehiclePart part, string name, Color color, float peak, Vector3 facing)
        {
            VehicleJoint j = rig.Joint(name); if (j == null) return; Transform holder = j.Node; var b = new Bulb { Job = job, Side = side, Part = part, Color = color, Peak = peak, Facing = facing, Node = holder, Sent = -1f }; Renderer r = holder.GetComponentInChildren<Renderer>(true); b.At = r != null ? rig.Node.InverseTransformPoint(r.bounds.center) : rig.Node.InverseTransformPoint(holder.position);
            string lens = color == Red ? "veh_lens_red" : color == Amber ? "veh_lens_amber" : "veh_lens_clear"; b.Lens = Own(rig, holder, lens); if (b.Lens == null) foreach (string other in new[] { "veh_lens_clear", "veh_lens_amber", "veh_lens_red", "veh_glass" }) if ((b.Lens = Own(rig, holder, other)) != null) break;
            // The bowl behind the lens belongs to the housing, not to the lens node.
            Transform shell = job == Job.Head ? holder.parent : holder; if (shell != null && shell != rig.Node && shell != rig.Model.Root.transform) { b.Glass = Own(rig, shell, "veh_bulb"); b.Mirror = Own(rig, shell, "veh_reflector"); } _bulbs.Add(b);
        }
        static Material Own(VehicleRig rig, Transform node, string name) { if (!rig.Materials.Uses(node, name)) return null; Material m = rig.Materials.Another(name); rig.Materials.Give(node, name, m); return m; }

        /// <summary>Direct access for the damage check and for tests: how brightly the bulbs of one side's headlamp burn.</summary>
        public float Head(int side) { for (int i = 0; i < _count; i++) if (_b[i].Job == Job.Head && _b[i].Side == side) return _b[i].Heat; return 0f; }

        public void Frame(VehicleRig rig, GameContext g, in FrameInfo f, float distance, bool mine)
        {
            VehicleState s = rig.State; float dt = f.SimDt; bool jumped = rig.Motion.Jumped; bool dead = s.PartDamage[(int)VehiclePart.Electrics] > 0.92f || s.PartMissing[(int)VehiclePart.Electrics] || s.BatteryVoltage < 7.5f;
            float volts = dead ? 0f : Mathf.Clamp(s.BatteryVoltage / 13.6f, 0f, 1.08f); Battery = Mathf.Pow(volts, 3.2f); bool key = s.Controls.Ignition || s.EngineRunning, on = s.Controls.Headlights && key; Dash = Mathf.MoveTowards(Dash, on && !dead ? Battery : 0f, dt * 6f + (jumped ? 9f : 0f));
            double beat = f.Time * FlashRate; float phase = (float)(beat - System.Math.Floor(beat)); FlashOn = phase < 0.5f && s.Controls.Signal != TurnSignal.Off && !dead;
            bool open = false; for (int i = (int)VehiclePart.DoorFL; i <= (int)VehiclePart.DoorRR; i++) open |= s.DoorOpen[i] > 0.05f || s.PartMissing[i]; _domeTime = open ? 1.6f : Mathf.Max(0f, _domeTime - dt); float dome = dead ? 0f : Mathf.Clamp01(_domeTime / 1.2f) * Battery;
            Vector3 eye = rig.Node.InverseTransformPoint(g.View.Position); bool look = distance < 900f;
            for (int i = 0; i < _count; i++)
            {
                ref Bulb b = ref _b[i]; float want = 0f, limit = 1f; int k = (int)b.Part; bool broken = s.PartMissing[k] || s.PartDamage[k] > 0.45f + 0.3f * rig.Hash(700 + i);
                switch (b.Job)
                {
                    case Job.Head: want = on ? s.Controls.HighBeams ? 1.35f : 1f : 0f; break;
                    case Job.Marker: want = on ? 1f : 0f; break;
                    case Job.Brake: want = s.Controls.Brake > 0.02f && key ? 1f : on && b.Side < 2 ? 0.10f : 0f; break;                                     // the high lamp has no tail light
                    case Job.Turn: { bool mineSide = s.Controls.Signal == TurnSignal.Hazard || (s.Controls.Signal == TurnSignal.Left ? b.Side == 0 : s.Controls.Signal == TurnSignal.Right && b.Side == 1); want = mineSide && phase < 0.5f ? 1f : on && b.Facing.z > 0f ? 0.05f : 0f; break; }
                    case Job.Reverse: want = s.Gear < 0 && s.Gear > -3 && key ? 1f : 0f; break;
                    case Job.Beacon: { if (!s.Controls.LightBar) break; float p = (float)(f.Time * 1.55 - System.Math.Floor(f.Time * 1.55)); p = b.Side == 1 ? Mathf.Repeat(p + 0.5f, 1f) : p; want = b.Side == 2 ? 0f : p < 0.10f || p > 0.16f && p < 0.26f ? 1f : 0f; limit = 0f; break; }   // a flash tube, not a filament
                    case Job.Dome: want = dome; break;
                }
                if (broken || dead) want = 0f; if (jumped || limit == 0f) b.Heat = want; else if (dt > 0f) b.Heat += (want - b.Heat) * (1f - Mathf.Exp(-dt / (want > b.Heat ? 0.055f : 0.085f)));
                if (!look) continue; Glow(ref b, eye);
            }
            DomeGlow = 0f; for (int i = 0; i < _count; i++) if (_b[i].Job == Job.Dome) DomeGlow = _b[i].Heat; if (_count == 0 || !look) return; Shine(rig, g, distance, mine);
        }

        /// <summary>The lens as it looks from where the camera is: a headlamp is a mirror that shows its filament only near its axis, so it flares as it swings past and is dull from the side.</summary>
        void Glow(ref Bulb b, Vector3 eye)
        {
            float power = b.Heat * b.Heat * Battery, e = power * b.Peak; Vector3 to = eye - b.At; float c = Mathf.Max(0f, Vector3.Dot(to.normalized, b.Facing)); if (b.Job == Job.Head || b.Job == Job.Fog || b.Job == Job.Reverse) e = power * (b.Peak * (0.05f + 0.35f * c * c) + b.Peak * 9f * Mathf.Pow(c, 140f)); else if (b.Job != Job.Beacon && b.Job != Job.Dome) e *= 0.35f + 0.65f * c;
            if (Mathf.Abs(e - b.Sent) < 0.004f * (1f + b.Sent)) return; b.Sent = e; bool bowl = b.Mirror != null || b.Glass != null; Color t = b.Color; float warm = Mathf.Clamp01(b.Heat); t.g *= Mathf.Lerp(0.55f, 1f, warm); t.b *= Mathf.Lerp(0.3f, 1f, warm);                                      // a cooling filament goes red
            if (b.Lens != null) b.Lens.SetColor(Emission, t * (bowl ? e * 0.10f : e)); if (b.Mirror != null) b.Mirror.SetColor(Emission, t * (e * 0.55f)); if (b.Glass != null) b.Glass.SetColor(Emission, t * (power * 160f));
        }

        void Shine(VehicleRig rig, GameContext g, float distance, bool mine)
        {
            Transform n = rig.Node; float l = Head(0), r = Head(1); l = l * l * Battery; r = r * r * Battery; float all = l + r, much = mine ? 4f : 1f; bool few = g.Quality.LocalLights <= 6 || !mine && distance > 25f; bool high = rig.State.Controls.HighBeams;
            if (all > 0.002f)
            {
                Vector3 fwd = n.forward, up = n.up, right = n.right;
                if (few) { Vector3 at = n.TransformPoint((_headL * l + _headR * r) / all); Beam(g, at, fwd, up, right, 0f, all, high, much, true); }
                else { if (l > 0.002f) Beam(g, n.TransformPoint(_headL), fwd, up, right, -1.2f, l, high, much, false); if (r > 0.002f) Beam(g, n.TransformPoint(_headR), fwd, up, right, 1.4f, r, high, much, false); }
                // What spills to the sides and just in front, from both lamps together.
                if (mine || distance < 60f) { Vector3 at = n.TransformPoint((_headL * l + _headR * r) / all + new Vector3(0f, 0f, 0.1f)); LocalLight w = LocalLight.Spot(at, fwd - up * 0.36f, Halogen * (0.42f * all), 34f, 8f, 52f); w.Importance = much * 0.7f; g.Lights.Submit(in w); }
            }
            float brake = 0f, turnL = 0f, turnR = 0f, back = 0f, beacon = 0f; Vector3 rear = Vector3.zero, bar = Vector3.zero, tl = Vector3.zero, tr = Vector3.zero; int nr = 0, nb = 0;
            for (int i = 0; i < _count; i++)
            {
                ref Bulb b = ref _b[i]; float p = b.Heat * b.Heat * Battery;
                switch (b.Job) { case Job.Brake: if (b.Side < 2) { brake += p; rear += b.At; nr++; } break; case Job.Reverse: back += p; break; case Job.Beacon: if (p > beacon) { beacon = p; bar = b.At; } nb++; break; case Job.Turn: if (b.Facing.z < 0f) { if (b.Side == 0) { turnL = p; tl = b.At; } else { turnR = p; tr = b.At; } } break; }
            }
            if (nr > 0) rear /= nr; if (distance < 70f)
            {
                if (brake > 0.05f) { LocalLight w = LocalLight.Spot(n.TransformPoint(rear + new Vector3(0f, 0f, -0.05f)), -n.forward - n.up * 0.25f, Red * (0.055f * brake), 9f, 20f, 82f); w.Importance = much * 0.8f; g.Lights.Submit(in w); }
                if (back > 0.01f) { LocalLight w = LocalLight.Spot(n.TransformPoint(rear + new Vector3(0f, -0.1f, -0.05f)), -n.forward - n.up * 0.3f, Halogen * (0.13f * back), 14f, 15f, 70f); w.Importance = much; g.Lights.Submit(in w); }
                if (turnL > 0.02f) { LocalLight w = LocalLight.Point(n.TransformPoint(tl + new Vector3(-0.12f, 0f, -0.12f)), Amber * (0.05f * turnL), 6f); g.Lights.Submit(in w); } if (turnR > 0.02f) { LocalLight w = LocalLight.Point(n.TransformPoint(tr + new Vector3(0.12f, 0f, -0.12f)), Amber * (0.05f * turnR), 6f); g.Lights.Submit(in w); }
            }
            if (beacon > 0.02f && nb > 0) { LocalLight w = LocalLight.Point(n.TransformPoint(bar + new Vector3(0f, 0.25f, 0f)), Amber * (0.42f * beacon), 26f); w.Importance = much * 0.5f; g.Lights.Submit(in w); }
            if (DomeGlow > 0.02f && distance < 30f) { LocalLight w = LocalLight.Point(n.TransformPoint(_dome + new Vector3(0f, -0.06f, 0f)), new Color(1f, 0.80f, 0.55f) * (0.016f * DomeGlow), 2.6f); w.Importance = much * 3f; g.Lights.Submit(in w); }
        }

        /// <summary>
        /// One headlamp. The light loop knows only round cones, so the flat top of a low beam comes from cones that lean down until their upper rim lies just over the horizon: a broad one for the road ahead of the
        /// bumper and a tight one that reaches out along the right-hand verge. High beams add a pencil straight ahead.
        /// </summary>
        static void Beam(GameContext g, Vector3 at, Vector3 fwd, Vector3 up, Vector3 right, float toe, float power, bool high, float importance, bool one)
        {
            Aim(g, at, fwd, up, right, toe * 0.4f, -8.4f, 2.0f, 9.2f, 4.6f * power, 95f, importance); if (!one) Aim(g, at, fwd, up, right, toe + 1.6f, -3.4f, 0.8f, 3.9f, 6.2f * power, 150f, importance * 1.2f); if (high) Aim(g, at, fwd, up, right, 0f, -0.6f, 1.0f, 8.5f, 11f * power, 260f, importance * 1.5f);
        }
        static void Aim(GameContext g, Vector3 at, Vector3 fwd, Vector3 up, Vector3 right, float yaw, float pitch, float inner, float outer, float power, float range, float importance)
        {
            Vector3 d = fwd + right * Mathf.Tan(yaw * Mathf.Deg2Rad) + up * Mathf.Tan(pitch * Mathf.Deg2Rad); LocalLight l = LocalLight.Spot(at, d, Halogen * power, range, inner, outer); l.Importance = importance; g.Lights.Submit(in l);
        }
    }
}
