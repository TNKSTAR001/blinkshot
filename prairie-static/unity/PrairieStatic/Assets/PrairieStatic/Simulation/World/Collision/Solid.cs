using System;

namespace PrairieStatic.Sim.Geography
{
    /// <summary>
    /// A box, upright-in-its-own-frame cylinder or sphere placed in the world, and the exact geometry questions collision asks of it.
    /// Works relative to the centre so that a float still resolves millimetres 30 km from the origin.
    /// </summary>
    public struct Solid
    {
        public ColliderShape Kind;
        /// <summary>Centre, and the world directions of the local axes.</summary>
        public Vec3 C, X, Y, Z;
        /// <summary>Half extents; a cylinder uses X as radius and Y as half height, a sphere X as radius.</summary>
        public Vec3 H;

        public Solid(ColliderShape kind, in Pose3 pose, in Vec3 half)
        {
            Kind = kind; C = pose.Position; Quat q = pose.Rotation.Normalized; X = q.Rotate(Vec3.Right); Y = q.Rotate(Vec3.Up); Z = q.Rotate(Vec3.Forward); H = new Vec3(MathF.Abs(half.X), MathF.Abs(half.Y), MathF.Abs(half.Z));
        }
        public Vec3 ToLocal(in Vec3 p) { Vec3 d = p - C; return new Vec3(Vec3.Dot(d, X), Vec3.Dot(d, Y), Vec3.Dot(d, Z)); }
        public Vec3 ToWorld(in Vec3 l) => C + X * l.X + Y * l.Y + Z * l.Z;
        Vec3 Direction(in Vec3 l) => X * l.X + Y * l.Y + Z * l.Z;

        /// <summary>Half the width of the shape measured along a unit direction.</summary>
        public float Extent(in Vec3 a)
        {
            if (Kind == ColliderShape.Sphere) return H.X; float y = MathF.Abs(Vec3.Dot(a, Y)); if (Kind == ColliderShape.Cylinder) return y * H.Y + H.X * MathF.Sqrt(MathF.Max(0f, 1f - y * y));
            return MathF.Abs(Vec3.Dot(a, X)) * H.X + y * H.Y + MathF.Abs(Vec3.Dot(a, Z)) * H.Z;
        }
        public Aabb Bounds() { var e = new Vec3(Extent(Vec3.Right), Extent(Vec3.Up), Extent(Vec3.Forward)); return new Aabb(C - e, C + e); }

        /// <summary>Signed distance to the surface (negative inside), the nearest surface point and the outward normal there.</summary>
        public float Nearest(in Vec3 p, out Vec3 point, out Vec3 normal)
        {
            if (Kind == ColliderShape.Sphere) { Vec3 d = p - C; float l = d.Length; normal = l > 1e-6f ? d / l : Vec3.Up; point = C + normal * H.X; return l - H.X; }
            Vec3 q = ToLocal(p), n; float dist;
            if (Kind == ColliderShape.Cylinder)
            {
                float rd = MathF.Sqrt(q.X * q.X + q.Z * q.Z), dr = rd - H.X, dy = MathF.Abs(q.Y) - H.Y, up = q.Y < 0f ? -1f : 1f; Vec3 radial = rd > 1e-6f ? new Vec3(q.X / rd, 0f, q.Z / rd) : Vec3.Right;
                if (dr <= 0f && dy <= 0f) { if (dr > dy) { n = radial; dist = dr; } else { n = new Vec3(0f, up, 0f); dist = dy; } }
                else { float a = MathF.Max(0f, dr), b = MathF.Max(0f, dy); dist = MathF.Sqrt(a * a + b * b); n = dist > 1e-6f ? (radial * a + new Vec3(0f, up * b, 0f)) / dist : radial; }
                normal = Direction(n); point = p - normal * dist; return dist;
            }
            var c = new Vec3(MathX.Clamp(q.X, -H.X, H.X), MathX.Clamp(q.Y, -H.Y, H.Y), MathX.Clamp(q.Z, -H.Z, H.Z)); Vec3 off = q - c; dist = off.Length; if (dist > 1e-6f) { normal = Direction(off / dist); point = ToWorld(c); return dist; }
            float px = H.X - MathF.Abs(q.X), py = H.Y - MathF.Abs(q.Y), pz = H.Z - MathF.Abs(q.Z);
            if (px <= py && px <= pz) { n = new Vec3(q.X < 0f ? -1f : 1f, 0f, 0f); dist = -px; } else if (py <= pz) { n = new Vec3(0f, q.Y < 0f ? -1f : 1f, 0f); dist = -py; } else { n = new Vec3(0f, 0f, q.Z < 0f ? -1f : 1f); dist = -pz; }
            normal = Direction(n); point = p - normal * dist; return dist;
        }

