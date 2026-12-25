using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One turning antenna. For every ray the air is sampled inside each gate's real volume (beam wide, one gate deep) and handed to the
    /// <see cref="RadarReceiver"/>. Nothing here looks up a storm: cells and vortices only decide where samples are spent.
    ///
    /// Cost control: each tick may use a fixed number of atmosphere samples. Rays through the storm need more than their share, so the processor
    /// falls a few seconds behind there and catches up in clear air. Air moves less than a quarter of a gate in that time.
    /// </summary>
    internal sealed class RadarSweeper
    {
        const int StormPoints = 3, VortexPoints = 12, PatternSize = 64;
        /// <summary>Weather echo below this (linear Z, about -5 dBZ) does not earn fine sampling.</summary>
        const float QuietEcho = 0.3f;
        /// <summary>Above this nothing returns a pulse, m.</summary>
        const float EchoCeiling = 18000f;
        /// <summary>Echo that changes by less than this between neighbouring looks is smooth enough to interpolate, dB.</summary>
        const float SmoothEcho = 1.2f;
        // ---- coarse look layout: wind east, up, north; unresolved gusts; weather echo, the same in dBZ, its change since the last look here, and its
        // correlation; two-way rain loss in the block and up to it, dB
        const int CU = 0, CY = 1, CN = 2, CTurb = 3, CEcho = 4, CDbz = 5, CDrift = 6, CRho = 7, CFade = 8, CLoss = 9, Stride = 10;

        public readonly RadarSiteDef Def; public readonly int Rays, Gates; public readonly RadarReceiver Receiver;
        /// <summary>Atmosphere samples allowed per tick.</summary>
        public readonly int Budget;
        readonly SimContext _ctx; readonly float _sigmaAz, _sigmaEl; readonly uint _seed;
        readonly float[] _patternAz = new float[PatternSize], _patternEl = new float[PatternSize], _patternR = new float[PatternSize];
        // ---- blocks: stretches of a ray that share one coarse look, 1 km near the dish and longer far away. _from has one entry more than there are blocks.
        readonly int _blocks; readonly int[] _from, _mid;
        // ---- ground under every ray and block, and the launch angle that clears it. Filled the first time the dish looks that way.
        readonly float[] _terrain, _horizon;
        // ---- geometry of the current tilt
        readonly float[] _range, _rise, _ground, _sinE, _cosE; float _tilt = float.NaN; Vec3 _antenna;
        // ---- the sweep in progress
        public RadarScan Scan { get; private set; } public int TiltIndex { get; private set; } public int Ray { get; private set; }
        /// <summary>The sweep so far as packed rays: everything, and only the blocks near weather.</summary>
        public readonly RadarPacker Whole = new RadarPacker(), Storm = new RadarPacker();
        int _stage, _block; bool _aimed; double _late; float _rollE = 0f, _rollN = 1f; readonly float[] _coarse; readonly byte[] _found, _level, _hot; float _sinA, _cosA; uint _raySeed;
        readonly StormCellState[] _cells = new StormCellState[16]; readonly VortexState[] _vortices = new VortexState[32];
        /// <summary>Atmosphere samples taken so far in this sweep, for tuning.</summary>
        public int SamplesUsed { get; private set; }

        public bool Active => Scan != null;
        public bool SamplingDone => Scan != null && Ray >= Rays;
        public Vec3 Antenna => _antenna;

        public RadarSweeper(RadarSiteDef def, int rays, int gates, SimContext ctx)
        {
            Def = def; Rays = rays; Gates = gates; _ctx = ctx;
            // Two-way Gaussian pattern of a dish with one-way half-power width w has sigma = w / (4 sqrt(ln 2)) = 0.30 w. The dish also turns
            // while it listens, which spreads the azimuth by one ray.
            float w = def.BeamWidth * MathX.Deg2Rad, dwell = MathX.TwoPi / rays; _sigmaEl = 0.3003f * w; _sigmaAz = MathF.Sqrt(_sigmaEl * _sigmaEl + dwell * dwell / 12f);
            _range = new float[gates]; _rise = new float[gates]; _ground = new float[gates]; _sinE = new float[gates]; _cosE = new float[gates]; for (int g = 0; g < gates; g++) _range[g] = (0.5f + FirstGateIndex(def) + g) * def.GateSpacing;
            Receiver = new RadarReceiver(def, rays, gates, _range);

            var from = new List<int>(); for (int g = 0; g < gates; g += Math.Max(1, (int)MathF.Round(MathF.Max(4f * def.GateSpacing, MathX.Clamp(0.04f * _range[g], 500f, 5000f)) / def.GateSpacing))) from.Add(g);
            _blocks = from.Count; from.Add(gates); _from = from.ToArray(); _mid = new int[_blocks]; for (int b = 0; b < _blocks; b++) _mid[b] = (_from[b] + _from[b + 1] - 1) / 2;
            _coarse = new float[_blocks * Stride]; _found = new byte[_blocks]; _level = new byte[_blocks]; _hot = new byte[_blocks]; _terrain = new float[rays * _blocks]; _horizon = new float[rays * _blocks];
            // Half the looks plus a generous share of storm gates, for each ray the dish passes in a tick.
            Budget = MathX.Clamp((int)(rays / MathF.Max(1f, def.SecondsPerTilt * SimConstants.TickRate) * (0.5f * _blocks + 0.3f * MathF.Min(gates, 400f))), 24, 240);
            _seed = SimRandom.Combine((uint)(ctx.Scenario.Seed ^ (ctx.Scenario.Seed >> 32)), 0x52414400u + (uint)def.Id);

            // Points of a three-dimensional low-discrepancy sequence (Roberts' R3). Any run of consecutive points covers the volume evenly, so a
            // gate may start anywhere in the table, and starting at a hashed place turns under-sampling into fine grain instead of banding.
            double p1 = 0.8191725133961645, p2 = p1 * p1, p3 = p2 * p1;
            for (int i = 0; i < PatternSize; i++)
            {
                double x = 0.5 + p1 * (i + 1), y = 0.5 + p2 * (i + 1), z = 0.5 + p3 * (i + 1);
                _patternAz[i] = MathX.Clamp(RadarReceiver.InverseNormal((float)(x - Math.Floor(x))), -2.2f, 2.2f); _patternEl[i] = MathX.Clamp(RadarReceiver.InverseNormal((float)(y - Math.Floor(y))), -2.2f, 2.2f); _patternR[i] = (float)(z - Math.Floor(z)) - 0.5f;
            }
            Place(def.Position);
        }

        /// <summary>The first kilometre or so is lost while the transmitter is still ringing.</summary>
        public static int FirstGateIndex(RadarSiteDef def) => (int)MathF.Ceiling((def.Mobile ? 150f : 1000f) / def.GateSpacing);

        /// <summary>Puts the antenna at a position. Heights below the terrain snap to it.</summary>
        public void Place(in Vec3 position)
        {
            float ground = Height(position.X, position.Z, position.Y); _antenna = new Vec3(position.X, MathF.Max(position.Y, ground) + Def.AntennaHeight, position.Z); for (int i = 0; i < _terrain.Length; i++) _terrain[i] = float.NaN;
        }
        float Height(float x, float z, float fallback) { if (_ctx.Terrain == null) return fallback; float h = _ctx.Terrain.Height(x, z); return MathF.Abs(h) < 1e5f ? h : fallback; }

        // ---------------------------------------------------------------- sweeps

        /// <summary>Starts a sweep whose arrays are rented from the site's history.</summary>
        public void Begin(int index, int tiltIndex, double start, RadarHistory arrays)
        {
            TiltIndex = tiltIndex; float tilt = Def.Tilts[tiltIndex]; SetTilt(tilt);
            Scan = new RadarScan
            {
                SiteId = Def.Id, Index = index, Tilt = tilt, StartTime = start, EndTime = start + Def.SecondsPerTilt, Rays = Rays, Gates = Gates, GateSpacing = Def.GateSpacing, FirstGate = _range[0],
                Reflectivity = arrays.Rent(), Velocity = arrays.Rent(), Correlation = arrays.Rent(), Width = arrays.Rent()
            };
            Ray = 0; _stage = 0; _block = 0; _aimed = false; SamplesUsed = 0; Whole.Clear(); Storm.Clear(); Array.Clear(_hot, 0, _hot.Length);
            Vec3 w = _ctx.Weather.SampleWind(new Vec3(_antenna.X, _antenna.Y + 250f, _antenna.Z), 250f, Math.Max(0.0, start)); float speed = w.XZ.Length; if (speed > 0.5f && w.IsFinite) { _rollE = w.X / speed; _rollN = w.Z / speed; } else { _rollE = 0f; _rollN = 1f; }
        }
        /// <summary>Hands the finished sweep over to the caller.</summary>
        public RadarScan Detach() { var s = Scan; Scan = null; return s; }

        void SetTilt(float tilt)
        {
            if (tilt == _tilt) return; _tilt = tilt;
            for (int g = 0; g < Gates; g++)
            {
                float r = _range[g]; _rise[g] = RadarGeometry.Rise(tilt, r); _ground[g] = RadarGeometry.GroundRange(tilt, r);
                // local elevation of the beam grows slowly with range because the ground curves away beneath it
                float e = tilt * MathX.Deg2Rad + (float)(_ground[g] / RadarGeometry.EffectiveEarthRadius); _sinE[g] = MathF.Sin(e); _cosE[g] = MathF.Cos(e);
            }
        }

        /// <summary>Processes rays the beam has already passed, up to the budget. Returns samples used.</summary>
        public int Work(double now, int budget)
        {
            int used = 0; if (Scan == null) return 0;
            while (used < budget && Ray < Rays && Scan.RayTime(Ray) <= now)
            {
                _late = Math.Min(now - Scan.RayTime(Ray), now - Scan.EndTime + 6.0); // a sweep whose time is already over has six seconds before it counts as late
                if (!_aimed) Aim();
                if (_stage == 0)
                {
                    while (_block < _blocks && used < budget) { used += Coarse(_block, now); _block++; }
                    if (_block < _blocks) break; Classify(now); _stage = 1; _block = 0;
                }
                while (_block < _blocks && used < budget) { used += Resolve(_block, now); _block++; }
                if (_block < _blocks) break;
                Pack(); Ray++; _stage = 0; _block = 0; _aimed = false;
            }
            SamplesUsed += used; return used;
        }

        void Aim()
        {
            float az = RadarGeometry.RayAzimuth(Rays, Ray); _sinA = MathF.Sin(az); _cosA = MathF.Cos(az); _raySeed = SimRandom.Combine(SimRandom.Combine(_seed, (uint)Scan.Index), (uint)Ray); _aimed = true;
            int row = Ray * _blocks; if (!float.IsNaN(_terrain[row])) return;
            // Launch angle needed to clear the ground up to the previous block. Higher ground nearer the radar hides what lies behind it.
            float horizon = -1f;
            for (int b = 0; b < _blocks; b++)
            {
                if (b > 0) { float s = _range[_mid[b - 1]]; horizon = MathF.Max(horizon, (_terrain[row + b - 1] - _antenna.Y) / s - (float)(s / (2.0 * RadarGeometry.EffectiveEarthRadius))); }
                float r = _range[_mid[b]]; _terrain[row + b] = Height(_antenna.X + r * _sinA, _antenna.Z + r * _cosA, 0f); _horizon[row + b] = horizon;
            }
        }

        void Pack()
        {
            var codes = Receiver.Codes; Whole.AppendRay(codes, Gates);
            for (int b = 0; b < _blocks; b++) if (_level[b] == 0) for (int p = 0; p < RadarCodec.Products; p++) Array.Clear(codes, p * Gates + _from[b], _from[b + 1] - _from[b]);
            Storm.AppendRay(codes, Gates);
        }

        // ---------------------------------------------------------------- pass 1: coarse looks

        /// <summary>Neighbouring rays are a few hundred metres apart but looks along a ray at least a kilometre, so each ray refreshes every other look and borrows the rest from the ray before.</summary>
        int Coarse(int b, double at)
        {
            if (Ray > 0 && ((b + Ray) & 1) != 0) return 0;
            int c = b * Stride, g = _mid[b]; float s = _ground[g], y = _antenna.Y + _rise[g], agl = y - _terrain[Ray * _blocks + b]; _found[b] = 0;
            if (agl > EchoCeiling) { for (int i = 0; i < Stride; i++) _coarse[c + i] = 0f; _coarse[c + CDbz] = -40f; _coarse[c + CRho] = 1f; return 0; }
            var a = _ctx.Weather.SampleAtmosphere(new Vec3(_antenna.X + s * _sinA, y, _antenna.Z + s * _cosA), MathF.Max(1f, agl), at); Vec3 w = a.Wind.IsFinite ? a.Wind : Vec3.Zero;
            float zr = RadarScattering.Rain(a.RainRate), zh = RadarScattering.Hail(a.HailRate, a.HailSize), zd = RadarScattering.Debris(a.DebrisLoad), zs = RadarScattering.Dust(a.Dust) + RadarScattering.Cloud(a.CloudWater), echo = zr + zh + zd + zs; if (!(echo >= 0f)) echo = 0f;
            _coarse[c + CU] = w.X; _coarse[c + CY] = w.Y; _coarse[c + CN] = w.Z; _coarse[c + CTurb] = a.Turbulence >= 0f ? a.Turbulence : 0f; float dbz = MathF.Max(-40f, RadarScattering.ToDbz(MathF.Max(1e-4f, echo))); _coarse[c + CDrift] = Ray > 1 ? MathF.Abs(dbz - _coarse[c + CDbz]) : 0f; _coarse[c + CDbz] = dbz; _coarse[c + CEcho] = echo; _coarse[c + CFade] = Def.Mobile ? RadarScattering.ShortWaveAttenuation(a.RainRate) * (_from[b + 1] - _from[b]) * Def.GateSpacing * 1e-3f : 0f;
            _coarse[c + CRho] = echo > 1e-6f ? (zr * RadarScattering.RainCorrelation + zh * RadarScattering.HailCorrelation(a.HailSize) + zd * RadarScattering.DebrisCorrelation(a.DebrisLoad) + zs * RadarScattering.DustCorrelation) / echo : RadarScattering.RainCorrelation;
            _found[b] = a.DominantVortex != 0 && a.VortexSpeed > 7f || a.PressureDeficit > 700f ? (byte)2 : echo > QuietEcho || a.DominantVortex != 0 && a.VortexSpeed > 2f ? (byte)1 : (byte)0; return 1;
        }

        /// <summary>Decides how finely each block deserves to be sampled.</summary>
        void Classify(double at)
        {
            // Edges: a block next to one with echo, and one beside a block where the previous ray found echo between the looks. Broad even rain is as
            // well served by interpolation, so echo earns fine sampling only where it changes.
            for (int b = 0; b < _blocks; b++)
            {
                int l = _found[b], c = b * Stride, p = Math.Max(0, b - 1), n = Math.Min(_blocks - 1, b + 1);
                if (l == 1) { float d = _coarse[c + CDbz]; if (_coarse[c + CDrift] < SmoothEcho && MathF.Abs(_coarse[p * Stride + CDbz] - d) < SmoothEcho && MathF.Abs(_coarse[n * Stride + CDbz] - d) < SmoothEcho) l = 0; }
                else if (l == 0 && (_found[p] != 0 || _found[n] != 0 || _hot[b] != 0 || _hot[p] != 0 || _hot[n] != 0)) l = 1;
                _level[b] = (byte)l; _coarse[c + CLoss] = b > 0 ? _coarse[p * Stride + CLoss] + _coarse[p * Stride + CFade] : 0f;
            }
            // A strong change of wind between neighbouring looks means something small is hiding between them.
            for (int b = 1; b < _blocks; b++)
            {
                int c = b * Stride, q = c - Stride; float du = _coarse[c + CU] - _coarse[q + CU], dn = _coarse[c + CN] - _coarse[q + CN], d2 = du * du + dn * dn; if (d2 < 36f) continue;
                byte l = d2 > 196f ? (byte)2 : (byte)1; if (_level[b] < l) _level[b] = l; if (_level[b - 1] < l) _level[b - 1] = l;
            }
            // Sampling hints only. A tornado can be narrower than the gap between looks; without this a dry one could slip through unsampled.
            if (_ctx.Vortices != null)
            {
                int n = _ctx.Vortices.GetVortices(at, _vortices);
                for (int i = 0; i < n; i++)
                {
                    ref VortexState v = ref _vortices[i]; if (v.NodeCount <= 0 || v.Nodes == null || v.Vmax < 8f) continue; Vec2 d = v.Foot.XZ - _antenna.XZ; float along = d.X * _sinA + d.Y * _cosA; if (!(along > -3000f)) continue;
                    float beam = _antenna.Y + RadarGeometry.Rise(_tilt, MathF.Max(0f, along)); int k = 0; while (k < v.NodeCount - 1 && v.Nodes[k].Position.Y < beam) k++;
                    d = v.Nodes[k].Position.XZ - _antenna.XZ; float reach = MathX.Clamp(4f * v.Nodes[k].CoreRadius + 400f, 600f, 2500f); Mark(d, reach, 2); Mark(d, reach + 1000f, 1);
                }
            }
            int cells = _ctx.Weather.GetCells(at, _cells); for (int i = 0; i < cells; i++) if (_cells[i].MesoVmax > 8f) Mark(_cells[i].MesoCenter - _antenna.XZ, 1.6f * _cells[i].MesoRadius, 1);
            Array.Clear(_hot, 0, _hot.Length);
        }

        void Mark(Vec2 offset, float radius, byte level)
        {
            if (!(radius > 0f)) return; float along = offset.X * _sinA + offset.Y * _cosA, across = offset.X * _cosA - offset.Y * _sinA; if (!(MathF.Abs(across) < radius) || along <= -radius) return;
            float half = MathF.Sqrt(radius * radius - across * across), edge = 0.5f * Def.GateSpacing; for (int b = 0; b < _blocks; b++) if (_level[b] < level && _range[_from[b + 1] - 1] + edge > along - half && _range[_from[b]] - edge < along + half) _level[b] = level;
        }

        // ---------------------------------------------------------------- pass 2: the gates

        int Resolve(int b, double at)
        {
            int c = b * Stride, first = _from[b], last = _from[b + 1], mid = _mid[b], bp = Math.Max(0, b - 1), bn = Math.Min(_blocks - 1, b + 1), p = bp * Stride, n = bn * Stride, row = Ray * _blocks;
            // Insects and dust gather where air runs together, which is what draws the thin line along a gust front.
            float converge = (Radial(p, first) - Radial(n, first)) / MathF.Max(Def.GateSpacing, _range[_mid[bn]] - _range[_mid[bp]]), gather = 1f + 14f * MathX.Saturate(converge * 80f);
            float loss = Def.Mobile ? RadarScattering.FromDbz(-_coarse[c + CLoss] - 0.5f * _coarse[c + CFade]) : 1f, horizon = _horizon[row + b], tilt = _tilt * MathX.Deg2Rad; int used = 0, points = _level[b] == 0 ? 0 : Points(_level[b], _range[first]); bool hot = false;
            for (int g = first; g < last; g++)
            {
                int near = g < mid ? bp : bn, o = near * Stride; float f = near != b ? (g - mid) / (float)(_mid[near] - mid) : 0f, ground = MathX.Lerp(_terrain[row + b], _terrain[row + near], f), s = _ground[g], y = _antenna.Y + _rise[g];
                float x = _antenna.X + s * _sinA, z = _antenna.Z + s * _cosA, agl = y - ground; uint h = SimRandom.Combine(_raySeed, (uint)g);
                if (points == 0)
                {
                    // share of the beam that clears both the ground here and the hills on the way
                    float seen = MathX.SmoothStep(-2f, 2f, MathF.Min(tilt - horizon, agl / _range[g]) / _sigmaEl), echo = MathX.Lerp(_coarse[c + CEcho], _coarse[o + CEcho], f), clear = agl > 0f && seen > 0.02f ? ClearAir(x, z, agl, echo, h) * gather * seen : 0f; echo *= seen;
                    float total = echo + clear, gust = _coarse[c + CTurb]; if (!(total > 1e-9f)) { Receiver.Clear(Scan, Ray, g); continue; }
                    Receiver.Measure(Scan, Ray, g, total * loss, MathX.Lerp(Radial(c, g), Radial(o, g), f), gust * gust, (echo * _coarse[c + CRho] + clear * RadarScattering.InsectCorrelation) / total, h); continue;
                }
                // Points follow the antenna pattern, so equal weights integrate over the beam. Points in the ground or behind the horizon return
                // nothing but still count: a half-hidden beam really does read low.
                float air = agl > 0f ? ClearAir(x, z, agl, _coarse[c + CEcho], h) * gather : 0f, sum = 0f, sv = 0f, svv = 0f, sr = 0f, weather = 0f; int start = (int)(h >> 26);
                for (int j = 0; j < points; j++)
                {
                    int q = (start + j) & (PatternSize - 1); float de = _patternEl[q] * _sigmaEl; if (tilt + de < horizon) continue;
                    float da = _patternAz[q] * _sigmaAz, dr = _patternR[q] * Def.GateSpacing, dist = s + dr * _cosE[g], py = y + dr * _sinE[g] + _range[g] * de; float above = py - ground; if (above <= 0f) continue;
                    float dx = _sinA + _cosA * da, dz = _cosA - _sinA * da; var a = _ctx.Weather.SampleAtmosphere(new Vec3(_antenna.X + dist * dx, py, _antenna.Z + dist * dz), above, at);
                    float zr = RadarScattering.Rain(a.RainRate), zh = RadarScattering.Hail(a.HailRate, a.HailSize), zd = RadarScattering.Debris(a.DebrisLoad), zs = RadarScattering.Dust(a.Dust) + RadarScattering.Cloud(a.CloudWater);
                    float zw = zr + zh + zd + zs, zt = zw + air, v = (a.Wind.X * dx + a.Wind.Z * dz) * _cosE[g] + a.Wind.Y * _sinE[g]; if (!(zt > 0f) || !(zt < 1e12f) || !(MathF.Abs(v) < 400f)) continue;
                    // what falls faster than the air drags the measured speed with it; only noticeable at steep tilts
                    if (_sinE[g] > 0.03f && zw > 0.1f) v -= (zr * RadarScattering.RainFallSpeed(zr) + zh * RadarScattering.HailFallSpeed(0.65f * a.HailSize)) / zt * _sinE[g];
                    sum += zt; sv += zt * v; svv += zt * (v * v + a.Turbulence * a.Turbulence); weather = MathF.Max(weather, zw);
                    sr += zr * RadarScattering.RainCorrelation + zh * RadarScattering.HailCorrelation(a.HailSize) + zd * RadarScattering.DebrisCorrelation(a.DebrisLoad) + zs * RadarScattering.DustCorrelation + air * RadarScattering.InsectCorrelation;
                }
                used += points; if (weather > QuietEcho) hot = true;
                if (sum > 1e-9f) { float v = sv / sum; Receiver.Measure(Scan, Ray, g, sum / points * loss, v, MathF.Max(0f, svv / sum - v * v), sr / sum, h); } else Receiver.Clear(Scan, Ray, g);
            }
            _hot[b] = hot && _found[b] == 0 ? (byte)1 : (byte)0; return used;
        }

        /// <summary>Samples per gate. A small gate close to the dish covers so little air that a few points already resolve it.</summary>
        int Points(int level, float range)
        {
            float size = MathF.Max(range * Def.BeamWidth * MathX.Deg2Rad, Def.GateSpacing); int n = level == 1 ? (size < 90f ? 1 : size < 170f ? 2 : StormPoints) : (size < 60f ? 4 : size < 130f ? 8 : VortexPoints);
            // when the dish is far ahead, a grainier picture now beats a finer one later
            return _late > 7.0 ? Math.Max(1, n / 3) : _late > 5.0 ? Math.Max(1, n * 2 / 3) : n;
        }

        float Radial(int c, int g) => (_coarse[c + CU] * _sinA + _coarse[c + CN] * _cosA) * _cosE[g] + _coarse[c + CY] * _sinE[g];

        /// <summary>
        /// Insects in the lowest few hundred metres: up to about 15 dBZ of patchy return on a warm evening, washed out by rain. They gather in the
        /// rising lanes of boundary-layer rolls, which run along the wind a few kilometres apart. This is why the scope shows inflow within some
        /// 30 km of the radar where nothing is falling, and why low correlation alone never proves debris.
        /// </summary>
        float ClearAir(float x, float z, float agl, float weatherEcho, uint h)
        {
            if (agl > 2000f) return 0f; x -= _antenna.X; z -= _antenna.Z; float along = x * _rollE + z * _rollN, across = x * _rollN - z * _rollE;
            float patch = SimNoise.Perlin2(along * (1f / 9000f), across * (1f / 2100f), _seed) + 0.7f * SimNoise.Perlin2(x * (1f / 1300f), z * (1f / 1300f), _seed + 17u);
            return MathF.Exp(1.1f + 1.7f * patch + 0.25f * Receiver.Normal(h >> 5) - agl * (1f / 400f)) / (1f + weatherEcho * 0.002f);
        }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            node.Set("active", Scan != null); if (Scan == null) return;
            node.Set("index", Scan.Index).Set("tilt", TiltIndex).Set("start", Scan.StartTime).Set("ray", Ray).Set("stage", _stage).Set("block", _block).Set("samples", SamplesUsed).Set("rollE", _rollE).Set("rollN", _rollN).Set("late", _late);
            node.Set("whole", Convert.ToBase64String(Whole.ToArray())).Set("storm", Convert.ToBase64String(Storm.ToArray())).SetFloats("coarse", _coarse).SetBytes("found", _found).SetBytes("level", _level).SetBytes("hot", _hot).SetBytes("codes", Receiver.Codes);
        }
        public void Load(SaveNode node, RadarHistory arrays)
        {
            Scan = null; if (!node.GetBool("active")) return;
            Begin(node.GetInt("index"), MathX.Clamp(node.GetInt("tilt"), 0, Def.Tilts.Length - 1), node.GetDouble("start"), arrays);
            _rollE = node.GetFloat("rollE"); _rollN = node.GetFloat("rollN", 1f); Ray = MathX.Clamp(node.GetInt("ray"), 0, Rays); _stage = node.GetInt("stage"); _block = MathX.Clamp(node.GetInt("block"), 0, _blocks); SamplesUsed = node.GetInt("samples"); _late = node.GetDouble("late");
            Whole.Restore(RadarHistory.Bytes(node.GetString("whole"))); Storm.Restore(RadarHistory.Bytes(node.GetString("storm"))); Copy(node.GetFloats("coarse"), _coarse); Copy(node.GetBytes("found"), _found); Copy(node.GetBytes("level"), _level); Copy(node.GetBytes("hot"), _hot); byte[] scratch = null;
            RadarHistory.Unpack(Whole.ToArray(), Scan, Ray, Receiver.VelocityStep, ref scratch); Copy(node.GetBytes("codes"), Receiver.Codes);
            if (Ray < Rays && _stage == 1) for (int g = 0; g < _from[_block]; g++) Receiver.Show(Scan, Ray, g);
        }
        static void Copy(Array from, Array to) { if (from != null && from.Length == to.Length) Array.Copy(from, to, to.Length); }
    }
}
