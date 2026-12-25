using System;
using System.Runtime.CompilerServices;

namespace PrairieStatic.Sim
{
    /// <summary>How strongly each storm circulation is felt at one height above ground. Computed once per sample and shared by all cells.</summary>
    internal struct Altitude
    {
        public float H;
        /// <summary>Cold outflow is shallow: full below 300 m, gone by 1250 m, so little of it reaches cloud base.</summary>
        public float Outflow;
        /// <summary>Low-level inflow: full below 900 m, gone by 3500 m.</summary>
        public float Inflow;
        /// <summary>Mesocyclone: weak at the ground, full at cloud base, fading above mid levels.</summary>
        public float Rotation;
        public static Altitude At(float h)
        {
            var a = new Altitude { H = h, Outflow = 1f, Inflow = 1f };
            if (h > 300f) a.Outflow = 1f - MathX.SmoothStep(300f, 1250f, h);
            if (h > 900f) a.Inflow = 1f - MathX.SmoothStep(900f, 3500f, h);
            a.Rotation = h < 900f ? MathX.Lerp(SurfaceRotation, FullRotation, MathX.SmoothStep(0f, 900f, h)) : h > 5500f ? FullRotation * (1f - MathX.SmoothStep(5500f, 11000f, h)) : FullRotation; return a;
        }
        /// <summary>Share of the cloud-base mesocyclone wind present near the ground before any tornado.</summary>
        public const float SurfaceRotation = 0.18f;
        /// <summary>The caller multiplies the sum by TenToSixty above the surface layer. Dividing it out here makes the wind at cloud base turn at exactly the stated speed.</summary>
        const float FullRotation = 1f / EnvironmentProfile.TenToSixty;
    }

    /// <summary>
    /// Running sum of storm effects at a point. Horizontal speeds are in 10 m open-ground units; the caller scales them to the sample height.
    /// Air is a mixture: warm air keeps the environment and inflow, cold air carries outflow. Every weight is smooth, so the mixture is too.
    /// </summary>
    internal struct FlowSum
    {
        /// <summary>Acceleration of inflow toward updrafts, and motion shared by all air (rotation, downbursts).</summary>
        public float InflowX, InflowZ, SharedX, SharedZ;
        /// <summary>Weighted outflow velocity, gust intensity and cooling (K), with the weight they were summed with.</summary>
        public float ColdX, ColdZ, ColdGust, Cooling, ColdWeight;
        /// <summary>Fraction of undisturbed warm air left, 1 far from any storm.</summary>
        public float Warm;
        /// <summary>Vertical speed, m/s, and closeness to a gust front, 0..1.</summary>
        public float Up, Edge;
        public static FlowSum Start => new FlowSum { Warm = 1f };
    }

    /// <summary>Position of a sample inside one cell, kept so the scalar fields reuse the masks the wind was built from.</summary>
    internal struct CellPlace { public bool Inside; public float Window, Rear, Forward, R, Mx, Mz; }

    /// <summary>
    /// Everything needed to evaluate one storm's wind, rain, temperature and pressure at a point, precomputed from a snapshot.
    ///
    /// Plan view for a storm moving east-north-east:
    ///   - inflow converges on the updraft from the south-east;
    ///   - the rear-flank gust front is a limacon about the low-level centre: tight on the inflow notch side, bulging to the south, trailing off along the flanking line;
    ///   - the forward-flank pool is an ellipse around the rain core whose southern edge runs into the low-level centre;
    ///   - rain is a core with a hard inflow-side edge plus a hook spiralling round the centre.
    /// </summary>
    internal struct CellFlow
    {
        /// <summary>Cold-pool length relative to the rain core. The model uses the same number to place the pool's edge.</summary>
        public const float PoolLengthRatio = 1.55f;
        /// <summary>Distance from the low-level centre where rear-flank air starts to lose its identity, and where nothing is left of it, m.</summary>
        const float RearFull = 3500f, RearEnd = 11500f;
        const float ReachM = 26000f, WindowStart = 19000f, Reach2 = ReachM * ReachM, Window2 = WindowStart * WindowStart, InvWindow = 1f / (Reach2 - Window2);

