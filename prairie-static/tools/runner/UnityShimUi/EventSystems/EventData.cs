using System.Collections.Generic;

namespace UnityEngine.EventSystems
{
    public abstract class AbstractEventData
    {
        protected bool m_Used;
        public virtual bool used => m_Used;
        public virtual void Reset() => m_Used = false;
        public virtual void Use() => m_Used = true;
    }
    public class BaseEventData : AbstractEventData
    {
        readonly EventSystem system;
        public BaseEventData(EventSystem eventSystem) { system = eventSystem; }
        public BaseInputModule currentInputModule => system.currentInputModule;
        public GameObject selectedObject { get => system.currentSelectedGameObject; set => system.SetSelectedGameObject(value, this); }
    }
    public enum MoveDirection { Left = 0, Up = 1, Right = 2, Down = 3, None = 4 }
    public class AxisEventData : BaseEventData
    {
        public AxisEventData(EventSystem eventSystem) : base(eventSystem) { moveVector = Vector2.zero; moveDir = MoveDirection.None; }
        public Vector2 moveVector { get; set; }
        public MoveDirection moveDir { get; set; }
    }

    public struct RaycastResult
    {
        GameObject hit;
        public BaseRaycaster module; public float distance, index; public int depth, sortingGroupID, sortingGroupOrder, sortingLayer, sortingOrder; public Vector3 worldPosition, worldNormal; public Vector2 screenPosition; public int displayIndex;
        public GameObject gameObject { get => hit; set => hit = value; }
        public bool isValid => module != null && hit != null;
        public void Clear() => this = default;
        public override string ToString() => isValid ? "Name: " + hit.name + "\nmodule: " + module + "\nsortingOrder: " + sortingOrder + "\ndepth: " + depth : "";
    }

    /// <summary>State of one finger or mouse button, kept from press to release.</summary>
    public class PointerEventData : BaseEventData
    {
        public enum InputButton { Left = 0, Right = 1, Middle = 2 }
        public enum FramePressState { Pressed = 0, Released = 1, PressedAndReleased = 2, NotChanged = 3 }

        GameObject press;
        public List<GameObject> hovered = new List<GameObject>();
        public PointerEventData(EventSystem eventSystem) : base(eventSystem) { pointerId = -1; }
        /// <summary>Object that received the last enter event.</summary>
        public GameObject pointerEnter { get; set; }
        public GameObject lastPress { get; private set; }
        /// <summary>Object that was hit by the press even if nothing on it handled the event.</summary>
        public GameObject rawPointerPress { get; set; }
        public GameObject pointerDrag { get; set; }
        public GameObject pointerClick { get; set; }
        public RaycastResult pointerCurrentRaycast { get; set; }
        public RaycastResult pointerPressRaycast { get; set; }
        public bool eligibleForClick { get; set; }
        public int displayIndex { get; set; }
        public int pointerId { get; set; }
        public Vector2 position { get; set; }
        public Vector2 delta { get; set; }
        public Vector2 pressPosition { get; set; }
        public float clickTime { get; set; }
        public int clickCount { get; set; }
        public Vector2 scrollDelta { get; set; }
        public bool useDragThreshold { get; set; } = true;
        public bool dragging { get; set; }
        public InputButton button { get; set; }
        public float pressure { get; set; }
        public float tangentialPressure { get; set; }
        public float altitudeAngle { get; set; }
        public float azimuthAngle { get; set; }
        public float twist { get; set; }
        public Vector2 tilt { get; set; }
        public Vector2 radius { get; set; }
        public Vector2 radiusVariance { get; set; }
        public bool fullyExited { get; set; }
        public bool reentered { get; set; }

        public bool IsPointerMoving() => delta.sqrMagnitude > 0f;
        public bool IsScrolling() => scrollDelta.sqrMagnitude > 0f;
        public Camera enterEventCamera => pointerCurrentRaycast.module == null ? null : pointerCurrentRaycast.module.eventCamera;
        public Camera pressEventCamera => pointerPressRaycast.module == null ? null : pointerPressRaycast.module.eventCamera;
        public GameObject pointerPress { get => press; set { if (press == value) return; lastPress = press; press = value; } }
        public override string ToString() => "pointer " + pointerId + " at " + position + " over " + (pointerEnter != null ? pointerEnter.name : "nothing") + (press != null ? ", pressing " + press.name : "") + (dragging ? ", dragging " + pointerDrag.name : "");
    }
}
