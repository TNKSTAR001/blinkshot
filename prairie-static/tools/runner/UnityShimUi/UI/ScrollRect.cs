using System;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace UnityEngine.UI
{
    /// <summary>
    /// A window onto larger content. The content follows the finger one to one, resists beyond its ends, glides on after release and springs back.
    /// Everything runs in viewport space, on unscaled time.
    /// </summary>
    [SelectionBase, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public class ScrollRect : UIBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IEndDragHandler, IDragHandler, IScrollHandler, ICanvasElement
    {
        public enum MovementType { Unrestricted = 0, Elastic = 1, Clamped = 2 }
        public enum ScrollbarVisibility { Permanent = 0, AutoHide = 1, AutoHideAndExpandViewport = 2 }
        [Serializable] public class ScrollRectEvent : UnityEvent<Vector2> { }
        [SerializeField] RectTransform m_Content, m_Viewport; [SerializeField] bool m_Horizontal = true, m_Vertical = true, m_Inertia = true; [SerializeField] MovementType m_MovementType = MovementType.Elastic; [SerializeField] float m_Elasticity = 0.1f, m_DecelerationRate = 0.135f, m_ScrollSensitivity = 1f;
        [SerializeField] Scrollbar m_HorizontalScrollbar, m_VerticalScrollbar; [SerializeField] ScrollbarVisibility m_HorizontalScrollbarVisibility, m_VerticalScrollbarVisibility; [SerializeField] float m_HorizontalScrollbarSpacing, m_VerticalScrollbarSpacing;
        ScrollRectEvent changed = new ScrollRectEvent(); Vector2 fingerStart, contentStart, speed, shown = new Vector2(float.NaN, float.NaN); bool held; int finger; Vector2 lastPlace; bool barMoving; static readonly Vector3[] Corners = new Vector3[4];
        protected ScrollRect() { }

        public RectTransform content { get => m_Content; set => m_Content = value; }
        public RectTransform viewport { get => m_Viewport; set => m_Viewport = value; }
        public bool horizontal { get => m_Horizontal; set => m_Horizontal = value; }
        public bool vertical { get => m_Vertical; set => m_Vertical = value; }
        public MovementType movementType { get => m_MovementType; set => m_MovementType = value; }
        /// <summary>Time in seconds the spring needs to settle.</summary>
        public float elasticity { get => m_Elasticity; set => m_Elasticity = value; }
        public bool inertia { get => m_Inertia; set => m_Inertia = value; }
        /// <summary>Fraction of the speed left after one second of gliding.</summary>
        public float decelerationRate { get => m_DecelerationRate; set => m_DecelerationRate = value; }
        public float scrollSensitivity { get => m_ScrollSensitivity; set => m_ScrollSensitivity = value; }
        public Scrollbar horizontalScrollbar { get => m_HorizontalScrollbar; set { if (m_HorizontalScrollbar) m_HorizontalScrollbar.onValueChanged.RemoveListener(FromBarX); m_HorizontalScrollbar = value; if (value && IsActive()) value.onValueChanged.AddListener(FromBarX); } }
        public Scrollbar verticalScrollbar { get => m_VerticalScrollbar; set { if (m_VerticalScrollbar) m_VerticalScrollbar.onValueChanged.RemoveListener(FromBarY); m_VerticalScrollbar = value; if (value && IsActive()) value.onValueChanged.AddListener(FromBarY); } }
        public ScrollbarVisibility horizontalScrollbarVisibility { get => m_HorizontalScrollbarVisibility; set => m_HorizontalScrollbarVisibility = value; }
        public ScrollbarVisibility verticalScrollbarVisibility { get => m_VerticalScrollbarVisibility; set => m_VerticalScrollbarVisibility = value; }
        public float horizontalScrollbarSpacing { get => m_HorizontalScrollbarSpacing; set => m_HorizontalScrollbarSpacing = value; }
        public float verticalScrollbarSpacing { get => m_VerticalScrollbarSpacing; set => m_VerticalScrollbarSpacing = value; }
        public ScrollRectEvent onValueChanged { get => changed; set => changed = value; }
        /// <summary>Canvas units per second.</summary>
        public Vector2 velocity { get => speed; set => speed = value; }
        protected RectTransform viewRect => m_Viewport ? m_Viewport : (RectTransform)transform;

        void FromBarX(float v) { if (!barMoving) horizontalNormalizedPosition = v; }
        void FromBarY(float v) { if (!barMoving) verticalNormalizedPosition = v; }
        protected override void OnEnable() { base.OnEnable(); if (m_HorizontalScrollbar) m_HorizontalScrollbar.onValueChanged.AddListener(FromBarX); if (m_VerticalScrollbar) m_VerticalScrollbar.onValueChanged.AddListener(FromBarY); }
        protected override void OnDisable() { held = false; speed = Vector2.zero; if (m_HorizontalScrollbar) m_HorizontalScrollbar.onValueChanged.RemoveListener(FromBarX); if (m_VerticalScrollbar) m_VerticalScrollbar.onValueChanged.RemoveListener(FromBarY); base.OnDisable(); }
        public override bool IsActive() => base.IsActive() && m_Content != null;
        public virtual void StopMovement() => speed = Vector2.zero;

        /// <summary>Content rectangle in viewport space.</summary>
        Rect Contents()
        {
            m_Content.GetWorldCorners(Corners); Matrix4x4 m = viewRect.worldToLocalMatrix; float ax = float.MaxValue, ay = ax, bx = -ax, by = -ax; for (int i = 0; i < 4; i++) { Vector3 p = m.MultiplyPoint3x4(Corners[i]); ax = Mathf.Min(ax, p.x); ay = Mathf.Min(ay, p.y); bx = Mathf.Max(bx, p.x); by = Mathf.Max(by, p.y); }
            return Rect.MinMaxRect(ax, ay, bx, by);
        }
        /// <summary>How far the content has to move to cover the window again. Content smaller than the window is held at its left and top edge, or where its pivot says.</summary>
        Vector2 Excess(Vector2 shift)
        {
            if (m_MovementType == MovementType.Unrestricted) return Vector2.zero; Rect c = Contents(), v = viewRect.rect; c.position += shift; Vector2 r = Vector2.zero; if (m_Horizontal) r.x = Axis(c.xMin, c.xMax, v.xMin, v.xMax, m_Content.pivot.x); if (m_Vertical) r.y = Axis(c.yMin, c.yMax, v.yMin, v.yMax, m_Content.pivot.y); return r;
        }
        static float Axis(float c0, float c1, float v0, float v1, float pivot)
        {
            float size = c1 - c0, view = v1 - v0; if (size < view) { float want = v0 + (view - size) * pivot; return want - c0; } if (c0 > v0 + 0.001f) return v0 - c0; if (c1 < v1 - 0.001f) return v1 - c1; return 0f;
        }
        /// <summary>Resistance beyond the end: the further out, the less the content follows, never more than the window's size.</summary>
        static float Rubber(float over, float view) => over == 0f ? 0f : (1f - 1f / (Mathf.Abs(over) * 0.55f / Mathf.Max(1f, view) + 1f)) * view * Mathf.Sign(over);

        protected virtual void SetContentAnchoredPosition(Vector2 position) { Vector2 p = m_Content.anchoredPosition; if (!m_Horizontal) position.x = p.x; if (!m_Vertical) position.y = p.y; if (position != p) m_Content.anchoredPosition = position; }

        public virtual void OnInitializePotentialDrag(PointerEventData eventData) { if (eventData.button == PointerEventData.InputButton.Left) speed = Vector2.zero; }
        public virtual void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !IsActive() || held) return; held = true; finger = eventData.pointerId; RectTransformUtility.ScreenPointToLocalPointInRectangle(viewRect, eventData.position, eventData.pressEventCamera, out fingerStart); contentStart = m_Content.anchoredPosition;
        }
        public virtual void OnEndDrag(PointerEventData eventData) { if (held && eventData.pointerId == finger) held = false; }
        public virtual void OnDrag(PointerEventData eventData)
        {
            if (!held || eventData.pointerId != finger || !IsActive()) return; if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(viewRect, eventData.position, eventData.pressEventCamera, out Vector2 p)) return;
            Vector2 want = contentStart + p - fingerStart, back = Excess(want - m_Content.anchoredPosition); want += back;
            if (m_MovementType == MovementType.Elastic) { Vector2 view = viewRect.rect.size; want -= new Vector2(Rubber(back.x, view.x), Rubber(back.y, view.y)); }
            SetContentAnchoredPosition(want);
        }
        public virtual void OnScroll(PointerEventData data)
        {
            if (!IsActive()) return; Vector2 d = data.scrollDelta; d.y = -d.y; if (m_Vertical && !m_Horizontal) { if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) d.y = d.x; d.x = 0f; } if (m_Horizontal && !m_Vertical) { if (Mathf.Abs(d.y) > Mathf.Abs(d.x)) d.x = d.y; d.y = 0f; }
            Vector2 want = m_Content.anchoredPosition + d * m_ScrollSensitivity; if (m_MovementType == MovementType.Clamped) want += Excess(want - m_Content.anchoredPosition); SetContentAnchoredPosition(want);
        }

        protected virtual void LateUpdate()
        {
            if (!m_Content) return; float dt = Time.unscaledDeltaTime; if (dt <= 0f) { Tell(); return; }
            if (!held && (speed != Vector2.zero || Excess(Vector2.zero) != Vector2.zero))
            {
                Vector2 p = m_Content.anchoredPosition, over = Excess(Vector2.zero);
                for (int a = 0; a < 2; a++)
                {
                    float s = speed[a];
                    if (m_MovementType == MovementType.Elastic && over[a] != 0f) { p[a] = Mathf.SmoothDamp(p[a], p[a] + over[a], ref s, m_Elasticity, float.PositiveInfinity, dt); if (Mathf.Abs(s) < 1f) s = 0f; }
                    else if (m_Inertia) { s *= Mathf.Pow(m_DecelerationRate, dt); if (Mathf.Abs(s) < 1f) s = 0f; p[a] += s * dt; }
                    else s = 0f; speed[a] = s;
                }
                if (m_MovementType == MovementType.Clamped) { Vector2 fix = Excess(p - m_Content.anchoredPosition); p += fix; if (fix.x != 0f) speed.x = 0f; if (fix.y != 0f) speed.y = 0f; }
                SetContentAnchoredPosition(p);
            }
            // Speed at release comes from the last tenth of a second or so of movement, not from one jittery frame.
            if (held && m_Inertia) { Vector2 now = (m_Content.anchoredPosition - lastPlace) / dt; speed = Vector2.Lerp(speed, now, 1f - Mathf.Exp(-dt * 14f)); }
            lastPlace = m_Content.anchoredPosition; Tell();
        }
        void Tell()
        {
            Vector2 n = normalizedPosition; if (n == shown) return; bool first = float.IsNaN(shown.x); shown = n; Bars(n); if (!first) changed.Invoke(n);
        }
        void Bars(Vector2 n)
        {
            Rect c = Contents(), v = viewRect.rect; barMoving = true; Bar(m_HorizontalScrollbar, m_HorizontalScrollbarVisibility, c.width, v.width, n.x); Bar(m_VerticalScrollbar, m_VerticalScrollbarVisibility, c.height, v.height, n.y); barMoving = false;
        }
        static void Bar(Scrollbar b, ScrollbarVisibility mode, float content, float view, float at) { if (!b) return; b.size = content > 0f ? Mathf.Clamp01(view / content) : 1f; b.value = at; bool want = mode == ScrollbarVisibility.Permanent || content > view + 0.01f; if (b.gameObject.activeSelf != want) b.gameObject.SetActive(want); }

        /// <summary>0 is the left and bottom end, 1 the right and top end.</summary>
        public Vector2 normalizedPosition { get => new Vector2(horizontalNormalizedPosition, verticalNormalizedPosition); set { SetNormalizedPosition(value.x, 0); SetNormalizedPosition(value.y, 1); } }
        public float horizontalNormalizedPosition { get => Normal(0); set => SetNormalizedPosition(value, 0); }
        public float verticalNormalizedPosition { get => Normal(1); set => SetNormalizedPosition(value, 1); }
        float Normal(int a)
        {
            if (!m_Content) return 0f; Rect c = Contents(), v = viewRect.rect; float hidden = c.size[a] - v.size[a]; if (hidden <= 0.01f) return v.min[a] > c.min[a] + 0.01f ? 1f : 0f; return (v.min[a] - c.min[a]) / hidden;
        }
        protected virtual void SetNormalizedPosition(float value, int axis)
        {
            if (!m_Content) return; Rect c = Contents(), v = viewRect.rect; float hidden = c.size[axis] - v.size[axis], shift = v.min[axis] - value * hidden - c.min[axis]; if (Mathf.Abs(shift) < 0.01f) return; Vector3 p = m_Content.localPosition; p[axis] += shift; m_Content.localPosition = p; speed[axis] = 0f;
        }
        public virtual void Rebuild(CanvasUpdate executing) { }
        public virtual void LayoutComplete() { }
        public virtual void GraphicUpdateComplete() { }
        Transform ICanvasElement.transform => transform;
    }
}
