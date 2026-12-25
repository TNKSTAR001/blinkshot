using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Ui;

namespace UnityEngine
{
    public enum RenderMode { ScreenSpaceOverlay = 0, ScreenSpaceCamera = 1, WorldSpace = 2 }
    public enum StandaloneRenderResize { Enabled = 0, Disabled = 1 }
    [Flags] public enum AdditionalCanvasShaderChannels { None = 0, TexCoord1 = 1, TexCoord2 = 2, TexCoord3 = 4, Normal = 8, Tangent = 16 }

    /// <summary>
    /// Root of a piece of interface. Overlay canvases live in screen pixels: their transform is placed at the centre of the screen and scaled by scaleFactor. Canvases inside
    /// other canvases are drawn in place, or on their own when overrideSorting is set.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class Canvas : Behaviour
    {
        public delegate void WillRenderCanvases();
        public static event WillRenderCanvases preWillRenderCanvases, willRenderCanvases;
        internal static void RaisePre() => preWillRenderCanvases?.Invoke();
        internal static void RaiseWill() => willRenderCanvases?.Invoke();

        internal static readonly List<Canvas> Live = new List<Canvas>();
        static int births; internal readonly int birth = ++births;
        internal RectTransform rt; RenderMode mode; float scale = 1f, ppu = 100f, plane = 100f; int order, layer; bool overrides; Camera cam;
        internal readonly CanvasStream stream = new CanvasStream();
        internal UI.GraphicRaycaster raycaster;

        public RenderMode renderMode { get => isRootCanvas ? mode : rootCanvas.renderMode; set { if (mode == value) return; mode = value; Refresh(); UiSystem.StructureChanged(this); } }
        /// <summary>Screen pixels per canvas unit.</summary>
        public float scaleFactor { get => isRootCanvas ? scale : rootCanvas.scaleFactor; set { value = Mathf.Max(0.0001f, value); if (!isRootCanvas || scale == value) return; scale = value; Refresh(); if (rt != null) Broadcast.CanvasChanged(rt); } }
        public float referencePixelsPerUnit { get => isRootCanvas ? ppu : rootCanvas.referencePixelsPerUnit; set { if (ppu == value) return; ppu = value; if (rt != null) Broadcast.CanvasChanged(rt); } }
        public int sortingOrder { get => order; set { if (order == value) return; order = value; UiSystem.StructureChanged(this); } }
        public bool overrideSorting { get => overrides && !isRootCanvas; set { if (overrides == value) return; overrides = value; UiSystem.StructureChanged(this); } }
        public int sortingLayerID { get => layer; set => layer = value; }
        public string sortingLayerName { get => "Default"; set { } }
        public int cachedSortingLayerValue => 0;
        public int renderOrder { get; internal set; }
        public bool pixelPerfect { get; set; }
        public bool overridePixelPerfect { get; set; }
        public float planeDistance { get => plane; set { plane = value; Refresh(); } }
        public Camera worldCamera { get => cam; set { cam = value; Refresh(); } }
        public int targetDisplay { get; set; }
        public float normalizedSortingGridSize { get; set; } = 0.1f;
        public AdditionalCanvasShaderChannels additionalShaderChannels { get; set; }
        public StandaloneRenderResize updateRectTransformForStandalone { get; set; }
        public bool vertexColorAlwaysGammaSpace { get; set; }
        public Vector2 renderingDisplaySize => new Vector2(Screen.width, Screen.height);
        public Rect pixelRect
        {
            get
            {
                if (!isRootCanvas) return rootCanvas.pixelRect; if (mode != RenderMode.WorldSpace) return new Rect(0f, 0f, Screen.width, Screen.height);
                return rt != null ? rt.rect : default;
            }
        }

        public bool isRootCanvas => ReferenceEquals(rootCanvas, this);
        public Canvas rootCanvas
        {
            get
            {
                var top = this; for (var t = go.tr.parentTr; !ReferenceEquals(t, null); t = t.parentTr) if (t is RectTransform r && r.canvas != null) top = r.canvas; return top;
            }
        }
        internal bool DrivesTransform => isRootCanvas && mode != RenderMode.WorldSpace;
        /// <summary>True when the canvas is the start of its own draw list.</summary>
        internal bool StandsAlone => overrides || isRootCanvas;

        internal override void OnAttached() { rt = go.tr as RectTransform; }
        internal override void OnLive() { rt = go.tr as RectTransform; rt.canvas = this; Live.Add(this); Refresh(); UiSystem.StructureChanged(this); Broadcast.CanvasChanged(rt); }
        internal override void OnNotLive() { Live.Remove(this); if (rt != null) { if (ReferenceEquals(rt.canvas, this)) rt.canvas = null; Broadcast.CanvasChanged(rt); } UiSystem.StructureChanged(this); }

        /// <summary>Puts a root canvas back where the screen says it belongs.</summary>
        internal void Refresh()
        {
            if (!live || rt == null || !isRootCanvas) return;
            if (mode == RenderMode.WorldSpace) return;
            if (mode == RenderMode.ScreenSpaceCamera && cam) { CameraSpace.Drive(this, cam, plane, scale); return; }
            Vector2 px = new Vector2(Screen.width, Screen.height); rt.Drive(new Vector3(px.x * 0.5f, px.y * 0.5f, 0f), px / scale, scale);
        }

        public static void ForceUpdateCanvases() => UiSystem.Rebuild();
        public static Material GetDefaultCanvasMaterial() => UI.Graphic.defaultGraphicMaterial;
        public static Material GetDefaultCanvasTextMaterial() => UI.Graphic.defaultGraphicMaterial;

        internal override void CopyTo(Component target, PrairieStatic.Runner.Cloner.Map map)
        {
            var c = (Canvas)target; c.mode = mode; c.scale = scale; c.ppu = ppu; c.plane = plane; c.order = order; c.layer = layer; c.overrides = overrides; c.cam = cam; c.pixelPerfect = pixelPerfect; c.additionalShaderChannels = additionalShaderChannels;
        }
    }
}