        /// <summary>Distance along a unit ray to where it enters the shape. A ray that starts inside reports 0 and a normal facing back.</summary>
        public bool Ray(in Vec3 origin, in Vec3 dir, float max, out float t, out Vec3 normal)
        {
            t = 0f; normal = -dir; Vec3 o = ToLocal(origin), d = new Vec3(Vec3.Dot(dir, X), Vec3.Dot(dir, Y), Vec3.Dot(dir, Z));
            if (Kind == ColliderShape.Sphere)
            {
                float b = Vec3.Dot(o, d), c = o.SqrLength - H.X * H.X; if (c <= 0f) return true; if (b >= 0f) return false; float disc = b * b - c; if (disc < 0f) return false; t = -b - MathF.Sqrt(disc); if (t > max) return false; normal = Direction((o + d * t) / H.X); return true;
            }
            float near = float.NegativeInfinity, far = float.PositiveInfinity; Vec3 n = Vec3.Zero;
            if (Kind == ColliderShape.Cylinder)
            {
                if (!Slab(o.Y, d.Y, H.Y, new Vec3(0f, 1f, 0f), ref near, ref far, ref n)) return false; float a = d.X * d.X + d.Z * d.Z, c = o.X * o.X + o.Z * o.Z - H.X * H.X;
                if (a < 1e-12f) { if (c > 0f) return false; }
                else
                {
                    float b = o.X * d.X + o.Z * d.Z, disc = b * b - a * c; if (disc < 0f) return false; float s = MathF.Sqrt(disc), t0 = (-b - s) / a, t1 = (-b + s) / a; if (t0 > near) { near = t0; n = new Vec3((o.X + d.X * t0) / MathF.Max(H.X, 1e-6f), 0f, (o.Z + d.Z * t0) / MathF.Max(H.X, 1e-6f)); }
                    far = MathF.Min(far, t1);
                }
            }
            else if (!Slab(o.X, d.X, H.X, new Vec3(1f, 0f, 0f), ref near, ref far, ref n) || !Slab(o.Y, d.Y, H.Y, new Vec3(0f, 1f, 0f), ref near, ref far, ref n) || !Slab(o.Z, d.Z, H.Z, new Vec3(0f, 0f, 1f), ref near, ref far, ref n)) return false;
            if (near > far || far < 0f || near > max) return false; if (near <= 0f) return true; t = near; normal = Direction(n); return true;
        }
        static bool Slab(float o, float d, float h, Vec3 axis, ref float near, ref float far, ref Vec3 n)
        {
            if (MathF.Abs(d) < 1e-9f) return MathF.Abs(o) <= h; float a = (-h - o) / d, b = (h - o) / d; if (a > b) (a, b) = (b, a); if (a > near) { near = a; n = axis * (d > 0f ? -1f : 1f); } if (b < far) far = b; return near <= far;
        }

