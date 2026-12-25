using System.Collections.Generic;
using System.Text;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    internal enum WireGrip : byte { Pin, Ridge, Strain, Spool, Clevis }
    /// <summary>One insulator: where it is bolted on, where it holds the wire, both in the pole's frame.</summary>
    internal struct WireHold { public WireGrip Kind; public Vector3 Root, Wire; public int Span, WireIndex, End; }
    internal struct PoleArm { public float Y, Z, Half; public float Yaw; }

    /// <summary>
    /// What is bolted to one pole, worked out from the spans that meet there: straight through on pins, or pulled tight against strain insulators at corners and
    /// ends. Seats are the simulation's (PowerSystem.ArmHalf and its neighbours); the wire ends on the insulator there, a hand's breadth to an arm's length from them.
    /// </summary>
    internal sealed class PoleKit
    {
        public const float PinHeight = 0.235f, StringLength = 0.40f, ArmHalfHeight = 0.057f, ArmHalfDepth = 0.045f;
        public PowerNodeDef Def; public readonly List<WireHold> Holds = new List<WireHold>(); public readonly List<PoleArm> Arms = new List<PoleArm>(); public readonly List<Vector3> Guys = new List<Vector3>();
        public bool Steel, Rack, Transformer, Bank, Recloser, Straight; public int Variant; public float TankSide; public string Key;
        public float Top => Def.Height;

        public static PoleKit Of(PowerNet net, int node)
        {
            PowerNodeDef n = net.Nodes[node]; var kit = new PoleKit { Def = n, Steel = n.Kind == PowerNodeKind.Source || n.Kind == PowerNodeKind.SteelPole || n.Kind == PowerNodeKind.Substation, Rack = n.Kind == PowerNodeKind.Substation, Transformer = n.Transformer, Recloser = n.Kind == PowerNodeKind.Switch, Variant = (int)(SimRandom.Value01((uint)n.Id, 90210u) * 3.999f) };
            kit.TankSide = SimRandom.Value01((uint)n.Id, 77u) < 0.5f ? -1f : 1f; var lines = new List<int>(); foreach (int s in net.SpansOf[node]) if (!net.Spans[s].Service) lines.Add(s);
            // The two spans that run most nearly straight through share pins; everything else is pulled off sideways.
            int s0 = -1, s1 = -1; float best = -0.94f; for (int i = 0; i < lines.Count; i++) for (int j = i + 1; j < lines.Count; j++) { float d = Vector3.Dot(kit.Away(net, node, lines[i]), kit.Away(net, node, lines[j])); if (d < best) { best = d; s0 = lines[i]; s1 = lines[j]; } }
            kit.Straight = s0 >= 0 && !kit.Steel && !kit.Recloser; int three = 0;
            foreach (int s in net.SpansOf[node]) { if (net.Spans[s].Service) kit.Service(net, node, s); else { kit.Primary(net, node, s, kit.Straight && (s == s0 || s == s1), kit.Straight && s != s0 && s != s1); if (net.Live(s) >= 3) three++; } }
            kit.Bank = n.Transformer && three > 0;
            if (!kit.Straight && !kit.Steel && lines.Count > 0) { Vector3 pull = Vector3.zero; foreach (int s in lines) pull += kit.Away(net, node, s); pull.y = 0f; if (pull.magnitude > 0.4f) kit.Guys.Add(-pull.normalized); }
            else if (lines.Count > 2) foreach (int s in lines) if (s != s0 && s != s1) kit.Guys.Add(-kit.Away(net, node, s));
            kit.MakeKey(); return kit;
        }
        /// <summary>Horizontal direction of a span leaving this pole, in the pole's frame.</summary>
        Vector3 Away(PowerNet net, int node, int span)
        {
            int other = net.From(span) == node ? net.To(span) : net.From(span); Vector3 d = Conv.V(net.Nodes[other].Position) - Conv.V(Def.Position); d.y = 0f; return Quaternion.Euler(0f, -Def.Heading * Mathf.Rad2Deg, 0f) * d.normalized;
        }
        float R(float y) => Steel ? Def.ButtDiameter * 0.5f * (1f - 0.45f * y / Def.Height) : PowerNet.RadiusAt(Def, y);

        void Primary(PowerNet net, int node, int span, bool through, bool tap)
        {
            int end = net.From(span) == node ? 0 : 1, live = net.Live(span), all = net.WiresOf(span); Vector3 away = Away(net, node, span); float r = R(Def.Height - 0.4f), z = r + ArmHalfDepth;
            float armY = float.NaN, half = 0f, face = Rack ? 0.10f : z + ArmHalfDepth;
            for (int w = 0; w < all; w++)
            {
                Vector3 p = net.Local(span, w, end); var h = new WireHold { Span = span, WireIndex = w, End = end }; bool aside = Mathf.Sqrt(p.x * p.x + p.z * p.z) > 0.35f;
                if (!aside && p.y < Def.Height - 0.35f)
                {
                    // Neutral on the face of the pole, on the side away from the transformer.
                    if (through) { float rr = R(p.y), sx = -TankSide; h.Kind = WireGrip.Spool; h.Root = new Vector3(sx * rr, p.y, 0f); h.Wire = new Vector3(sx * (rr + 0.075f), p.y, 0f); }
                    else { h.Kind = WireGrip.Strain; h.Root = new Vector3(0f, p.y, 0f) + away * (R(p.y) + 0.02f); h.Wire = h.Root + away * 0.16f; }
                }
                else if (!aside)
                {
                    // The middle phase stands on the ridge pin. A single-phase branch is tied to the same insulator and leaves over the outer wires.
                    if (through || tap) { h.Kind = WireGrip.Ridge; h.Root = new Vector3(0f, Def.Height - 0.04f, 0f); h.Wire = new Vector3(0f, Mathf.Max(p.y, Def.Height + 0.2f), 0f); }
                    else { h.Kind = WireGrip.Strain; float y = Def.Height - (Rack ? 0.02f : 0.15f); h.Root = new Vector3(0f, y, 0f) + away * (Rack ? face : R(y) + 0.02f); h.Wire = h.Root + away * StringLength; }
                }
                else
                {
                    half = Mathf.Max(half, Mathf.Abs(p.x)); if (float.IsNaN(armY)) armY = through ? p.y - PinHeight - ArmHalfHeight : Rack ? Def.Height - 0.02f : p.y - 0.17f;
                    if (through) { h.Kind = WireGrip.Pin; h.Root = new Vector3(p.x, armY + ArmHalfHeight, z); h.Wire = new Vector3(p.x, armY + ArmHalfHeight + PinHeight, z); }
                    else { h.Kind = WireGrip.Strain; h.Root = new Vector3(p.x, armY, 0f) + away * (face / Mathf.Max(0.5f, Mathf.Abs(away.z))); h.Wire = h.Root + away * StringLength; }
                }
                Holds.Add(h); net.Hold(span, w, end, h.Wire);
            }
            if (float.IsNaN(armY) || Rack) return; half += 0.10f; Arm(armY, z, half, 0f); if (!through) Arm(armY, -z, half, 0f);
        }
        void Arm(float y, float z, float half, float yaw)
        {
            for (int i = 0; i < Arms.Count; i++) if (Mathf.Abs(Arms[i].Y - y) < 0.12f && Mathf.Abs(Arms[i].Z - z) < 0.05f && Mathf.Abs(Mathf.DeltaAngle(Arms[i].Yaw * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg)) < 3f) { PoleArm a = Arms[i]; a.Half = Mathf.Max(a.Half, half); Arms[i] = a; return; }
            Arms.Add(new PoleArm { Y = y, Z = z, Half = half, Yaw = yaw });
        }
        void Service(PowerNet net, int node, int span)
        {
            int end = net.From(span) == node ? 0 : 1; Vector3 away = Away(net, node, span); float y = Mathf.Clamp(net.Local(span, 0, end).y, Def.Height * 0.55f, Def.Height - 1.2f); int already = 0; foreach (WireHold o in Holds) if (o.Kind == WireGrip.Clevis) already++;
            y -= 0.16f * already; var h = new WireHold { Span = span, WireIndex = 0, End = end, Kind = WireGrip.Clevis, Root = new Vector3(0f, y, 0f) + away * R(y) }; h.Wire = h.Root + away * 0.12f; Holds.Add(h); net.Hold(span, 0, end, h.Wire);
        }

        void MakeKey()
        {
            var b = new StringBuilder(); b.Append(Def.Height.ToString("0.0")).Append('/').Append(Def.ButtDiameter.ToString("0.00")).Append(Rack ? "r" : Steel ? "s" : "w").Append(Variant).Append(Transformer ? "T" : "").Append(Bank ? "B" : "").Append(Recloser ? "R" : ""); if (Transformer) b.Append(TankSide > 0f ? '+' : '-');
            foreach (WireHold h in Holds) b.Append('|').Append((int)h.Kind).Append(' ').Append(Mathf.RoundToInt(h.Wire.x * 50f)).Append(' ').Append(Mathf.RoundToInt(h.Wire.y * 50f)).Append(' ').Append(Mathf.RoundToInt(h.Wire.z * 50f)); foreach (Vector3 g in Guys) b.Append('g').Append(Mathf.RoundToInt(Mathf.Atan2(g.x, g.z) * 10f)); Key = b.ToString();
        }
    }
}
