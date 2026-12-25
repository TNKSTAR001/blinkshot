using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>How a road surface is built and worn. Slopes in m per m, lengths in m.</summary>
    public struct RoadBuild
    {
        public float Crown, Shoulder, ShoulderSlope;
        /// <summary>Wheel tracks: depth, offsets from the centre of the first and (if any) second pair, and half width of one track.</summary>
        public float TrackDepth, TrackInner, TrackOuter, TrackHalf;
        /// <summary>Unevenness in three waves, amplitude and lattice length: settlement that makes a truck float, patches it follows, texture its tyres hum on.</summary>
        public float WaveA, LengthA, WaveB, LengthB, WaveC, LengthC;
        /// <summary>Steepest grade the builders accepted and the length over which they evened out the land.</summary>
        public float MaxGrade, Smoothing;

        public static RoadBuild For(RoadDef r)
        {
            bool drive = r.Width < 4.3f;
            switch (r.Surface)
            {
                case SurfaceType.Asphalt: case SurfaceType.Concrete: case SurfaceType.BridgeDeck:
                    // 2 % crown, gravel shoulder; roughness index near 2 m/km, a tired county blacktop. Grain trucks have pressed tracks 5 mm deep into both
                    // lanes; that is where water stands in heavy rain and where tyres lose the road.
                    return new RoadBuild { Crown = 0.02f, Shoulder = 1.2f, ShoulderSlope = 0.045f, TrackDepth = drive ? 0f : 0.005f, TrackInner = 0.99f, TrackOuter = 2.71f, TrackHalf = 0.3f, WaveA = 0.0125f, LengthA = 19f, WaveB = 0.0072f, LengthB = 5.3f, WaveC = 0.0021f, LengthC = 1.6f, MaxGrade = 0.05f, Smoothing = drive ? 24f : 58f };
                case SurfaceType.Gravel:
                    // roughness index 6 to 8 m/km between gradings
                    return drive
                        ? new RoadBuild { Crown = 0.015f, Shoulder = 0.3f, ShoulderSlope = 0.05f, TrackDepth = 0.025f, TrackInner = 0.86f, TrackHalf = 0.2f, WaveA = 0.014f, LengthA = 11f, WaveB = 0.013f, LengthB = 3.3f, WaveC = 0.0055f, LengthC = 1.1f, MaxGrade = 0.09f, Smoothing = 15f }
                        : new RoadBuild { Crown = 0.032f, Shoulder = 0.5f, ShoulderSlope = 0.07f, TrackDepth = 0.013f, TrackInner = 0.82f, TrackOuter = 2.4f, TrackHalf = 0.24f, WaveA = 0.017f, LengthA = 15f, WaveB = 0.0145f, LengthB = 3.7f, WaveC = 0.0058f, LengthC = 1.2f, MaxGrade = 0.075f, Smoothing = 38f };
                default:
                    // clay or dirt lane: two ruts and a hump between them, 10 m/km or worse
                    return new RoadBuild { Crown = 0.02f, Shoulder = 0.25f, ShoulderSlope = 0.08f, TrackDepth = drive ? 0.045f : 0.065f, TrackInner = 0.86f, TrackHalf = 0.21f, WaveA = 0.022f, LengthA = 12f, WaveB = 0.02f, LengthB = 3.1f, WaveC = 0.0085f, LengthC = 1.0f, MaxGrade = 0.09f, Smoothing = drive ? 14f : 28f };
            }
        }
    }

    /// <summary>
    /// One road as its builders saw it: every edge that carries the same name straight through its junctions, with a single vertical
    /// alignment. Solving the profile along the whole run is what keeps a truck level across driveways, culverts and section corners.
    /// </summary>
    public sealed class RoadChain
    {
        public struct Junction { public float Station, HalfWidth; public bool Stop; }

        public Centerline Line; public int[] SegmentRoad, Roads; public float[] RoadStart, RoadEnd, Ditch; public bool[] Reversed; public RoadBuild[] Build;
        /// <summary>Larger wins where two roads overlap.</summary>
        public float Rank;
        /// <summary>The end sits on a bigger road, so this road has no rounded end there.</summary>
        public bool JoinedAtStart, JoinedAtEnd;
        /// <summary>Places where this road meets a bigger one.</summary>
        public Junction[] Junctions = Array.Empty<Junction>();
        /// <summary>Stations between bridge abutments, where the ground is not graded. Empty when Start is not less than End.</summary>
        public float BridgeStart = 1f, BridgeEnd = 0f;
        float[] _profile; float _spacing;

        public int SlotAt(float station)
        {
            int i = 0; while (i < Roads.Length - 1 && station > RoadEnd[i]) i++; return i;
        }

        // ---- vertical alignment

        /// <summary>Centreline elevation. Uniform cubic B-spline, so grade and vertical curvature are continuous.</summary>
        public float Elevation(float station)
        {
            float u = MathX.Clamp(station, 0f, Line.Length) / _spacing; int i = Math.Min((int)u, _profile.Length - 4); float t = u - i, s = 1f - t, tt = t * t;
            float a = s * s * s, b = 3f * tt * t - 6f * tt + 4f, d = tt * t, c = 6f - a - b - d; return (_profile[i] * a + _profile[i + 1] * b + _profile[i + 2] * c + _profile[i + 3] * d) * (1f / 6f);
        }

        public struct Pin { public float Station, Elevation; }

        /// <summary>
        /// Fits the profile to the land: limit the grade by sharing cut and fill, then smooth against bending while holding the pins
        /// (bridge decks, fords, crossings with bigger roads).
        /// </summary>
        public void Solve(Func<float, float, float> land, List<Pin> pins)
        {
            int n = Math.Max(4, (int)MathF.Ceiling(Line.Length / 8f) + 1); _spacing = Line.Length / (n - 1); var target = new double[n]; var weight = new double[n]; double grade = 1, smooth = 0;
            for (int i = 0; i < Build.Length; i++) { grade = Math.Min(grade, Build[i].MaxGrade); smooth = Math.Max(smooth, Build[i].Smoothing); }
            for (int i = 0; i < n; i++) { Vec2 p = Line.PointAt(i * _spacing, out _); target[i] = land(p.X, p.Y); weight[i] = 1; }
            double step = grade * _spacing; var low = (double[])target.Clone(); var high = (double[])target.Clone();
            for (int i = 1; i < n; i++) { low[i] = Math.Min(low[i], low[i - 1] + step); high[i] = Math.Max(high[i], high[i - 1] - step); }
            for (int i = n - 2; i >= 0; i--) { low[i] = Math.Min(low[i], low[i + 1] + step); high[i] = Math.Max(high[i], high[i + 1] - step); }
            for (int i = 0; i < n; i++) target[i] = 0.5 * (low[i] + high[i]);
            foreach (Pin pin in pins) for (int i = 0; i < n; i++) { double reach = grade * 0.92 * Math.Abs(i * _spacing - pin.Station); target[i] = Math.Max(pin.Elevation - reach, Math.Min(pin.Elevation + reach, target[i])); }
            foreach (Pin pin in pins) { int i = MathX.Clamp((int)MathF.Round(pin.Station / _spacing), 0, n - 1); target[i] = pin.Elevation; weight[i] = 1e5; }
            double k = Math.Pow(smooth / _spacing, 4); double[] h = Bend(target, weight, k); _profile = new float[n + 2];
            for (int i = 0; i < n; i++) _profile[i + 1] = (float)h[i]; _profile[0] = 2f * _profile[1] - _profile[2]; _profile[n + 1] = 2f * _profile[n] - _profile[n - 1];
        }

        /// <summary>Minimises weighted misfit plus stiffness times squared second difference. Pentadiagonal LDL^T.</summary>
        static double[] Bend(double[] target, double[] weight, double stiffness)
        {
            int n = target.Length; var d0 = new double[n]; var d1 = new double[n]; var d2 = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++) { d0[i] = weight[i]; y[i] = weight[i] * target[i]; }
            for (int i = 1; i < n - 1; i++)
            {
                d0[i - 1] += stiffness; d0[i] += 4 * stiffness; d0[i + 1] += stiffness; d1[i - 1] -= 2 * stiffness; d1[i] -= 2 * stiffness; d2[i - 1] += stiffness;
            }
            for (int i = 0; i < n; i++)
            {
                double pivot = d0[i];
                if (i + 1 < n) { double l = d1[i] / pivot; d0[i + 1] -= l * d1[i]; if (i + 2 < n) d1[i + 1] -= l * d2[i]; y[i + 1] -= l * y[i]; d1[i] = l; }
                if (i + 2 < n) { double l = d2[i] / pivot; d0[i + 2] -= l * d2[i]; y[i + 2] -= l * y[i]; d2[i] = l; }
                y[i] /= pivot;
            }
            for (int i = n - 1; i >= 0; i--) { if (i + 1 < n) y[i] -= d1[i] * y[i + 1]; if (i + 2 < n) y[i] -= d2[i] * y[i + 2]; }
            return y;
        }

        // ---- plan

        /// <summary>Half width of the travelled way. It flares where the road meets a bigger one so trucks can turn.</summary>
        public float HalfWidth(float station, RoadDef road)
        {
            float half = road.Width * 0.5f, extra = 0f;
            for (int i = 0; i < Junctions.Length; i++) { float past = MathF.Abs(station - Junctions[i].Station) - Junctions[i].HalfWidth; if (past < 13f) { float u = 1f - MathF.Max(0f, past) / 13f; extra = MathF.Max(extra, 5f * u * u); } }
            return half + extra;
        }

        /// <summary>
        /// Crown, ditch and wheel-track depth at a station. Each edge has its own; graders fade one into the next over some 20 m either side
        /// of where they meet, so a ditch never ends in a step.
        /// </summary>
        public void SectionAt(int slot, float station, out float crown, out float ditch, out float track)
        {
            crown = Build[slot].Crown; ditch = Ditch[slot]; track = Build[slot].TrackDepth; float toEnd = RoadEnd[slot] - station, toStart = station - RoadStart[slot]; int next = toEnd < toStart ? slot + 1 : slot - 1; float gap = MathF.Min(toEnd, toStart);
            if (gap < Fade && next >= 0 && next < Roads.Length) { float own = 0.5f + 0.5f * MathX.SmoothStep(0f, Fade, gap); crown = MathX.Lerp(Build[next].Crown, crown, own); ditch = MathX.Lerp(Ditch[next], ditch, own); track = MathX.Lerp(Build[next].TrackDepth, track, own); }
            // Tyres turning in from the bigger road spread the material: ruts start a truck length back from it.
            if (JoinedAtStart && station < 14f) track *= MathX.SmoothStep(5f, 14f, station); if (JoinedAtEnd && Line.Length - station < 14f) track *= MathX.SmoothStep(5f, 14f, Line.Length - station);
        }
        const float Fade = 20f;

        /// <summary>Approach slabs do not settle: 0 at a bridge abutment, 1 from 25 m away.</summary>
        public float NearDeck(float station) => BridgeStart >= BridgeEnd ? 1f : MathX.SmoothStep(0f, 25f, MathF.Max(BridgeStart - station, station - BridgeEnd));

        /// <summary>Splits the network into chains: follow each road through its junctions as long as the name holds and the turn is slight.</summary>
        public static RoadChain[] BuildAll(DistrictDef d)
        {
            var roads = d.Roads; var used = new bool[roads.Length]; var chains = new List<RoadChain>(); var order = new int[roads.Length]; var rank = new float[roads.Length];
            for (int i = 0; i < roads.Length; i++) { order[i] = i; rank[i] = RankOf(roads[i]) - i * 1e-3f; }
            Array.Sort(order, (a, b) => rank[b] != rank[a] ? rank[b].CompareTo(rank[a]) : a.CompareTo(b));
            foreach (int first in order)
            {
                if (used[first] || roads[first].Points == null || roads[first].Points.Length < 2) continue; used[first] = true;
                var edges = new LinkedList<KeyValuePair<int, bool>>(); edges.AddLast(new KeyValuePair<int, bool>(first, false));
                for (int side = 0; side < 2; side++)
                {
                    while (true)
                    {
                        var tip = side == 0 ? edges.Last.Value : edges.First.Value; RoadDef r = roads[tip.Key]; bool atTo = (side == 0) != tip.Value; int node = atTo ? r.To : r.From; Vec2 heading = Leaving(r, atTo); int next = -1; float best = 0.82f;
                        for (int i = 0; i < roads.Length; i++)
                        {
                            if (used[i] || roads[i].Name != r.Name || roads[i].Points == null || roads[i].Points.Length < 2) continue; bool fromHere = roads[i].From == node, toHere = roads[i].To == node; if (!fromHere && !toHere) continue;
                            float straight = -Vec2.Dot(Leaving(roads[i], !fromHere), heading); if (straight > best) { best = straight; next = i; }
                        }
                        if (next < 0) break; used[next] = true; bool startsHere = roads[next].From == node;
                        if (side == 0) edges.AddLast(new KeyValuePair<int, bool>(next, !startsHere)); else edges.AddFirst(new KeyValuePair<int, bool>(next, startsHere));
                    }
                }
                chains.Add(Assemble(roads, edges, rank[first]));
            }
            var built = chains.ToArray(); Array.Sort(built, (a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Roads[0].CompareTo(b.Roads[0])); return built; // small roads first: big ones are laid over them
        }

        static float RankOf(RoadDef r) => (r.Surface == SurfaceType.Asphalt || r.Surface == SurfaceType.Concrete || r.Surface == SurfaceType.BridgeDeck ? 40f : r.Surface == SurfaceType.Gravel ? 20f : 10f) + r.Width * 2f;

        /// <summary>Unit direction leaving the road at its To end (or its From end).</summary>
        static Vec2 Leaving(RoadDef r, bool atTo) { var p = r.Points; int n = p.Length; return atTo ? (p[n - 1] - p[n - 2]).Normalized : (p[0] - p[1]).Normalized; }

        static RoadChain Assemble(RoadDef[] roads, LinkedList<KeyValuePair<int, bool>> edges, float rank)
        {
            var pts = new List<Vec2>(); var segRoad = new List<int>(); int n = edges.Count, k = 0; var c = new RoadChain { Roads = new int[n], Reversed = new bool[n], RoadStart = new float[n], RoadEnd = new float[n], Ditch = new float[n], Build = new RoadBuild[n], Rank = rank }; float s = 0f;
            foreach (var e in edges)
            {
                RoadDef r = roads[e.Key]; int m = r.Points.Length; c.Roads[k] = e.Key; c.Reversed[k] = e.Value; c.Build[k] = RoadBuild.For(r); c.RoadStart[k] = s; c.Ditch[k] = r.DitchDepth; if (r.LowWaterCrossing) { c.Build[k].Crown = 0.004f; c.Build[k].TrackDepth *= 0.2f; } // a poured slab, not a graded one
                for (int i = 0; i < m; i++)
                {
                    Vec2 p = r.Points[e.Value ? m - 1 - i : i]; if (pts.Count > 0) { float gap = Vec2.Distance(pts[pts.Count - 1], p); if (gap <= 0.01f) continue; s += gap; segRoad.Add(k); }
                    pts.Add(p);
                }
                c.RoadEnd[k] = s; if (r.BridgeId >= 0) { c.BridgeStart = c.RoadStart[k]; c.BridgeEnd = s; } k++;
            }
            c.Line = new Centerline(pts.ToArray()); c.SegmentRoad = segRoad.ToArray(); return c;
        }
    }
}
