using System;
using System.Collections.Generic;
using PrairieStatic.Runner;
using PrairieStatic.Runner.Ui;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace UnityEngine.UI
{
    /// <summary>Anything a canvas draws. Subclasses fill a VertexHelper in OnPopulateMesh; it runs again only after something marked the graphic dirty.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public abstract class Graphic : UIBehaviour, ICanvasElement
    {
        static Material defaultUi; static readonly VertexHelper Shared = new VertexHelper(); static readonly List<IMeshModifier> Modifiers = new List<IMeshModifier>();
        [SerializeField] protected Material m_Material; [SerializeField] Color m_Color = Color.white; [SerializeField] bool m_RaycastTarget = true; [SerializeField] Vector4 m_RaycastPadding;
        protected bool m_SkipLayoutUpdate, m_SkipMaterialUpdate; protected UnityAction m_OnDirtyLayoutCallback, m_OnDirtyVertsCallback, m_OnDirtyMaterialCallback;
        CanvasRenderer cr; Canvas nearest; bool vertsDirty = true, materialDirty = true; internal bool queued; ColorTween tween;

        public static Material defaultGraphicMaterial => defaultUi ??= new Material(BuiltinShaders.UiDefault) { name = "Default UI Material" };
        public virtual Color color { get => m_Color; set { if (m_Color == value) return; m_Color = value; SetVerticesDirty(); } }
        public virtual bool raycastTarget { get => m_RaycastTarget; set => m_RaycastTarget = value; }
        /// <summary>Left, bottom, right, top. Positive values shrink the touch area, negative ones enlarge it.</summary>
        public Vector4 raycastPadding { get => m_RaycastPadding; set => m_RaycastPadding = value; }
        protected bool useLegacyMeshGeneration { get; set; }
        public int depth => canvasRenderer.absoluteDepth;
        public RectTransform rectTransform => (RectTransform)go.tr;
        public Canvas canvas { get { if (!nearest) nearest = FindCanvas(); return nearest; } }
        public CanvasRenderer canvasRenderer { get { if (!cr && !TryGetComponent(out cr)) cr = gameObject.AddComponent<CanvasRenderer>(); return cr; } }
        public virtual Material defaultMaterial => defaultGraphicMaterial;
        public virtual Material material { get => m_Material ? m_Material : defaultMaterial; set { if (ReferenceEquals(m_Material, value)) return; m_Material = value; SetMaterialDirty(); } }
        public virtual Material materialForRendering
        {
            get { var m = material; var all = go.components; for (int i = 1; i < all.Count; i++) if (all[i] is IMaterialModifier x) m = x.GetModifiedMaterial(m); return m; }
        }
        public virtual Texture mainTexture => Texture2D.whiteTexture;

        Canvas FindCanvas()
        {
            for (var t = go.tr; !ReferenceEquals(t, null); t = t.parentTr) if (t is RectTransform r && r.canvas != null) return r.canvas; return null;
        }

        protected override void OnEnable() { base.OnEnable(); nearest = null; rectTransform.graphic = this; var ignored = canvasRenderer; SetAllDirty(); UiSystem.StructureChanged(this); }
        protected override void OnDisable() { if (go.tr is RectTransform r && ReferenceEquals(r.graphic, this)) r.graphic = null; if (cr) { cr.Clear(); cr.order = -1; } UiSystem.StructureChanged(this); base.OnDisable(); }
        protected override void OnDestroy() { m_OnDirtyLayoutCallback = m_OnDirtyVertsCallback = m_OnDirtyMaterialCallback = null; base.OnDestroy(); }
        protected override void OnTransformParentChanged() { base.OnTransformParentChanged(); nearest = null; if (IsActive()) SetAllDirty(); }
        protected override void OnCanvasHierarchyChanged() { nearest = null; if (IsActive()) SetAllDirty(); }
        protected override void OnRectTransformDimensionsChange() { if (IsActive()) { SetVerticesDirty(); SetLayoutDirty(); } }
        protected override void OnDidApplyAnimationProperties() => SetAllDirty();

        public virtual void SetAllDirty() { SetLayoutDirty(); SetMaterialDirty(); SetVerticesDirty(); }
        public virtual void SetLayoutDirty() { if (IsActive()) m_OnDirtyLayoutCallback?.Invoke(); }
        public virtual void SetVerticesDirty() { if (!IsActive()) return; vertsDirty = true; UiSystem.Enqueue(this); m_OnDirtyVertsCallback?.Invoke(); }
        public virtual void SetMaterialDirty() { if (!IsActive()) return; materialDirty = true; UiSystem.Enqueue(this); m_OnDirtyMaterialCallback?.Invoke(); }
        public void SetRaycastDirty() { }
        public virtual void OnCullingChanged() { }
        public virtual void Rebuild(CanvasUpdate update)
        {
            if (update != CanvasUpdate.PreRender || !cr || cr.destroyed) return;
            if (vertsDirty) { vertsDirty = false; UpdateGeometry(); } if (materialDirty) { materialDirty = false; UpdateMaterial(); }
        }
        internal void MarkClean() { vertsDirty = materialDirty = false; }
        public virtual void LayoutComplete() { }
        public virtual void GraphicUpdateComplete() { }
        public virtual void OnRebuildRequested() { }

        protected virtual void UpdateMaterial() { var m = materialForRendering; canvasRenderer.SetMaterial(ReferenceEquals(m, defaultUi) ? null : m, 0); canvasRenderer.SetTexture(mainTexture); }
        protected virtual void UpdateGeometry()
        {
            var r = rectTransform.rect; if (r.width >= 0f && r.height >= 0f) OnPopulateMesh(Shared); else Shared.Clear();
            GetComponents(Modifiers); for (int i = 0; i < Modifiers.Count; i++) if (Modifiers[i] is Behaviour b && b.isActiveAndEnabled) Modifiers[i].ModifyMesh(Shared); Modifiers.Clear();
            canvasRenderer.geometry.Take(Shared); canvasRenderer.Changed();
        }
        /// <summary>The default is a plain rectangle in the graphic's colour.</summary>
        protected virtual void OnPopulateMesh(VertexHelper vh)
        {
            Rect r = GetPixelAdjustedRect(); Color32 c = color; vh.Clear();
            vh.AddVert(new Vector3(r.xMin, r.yMin), c, new Vector2(0f, 0f)); vh.AddVert(new Vector3(r.xMin, r.yMax), c, new Vector2(0f, 1f)); vh.AddVert(new Vector3(r.xMax, r.yMax), c, new Vector2(1f, 1f)); vh.AddVert(new Vector3(r.xMax, r.yMin), c, new Vector2(1f, 0f)); vh.AddTriangle(0, 1, 2); vh.AddTriangle(2, 3, 0);
        }
        public virtual void SetNativeSize() { }

        /// <summary>True when the point may hit this graphic: nothing between it and its canvas turns touches away.</summary>
        public virtual bool Raycast(Vector2 sp, Camera eventCamera) => Raycast(sp, eventCamera, false);
        protected bool Raycast(Vector2 sp, Camera eventCamera, bool ignoreMasks)
        {
            if (!isActiveAndEnabled) return false; bool groupsCount = true;
            for (var t = go.tr; !ReferenceEquals(t, null); t = t.parentTr)
            {
                var all = t.go.components;
                for (int i = 1; i < all.Count; i++)
                {
                    if (!(all[i] is ICanvasRaycastFilter f)) continue; if (all[i] is Behaviour b && !b.isActiveAndEnabled) continue;
                    if (f is CanvasGroup g) { if (!groupsCount) continue; if (g.ignoreParentGroups) groupsCount = false; if (!g.blocksRaycasts) return false; continue; }
                    if (ignoreMasks && f is RectMask2D) continue; if (!f.IsRaycastLocationValid(sp, eventCamera)) return false;
                }
                // A canvas with its own sorting is cut loose from the masks and filters above it.
                if (t is RectTransform r && r.canvas != null && r.canvas.StandsAlone) break;
            }
            return true;
        }

        public Vector2 PixelAdjustPoint(Vector2 point) { var c = canvas; return !c || !c.pixelPerfect || c.renderMode == RenderMode.WorldSpace ? point : RectTransformUtility.PixelAdjustPoint(point, transform, c); }
        public Rect GetPixelAdjustedRect() { var c = canvas; return !c || !c.pixelPerfect || c.renderMode == RenderMode.WorldSpace || c.scaleFactor == 0f ? rectTransform.rect : RectTransformUtility.PixelAdjustRect(rectTransform, c); }

        public virtual void CrossFadeColor(Color targetColor, float duration, bool ignoreTimeScale, bool useAlpha) => CrossFadeColor(targetColor, duration, ignoreTimeScale, useAlpha, true);
        /// <summary>Animates the renderer's tint, which multiplies the vertex colours. The color property is untouched.</summary>
        public virtual void CrossFadeColor(Color targetColor, float duration, bool ignoreTimeScale, bool useAlpha, bool useRGB)
        {
            if (!canvasRenderer || !useRGB && !useAlpha) return; Color from = canvasRenderer.GetColor(); if (!useAlpha) targetColor.a = from.a; if (!useRGB) targetColor = new Color(from.r, from.g, from.b, targetColor.a);
            if (duration <= 0f || from == targetColor) { tween.Active = false; canvasRenderer.SetColor(targetColor); return; }
            tween = new ColorTween { Active = true, From = from, To = targetColor, Seconds = duration, Unscaled = ignoreTimeScale }; UiSystem.Animate(this);
        }
        public virtual void CrossFadeAlpha(float alpha, float duration, bool ignoreTimeScale) => CrossFadeColor(new Color(0f, 0f, 0f, alpha), duration, ignoreTimeScale, true, false);
        /// <summary>Returns false when the fade is over.</summary>
        internal bool StepTween()
        {
            if (!tween.Active || !cr || cr.destroyed) return false; tween.Time += tween.Unscaled ? Time.unscaledDeltaTime : Time.deltaTime; float t = Mathf.Clamp01(tween.Time / tween.Seconds); cr.SetColor(Color.LerpUnclamped(tween.From, tween.To, t)); return tween.Active = t < 1f;
        }
        struct ColorTween { public bool Active, Unscaled; public Color From, To; public float Seconds, Time; }

        public void RegisterDirtyLayoutCallback(UnityAction action) => m_OnDirtyLayoutCallback += action;
        public void UnregisterDirtyLayoutCallback(UnityAction action) => m_OnDirtyLayoutCallback -= action;
        public void RegisterDirtyVerticesCallback(UnityAction action) => m_OnDirtyVertsCallback += action;
        public void UnregisterDirtyVerticesCallback(UnityAction action) => m_OnDirtyVertsCallback -= action;
        public void RegisterDirtyMaterialCallback(UnityAction action) => m_OnDirtyMaterialCallback += action;
        public void UnregisterDirtyMaterialCallback(UnityAction action) => m_OnDirtyMaterialCallback -= action;

        Transform ICanvasElement.transform => transform;
    }

    /// <summary>A graphic that RectMask2D clips.</summary>
    public abstract class MaskableGraphic : Graphic, IClippable, IMaskable, IMaterialModifier
    {
        [Serializable] public class CullStateChangedEvent : UnityEvent<bool> { }
        [SerializeField] bool m_Maskable = true;
        public CullStateChangedEvent onCullStateChanged { get; set; } = new CullStateChangedEvent();
        public bool maskable { get => m_Maskable; set { if (m_Maskable == value) return; m_Maskable = value; UiSystem.StructureChanged(this); } }
        public bool isMaskingGraphic { get; set; }
        public virtual Material GetModifiedMaterial(Material baseMaterial) => baseMaterial;
        public virtual void Cull(Rect clipRect, bool validRect) { }
        public virtual void SetClipRect(Rect value, bool validRect) { if (validRect) canvasRenderer.EnableRectClipping(value); else canvasRenderer.DisableRectClipping(); }
        public virtual void SetClipSoftness(Vector2 clipSoftness) => canvasRenderer.clippingSoftness = clipSoftness;
        public virtual void RecalculateClipping() { }
        public virtual void RecalculateMasking() { }
    }

    /// <summary>Clips everything below it to its rectangle, with an optional soft edge. Axis aligned in canvas space.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public class RectMask2D : UIBehaviour, IClipper, ICanvasRaycastFilter
    {
        [SerializeField] Vector4 m_Padding; [SerializeField] Vector2Int m_Softness; Rect canvasSpace; static readonly Vector3[] Corners = new Vector3[4];
        protected RectMask2D() { }
        /// <summary>Left, bottom, right, top insets.</summary>
        public Vector4 padding { get => m_Padding; set { if (m_Padding == value) return; m_Padding = value; UiSystem.LookChanged(this); } }
        /// <summary>Width of the fade inside the edge, in canvas units.</summary>
        public Vector2Int softness { get => m_Softness; set { m_Softness = new Vector2Int(Mathf.Max(0, value.x), Mathf.Max(0, value.y)); UiSystem.LookChanged(this); } }
        public Rect canvasRect => canvasSpace;
        public RectTransform rectTransform => (RectTransform)go.tr;
        protected override void OnEnable() { base.OnEnable(); rectTransform.mask = this; UiSystem.StructureChanged(this); }
        protected override void OnDisable() { if (go.tr is RectTransform r && ReferenceEquals(r.mask, this)) r.mask = null; UiSystem.StructureChanged(this); base.OnDisable(); }
        public virtual bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera) => !isActiveAndEnabled || RectTransformUtility.RectangleContainsScreenPoint(rectTransform, sp, eventCamera, m_Padding);
        public virtual void PerformClipping() { }
        protected override void OnRectTransformDimensionsChange() { if (IsActive()) UiSystem.LookChanged(this); }
        public void AddClippable(IClippable clippable) { }
        public void RemoveClippable(IClippable clippable) { }

        internal Rect ClipRect(in Matrix4x4 toRoot, bool identity)
        {
            var t = rectTransform; Rect r = t.rect; Matrix4x4 m = identity ? t.localToWorldMatrix : toRoot * t.localToWorldMatrix; float x0 = r.xMin + m_Padding.x, x1 = r.xMax - m_Padding.z, y0 = r.yMin + m_Padding.y, y1 = r.yMax - m_Padding.w;
            Corners[0] = m.MultiplyPoint3x4(new Vector3(x0, y0)); Corners[1] = m.MultiplyPoint3x4(new Vector3(x0, y1)); Corners[2] = m.MultiplyPoint3x4(new Vector3(x1, y1)); Corners[3] = m.MultiplyPoint3x4(new Vector3(x1, y0));
            float ax = float.MaxValue, ay = ax, bx = -ax, by = -ax; for (int i = 0; i < 4; i++) { ax = Mathf.Min(ax, Corners[i].x); ay = Mathf.Min(ay, Corners[i].y); bx = Mathf.Max(bx, Corners[i].x); by = Mathf.Max(by, Corners[i].y); }
            canvasSpace = Rect.MinMaxRect(ax, ay, bx, by); return canvasSpace;
        }
    }

    /// <summary>Changes a graphic's mesh after it was built.</summary>
    [RequireComponent(typeof(Graphic))]
    public abstract class BaseMeshEffect : UIBehaviour, IMeshModifier
    {
        Graphic g; protected Graphic graphic => g ? g : g = GetComponent<Graphic>();
        protected override void OnEnable() { base.OnEnable(); if (graphic) graphic.SetVerticesDirty(); }
        protected override void OnDisable() { if (graphic) graphic.SetVerticesDirty(); base.OnDisable(); }
        public virtual void ModifyMesh(Mesh mesh) { using (var vh = new VertexHelper(mesh)) { ModifyMesh(vh); vh.FillMesh(mesh); } }
        public abstract void ModifyMesh(VertexHelper vh);
    }

    /// <summary>One offset copy behind the graphic.</summary>
    public class Shadow : BaseMeshEffect
    {
        [SerializeField] Color m_Color = new Color(0f, 0f, 0f, 0.5f); [SerializeField] Vector2 m_Distance = new Vector2(1f, -1f); [SerializeField] bool m_UseGraphicAlpha = true;
        protected Shadow() { }
        public Color effectColor { get => m_Color; set { m_Color = value; if (graphic) graphic.SetVerticesDirty(); } }
        public Vector2 effectDistance { get => m_Distance; set { m_Distance = value; if (graphic) graphic.SetVerticesDirty(); } }
        public bool useGraphicAlpha { get => m_UseGraphicAlpha; set { m_UseGraphicAlpha = value; if (graphic) graphic.SetVerticesDirty(); } }
        public override void ModifyMesh(VertexHelper vh) { if (IsActive()) Behind(vh, m_Distance); }

        /// <summary>Puts a tinted, shifted copy of the original triangles in front of everything in the list, so it is drawn first.</summary>
        internal void Behind(VertexHelper vh, params Vector2[] shifts)
        {
            int n = vh.vc, m = vh.tc; var tris = new int[m]; Array.Copy(vh.t, tris, m); vh.tc = 0; Color32 tint = m_Color;
            foreach (var s in shifts)
            {
                int at = vh.vc; for (int i = 0; i < n; i++) { UIVertex x = vh.v[i]; x.position += (Vector3)s; Color32 c = tint; if (m_UseGraphicAlpha) c.a = (byte)(c.a * x.color.a / 255); x.color = c; vh.AddVert(x); }
                for (int i = 0; i < m; i += 3) vh.AddTriangle(at + tris[i], at + tris[i + 1], at + tris[i + 2]);
            }
            for (int i = 0; i < m; i += 3) vh.AddTriangle(tris[i], tris[i + 1], tris[i + 2]);
        }
    }
    /// <summary>Four offset copies behind the graphic.</summary>
    public class Outline : Shadow
    {
        protected Outline() { }
        public override void ModifyMesh(VertexHelper vh) { if (!IsActive()) return; Vector2 d = effectDistance; Behind(vh, d, new Vector2(d.x, -d.y), new Vector2(-d.x, d.y), -d); }
    }
}
