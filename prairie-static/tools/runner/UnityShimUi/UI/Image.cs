using System;
using UnityEngine.Sprites;

namespace UnityEngine.UI
{
    /// <summary>Shows a sprite: stretched, nine-sliced, tiled, or cut to a fill amount. Without a sprite it is a plain rectangle, whatever the type says.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class Image : MaskableGraphic, ILayoutElement, ICanvasRaycastFilter
    {
        public enum Type { Simple = 0, Sliced = 1, Tiled = 2, Filled = 3 }
        public enum FillMethod { Horizontal = 0, Vertical = 1, Radial90 = 2, Radial180 = 3, Radial360 = 4 }
        public enum OriginHorizontal { Left = 0, Right = 1 }
        public enum OriginVertical { Bottom = 0, Top = 1 }
        public enum Origin90 { BottomLeft = 0, TopLeft = 1, TopRight = 2, BottomRight = 3 }
        public enum Origin180 { Bottom = 0, Left = 1, Top = 2, Right = 3 }
        public enum Origin360 { Bottom = 0, Right = 1, Top = 2, Left = 3 }

        [SerializeField] Sprite m_Sprite; [SerializeField] Type m_Type; [SerializeField] bool m_PreserveAspect, m_FillCenter = true, m_FillClockwise = true; [SerializeField] FillMethod m_FillMethod = FillMethod.Radial360; [SerializeField] float m_FillAmount = 1f, m_PixelsPerUnitMultiplier = 1f; [SerializeField] int m_FillOrigin;
        Sprite m_Override; float alphaFloor;
        protected Image() { useLegacyMeshGeneration = false; }

        public Sprite sprite { get => m_Sprite; set { if (ReferenceEquals(m_Sprite, value)) return; bool texture = !m_Sprite || !value || m_Sprite.texture != value.texture; m_Sprite = value; SetVerticesDirty(); SetLayoutDirty(); if (texture) SetMaterialDirty(); } }
        public Sprite overrideSprite { get => Shown; set { if (ReferenceEquals(m_Override, value)) return; m_Override = value; SetAllDirty(); } }
        Sprite Shown => m_Override ? m_Override : m_Sprite ? m_Sprite : null;
        public Type type { get => m_Type; set { if (m_Type == value) return; m_Type = value; SetVerticesDirty(); } }
        public bool preserveAspect { get => m_PreserveAspect; set { if (m_PreserveAspect == value) return; m_PreserveAspect = value; SetVerticesDirty(); } }
        public bool fillCenter { get => m_FillCenter; set { if (m_FillCenter == value) return; m_FillCenter = value; SetVerticesDirty(); } }
        public FillMethod fillMethod { get => m_FillMethod; set { if (m_FillMethod == value) return; m_FillMethod = value; m_FillOrigin = 0; SetVerticesDirty(); } }
        public float fillAmount { get => m_FillAmount; set { value = Mathf.Clamp01(value); if (m_FillAmount == value) return; m_FillAmount = value; SetVerticesDirty(); } }
        public bool fillClockwise { get => m_FillClockwise; set { if (m_FillClockwise == value) return; m_FillClockwise = value; SetVerticesDirty(); } }
        /// <summary>Which side or corner the fill starts from; its meaning depends on the method, see the Origin enums.</summary>
        public int fillOrigin { get => m_FillOrigin; set { if (m_FillOrigin == value) return; m_FillOrigin = value; SetVerticesDirty(); } }
        /// <summary>Touches on parts of the sprite more transparent than this fall through. Needs a readable texture.</summary>
        public float alphaHitTestMinimumThreshold { get => alphaFloor; set => alphaFloor = value; }
        public bool useSpriteMesh { get; set; }
        public float pixelsPerUnitMultiplier { get => m_PixelsPerUnitMultiplier; set { value = Mathf.Max(0.01f, value); if (m_PixelsPerUnitMultiplier == value) return; m_PixelsPerUnitMultiplier = value; SetVerticesDirty(); } }
        public bool hasBorder => Shown is Sprite s && s && s.border.sqrMagnitude > 0f;
        /// <summary>Sprite pixels per canvas unit.</summary>
        public float pixelsPerUnit { get { var s = Shown; float a = s ? s.pixelsPerUnit : 100f, b = canvas ? canvas.referencePixelsPerUnit : 100f; return a / b; } }
        protected float multipliedPixelsPerUnit => pixelsPerUnit * m_PixelsPerUnitMultiplier;
        public override Texture mainTexture => Shown is Sprite s && s ? s.texture : material && material.HasProperty("_MainTex") && material.mainTexture ? material.mainTexture : Texture2D.whiteTexture;
        public void DisableSpriteOptimizations() { }

        public override void SetNativeSize() { var s = Shown; if (!s) return; rectTransform.anchorMax = rectTransform.anchorMin; rectTransform.sizeDelta = s.rect.size / pixelsPerUnit; SetAllDirty(); }
        protected override void OnCanvasHierarchyChanged() { base.OnCanvasHierarchyChanged(); if (canvas && (m_Type == Type.Sliced || m_Type == Type.Tiled)) SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper toFill)
        {
            var s = Shown; if (!s) { base.OnPopulateMesh(toFill); return; } toFill.Clear(); Rect r = GetPixelAdjustedRect();
            switch (m_Type)
            {
                case Type.Sliced: if (hasBorder) Grid(toFill, s, r, false); else Quad(toFill, r, s.OuterUv, Vector2.zero, Vector2.one); break;
                case Type.Tiled: Grid(toFill, s, r, true); break;
                case Type.Filled: Fill(toFill, m_PreserveAspect ? Fit(s, r) : r, s.OuterUv); break;
                default: Quad(toFill, m_PreserveAspect ? Fit(s, r) : r, s.OuterUv, Vector2.zero, Vector2.one); break;
            }
        }

        Rect Fit(Sprite s, Rect r)
        {
            Vector2 size = s.rect.size; if (size.x <= 0f || size.y <= 0f || r.height == 0f) return r; float want = size.x / size.y, have = r.width / r.height; Vector2 p = rectTransform.pivot;
            if (want > have) { float h = r.width / want; r.y += (r.height - h) * p.y; r.height = h; } else { float w = r.height * want; r.x += (r.width - w) * p.x; r.width = w; }
            return r;
        }
        /// <summary>Part of the rectangle, given as fractions, with matching texture coordinates.</summary>
        void Quad(VertexHelper vh, Rect r, Vector4 uv, Vector2 a, Vector2 b)
        {
            int i = vh.currentVertCount; Color32 c = color; Put(vh, r, uv, a, c); Put(vh, r, uv, new Vector2(a.x, b.y), c); Put(vh, r, uv, b, c); Put(vh, r, uv, new Vector2(b.x, a.y), c); vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i + 2, i + 3, i);
        }
        static void Put(VertexHelper vh, Rect r, Vector4 uv, Vector2 t, Color32 c) => vh.AddVert(new Vector3(r.x + r.width * t.x, r.y + r.height * t.y), c, new Vector2(Mathf.LerpUnclamped(uv.x, uv.z, t.x), Mathf.LerpUnclamped(uv.y, uv.w, t.y)));

