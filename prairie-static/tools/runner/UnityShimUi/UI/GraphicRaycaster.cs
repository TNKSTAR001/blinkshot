using System.Collections.Generic;
using PrairieStatic.Runner.Ui;
using UnityEngine.EventSystems;

namespace UnityEngine.UI
{
    /// <summary>Makes the graphics of one canvas touchable. A nested canvas needs its own.</summary>
    [RequireComponent(typeof(Canvas))]
    public class GraphicRaycaster : BaseRaycaster
    {
        public enum BlockingObjects { None = 0, TwoD = 1, ThreeD = 2, All = 3 }
        protected const int kNoEventMaskSet = -1; protected LayerMask m_BlockingMask = kNoEventMaskSet; Canvas own;
        protected GraphicRaycaster() { }
        Canvas canvas => own ? own : own = GetComponent<Canvas>();
        public override int sortOrderPriority => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? canvas.sortingOrder : base.sortOrderPriority;
        public override int renderOrderPriority => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.renderOrder : base.renderOrderPriority;
        public bool ignoreReversedGraphics { get; set; } = true;
        /// <summary>Nothing but interface blocks touches here.</summary>
        public BlockingObjects blockingObjects { get; set; }
        public LayerMask blockingMask { get => m_BlockingMask; set => m_BlockingMask = value; }
        public override Camera eventCamera { get { var c = canvas; return c.renderMode == RenderMode.ScreenSpaceOverlay || c.renderMode == RenderMode.ScreenSpaceCamera && c.rootCanvas.worldCamera == null ? null : c.rootCanvas.worldCamera; } }
        protected override void OnEnable() { base.OnEnable(); canvas.raycaster = this; }
        protected override void OnDisable() { if (own && own.raycaster == this) own.raycaster = null; base.OnDisable(); }

        public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
        {
            var c = canvas; if (!c || !c.isActiveAndEnabled) return; Camera cam = eventCamera; Vector2 p = eventData.position; if (p.x < 0f || p.y < 0f || p.x > Screen.width || p.y > Screen.height) return;
            var list = UiSystem.GraphicsOf(c); int found = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var g = list[i]; if (!g || !g.raycastTarget || g.canvas != c || g.canvasRenderer.cull || g.depth == -1) continue; if (!RectTransformUtility.RectangleContainsScreenPoint(g.rectTransform, p, cam, g.raycastPadding)) continue;
                if (ignoreReversedGraphics) { Vector3 f = g.transform.forward; if (cam == null ? f.z <= 0f : Vector3.Dot(cam.transform.forward, f) <= 0f) continue; }
                if (!g.Raycast(p, cam)) continue;
                resultAppendList.Add(new RaycastResult { gameObject = g.gameObject, module = this, distance = 0f, screenPosition = p, index = resultAppendList.Count, depth = g.depth, sortingLayer = c.sortingLayerID, sortingOrder = c.StandsAlone ? c.sortingOrder : c.rootCanvas.sortingOrder, worldPosition = p, worldNormal = -g.transform.forward }); found++;
            }
        }
    }
}
