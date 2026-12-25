using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// How much water comes down the river. Rain on a handful of small upstream catchments drains through three reservoirs in a row each (a Nash
    /// cascade, the usual unit hydrograph for ungauged basins), adds to what the river already carried, and Manning's equation turns the flow into a stage.
    /// </summary>
    public sealed class RiverFlow
    {
        /// <summary>Slope and roughness of a sand-bed plains river with grown-in banks.</summary>
        public const float Slope = 0.0006f, Manning = 0.035f;
        /// <summary>Hours the river takes to fall by two thirds once the rain of the afternoon has drained.</summary>
        const float Recession = 4.5f;
        const int Points = 8; const float PastMinutes = 60f;

        struct Catchment { public Vec2 At; /// <summary>km2, and seconds water stays in each of the three stores.</summary>
            public float Area, Lag; /// <summary>m3 in each store.</summary>
            public float A, B, C; }
        readonly Catchment[] _c = new Catchment[Points]; readonly float _width, _depth; float _carried; bool _started; int _turn;

        /// <summary>m above the normal water line, and how fast it is changing, m per minute.</summary>
        public float Stage { get; private set; }
        public float Trend { get; private set; }

        /// <summary>The tributaries come in from the open side above the first bend on the map: short prairie creeks that answer within a quarter of an hour.</summary>
        public RiverFlow(RiverDef river, float stage)
        {
            Stage = stage; _width = MathF.Max(4f, river?.Width ?? 40f); _depth = MathF.Max(0.3f, river?.NormalDepth ?? 1f); if (river?.Centerline == null || river.Centerline.Length < 2) return;
            Vec2 top = river.Centerline[0], down = (river.Centerline[river.Centerline.Length - 1] - top).Normalized, west = down.Perp.X < 0f ? down.Perp : -down.Perp;
            for (int i = 0; i < Points; i++) { float out1 = 700f + 1500f * (i % 4), up = i < 4 ? -1900f : 1100f; _c[i] = new Catchment { At = top + west * out1 - down * up, Area = 1.2f, Lag = 200f + 28f * (i % 4) + (i < 4 ? 0f : 60f) }; }
        }

        /// <summary>Flow at a stage, m3/s, and the stage that carries a flow. A wide channel: hydraulic radius is the depth.</summary>
        public float Flow(float stage) => _width * MathF.Pow(MathF.Max(0.02f, _depth + stage), 5f / 3f) * MathF.Sqrt(Slope) / Manning;
        public float StageFor(float flow) => MathF.Pow(MathF.Max(0.01f, flow) * Manning / (_width * MathF.Sqrt(Slope)), 0.6f) - _depth;
        /// <summary>Mean velocity of water that deep running down the channel, m/s.</summary>
        public static float Velocity(float depth) => MathF.Pow(MathF.Max(0f, depth), 2f / 3f) * MathF.Sqrt(Slope) / Manning;

        float Draining() { float q = 0f; for (int i = 0; i < Points; i++) q += _c[i].C / MathF.Max(1f, _c[i].Lag); return q; }
        static void Route(ref Catchment c, float rain, float runoff, float dt)
        {
            float keep = MathF.Exp(-dt / MathF.Max(1f, c.Lag)), into = rain / 3600f * runoff * c.Area * 1000f * dt, a = c.A * (1f - keep), b = c.B * (1f - keep); c.A += into - a; c.B += a - b; c.C = c.C * keep + b; // mm on 1 km2 = 1000 m3
        }

        /// <summary>One catchment every quarter second, so each is visited every two seconds.</summary>
        public void Tick(SimContext ctx, float wetness)
        {
            if (ctx.Weather == null || _c[0].Area <= 0f) return; float runoff = 0.35f + 0.45f * MathX.Saturate(wetness); if (!_started) { _started = true; Start(ctx, runoff); }
            if (ctx.Tick % 15 != 0) return; ref Catchment c = ref _c[_turn]; _turn = (_turn + 1) % Points; Route(ref c, RainAt(ctx, c.At), runoff, 2f);
            float normal = Flow(0f); _carried += (normal - _carried) * 0.25f / (Recession * 3600f) * (_carried > normal ? 1f : 0f); float was = Stage; Stage = StageFor(_carried + Draining()); Trend += ((Stage - was) * 240f - Trend) * 0.02f;
        }
        static float RainAt(SimContext ctx, Vec2 p) { AtmosphereSample a = ctx.Weather.SampleAtmosphere(new Vec3(p.X, (ctx.Terrain?.Height(p.X, p.Y) ?? 0f) + 2f, p.Y), 2f, ctx.Time); return a.RainRate + 0.4f * a.HailRate; }

        /// <summary>
        /// The storm rained on these creeks before the clock started. What it left there is worked out by sliding today's storm back along its
        /// own track, weaker the younger it was. The rest of the flow the scenario asks for is what the river brought from farther up.
        /// </summary>
        void Start(SimContext ctx, float runoff)
        {
            float flow = Flow(Stage); var cells = ctx.Weather.Cells; Vec2 motion = Vec2.Zero; float weight = 0f, age = 0f; for (int i = 0; cells != null && i < cells.Count; i++) { StormCellState s = cells[i]; float w = MathF.Max(0.01f, s.Intensity); motion += s.Motion * w; age += s.Age * w; weight += w; }
            if (weight > 0f)
            {
                motion = motion / weight; age = MathF.Max(60f, age / weight); const float step = 90f; for (float ago = PastMinutes * 60f; ago > 0f; ago -= step) { float grown = MathX.Saturate(1f - ago / age); for (int i = 0; i < Points; i++) Route(ref _c[i], grown > 0f ? grown * RainAt(ctx, _c[i].At + motion * ago) : 0f, runoff, step); }
                // The scenario's stage is what the gauge reads now; the creeks cannot already be bringing more than that.
                float most = MathF.Max(0f, flow - 0.6f * Flow(0f)), now = Draining(); if (now > most) { float k = most / now; for (int i = 0; i < Points; i++) { _c[i].A *= k; _c[i].B *= k; _c[i].C *= k; } }
            }
            _carried = flow - Draining();
        }

        public void Save(SaveNode n)
        {
            var f = new float[Points * 3]; for (int i = 0; i < Points; i++) { f[i * 3] = _c[i].A; f[i * 3 + 1] = _c[i].B; f[i * 3 + 2] = _c[i].C; } n.Set("stage", Stage).Set("trend", Trend).Set("carried", _carried).Set("started", _started).Set("turn", _turn).SetFloats("stores", f);
        }
        public void Load(SaveNode n)
        {
            Stage = n.GetFloat("stage", Stage); Trend = n.GetFloat("trend"); _carried = n.GetFloat("carried"); _started = n.GetBool("started"); _turn = MathX.Clamp(n.GetInt("turn"), 0, Points - 1); float[] f = n.GetFloats("stores"); if (f != null && f.Length == Points * 3) for (int i = 0; i < Points; i++) { _c[i].A = f[i * 3]; _c[i].B = f[i * 3 + 1]; _c[i].C = f[i * 3 + 2]; }
        }
    }
}
