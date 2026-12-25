using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>
    /// Everything one canvas draws, in its own space: a vertex array, an index array and a list of batches. Rebuilt only when something in it changed. Canvases inside
    /// this one are separate streams, called at their place in the order, so a lively one does not disturb a still one.
    /// </summary>
    internal sealed class CanvasStream
    {
        internal struct Batch
        {
            public Texture Texture; public Material Material; public Canvas Nested; public int ClipPage, StylePage, First, Count; public float X0, Y0, X1, Y1;
            /// <summary>What applies to a nested canvas from outside: opacity of the groups around it and the clip it sits in.</summary>
            public float Alpha; public int Clip;
        }
        /// <summary>Placement in canvas space: x' = A x + B y + C, y' = D x + E y + F.</summary>
        struct Flat
        {
            public float A, B, C, D, E, F;
            public Flat(in Matrix4x4 m) { A = m.m00; B = m.m01; C = m.m03; D = m.m10; E = m.m11; F = m.m13; }
            public bool Near(in Flat o) => Math.Abs(A - o.A) < 1e-5f && Math.Abs(B - o.B) < 1e-5f && Math.Abs(D - o.D) < 1e-5f && Math.Abs(E - o.E) < 1e-5f && Math.Abs(C - o.C) < 2e-3f && Math.Abs(F - o.F) < 2e-3f;
        }
        struct Item { public CanvasRenderer R; public RectTransform T; public Flat At; public float Alpha; public int Clip, Seen, Mesh, Batch, Vertex; }
        internal struct Clip { public float X0, Y0, X1, Y1, Kx, Ky, Bias; public static readonly Clip None = new Clip { X0 = -1e9f, Y0 = -1e9f, X1 = 1e9f, Y1 = 1e9f, Kx = 1f, Ky = 1f, Bias = 1f }; }
        struct Watched { public RectTransform T; public Flat At; public int Seen; }

        /// <summary>Entries per page of the clip and style tables. Entry 0 of every page means "none".</summary>
        public const int PageSize = 128;

        internal readonly List<Graphic> graphics = new List<Graphic>(); Item[] items = new Item[32]; int itemCount; readonly List<Watched> others = new List<Watched>();
        internal Batch[] batches = new Batch[8]; internal int batchCount; int floor;
        internal UiVertex[] vertices = Array.Empty<UiVertex>(); internal int[] indices = Array.Empty<int>(); internal int vertexCount, indexCount;
        internal Clip[] clips = new Clip[8]; internal int clipCount; internal readonly List<TextStyle> styles = new List<TextStyle>();
        /// <summary>Raised by anything that changes what is drawn.</summary>
        internal bool dirty = true;
        /// <summary>Counts rebuilds; the renderer uploads when it has seen an older number.</summary>
        internal int version;
        internal object gpu;
        int drawOrder; Matrix4x4 toCanvas; float pixelsPerUnit; Rect screen;

        /// <summary>True when a mesh changed or something moved relative to the canvas. Moving the canvas itself changes nothing in here.</summary>
        public bool Moved(Canvas canvas)
        {
            bool have = false; Matrix4x4 inverse = default;
            for (int i = 0; i < itemCount; i++)
            {
                ref Item it = ref items[i]; if (it.R.geometry.version != it.Mesh) return true; if (it.T.version == it.Seen) continue; if (!have) { inverse = canvas.rt.worldToLocalMatrix; have = true; }
                if (!new Flat(inverse * it.T.LocalToWorld).Near(it.At)) return true; it.Seen = it.T.version;
            }
            for (int i = 0; i < others.Count; i++)
            {
                var o = others[i]; if (o.T.version == o.Seen) continue; if (!have) { inverse = canvas.rt.worldToLocalMatrix; have = true; } if (!new Flat(inverse * o.T.LocalToWorld).Near(o.At)) return true; o.Seen = o.T.version; others[i] = o;
            }
            return false;
        }

        public void Build(Canvas canvas)
        {
            for (int i = 0; i < itemCount; i++) items[i].R.order = -1; Array.Clear(items, 0, itemCount); Array.Clear(batches, 0, batchCount);
            graphics.Clear(); others.Clear(); itemCount = batchCount = clipCount = floor = vertexCount = indexCount = drawOrder = 0; styles.Clear(); dirty = false; version++;
            var root = canvas.rt; toCanvas = root.worldToLocalMatrix; NewClip(Clip.None); styles.Add(TextStyle.Plain);
            Matrix4x4 m = root.LocalToWorld; pixelsPerUnit = canvas.renderMode == RenderMode.WorldSpace ? canvas.scaleFactor * 4f : Mathf.Max(1e-4f, Mathf.Sqrt(m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20));
            if (canvas.renderMode == RenderMode.ScreenSpaceCamera) pixelsPerUnit = canvas.scaleFactor; screen = canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.isRootCanvas ? root.rect : default;
            int clip = 0; if (root.graphic != null) Add(root.graphic, root, 1f, 0); if (root.mask != null) clip = Narrow(0, root.mask);
            for (int i = 0; i < root.kids.Count; i++) Visit(root.kids[i], 1f, clip); Emit();
        }
        void Watch(RectTransform t) => others.Add(new Watched { T = t, At = new Flat(toCanvas * t.LocalToWorld), Seen = t.version });

        void Visit(Transform t, float alpha, int clip)
        {
            if (!t.go.activeInTree) return;
            if (t is RectTransform r)
            {
                if (r.canvas != null)
                {
                    // Canvases with their own sorting are drawn by the system; the others here, between what comes before and after them.
                    if (r.canvas.StandsAlone) return; if (batchCount == batches.Length) Array.Resize(ref batches, batchCount * 2); batches[batchCount++] = new Batch { Nested = r.canvas, Alpha = alpha, Clip = clip }; floor = batchCount; return;
                }
                if (r.group != null) alpha = r.group.ignoreParentGroups ? r.group.alpha : alpha * r.group.alpha;
                if (r.graphic != null) Add(r.graphic, r, alpha, clip); if (r.mask != null) { Watch(r); clip = Narrow(clip, r.mask); }
            }
            var kids = t.kids; for (int i = 0; i < kids.Count; i++) Visit(kids[i], alpha, clip);
        }

        void Add(Graphic g, RectTransform t, float alpha, int clip)
        {
            graphics.Add(g); var cr = g.canvasRenderer; cr.order = drawOrder++; if (g is MaskableGraphic mg && !mg.maskable) clip = 0;
            if (itemCount == items.Length) Array.Resize(ref items, itemCount * 2); ref Item it = ref items[itemCount++]; it.R = cr; it.T = t; it.Alpha = alpha; it.Clip = clip; it.Batch = -1; it.At = new Flat(toCanvas * t.LocalToWorld); it.Seen = t.version; it.Mesh = cr.geometry.version;
        }

        int NewClip(in Clip c)
        {
            // Entry 0 of a page stays "none" so that unclipped graphics fit any page.
            if (clipCount > 0 && clipCount % PageSize == 0) { if (clipCount == clips.Length) Array.Resize(ref clips, clipCount * 2); clips[clipCount++] = Clip.None; }
            if (clipCount == clips.Length) Array.Resize(ref clips, clipCount * 2); clips[clipCount] = c; return clipCount++;
        }
        int Narrow(int outer, RectMask2D mask)
        {
            Rect r = mask.ClipRect(toCanvas, false); Clip o = clips[outer]; var c = new Clip { X0 = r.xMin, Y0 = r.yMin, X1 = r.xMax, Y1 = r.yMax }; Vector2Int s = mask.softness;
            c.Kx = s.x > 0 ? 1f / s.x : pixelsPerUnit; c.Ky = s.y > 0 ? 1f / s.y : pixelsPerUnit; c.Bias = s.x > 0 || s.y > 0 ? 0f : 0.5f;
            if (outer != 0)
            {
                c.X0 = Mathf.Max(c.X0, o.X0); c.Y0 = Mathf.Max(c.Y0, o.Y0); c.X1 = Mathf.Min(c.X1, o.X1); c.Y1 = Mathf.Min(c.Y1, o.Y1); if (o.Bias == 0f && c.Bias != 0f) { c.Kx = o.Kx; c.Ky = o.Ky; c.Bias = 0f; }
            }
            return NewClip(c);
        }
        int StyleIndex(TextStyle s)
        {
            for (int i = styles.Count - 1; i >= 0; i--) if (styles[i].Same(s)) return i; if (styles.Count % PageSize == 0) styles.Add(TextStyle.Plain); styles.Add(s); return styles.Count - 1;
        }

        // ---------------------------------------------------------------- vertices and batches

        void Emit()
        {
            int total = 0; for (int i = 0; i < itemCount; i++) total += items[i].R.geometry.vertexCount; if (vertices.Length < total) vertices = new UiVertex[Math.Max(total, vertices.Length * 3 / 2)];
            for (int i = 0; i < itemCount; i++) Place(ref items[i]);
            int at = 0; for (int b = 0; b < batchCount; b++) { batches[b].First = at; at += batches[b].Count; batches[b].Count = 0; }
            indexCount = at; if (indices.Length < at) indices = new int[Math.Max(at, indices.Length * 3 / 2)];
            for (int i = 0; i < itemCount; i++)
            {
                ref Item it = ref items[i]; if (it.Batch < 0) continue; ref Batch b = ref batches[it.Batch]; var g = it.R.geometry; int to = b.First + b.Count, from = it.Vertex; var src = g.t; for (int k = 0; k < g.indexCount; k++) indices[to + k] = src[k] + from; b.Count += g.indexCount;
            }
        }

        void Place(ref Item it)
        {
            var cr = it.R; var g = cr.geometry; int n = g.vertexCount; Color tint = cr.tint; float alpha = it.Alpha * tint.a; if (n == 0 || g.indexCount == 0 || cr.hidden || alpha <= 0.001f) return;
            float a = it.At.A, b = it.At.B, c = it.At.C, d = it.At.D, e = it.At.E, f = it.At.F, x0 = float.MaxValue, y0 = x0, x1 = -x0, y1 = -x0;
            var material = cr.material; var texture = cr.texture; bool solid = !g.hasModes && material == null && (texture == null || ReferenceEquals(texture, Texture2D.whiteTexture)); int style = 0; if (g.hasModes) { texture = null; if (cr.style != null) style = StyleIndex(cr.style); }
            byte clipByte = (byte)(it.Clip % PageSize), styleByte = (byte)(style % PageSize); var dst = vertices.AsSpan(vertexCount, n); var src = g.v.AsSpan(0, n);
            bool plain = alpha >= 0.999f && tint.r == 1f && tint.g == 1f && tint.b == 1f; int ka = (int)(Mathf.Clamp01(alpha) * 256f + 0.5f), kr = Scale(tint.r), kg = Scale(tint.g), kb = Scale(tint.b);
            for (int i = 0; i < n; i++)
            {
                ref UiVertex s = ref src[i]; ref UiVertex o = ref dst[i]; float x = a * s.X + b * s.Y + c, y = d * s.X + e * s.Y + f; o.X = x; o.Y = y; o.U = s.U; o.V = s.V;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                Color32 q = s.Color; if (!plain) { q.r = Times(q.r, kr); q.g = Times(q.g, kg); q.b = Times(q.b, kb); q.a = Times(q.a, ka); } o.Color = q; o.Clip = clipByte; o.Style = styleByte; o.Mode = solid ? PaintMode.Solid : s.Mode; o.Extra = s.Extra;
            }
            ref Clip k = ref clips[it.Clip]; if (it.Clip != 0 && (x1 <= k.X0 || y1 <= k.Y0 || x0 >= k.X1 || y0 >= k.Y1)) return;
            // Off screen: nothing to draw. Canvas space is centred on the screen here.
            if (screen.width > 0f && (x1 < screen.xMin - 1f || y1 < screen.yMin - 1f || x0 > screen.xMax + 1f || y0 > screen.yMax + 1f)) return;
            // A clipped graphic only covers what shows.
            if (it.Clip != 0) { x0 = Mathf.Max(x0, k.X0); y0 = Mathf.Max(y0, k.Y0); x1 = Mathf.Min(x1, k.X1); y1 = Mathf.Min(y1, k.Y1); }
            it.Vertex = vertexCount; vertexCount += n; it.Batch = Join(solid ? null : texture, material, it.Clip == 0 ? -1 : it.Clip / PageSize, style == 0 ? -1 : style / PageSize, x0, y0, x1, y1); batches[it.Batch].Count += g.indexCount;
        }
        static int Scale(float v) => (int)(Mathf.Max(0f, v) * 256f + 0.5f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static byte Times(byte v, int k) { int r = v * k + 128 >> 8; return (byte)(r > 255 ? 255 : r); }

        /// <summary>
        /// Finds the earliest place a graphic can be drawn without passing under something that must stay below it: walk back over the batches, take the first that fits, stop at
        /// the first that overlaps.
        /// </summary>
        int Join(Texture texture, Material material, int clipPage, int stylePage, float x0, float y0, float x1, float y1)
        {
            for (int i = batchCount - 1; i >= floor; i--)
            {
                ref Batch b = ref batches[i]; bool fits = ReferenceEquals(b.Material, material) && (ReferenceEquals(b.Texture, texture) || material == null && (texture == null || b.Texture == null)) && (clipPage < 0 || b.ClipPage < 0 || clipPage == b.ClipPage) && (stylePage < 0 || b.StylePage < 0 || stylePage == b.StylePage);
                if (fits)
                {
                    if (texture != null) b.Texture = texture; if (clipPage >= 0) b.ClipPage = clipPage; if (stylePage >= 0) b.StylePage = stylePage; if (x0 < b.X0) b.X0 = x0; if (y0 < b.Y0) b.Y0 = y0; if (x1 > b.X1) b.X1 = x1; if (y1 > b.Y1) b.Y1 = y1; return i;
                }
                if (x0 < b.X1 && x1 > b.X0 && y0 < b.Y1 && y1 > b.Y0) break;
            }
            if (batchCount == batches.Length) Array.Resize(ref batches, batchCount * 2); batches[batchCount] = new Batch { Texture = texture, Material = material, ClipPage = clipPage, StylePage = stylePage, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 }; return batchCount++;
        }
    }
}