        public int Id; public float Cx, Cz, Mx, Mz;
        // inflow
        float _sinkGain, _sinkInvR2, _fromX, _fromZ, _sinkInvR;
        // mesocyclone
        float _mesoGain, _mesoInvR2, _tiltX, _tiltZ, _base;
        // rear flank
        float _rear, _front, _notch, _notchX, _notchZ, _trailX, _trailZ, _trail, _wakeX, _wakeZ, _wake, _softX, _softZ, _surgeX, _surgeZ, _rfdSpeed, _rfdGust, _rfdCooling, _rearReach2;
        // forward flank
        float _pool, _kx, _kz, _ax, _az, _invA, _invB, _halfB, _aspect, _poolBaseX, _poolBaseZ, _poolSpeed, _poolGust, _coreCooling, _poolReach2;
        // vertical motion
        float _updraft, _updraftInvR2, _top;
        DownburstState _b0, _b1, _b2; bool _bursts;
        // scalars
        float _mesoLow, _lowInvR2, _coreInvL, _coreInvW, _peakRain, _peakHail, _hailSize, _hailX, _hailZ, _hailInvR2, _hook, _hookWrap, _neckX, _neckZ, _neckR, _tipR, _hookWidth, _spinCos, _spinSin, _streakDrift, _streakTime, _dryness;
        float _wallX, _wallZ, _wallInvR2, _wallDepth, _wallOpacity, _anvilX, _anvilZ, _anvilInvR2, _anvilDepth, _show; uint _seed;

