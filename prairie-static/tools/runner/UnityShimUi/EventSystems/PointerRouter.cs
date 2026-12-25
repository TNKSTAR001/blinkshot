using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>One finger or the mouse as the host sees it this frame. Position is in screen pixels, origin at the lower left.</summary>
    public struct UiPointer
    {
        public int Id; public Vector2 Position; public bool Down;
        /// <summary>The system took the touch away (a gesture, a call): release without a click.</summary>
        public bool Canceled;
        /// <summary>Stays in the list while up, so it can hover. Fingers do not.</summary>
        public bool Mouse;
        public Vector2 Scroll;
    }
    /// <summary>Directional input for menus, from a gamepad or keyboard.</summary>
    public struct UiNavigation { public Vector2 Move; public bool Submit, Cancel; }

    /// <summary>
    /// Sends pointer events. Every finger has its own state from press to release, so a thumb on the wheel, one on the pedals and a third turning the camera never
    /// interfere: each keeps the object it pressed, even after sliding off it.
    /// </summary>
    internal sealed class PointerRouter
    {
        sealed class Finger { public PointerEventData Data; public bool Down, Seen, Mouse; }

        const float MultiClickSeconds = 0.3f, RepeatDelay = 0.45f, RepeatEvery = 0.11f;
        readonly EventSystem system; readonly List<Finger> fingers = new List<Finger>(); readonly Stack<Finger> pool = new Stack<Finger>(); readonly List<RaycastResult> hits = new List<RaycastResult>();
        float lastClick = -10f; GameObject lastClickOn; int clicks;
        MoveDirection heldMove = MoveDirection.None; float nextMove; bool submitWas, cancelWas; AxisEventData axis; BaseEventData plain;

        public PointerRouter(EventSystem owner) { system = owner; }

        public bool IsOver(int id)
        {
            for (int i = 0; i < fingers.Count; i++) if ((id == -1 || fingers[i].Data.pointerId == id) && fingers[i].Data.pointerEnter) return true; return false;
        }
        public override string ToString() { string s = ""; foreach (var f in fingers) s += f.Data + "\n"; return s; }

        public void Process(ReadOnlySpan<UiPointer> pointers)
        {
            for (int i = 0; i < fingers.Count; i++) fingers[i].Seen = false;
            for (int i = 0; i < pointers.Length; i++) { var f = Find(pointers[i]); f.Seen = true; Step(f, pointers[i]); }
            // A finger that is gone without a word was lifted between two frames.
            for (int i = fingers.Count - 1; i >= 0; i--)
            {
                var f = fingers[i]; if (f.Seen && (f.Down || f.Mouse)) continue; if (f.Down) { f.Data.delta = Vector2.zero; Release(f, false); }
                Hover(f.Data, null); fingers.RemoveAt(i); f.Data.pointerCurrentRaycast = default; pool.Push(f);
            }
        }
        /// <summary>Lets go of everything without clicking, for focus loss and pause.</summary>
        public void CancelAll()
        {
            for (int i = fingers.Count - 1; i >= 0; i--) { var f = fingers[i]; if (f.Down) Release(f, true); Hover(f.Data, null); fingers.RemoveAt(i); }
        }

        Finger Find(in UiPointer p)
        {
            for (int i = 0; i < fingers.Count; i++) if (fingers[i].Data.pointerId == p.Id) return fingers[i];
            var f = pool.Count > 0 ? pool.Pop() : new Finger { Data = new PointerEventData(system) }; var d = f.Data; d.pointerId = p.Id; d.position = p.Position; d.delta = Vector2.zero; d.button = PointerEventData.InputButton.Left; d.clickCount = 0; d.pointerPress = null; d.pointerClick = null; d.pointerDrag = null; d.rawPointerPress = null; d.pointerEnter = null; d.dragging = false; d.hovered.Clear();
            f.Down = false; f.Mouse = p.Mouse; fingers.Add(f); return f;
        }

        void Step(Finger f, in UiPointer p)
        {
            var d = f.Data; d.Reset(); d.delta = p.Position - d.position; d.position = p.Position; d.scrollDelta = p.Scroll; d.pressure = p.Down ? 1f : 0f;
            system.RaycastAll(d, hits); d.pointerCurrentRaycast = hits.Count > 0 ? hits[0] : default; hits.Clear();
            bool pressed = p.Down && !f.Down, released = !p.Down && f.Down;
            // A finger that has just landed must enter before it presses; one that lifts leaves only after the release.
            Hover(d, d.pointerCurrentRaycast.gameObject);
            if (pressed) { f.Down = true; d.delta = Vector2.zero; Press(d); }
            else if (f.Down) { if (d.IsPointerMoving()) ExecuteEvents.ExecuteHierarchy(d.pointerEnter, d, ExecuteEvents.pointerMoveHandler); Drag(d); }
            if (released || p.Canceled && f.Down) Release(f, p.Canceled);
            if (d.IsScrolling()) ExecuteEvents.ExecuteHierarchy(ExecuteEvents.GetEventHandler<IScrollHandler>(d.pointerCurrentRaycast.gameObject), d, ExecuteEvents.scrollHandler);
        }

        void Press(PointerEventData d)
        {
            GameObject hit = d.pointerCurrentRaycast.gameObject; d.eligibleForClick = true; d.dragging = false; d.useDragThreshold = true; d.pressPosition = d.position; d.pointerPressRaycast = d.pointerCurrentRaycast;
            // Touching something else ends the current selection, unless the touched thing is what is selected.
            if (ExecuteEvents.GetEventHandler<ISelectHandler>(hit) != system.currentSelectedGameObject) system.SetSelectedGameObject(null, d);
            GameObject click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit), taken = ExecuteEvents.ExecuteHierarchy(hit, d, ExecuteEvents.pointerDownHandler); if (taken == null) taken = click;
            float now = Time.unscaledTime; clicks = taken != null && taken == lastClickOn && now - lastClick < MultiClickSeconds ? clicks + 1 : 1; lastClickOn = taken; d.clickCount = clicks; d.clickTime = now;
            d.pointerPress = taken; d.rawPointerPress = hit; d.pointerClick = click; d.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
            if (d.pointerDrag != null) ExecuteEvents.Execute(d.pointerDrag, d, ExecuteEvents.initializePotentialDrag);
        }

        void Drag(PointerEventData d)
        {
            if (!d.pointerDrag || !d.IsPointerMoving()) return;
            if (!d.dragging)
            {
                float limit = system.pixelDragThreshold; if (d.useDragThreshold && (d.position - d.pressPosition).sqrMagnitude < limit * limit) return;
                ExecuteEvents.Execute(d.pointerDrag, d, ExecuteEvents.beginDragHandler); d.dragging = true;
            }
            // A list that starts to scroll takes the press away from the button under the finger.
            if (d.pointerPress != d.pointerDrag) { ExecuteEvents.Execute(d.pointerPress, d, ExecuteEvents.pointerUpHandler); d.eligibleForClick = false; d.pointerPress = null; d.rawPointerPress = null; }
            ExecuteEvents.Execute(d.pointerDrag, d, ExecuteEvents.dragHandler);
        }

        void Release(Finger f, bool canceled)
        {
            var d = f.Data; f.Down = false; GameObject over = d.pointerCurrentRaycast.gameObject; ExecuteEvents.Execute(d.pointerPress, d, ExecuteEvents.pointerUpHandler);
            if (!canceled && d.eligibleForClick && d.pointerClick && d.pointerClick == ExecuteEvents.GetEventHandler<IPointerClickHandler>(over)) { lastClick = Time.unscaledTime; ExecuteEvents.Execute(d.pointerClick, d, ExecuteEvents.pointerClickHandler); }
            if (d.dragging && d.pointerDrag) { if (!canceled) ExecuteEvents.ExecuteHierarchy(over, d, ExecuteEvents.dropHandler); ExecuteEvents.Execute(d.pointerDrag, d, ExecuteEvents.endDragHandler); }
            d.eligibleForClick = false; d.pointerPress = null; d.rawPointerPress = null; d.pointerClick = null; d.pointerDrag = null; d.dragging = false;
        }

        /// <summary>Exit goes to what the pointer left, innermost first; enter to what it reached. Shared ancestors hear nothing.</summary>
        void Hover(PointerEventData d, GameObject target)
        {
            if (d.pointerEnter == target && target) return; if (!d.pointerEnter && !target) { d.pointerEnter = null; d.hovered.Clear(); return; }
            var list = d.hovered; d.fullyExited = target == null;
            for (int i = 0; i < list.Count;) { if (list[i] && target && target.transform.IsChildOf(list[i].transform)) { i++; continue; } var g = list[i]; list.RemoveAt(i); ExecuteEvents.Execute(g, d, ExecuteEvents.pointerExitHandler); }
            d.pointerEnter = target; if (!target) return;
            int at = 0; for (var t = target.transform; t; t = t.parent) { var g = t.gameObject; if (list.Contains(g)) break; list.Insert(at++, g); ExecuteEvents.Execute(g, d, ExecuteEvents.pointerEnterHandler); }
        }

        // ---------------------------------------------------------------- menus

        public void Navigate(in UiNavigation n)
        {
            var chosen = system.currentSelectedGameObject; plain ??= new BaseEventData(system); if (chosen) { plain.Reset(); ExecuteEvents.Execute(chosen, plain, ExecuteEvents.updateSelectedHandler); }
            if (!system.sendNavigationEvents) return; MoveDirection dir = Direction(n.Move); float now = Time.unscaledTime;
            bool submit = n.Submit && !submitWas, cancel = n.Cancel && !cancelWas; submitWas = n.Submit; cancelWas = n.Cancel; bool step = false;
            if (dir == MoveDirection.None) heldMove = dir; else if (dir != heldMove) { heldMove = dir; nextMove = now + RepeatDelay; step = true; } else if (now >= nextMove) { nextMove = now + RepeatEvery; step = true; }
            if (!chosen) { if ((step || submit) && system.firstSelectedGameObject && system.firstSelectedGameObject.activeInHierarchy) system.SetSelectedGameObject(system.firstSelectedGameObject); return; }
            if (step) { axis ??= new AxisEventData(system); axis.Reset(); axis.moveDir = dir; axis.moveVector = n.Move; ExecuteEvents.Execute(chosen, axis, ExecuteEvents.moveHandler); }
            plain.Reset(); if (submit) ExecuteEvents.Execute(chosen, plain, ExecuteEvents.submitHandler); if (cancel) ExecuteEvents.Execute(chosen, plain, ExecuteEvents.cancelHandler);
        }
        static MoveDirection Direction(Vector2 v)
        {
            if (v.sqrMagnitude < 0.36f) return MoveDirection.None; return Mathf.Abs(v.x) > Mathf.Abs(v.y) ? v.x > 0f ? MoveDirection.Right : MoveDirection.Left : v.y > 0f ? MoveDirection.Up : MoveDirection.Down;
        }
    }
}