        /// <summary>
        /// Overlap of a query box with this shape: the smallest push that would separate them, its direction out of this shape, and a point in
        /// the middle of the touching area. False when they are apart.
        /// </summary>
        public bool Meets(in Solid box, out Vec3 normal, out float depth, out Vec3 point)
        {
            normal = Vec3.Up; depth = 0f; point = C; Vec3 between = box.C - C;
            if (Kind == ColliderShape.Sphere) { float d = box.Nearest(C, out _, out Vec3 away); if (d >= H.X) return false; normal = -away; depth = H.X - d; point = C + normal * H.X; return true; }
            var best = new Axis { Depth = float.MaxValue }; bool round = Kind == ColliderShape.Cylinder;
            if (!best.Try(this, box, between, Y, 1, 0f) || !best.Try(this, box, between, box.X, 3, 0f) || !best.Try(this, box, between, box.Y, 4, 0f) || !best.Try(this, box, between, box.Z, 5, 0f)) return false;
            if (!round && (!best.Try(this, box, between, X, 0, 0f) || !best.Try(this, box, between, Z, 2, 0f))) return false;
            // Edge against edge, or a box edge against the side of a cylinder. A face wins unless an edge is clearly the shorter way out.
            for (int i = 0; i < 3; i++) { Vec3 mine = i == 0 ? Y : i == 1 ? X : Z; if (round && i > 0) break; for (int k = 0; k < 3; k++) if (!best.Try(this, box, between, Vec3.Cross(mine, k == 0 ? box.X : k == 1 ? box.Y : box.Z), 6 + i * 3 + k, 0.002f)) return false; }
            if (round)
            {
                // A corner of the box against the side: the separating direction runs from the axis to that corner.
                for (int i = 0; i < 8; i++) { Vec3 v = box.Corner(i) - C; if (!best.Try(this, box, between, v - Y * Vec3.Dot(v, Y), 20, 0.0005f)) return false; }
                // The directions above miss a rim against an edge, so make sure the two really share a point.
                if (!Share(box, out Vec3 common)) return false; normal = best.Dir; depth = best.Depth; float lift = Vec3.Dot(normal, Y);
                if (MathF.Abs(lift) > 0.7f) { Vec3 q = ToLocal(common); point = ToWorld(new Vec3(q.X, lift > 0f ? H.Y : -H.Y, q.Z)); return true; }
                float mid = Vec3.Dot(between, Y), half = box.Extent(Y), lo = MathF.Max(-H.Y, mid - half), hi = MathF.Min(H.Y, mid + half); Vec3 side = (normal - Y * lift).Normalized; point = C + Y * (0.5f * (lo + hi)) + side * H.X; return true;
            }
            normal = best.Dir; depth = best.Depth;
            if (best.Index < 3) point = Patch(this, box, normal, depth); else if (best.Index < 6) point = Patch(box, this, -normal, depth);
            else { Edge(this, (best.Index - 6) / 3, normal, out Vec3 a0, out Vec3 a1); Edge(box, (best.Index - 6) % 3 == 0 ? 1 : (best.Index - 6) % 3 == 1 ? 0 : 2, -normal, out Vec3 b0, out Vec3 b1); MathX.SegmentSegmentDistance(a0, a1, b0, b1, out float s, out float u); point = (Vec3.Lerp(a0, a1, s) + Vec3.Lerp(b0, b1, u)) * 0.5f; }
            return true;
        }

        struct Axis
        {
            public Vec3 Dir; public float Depth; public int Index; float _score;
            /// <summary>False when the direction separates the shapes; otherwise remembers it if it is the shortest way out so far.</summary>
            public bool Try(in Solid a, in Solid b, in Vec3 between, Vec3 dir, int index, float handicap)
            {
                float l = dir.Length; if (l < 1e-4f) return true; dir = dir / l; float d = Vec3.Dot(between, dir), gap = a.Extent(dir) + b.Extent(dir) - MathF.Abs(d); if (gap <= 0f) return false;
                float score = gap * (handicap > 0f ? 1.02f : 1f) + handicap; if (_score == 0f || score < _score) { _score = MathF.Max(score, 1e-9f); Depth = gap; Dir = d < 0f ? -dir : dir; Index = index; } return true;
            }
        }
        public Vec3 Corner(int i) => ToWorld(new Vec3((i & 1) == 0 ? -H.X : H.X, (i & 2) == 0 ? -H.Y : H.Y, (i & 4) == 0 ? -H.Z : H.Z));

        /// <summary>Alternating projection between two convex shapes: ends at a common point when they overlap and at the closest pair when they do not.</summary>
        bool Share(in Solid box, out Vec3 common)
        {
            Vec3 p = box.C; for (int i = 0; i < 24; i++) { if (Nearest(p, out Vec3 a, out _) > 0f) p = a; if (box.Nearest(p, out Vec3 b, out _) <= 1e-4f) { common = p; return true; } if ((b - p).SqrLength < 1e-8f) break; p = b; }
            common = p; return Nearest(p, out _, out _) <= 0.003f;
        }

