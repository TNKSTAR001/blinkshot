using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Grows the visible channel of a flash from its seed: the same flash gives the same segments on every machine, so nothing is stored.
    ///
    /// The shape comes from how a leader really advances. A leader tip moves in straight steps joined at kinks; the mean change of direction
    /// between neighbouring pieces of natural channels is about 16 degrees whatever the length of the pieces (Hill 1968), so tortuosity is
    /// self-similar. Steps shorten as the leader nears the ground (order 100 m aloft, under 10 m in the last tens of metres). The tip keeps
    /// part of its heading, wanders slowly, and is pulled by the ambient field: down for a cloud-to-ground leader, along the charge layer for
    /// cloud and anvil discharges. Side leaders fork off forward of the parent, inherit less charge, and die out.
    ///
    /// Limbs grow in order of generation, so when the segment budget runs out it is the smallest twigs that go missing.
    /// Scratch buffers belong to the instance: one instance must not be used from two threads at once.
    /// </summary>
    public sealed class LightningChannel
    {
        /// <summary>Upper bound on segments for any flash.</summary>
        public const int MaxSegments = 900;
        const int MaxLimbs = 384, MaxPath = 460;

        /// <summary>A side leader waiting to be grown. Pull is the direction the ambient field and its like-charged neighbours push it.</summary>
        struct Limb
        {
            public Vec3 Start, Heading, Pull; public float Length, Width, Glow; public int Generation;
        }

        /// <summary>How limbs of one kind of flash behave.</summary>
        struct Habit
        {
            /// <summary>How strongly the pull of a limb turns its tip per step, 0..1.</summary>
            public float PullStrength;
            /// <summary>True for leaders heading for the ground: side leaders point down and never rise.</summary>
            public bool Descending;
            /// <summary>Sideways parts of a unit heading: long meander, wander over a few steps, and the kink of each single step.</summary>
            public float Meander, Wander, Kink;
            /// <summary>Charge layer the limb stays in: height, and the half thickness that softly confines it. 0 = free.</summary>
            public float LayerY, LayerHalf;
            /// <summary>Chance of a fork per step, and fork length range as a fraction of the parent's remaining length.</summary>
            public float ForkChance, ForkMin, ForkMax;
            /// <summary>Fork angle range from the parent's local direction, rad.</summary>
            public float AngleMin, AngleMax;
            /// <summary>Limbs stop above this height so that only the main channel reaches the ground.</summary>
            public float FloorY;
            /// <summary>Highest generation grown.</summary>
            public int Generations;
            /// <summary>Step length = StepBase + StepPerMetre * height above FloorY, limited to StepMax.</summary>
            public float StepBase, StepPerMetre, StepMax, GroundY;
        }

        readonly SimRandom _rng = new SimRandom(1UL, 1UL);
        readonly Vec3[] _path = new Vec3[MaxPath];
        readonly Limb[] _limbs = new Limb[MaxLimbs];
        int _limbCount, _limbNext;
        List<ChannelSegment> _out;

        /// <summary>Clears the list and fills it with at most MaxSegments pieces. Generation 0 comes first, in the order the leader grew.</summary>
        public void Build(in LightningFlash flash, List<ChannelSegment> segments)
        {
            segments.Clear();
            if (!flash.Origin.IsFinite || !flash.End.IsFinite) return;
            _out = segments; _limbCount = _limbNext = 0;
            _rng.Reseed(flash.Seed, 0x4C495445UL + (ulong)flash.Kind);
            float amps = MathX.Clamp(MathF.Abs(flash.PeakCurrentKa), 3f, 300f);
            switch (flash.Kind)
            {
                case FlashKind.CloudToGround: BuildGroundFlash(flash, amps); break;
                case FlashKind.AnvilCrawler: BuildCrawler(flash, amps); break;
                case FlashKind.CloudToCloud: BuildCloudToCloud(flash, amps); break;
                default: BuildIntraCloud(flash, amps); break;
            }
            _out = null;
        }

        // ---------------------------------------------------------------- the four kinds

        void BuildGroundFlash(in LightningFlash f, float amps)
        {
            Vec3 a = f.Origin, b = f.End; float drop = MathF.Max(20f, a.Y - b.Y);
            // A leader leaves the charge region partly sideways and turns down as the field of the ground takes over, so most of the
            // horizontal offset is used up aloft and the part below cloud base stands within a few tens of degrees of vertical.
            float side = 0.055f * drop; var bend = new Vec3(MathX.Clamp(_rng.Gaussian(), -1.8f, 1.8f) * side, 0f, MathX.Clamp(_rng.Gaussian(), -1.8f, 1.8f) * side);
            Vec3 mid = Vec3.Lerp(a, b, 0.8f); mid.Y = b.Y + drop * _rng.Range(0.42f, 0.6f); mid += bend;

            var h = new Habit
            {
                Descending = true, PullStrength = 0.05f, Meander = 0.22f, Wander = f.Positive ? 0.46f : 0.56f, Kink = f.Positive ? 0.2f : 0.28f,
                ForkChance = f.Positive ? 0.035f : 0.17f, ForkMin = 0.18f, ForkMax = 0.62f, AngleMin = 20f * MathX.Deg2Rad, AngleMax = 58f * MathX.Deg2Rad,
                GroundY = b.Y, FloorY = b.Y + 12f, Generations = f.Positive ? 2 : 3, StepBase = 3f, StepPerMetre = 0.026f, StepMax = 120f
            };
            float width = (f.Positive ? 1.5f : 1f) * 0.9f * MathF.Pow(amps / 30f, 0.45f);
            int n = TraceTo(a, mid, b, h);
            EmitMain(n, width);

            // Side leaders of the main channel. Their length scales with the height they leave from, so about the same number is in view from
            // near and from far, and the longest nearly reach the ground.
            float azimuth = _rng.Range(0f, MathX.TwoPi); int sinceFork = 2;
            for (int i = 2; i < n - 4; i++)
            {
                float height = _path[i].Y - b.Y; if (height < 30f) break; sinceFork++;
                // limbs high inside the cloud only show as glow, so the budget goes to the part under the base
                float seen = height > 2400f ? 0.5f : 1.1f;
                if (sinceFork < 2 || !_rng.Chance(seen * h.ForkChance * MathF.Min(1.6f, 0.55f + 0.18f * sinceFork))) continue;
                float u = _rng.Next01(); float length = MathF.Min(2200f, height * (0.12f + 0.78f * u * u * (0.5f + 0.5f * u)));
                Vec3 along = Tangent(i, n); if (along.Y > -0.25f) { along.Y = -0.25f; along = along.Normalized; }
                azimuth += 2.4f + _rng.Gaussian() * 0.8f;
                Vec3 dir = Fork(along, _rng.Range(h.AngleMin, h.AngleMax), azimuth); if (dir.Y > -0.12f) { dir.Y = -0.12f - 0.2f * _rng.Next01(); dir = dir.Normalized; }
                float share = MathF.Sqrt(length / height);
                Push(_path[i], dir, FallOutward(dir), length, width * (0.22f + 0.42f * share), 0.34f + 0.5f * share, 1); sinceFork = 0;
            }
            GrowLimbs(h);
        }

        void BuildIntraCloud(in LightningFlash f, float amps)
        {
            // Bilevel: a steep channel links the main negative charge to the upper positive charge, then leaders spread through both layers.
            Vec3 a = f.Origin, b = f.End; float span = MathF.Max(400f, (b - a).Length);
            var h = CloudHabit();
            Vec3 mid = Vec3.Lerp(a, b, 0.5f) + Sideways(b - a) * (span * 0.12f * _rng.Gaussian());
            float width = 0.8f * MathF.Pow(amps / 30f, 0.4f); int n = TraceTo(a, mid, b, h); EmitMain(n, width);
            // Arms leave from different heights near each end, each favouring one side of the storm, so neither layer looks like a star.
            for (int layer = 0; layer < 2; layer++)
            {
                float toward = _rng.Range(0f, MathX.TwoPi); int arms = _rng.Range(2, 5);
                for (int k = 0; k < arms; k++)
                {
                    float at = layer == 0 ? 0.3f * MathF.Pow(_rng.Next01(), 1.4f) : 1f - 0.34f * MathF.Pow(_rng.Next01(), 1.4f); int i = MathX.Clamp((int)(at * n), 0, n - 1);
                    float az = toward + (k - 0.5f * (arms - 1)) * 1.15f + _rng.Gaussian() * 0.5f; var dir = new Vec3(MathF.Sin(az), _rng.Range(-0.2f, 0.2f), MathF.Cos(az)).Normalized;
                    float len = span * (0.25f + 0.95f * _rng.Next01()) * (layer == 0 ? 0.85f : 1.15f);
                    Push(_path[i], dir, dir.Flat.Normalized, len, width * _rng.Range(0.45f, 0.75f), _rng.Range(0.5f, 0.85f), 1);
                }
            }
            h.LayerY = b.Y; h.LayerHalf = 380f; float midY = 0.5f * (a.Y + b.Y), lowY = a.Y;
            GrowLimbs(h, midY, lowY);
        }

        void BuildCloudToCloud(in LightningFlash f, float amps)
        {
            Vec3 a = f.Origin, b = f.End; float span = MathF.Max(400f, (b - a).Length);
            var h = CloudHabit(); h.ForkChance = 0.10f;
            Vec3 mid = Vec3.Lerp(a, b, 0.5f) + Sideways(b - a) * (span * 0.16f * _rng.Gaussian()) + new Vec3(0f, _rng.Range(-0.05f, 0.12f) * span, 0f);
            float width = 0.9f * MathF.Pow(amps / 30f, 0.4f); int n = TraceTo(a, mid, b, h); EmitMain(n, width);
            ForkAlongMain(n, h, width, span);
            GrowLimbs(h);
        }

        void BuildCrawler(in LightningFlash f, float amps)
        {
            // Spider lightning: a leader network that creeps outward under the anvil for tens of kilometres. The trunk splits early into a few
            // strong arms; like charges repel, so each arm keeps to its own sector of a broad fan and forks forward again, the way a river
            // delta would look. Everything stays in a thin layer and keeps moving away from the storm.
            Vec3 a = f.Origin, b = f.End; float span = MathF.Max(800f, (b - a).Flat.Length); Vec3 onward = (b - a).Flat.Normalized; if (onward.SqrLength < 0.5f) onward = Vec3.Right;
            var h = CloudHabit(); h.LayerY = 0.5f * (a.Y + b.Y); h.LayerHalf = 260f; h.PullStrength = 0.07f; h.Meander = 0.5f; h.Wander = 0.62f;
            h.StepBase = h.StepMax = MathX.Clamp(span / 115f, 45f, 260f); h.ForkChance = 0.10f; h.ForkMin = 0.25f; h.ForkMax = 0.85f; h.AngleMin = 24f * MathX.Deg2Rad; h.AngleMax = 56f * MathX.Deg2Rad;
            var across = new Vec3(-onward.Z, 0f, onward.X); Vec3 mid = Vec3.Lerp(a, b, _rng.Range(0.4f, 0.6f)) + across * (span * _rng.Range(0.05f, 0.16f) * _rng.Sign());
            float width = 0.7f * MathF.Pow(amps / 30f, 0.35f); int n = TraceTo(a, mid, b, h); EmitMain(n, width);
            // strong arms: leave the first 45 percent of the trunk, fanned to both sides by 20 to 75 degrees, wide ones leaving first
            int arms = _rng.Range(4, 7); float side = _rng.Sign();
            for (int k = 0; k < arms; k++)
            {
                float rank = (k + _rng.Next01()) / arms; int i = MathX.Clamp((int)((0.03f + 0.46f * rank) * n), 1, n - 2);
                float turn = side * (72f - 46f * rank + 8f * _rng.Gaussian()) * MathX.Deg2Rad, c = MathF.Cos(turn), q = MathF.Sin(turn); Vec3 dir = onward * c + across * q;
                Push(_path[i], (Tangent(i, n).Flat.Normalized + dir).Normalized, (dir + onward * 0.3f).Normalized, span * (0.42f + 0.38f * _rng.Next01()) * (1f - 0.35f * rank), width * _rng.Range(0.62f, 0.9f), _rng.Range(0.7f, 0.95f), 1); side = -side;
            }
            ForkAlongMain(n, h, width, span * 0.6f);
            GrowLimbs(h);
        }

        static Habit CloudHabit() => new Habit
        {
            Meander = 0.45f, Wander = 0.58f, Kink = 0.28f, ForkChance = 0.09f, ForkMin = 0.2f, ForkMax = 0.7f, AngleMin = 20f * MathX.Deg2Rad, AngleMax = 55f * MathX.Deg2Rad,
            PullStrength = 0.03f, FloorY = float.NegativeInfinity, GroundY = 0f, Generations = 3, StepBase = 85f, StepPerMetre = 0f, StepMax = 85f
        };

        /// <summary>Ordinary first-generation limbs along a mostly horizontal main channel, alternating loosely between its two sides.</summary>
        void ForkAlongMain(int n, in Habit h, float width, float span)
        {
            float side = _rng.Sign(); int since = 0; int first = Math.Max(1, n / 8);
            for (int i = first; i < n - 3; i++)
            {
                since++; if (since < 3 || !_rng.Chance(0.14f)) continue;
                float left = 1f - i / (float)n; float len = span * 0.5f * (0.12f + 0.88f * left) * (0.25f + 0.75f * _rng.Next01());
                Vec3 along = Tangent(i, n).Flat.Normalized; if (along.SqrLength < 0.5f) continue;
                float turn = _rng.Range(h.AngleMin, h.AngleMax) * side; float c = MathF.Cos(turn), s = MathF.Sin(turn);
                var dir = new Vec3(along.X * c + along.Z * s, _rng.Range(-0.12f, 0.12f), along.Z * c - along.X * s).Normalized;
                Push(_path[i], dir, dir.Flat.Normalized, len, width * _rng.Range(0.4f, 0.7f), 0.5f + 0.25f * _rng.Next01(), 1); since = 0; if (_rng.Chance(0.72f)) side = -side;
            }
        }

        // ---------------------------------------------------------------- growth

        /// <summary>
        /// Grows a tortuous path from a to b that follows the curve a-mid-b without lying on it: the tip always heads for a point several steps
        /// further along the curve, so it wanders freely on the scale of a few steps but still arrives. Fills _path, returns the point count.
        /// </summary>
        int TraceTo(Vec3 a, Vec3 mid, Vec3 b, in Habit h)
        {
            // control point of the quadratic curve that passes through mid at its middle
            Vec3 ctl = mid * 2f - (a + b) * 0.5f; float curve = 0f; Vec3 q = a;
            for (int i = 1; i <= 16; i++) { Vec3 r = Bezier(a, ctl, b, i / 16f); curve += (r - q).Length; q = r; }
            Vec3 p = a, wander = Vec3.Zero, meander = Vec3.Zero; float t = 0f; int n = 0; _path[n++] = p;
            while (n < MaxPath - 1)
            {
                float baseStep = Step(p.Y, h), left = (b - p).Length; if (left < baseStep * 1.6f) break;
                float step = baseStep * StepJitter(); t = MathF.Min(1f, t + step / MathF.Max(1f, curve));
                float ahead = MathF.Min(1f, t + 7f * baseStep / MathF.Max(1f, curve)); Vec3 heading = (Bezier(a, ctl, b, ahead) - p).Normalized;
                // Close to the target the field of the object (and its upward leader) takes over: the last few steps close in on it.
                Vec3 d = Advance(heading, ref wander, ref meander, h, MathX.SmoothStep(0f, 9f, left / baseStep) * 0.75f + 0.25f);
                step = MathF.Min(step, left * 0.8f);
                if (h.Descending)
                {
                    // Near the ground a leader neither curls back up nor runs along the surface: it keeps falling while it has height to
                    // spare for its sideways offset, and otherwise heads straight in.
                    float height = p.Y - b.Y, offset = (b - p).Flat.Length;
                    if (height < 0.9f * offset + 2.5f * baseStep) { Vec3 straight = (b - p).Normalized; d = (straight + (d - straight * Vec3.Dot(d, straight)) * 0.75f).Normalized; }
                    else if (height < 400f && d.Y > -0.16f) { d.Y = -0.16f - 0.2f * _rng.Next01(); d = d.Normalized; }
                }
                p += d * step; if (h.Descending) p.Y = MathF.Max(p.Y, b.Y + 0.3f * (b - p).Flat.Length); _path[n++] = p;
            }
            _path[n++] = b; return n;
        }

        /// <summary>One unit step: heading plus meander, wander and a kink, all taken across the heading.</summary>
        Vec3 Advance(Vec3 heading, ref Vec3 wander, ref Vec3 meander, in Habit h, float freedom)
        {
            // first-order autoregressive processes correlated over about six and twenty steps; renew = sqrt(1 - keep^2) keeps their deviation
            const float keep = 0.84f, renew = 0.5426f, keepSlow = 0.952f, renewSlow = 0.3061f;
            wander = wander * keep + Across(heading) * (h.Wander * renew); meander = meander * keepSlow + Across(heading) * (h.Meander * renewSlow);
            // a small share of kinks is much sharper than the rest, as in photographs
            float kink = h.Kink * (_rng.Chance(0.10f) ? 2.3f : 1f); Vec3 d = heading + (meander + wander + Across(heading) * kink) * freedom;
            Vec3 u = d.Normalized; return u.SqrLength > 0.5f ? u : heading;
        }

        /// <summary>Gaussian vector in the plane across a unit direction, unit deviation per axis scaled by 1/sqrt 2 so its length is about 1.</summary>
        Vec3 Across(Vec3 dir) { Vec3 g = new Vec3(_rng.Gaussian(), _rng.Gaussian(), _rng.Gaussian()) * 0.7071f; return g - dir * Vec3.Dot(g, dir); }

        float Step(float y, in Habit h) => MathX.Clamp(h.StepBase + h.StepPerMetre * MathF.Max(0f, y - h.GroundY), h.StepBase, h.StepMax);
        float StepJitter() => MathX.Clamp(MathF.Exp(0.38f * _rng.Gaussian() - 0.07f), 0.4f, 2.2f);

        void Push(Vec3 start, Vec3 heading, Vec3 pull, float length, float width, float glow, int generation)
        {
            if (_limbCount >= MaxLimbs) return;
            _limbs[_limbCount++] = new Limb { Start = start, Heading = heading, Pull = pull, Length = length, Width = width, Glow = glow, Generation = generation };
        }
        /// <summary>Pull on a side leader of a ground flash: toward the ground, but leaning away from the channel it left.</summary>
        static Vec3 FallOutward(Vec3 dir) => (dir.Flat.Normalized * 0.42f + new Vec3(0f, -1f, 0f)).Normalized;

        /// <summary>Grows queued limbs first come first served, which is also generation order. Limbs starting below splitY stay in the lower layer.</summary>
        void GrowLimbs(in Habit habit, float splitY = float.NegativeInfinity, float lowerLayerY = 0f)
        {
            while (_limbNext < _limbCount && _out.Count < MaxSegments)
            {
                Limb l = _limbs[_limbNext++]; Habit h = habit; if (h.LayerHalf > 0f && l.Start.Y < splitY) h.LayerY = lowerLayerY;
                Vec3 p = l.Start, heading = l.Heading, wander = Vec3.Zero, meander = Vec3.Zero; float s = 0f; int sinceFork = 1;
                while (s < l.Length && _out.Count < MaxSegments)
                {
                    float left = 1f - s / l.Length, step = Step(p.Y, h) * StepJitter() * (0.62f + 0.3f * left); step = MathF.Min(step, MathF.Max(l.Length - s, 0.5f * step));
                    Vec3 d = Advance(heading, ref wander, ref meander, h, 1f);
                    if (h.LayerHalf > 0f) { d.Y = d.Y * 0.55f - MathX.Clamp((p.Y - h.LayerY) / h.LayerHalf, -1.2f, 1.2f) * 0.28f; d = d.Normalized; }
                    Vec3 q = p + d * step; if (q.Y < h.FloorY) break;
                    // The tip carries less charge as it goes: channel thins and dims, fastest near the end.
                    float taper = MathF.Pow(left, 0.75f);
                    _out.Add(new ChannelSegment { A = p, B = q, Width = l.Width * (0.16f + 0.84f * taper), Brightness = l.Glow * (0.10f + 0.90f * taper), Generation = l.Generation });
                    s += step; p = q; heading = (heading * (1f - h.PullStrength) + l.Pull * h.PullStrength + wander * 0.05f).Normalized; if (heading.SqrLength < 0.5f) heading = d;
                    sinceFork++; float remaining = l.Length - s;
                    if (l.Generation < h.Generations && sinceFork > 1 && remaining > 1.5f * step && _rng.Chance(h.ForkChance * 1.15f))
                    {
                        Vec3 dir = Fork(d, _rng.Range(h.AngleMin, h.AngleMax), _rng.Range(0f, MathX.TwoPi));
                        if (h.Descending && dir.Y > -0.05f) { dir.Y = -0.05f - 0.25f * _rng.Next01(); dir = dir.Normalized; }
                        else if (h.LayerHalf > 0f) { dir.Y *= 0.35f; dir = dir.Normalized; }
                        Vec3 pull = h.Descending ? FallOutward(dir) : (dir.Flat + l.Pull * 0.4f).Normalized;
                        float u = _rng.Range(h.ForkMin, h.ForkMax); Push(p, dir, pull, remaining * u, l.Width * (0.16f + 0.84f * taper) * (0.4f + 0.35f * u), l.Glow * taper * (0.45f + 0.35f * u), l.Generation + 1); sinceFork = 0;
                    }
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        void EmitMain(int n, float width)
        {
            // The return stroke fills the whole main channel; brightness wavers slightly because tortuous parts are seen end-on.
            for (int i = 1; i < n && _out.Count < MaxSegments; i++)
                _out.Add(new ChannelSegment { A = _path[i - 1], B = _path[i], Width = width, Brightness = 0.9f + 0.1f * _rng.Next01(), Generation = 0 });
        }

        /// <summary>Direction of the main channel averaged over four steps, so one kink does not decide where a limb goes.</summary>
        Vec3 Tangent(int i, int n) { int a = Math.Max(0, i - 2), b = Math.Min(n - 1, i + 2); Vec3 d = (_path[b] - _path[a]).Normalized; return d.SqrLength > 0.5f ? d : new Vec3(0f, -1f, 0f); }

        /// <summary>Unit direction at an angle from an axis, turned by azimuth about it.</summary>
        static Vec3 Fork(Vec3 axis, float angle, float azimuth)
        {
            Vec3 u = Vec3.Cross(MathF.Abs(axis.Y) < 0.9f ? Vec3.Up : Vec3.Right, axis).Normalized, v = Vec3.Cross(axis, u);
            return (axis * MathF.Cos(angle) + (u * MathF.Cos(azimuth) + v * MathF.Sin(azimuth)) * MathF.Sin(angle)).Normalized;
        }
        /// <summary>Horizontal unit vector across a direction; east when it is vertical.</summary>
        static Vec3 Sideways(Vec3 d) { Vec3 s = new Vec3(-d.Z, 0f, d.X).Normalized; return s.SqrLength > 0.5f ? s : Vec3.Right; }
        static Vec3 Bezier(Vec3 a, Vec3 c, Vec3 b, float t) { float u = 1f - t; return a * (u * u) + c * (2f * u * t) + b * (t * t); }
    }
}
