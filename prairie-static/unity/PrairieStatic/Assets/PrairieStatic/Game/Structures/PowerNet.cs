using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Where a pole is now. A snapped pole is two pieces: the stub still in the ground and the rest, turned about the break.</summary>
    internal struct PolePose
    {
        public Vector3 Foot, Pivot; public Quaternion Upright, Turn;
        /// <summary>Height of the break above the ground; 0 for a pole in one piece, which turns about the ground line.</summary>
        public float Break;
        /// <summary>A point of the pole frame (x right of its heading, y up from the ground line, z along the heading).</summary>
        public Vector3 Point(Vector3 local) => local.y < Break ? Foot + Upright * local : Pivot + Turn * (Upright * new Vector3(local.x, local.y - Break, local.z));
        public Vector3 Local(Vector3 world) { Vector3 l = Quaternion.Inverse(Upright) * (Quaternion.Inverse(Turn) * (world - Pivot)); l.y += Break; return l; }
        public Matrix4x4 Top(float drop = 0f) => Matrix4x4.TRS(Pivot, Turn * Upright, Vector3.one) * Matrix4x4.Translate(new Vector3(0f, -Break - drop, 0f));
        public Matrix4x4 Bottom => Matrix4x4.TRS(Foot, Upright, Vector3.one);
    }

    /// <summary>
    /// The wiring as geometry: which spans meet at which pole and exactly where on it, measured in the pole's own frame while it stands, so that the
    /// conductor and the insulator that carries it can never disagree, however far the pole has gone over.
    /// </summary>
    internal sealed class PowerNet
    {
        public readonly SimContext Sim; public readonly PowerNodeDef[] Nodes; public readonly PowerSpanDef[] Spans;
        /// <summary>Spans that touch a node, as indices.</summary>
        public readonly List<int>[] SpansOf;
        readonly Dictionary<int, int> _node = new Dictionary<int, int>(), _span = new Dictionary<int, int>();
        readonly int[] _first; readonly Vector3[] _at; readonly float[] _length, _sag; readonly PolePose[] _pose; readonly float[] _seenAngle, _seenHeading; readonly PoleStatus[] _seen;
        /// <summary>Lean before and after the last tick, for drawing between the two.</summary>
        readonly float[] _angle0, _angle1; readonly float[] _floor, _hinge;

        public PowerNet(SimContext sim)
        {
            Sim = sim; Nodes = sim.District?.PowerNodes ?? new PowerNodeDef[0]; Spans = sim.District?.PowerSpans ?? new PowerSpanDef[0]; SpansOf = new List<int>[Nodes.Length];
            for (int i = 0; i < Nodes.Length; i++) { _node[Nodes[i].Id] = i; SpansOf[i] = new List<int>(3); } int wires = 0; _first = new int[Spans.Length + 1];
            for (int i = 0; i < Spans.Length; i++) { _span[Spans[i].Id] = i; _first[i] = wires; wires += WiresOf(i); int a = From(i), b = To(i); if (a >= 0) SpansOf[a].Add(i); if (b >= 0) SpansOf[b].Add(i); }
            _first[Spans.Length] = wires; _at = new Vector3[wires * 2]; _length = new float[wires]; _sag = new float[wires]; _pose = new PolePose[Nodes.Length]; _seenAngle = new float[Nodes.Length]; _seenHeading = new float[Nodes.Length]; _seen = new PoleStatus[Nodes.Length]; _angle0 = new float[Nodes.Length]; _angle1 = new float[Nodes.Length]; _floor = new float[Nodes.Length]; _hinge = new float[Nodes.Length];
            for (int i = 0; i < Nodes.Length; i++) { PowerNodeState s = State(i); _angle0[i] = _angle1[i] = _seenAngle[i] = s.LeanAngle; _seenHeading[i] = s.LeanHeading; _seen[i] = s.Status; if (s.Status >= PoleStatus.Snapped) _hinge[i] = Hinge(i, s); _pose[i] = Solve(i, s, s.LeanAngle); }
            for (int i = 0; i < Spans.Length; i++) Measure(i);
        }

        public int NodeIndex(int id) => _node.TryGetValue(id, out int i) ? i : -1;
        public int SpanIndex(int id) => _span.TryGetValue(id, out int i) ? i : -1;
        public int From(int span) => NodeIndex(Spans[span].From); public int To(int span) => NodeIndex(Spans[span].To);
        /// <summary>Conductors the simulation knows about.</summary>
        public int Live(int span) => Mathf.Max(1, Spans[span].Wires);
        /// <summary>Three-phase lines carry a neutral on the shaft; the simulation knows it as one wire more than the span's count.</summary>
        public bool HasNeutral(int span) => !Spans[span].Service && Spans[span].Wires == 3;
        public int WiresOf(int span) => Live(span) + (HasNeutral(span) ? 1 : 0);
        public int WireCount => _first[Spans.Length];
        public int First(int span) => _first[span];
        public static bool IsPole(PowerNodeDef n) => n.Kind == PowerNodeKind.WoodPole || n.Kind == PowerNodeKind.Switch || n.Kind == PowerNodeKind.SteelPole || n.Kind == PowerNodeKind.Source || n.Kind == PowerNodeKind.Substation;
        /// <summary>Wiring inside a building or up the side of one, which the building's own drawing covers.</summary>
        public bool Indoors(int span) { int a = From(span), b = To(span); return a >= 0 && b >= 0 && Nodes[a].Kind == PowerNodeKind.Consumer && Nodes[b].Kind == PowerNodeKind.Consumer; }

        public PowerNodeState State(int node) { var l = Sim.Power?.Nodes; return l != null && node < l.Count ? l[node] : default; }
        public PowerSpanState StateOfSpan(int span) { var l = Sim.Power?.Spans; return l != null && span < l.Count ? l[span] : new PowerSpanState { Intact = true, Energized = true }; }

        /// <summary>Attachment in the frame of the pole at that end (0 from, 1 to).</summary>
        public Vector3 Local(int span, int wire, int end) => _at[(_first[span] + wire) * 2 + end];
        public Vector3 World(int span, int wire, int end) { int n = end == 0 ? From(span) : To(span); return _pose[n].Point(Local(span, wire, end)); }
        /// <summary>Moves a wire's end to the insulator that was built for it, and keeps its sag.</summary>
        public void Hold(int span, int wire, int end, Vector3 local)
        {
            int k = _first[span] + wire, f = From(span), t = To(span); _at[k * 2 + end] = local; float c = Vector3.Distance(Standing(f, _at[k * 2]), Standing(t, _at[k * 2 + 1])); _length[k] = c + 8f * _sag[k] * _sag[k] / (3f * Mathf.Max(1f, c));
        }
        /// <summary>Length of the conductor between its insulators, m.</summary>
        public float Length(int span, int wire) => _length[_first[span] + wire];
        public float RestSag(int span, int wire) => _sag[_first[span] + wire];
        public PolePose Pose(int node) => _pose[node];

        void Measure(int i)
        {
            int f = From(i), t = To(i), live = Live(i), id = Spans[i].Id; if (f < 0 || t < 0) return;
            for (int w = 0; w < WiresOf(i); w++)
            {
                int k = _first[i] + w, wire = w < live ? w : PowerSystem.NeutralWire; Vector3 a = Fixed(f, i, w, Read(id, 0f, wire)), b = Fixed(t, i, w, Read(id, 1f, wire)); float sag = Spans[i].Sag;
                if (StateOfSpan(i).Intact && Quiet(f) && Quiet(t)) { Vector3 m = Read(id, 0.5f, wire) - (Read(id, 0f, wire) + Read(id, 1f, wire)) * 0.5f; if (m.sqrMagnitude > 1e-4f && m.magnitude < Spans[i].Sag * 2f + 1f) sag = m.magnitude; }
                _at[k * 2] = a; _at[k * 2 + 1] = b; float c = Vector3.Distance(Standing(f, a), Standing(t, b)); _sag[k] = sag; _length[k] = c + 8f * sag * sag / (3f * Mathf.Max(1f, c));
            }
        }
        Vector3 Read(int id, float t, int wire) { IPower p = Sim.Power; return p == null || p.Spans == null || p.Spans.Count == 0 ? Vector3.zero : Conv.V(p.WirePoint(id, t, wire)); }
        bool Quiet(int node) => State(node).LeanAngle < 0.01f && State(node).Status == PoleStatus.Standing;
        Vector3 Standing(int node, Vector3 local) => Conv.V(Nodes[node].Position) + Quaternion.Euler(0f, Nodes[node].Heading * Mathf.Rad2Deg, 0f) * local;

        /// <summary>Attachment on a pole from the world position the simulation gives, with the pole's present lean taken out; a sensible place when that is nonsense.</summary>
        Vector3 Fixed(int node, int span, int wire, Vector3 world)
        {
            PowerNodeDef n = Nodes[node]; if (n.Kind == PowerNodeKind.Consumer) return Vector3.zero; Vector3 l = _pose[node].Local(world); float h = n.Height;
            if (world != Vector3.zero && Mathf.Abs(l.x) < 3f && Mathf.Abs(l.z) < 3f && l.y > h * 0.35f && l.y < h + 1.2f) return l;
            if (Spans[span].Service) return new Vector3(0f, h + PowerSystem.ServiceHeight, 0f); int live = Live(span); if (live < 3) return new Vector3(0f, h + (wire == 0 ? PowerSystem.PinHeight : PowerSystem.TapNeutralHeight), 0f);
            return wire == 1 ? new Vector3(0f, h + PowerSystem.PinHeight, 0f) : wire >= live ? new Vector3(0f, h + PowerSystem.NeutralHeight, 0f) : new Vector3(wire == 0 ? -PowerSystem.ArmHalf : PowerSystem.ArmHalf, h + PowerSystem.ArmHeight, 0f);
        }
        /// <summary>Radius of a wood pole at a height: it loses about a quarter of its butt on the way up.</summary>
        public static float RadiusAt(PowerNodeDef n, float y) => Mathf.Max(0.05f, n.ButtDiameter * 0.5f * (1f - 0.36f * Mathf.Clamp01(y / Mathf.Max(1f, n.Height))));

        // ---- poses

        /// <summary>Call once per simulation tick that has passed: remembers the lean before and after, and marks the poles that are on the move.</summary>
        public void Tick(bool[] moving) { for (int i = 0; i < Nodes.Length; i++) { PowerNodeState s = State(i); moving[i] = s.LeanAngle != _angle1[i] || s.Status != _seen[i] || s.LeanHeading != _seenHeading[i]; _angle0[i] = _angle1[i]; _angle1[i] = s.LeanAngle; } }

        /// <summary>Brings the poses up to this frame. Returns true when any pole moved, and marks which.</summary>
        public bool Update(float alpha, bool[] moved)
        {
            bool any = false;
            for (int i = 0; i < Nodes.Length; i++)
            {
                moved[i] = false; PowerNodeState s = State(i); float a = Mathf.Lerp(_angle0[i], _angle1[i], alpha); if (a == _seenAngle[i] && s.LeanHeading == _seenHeading[i] && s.Status == _seen[i]) continue;
                if (s.Status != _seen[i] || Mathf.Abs(s.LeanHeading - _seenHeading[i]) > 0.02f) _floor[i] = 0f; if (s.Status >= PoleStatus.Snapped && _seen[i] < PoleStatus.Snapped) _hinge[i] = Hinge(i, s);
                _seenAngle[i] = a; _seenHeading[i] = s.LeanHeading; _seen[i] = s.Status; _pose[i] = Solve(i, s, a); moved[i] = any = true;
            }
            return any;
        }

        /// <summary>Height of the break of a pole that has given way; 0 when it was pulled out of the ground whole.</summary>
        public float BreakHeight(int node) => State(node).Status >= PoleStatus.Snapped ? _hinge[node] : PowerSystem.BreakHeight(Nodes[node]);
        /// <summary>
        /// The simulation decides where a pole breaks from its age, or from what ran into it, and keeps that to itself. The wires tell: a seat on the axis of the
        /// pole has moved sideways by its height above the break times the sine of the lean.
        /// </summary>
        float Hinge(int node, in PowerNodeState s)
        {
            PowerNodeDef n = Nodes[node]; float sin = Mathf.Sin(s.LeanAngle); if (sin > 0.02f) foreach (int i in SpansOf[node])
            {
                bool service = Spans[i].Service; Vector3 p = Read(Spans[i].Id, From(i) == node ? 0f : 1f, service || Live(i) < 3 ? 0 : 1); if (p == Vector3.zero) continue; float dx = p.x - n.Position.X, dz = p.z - n.Position.Z;
                float y = n.Height + (service ? PowerSystem.ServiceHeight : PowerSystem.PinHeight) - Mathf.Sqrt(dx * dx + dz * dz) / sin; return y < 0.025f ? 0f : Mathf.Min(y, n.Height * 0.6f);
            }
            return PowerSystem.BreakHeight(n);
        }

        PolePose Solve(int node, in PowerNodeState s, float angle)
        {
            PowerNodeDef n = Nodes[node]; Vector3 foot = Conv.V(n.Position); Quaternion up = Quaternion.Euler(0f, n.Heading * Mathf.Rad2Deg, 0f); var p = new PolePose { Foot = foot, Pivot = foot, Upright = up, Turn = Quaternion.identity };
            if (!IsPole(n) || angle < 1e-4f && s.Status < PoleStatus.Snapped) return p;
            if (s.Status >= PoleStatus.Snapped) { p.Break = _hinge[node]; p.Pivot = foot + new Vector3(0f, p.Break, 0f); }
            Vector3 fall = Conv.Heading(s.LeanHeading), axis = new Vector3(Mathf.Cos(s.LeanHeading), 0f, -Mathf.Sin(s.LeanHeading));
            if (s.Status >= PoleStatus.Snapped || angle > 1f)
            {
                if (_floor[node] == 0f) _floor[node] = Floor(p.Pivot, fall, n.Height - p.Break); float rest = _floor[node], flat0 = Mathf.Acos(Mathf.Clamp((0.5f * n.ButtDiameter - p.Break) / Mathf.Max(0.5f, n.Height - p.Break), -1f, 1f));
                // The simulation stops it on level ground; here the slope of the ditch or the road decides.
                angle = angle < 1f ? angle : Mathf.Lerp(1f, rest, Mathf.Clamp01((angle - 1f) / Mathf.Max(0.1f, flat0 - 1f)));
                // Going down across the line stands the crossarm on end. It does not stay there: the pole rolls until the arm lies flat.
                Vector3 arm = up * Vector3.right; float roll = Mathf.Atan2(Vector3.Dot(arm, fall), Vector3.Dot(arm, axis)); if (roll > Mathf.PI * 0.5f) roll -= Mathf.PI; else if (roll < -Mathf.PI * 0.5f) roll += Mathf.PI;
                float flat = Mathf.SmoothStep(0f, 1f, (angle - 0.9f) / 0.6f); up = Quaternion.AngleAxis(roll * flat * 0.93f * Mathf.Rad2Deg, Vector3.up) * up;
            }
            // A snapped pole keeps its stub square to the line, only the upper piece turns.
            p.Turn = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * (up * Quaternion.Inverse(p.Upright)); return p;
        }

        /// <summary>Angle from upright at which a pole of this length, turning about pivot, comes to rest on the ground.</summary>
        float Floor(Vector3 pivot, Vector3 fall, float length)
        {
            float lowest = Mathf.PI * 0.85f; ITerrain ground = Sim.Terrain; if (ground == null) return Mathf.PI * 0.5f;
            for (int k = 1; k <= 8; k++) { float d = length * k / 8f, y = 0f, a = 0f; for (int it = 0; it < 3; it++) { float along = Mathf.Sqrt(Mathf.Max(0.01f, d * d - y * y)); y = ground.Height(pivot.x + fall.x * along, pivot.z + fall.z * along) + 0.02f * k - pivot.y; y = Mathf.Clamp(y, -d * 0.95f, d * 0.95f); a = Mathf.PI * 0.5f - Mathf.Asin(y / d); } lowest = Mathf.Min(lowest, a); }
            return lowest;
        }
    }
}
