using System;
using System.Collections.Generic;
using UnityEngine.EventSystems;

namespace UnityEngine.UI
{
    [Serializable]
    public struct ColorBlock : IEquatable<ColorBlock>
    {
        [SerializeField] Color n, h, p, s, d; [SerializeField] float mul, fade;
        public Color normalColor { get => n; set => n = value; }
        public Color highlightedColor { get => h; set => h = value; }
        public Color pressedColor { get => p; set => p = value; }
        public Color selectedColor { get => s; set => s = value; }
        public Color disabledColor { get => d; set => d = value; }
        public float colorMultiplier { get => mul; set => mul = value; }
        public float fadeDuration { get => fade; set => fade = value; }
        public static ColorBlock defaultColorBlock = new ColorBlock { n = Color.white, h = new Color32(245, 245, 245, 255), p = new Color32(200, 200, 200, 255), s = new Color32(245, 245, 245, 255), d = new Color32(200, 200, 200, 128), mul = 1f, fade = 0.1f };
        public bool Equals(ColorBlock o) => n == o.n && h == o.h && p == o.p && s == o.s && d == o.d && mul == o.mul && fade == o.fade;
        public override bool Equals(object obj) => obj is ColorBlock o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(n, h, p, s, d, mul, fade);
        public static bool operator ==(ColorBlock point1, ColorBlock point2) => point1.Equals(point2);
        public static bool operator !=(ColorBlock point1, ColorBlock point2) => !point1.Equals(point2);
    }
    [Serializable]
    public struct SpriteState : IEquatable<SpriteState>
    {
        public Sprite highlightedSprite { get; set; }
        public Sprite pressedSprite { get; set; }
        public Sprite selectedSprite { get; set; }
        public Sprite disabledSprite { get; set; }
        public bool Equals(SpriteState o) => highlightedSprite == o.highlightedSprite && pressedSprite == o.pressedSprite && selectedSprite == o.selectedSprite && disabledSprite == o.disabledSprite;
    }
    [Serializable]
    public struct Navigation : IEquatable<Navigation>
    {
        [Flags] public enum Mode { None = 0, Horizontal = 1, Vertical = 2, Automatic = 3, Explicit = 4 }
        public Mode mode { get; set; }
        public bool wrapAround { get; set; }
        public Selectable selectOnUp { get; set; }
        public Selectable selectOnDown { get; set; }
        public Selectable selectOnLeft { get; set; }
        public Selectable selectOnRight { get; set; }
        public static Navigation defaultNavigation => new Navigation { mode = Mode.Automatic };
        public bool Equals(Navigation o) => mode == o.mode && selectOnUp == o.selectOnUp && selectOnDown == o.selectOnDown && selectOnLeft == o.selectOnLeft && selectOnRight == o.selectOnRight;
    }

    /// <summary>Base of controls: knows whether it is usable, hovered, pressed or selected and shows that by tint or sprite.</summary>
    [DisallowMultipleComponent]
    public class Selectable : UIBehaviour, IMoveHandler, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public enum Transition { None = 0, ColorTint = 1, SpriteSwap = 2, Animation = 3 }
        protected enum SelectionState { Normal = 0, Highlighted = 1, Pressed = 2, Selected = 3, Disabled = 4 }

        static readonly List<Selectable> Everyone = new List<Selectable>();
        [SerializeField] Navigation m_Navigation = Navigation.defaultNavigation; [SerializeField] Transition m_Transition = Transition.ColorTint; [SerializeField] ColorBlock m_Colors = ColorBlock.defaultColorBlock; [SerializeField] SpriteState m_SpriteState; [SerializeField] bool m_Interactable = true; [SerializeField] Graphic m_TargetGraphic;
        bool groupAllows = true, inside, down, chosen;
        protected Selectable() { }