        public void Build(in CellSnapshot c, Vec2 surfaceWind, double time)
        {
            ref readonly StormCellState s = ref c.S; Id = s.Id; Cx = s.Position.X; Cz = s.Position.Y; Mx = Cx + s.MesoOffset.X; Mz = Cz + s.MesoOffset.Y; _seed = s.Seed; float show = MathX.SmoothStep(0.02f, 0.18f, s.Intensity);
            // Sink strength such that environment plus acceleration equals InflowSpeed at the updraft edge on the inflow side.
            Vec2 from = MathX.FromBearing(s.InflowBearing); float along = -Vec2.Dot(surfaceWind, from), want = s.InflowSpeed; float disc = along * along - surfaceWind.SqrLength + want * want; float gain = MathF.Max(0f, -along + MathF.Sqrt(MathF.Max(0f, disc)));
            float edge = MathF.Max(400f, s.UpdraftRadius); _sinkGain = gain * show * 2f / edge; _sinkInvR = 1f / edge; _sinkInvR2 = _sinkInvR * _sinkInvR; _fromX = from.X; _fromZ = from.Y;

            float rm = MathF.Max(200f, s.MesoRadius); _mesoInvR2 = 1f / (rm * rm); _mesoGain = 2f * s.MesoVmax / rm * show; _tiltX = s.Tilt.X; _tiltZ = s.Tilt.Y; _base = s.BaseHeight; _top = MathF.Max(s.TopHeight, s.BaseHeight + 1000f);

            Vec2 notch = MathX.FromBearing(c.NotchBearing), surge = MathX.FromBearing(s.RfdBearing); float wrap = MathX.Saturate(c.Wrap);
            _rear = MathX.SmoothStep(0.06f, 0.32f, s.RfdStrength); _front = MathF.Max(200f, s.RfdRadius); _notch = MathX.Lerp(0.94f, 0.42f, wrap * wrap); _notchX = notch.X; _notchZ = notch.Y;
            // Two lobes behind the centre: the gust front trails off along the flanking line, and used outflow lies spread out to the rear of the storm.
            Vec2 trail = MathX.FromBearing(s.FlankBearing), wake = MathX.FromBearing(s.FlankBearing + 78f * MathX.Deg2Rad), soft = MathX.FromBearing(s.FlankBearing + 108f * MathX.Deg2Rad); float spent = MathF.Sqrt(MathX.Saturate(s.RfdStrength)); _trailX = trail.X; _trailZ = trail.Y; _trail = 2500f + 4500f * spent; _wakeX = wake.X; _wakeZ = wake.Y; _wake = 1800f + 2600f * spent; _softX = soft.X; _softZ = soft.Y; _surgeX = surge.X; _surgeZ = surge.Y;
            _rfdSpeed = s.RfdSpeed; _rfdGust = 0.235f; _rfdCooling = s.RfdCooling; _rearReach2 = RearEnd * RearEnd;

            Vec2 a = MathX.FromBearing(s.CoreBearing); _ax = a.X; _az = a.Y; _kx = Cx + s.CoreOffset.X; _kz = Cz + s.CoreOffset.Y; _pool = MathX.SmoothStep(0.8f, 3.5f, s.CoreCooling); float la = MathF.Max(500f, PoolLengthRatio * s.CoreHalfLength), lb = MathF.Max(300f, s.GustFrontRadius);
            _invA = 1f / la; _invB = 1f / lb; _halfB = lb; _aspect = MathF.Min(1f, lb / la); _poolBaseX = 0.35f * surfaceWind.X + 0.22f * s.Motion.X; _poolBaseZ = 0.35f * surfaceWind.Y + 0.22f * s.Motion.Y; _poolSpeed = s.GustFrontSpeed; _poolGust = 0.17f; _coreCooling = s.CoreCooling; float poolReach = MathF.Max(la, lb) + 1600f; _poolReach2 = poolReach * poolReach;

            _updraft = s.UpdraftSpeed; float ru = MathF.Max(500f, 0.95f * s.UpdraftRadius); _updraftInvR2 = 1f / (ru * ru); _b0 = c.B0; _b1 = c.B1; _b2 = c.B2; _bursts = _b0.Speed > 0.05f || _b1.Speed > 0.05f || _b2.Speed > 0.05f;

            _mesoLow = c.MesoLow * show; const float lowRadius = 2700f; _lowInvR2 = 1f / (lowRadius * lowRadius); _coreInvL = 1f / MathF.Max(300f, s.CoreHalfLength); _coreInvW = 1f / MathF.Max(200f, s.CoreHalfWidth); _peakRain = s.PeakRain * show; _peakHail = s.PeakHail * show; _hailSize = s.MaxHailSize;
            // Largest hail falls beside the updraft on its forward-left side, at the rear inflow-side corner of the core.
            Vec2 n = new Vec2(-a.Y, a.X), hail = s.CoreOffset - a * (0.42f * s.CoreHalfLength) - n * (0.22f * s.CoreHalfWidth); _hailX = Cx + hail.X; _hailZ = Cz + hail.Y; float rh = 0.30f * s.CoreHalfLength; _hailInvR2 = 1f / MathF.Max(250000f, rh * rh);

            // The hook leaves the rear end of the core and spirals in, counter-clockwise, to just outside the low-level centre.
            Vec2 neck = s.CoreOffset - a * (0.86f * s.CoreHalfLength) + n * (0.10f * s.CoreHalfWidth) - s.MesoOffset; _neckR = MathF.Max(1500f, neck.Length); Vec2 nd = neck.SqrLength > 1f ? neck.Normalized : new Vec2(0f, 1f); _neckX = nd.X; _neckZ = nd.Y; _tipR = MathF.Min(0.9f * _neckR, 250f + 0.85f * rm); _hook = s.HookStrength * show; _hookWrap = MathF.Max(0.6f, s.HookWrap); _hookWidth = 360f + 0.10f * rm;
            double spin = s.MesoPhase * 0.62; _spinCos = (float)Math.Cos(spin); _spinSin = (float)Math.Sin(spin); _streakDrift = (float)(time * 7.0 % 65536.0); _streakTime = (float)(time * 0.028 % 4096.0); _dryness = s.Mode == StormMode.HighPrecipitation ? 0.1f : 0.5f;

            _wallX = Cx + s.WallCloudOffset.X; _wallZ = Cz + s.WallCloudOffset.Y; float rw = MathF.Max(100f, s.WallCloudRadius); _wallInvR2 = 1f / (rw * rw); _wallDepth = s.WallCloudDepth; _wallOpacity = s.WallCloudOpacity; _anvilX = Cx + s.AnvilOffset.X; _anvilZ = Cz + s.AnvilOffset.Y; float ra = MathF.Max(1000f, s.AnvilRadius); _anvilInvR2 = 1f / (ra * ra); _anvilDepth = MathF.Max(200f, s.AnvilDepth); _show = show;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] static float Smooth01(float t) { t = t < 0f ? 0f : t > 1f ? 1f : t; return t * t * (3f - 2f * t); }

