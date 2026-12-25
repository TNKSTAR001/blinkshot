using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Poles and wires as bodies. A pole is a cantilever bent by the wind on itself, on what is bolted to it and on the wires, and pulled by any
    /// difference in wire tension. A wire is a swinging parabola that goes taut when its ends move apart. A pole that gives way falls as a
    /// pendulum held by whatever wires are left, so a lone broken pole hangs in the line and a row of them goes to the ground. This class tells
    /// the grid when metal touches what it should not and knows nothing else about electricity.
    /// </summary>
    internal sealed class PowerLines
    {
        const int Slot = 6;                      // ticks between load updates of one pole or wire in wind, 10 Hz
        const float Calm = 12f;                  // m/s at the pole top; slower air is looked at once a second
        const float Gust = 1f;                   // share of the unresolved gust spread that lasts long enough to bend a pole
        const float Dynamic = 1.15f;             // overshoot of a pole that rocks at about 1 Hz under gusts
        const float Rupture = 36e6f;             // Pa. New southern pine fails at 55 MPa in tests; knots and decades at the ground line cost it a third
        const float TieSlip = 1600f;             // N per wire that a pin-insulator tie holds before the wire slides through it
        const float GuyHold = 34e3f;             // N, horizontal hold of a 10 mm guy strand at 45 degrees
        const float SlapGap = 0.15f;             // m, 12 kV jumps this far through air full of dust and rain

        /// <summary>
        /// Where wires sit, measured from the pole top, m: outer phases on the crossarm, the middle phase on a pin above the top, the neutral on
        /// the shaft. Single-phase taps carry their one phase on the pin. Views build crossarms to the same numbers.
        /// </summary>
        public const float ArmHalf = 1.12f, ArmHeight = -0.25f, PinHeight = 0.30f, NeutralHeight = -1.6f, TapNeutralHeight = -1.3f, ServiceHeight = -1.9f;
        /// <summary>Nearest distance between conductors of a three-phase line and between phase and neutral of a tap, m.</summary>
        public const float PhaseGap = 1.25f, TapGap = 1.6f;

        struct Pole
        {
            // from the definition and its id
            public bool Fixed; public float Height, Butt, Capacity, Soil, Break, Mass, TopMass, Hardware; public Vec2 Arm, Rest; public bool Guyed;
            // live
            public Vec3 Wind; public float Density, Load, Rate, Push, Strength, Shown; public int Stub, FailEvent, Still; public bool Falling;
        }
        struct Line
        {
            // from the definition and its id
            public int A, B, Wires, Strands; public bool Service; public Conductor Wire; public float Run, Natural, Stiff, Hold, Uneven, BreakEnergy; public Vec2 Side;
            // live
            public float Sag, Sway, SwayRate, BreakAt, Jolt, JoltHeading; public int JoltWire, FaultEvent, FouledBy; public double JoltTime, FellAt; public bool Grounded, Awake;
        }

        readonly SimContext _ctx; readonly WindAttribution _blame; readonly PowerNodeState[] _nodes; readonly PowerSpanState[] _spans;
        public readonly PowerNodeDef[] NodeDefs; public readonly PowerSpanDef[] SpanDefs; readonly Pole[] _p; readonly Line[] _l; readonly int[] _first, _link;
        readonly Dictionary<int, int> _nodeIndex, _spanIndex; readonly RoadHazards _roads = new RoadHazards(ClosureReason.DownedLine);
        PowerGrid _grid;

        public PowerLines(SimContext ctx, WindAttribution blame, PowerNodeState[] nodes, PowerSpanState[] spans)
        {
            _ctx = ctx; _blame = blame; _nodes = nodes; _spans = spans; NodeDefs = ctx.District?.PowerNodes ?? Array.Empty<PowerNodeDef>(); SpanDefs = ctx.District?.PowerSpans ?? Array.Empty<PowerSpanDef>();
            _p = new Pole[NodeDefs.Length]; _l = new Line[SpanDefs.Length]; _nodeIndex = new Dictionary<int, int>(_p.Length); _spanIndex = new Dictionary<int, int>(_l.Length);
            for (int i = 0; i < _p.Length; i++) { if (!_nodeIndex.ContainsKey(NodeDefs[i].Id)) _nodeIndex.Add(NodeDefs[i].Id, i); _p[i] = BuildPole(NodeDefs[i]); }
            var count = new int[_p.Length + 1];
            for (int s = 0; s < _l.Length; s++)
            {
                PowerSpanDef d = SpanDefs[s]; if (!_spanIndex.ContainsKey(d.Id)) _spanIndex.Add(d.Id, s); if (!_nodeIndex.TryGetValue(d.From, out int a) || !_nodeIndex.TryGetValue(d.To, out int b)) a = b = -1; // a span to nowhere stays inert
                _l[s] = new Line { A = a, B = b, Wires = Math.Max(1, d.Wires), Service = d.Service, Wire = Conductor.For(d) }; if (a < 0 || a == b) { _l[s].A = -1; continue; } count[a]++; count[b]++;
            }
            _first = new int[_p.Length + 1]; for (int i = 0; i < _p.Length; i++) _first[i + 1] = _first[i] + count[i]; _link = new int[_first[_p.Length]]; var at = new int[_p.Length];
            for (int s = 0; s < _l.Length; s++) { Line l = _l[s]; if (l.A < 0) continue; _link[_first[l.A] + at[l.A]++] = s; _link[_first[l.B] + at[l.B]++] = s; }
            for (int s = 0; s < _l.Length; s++) if (_l[s].A >= 0) BuildLine(s);
            for (int i = 0; i < _p.Length; i++)
            {
                Vec2 rest = default; for (int k = _first[i]; k < _first[i + 1]; k++) rest += Toward(_link[k], i) * (_spans[_link[k]].Tension * _l[_link[k]].Strands);
                _p[i].Rest = rest; _p[i].Guyed = rest.Length > 900f; // corners and dead ends: linemen guy anything the wires would pull over in still air
            }
            for (int i = 0; i < _p.Length; i++) Register(i);
        }
        public void Connect(PowerGrid grid) => _grid = grid;

        static Pole BuildPole(PowerNodeDef d)
        {
            float height = MathF.Max(0.5f, d.Height), butt = d.ButtDiameter > 0.05f ? d.ButtDiameter : 0.28f; bool wood = d.Kind == PowerNodeKind.WoodPole || d.Kind == PowerNodeKind.Switch; uint id = (uint)d.Id;
            float modulus = MathX.Pi / 32f * MathX.Cube(butt), hardware = 0.55f + (d.Transformer ? 0.7f : 0f) + (d.Kind == PowerNodeKind.Switch ? 0.6f : 0f); // m2 of crossarm, insulators and cans
            return new Pole
            {
                Fixed = d.Kind == PowerNodeKind.Consumer || d.Kind == PowerNodeKind.Substation || d.Kind == PowerNodeKind.Source, Height = height, Butt = butt,
                Capacity = Rupture * modulus * (wood ? 1f : 3f) * TreeTraits.Vary(id, 0x9013u, 0.13f), Soil = 0.68f * Rupture * modulus * (wood ? 1f : 2.2f) * TreeTraits.Vary(id, 0x9014u, 0.16f), Strength = Strong(d),
                Break = BreakHeight(d), Mass = 0.7f * MathX.Pi / 4f * butt * butt * height * (wood ? 620f : 900f), TopMass = 45f + (d.Transformer ? 260f : 0f) + (d.Kind == PowerNodeKind.Switch ? 180f : 0f), Hardware = hardware,
                Arm = new Vec2(MathF.Cos(d.Heading), -MathF.Sin(d.Heading)), Density = SimConstants.RhoSurface
            };
        }
        static float Strong(PowerNodeDef d) => MathX.Clamp(d.Condition > 0f ? d.Condition : 1f, 0.2f, 1.2f);
        /// <summary>Height at which this pole breaks, m. Most go at the ground line, where they rot; the rest at a knot or bolt hole higher up.</summary>
        public static float BreakHeight(PowerNodeDef d)
        {
            float r = SimRandom.Value01((uint)d.Id, 0x901Eu), where = SimRandom.Value01((uint)d.Id, 0x901Fu); return r < 0.68f ? 0.05f + 0.3f * where : MathF.Max(0f, d.Height) * (0.14f + 0.3f * where);
        }

        void BuildLine(int s)
        {
            ref Line l = ref _l[s]; PowerSpanDef d = SpanDefs[s]; Vec2 a = NodeDefs[l.A].Position.XZ, b = NodeDefs[l.B].Position.XZ; Vec2 dir = (b - a).Normalized; if (dir.SqrLength < 0.5f) dir = new Vec2(0f, 1f);
            l.Side = new Vec2(dir.Y, -dir.X); l.Strands = l.Service || l.Wires != 3 ? l.Wires : 4; // three phases travel with a neutral
            Ends(s, Middle(l), out Vec3 from, out Vec3 to); l.Run = MathF.Max(0.5f, Vec2.Distance(from.XZ, to.XZ)); float rise = to.Y - from.Y, length = MathF.Sqrt(l.Run * l.Run + rise * rise);
            l.Stiff = l.Wire.Softened(length); float sag = MathF.Max(d.Sag > 0f ? d.Sag : 0.018f * length + 0.1f, 0.004f * length); l.Natural = l.Wire.Natural(l.Run, rise, sag, l.Stiff);
            l.Hold = TreeTraits.Vary((uint)d.Id, 0x5BA1u, 0.06f); l.Uneven = 1.03f + 0.07f * SimRandom.Value01((uint)d.Id, 0x5BA2u); // no two phases are pulled up to quite the same sag
            // Elastic energy the whole wire holds at breaking load; a blow is over before more of it can take part.
            l.BreakEnergy = MathX.Clamp(l.Wire.Strength * l.Wire.Strength * length / (2f * l.Stiff), 300f, 6000f) * TreeTraits.Vary((uint)d.Id, 0x5BA3u, 0.25f);
            _spans[s].Intact = true; Retension(s, 0f);
        }

        public bool TryNode(int id, out int index) => _nodeIndex.TryGetValue(id, out index);
        public bool TrySpan(int id, out int index) => _spanIndex.TryGetValue(id, out index) && _l[index].A >= 0;
        public void EndsOf(int s, out int a, out int b) { a = _l[s].A; b = _l[s].B; }
        public int Links(int node) => _first[node + 1] - _first[node];
        public int Link(int node, int k) => _link[_first[node] + k];
        public bool IsService(int s) => _l[s].Service;
        public float Length(int s) => _l[s].Run;

        // geometry

        static int Middle(in Line l) => l.Service || l.Wires < 3 ? 0 : 1;
        static void Seat(in Line l, int wire, out float side, out float up)
        {
            side = 0f; if (l.Service) { up = ServiceHeight; return; }
            if (l.Wires < 3) { up = wire <= 0 ? PinHeight : TapNeutralHeight; return; }
            switch (wire) { case 0: side = -ArmHalf; up = ArmHeight; return; case 1: up = PinHeight; return; case 2: side = ArmHalf; up = ArmHeight; return; default: up = NeutralHeight; return; }
        }
        Vec3 PolePoint(int n, float height, Vec2 lateral)
        {
            Vec3 foot = NodeDefs[n].Position; PowerNodeState s = _nodes[n]; if (s.LeanAngle == 0f) return new Vec3(foot.X + lateral.X, foot.Y + height, foot.Z + lateral.Y);
            float hinge = s.Status >= PoleStatus.Snapped ? _p[n].Break : 0f; return foot + new Vec3(0f, hinge, 0f) + Shapes.Tip(s.LeanAngle, s.LeanHeading).Rotate(new Vec3(lateral.X, height - hinge, lateral.Y));
        }
        Vec3 Attach(int s, int n, int wire)
        {
            if (NodeDefs[n].Kind == PowerNodeKind.Consumer) return NodeDefs[n].Position;
            Seat(_l[s], wire, out float side, out float up); if (side == 0f) return PolePoint(n, _p[n].Height + up, default);
            Vec2 arm = _p[n].Arm; float along = Vec2.Dot(arm, _l[s].Side); if (MathF.Abs(along) < 0.5f) arm = _l[s].Side; else if (along < 0f) arm = -arm; return PolePoint(n, _p[n].Height + up, arm * side);
        }
        void Ends(int s, int wire, out Vec3 a, out Vec3 b) { a = Attach(s, _l[s].A, wire); b = Attach(s, _l[s].B, wire); }
        /// <summary>Unit plan vector from one end of a span toward the other, from where the ends are now.</summary>
        Vec2 Toward(int s, int n) { Ends(s, Middle(_l[s]), out Vec3 a, out Vec3 b); Vec2 d = b.XZ - a.XZ; if (n == _l[s].B) d = -d; return d.Normalized; }
        float GroundAt(in Vec3 p) => _ctx.Terrain != null ? _ctx.Terrain.Height(p.X, p.Z) : 0f;

        /// <summary>Position on a wire. Wires 0 to Wires - 1 are the conductors; 3 is the neutral of a three-phase line.</summary>
        public Vec3 WirePoint(int s, float t, int wire)
        {
            ref Line l = ref _l[s]; if (l.A < 0) return Vec3.Zero; t = MathX.Saturate(t); Ends(s, wire, out Vec3 a, out Vec3 b); Vec3 hanging = Hanging(s, t, wire, a, b); if (_spans[s].Intact) return hanging;
            float fallen = MathX.Saturate((float)(_ctx.Time - l.FellAt) / 1.5f); if (fallen <= 0f) return hanging; // a cut end needs about 1.5 s to reach the ground from 10 m
            Vec3 down = t <= l.BreakAt ? Dangling(s, a, b, t, l.BreakAt, wire) : Dangling(s, b, a, 1f - t, 1f - l.BreakAt, wire); return new Vec3(MathX.Lerp(hanging.X, down.X, MathX.SmoothStep(0f, 1f, fallen)), MathX.Lerp(hanging.Y, down.Y, fallen * fallen), MathX.Lerp(hanging.Z, down.Z, MathX.SmoothStep(0f, 1f, fallen)));
        }
        Vec3 Hanging(int s, float t, int wire, in Vec3 a, in Vec3 b)
        {
            ref Line l = ref _l[s]; float bow = 4f * t * (1f - t), angle = wire == 1 ? l.Sway : _spans[s].Swing, sag = l.Sag * (wire == 1 ? l.Uneven : 1f) * bow, out_ = sag * MathF.Sin(angle); Vec3 p = Vec3.Lerp(a, b, t);
            p.X += l.Side.X * out_; p.Z += l.Side.Y * out_; p.Y -= sag * MathF.Cos(angle);
            if (l.Jolt > 0f && (l.JoltWire < 0 || l.JoltWire == wire))
            {
                float since = (float)(_ctx.Time - l.JoltTime), move = l.Jolt * MathF.Exp(-since / 1.6f) * MathF.Sin(Pitch(l) * since) * MathF.Sin(MathX.Pi * t); Vec2 way = MathX.FromBearing(l.JoltHeading); p.X += way.X * move; p.Z += way.Y * move;
            }
            if (p.Y < MathF.Max(NodeDefs[l.A].Position.Y, NodeDefs[l.B].Position.Y) + 4.5f) p.Y = MathF.Max(p.Y, GroundAt(p) + 0.02f); // only wires that hang low can touch the ground
            return p;
        }
        /// <summary>A cut wire: down from its insulator, curving onto the ground, then lying along the old line in loose bends.</summary>
        Vec3 Dangling(int s, in Vec3 from, in Vec3 far, float share, float cut, int wire)
        {
            ref Line l = ref _l[s]; Vec3 way = (far - from).Flat.Normalized; float at = share * l.Natural, height = MathF.Max(0.3f, from.Y - GroundAt(from)), reach = 0.25f * height, hang = 1.06f * height;
            if (cut * l.Natural < hang) { float tilt = _spans[s].Swing * 0.6f; return from + new Vec3(l.Side.X * MathF.Sin(tilt), -MathF.Cos(tilt), l.Side.Y * MathF.Sin(tilt)) * at; }
            if (at <= hang) { float k = at / hang; return from + way * (reach * k * k) + new Vec3(0f, -height * k * (2f - k), 0f); }
            float run = at - hang, bend = 0.4f * MathF.Sin(run * 0.55f + wire * 2.1f + s) * MathX.Saturate(run / 4f); Vec3 p = from + way * (reach + run); p.X += way.Z * bend; p.Z -= way.X * bend; p.Y = GroundAt(p) + 0.02f; return p;
        }
        /// <summary>First swing mode of a hanging span, rad/s: the same as a simple pendulum 0.81 of the sag long.</summary>
        float Pitch(in Line l) => MathF.Sqrt(1.234f * SimConstants.Gravity / MathF.Max(0.1f, l.Sag));

        // each tick

        public void Tick(int tick, float dt)
        {
            for (int i = 0; i < _p.Length; i++) { bool windy = _p[i].Wind.SqrLength > Calm * Calm || _p[i].Falling; if ((tick + i) % (windy ? Slot : 60) == 0) Sample(i); }
            for (int s = 0; s < _l.Length; s++) if (_l[s].A >= 0) Swing(s, tick, dt);
            for (int i = 0; i < _p.Length; i++)
            {
                if (_nodes[i].Status == PoleStatus.Snapped && !_p[i].Falling && (tick + i) % Slot == 0 && _p[i].Wind.SqrLength > 400f) { _p[i].Falling = true; _p[i].Still = 0; } // a hanging pole swings on in strong wind
                if (_p[i].Falling) Fall(i, dt, (tick + i) % Slot == 0); else if (!_p[i].Fixed && (tick + i) % Slot == 0 && _nodes[i].Status < PoleStatus.Snapped && (_p[i].Wind.SqrLength > 36f || _p[i].Load > 0.01f)) Bend(i, dt * Slot);
            }
        }

        void Sample(int n)
        {
            if (_ctx.Weather == null) return; PowerNodeDef d = NodeDefs[n]; bool eave = d.Kind == PowerNodeKind.Consumer; float up = eave ? MathF.Max(1f, d.Position.Y - GroundAt(d.Position)) : _p[n].Height; Vec3 at = eave ? d.Position : d.Position + new Vec3(0f, up, 0f);
            AtmosphereSample a = _ctx.Weather.SampleAtmosphere(at, up, _ctx.Time); float speed = a.Wind.Length; Vec3 w = speed > 1f ? a.Wind * (1f + Gust * MathF.Max(0f, a.Turbulence) / speed) : a.Wind;
            _p[n].Wind = w.IsFinite ? w : Vec3.Zero; _p[n].Density = a.Density > 0.2f ? a.Density : SimConstants.RhoSurface;
        }

        void Swing(int s, int tick, float dt)
        {
            ref Line l = ref _l[s]; ref PowerSpanState state = ref _spans[s]; if (!state.Intact) return;
            Vec3 mean = (_p[l.A].Wind + _p[l.B].Wind) * 0.5f; float across = mean.X * l.Side.X + mean.Z * l.Side.Y, density = 0.5f * (_p[l.A].Density + _p[l.B].Density);
            if (!l.Awake) { if (MathF.Abs(across) < 2f) return; l.Awake = true; }
            Pendulum(ref state.Swing, ref state.SwingVelocity, l.Sag, l.Wire, across, density, dt); Pendulum(ref l.Sway, ref l.SwayRate, l.Sag * l.Uneven, l.Wire, across, density, dt);
            if ((tick + s) % Slot == 0)
            {
                Retension(s, l.Wire.WindLoad(density, across));
                if (state.Tension > l.Hold * l.Wire.Strength) { Overload(s); return; }
                if (MathF.Abs(across) < 1.5f && MathF.Abs(state.Swing) < 0.004f && MathF.Abs(state.SwingVelocity) < 0.004f && MathF.Abs(l.Sway) < 0.004f && MathF.Abs(l.SwayRate) < 0.004f)
                { state.Swing = state.SwingVelocity = l.Sway = l.SwayRate = 0f; l.Awake = false; Retension(s, 0f); }
            }
            if (MathF.Abs(state.Swing - l.Sway) > 0.4f && state.Energized && Apart(s) < SlapGap)
            {
                Vec3 at = WirePoint(s, 0.5f, 1); WindAt(at, out EntityRef by, out int cause); _grid?.Fault(s, at, by, CauseKind.Wind, cause);
            }
        }
        /// <summary>One wire swinging across the line. Drag works on the air speed the moving wire feels, which is also what damps it.</summary>
        static void Pendulum(ref float angle, ref float rate, float sag, in Conductor wire, float across, float density, float dt)
        {
            sag = MathF.Max(0.15f, sag); float c = MathF.Cos(angle), force = wire.WindLoad(density, across - 0.67f * sag * rate * c) * SimConstants.Gravity / wire.Weight;
            rate += 1.234f / sag * (force * c - SimConstants.Gravity * MathF.Sin(angle)) * dt; rate *= 1f - 0.05f * dt; angle = MathX.Clamp(angle + rate * dt, -2.2f, 2.2f); if (float.IsNaN(angle) || float.IsNaN(rate)) angle = rate = 0f;
        }
        /// <summary>Nearest approach of neighbouring conductors at mid span, m.</summary>
        float Apart(int s)
        {
            ref Line l = ref _l[s]; float a = _spans[s].Swing, b = l.Sway, sag = l.Sag, other = l.Sag * l.Uneven; if (l.Service) return float.MaxValue;
            if (l.Wires < 3) return new Vec2(sag * MathF.Sin(a) - other * MathF.Sin(b), TapGap - sag * MathF.Cos(a) + other * MathF.Cos(b)).Length;
            float up = PinHeight - ArmHeight - other * MathF.Cos(b) + sag * MathF.Cos(a), aside = other * MathF.Sin(b) - sag * MathF.Sin(a); return MathF.Min(new Vec2(aside + ArmHalf, up).Length, new Vec2(aside - ArmHalf, up).Length);
        }

        /// <summary>Tension and sag for where the ends are now and the wind per metre across the wire.</summary>
        void Retension(int s, float wind)
        {
            ref Line l = ref _l[s]; Ends(s, Middle(l), out Vec3 a, out Vec3 b); float run = MathF.Max(0.1f, Vec2.Distance(a.XZ, b.XZ)), load = MathF.Sqrt(l.Wire.Weight * l.Wire.Weight + wind * wind);
            float h = Conductor.Tension(run, b.Y - a.Y, l.Natural, l.Stiff, load); _spans[s].Tension = h; l.Sag = MathF.Min(Conductor.Sag(run, load, h), 0.45f * l.Natural);
        }

        /// <summary>A wire pulled apart: by its own wind load, or because a pole went and took its slack.</summary>
        void Overload(int s)
        {
            ref Line l = ref _l[s]; float at = SimRandom.Value01((uint)SpanDefs[s].Id, 0x5BA4u) < 0.5f ? 0.03f : 0.97f; int hurt = _nodes[l.A].Status >= PoleStatus.Snapped ? l.A : _nodes[l.B].Status >= PoleStatus.Snapped ? l.B : -1; Vec3 p = WirePoint(s, at, Middle(l)); // breaks where it is clamped
            if (hurt >= 0) { Break(s, at, p, new EntityRef(EntityKind.Pole, NodeDefs[hurt].Id), CauseKind.LossOfSupport, _p[hurt].FailEvent, _spans[s].Tension); return; }
            WindAt(p, out EntityRef by, out int cause); Break(s, at, p, by, CauseKind.Wind, cause, _spans[s].Tension);
        }
        void WindAt(in Vec3 p, out EntityRef by, out int cause)
        {
            by = EntityRef.None; cause = 0; if (_ctx.Weather == null) return; _blame.Resolve(_ctx.Weather.SampleAtmosphere(p, MathF.Max(0f, p.Y - GroundAt(p)), _ctx.Time), p, _ctx, out by, out cause);
        }

        /// <summary>Loads on a standing pole, as moments about the ground line.</summary>
        void Bend(int n, float dt)
        {
            ref Pole p = ref _p[n]; ref PowerNodeState s = ref _nodes[n]; Loads(n, p.Height, out Vec2 wind, out Vec2 pull, out float topWeight, out int lost); Vec2 lean = MathX.FromBearing(s.LeanHeading) * (MathF.Sin(s.LeanAngle) * p.Height * (topWeight + 0.42f * p.Mass * SimConstants.Gravity));
            Vec2 total = wind + pull + lean; float moment = total.Length, raw = moment / (p.Capacity * p.Strength), heading = moment > 1f ? MathX.Bearing(total) : s.LeanHeading;
            p.Load += (raw - p.Load) * MathX.Approach(dt, raw > p.Load ? 0.25f : 0.6f); s.Demand = p.Load;

            // Soil around the butt creeps before it lets go, sooner when it is soaked: the pole keeps a lean.
            Vec3 at = NodeDefs[n].Position; float moist = _ctx.Ground != null ? MathX.Saturate(_ctx.Ground.SoilMoisture(at.X, at.Z)) : 0.3f, give = moment / (p.Soil * (1.25f - 0.65f * moist)) - 0.7f;
            if (give > 0f) Lean(n, MathF.Min(give, 1.5f) * 0.06f * dt, heading);

            if (p.Load < 1f && s.LeanAngle < 0.45f) return;
            bool dug = p.Load < 1f; if (dug) p.Break = 0f; // pulled out of the ground whole
            float value = MathF.Max(p.Load, raw);
            if (lost >= 0 && pull.Length > wind.Length)
            {
                // what broke next door left this pole holding tension it was never meant to hold
                if (_spans[lost].Intact) { int o = _l[lost].A == n ? _l[lost].B : _l[lost].A; Fail(n, heading, new EntityRef(EntityKind.Pole, NodeDefs[o].Id), CauseKind.LoadRedistribution, _p[o].FailEvent, value); }
                else Fail(n, heading, new EntityRef(EntityKind.PowerSpan, SpanDefs[lost].Id), CauseKind.LoadRedistribution, _spans[lost].LastEvent, value);
                return;
            }
            WindAt(PolePoint(n, p.Height, default), out EntityRef by, out int cause); Fail(n, heading, by, CauseKind.Wind, cause, value);
        }

        /// <summary>
        /// Moments about a hinge, N m as horizontal vectors in the direction the top is pushed: wind on shaft, hardware and half of every wire;
        /// and unbalanced wire tension after guys and slipping ties. lost names a neighbour span that broke or whose far pole fell, -1 if none.
        /// </summary>
        void Loads(int n, float lever, out Vec2 wind, out Vec2 pull, out float topWeight, out int lost)
        {
            ref Pole p = ref _p[n]; Vec2 w = p.Wind.XZ; float pressure = 0.5f * p.Density * w.Length, h = MathF.Min(lever, p.Height); wind = w * (pressure * (0.84f * p.Butt * h * 0.47f * h * 0.9f + 1.2f * p.Hardware * 0.96f * h));
            Vec2 back = default; pull = default; topWeight = p.TopMass * SimConstants.Gravity; lost = -1; int strands = 1;
            for (int k = _first[n]; k < _first[n + 1]; k++)
            {
                int s = _link[k]; ref Line l = ref _l[s]; int other = l.A == n ? l.B : l.A; if (!_spans[s].Intact) { lost = s; continue; } if (_nodes[other].Status >= PoleStatus.Snapped) lost = s;
                if (!l.Service) strands = Math.Max(strands, l.Strands); float arm = h - (l.Service ? 1.9f : 0.5f), across = Vec2.Dot((_p[l.A].Wind.XZ + _p[l.B].Wind.XZ) * 0.5f, l.Side);
                wind += l.Side * (l.Wire.WindLoad(p.Density, across) * 0.5f * l.Run * l.Strands * arm); Vec2 built = l.A == n ? new Vec2(-l.Side.Y, l.Side.X) : new Vec2(l.Side.Y, -l.Side.X); float tension = _spans[s].Tension * l.Strands * arm; pull += built * tension; back += (Toward(s, n) - built) * tension; topWeight += 0.5f * l.Run * l.Strands * l.Wire.Weight;
            }
            wind *= Dynamic; // back is what the wires do about a top that has moved: they pull it home
            if (lost < 0) { pull = pull * 0.05f + back; return; } // wires on both sides: the top gives a centimetre or two along the line and their tensions even out
            if (p.Guyed) { Vec2 dir = p.Rest.Normalized; pull -= dir * MathX.Clamp(Vec2.Dot(pull, dir), 0f, GuyHold * h); } // a guy holds one way only
            else { float most = TieSlip * strands * h; if (pull.Length > most) pull = pull.Normalized * most; }
            pull += back;
        }

        void Lean(int n, float by, float heading)
        {
            ref PowerNodeState s = ref _nodes[n]; Vec2 v = MathX.FromBearing(s.LeanHeading) * s.LeanAngle + MathX.FromBearing(heading) * by; s.LeanAngle = v.Length; s.LeanHeading = MathX.Bearing(v); if (s.LeanAngle > 0.06f && s.Status == PoleStatus.Standing) s.Status = PoleStatus.Leaning;
            if (MathF.Abs(s.LeanAngle - _p[n].Shown) < 0.03f || s.Collider == 0) return; _p[n].Shown = s.LeanAngle; for (int k = _first[n]; k < _first[n + 1]; k++) if (_spans[_link[k]].Intact) { Retension(_link[k], 0f); _l[_link[k]].Awake = true; }
            Vec3 up = Shapes.Tipped(s.LeanAngle, s.LeanHeading); _ctx.Collision?.Move(s.Collider, new Pose3(NodeDefs[n].Position + up * (_p[n].Height * 0.5f), Shapes.Tip(s.LeanAngle, s.LeanHeading)));
        }

        // giving way

        /// <summary>Blow to a pole. The ratio is moment over what a sound pole of this size takes; wear and wind already bending it count against it.</summary>
        public void Strike(int n, float ratio, float heading, EntityRef source, CauseKind cause, int causeEvent)
        {
            ref Pole p = ref _p[n]; ref PowerNodeState s = ref _nodes[n]; if (p.Fixed || s.Status >= PoleStatus.Snapped || !(ratio > 0f)) return; if (float.IsNaN(heading) || float.IsInfinity(heading)) heading = 0f;
            bool bolt = cause == CauseKind.LightningStrike; float taken = (bolt ? ratio : ratio / p.Strength) + 0.5f * s.Demand; // lightning splits wood by boiling its sap: age and lean matter little
            if (taken >= 1f) { Fail(n, heading, source, cause, causeEvent, taken); return; }
            p.Strength *= 1f - 0.35f * taken * taken; if (!bolt && ratio > 0.3f) Lean(n, 0.05f * ratio, heading);
            for (int k = _first[n]; k < _first[n + 1]; k++)
            {
                int o = _link[k]; if (_l[o].Service || !_spans[o].Intact) continue; if (bolt) { _grid?.Fault(o, Attach(o, n, Middle(_l[o])), source, cause, causeEvent); break; } // the surge jumps the insulators
                Jolt(o, 0.5f * ratio, heading, -1);
            }
        }

        void Fail(int n, float heading, EntityRef by, CauseKind cause, int causeEvent, float ratio)
        {
            ref Pole p = ref _p[n]; ref PowerNodeState s = ref _nodes[n]; if (p.Fixed || s.Status >= PoleStatus.Snapped) return; if (cause == CauseKind.Collision) p.Break = MathF.Min(p.Break, 0.6f); // bumpers break poles low
            s.Status = PoleStatus.Snapped; s.LeanHeading = MathX.WrapTwoPi(heading); s.LeanAngle = MathF.Max(s.LeanAngle, 0.03f); s.Demand = ratio;
            p.Falling = true; p.Still = 0; p.Load = 0f; p.Push = Shove(n); p.Rate = cause == CauseKind.Collision || cause == CauseKind.DebrisImpact ? 0.6f : 0.25f;
            Vec3 top = PolePoint(n, p.Height, default); int e = p.FailEvent = s.LastEvent = _ctx.Events?.Add(new SimEvent { Type = SimEventType.PoleFailed, Cause = cause, Subject = new EntityRef(EntityKind.Pole, NodeDefs[n].Id), Source = by, CauseId = causeEvent, Position = top, Value0 = ratio, Value1 = p.Wind.Flat.Length }) ?? 0;
            Unregister(n); Register(n); var self = new EntityRef(EntityKind.Pole, NodeDefs[n].Id); bool flashed = false;
            for (int k = _first[n]; k < _first[n + 1]; k++)
            {
                // wires whip as their support drops; the first live one flashes, harder where a transformer can goes with the pole
                int o = _link[k]; if (!_spans[o].Intact) continue; Jolt(o, 1.6f, heading, -1); if (_l[o].Service || flashed || !_spans[o].Energized) continue;
                flashed = true; _l[o].FaultEvent = e; _grid?.Fault(o, Attach(o, n, Middle(_l[o])), self, CauseKind.LossOfSupport, e, NodeDefs[n].Transformer ? 1.7f : 1f);
            }
            Wake(n);
        }
        /// <summary>Wind moment that turns the part above the break further the way it is going, N m while it still stands upright.</summary>
        float Shove(int n) { Loads(n, _p[n].Height, out Vec2 wind, out _, out _, out _); return Vec2.Dot(wind, MathX.FromBearing(_nodes[n].LeanHeading)) * (1f - _p[n].Break / _p[n].Height); }
        /// <summary>Poles hanging next door feel the change.</summary>
        void Wake(int n)
        {
            for (int k = _first[n]; k < _first[n + 1]; k++) { ref Line l = ref _l[_link[k]]; int o = l.A == n ? l.B : l.A; if (_nodes[o].Status == PoleStatus.Snapped && !_p[o].Falling) { _p[o].Falling = true; _p[o].Still = 0; } }
        }

        /// <summary>
        /// The part above the break turns about it: its own weight and the wind pull it over, the wires at its top pull it back. Tension is solved
        /// anew each tick from where the top is, so slack is used up first and then the wires carry the pole, or part.
        /// </summary>
        void Fall(int n, float dt, bool reload)
        {
            ref Pole p = ref _p[n]; ref PowerNodeState s = ref _nodes[n]; float hinge = p.Break, length = MathF.Max(0.5f, p.Height - hinge), mass = p.Mass * length / p.Height, from = s.LeanAngle, sin = MathF.Sin(from), cos = MathF.Cos(from);
            if (reload) p.Push = Shove(n);
            Vec3 e = new Vec3(MathF.Sin(s.LeanHeading), 0f, MathF.Cos(s.LeanHeading)), tangent = e * cos - new Vec3(0f, sin, 0f); float inertia = mass * length * length / 3f + p.TopMass * length * length, torque = (0.42f * mass + p.TopMass) * SimConstants.Gravity * length * sin + p.Push * cos; bool held = false;
            for (int k = _first[n]; k < _first[n + 1]; k++)
            {
                int o = _link[k]; if (!_spans[o].Intact) continue; ref Line l = ref _l[o]; Vec3 a = Attach(o, n, Middle(l)), b = Attach(o, l.A == n ? l.B : l.A, Middle(l)), d = b - a; float run = MathF.Max(0.1f, d.Flat.Length), chord = d.Length; held = true;
                float across = Vec2.Dot((_p[l.A].Wind.XZ + _p[l.B].Wind.XZ) * 0.5f, l.Side), wind = l.Wire.WindLoad(p.Density, across), h = Conductor.Tension(run, d.Y, l.Natural, l.Stiff, MathF.Sqrt(l.Wire.Weight * l.Wire.Weight + wind * wind)), pull = h * chord / run;
                if (pull > l.Hold * l.Wire.Strength) { Break(o, l.A == n ? 0.03f : 0.97f, a, new EntityRef(EntityKind.Pole, NodeDefs[n].Id), CauseKind.LossOfSupport, p.FailEvent, pull); continue; }
                _spans[o].Tension = h; l.Sag = MathF.Min(Conductor.Sag(run, l.Wire.Weight, h), 0.45f * l.Natural); l.Awake = true;
                torque += l.Strands * length * (pull * Vec3.Dot(d / MathF.Max(0.1f, chord), tangent) + 0.5f * l.Run * l.Wire.Weight * sin);
            }
            p.Rate += (torque / inertia - 0.9f * p.Rate) * dt; float to = from + p.Rate * dt, flat = MathF.Acos(MathX.Clamp((0.5f * p.Butt - hinge) / length, -1f, 1f)); bool grounded = to >= flat; if (grounded) { to = flat; p.Rate = MathF.Min(0f, -0.15f * p.Rate); } if (to < 0.02f) { to = 0.02f; p.Rate = MathF.Abs(p.Rate) * 0.3f; }
            if (p.Rate > 0.3f) p.Rate *= FallingStem.StrikeVehicles(_ctx.Vehicles, NodeDefs[n].Position + new Vec3(0f, hinge, 0f), length, 0.5f * p.Butt, s.LeanHeading, from, to, p.Rate, 0.5f * inertia * p.Rate * p.Rate, new EntityRef(EntityKind.Pole, NodeDefs[n].Id), p.FailEvent);
            s.LeanAngle = to; p.Still = MathF.Abs(p.Rate) < 0.03f || grounded && !held ? p.Still + 1 : 0; if (p.Still < 20) return;
            p.Falling = false; p.Rate = 0f; bool low = PolePoint(n, p.Height, default).Y - NodeDefs[n].Position.Y < 1.5f; s.Status = low ? PoleStatus.Down : PoleStatus.Snapped; Unregister(n); Register(n); Settle(n, to);
        }

        /// <summary>Where a broken pole came to rest decides what its wires now touch and which road they lie across.</summary>
        void Settle(int n, float angle)
        {
            int e = _p[n].FailEvent; var self = new EntityRef(EntityKind.Pole, NodeDefs[n].Id); Vec3 foot = PolePoint(n, 0f, default), top = PolePoint(n, _p[n].Height, default);
            if (angle > 0.9f) { int road = RoadHazards.RoadUnder(_ctx.Roads, foot.XZ, top.XZ, out Vec2 where); if (road >= 0) _roads.Close(_ctx.Roads, road, -NodeDefs[n].Id - 1, where, self, e); }
            for (int k = _first[n]; k < _first[n + 1]; k++)
            {
                int s = _link[k]; ref Line l = ref _l[s]; if (!_spans[s].Intact) continue; float least = float.MaxValue; Vec3 lowest = default;
                for (int w = 0; w < l.Wires; w++) for (int j = 0; j <= 8; j++) { Vec3 q = WirePoint(s, j / 8f, w); float up = q.Y - GroundAt(q); if (up < least) { least = up; lowest = q; } }
                if (least < 4.6f) { Ends(s, Middle(l), out Vec3 a, out Vec3 b); int road = RoadHazards.RoadUnder(_ctx.Roads, a.XZ, b.XZ, out Vec2 where); if (road >= 0) _roads.Close(_ctx.Roads, road, SpanDefs[s].Id, where, self, e); } // too low for a truck to pass
                if (l.Service || l.Grounded || least > 0.6f && angle < 0.9f) continue; l.Grounded = true; l.FaultEvent = e; _grid?.Fault(s, lowest, self, CauseKind.LossOfSupport, e);
            }
        }

        /// <summary>
        /// Something hit a wire. Enough energy parts it; metal long enough to reach the next wire shorts it whether it survives or not; a hard
        /// knock swings one conductor into its neighbour.
        /// </summary>
        public void Touch(int s, float energy, in Vec3 point, EntityRef source, int causeEvent)
        {
            ref Line l = ref _l[s]; if (!_spans[s].Intact || !point.IsFinite) return; energy = energy > 0f && !float.IsInfinity(energy) ? energy : 0f; Nearest(s, point, out float t, out int wire, out Vec3 at, out _);
            float coupling = 1f, reach = 0f; bool metal = false; int body = 0; CauseKind why = source.Kind == EntityKind.Vehicle ? CauseKind.Collision : CauseKind.DebrisImpact; Vec2 along = (at - point).XZ;
            if (source.Kind == EntityKind.Debris && _ctx.Debris != null && _ctx.Debris.TryGet(source.Id, out DebrisBody b))
            {
                // sheets fold round a wire and slide off it, so they pass on less of their energy than a branch end-on
                coupling = b.Shape == DebrisShape.Panel || b.Shape == DebrisShape.Sheet ? 0.35f : b.Shape == DebrisShape.Board || b.Shape == DebrisShape.Branch ? 0.5f : 1f; metal = MaterialFacts.Conducts(b.Material); body = b.Id;
                reach = 1.8f * MathF.Max(b.HalfExtents.X, MathF.Max(b.HalfExtents.Y, b.HalfExtents.Z)); if (b.Body.Velocity.XZ.SqrLength > 1f) along = b.Body.Velocity.XZ;
            }
            float heading = along.SqrLength > 1e-6f ? MathX.Bearing(along) : MathX.Bearing(l.Side), given = energy * coupling;
            if (given >= l.BreakEnergy) { Break(s, t, at, source, why, causeEvent, energy); return; }
            float amplitude = MathF.Sqrt(4f * given * SimConstants.Gravity / (l.Wire.Weight * l.Run)) / Pitch(l); Jolt(s, MathF.Min(amplitude, 2.2f * l.Sag + 0.2f), heading, wire); if (l.Service) return; // insulated: it swings and that is all
            float gap = l.Wires < 3 ? TapGap : PhaseGap; bool bridged = metal && reach >= gap, tree = source.Kind == EntityKind.Tree;
            if (bridged || tree) { l.FouledBy = bridged ? body : 0; l.Grounded |= tree; l.FaultEvent = causeEvent; _grid?.Fault(s, at, source, why, causeEvent, 1f, bridged ? "metal across phases" : "tree in the line"); }
            else if (amplitude > gap - SlapGap && wire < 3) _grid?.Fault(s, at, source, why, causeEvent, 0.8f, "wires slapped");
        }

        void Jolt(int s, float amplitude, float heading, int wire)
        {
            ref Line l = ref _l[s]; float left = l.Jolt * MathF.Exp(-(float)(_ctx.Time - l.JoltTime) / 1.6f); if (amplitude < left) return; l.Jolt = amplitude; l.JoltTime = _ctx.Time; l.JoltHeading = heading; l.JoltWire = wire;
        }

        public void Break(int s, float t, in Vec3 at, EntityRef source, CauseKind cause, int causeEvent, float value)
        {
            ref Line l = ref _l[s]; ref PowerSpanState state = ref _spans[s]; if (!state.Intact || l.A < 0) return; var self = new EntityRef(EntityKind.PowerSpan, SpanDefs[s].Id);
            int e = _ctx.Events?.Add(new SimEvent { Type = SimEventType.ConductorFailed, Cause = cause, Subject = self, Source = source, CauseId = causeEvent, Position = at, Value0 = value }) ?? 0;
            state.LastEvent = l.FaultEvent = e; l.BreakAt = MathX.Clamp(t, 0.02f, 0.98f); l.FellAt = _ctx.Time; state.Intact = false; state.BreakPoint = at; state.Tension = 0f; state.SwingVelocity = l.SwayRate = 0f; l.Awake = false; l.FouledBy = 0;
            _grid?.Fault(s, at, source, cause, e); _grid?.Changed(); WakeEnd(l.A); WakeEnd(l.B);
            Ends(s, Middle(l), out Vec3 a, out Vec3 b); int road = RoadHazards.RoadUnder(_ctx.Roads, a.XZ, b.XZ, out Vec2 where); if (road >= 0) _roads.Close(_ctx.Roads, road, SpanDefs[s].Id, where, self, e);
        }
        void WakeEnd(int n) { if (_nodes[n].Status == PoleStatus.Snapped) { _p[n].Falling = true; _p[n].Still = 0; } else if (!_p[n].Fixed) _p[n].Load = MathF.Max(_p[n].Load, 0.02f); }

        /// <summary>Conductor and place on it nearest to a point. The parameter along a parabola is refined once from the chord, which is exact enough for 2 % sag.</summary>
        public void Nearest(int s, in Vec3 p, out float t, out int wire, out Vec3 at, out float distance)
        {
            t = 0.5f; wire = 0; at = default; distance = float.MaxValue;
            for (int w = 0; w < _l[s].Strands; w++) { Ends(s, w, out Vec3 a, out Vec3 b); MathX.DistanceToSegment(p.XZ, a.XZ, b.XZ, out float k); Vec3 q = WirePoint(s, k, w); float d = Vec3.Distance(p, q); if (d < distance) { distance = d; t = k; wire = w; at = q; } }
        }

        // what the grid asks

        /// <summary>True while closing the breaker would only strike the arc again. Gives where and why.</summary>
        public bool Shorted(int s, out Vec3 at, out int origin)
        {
            ref Line l = ref _l[s]; at = _spans[s].BreakPoint; origin = l.FaultEvent; if (l.A < 0) return false;
            if (!_spans[s].Intact) { bool near = _grid.FedFromA(s); at = WirePoint(s, near ? l.BreakAt - 0.01f : l.BreakAt + 0.01f, Middle(l)); return !l.Service; }
            if (l.Grounded) return true; if (l.FouledBy == 0) return false;
            if (_ctx.Debris != null && _ctx.Debris.TryGet(l.FouledBy, out DebrisBody b) && b.Resting) { Nearest(s, b.Body.Position, out _, out _, out Vec3 q, out float d); if (d < 1.2f) { at = q; return true; } }
            l.FouledBy = 0; return false;
        }
        public bool Broken(int s) => _l[s].A >= 0 && (!_spans[s].Intact || _l[s].Grounded || _l[s].FouledBy != 0);
        public bool NeedsWork(int n) => !_p[n].Fixed && _nodes[n].Status != PoleStatus.Standing;

        /// <summary>A new or straightened pole.</summary>
        public void RepairPole(int n, EntityRef crew, int cause)
        {
            ref Pole p = ref _p[n]; if (p.Fixed) return; Unregister(n); int last = _nodes[n].LastEvent; bool live = _nodes[n].Energized; if (_nodes[n].Status >= PoleStatus.Snapped) { p.Strength = 1f; p.Break = BreakHeight(NodeDefs[n]); }
            _nodes[n] = new PowerNodeState { LastEvent = last, Energized = live }; p.Falling = false; p.Load = p.Rate = p.Push = p.Shown = 0f; p.Still = 0; Register(n); _roads.Clear(_ctx.Roads, -NodeDefs[n].Id - 1, crew, cause);
            for (int k = _first[n]; k < _first[n + 1]; k++) if (_spans[_link[k]].Intact) Retension(_link[k], 0f);
        }
        public void RepairSpan(int s, EntityRef crew, int cause)
        {
            ref Line l = ref _l[s]; if (l.A < 0) return; ref PowerSpanState state = ref _spans[s]; if (l.FouledBy != 0) _ctx.Debris?.Remove(l.FouledBy);
            state.Intact = true; state.Swing = state.SwingVelocity = l.Sway = l.SwayRate = l.Jolt = 0f; l.Awake = l.Grounded = false; l.FouledBy = l.FaultEvent = 0; Retension(s, 0f); _roads.Clear(_ctx.Roads, SpanDefs[s].Id, crew, cause);
        }

        // colliders and saves

        /// <summary>A car needs about 60 kJ to shear a 28 cm pole at bumper height, and the rest in proportion to the wood.</summary>
        static float ShearEnergy(float butt) => 60e3f * MathX.Cube(butt / 0.28f);
        /// <summary>Vehicle or other body reported against a pole.</summary>
        public void TakeImpact(in ImpactReport r)
        {
            if (!TryNode(r.Owner.Id, out int n) || _p[n].Fixed) return; float ratio = MathF.Sqrt(MathF.Max(0f, r.Energy) / ShearEnergy(_p[n].Butt)); Strike(n, ratio, MathX.Bearing(r.Impulse.XZ), r.Source, r.Source.Kind == EntityKind.Vehicle ? CauseKind.Collision : CauseKind.DebrisImpact, r.CauseEvent);
        }
        void Register(int n)
        {
            ref Pole p = ref _p[n]; ref PowerNodeState s = ref _nodes[n]; s.Collider = p.Stub = 0; PowerNodeDef d = NodeDefs[n]; if (_ctx.Collision == null || d.Kind == PowerNodeKind.Consumer || d.Kind == PowerNodeKind.Substation || d.Height < 1f) return;
            if (s.Status < PoleStatus.Snapped) { p.Shown = s.LeanAngle; s.Collider = Cylinder(n, 0f, p.Height, s.LeanAngle, s.LeanHeading, p.Fixed ? 0f : ShearEnergy(p.Butt)); return; }
            if (p.Break > 0.35f) p.Stub = Cylinder(n, 0f, p.Break, 0f, 0f, ShearEnergy(p.Butt)); if (!p.Falling) s.Collider = Cylinder(n, p.Break, p.Height - p.Break, s.LeanAngle, s.LeanHeading, 0f);
        }
        int Cylinder(int n, float from, float length, float angle, float heading, float breaks)
        {
            Vec3 up = Shapes.Tipped(angle, heading); float r = 0.42f * _p[n].Butt; ColliderFlags f = breaks > 0f ? ColliderFlags.Solid | ColliderFlags.Breakaway : ColliderFlags.Solid;
            return _ctx.Collision.Add(new ColliderDef { Owner = new EntityRef(EntityKind.Pole, NodeDefs[n].Id), Shape = ColliderShape.Cylinder, Pose = new Pose3(NodeDefs[n].Position + new Vec3(0f, from, 0f) + up * (length * 0.5f), Shapes.Tip(angle, heading)), HalfExtents = new Vec3(r, length * 0.5f, r), Flags = f, Surface = SurfaceType.WoodFloor, BreakEnergy = breaks });
        }
        void Unregister(int n) { if (_ctx.Collision == null) return; if (_nodes[n].Collider != 0) _ctx.Collision.Remove(_nodes[n].Collider); if (_p[n].Stub != 0) _ctx.Collision.Remove(_p[n].Stub); _nodes[n].Collider = _p[n].Stub = 0; }

        const int PoleFloats = 11, LineFloats = 9;
        public void Save(SaveNode node)
        {
            var pf = new float[_p.Length * PoleFloats]; var lf = new float[_l.Length * LineFloats];
            for (int i = 0, k = 0; i < _p.Length; i++)
            {
                Pole p = _p[i]; PowerNodeState s = _nodes[i]; pf[k++] = s.LeanAngle; pf[k++] = s.LeanHeading; pf[k++] = s.Demand; pf[k++] = p.Wind.X; pf[k++] = p.Wind.Y; pf[k++] = p.Wind.Z; pf[k++] = p.Density; pf[k++] = p.Load; pf[k++] = p.Rate; pf[k++] = p.Push; pf[k++] = p.Strength;
            }
            for (int i = 0, k = 0; i < _l.Length; i++)
            {
                Line l = _l[i]; PowerSpanState s = _spans[i]; lf[k++] = s.Swing; lf[k++] = s.SwingVelocity; lf[k++] = s.Tension; lf[k++] = l.Sag; lf[k++] = l.Sway; lf[k++] = l.SwayRate; lf[k++] = l.BreakAt; lf[k++] = l.Jolt; lf[k++] = l.JoltHeading;
            }
            node.SetFloats("poleF", pf).SetFloats("lineF", lf); var poles = node.Array_("poles"); var lines = node.Array_("lines");
            for (int i = 0; i < _p.Length; i++)
            {
                Pole p = _p[i]; PowerNodeState s = _nodes[i]; if (s.Status == PoleStatus.Standing && !p.Falling && s.LastEvent == 0 && p.FailEvent == 0) continue;
                poles.AddObject().Set("i", i).Set("s", (int)s.Status).Set("e", s.LastEvent).Set("f", p.FailEvent).Set("falling", p.Falling).Set("still", p.Still).Set("at", p.Break);
            }
            for (int i = 0; i < _l.Length; i++)
            {
                Line l = _l[i]; PowerSpanState s = _spans[i]; if (s.Intact && !l.Awake && l.Jolt == 0f && s.LastEvent == 0 && l.FaultEvent == 0 && !l.Grounded && l.FouledBy == 0 && s.ArcUntil == 0.0) continue;
                lines.AddObject().Set("i", i).Set("ok", s.Intact).Set("arc", s.ArcUntil).Set("e", s.LastEvent).Set("at", s.BreakPoint).Set("w", l.JoltWire).Set("jt", l.JoltTime).Set("fell", l.FellAt).Set("fe", l.FaultEvent).Set("foul", l.FouledBy).Set("down", l.Grounded).Set("awake", l.Awake);
            }
            _roads.Save(node, "lineRoads");
        }
        public void Load(SaveNode node)
        {
            for (int i = 0; i < _p.Length; i++) { Unregister(i); _nodes[i] = default; _p[i] = Rebuilt(i); }
            for (int i = 0; i < _l.Length; i++)
            {
                ref Line l = ref _l[i]; _spans[i] = new PowerSpanState { Intact = l.A >= 0 }; l.Sway = l.SwayRate = l.BreakAt = l.Jolt = l.JoltHeading = 0f; l.JoltWire = l.FaultEvent = l.FouledBy = 0; l.JoltTime = l.FellAt = 0.0; l.Grounded = l.Awake = false;
            }
            float[] pf = node.GetFloats("poleF"), lf = node.GetFloats("lineF"); bool poles = pf != null && pf.Length == _p.Length * PoleFloats, lines = lf != null && lf.Length == _l.Length * LineFloats;
            for (int i = 0, k = 0; i < _p.Length && poles; i++)
            {
                ref Pole p = ref _p[i]; ref PowerNodeState s = ref _nodes[i]; s.LeanAngle = pf[k++]; s.LeanHeading = pf[k++]; s.Demand = pf[k++]; p.Wind = new Vec3(pf[k++], pf[k++], pf[k++]); p.Density = pf[k++]; p.Load = pf[k++]; p.Rate = pf[k++]; p.Push = pf[k++]; p.Strength = pf[k++];
            }
            var list = node["poles"];
            for (int j = 0; j < list.Count; j++)
            {
                var o = list[j]; int i = o.GetInt("i", -1); if (i < 0 || i >= _p.Length) continue; ref Pole p = ref _p[i]; ref PowerNodeState s = ref _nodes[i];
                s.Status = (PoleStatus)o.GetInt("s"); s.LastEvent = o.GetInt("e"); p.FailEvent = o.GetInt("f"); p.Falling = o.GetBool("falling"); p.Still = o.GetInt("still"); p.Break = o.GetFloat("at", p.Break);
            }
            for (int i = 0, k = 0; i < _l.Length; i++)
            {
                if (_l[i].A < 0) { k += LineFloats; continue; } if (!lines) { Retension(i, 0f); continue; }
                ref Line l = ref _l[i]; ref PowerSpanState s = ref _spans[i]; s.Swing = lf[k++]; s.SwingVelocity = lf[k++]; s.Tension = lf[k++]; l.Sag = lf[k++]; l.Sway = lf[k++]; l.SwayRate = lf[k++]; l.BreakAt = lf[k++]; l.Jolt = lf[k++]; l.JoltHeading = lf[k++];
            }
            list = node["lines"];
            for (int j = 0; j < list.Count; j++)
            {
                var o = list[j]; int i = o.GetInt("i", -1); if (i < 0 || i >= _l.Length) continue; ref Line l = ref _l[i]; ref PowerSpanState s = ref _spans[i];
                s.Intact = o.GetBool("ok", true); s.ArcUntil = o.GetDouble("arc"); s.LastEvent = o.GetInt("e"); s.BreakPoint = o.GetVec3("at"); l.JoltWire = o.GetInt("w"); l.JoltTime = o.GetDouble("jt"); l.FellAt = o.GetDouble("fell"); l.FaultEvent = o.GetInt("fe"); l.FouledBy = o.GetInt("foul"); l.Grounded = o.GetBool("down"); l.Awake = o.GetBool("awake");
            }
            for (int i = 0; i < _p.Length; i++) Register(i); _roads.Load(node, "lineRoads");
        }
        Pole Rebuilt(int i) { Pole old = _p[i], p = BuildPole(NodeDefs[i]); p.Rest = old.Rest; p.Guyed = old.Guyed; return p; }
    }
}
