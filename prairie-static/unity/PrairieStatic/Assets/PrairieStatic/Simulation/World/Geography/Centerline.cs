using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// A polyline treated as a smooth curve. Tangents are averaged at the vertices and a point is projected against the interpolated
    /// tangent, so station and lateral offset have no kinks where segments meet: a wheel path or a bank line can follow them.
    /// Lateral offset is positive to the left of the direction of travel.
    /// </summary>
    public sealed class Centerline
    {
        /// <summary>Where a point falls relative to the line. Overshoot is how far it lies past an end, along the end tangent; 0 beside the line.</summary>
        public struct Projection { public float Station, Lateral, Overshoot; public int Segment; public bool AtStart; /// <summary>Unit vector toward positive lateral.</summary>
            public Vec2 Left; public float Distance => Overshoot > 0f ? MathF.Sqrt(Lateral * Lateral + Overshoot * Overshoot) : MathF.Abs(Lateral); }

        const int BlockSize = 12;
        public readonly Vec2[] Points, Tangents; public readonly float[] Stations; public readonly float Length;
        readonly Rect2[] _blocks;

        public Centerline(Vec2[] points)
        {
            int n = 0; var p = new Vec2[Math.Max(2, points.Length)];
            for (int i = 0; i < points.Length; i++) if (n == 0 || Vec2.Distance(p[n - 1], points[i]) > 0.01f) p[n++] = points[i];
            if (n == 0) { p[0] = Vec2.Zero; n = 1; }
            if (n == 1) { p[1] = p[0] + new Vec2(0f, 0.02f); n = 2; }
            Array.Resize(ref p, n); Points = p; Tangents = new Vec2[n]; Stations = new float[n];
            for (int i = 1; i < n; i++) Stations[i] = Stations[i - 1] + Vec2.Distance(p[i - 1], p[i]);
            Length = Stations[n - 1];
            for (int i = 0; i < n; i++)
            {
                Vec2 a = i > 0 ? (p[i] - p[i - 1]).Normalized : Vec2.Zero, b = i < n - 1 ? (p[i + 1] - p[i]).Normalized : Vec2.Zero, t = (a + b).Normalized;
                Tangents[i] = t.SqrLength > 0.5f ? t : (i > 0 ? a : b);
            }
            _blocks = new Rect2[(n - 2) / BlockSize + 1];
            for (int k = 0; k < _blocks.Length; k++)
            {
                var r = new Rect2(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                for (int i = k * BlockSize; i <= Math.Min(n - 1, (k + 1) * BlockSize); i++) { r.MinX = MathF.Min(r.MinX, p[i].X); r.MinZ = MathF.Min(r.MinZ, p[i].Y); r.MaxX = MathF.Max(r.MaxX, p[i].X); r.MaxZ = MathF.Max(r.MaxZ, p[i].Y); }
                _blocks[k] = r;
            }
        }

        public int SegmentCount => Points.Length - 1;

        /// <summary>Curve through the control points (Catmull-Rom), resampled at roughly even spacing.</summary>
        public static Centerline Smooth(Vec2[] control, float spacing)
        {
            if (control.Length < 3) return new Centerline(control);
            float total = 0f; for (int i = 1; i < control.Length; i++) total += Vec2.Distance(control[i - 1], control[i]);
            var o = new Vec2[(int)(total / spacing) + control.Length * 2 + 2]; int n = 0;
            for (int i = 0; i < control.Length - 1; i++)
            {
                Vec2 p1 = control[i], p2 = control[i + 1], p0 = i > 0 ? control[i - 1] : p1 * 2f - p2, p3 = i < control.Length - 2 ? control[i + 2] : p2 * 2f - p1;
                int k = Math.Max(1, (int)MathF.Round(Vec2.Distance(p1, p2) / spacing));
                for (int j = 0; j < k; j++) { Vec3 v = MathX.CatmullRom(Vec3.FromXZ(p0, 0f), Vec3.FromXZ(p1, 0f), Vec3.FromXZ(p2, 0f), Vec3.FromXZ(p3, 0f), j / (float)k); o[n++] = v.XZ; }
            }
            o[n++] = control[control.Length - 1]; Array.Resize(ref o, n); return new Centerline(o);
        }

        /// <summary>Nearest place on the line. False when it is farther than maxDistance (the projection is then unset).</summary>
        public bool Project(float x, float z, float maxDistance, out Projection r)
        {
            float best = maxDistance * maxDistance; int seg = -1; var q = new Vec2(x, z);
            for (int k = 0; k < _blocks.Length; k++)
            {
                Rect2 b = _blocks[k]; float ox = x < b.MinX ? b.MinX - x : x > b.MaxX ? x - b.MaxX : 0f, oz = z < b.MinZ ? b.MinZ - z : z > b.MaxZ ? z - b.MaxZ : 0f;
                if (ox * ox + oz * oz > best) continue;
                int end = Math.Min(Points.Length - 1, (k + 1) * BlockSize);
                for (int i = k * BlockSize; i < end; i++)
                {
                    Vec2 a = Points[i], ab = Points[i + 1] - a, d = q - a; float t = MathX.Saturate(Vec2.Dot(d, ab) / ab.SqrLength); d -= ab * t; float dd = d.SqrLength;
                    if (dd < best || (seg < 0 && dd <= best)) { best = dd; seg = i; }
                }
            }
            if (seg < 0) { r = default; return false; }
            r = OnSegment(q, seg); return true;
        }

        /// <summary>Segments that can be nearest to some point within the given radius of a centre. False when the line is farther than maxDistance from all of them.</summary>
        public bool Candidates(Vec2 center, float radius, float maxDistance, out int first, out int last)
        {
            first = last = -1; if (!Project(center.X, center.Y, maxDistance + radius, out var r)) return false; float reach = r.Distance + 2f * radius + 0.5f; if (r.Overshoot > 0f) reach += r.Overshoot;
            for (int i = 0; i < SegmentCount; i++) if (MathX.DistanceToSegment(center, Points[i], Points[i + 1], out _) <= reach) { if (first < 0) first = i; last = i; }
            return first >= 0;
        }
        /// <summary>Nearest place among a range of segments.</summary>
        public bool ProjectWithin(float x, float z, float maxDistance, int first, int last, out Projection r)
        {
            float best = maxDistance * maxDistance; int seg = -1; var q = new Vec2(x, z);
            for (int i = first; i <= last; i++) { Vec2 a = Points[i], ab = Points[i + 1] - a, d = q - a; float t = MathX.Saturate(Vec2.Dot(d, ab) / ab.SqrLength); d -= ab * t; float dd = d.SqrLength; if (dd < best) { best = dd; seg = i; } }
            if (seg < 0) { r = default; return false; }
            r = OnSegment(q, seg); return true;
        }

        /// <summary>Projection against one segment and, if the point belongs to a neighbour, that neighbour.</summary>
        public Projection OnSegment(Vec2 q, int seg)
        {
            float f0 = Vec2.Dot(q - Points[seg], Tangents[seg]), f1 = Vec2.Dot(q - Points[seg + 1], Tangents[seg + 1]);
            if (f0 < 0f && seg > 0) { seg--; f1 = f0; f0 = Vec2.Dot(q - Points[seg], Tangents[seg]); }
            else if (f1 > 0f && seg < Points.Length - 2) { seg++; f0 = f1; f1 = Vec2.Dot(q - Points[seg + 1], Tangents[seg + 1]); }
            var r = new Projection { Segment = seg };
            if (f0 < 0f) { r.Station = Stations[seg]; r.Left = Tangents[seg].Perp; r.Lateral = Vec2.Dot(q - Points[seg], r.Left); r.Overshoot = seg == 0 ? -f0 : 0f; r.AtStart = true; return r; }
            if (f1 > 0f) { r.Station = Stations[seg + 1]; r.Left = Tangents[seg + 1].Perp; r.Lateral = Vec2.Dot(q - Points[seg + 1], r.Left); r.Overshoot = seg == Points.Length - 2 ? f1 : 0f; return r; }
            float den = f0 - f1, t = den > 1e-9f ? f0 / den : 0f; Vec2 c = Vec2.Lerp(Points[seg], Points[seg + 1], t), n = Vec2.Lerp(Tangents[seg], Tangents[seg + 1], t).Normalized.Perp;
            r.Station = Stations[seg] + (Stations[seg + 1] - Stations[seg]) * t; r.Lateral = Vec2.Dot(q - c, n); r.Left = n; return r;
        }

        int SegmentAt(float station)
        {
            int lo = 0, hi = Points.Length - 1; while (hi - lo > 1) { int m = (lo + hi) >> 1; if (Stations[m] <= station) lo = m; else hi = m; }
            return lo;
        }
        /// <summary>Point and unit tangent at a station; stations outside the line continue straight.</summary>
        public Vec2 PointAt(float station, out Vec2 tangent)
        {
            int n = Points.Length - 1;
            if (station <= 0f) { tangent = Tangents[0]; return Points[0] + tangent * station; }
            if (station >= Length) { tangent = Tangents[n]; return Points[n] + tangent * (station - Length); }
            int i = SegmentAt(station); float t = (station - Stations[i]) / (Stations[i + 1] - Stations[i]); tangent = Vec2.Lerp(Tangents[i], Tangents[i + 1], t).Normalized;
            return Vec2.Lerp(Points[i], Points[i + 1], t);
        }
        /// <summary>Signed curvature, 1/m, positive when the line bends left.</summary>
        public float CurvatureAt(float station)
        {
            int i = SegmentAt(MathX.Clamp(station, 0f, Length)); float ds = Stations[i + 1] - Stations[i];
            return MathF.Asin(MathX.Clamp(Vec2.Cross(Tangents[i], Tangents[i + 1]), -1f, 1f)) / MathF.Max(0.1f, ds);
        }
    }
}
