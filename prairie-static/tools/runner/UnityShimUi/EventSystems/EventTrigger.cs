using System;
using System.Collections.Generic;
using UnityEngine.Events;

namespace UnityEngine.EventSystems
{
    public enum EventTriggerType { PointerEnter = 0, PointerExit = 1, PointerDown = 2, PointerUp = 3, PointerClick = 4, Drag = 5, Drop = 6, Scroll = 7, UpdateSelected = 8, Select = 9, Deselect = 10, Move = 11, InitializePotentialDrag = 12, BeginDrag = 13, EndDrag = 14, Submit = 15, Cancel = 16 }

    /// <summary>Forwards every event to listener lists.</summary>
    public class EventTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler, IScrollHandler, IUpdateSelectedHandler, ISelectHandler, IDeselectHandler, IMoveHandler, ISubmitHandler, ICancelHandler
    {
        [Serializable] public class TriggerEvent : UnityEvent<BaseEventData> { }
        [Serializable] public class Entry { public EventTriggerType eventID = EventTriggerType.PointerClick; public TriggerEvent callback = new TriggerEvent(); }
        List<Entry> list;
        protected EventTrigger() { }
        public List<Entry> triggers { get => list ??= new List<Entry>(); set => list = value; }
        void Send(EventTriggerType id, BaseEventData data) { var l = triggers; for (int i = 0; i < l.Count; i++) if (l[i].eventID == id) l[i].callback?.Invoke(data); }
        public virtual void OnPointerEnter(PointerEventData eventData) => Send(EventTriggerType.PointerEnter, eventData);
        public virtual void OnPointerExit(PointerEventData eventData) => Send(EventTriggerType.PointerExit, eventData);
        public virtual void OnDrag(PointerEventData eventData) => Send(EventTriggerType.Drag, eventData);
        public virtual void OnDrop(PointerEventData eventData) => Send(EventTriggerType.Drop, eventData);
        public virtual void OnPointerDown(PointerEventData eventData) => Send(EventTriggerType.PointerDown, eventData);
        public virtual void OnPointerUp(PointerEventData eventData) => Send(EventTriggerType.PointerUp, eventData);
        public virtual void OnPointerClick(PointerEventData eventData) => Send(EventTriggerType.PointerClick, eventData);
        public virtual void OnSelect(BaseEventData eventData) => Send(EventTriggerType.Select, eventData);
        public virtual void OnDeselect(BaseEventData eventData) => Send(EventTriggerType.Deselect, eventData);
        public virtual void OnScroll(PointerEventData eventData) => Send(EventTriggerType.Scroll, eventData);
        public virtual void OnMove(AxisEventData eventData) => Send(EventTriggerType.Move, eventData);
        public virtual void OnUpdateSelected(BaseEventData eventData) => Send(EventTriggerType.UpdateSelected, eventData);
        public virtual void OnInitializePotentialDrag(PointerEventData eventData) => Send(EventTriggerType.InitializePotentialDrag, eventData);
        public virtual void OnBeginDrag(PointerEventData eventData) => Send(EventTriggerType.BeginDrag, eventData);
        public virtual void OnEndDrag(PointerEventData eventData) => Send(EventTriggerType.EndDrag, eventData);
        public virtual void OnSubmit(BaseEventData eventData) => Send(EventTriggerType.Submit, eventData);
        public virtual void OnCancel(BaseEventData eventData) => Send(EventTriggerType.Cancel, eventData);
    }
}