        /// <summary>The edge of a box along one axis (0 = Y, 1 = X, 2 = Z) that lies farthest in a direction.</summary>
        static void Edge(in Solid s, int axis, in Vec3 dir, out Vec3 a, out Vec3 b)
        {
            Vec3 l = new Vec3(Vec3.Dot(dir, s.X) >= 0f ? s.H.X : -s.H.X, Vec3.Dot(dir, s.Y) >= 0f ? s.H.Y : -s.H.Y, Vec3.Dot(dir, s.Z) >= 0f ? s.H.Z : -s.H.Z), m = l; if (axis == 0) { l.Y = -s.H.Y; m.Y = s.H.Y; } else if (axis == 1) { l.X = -s.H.X; m.X = s.H.X; } else { l.Z = -s.H.Z; m.Z = s.H.Z; } a = s.ToWorld(l); b = s.ToWorld(m);
        }

        /// <summary>
        /// Middle of the area where a face of one box, whose outward normal is given, presses into the other: the opposing face clipped to the
        /// reference face, weighted by how deep each corner sits.
        /// </summary>
        static Vec3 Patch(in Solid face, in Solid other, in Vec3 n, float depth)
        {
            float nx = Vec3.Dot(n, face.X), ny = Vec3.Dot(n, face.Y), nz = Vec3.Dot(n, face.Z); int axis = MathF.Abs(nx) > MathF.Abs(ny) ? (MathF.Abs(nx) > MathF.Abs(nz) ? 0 : 2) : MathF.Abs(ny) > MathF.Abs(nz) ? 1 : 2; Vec3 u = axis == 0 ? face.Y : face.X, v = axis == 2 ? face.Y : face.Z; float hu = axis == 0 ? face.H.Y : face.H.X, hv = axis == 2 ? face.H.Y : face.H.Z, hn = axis == 0 ? face.H.X : axis == 1 ? face.H.Y : face.H.Z;
            float ox = Vec3.Dot(n, other.X), oy = Vec3.Dot(n, other.Y), oz = Vec3.Dot(n, other.Z); int inc = MathF.Abs(ox) > MathF.Abs(oy) ? (MathF.Abs(ox) > MathF.Abs(oz) ? 0 : 2) : MathF.Abs(oy) > MathF.Abs(oz) ? 1 : 2; float sign = (inc == 0 ? ox : inc == 1 ? oy : oz) > 0f ? -1f : 1f;
            Vec3 centre = other.C + (inc == 0 ? other.X * other.H.X : inc == 1 ? other.Y * other.H.Y : other.Z * other.H.Z) * sign, eu = inc == 0 ? other.Y * other.H.Y : other.X * other.H.X, ev = inc == 2 ? other.Y * other.H.Y : other.Z * other.H.Z;
            Span<Vec3> poly = stackalloc Vec3[12], next = stackalloc Vec3[12]; poly[0] = Flat(centre + eu + ev, face.C, u, v, n); poly[1] = Flat(centre - eu + ev, face.C, u, v, n); poly[2] = Flat(centre - eu - ev, face.C, u, v, n); poly[3] = Flat(centre + eu - ev, face.C, u, v, n); int count = 4;
            for (int side = 0; side < 4 && count > 0; side++)
            {
                int k = 0; for (int i = 0; i < count; i++)
                {
                    Vec3 a = poly[i], b = poly[(i + 1) % count]; float da = Past(a, side, hu, hv), db = Past(b, side, hu, hv); if (da <= 0f && k < 12) next[k++] = a; if (da * db < 0f && k < 12) next[k++] = Vec3.Lerp(a, b, da / (da - db));
                }
                count = k; next.Slice(0, k).CopyTo(poly);
            }
            Vec3 sum = Vec3.Zero; float weight = 0f; for (int i = 0; i < count; i++) { float w = hn - poly[i].Z; if (w < 0f) continue; w += 1e-4f; sum += poly[i] * w; weight += w; }
            if (weight <= 0f) return centre; sum = sum / weight; return face.C + u * sum.X + v * sum.Y + n * (hn - 0.5f * depth);
        }
        static Vec3 Flat(in Vec3 p, in Vec3 c, in Vec3 u, in Vec3 v, in Vec3 n) { Vec3 d = p - c; return new Vec3(Vec3.Dot(d, u), Vec3.Dot(d, v), Vec3.Dot(d, n)); }
        static float Past(in Vec3 p, int side, float hu, float hv) => side == 0 ? p.X - hu : side == 1 ? -p.X - hu : side == 2 ? p.Y - hv : -p.Y - hv;
    }
}
