using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Reads one completed sweep the way an operational algorithm does and marks rotation, lofted debris and hail. It sees the sweep's
    /// arrays and nothing else, so it can be wrong: noise, folded speeds, a gust front seen edge-on or a beam that passes over the
    /// rotation all mislead it. Work is spread over ticks by <see cref="Step"/>.
    ///
    /// Rotation: speeds are unfolded by continuity, then the change of radial speed across azimuth is fitted by least squares in a window
    /// of about 1.1 km (Smith and Elmore, 2004). Clusters of strong, statistically firm shear become couplets, measured by the outbound and
    /// inbound extremes either side. Debris: correlation below 0.82 with echo above 30 dBZ beside a couplet. Hail: echo above 56 dBZ.
    /// </summary>
    internal sealed class RadarDetector
    {
        struct Cluster { public int Ray, Gate, Count; public float Peak; public double W, X, Y, XX, YY, XY; }
        const float MinShear = 0.0075f, HailEcho = 56f, DebrisEcho = 30f, DebrisCorrelation = 0.82f, MinRange = 1500f;
        /// <summary>Close to the dish even steady wind changes across azimuth, simply because the beam turns: by crosswind / range. The crosswind itself cannot be seen, so this much is allowed for, m/s.</summary>
        const float Crosswind = 18f; const int MaxClusters = 48;

        readonly RadarSiteDef _def; readonly int _rays, _gates; readonly float[] _v; readonly int[] _half; readonly float[] _range; readonly float _step;
        readonly Cluster[] _rotation = new Cluster[MaxClusters], _hail = new Cluster[MaxClusters]; int _rotations, _hails, _cursor, _stage; float _windE, _windN;
        /// <summary>Stages: a few passes that fit the mean wind, one that unfolds, one that searches.</summary>
        const int FitPasses = 4, Unfolding = FitPasses, Searching = FitPasses + 1, Done = FitPasses + 2;
        public RadarScan Scan { get; private set; }
        public bool Active => Scan != null;
        /// <summary>Calls to Step so far. Repeating them on the same sweep restores the same state, so a save needs only this number.</summary>
        public int Steps { get; private set; }

        public RadarDetector(RadarSiteDef def, int rays, int gates)
        {
            _def = def; _rays = rays; _gates = gates; _v = new float[rays * gates]; _half = new int[gates]; _range = new float[gates]; _step = MathX.TwoPi / rays;
        }

        public void Begin(RadarScan scan)
        {
            Scan = scan; _cursor = 0; _stage = 0; _rotations = _hails = 0; _windE = _windN = 0f; Steps = 0;
            for (int g = 0; g < _gates; g++) { _range[g] = RadarGeometry.GateRange(scan, g); _half[g] = MathX.Clamp((int)MathF.Round(550f / (_range[g] * _step)), 1, 12); }
        }
        public void Cancel() { Scan = null; }

        /// <summary>Processes up to a number of rays. True once the sweep has been read completely.</summary>
        public bool Step(int rays)
        {
            Steps++; if (_stage < FitPasses) { _stage = FitWind(_stage) ? _stage + 1 : Unfolding; return false; }
            while (rays-- > 0 && _stage < Done) { if (_stage == Unfolding) Unfold(_cursor); else Search(_cursor); if (++_cursor >= _rays) { _cursor = 0; _stage++; } }
            return _stage >= Done;
        }

        // ---------------------------------------------------------------- mean wind and unfolding

        /// <summary>Velocity-azimuth display: uniform wind makes radial speed a sine of azimuth. Each pass drops more outliers and unfolds against the fit before. False when there is too little echo to go on.</summary>
        bool FitWind(int pass)
        {
            double ss = 0, sc = 0, cc = 0, bs = 0, bc = 0; int n = 0; float tolerance = 18f - 3f * pass;
            for (int i = 0; i < _rays; i += Math.Max(1, _rays / 180))
            {
                float az = i * _step, s = MathF.Sin(az), c = MathF.Cos(az), fit = _windE * s + _windN * c; double sum = 0; int hits = 0;
                for (int g = 0; g < _gates && _range[g] < 35000f; g += 3)
                {
                    float v = Scan.Velocity[i * _gates + g]; if (float.IsNaN(v) || Scan.Reflectivity[i * _gates + g] > 30f) continue;
                    if (pass > 0) { float d = RadarReceiver.Fold(v - fit, _def.Nyquist); if (MathF.Abs(d) > tolerance) continue; v = fit + d; } sum += v; hits++;
                }
                ss += hits * s * s; sc += hits * s * c; cc += hits * c * c; bs += s * sum; bc += c * sum; n += hits;
            }
            double det = ss * cc - sc * sc; if (n < 60 || det < 1e-3 * n * n) return false;
            _windE = (float)((bs * cc - bc * sc) / det); _windN = (float)((bc * ss - bs * sc) / det); return true;
        }

        void Unfold(int ray)
        {
            int row = ray * _gates, prev = (ray - 1) * _gates, last = -99, have = 0; float az = ray * _step, mean = _windE * MathF.Sin(az) + _windN * MathF.Cos(az), nyq = _def.Nyquist, a0 = 0f, a1 = 0f, a2 = 0f;
            for (int g = 0; g < _gates; g++)
            {
                float v = Scan.Velocity[row + g]; if (float.IsNaN(v)) { _v[row + g] = float.NaN; continue; }
                if (g - last > 4) have = 0; float along = have == 0 ? 0f : have == 1 ? a0 : have == 2 ? 0.5f * (a0 + a1) : (a0 + a1 + a2) * (1f / 3f), across = 0f; int count = 0;
                if (ray > 0) for (int j = Math.Max(0, g - 1); j <= g + 1 && j < _gates; j++) { float u = _v[prev + j]; if (!float.IsNaN(u)) { across += u; count++; } }
                float reference = mean;
                if (have > 0) { reference = along; if (count > 0) { across /= count; if (MathF.Abs(along - across) < 0.8f * nyq) reference = 0.6f * along + 0.4f * across; } } else if (count > 0) reference = across / count;
                float unfolded = reference + RadarReceiver.Fold(v - reference, nyq); _v[row + g] = unfolded;
                // a gate full of conflicting motion is a poor guide to its neighbour
                if (Scan.Width[row + g] < 0.38f * nyq) { a2 = a1; a1 = a0; a0 = unfolded; if (have < 3) have++; last = g; }
            }
        }

        // ---------------------------------------------------------------- features

        void Search(int ray)
        {
            int row = ray * _gates;
            for (int g = 1; g < _gates - 1; g++)
            {
                float z = Scan.Reflectivity[row + g]; if (z > HailEcho - 4f) Hail(ray, g); if (_range[g] < MinRange) continue;
                float centre = _v[row + g]; if (float.IsNaN(centre)) continue; int w = _half[g], n = 0; if (Even(ray, g, w) && (w < 2 || Even(ray, g, (w + 1) / 2))) continue; float ss = 0f, s2 = 0f, sv = 0f, ssv = 0f, vv = 0f;
                for (int k = -w; k <= w; k++)
                {
                    int r = ray + k; bool seam = r < 0 || r >= _rays; if (r < 0) r += _rays; else if (r >= _rays) r -= _rays; int at = r * _gates + g;
                    for (int j = -1; j <= 1; j++)
                    {
                        float v = _v[at + j]; if (float.IsNaN(v)) continue; if (seam) v = centre + RadarReceiver.Fold(v - centre, _def.Nyquist);
                        n++; ss += k; s2 += k * k; sv += v; ssv += k * v; vv += v * v;
                    }
                }
                if (n < 5 || n * 10 < (2 * w + 1) * 18) continue; float sxx = s2 - ss * ss / n; if (sxx < 1e-3f) continue;
                float sxy = ssv - ss * sv / n, slope = sxy / sxx, shear = slope / (_range[g] * _step); if (shear < MinShear + Crosswind / _range[g]) continue;
                // slope over its standard error: scattered speeds in weak echo give large slopes by chance, but not firm ones
                float error = MathF.Max(0f, vv - sv * sv / n - slope * sxy) / ((n - 2) * sxx); if (slope * slope < 14f * error) continue;
                Gather(_rotation, ref _rotations, ray, g, shear, 3200f);
            }
        }

        /// <summary>Cheap look before the fit: speed barely rises from one end of the window to the other. NaN at either end counts as worth checking.</summary>
        bool Even(int ray, int g, int w)
        {
            int a = ray - w, b = ray + w; if (a < 0 || b >= _rays) return false; return _v[b * _gates + g] - _v[a * _gates + g] < 3f;
        }

        void Hail(int ray, int g)
        {
            float sum = 0f; int n = 0;
            for (int k = -1; k <= 1; k++) { int r = ray + k; if (r < 0) r += _rays; else if (r >= _rays) r -= _rays; for (int j = -1; j <= 1; j++) { float z = Scan.Reflectivity[r * _gates + g + j]; if (!float.IsNaN(z)) { sum += z; n++; } } }
            if (n >= 5 && sum / n >= HailEcho) Gather(_hail, ref _hails, ray, g, sum / n, 2600f);
        }

        void Gather(Cluster[] list, ref int count, int ray, int gate, float value, float reach)
        {
            float az = ray * _step, x = _range[gate] * MathF.Sin(az), y = _range[gate] * MathF.Cos(az); int best = -1; float bestD = reach * reach;
            for (int i = 0; i < count; i++) { double dx = list[i].X / list[i].W - x, dy = list[i].Y / list[i].W - y, d = dx * dx + dy * dy; if (d < bestD) { bestD = (float)d; best = i; } }
            if (best < 0)
            {
                if (count == list.Length) { for (int i = 0; i < count; i++) if (list[i].Peak < value && (best < 0 || list[i].Peak < list[best].Peak)) best = i; if (best < 0) return; list[best] = default; } else best = count++;
                list[best] = new Cluster { Ray = ray, Gate = gate, Peak = value };
            }
            ref Cluster c = ref list[best]; if (value > c.Peak) { c.Peak = value; c.Ray = ray; c.Gate = gate; }
            c.Count++; c.W += value; c.X += value * x; c.Y += value * y; c.XX += (double)value * x * x; c.YY += (double)value * y * y; c.XY += (double)value * x * y;
        }

        /// <summary>Turns what was gathered into markers, strongest first within each kind.</summary>
        public void Finish(List<RadarMarker> markers)
        {
            for (int i = 0; i < _rotations; i++) if (Couplet(_rotation[i], out RadarMarker m)) Merge(markers, m, 2500f);
            int couplets = markers.Count; for (int i = 0; i < couplets; i++) if (DebrisNear(markers[i], out RadarMarker d)) markers.Add(d);
            for (int i = 0; i < _hails; i++) if (HailCore(_hail[i], out RadarMarker h)) Merge(markers, h, 3000f);
            // insertion sort keeps ties in detection order
            for (int i = 1; i < markers.Count; i++) { var m = markers[i]; int j = i - 1; while (j >= 0 && Rank(markers[j]) < Rank(m)) { markers[j + 1] = markers[j]; j--; } markers[j + 1] = m; }
            Scan = null;
        }
        static float Rank(in RadarMarker m) => (m.Kind == RadarMarkerKind.DebrisSignature ? 300f : m.Kind == RadarMarkerKind.TornadicRotation ? 200f : m.Kind == RadarMarkerKind.Rotation ? 100f : 0f) + MathF.Min(99f, m.Strength);
        static bool Rotational(RadarMarkerKind k) => k == RadarMarkerKind.Rotation || k == RadarMarkerKind.TornadicRotation;
        static void Merge(List<RadarMarker> markers, in RadarMarker m, float reach)
        {
            for (int i = 0; i < markers.Count; i++)
            {
                var o = markers[i]; bool alike = Rotational(o.Kind) ? Rotational(m.Kind) : o.Kind == m.Kind; if (!alike || (o.Position - m.Position).SqrLength > reach * reach) continue;
                if (Rank(m) > Rank(o)) markers[i] = m; return;
            }
            markers.Add(m);
        }

        /// <summary>Strongest inbound speed to the left and outbound to the right of a shear peak, within a distance and a few gates.</summary>
        float Extremes(int ray, int gate, float reach, int depth, out int inRay, out int inGate, out int outRay, out int outGate)
        {
            float min = float.MaxValue, max = float.MinValue; inRay = outRay = ray; inGate = outGate = gate; int w = MathX.Clamp((int)MathF.Ceiling(reach / (_range[gate] * _step)), 1, _rays / 8);
            float centre = _v[ray * _gates + gate];
            for (int k = -w; k <= w; k++)
            {
                int r = ray + k; bool seam = r < 0 || r >= _rays; if (r < 0) r += _rays; else if (r >= _rays) r -= _rays;
                for (int g = Math.Max(0, gate - depth); g <= gate + depth && g < _gates - 1; g++)
                {
                    float a = _v[r * _gates + g], b = _v[r * _gates + g + 1]; if (float.IsNaN(a) || float.IsNaN(b)) continue; if (seam) { a = centre + RadarReceiver.Fold(a - centre, _def.Nyquist); b = centre + RadarReceiver.Fold(b - centre, _def.Nyquist); }
                    float v = 0.5f * (a + b); if (k <= 0 && v < min) { min = v; inRay = r; inGate = g; } if (k >= 0 && v > max) { max = v; outRay = r; outGate = g; }
                }
            }
            return max > min && min < float.MaxValue && max > float.MinValue ? max - min : 0f;
        }

        Vec2 Offset(int ray, int gate) => MathX.FromBearing(ray * _step) * _range[gate];

        bool Couplet(in Cluster c, out RadarMarker m)
        {
            m = default; float r = _range[c.Gate], cell = r * _step * _def.GateSpacing; if (c.Count < 3 || c.Count * cell < 1.2e5f) return false;
            float near = Extremes(c.Ray, c.Gate, 900f, 2, out int ir, out int ig, out int or, out int og), wide = Extremes(c.Ray, c.Gate, 2800f, 4, out int wir, out int wig, out int wor, out int wog);
            float height = _def.AntennaHeight + RadarGeometry.Rise(Scan.Tilt, r); bool tornadic = near >= 34f && near >= 0.6f * wide && height < 1800f; if (!tornadic) { ir = wir; ig = wig; or = wor; og = wog; }
            float rotation = 0.5f * (tornadic ? near : wide); if (rotation < 9.5f) return false;
            // A gust front seen along its length also shears, but as a line. Rotation is as long as it is wide.
            double mx = c.X / c.W, my = c.Y / c.W, sxx = c.XX / c.W - mx * mx, syy = c.YY / c.W - my * my, sxy = c.XY / c.W - mx * my, tr = 0.5 * (sxx + syy), d = Math.Sqrt(Math.Max(0.0, 0.25 * (sxx - syy) * (sxx - syy) + sxy * sxy));
            float aspect = (float)Math.Sqrt((tr + d + cell) / Math.Max(cell, tr - d + cell)), compact = 1f - 0.8f * MathX.SmoothStep(2f, 4f, aspect);
            Vec2 a = Offset(ir, ig), b = Offset(or, og);
            float strong = tornadic ? MathX.Remap(rotation, 17f, 42f, 0.45f, 0.95f) : MathX.Remap(rotation, 9.5f, 28f, 0.15f, 0.8f), seen = 1f - 0.45f * MathX.SmoothStep(700f, 3200f, height);
            m = new RadarMarker
            {
                Kind = tornadic ? RadarMarkerKind.TornadicRotation : RadarMarkerKind.Rotation, Position = _def.Position.XZ + (a + b) * 0.5f, BeamHeight = height, Strength = rotation, Diameter = MathF.Max(Vec2.Distance(a, b), _def.GateSpacing),
                Confidence = MathX.Clamp(strong * compact * seen * MathX.Remap(c.Count * cell, 1.2e5f, 6e5f, 0.7f, 1f), 0.05f, 0.95f), Time = Scan.RayTime(c.Ray)
            };
            return m.Confidence >= 0.08f;
        }

        bool DebrisNear(in RadarMarker rotation, out RadarMarker m)
        {
            m = default; if (rotation.Strength < 11f || !RadarGeometry.TryLocate(_def, Scan, rotation.Position, out int ray, out int gate)) return false;
            float r = _range[gate], reach = 1300f + r * _def.BeamWidth * MathX.Deg2Rad, cell = r * _step * _def.GateSpacing; int w = MathX.Clamp((int)MathF.Ceiling(reach / (r * _step)), 1, _rays / 8), depth = (int)MathF.Ceiling(reach / _def.GateSpacing), n = 0;
            float weight = 0f, rho = 0f, peak = -99f; Vec2 at = Vec2.Zero;
            for (int k = -w; k <= w; k++)
            {
                int q = ((ray + k) % _rays + _rays) % _rays;
                for (int g = Math.Max(0, gate - depth); g <= gate + depth && g < _gates; g++)
                {
                    int i = q * _gates + g; float z = Scan.Reflectivity[i], c = Scan.Correlation[i]; if (!(z >= DebrisEcho) || !(c < DebrisCorrelation)) continue;
                    Vec2 p = _def.Position.XZ + Offset(q, g); if ((p - rotation.Position).SqrLength > reach * reach) continue; float weigh = (DebrisCorrelation - c) + 0.02f; n++; weight += weigh; rho += c; at += p * weigh; peak = MathF.Max(peak, z);
                }
            }
            float area = n * cell; if (n < 2 || area < 1.0e5f) return false; rho /= n;
            m = new RadarMarker
            {
                Kind = RadarMarkerKind.DebrisSignature, Position = at / weight, BeamHeight = rotation.BeamHeight, Strength = 1f - rho, Diameter = 2f * MathF.Sqrt(area / MathX.Pi), Time = rotation.Time,
                Confidence = MathX.Clamp(0.25f + 0.35f * MathX.Remap(rho, 0.82f, 0.55f, 0f, 1f) + 0.25f * MathX.Remap(rotation.Strength, 12f, 30f, 0f, 1f) + 0.15f * MathX.Remap(area, 1e5f, 8e5f, 0f, 1f), 0.05f, 0.95f)
            };
            return true;
        }

        bool HailCore(in Cluster c, out RadarMarker m)
        {
            m = default; float r = _range[c.Gate], cell = r * _step * _def.GateSpacing, area = c.Count * cell; if (c.Count < 2 || area < 1.5e5f) return false;
            float rho = 0f; int n = 0; for (int k = -1; k <= 1; k++) { int q = ((c.Ray + k) % _rays + _rays) % _rays; for (int g = c.Gate - 1; g <= c.Gate + 1; g++) { float x = Scan.Correlation[q * _gates + g]; if (!float.IsNaN(x)) { rho += x; n++; } } }
            rho = n > 0 ? rho / n : 0.98f;
            // Echo strength alone cannot separate many small stones from a few large ones. This is the usual climatological guess, nudged by correlation.
            float size = 13f * MathF.Pow(10f, (c.Peak - 60f) / 21f) * (1f + 2f * MathX.Clamp(0.95f - rho, 0f, 0.15f));
            m = new RadarMarker
            {
                Kind = RadarMarkerKind.HailCore, Position = _def.Position.XZ + new Vec2((float)(c.X / c.W), (float)(c.Y / c.W)), BeamHeight = _def.AntennaHeight + RadarGeometry.Rise(Scan.Tilt, r), Strength = MathX.Clamp(size, 5f, 120f), Diameter = 2f * MathF.Sqrt(area / MathX.Pi),
                Confidence = MathX.Clamp(0.25f + 0.45f * MathX.Remap(c.Peak, HailEcho, 68f, 0f, 1f) + 0.25f * MathX.Remap(rho, 0.97f, 0.90f, 0f, 1f), 0.05f, 0.92f), Time = Scan.RayTime(c.Ray)
            };
            return true;
        }
    }
}
