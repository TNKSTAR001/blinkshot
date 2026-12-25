using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Ui;

namespace UnityEngine.EventSystems
{
    /// <summary>Keeps the selection, asks every raycaster what lies under a point, and owns the pointer router that sends the events.</summary>
    [DisallowMultipleComponent]
    public class EventSystem : UIBehaviour
    {
        static readonly List<EventSystem> Systems = new List<EventSystem>();
        BaseInputModule module; GameObject chosen, first; bool selecting, focused = true; BaseEventData dummy;
        internal readonly PointerRouter router;

        protected EventSystem() { router = new PointerRouter(this); }
        public static EventSystem current { get => Systems.Count > 0 ? Systems[0] : null; set { int i = Systems.IndexOf(value); if (i > 0) { Systems.RemoveAt(i); Systems.Insert(0, value); } } }
        public bool sendNavigationEvents { get; set; } = true;
        /// <summary>Movement in pixels that turns a press into a drag.</summary>
        public int pixelDragThreshold { get; set; } = 10;
        public BaseInputModule currentInputModule => module;
        public GameObject firstSelectedGameObject { get => first; set => first = value; }
        public GameObject currentSelectedGameObject => chosen ? chosen : null;
        public bool isFocused => focused;
        public bool alreadySelecting => selecting;
        BaseEventData baseEventDataCache => dummy ??= new BaseEventData(this);

        protected override void OnEnable() { base.OnEnable(); Systems.Add(this); UpdateModules(); }
        protected override void OnDisable() { router.CancelAll(); Systems.Remove(this); base.OnDisable(); }
        protected virtual void OnApplicationFocus(bool hasFocus) { focused = hasFocus; if (!hasFocus) router.CancelAll(); }
        public void UpdateModules() { module = null; foreach (var m in GetComponents<BaseInputModule>()) if (m.isActiveAndEnabled) { module = m; break; } }
        protected virtual void Update() { if (module != null && !(module is StandaloneInputModule)) { module.UpdateModule(); module.Process(); } }

        public void SetSelectedGameObject(GameObject selected) => SetSelectedGameObject(selected, baseEventDataCache);
        public void SetSelectedGameObject(GameObject selected, BaseEventData pointer)
        {
            if (selecting) { Debug.LogError("Attempting to select " + (selected ? selected.name : "nothing") + "while already selecting an object."); return; }
            if (selected == chosen) return; selecting = true;
            try { ExecuteEvents.Execute(chosen, pointer, ExecuteEvents.deselectHandler); chosen = selected; ExecuteEvents.Execute(chosen, pointer, ExecuteEvents.selectHandler); } finally { selecting = false; }
        }

        /// <summary>Everything under the pointer, topmost first.</summary>
        public void RaycastAll(PointerEventData eventData, List<RaycastResult> raycastResults)
        {
            raycastResults.Clear(); for (int i = 0; i < BaseRaycaster.All.Count; i++) { var r = BaseRaycaster.All[i]; if (r && r.IsActive()) r.Raycast(eventData, raycastResults); }
            raycastResults.Sort(TopFirst);
        }
        static readonly Comparison<RaycastResult> TopFirst = (a, b) =>
        {
            if (a.module != b.module)
            {
                Camera ca = a.module.eventCamera, cb = b.module.eventCamera; if (ca != null && cb != null && ca.depth != cb.depth) return ca.depth < cb.depth ? 1 : -1;
                int c = b.module.sortOrderPriority.CompareTo(a.module.sortOrderPriority); if (c != 0) return c; c = b.module.renderOrderPriority.CompareTo(a.module.renderOrderPriority); if (c != 0) return c;
            }
            int d = b.sortingOrder.CompareTo(a.sortingOrder); if (d != 0) return d; d = b.depth.CompareTo(a.depth); if (d != 0) return d; d = a.distance.CompareTo(b.distance); return d != 0 ? d : a.index.CompareTo(b.index);
        };

        /// <summary>For the mouse, or for any finger that is down.</summary>
        public bool IsPointerOverGameObject() => router.IsOver(-1);
        public bool IsPointerOverGameObject(int pointerId) => router.IsOver(pointerId);
        public override string ToString() => "Selected: " + (chosen ? chosen.name : "nothing") + "\n" + router;
    }
}