        /// <summary>Adds this storm's wind. Cost is a few square roots; everything else is polynomial.</summary>
        public readonly void AddFlow(ref FlowSum f, float x, float z, in Altitude alt, out CellPlace p)
        {
            p = default; float dx = x - Cx, dz = z - Cz, d2 = dx * dx + dz * dz; if (d2 > Reach2) return; float win = d2 > Window2 ? 1f - Smooth01((d2 - Window2) * InvWindow) : 1f; p.Inside = true; p.Window = win;
            float above = alt.H - _base; if (above > 0f) { dx -= _tiltX * above; dz -= _tiltZ * above; d2 = dx * dx + dz * dz; } else above = 0f;

            // Inflow: a sink whose speed peaks at the updraft edge and dies out over about 10 km, stronger on the side the moist air comes from.
            if (alt.Inflow > 0f)
            {
                float q = d2 * _sinkInvR2, side = 0.64f + 0.36f * (dx * _fromX + dz * _fromZ) * _sinkInvR / MathF.Sqrt(q + 0.15f), g = _sinkGain * side * win * alt.Inflow / ((1f + q) * (1f + q * 0.055f)); f.InflowX -= dx * g; f.InflowZ -= dz * g;
            }

            // Mesocyclone: smooth Rankine-like swirl, zero on its axis.
            float mx = x - Mx - _tiltX * above, mz = z - Mz - _tiltZ * above, m2 = mx * mx + mz * mz, spin = _mesoGain * alt.Rotation * win / (1f + m2 * _mesoInvR2); f.SharedX -= mz * spin; f.SharedZ += mx * spin; p.Mx = mx; p.Mz = mz;
            float r = MathF.Sqrt(m2 + 1f); p.R = r;

            if (alt.Outflow > 0f)
            {
                // Rear-flank downdraft air behind the curved gust front.
                if (_rear > 0f && m2 < _rearReach2)
                {
                    float inv = 1f / MathF.Sqrt(m2 + 32400f), ux = mx * inv, uz = mz * inv, trail = ux * _trailX + uz * _trailZ, wake = ux * _wakeX + uz * _wakeZ, soft = ux * _softX + uz * _softZ; if (trail < 0f) trail = 0f; if (wake < 0f) wake = 0f; if (soft < 0f) soft = 0f;
                    // Sharp where it meets the inflow, kilometres wide on the far side where it just mixes away.
                    float inside = _front * (1f - _notch * (ux * _notchX + uz * _notchZ)) + _trail * trail * trail + _wake * wake * wake - r, width = 150f + 0.045f * r + 2900f * soft * soft, mask = Smooth01(0.5f + 0.5f * inside / width);
                    if (mask > 0f)
                    {
                        if (r > RearFull) mask *= 1f - Smooth01((r - RearFull) * (1f / (RearEnd - RearFull))); float w = mask * _rear * alt.Outflow * win, far = r - 0.8f * _front; far = far > 0f ? far * (1f / 5200f) : 0f; float lobe = (inside - 420f) * (1f / 520f), swirl = r / (r + 380f), speed = _rfdSpeed * (0.90f + 0.16f / (1f + lobe * lobe)) / (1f + far * far);
                        float push = 0.55f - 0.30f * soft, vx = speed * (push * _surgeX + swirl * (0.32f * -uz + 0.18f * ux)), vz = speed * (push * _surgeZ + swirl * (0.32f * ux + 0.18f * uz)); // on the far side air turns with the circulation before it surges
                        f.ColdX += w * vx; f.ColdZ += w * vz; f.ColdGust += w * _rfdGust; f.Cooling += w * _rfdCooling * (1f - 0.35f * MathF.Min(1f, far)); f.ColdWeight += w; f.Warm *= 1f - w; float e = 4f * mask * (1f - mask) * _rear * alt.Outflow * win; f.Edge = f.Edge + e - f.Edge * e; p.Rear = w;
                        f.Up += e * 6f * alt.H / (alt.H + 260f) - w * 5.5f * alt.H / (alt.H + 500f);
                    }
                }
                // Forward-flank pool: cool air spreading from the core, drawn back toward the updraft along its inflow-side edge.
                float kx = x - _kx, kz = z - _kz; if (_pool > 0f && kx * kx + kz * kz < _poolReach2)
                {
                    float px = (kx * _ax + kz * _az) * _invA, py = (kz * _ax - kx * _az) * _invB, rho = MathF.Sqrt(px * px + py * py + 1e-4f), side = py / rho, width = 420f + 900f * (side > -0.6f ? (side + 0.6f) * 0.625f : 0f), mask = Smooth01(0.5f + (1f - rho) * _halfB / width);
                    if (mask > 0f)
                    {
                        float w = mask * _pool * alt.Outflow * win, spread = 2f / (1f + rho * rho), draw = (0.5f - py / (1f + py * py)) / (1f + (px + 0.45f) * (px + 0.45f)), al = _poolSpeed * (0.85f * px * _aspect * spread - 0.75f * draw), ac = _poolSpeed * (py > 0f ? 0.50f : 0.80f) * py / MathF.Sqrt(py * py + 0.08f) / (1f + 0.25f * rho * rho);
                        float vx = _poolBaseX + al * _ax - ac * _az, vz = _poolBaseZ + al * _az + ac * _ax; f.ColdX += w * vx; f.ColdZ += w * vz; f.ColdGust += w * _poolGust; f.Cooling += w * _coreCooling * (0.42f + 0.58f * Smooth01((1f - rho) * 1.6f)); f.ColdWeight += w; f.Warm *= 1f - w; float e = 2.4f * mask * (1f - mask) * _pool * alt.Outflow * win; f.Edge = f.Edge + e - f.Edge * e; p.Forward = w;
                        f.Up += e * 3f * alt.H / (alt.H + 260f);
                    }
                }
                if (_bursts) { AddBurst(ref f, _b0, x, z, alt, win); AddBurst(ref f, _b1, x, z, alt, win); AddBurst(ref f, _b2, x, z, alt, win); }
            }

            // Updraft: strongest near the middle of the storm's depth, zero at the ground, leaning with the shear.
            float u = d2 * _updraftInvR2; if (u < 1f && alt.H < _top) { float c = 1f - u, rise = 1.28f * alt.H / (alt.H + 2300f), lid = alt.H > 0.72f * _top ? 1f - Smooth01((alt.H - 0.72f * _top) / (0.28f * _top)) : 1f; f.Up += _updraft * c * c * rise * lid * win; }
        }