        public static Selectable[] allSelectablesArray => Everyone.ToArray();
        public static int allSelectableCount => Everyone.Count;
        public static int AllSelectablesNoAlloc(Selectable[] selectables) { int n = Mathf.Min(selectables.Length, Everyone.Count); for (int i = 0; i < n; i++) selectables[i] = Everyone[i]; return n; }
        public Navigation navigation { get => m_Navigation; set { m_Navigation = value; Show(true); } }
        public Transition transition { get => m_Transition; set { if (m_Transition == value) return; m_Transition = value; Show(true); } }
        public ColorBlock colors { get => m_Colors; set { if (m_Colors == value) return; m_Colors = value; Show(true); } }
        public SpriteState spriteState { get => m_SpriteState; set { m_SpriteState = value; Show(true); } }
        public Graphic targetGraphic { get => m_TargetGraphic; set { if (ReferenceEquals(m_TargetGraphic, value)) return; m_TargetGraphic = value; Show(true); } }
        public Image image { get => m_TargetGraphic as Image; set => targetGraphic = value; }
        public bool interactable
        {
            get => m_Interactable;
            set { if (m_Interactable == value) return; m_Interactable = value; if (!value && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject) EventSystem.current.SetSelectedGameObject(null); Show(false); }
        }
        /// <summary>Usable: switched on itself and in every canvas group above.</summary>
        public virtual bool IsInteractable() => groupAllows && m_Interactable;
        protected SelectionState currentSelectionState => !IsInteractable() ? SelectionState.Disabled : down ? SelectionState.Pressed : chosen ? SelectionState.Selected : inside ? SelectionState.Highlighted : SelectionState.Normal;
        protected bool IsHighlighted() => IsActive() && IsInteractable() && inside && !down && !chosen;
        protected bool IsPressed() => IsActive() && IsInteractable() && down;

        protected override void Awake() { if (!m_TargetGraphic) m_TargetGraphic = GetComponent<Graphic>(); }
        protected override void OnEnable() { base.OnEnable(); Everyone.Add(this); down = false; chosen = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject; ReadGroups(); Show(true); }
        protected override void OnDisable() { Everyone.Remove(this); InstantClearState(); base.OnDisable(); }
        protected override void OnTransformParentChanged() { base.OnTransformParentChanged(); OnCanvasGroupChanged(); }
        protected override void OnCanvasGroupChanged() { bool was = groupAllows; ReadGroups(); if (was != groupAllows && IsActive()) Show(false); }
        void ReadGroups()
        {
            groupAllows = true; for (var t = go.tr; !ReferenceEquals(t, null); t = t.parentTr) if (t is RectTransform r && r.group != null) { if (!r.group.interactable) { groupAllows = false; return; } if (r.group.ignoreParentGroups) return; }
        }
        protected virtual void InstantClearState() { inside = down = chosen = false; if (m_TargetGraphic) { if (m_Transition == Transition.ColorTint) m_TargetGraphic.CrossFadeColor(Color.white, 0f, true, true); else if (m_Transition == Transition.SpriteSwap && image) image.overrideSprite = null; } }
        void Show(bool instant) { if (IsActive()) DoStateTransition(currentSelectionState, instant); }
        protected virtual void DoStateTransition(SelectionState state, bool instant)
        {
            if (!gameObject.activeInHierarchy || !m_TargetGraphic) return;
            if (m_Transition == Transition.ColorTint)
            {
                Color c = state == SelectionState.Highlighted ? m_Colors.highlightedColor : state == SelectionState.Pressed ? m_Colors.pressedColor : state == SelectionState.Selected ? m_Colors.selectedColor : state == SelectionState.Disabled ? m_Colors.disabledColor : m_Colors.normalColor;
                m_TargetGraphic.CrossFadeColor(c * m_Colors.colorMultiplier, instant ? 0f : m_Colors.fadeDuration, true, true);
            }
            else if (m_Transition == Transition.SpriteSwap && image) image.overrideSprite = state == SelectionState.Highlighted ? m_SpriteState.highlightedSprite : state == SelectionState.Pressed ? m_SpriteState.pressedSprite : state == SelectionState.Selected ? m_SpriteState.selectedSprite : state == SelectionState.Disabled ? m_SpriteState.disabledSprite : null;
        }

