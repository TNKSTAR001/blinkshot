using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    public enum SolidShape : byte { Box, Prism, Cylinder, Cone }
    /// <summary>Which finish a solid takes: the part's own surface, painted trim, bare framing, dark hardware, glass, or an accent colour.</summary>
    public enum SolidTone : byte { Main, Trim, Bare, Dark, Glass, Accent }

    /// <summary>
    /// One convex piece of a component, in the component's own frame. Box: HalfExtents. Prism: outline in the local XY plane extruded by
    /// +-HalfExtents.Z. Cylinder and cone: axis along local Y, HalfExtents.X bottom radius, .Z top radius, .Y half length.
    /// </summary>
    public struct SolidPart
    {
        public SolidShape Shape; public SolidTone Tone; public MaterialKind Material; public Pose3 Local; public Vec3 HalfExtents; public int OutlineStart, OutlineCount;
    }

    /// <summary>Reusable output of ComponentShapes.Build.</summary>
    public sealed class ComponentShape
    {
        public readonly List<SolidPart> Parts = new List<SolidPart>(128);
        /// <summary>Outline points of prisms, counter-clockwise with X right and Y up.</summary>
        public readonly List<Vec2> Outlines = new List<Vec2>(256);
        internal readonly List<Vec2> Panel = new List<Vec2>(8), ClipA = new List<Vec2>(16), ClipB = new List<Vec2>(16);
        internal MaterialKind Material;
        public void Clear() { Parts.Clear(); Outlines.Clear(); }

        internal void Box(Vec3 min, Vec3 max, SolidTone tone = SolidTone.Main, MaterialKind? material = null) => Oriented((min + max) * 0.5f, Quat.Identity, (max - min) * 0.5f, tone, material);
        internal void Oriented(Vec3 center, Quat rotation, Vec3 half, SolidTone tone = SolidTone.Main, MaterialKind? material = null)
        {
            if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f) return; Parts.Add(new SolidPart { Shape = SolidShape.Box, Tone = tone, Material = material ?? Material, Local = new Pose3(center, rotation), HalfExtents = half });
        }
        /// <summary>Extrudes a polygon through z0..z1.</summary>
        internal void Prism(List<Vec2> outline, float z0, float z1, SolidTone tone = SolidTone.Main, MaterialKind? material = null) => Prism(outline, new Pose3(new Vec3(0, 0, (z0 + z1) * 0.5f), Quat.Identity), (z1 - z0) * 0.5f, tone, material);
        internal void Prism(List<Vec2> outline, Pose3 pose, float halfDepth, SolidTone tone = SolidTone.Main, MaterialKind? material = null)
        {
            if (outline.Count < 3 || halfDepth <= 0f) return; int start = Outlines.Count; Outlines.AddRange(outline);
            Parts.Add(new SolidPart { Shape = SolidShape.Prism, Tone = tone, Material = material ?? Material, Local = pose, HalfExtents = new Vec3(0, 0, halfDepth), OutlineStart = start, OutlineCount = outline.Count });
        }
        internal void Quad(Vec2 a, Vec2 b, Vec2 c, Vec2 d, float z0, float z1, SolidTone tone = SolidTone.Main, MaterialKind? material = null) { ClipB.Clear(); ClipB.Add(a); ClipB.Add(b); ClipB.Add(c); ClipB.Add(d); Prism(ClipB, z0, z1, tone, material); }
        /// <summary>Round bar between two points; different end radii make a cone.</summary>
        internal void Rod(Vec3 a, Vec3 b, float radiusA, float radiusB, SolidTone tone = SolidTone.Main, MaterialKind? material = null)
        {
            Vec3 d = b - a; float l = d.Length; if (l < 1e-4f) return;
            Parts.Add(new SolidPart { Shape = MathF.Abs(radiusA - radiusB) < 1e-5f ? SolidShape.Cylinder : SolidShape.Cone, Tone = tone, Material = material ?? Material, Local = new Pose3((a + b) * 0.5f, Quat.FromTo(Vec3.Up, d)), HalfExtents = new Vec3(radiusA, l * 0.5f, radiusB) });
        }
        /// <summary>Rectangular bar between two points. Width is measured in the plane that contains <paramref name="side"/>, depth across it.</summary>
        internal void Bar(Vec3 a, Vec3 b, float width, float depth, Vec3 side, SolidTone tone = SolidTone.Main, MaterialKind? material = null)
        {
            Vec3 d = b - a; float l = d.Length; if (l < 1e-4f) return; Vec3 z = Vec3.Cross(d, side); if (z.SqrLength < 1e-8f) z = Vec3.Cross(d, MathF.Abs(d.Y) < 0.9f * l ? Vec3.Up : Vec3.Right);
            Vec3 y = Vec3.Cross(z, d); Oriented((a + b) * 0.5f, new Mat3(d.Normalized, y.Normalized, z.Normalized).ToQuat(), new Vec3(l * 0.5f, width * 0.5f, depth * 0.5f), tone, material);
        }

        /// <summary>Part of the panel outline between two heights, into ClipA. False when nothing is left.</summary>
        internal bool Strip(float y0, float y1) { Clip(Panel, ClipB, y0, 1f); Clip(ClipB, ClipA, y1, -1f); return ClipA.Count >= 3; }
        static void Clip(List<Vec2> src, List<Vec2> dst, float y, float keepAbove)
        {
            dst.Clear(); int n = src.Count;
            for (int i = 0; i < n; i++)
            {
                Vec2 a = src[i], b = src[(i + 1) % n]; float da = (a.Y - y) * keepAbove, db = (b.Y - y) * keepAbove;
                if (da >= 0f) dst.Add(a); if ((da > 0f && db < 0f) || (da < 0f && db > 0f)) dst.Add(Vec2.Lerp(a, b, da / (da - db)));
            }
        }
        /// <summary>Vertical extent of the panel outline at x.</summary>
        internal bool Column(float x, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue; int n = Panel.Count;
            for (int i = 0; i < n; i++)
            {
                Vec2 a = Panel[i], b = Panel[(i + 1) % n]; if ((a.X < x && b.X < x) || (a.X > x && b.X > x)) continue; float t = MathF.Abs(b.X - a.X) < 1e-6f ? 0f : (x - a.X) / (b.X - a.X);
                float y = a.Y + (b.Y - a.Y) * t; lo = MathF.Min(lo, y); hi = MathF.Max(hi, y); if (MathF.Abs(b.X - a.X) < 1e-6f) { lo = MathF.Min(lo, b.Y); hi = MathF.Max(hi, b.Y); }
            }
            return hi > lo;
        }
    }
}