        /// <summary>Downburst: a ring of outrushing air whose peak sits at Radius, over sinking air in the middle.</summary>
        static void AddBurst(ref FlowSum f, in DownburstState b, float x, float z, in Altitude alt, float win)
        {
            if (!(b.Speed > 0.05f)) return; float dx = x - b.X, dz = z - b.Z, inv = 1f / b.Radius, q = (dx * dx + dz * dz) * inv * inv; if (q > 9f) return;
            float t = 1f - q * (1f / 9f), g = b.Speed * inv * t * t * 2.3f / (1f + 1.1f * q) * alt.Outflow * win; f.SharedX += dx * g; f.SharedZ += dz * g; f.Up -= b.Speed * 0.6f * t * t / (1f + 2f * q) * alt.H / (alt.H + 400f) * win;
        }

        // ---------------------------------------------------------------- scalars

        /// <summary>Rain (mm/h) and hail at a point. Used for samples, the rain grid and cloud shade. Fine streaks can be left out for area averages.</summary>
        public readonly void AddPrecipitation(float x, float z, float h, bool streaks, ref float rain, ref float hail, ref float hailSize)
        {
            if (_peakRain < 0.05f) return; float dx = x - Cx, dz = z - Cz, d2 = dx * dx + dz * dz; if (d2 > Reach2 || h > _top) return; float win = d2 > Window2 ? 1f - Smooth01((d2 - Window2) * InvWindow) : 1f; if (h > 0.55f * _top) win *= 1f - Smooth01((h - 0.55f * _top) / (0.4f * _top));
            // Falling rain trails behind the level it formed at; near the ground curtains slant by roughly their fall time in the low-level wind.
            float lean = MathF.Min(h, 3000f) * 0.35f, kx = x - _kx - _ax * lean, kz = z - _kz - _az * lean, al = kx * _ax + kz * _az, ac = kz * _ax - kx * _az, px = al * _coreInvL, py = ac * _coreInvW; float over = h > 2500f ? 0.45f * Smooth01((h - 2500f) / 3500f) : 0f; if (py < 0f) py *= 1f - over; // echo overhang above the inflow
            float qx = px > 0f ? px * 0.70f : px, qy = py > 0f ? py * 0.56f : py, rho = MathF.Sqrt(qx * qx + qy * qy + 1e-4f), total = 0f;
            if (rho < 1f)
            {
                float lee = 0.5f + 0.62f * (0.92f * qy + 0.40f * qx) / rho; lee = lee < 0f ? 0f : lee > 1f ? 1f : lee; float soft = 0.10f + 0.70f * lee * lee, core = Smooth01((1f - rho) / soft), hx = (px + 0.32f) * 2f, hy = (py + 0.28f) * 1.7f;
                float body = _peakRain * core * (0.26f + 0.74f / (1f + hx * hx + hy * hy)); if (streaks) body *= Streak(SimNoise.Perlin2((al - _streakDrift) * (1f / 1100f), ac * (1f / 210f), _seed), SimNoise.Perlin2((al - _streakDrift * 1.6f) * (1f / 420f), ac * (1f / 85f), _seed ^ 0x5bd1u)); total += body;
                float hd = ((x - _hailX) * (x - _hailX) + (z - _hailZ) * (z - _hailZ)) * _hailInvR2; if (hd < 4f && _peakHail > 0.05f) { float g = 1f - hd * 0.25f; g *= g * core; float pulse = streaks ? Streak(SimNoise.Perlin2(x * (1f / 700f) + _streakTime, z * (1f / 700f), _seed ^ 0x77e1u), 0f) : 1f; hail += _peakHail * g * g * win * pulse; hailSize = MathF.Max(hailSize, _hailSize * (0.35f + 0.65f * g) * Smooth01(g * 12f) * win); }
            }
            if (_hook > 0.01f)
            {
                float mx = x - Mx, mz = z - Mz, m2 = mx * mx + mz * mz, reach = _neckR + 3f * _hookWidth; if (m2 < reach * reach && m2 > 10000f)
                {
                    float r = MathF.Sqrt(m2), angle = MathF.Atan2(_neckX * mz - _neckZ * mx, _neckX * mx + _neckZ * mz); if (angle < -0.8f) angle += MathX.TwoPi; float u = angle / _hookWrap, c = 1f - (u < 0f ? 0f : u > 1f ? 1f : u), ridge = _tipR + (_neckR - _tipR) * c * c, wide = _hookWidth * (0.72f + 0.75f * c), s = (r - ridge) / wide;
                    if (s > -2f && s < 2f)
                    {
                        float across = 1f - 0.25f * s * s, fade = Smooth01((u + 0.12f) * 4.5f) * (1f - Smooth01((u - 0.74f) * 3.8f)), body = _peakRain * 0.62f * _hook * across * across * fade * (0.55f + 0.45f * c);
                        if (streaks && body > 0f)
                        {
                            float nx = (mx * _spinCos + mz * _spinSin) / r, nz = (mz * _spinCos - mx * _spinSin) / r; // turns with the mesocyclone
                            body *= Streak(SimNoise.Perlin3(nx * 2.3f, nz * 2.3f, r * (1f / 230f) + _streakTime, _seed ^ 0x1c3u), SimNoise.Perlin3(nx * 6f, nz * 6f, r * (1f / 90f) - _streakTime * 2f, _seed ^ 0x9d7u));
                        }
                        total += body;
                    }
                }
            }
            rain += total * win;
        }
        /// <summary>Two noise values in about [-1, 1] turned into a positive multiplier with mean near 1.</summary>
        static float Streak(float broad, float fine) { float v = 1f + 0.85f * broad + 0.55f * fine; return v < 0.12f ? 0.12f : v; }

