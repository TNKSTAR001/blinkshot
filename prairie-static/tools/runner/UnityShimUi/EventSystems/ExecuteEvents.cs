using System;
using System.Collections.Generic;
using PrairieStatic.Runner;

namespace UnityEngine.EventSystems
{
    /// <summary>Sends an event to the handlers on an object, or up the hierarchy to the first object that has one.</summary>
    public static class ExecuteEvents
    {
        public delegate void EventFunction<T1>(T1 handler, BaseEventData eventData);
        public static T ValidateEventData<T>(BaseEventData data) where T : class => data as T ?? throw new ArgumentException("Invalid type: " + data.GetType() + " passed to event expecting " + typeof(T));

        public static EventFunction<IPointerMoveHandler> pointerMoveHandler { get; } = (h, d) => h.OnPointerMove((PointerEventData)d);
        public static EventFunction<IPointerEnterHandler> pointerEnterHandler { get; } = (h, d) => h.OnPointerEnter((PointerEventData)d);
        public static EventFunction<IPointerExitHandler> pointerExitHandler { get; } = (h, d) => h.OnPointerExit((PointerEventData)d);
        public static EventFunction<IPointerDownHandler> pointerDownHandler { get; } = (h, d) => h.OnPointerDown((PointerEventData)d);
        public static EventFunction<IPointerUpHandler> pointerUpHandler { get; } = (h, d) => h.OnPointerUp((PointerEventData)d);
        public static EventFunction<IPointerClickHandler> pointerClickHandler { get; } = (h, d) => h.OnPointerClick((PointerEventData)d);
        public static EventFunction<IInitializePotentialDragHandler> initializePotentialDrag { get; } = (h, d) => h.OnInitializePotentialDrag((PointerEventData)d);
        public static EventFunction<IBeginDragHandler> beginDragHandler { get; } = (h, d) => h.OnBeginDrag((PointerEventData)d);
        public static EventFunction<IDragHandler> dragHandler { get; } = (h, d) => h.OnDrag((PointerEventData)d);
        public static EventFunction<IEndDragHandler> endDragHandler { get; } = (h, d) => h.OnEndDrag((PointerEventData)d);
        public static EventFunction<IDropHandler> dropHandler { get; } = (h, d) => h.OnDrop((PointerEventData)d);
        public static EventFunction<IScrollHandler> scrollHandler { get; } = (h, d) => h.OnScroll((PointerEventData)d);
        public static EventFunction<IUpdateSelectedHandler> updateSelectedHandler { get; } = (h, d) => h.OnUpdateSelected(d);
        public static EventFunction<ISelectHandler> selectHandler { get; } = (h, d) => h.OnSelect(d);
        public static EventFunction<IDeselectHandler> deselectHandler { get; } = (h, d) => h.OnDeselect(d);
        public static EventFunction<IMoveHandler> moveHandler { get; } = (h, d) => h.OnMove((AxisEventData)d);
        public static EventFunction<ISubmitHandler> submitHandler { get; } = (h, d) => h.OnSubmit(d);
        public static EventFunction<ICancelHandler> cancelHandler { get; } = (h, d) => h.OnCancel(d);

        // Handlers may add or remove components or send further events, so each call works on its own list.
        static readonly Stack<List<Component>> Lists = new Stack<List<Component>>();
        static bool Active(Component c) => !(c is Behaviour b) || b.isActiveAndEnabled;

        public static bool Execute<T>(GameObject target, BaseEventData eventData, EventFunction<T> functor) where T : IEventSystemHandler
        {
            if (!target || !target.activeInHierarchy) return false; var list = Lists.Count > 0 ? Lists.Pop() : new List<Component>(8); list.Clear();
            var all = target.components; for (int i = 0; i < all.Count; i++) if (all[i] is T && Active(all[i])) list.Add(all[i]);
            int n = list.Count;
            for (int i = 0; i < n; i++)
            {
                if (!list[i]) continue;
                try { functor((T)(object)list[i], eventData); } catch (Exception e) when (!PlayerLoop.ThrowOnScriptError) { PlayerLoop.ScriptErrors++; Debug.LogException(e, list[i]); }
            }
            Lists.Push(list); return n > 0;
        }
        public static GameObject ExecuteHierarchy<T>(GameObject root, BaseEventData eventData, EventFunction<T> callbackFunction) where T : IEventSystemHandler
        {
            // The event may destroy or reparent things; the path is fixed first.
            if (!root) return null; for (var t = root.transform; t; t = t.parent) if (CanHandleEvent<T>(t.gameObject)) { Execute(t.gameObject, eventData, callbackFunction); return t.gameObject; }
            return null;
        }
        public static bool CanHandleEvent<T>(GameObject go) where T : IEventSystemHandler
        {
            if (!go || !go.activeInHierarchy) return false; var all = go.components; for (int i = 0; i < all.Count; i++) if (all[i] is T && Active(all[i])) return true; return false;
        }
        public static GameObject GetEventHandler<T>(GameObject root) where T : IEventSystemHandler
        {
            if (!root) return null; for (var t = root.transform; t; t = t.parent) if (CanHandleEvent<T>(t.gameObject)) return t.gameObject; return null;
        }
    }
}
