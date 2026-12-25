using System;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace UnityEngine.UI
{
    /// <summary>A value between two limits, shown by the anchors of a fill and a handle inside their parents.</summary>
    [RequireComponent(typeof(RectTransform))]
    public class Slider : Selectable, IDragHandler, IInitializePotentialDragHandler, ICanvasElement
    {
        public enum Direction { LeftToRight = 0, RightToLeft = 1, BottomToTop = 2, TopToBottom = 3 }
        [Serializable] public class SliderEvent : UnityEvent<float> { }
        [SerializeField] RectTransform m_FillRect, m_HandleRect; [SerializeField] Direction m_Direction; [SerializeField] float m_MinValue, m_MaxValue = 1f; [SerializeField] bool m_WholeNumbers; [SerializeField] protected float m_Value;
        SliderEvent changed = new SliderEvent(); Vector2 grab;
        protected Slider() { }

        public RectTransform fillRect { get => m_FillRect; set { m_FillRect = value; Draw(); } }
        public RectTransform handleRect { get => m_HandleRect; set { m_HandleRect = value; Draw(); } }
        public Direction direction { get => m_Direction; set { m_Direction = value; Draw(); } }
        public float minValue { get => m_MinValue; set { m_MinValue = value; Set(m_Value); Draw(); } }
        public float maxValue { get => m_MaxValue; set { m_MaxValue = value; Set(m_Value); Draw(); } }
        public bool wholeNumbers { get => m_WholeNumbers; set { m_WholeNumbers = value; Set(m_Value); Draw(); } }
        public virtual float value { get => m_WholeNumbers ? Mathf.Round(m_Value) : m_Value; set => Set(value); }
        public virtual void SetValueWithoutNotify(float input) => Set(input, false);
        public float normalizedValue { get => Mathf.Approximately(m_MinValue, m_MaxValue) ? 0f : Mathf.InverseLerp(m_MinValue, m_MaxValue, value); set => this.value = Mathf.Lerp(m_MinValue, m_MaxValue, value); }
        public SliderEvent onValueChanged { get => changed; set => changed = value; }

        bool Vertical => m_Direction >= Direction.BottomToTop;
        bool Reversed => m_Direction == Direction.RightToLeft || m_Direction == Direction.TopToBottom;
        /// <summary>Gamepad step: a tenth of the range, or one for whole numbers.</summary>
        float Step => m_WholeNumbers ? 1f : (m_MaxValue - m_MinValue) * 0.1f;

        protected virtual void Set(float input, bool sendCallback = true)
        {
            float v = Mathf.Clamp(input, m_MinValue, m_MaxValue); if (m_WholeNumbers) v = Mathf.Round(v); if (m_Value == v) return; m_Value = v; Draw(); if (sendCallback) changed.Invoke(v);
        }
        void Draw()
        {
            int a = Vertical ? 1 : 0; float t = normalizedValue; if (Reversed) t = 1f - t;
            if (m_FillRect && m_FillRect.parent)
            {
                // A filled image keeps its size and shows the value by its fill amount.
                if (m_FillRect.TryGetComponent(out Image i) && i.type == Image.Type.Filled) i.fillAmount = normalizedValue; else { Vector2 lo = Vector2.zero, hi = Vector2.one; if (Reversed) lo[a] = t; else hi[a] = t; m_FillRect.anchorMin = lo; m_FillRect.anchorMax = hi; }
            }
            if (m_HandleRect && m_HandleRect.parent) { Vector2 lo = Vector2.zero, hi = Vector2.one; lo[a] = hi[a] = t; m_HandleRect.anchorMin = lo; m_HandleRect.anchorMax = hi; }
        }
        protected override void OnEnable() { base.OnEnable(); Set(m_Value, false); Draw(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); if (IsActive()) Draw(); }

        void Follow(PointerEventData e)
        {
            var track = m_HandleRect ? m_HandleRect.parent as RectTransform : m_FillRect ? m_FillRect.parent as RectTransform : null; int a = Vertical ? 1 : 0; if (!track || track.rect.size[a] <= 0f) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out Vector2 p)) return; float t = Mathf.Clamp01((p[a] - grab[a] - track.rect.position[a]) / track.rect.size[a]); normalizedValue = Reversed ? 1f - t : t;
        }
        bool Usable(PointerEventData e) => IsActive() && IsInteractable() && e.button == PointerEventData.InputButton.Left;
        public override void OnPointerDown(PointerEventData eventData)
        {
            if (!Usable(eventData)) return; base.OnPointerDown(eventData); grab = Vector2.zero;
            // On the handle: keep the finger where it took hold. Elsewhere: jump there.
            if (m_HandleRect && RectTransformUtility.RectangleContainsScreenPoint(m_HandleRect, eventData.pointerPressRaycast.screenPosition, eventData.enterEventCamera)) { if (RectTransformUtility.ScreenPointToLocalPointInRectangle(m_HandleRect, eventData.pointerPressRaycast.screenPosition, eventData.pressEventCamera, out Vector2 p)) grab = p; } else Follow(eventData);
        }
        public virtual void OnDrag(PointerEventData eventData) { if (Usable(eventData)) Follow(eventData); }
        public virtual void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public override void OnMove(AxisEventData eventData)
        {
            if (!IsActive() || !IsInteractable()) { base.OnMove(eventData); return; } bool sideways = eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right; if (sideways == Vertical) { base.OnMove(eventData); return; }
            bool up = eventData.moveDir == MoveDirection.Right || eventData.moveDir == MoveDirection.Up; Set(value + (up != Reversed ? Step : -Step));
        }
        public override Selectable FindSelectableOnLeft() => navigation.mode == Navigation.Mode.Automatic && !Vertical ? null : base.FindSelectableOnLeft();
        public override Selectable FindSelectableOnRight() => navigation.mode == Navigation.Mode.Automatic && !Vertical ? null : base.FindSelectableOnRight();
        public override Selectable FindSelectableOnUp() => navigation.mode == Navigation.Mode.Automatic && Vertical ? null : base.FindSelectableOnUp();
        public override Selectable FindSelectableOnDown() => navigation.mode == Navigation.Mode.Automatic && Vertical ? null : base.FindSelectableOnDown();
        public void SetDirection(Direction direction, bool includeRectLayouts)
        {
            bool turned = Vertical != direction >= Direction.BottomToTop; m_Direction = direction; if (includeRectLayouts && turned && transform is RectTransform r) { r.sizeDelta = new Vector2(r.sizeDelta.y, r.sizeDelta.x); } Draw();
        }
        public virtual void Rebuild(CanvasUpdate executing) { }
        public virtual void LayoutComplete() { }
        public virtual void GraphicUpdateComplete() { }
        Transform ICanvasElement.transform => transform;
    }

    /// <summary>A handle whose length shows how much of something is visible and whose place shows where.</summary>
    [RequireComponent(typeof(RectTransform))]
    public class Scrollbar : Selectable, IBeginDragHandler, IDragHandler, IInitializePotentialDragHandler, ICanvasElement
    {
        public enum Direction { LeftToRight = 0, RightToLeft = 1, BottomToTop = 2, TopToBottom = 3 }
        [Serializable] public class ScrollEvent : UnityEvent<float> { }
        [SerializeField] RectTransform m_HandleRect; [SerializeField] Direction m_Direction; [SerializeField] float m_Value, m_Size = 0.2f; [SerializeField] int m_NumberOfSteps; ScrollEvent changed = new ScrollEvent(); Vector2 grab;
        protected Scrollbar() { }
        public RectTransform handleRect { get => m_HandleRect; set { m_HandleRect = value; Draw(); } }
        public Direction direction { get => m_Direction; set { m_Direction = value; Draw(); } }
        public float value { get => m_NumberOfSteps > 1 ? Mathf.Round(m_Value * (m_NumberOfSteps - 1)) / (m_NumberOfSteps - 1) : m_Value; set => Set(value, true); }
        public virtual void SetValueWithoutNotify(float input) => Set(input, false);
        public float size { get => m_Size; set { value = Mathf.Clamp01(value); if (m_Size == value) return; m_Size = value; Draw(); } }
        public int numberOfSteps { get => m_NumberOfSteps; set { m_NumberOfSteps = value; Set(m_Value, true); Draw(); } }
        public ScrollEvent onValueChanged { get => changed; set => changed = value; }
        bool Vertical => m_Direction >= Direction.BottomToTop;
        bool Reversed => m_Direction == Direction.RightToLeft || m_Direction == Direction.TopToBottom;
        void Set(float input, bool tell) { float old = value; m_Value = Mathf.Clamp01(input); if (old == value) return; Draw(); if (tell) changed.Invoke(value); }
        void Draw()
        {
            if (!m_HandleRect || !m_HandleRect.parent) return; int a = Vertical ? 1 : 0; float at = value * (1f - m_Size); Vector2 lo = Vector2.zero, hi = Vector2.one; if (Reversed) { lo[a] = 1f - at - m_Size; hi[a] = 1f - at; } else { lo[a] = at; hi[a] = at + m_Size; } m_HandleRect.anchorMin = lo; m_HandleRect.anchorMax = hi;
        }
        protected override void OnEnable() { base.OnEnable(); Draw(); }
        bool Usable(PointerEventData e) => IsActive() && IsInteractable() && e.button == PointerEventData.InputButton.Left;
        void Follow(PointerEventData e)
        {
            var track = m_HandleRect ? m_HandleRect.parent as RectTransform : null; int a = Vertical ? 1 : 0; if (!track || !RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out Vector2 p)) return;
            float free = track.rect.size[a] * (1f - m_Size); if (free <= 0f) return; float t = Mathf.Clamp01((p[a] - grab[a] - track.rect.position[a] - track.rect.size[a] * m_Size * 0.5f) / free); Set(Reversed ? 1f - t : t, true);
        }
        public override void OnPointerDown(PointerEventData eventData)
        {
            if (!Usable(eventData)) return; base.OnPointerDown(eventData); grab = Vector2.zero;
            if (m_HandleRect && RectTransformUtility.RectangleContainsScreenPoint(m_HandleRect, eventData.position, eventData.pressEventCamera)) { if (RectTransformUtility.ScreenPointToLocalPointInRectangle(m_HandleRect, eventData.position, eventData.pressEventCamera, out Vector2 p)) grab = p - m_HandleRect.rect.center; } else Follow(eventData);
        }
        public virtual void OnBeginDrag(PointerEventData eventData) { }
        public virtual void OnDrag(PointerEventData eventData) { if (Usable(eventData)) Follow(eventData); }
        public virtual void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;
        public override void OnMove(AxisEventData eventData)
        {
            bool sideways = eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right; if (!IsActive() || !IsInteractable() || sideways == Vertical) { base.OnMove(eventData); return; }
            float step = m_NumberOfSteps > 1 ? 1f / (m_NumberOfSteps - 1) : 0.1f; bool up = eventData.moveDir == MoveDirection.Right || eventData.moveDir == MoveDirection.Up; Set(value + (up != Reversed ? step : -step), true);
        }
        public virtual void Rebuild(CanvasUpdate executing) { }
        public virtual void LayoutComplete() { }
        public virtual void GraphicUpdateComplete() { }
        Transform ICanvasElement.transform => transform;
    }
}