        // ---------------------------------------------------------------- sliced and tiled

        struct Span { public float P0, P1, U0, U1; public bool Border; }
        static Span[] across = new Span[16], up = new Span[16];

        /// <summary>Cuts one axis into border, middle (stretched or repeated) and border.</summary>
        static int Cut(ref Span[] list, float start, float length, float low, float high, float uLow, float uInLow, float uInHigh, float uHigh, float tile)
        {
            int n = 0; if (low + high > length && low + high > 0f) { float k = length / (low + high); low *= k; high *= k; }
            if (low > 0f) list[n++] = new Span { P0 = start, P1 = start + low, U0 = uLow, U1 = uInLow, Border = true };
            float a = start + low, b = start + length - high;
            if (b > a)
            {
                if (tile <= 0f) list[n++] = new Span { P0 = a, P1 = b, U0 = uInLow, U1 = uInHigh };
                else for (float p = a; p < b - 1e-4f; p += tile)
                    {
                        if (n + 1 >= list.Length) Array.Resize(ref list, list.Length * 2); float e = Mathf.Min(p + tile, b); list[n++] = new Span { P0 = p, P1 = e, U0 = uInLow, U1 = Mathf.LerpUnclamped(uInLow, uInHigh, (e - p) / tile) };
                    }
            }
            if (high > 0f) list[n++] = new Span { P0 = b, P1 = start + length, U0 = uInHigh, U1 = uHigh, Border = true }; return n;
        }
        void Grid(VertexHelper vh, Sprite s, Rect r, bool tiled)
        {
            float k = multipliedPixelsPerUnit; Vector4 o = s.OuterUv, i = s.InnerUv, b = s.border / k; Vector2 tile = tiled ? new Vector2(s.rect.width - s.border.x - s.border.z, s.rect.height - s.border.y - s.border.w) / k : Vector2.zero;
            // A tile smaller than a pixel would only burn vertices.
            if (tiled) { tile.x = Mathf.Max(tile.x, r.width / 128f); tile.y = Mathf.Max(tile.y, r.height / 128f); }
            int nx = Cut(ref across, r.x, r.width, b.x, b.z, o.x, i.x, i.z, o.z, tile.x), ny = Cut(ref up, r.y, r.height, b.y, b.w, o.y, i.y, i.w, o.w, tile.y); Color32 c = color;
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    Span h = across[x], v = up[y]; if (!m_FillCenter && !h.Border && !v.Border) continue; int at = vh.currentVertCount;
                    vh.AddVert(new Vector3(h.P0, v.P0), c, new Vector2(h.U0, v.U0)); vh.AddVert(new Vector3(h.P0, v.P1), c, new Vector2(h.U0, v.U1)); vh.AddVert(new Vector3(h.P1, v.P1), c, new Vector2(h.U1, v.U1)); vh.AddVert(new Vector3(h.P1, v.P0), c, new Vector2(h.U1, v.U0)); vh.AddTriangle(at, at + 1, at + 2); vh.AddTriangle(at + 2, at + 3, at);
                }
        }

        // ---------------------------------------------------------------- filled

        void Fill(VertexHelper vh, Rect r, Vector4 uv)
        {
            float f = m_FillAmount; if (f <= 0.001f) return; if (f >= 0.9999f) { Quad(vh, r, uv, Vector2.zero, Vector2.one); return; }
            if (m_FillMethod == FillMethod.Horizontal) { if (m_FillOrigin == 1) Quad(vh, r, uv, new Vector2(1f - f, 0f), Vector2.one); else Quad(vh, r, uv, Vector2.zero, new Vector2(f, 1f)); return; }
            if (m_FillMethod == FillMethod.Vertical) { if (m_FillOrigin == 1) Quad(vh, r, uv, new Vector2(0f, 1f - f), Vector2.one); else Quad(vh, r, uv, Vector2.zero, new Vector2(1f, f)); return; }

            // Radial fills sweep a ray around a pivot inside a box made of unit squares, one per 90 degrees, so 45 degrees always points at a corner whatever the real proportions.
            Vector2 box, centre; float start, sweep; int g = m_FillOrigin & 3;
            if (m_FillMethod == FillMethod.Radial90) { box = Vector2.one; centre = new Vector2(g >= 2 ? 1f : 0f, g == 1 || g == 2 ? 1f : 0f); start = 90f - 90f * g; sweep = 90f; }
            else if (m_FillMethod == FillMethod.Radial180) { box = (g & 1) == 0 ? new Vector2(2f, 1f) : new Vector2(1f, 2f); centre = g == 0 ? new Vector2(1f, 0f) : g == 1 ? new Vector2(0f, 1f) : g == 2 ? new Vector2(1f, 1f) : new Vector2(1f, 1f); start = 180f - 90f * g; sweep = 180f; }
            else { box = new Vector2(2f, 2f); centre = Vector2.one; start = -90f + 90f * g; sweep = 360f; }
            float turned = sweep * f; if (!m_FillClockwise && m_FillMethod != FillMethod.Radial360) start -= sweep; float dir = m_FillClockwise ? -1f : 1f;

            Color32 c = color; int hub = vh.currentVertCount; var size = new Vector2(1f / box.x, 1f / box.y); Put(vh, r, uv, Vector2.Scale(centre, size), c); int last = -1; float at = 0f;
            // Stops: the start, every 45-degree mark in between (all corners lie on one), the end.
            while (true)
            {
                Vector2 p = Edge(box, centre, start + dir * at); int i = vh.currentVertCount; Put(vh, r, uv, Vector2.Scale(p, size), c); if (last >= 0) { if (m_FillClockwise) vh.AddTriangle(hub, last, i); else vh.AddTriangle(hub, i, last); } last = i;
                if (at >= turned) break; at = Mathf.Min(turned, (Mathf.Floor(at / 45f + 1e-4f) + 1f) * 45f);
            }
        }
        /// <summary>Where a ray from inside or on the border leaves the box.</summary>
        static Vector2 Edge(Vector2 box, Vector2 from, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, dx = Mathf.Cos(a), dy = Mathf.Sin(a), t = float.MaxValue; if (Mathf.Abs(dx) < 1e-5f) dx = 0f; if (Mathf.Abs(dy) < 1e-5f) dy = 0f;
            if (dx > 0f) t = Mathf.Min(t, (box.x - from.x) / dx); else if (dx < 0f) t = Mathf.Min(t, from.x / -dx); if (dy > 0f) t = Mathf.Min(t, (box.y - from.y) / dy); else if (dy < 0f) t = Mathf.Min(t, from.y / -dy);
            return new Vector2(Mathf.Clamp(from.x + dx * t, 0f, box.x), Mathf.Clamp(from.y + dy * t, 0f, box.y));
        }

        public virtual bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            var s = Shown; if (alphaFloor <= 0f || !s) return true; if (alphaFloor > 1f) return false; if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out Vector2 p)) return false;
            Rect r = GetPixelAdjustedRect(); if (m_PreserveAspect) r = Fit(s, r); float x = Mathf.Clamp01((p.x - r.x) / r.width), y = Mathf.Clamp01((p.y - r.y) / r.height); if (!s.texture.isReadable) return true; Rect px = s.rect;
            return s.texture.GetPixelBilinear((px.x + x * px.width) / s.texture.width, (px.y + y * px.height) / s.texture.height).a >= alphaFloor;
        }

        public virtual void CalculateLayoutInputHorizontal() { }
        public virtual void CalculateLayoutInputVertical() { }
        public virtual float minWidth => 0f;
        public virtual float preferredWidth { get { var s = Shown; return !s ? 0f : (m_Type == Type.Sliced || m_Type == Type.Tiled ? DataUtility.GetMinSize(s).x : s.rect.width) / pixelsPerUnit; } }
        public virtual float flexibleWidth => -1f;
        public virtual float minHeight => 0f;
        public virtual float preferredHeight { get { var s = Shown; return !s ? 0f : (m_Type == Type.Sliced || m_Type == Type.Tiled ? DataUtility.GetMinSize(s).y : s.rect.height) / pixelsPerUnit; } }
        public virtual float flexibleHeight => -1f;
        public virtual int layoutPriority => 0;
    }

    /// <summary>Shows any texture, render textures included.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class RawImage : MaskableGraphic
    {
        [SerializeField] Texture m_Texture; [SerializeField] Rect m_UVRect = new Rect(0f, 0f, 1f, 1f);
        protected RawImage() { useLegacyMeshGeneration = false; }
        public override Texture mainTexture => m_Texture ? m_Texture : material && material.HasProperty("_MainTex") && material.mainTexture ? material.mainTexture : Texture2D.whiteTexture;
        public Texture texture { get => m_Texture; set { if (ReferenceEquals(m_Texture, value)) return; m_Texture = value; SetVerticesDirty(); SetMaterialDirty(); } }
        public Rect uvRect { get => m_UVRect; set { if (m_UVRect == value) return; m_UVRect = value; SetVerticesDirty(); } }
        public override void SetNativeSize() { var t = mainTexture; if (!t) return; rectTransform.anchorMax = rectTransform.anchorMin; rectTransform.sizeDelta = new Vector2(Mathf.RoundToInt(t.width * uvRect.width), Mathf.RoundToInt(t.height * uvRect.height)); }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (!mainTexture) return; Rect r = GetPixelAdjustedRect(), u = m_UVRect; Color32 c = color;
            vh.AddVert(new Vector3(r.xMin, r.yMin), c, new Vector2(u.xMin, u.yMin)); vh.AddVert(new Vector3(r.xMin, r.yMax), c, new Vector2(u.xMin, u.yMax)); vh.AddVert(new Vector3(r.xMax, r.yMax), c, new Vector2(u.xMax, u.yMax)); vh.AddVert(new Vector3(r.xMax, r.yMin), c, new Vector2(u.xMax, u.yMin)); vh.AddTriangle(0, 1, 2); vh.AddTriangle(2, 3, 0);
        }
    }
}