        public virtual void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return; if (IsInteractable() && m_Navigation.mode != Navigation.Mode.None && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject, eventData); down = true; Show(false);
        }
        public virtual void OnPointerUp(PointerEventData eventData) { if (eventData.button != PointerEventData.InputButton.Left) return; down = false; Show(false); }
        public virtual void OnPointerEnter(PointerEventData eventData) { inside = true; Show(false); }
        public virtual void OnPointerExit(PointerEventData eventData) { inside = false; Show(false); }
        public virtual void OnSelect(BaseEventData eventData) { chosen = true; Show(false); }
        public virtual void OnDeselect(BaseEventData eventData) { chosen = false; Show(false); }
        public virtual void Select() { if (EventSystem.current == null || EventSystem.current.alreadySelecting) return; EventSystem.current.SetSelectedGameObject(gameObject); }

        // ---------------------------------------------------------------- moving between controls

        public virtual void OnMove(AxisEventData eventData)
        {
            Selectable next = eventData.moveDir == MoveDirection.Left ? FindSelectableOnLeft() : eventData.moveDir == MoveDirection.Right ? FindSelectableOnRight() : eventData.moveDir == MoveDirection.Up ? FindSelectableOnUp() : eventData.moveDir == MoveDirection.Down ? FindSelectableOnDown() : null;
            if (next != null && next.IsActive()) eventData.selectedObject = next.gameObject;
        }
        public virtual Selectable FindSelectableOnLeft() => m_Navigation.mode == Navigation.Mode.Explicit ? m_Navigation.selectOnLeft : (m_Navigation.mode & Navigation.Mode.Horizontal) != 0 ? FindSelectable(transform.rotation * Vector3.left) : null;
        public virtual Selectable FindSelectableOnRight() => m_Navigation.mode == Navigation.Mode.Explicit ? m_Navigation.selectOnRight : (m_Navigation.mode & Navigation.Mode.Horizontal) != 0 ? FindSelectable(transform.rotation * Vector3.right) : null;
        public virtual Selectable FindSelectableOnUp() => m_Navigation.mode == Navigation.Mode.Explicit ? m_Navigation.selectOnUp : (m_Navigation.mode & Navigation.Mode.Vertical) != 0 ? FindSelectable(transform.rotation * Vector3.up) : null;
        public virtual Selectable FindSelectableOnDown() => m_Navigation.mode == Navigation.Mode.Explicit ? m_Navigation.selectOnDown : (m_Navigation.mode & Navigation.Mode.Vertical) != 0 ? FindSelectable(transform.rotation * Vector3.down) : null;

        /// <summary>
        /// The closest usable control in a direction. Distance along the direction counts once, distance across it three times unless the two rectangles overlap across, so a
        /// neighbour in the same row wins over a nearer one a row away.
        /// </summary>
        public Selectable FindSelectable(Vector3 dir)
        {
            dir = dir.normalized; Vector3 side = new Vector3(-dir.y, dir.x, 0f); Extent(this, dir, out float a0, out float a1); Extent(this, side, out float s0, out float s1); Selectable best = null; float cost = float.MaxValue;
            foreach (var other in Everyone)
            {
                if (other == this || !other || !other.IsInteractable() || other.m_Navigation.mode == Navigation.Mode.None) continue; Extent(other, dir, out float b0, out float b1); Extent(other, side, out float t0, out float t1);
                float mid = (b0 + b1) * 0.5f; if (mid <= (a0 + a1) * 0.5f + 1f || b1 <= a1) continue; float ahead = Mathf.Max(0f, b0 - a1), across = Mathf.Max(0f, Mathf.Max(t0 - s1, s0 - t1)), offset = Mathf.Abs((t0 + t1) - (s0 + s1)) * 0.5f, c = ahead + across * 3f + offset * 0.2f; if (c < cost) { cost = c; best = other; }
            }
            return best;
        }
        static readonly Vector3[] Corners = new Vector3[4];
        static void Extent(Selectable s, Vector3 axis, out float low, out float high)
        {
            low = float.MaxValue; high = -low; if (!(s.transform is RectTransform r)) { low = high = Vector3.Dot(s.transform.position, axis); return; } r.GetWorldCorners(Corners); for (int i = 0; i < 4; i++) { float d = Vector3.Dot(Corners[i], axis); low = Mathf.Min(low, d); high = Mathf.Max(high, d); }
        }
    }
}