        /// <summary>Pressure change at height h, Pa: positive is a fall under the mesocyclone, negative the weight of cold air.</summary>
        public readonly float PressureDrop(in CellPlace p, float cooling, in Altitude alt)
        {
            float low = _mesoLow / (1f + p.R * p.R * _lowInvR2) * p.Window; float high = 19f * cooling * alt.Outflow * (p.Rear + p.Forward - p.Rear * p.Forward); return low - high;
        }
        /// <summary>
        /// Moisture of this storm's cold air: how far its dew point lies below the inflow's (it came down from drier levels) and how close to saturation it may get at most.
        /// Core air is chilled by rain until it is nearly saturated; rear-flank air is drier, and the less it was cooled the drier it is.
        /// </summary>
        public readonly void AddHumidity(in CellPlace p, ref float loss, ref float spread, ref float weight) { loss += p.Rear * (0.9f + 1.8f * _dryness) + p.Forward * 0.6f; spread += p.Rear * 2.5f + p.Forward * 1.2f; weight += p.Rear + p.Forward; }

        /// <summary>Condensed water, g/m3: updraft tower, rain-cooled wall cloud, anvil.</summary>
        public readonly float CloudWater(float x, float z, float h)
        {
            float above = MathF.Max(0f, h - _base), dx = x - Cx - _tiltX * above, dz = z - Cz - _tiltZ * above, q = (dx * dx + dz * dz) * _updraftInvR2 * 0.62f, water = 0f;
            if (q < 1f && h > _base - 40f && h < _top) { float c = 1f - q; water += c * (0.5f + 3.2f * Smooth01(above / 5000f)) * Smooth01((h - _base + 40f) / 160f) * (1f - Smooth01((h - 0.85f * _top) / (0.15f * _top))); }
            if (_wallOpacity > 0.01f && h < _base + 100f) { float wx = x - _wallX, wz = z - _wallZ, w = (wx * wx + wz * wz) * _wallInvR2; if (w < 1f) { float floor = _base - _wallDepth * (1f - w); water = MathF.Max(water, 0.8f * _wallOpacity * Smooth01((h - floor + 30f) / 90f) * Smooth01((1f - w) * 4f)); } }
            float low = _top - _anvilDepth; if (h > low - 200f && h < _top + 200f) { float ax = x - _anvilX, az = z - _anvilZ, a = (ax * ax + az * az) * _anvilInvR2; if (a < 1f) water += 0.25f * Smooth01((1f - a) * 3f) * Smooth01((h - low + 200f) / 400f) * (1f - Smooth01((h - _top + 200f) / 400f)); }
            return water * _show;
        }
        /// <summary>Optical blocking by this storm's cloud where a ray or the zenith passes height h, 0..1. Broad on purpose: used for light, not for drawing.</summary>
        public readonly float CloudBlock(float x, float z, float h)
        {
            float above = MathF.Max(0f, h - _base), dx = x - Cx - _tiltX * above, dz = z - Cz - _tiltZ * above, q = (dx * dx + dz * dz) * _updraftInvR2 * 0.34f, block = 0f; if (h >= _base && h <= _top && q < 1f) block = Smooth01((1f - q) * 1.6f);
            float low = _top - _anvilDepth; if (h >= low - 300f && h <= _top + 300f) { float ax = x - _anvilX, az = z - _anvilZ, a = (ax * ax + az * az) * _anvilInvR2; if (a < 1f) block = MathF.Max(block, 0.72f * Smooth01((1f - a) * 1.8f)); }
            return block * _show;
        }
        public readonly float Base => _base; public readonly float AnvilHeight => _top - 0.5f * _anvilDepth; public readonly float LowestCloud => _base - _wallDepth - 30f;
    }
}
