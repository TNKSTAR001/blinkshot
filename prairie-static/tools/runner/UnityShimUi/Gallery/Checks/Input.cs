using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Writes down every pointer event it gets.</summary>
    internal sealed class Ear : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public static readonly List<string> Heard = new List<string>(); void Note(string what, PointerEventData e) => Heard.Add(name + " " + what + " " + e.pointerId);
        public void OnPointerDown(PointerEventData e) => Note("down", e); public void OnPointerUp(PointerEventData e) => Note("up", e); public void OnPointerClick(PointerEventData e) => Note("click", e); public void OnPointerEnter(PointerEventData e) => Note("enter", e); public void OnPointerExit(PointerEventData e) => Note("exit", e);
    }
    internal sealed class Dragger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Vector2 Total; public int Begun, Ended, Presses; public bool Immediate; public int Finger = -99;
        public void OnInitializePotentialDrag(PointerEventData e) { if (Immediate) e.useDragThreshold = false; }
        public void OnPointerDown(PointerEventData e) { Presses++; Finger = e.pointerId; } public void OnPointerUp(PointerEventData e) => Finger = -99;
        public void OnBeginDrag(PointerEventData e) => Begun++; public void OnDrag(PointerEventData e) => Total += e.delta; public void OnEndDrag(PointerEventData e) => Ended++;
    }

    internal static partial class Checks
    {
        static string Said() { string s = string.Join(", ", Ear.Heard); Ear.Heard.Clear(); return s; }
        static Image Panel(Transform parent, string name, float x, float y, float w, float h) => Place<Image>(parent, name, x, y, w, h);
        static T With<T>(Component c) where T : Component => c.gameObject.AddComponent<T>();

        static void Events()
        {
            var root = bench.Canvas().transform; var back = Panel(root, "back", 0f, 0f, 800f, 700f); With<Ear>(back); var top = Panel(root, "top", 100f, 100f, 200f, 200f); With<Ear>(top); var inner = Panel(top.transform, "inner", 50f, 50f, 50f, 50f); bench.Step(); Ear.Heard.Clear();
            bench.Touch(0, 120f, 120f); bench.Step(); Same("press: enters first, then presses the topmost", Said(), "top enter 0, top down 0"); bench.Lift(0); bench.Step(); Same("release in place: up, click, leave", Said(), "top up 0, top click 0, top exit 0");
            bench.Touch(0, 170f, 170f); bench.Step(); Same("a press on a child that does not listen reaches its parent", Said(), "top enter 0, top down 0"); bench.Touch(0, 500f, 500f); bench.Step(); Same("sliding off: exit and enter, no up", Said(), "top exit 0, back enter 0"); bench.Lift(0); bench.Step(); Same("released elsewhere: up goes to the pressed one, no click", Said(), "top up 0, back exit 0");
            bench.Touch(0, 170f, 170f); bench.Step(); bench.Touch(0, 176f, 174f); bench.Step(); bench.Lift(0); bench.Step(); Same("a small wobble still clicks", Said(), "top enter 0, top down 0, top up 0, top click 0, top exit 0");
            bench.Touch(0, 170f, 170f); bench.Step(); bench.Lift(0, true); bench.Step(); Same("a cancelled touch never clicks", Said(), "top enter 0, top down 0, top up 0, top exit 0");
            bench.Touch(0, 120f, 120f); bench.Touch(1, 600f, 600f); bench.Step(); bench.Lift(1); bench.Step(); bench.Lift(0); bench.Step(); Same("two fingers do not mix", Said(), "top enter 0, top down 0, back enter 1, back down 1, back up 1, back click 1, back exit 1, top up 0, top click 0, top exit 0");
            top.raycastTarget = false; inner.raycastTarget = false; bench.Touch(0, 120f, 120f); bench.Step(); bench.Lift(0); bench.Step(); Same("raycastTarget off lets the touch through", Said(), "back enter 0, back down 0, back up 0, back click 0, back exit 0"); top.raycastTarget = true;
            var g = With<CanvasGroup>(top); g.blocksRaycasts = false; bench.Touch(0, 120f, 120f); bench.Step(); bench.Lift(0); bench.Step(); Same("a group that does not block lets it through", Said(), "back enter 0, back down 0, back up 0, back click 0, back exit 0"); g.blocksRaycasts = true;
            var over = bench.Canvas("Over", 5).transform; var sheet = Panel(over, "sheet", 110f, 110f, 50f, 50f); With<Ear>(sheet); bench.Step(); bench.Touch(0, 120f, 120f); bench.Step(); bench.Lift(0); bench.Step(); Same("the canvas with the higher order wins", Said(), "sheet enter 0, sheet down 0, sheet up 0, sheet click 0, sheet exit 0");
            sheet.raycastPadding = new Vector4(20f, 0f, 0f, 0f); bench.Touch(0, 120f, 120f); bench.Step(); bench.Lift(0); bench.Step(); Same("raycastPadding shrinks the target", Said(), "top enter 0, top down 0, top up 0, top click 0, top exit 0"); That("pointer over interface, by finger", !EventSystem.current.IsPointerOverGameObject(0)); bench.Touch(0, 120f, 120f); bench.Step(); That("pointer over interface while down", EventSystem.current.IsPointerOverGameObject(0)); bench.Lift(0); bench.Step(); Said();
            var mask = Place<RectTransform>(root, "window", 900f, 100f, 100f, 100f); mask.gameObject.AddComponent<RectMask2D>(); var wide = Panel(mask, "wide", 0f, 0f, 400f, 100f); With<Ear>(wide); bench.Step(); bench.Touch(0, 950f, 150f); bench.Step(); bench.Lift(0); bench.Step(); Same("inside a mask", Said(), "wide enter 0, wide down 0, wide up 0, wide click 0, wide exit 0"); bench.Touch(0, 1100f, 150f); bench.Step(); bench.Lift(0); bench.Step(); Same("what a mask hides cannot be touched", Said(), "");
            bench.Mouse(120f, 300f, false); bench.Step(); bench.Mouse(120f, 110f, false); bench.Step(); Same("the mouse hovers", Said(), "back enter -1, back exit -1, top enter -1"); bench.Mouse(120f, 110f, true); bench.Step(); bench.Mouse(120f, 110f, false); bench.Step(); Same("and clicks without leaving", Said(), "top down -1, top up -1, top click -1");
        }

        static void Hands()
        {
            var root = bench.Canvas().transform; var wheel = With<Dragger>(Panel(root, "wheel", 50f, 50f, 300f, 300f)); var gas = With<Dragger>(Panel(root, "gas", 1300f, 50f, 200f, 300f)); var look = With<Dragger>(Panel(root, "look", 500f, 100f, 700f, 600f)); wheel.Immediate = gas.Immediate = true; var button = Panel(root, "button", 1300f, 500f, 100f, 100f); int clicks = 0; var b = With<Button>(button); b.onClick.AddListener(() => clicks++); bench.Step();
            // Left thumb steers, right thumb presses the pedal, a third finger turns the camera, a fourth taps a button, all in the same frames.
            for (int i = 0; i < 60; i++)
            {
                bench.Touch(0, 200f + i * 2f, 200f); if (i >= 5 && i < 55) bench.Touch(3, 1400f, 200f - i); if (i == 55) bench.Lift(3); if (i >= 10 && i < 40) bench.Touch(7, 800f - i * 3f, 400f + i); if (i == 40) bench.Lift(7); if (i == 20) bench.Touch(5, 1350f, 550f); if (i == 23) bench.Lift(5); bench.Step();
                if (i == 30) Same("each finger holds its own control", wheel.Finger + "," + gas.Finger + "," + look.Finger, "0,3,7");
            }
            bench.Lift(0); bench.Step(); Near("wheel moved by its finger only", wheel.Total, new Vector2(118f, 0f)); Near("pedal moved by its finger only", gas.Total, new Vector2(0f, -49f)); Near("camera moved by its finger, less nothing", look.Total, new Vector2(-87f + 0f, 29f), 13f); Same("button tapped meanwhile", clicks, 1); Same("presses", wheel.Presses + "," + gas.Presses + "," + look.Presses, "1,1,1"); Same("drags begun and ended", wheel.Begun + wheel.Ended + "," + (gas.Begun + gas.Ended) + "," + (look.Begun + look.Ended), "2,2,2");
            bench.Touch(0, 200f, 200f); bench.Step(); bench.Touch(0, 1400f, 600f); bench.Step(); Same("a finger that slides off keeps its control", wheel.Finger, 0); PlayerLoop.Focus(false); Same("losing focus lets go", wheel.Finger, -99); PlayerLoop.Focus(true); bench.Lift(0); bench.Step();
            var d = With<Dragger>(Panel(root, "threshold", 400f, 10f, 80f, 80f)); bench.Step(); bench.Touch(2, 420f, 40f); bench.Step(); bench.Touch(2, 429f, 40f); bench.Step(); Same("nine pixels are no drag", d.Begun, 0); bench.Touch(2, 430f, 40f); bench.Step(); Same("ten are", d.Begun, 1); bench.Lift(2); bench.Step();
        }

        static void Widgets()
        {
            var root = bench.Canvas().transform; int clicks = 0; var face = Panel(root, "button", 100f, 100f, 200f, 60f); var b = With<Button>(face); b.onClick.AddListener(() => clicks++); var colors = b.colors; colors.normalColor = Color.white; colors.pressedColor = new Color(0.5f, 0.5f, 0.5f); colors.disabledColor = new Color(1f, 1f, 1f, 0.25f); colors.fadeDuration = 0.1f; b.colors = colors; bench.Step();
            bench.Touch(0, 150f, 120f); bench.Step(0.02f); for (int i = 0; i < 8; i++) bench.Step(0.02f); Near("pressed tint after the fade", face.canvasRenderer.GetColor().r, 0.5f); bench.Lift(0); bench.Step(0.02f); Same("clicked", clicks, 1); for (int i = 0; i < 8; i++) bench.Step(0.02f); b.interactable = false; for (int i = 0; i < 8; i++) bench.Step(0.02f); Near("disabled tint", face.canvasRenderer.GetColor().a, 0.25f); bench.Touch(0, 150f, 120f); bench.Step(); bench.Lift(0); bench.Step(); Same("disabled buttons do not click", clicks, 1);
            b.interactable = true; var g = With<CanvasGroup>(b); g.interactable = false; bench.Touch(0, 150f, 120f); bench.Step(); bench.Lift(0); bench.Step(); Same("a group switched off disables it", clicks, 1); g.interactable = true;
            var sg = Panel(root, "slider", 100f, 300f, 220f, 20f); var fillArea = Node(sg.transform, "area"); fillArea.anchorMin = Vector2.zero; fillArea.anchorMax = Vector2.one; fillArea.sizeDelta = new Vector2(-20f, 0f); var handle = Node(fillArea, "handle"); handle.gameObject.AddComponent<Image>(); handle.sizeDelta = new Vector2(20f, 0f); var s = With<Slider>(sg); s.handleRect = handle; s.minValue = 0f; s.maxValue = 10f; float last = -1f; s.onValueChanged.AddListener(v => last = v); bench.Step();
            bench.Touch(0, 160f, 310f); bench.Step(); Near("slider jumps to the finger", s.value, 2.5f); bench.Touch(0, 260f, 310f); bench.Step(); Near("and follows it", s.value, 7.5f); Near("telling listeners", last, 7.5f); bench.Touch(0, 900f, 310f); bench.Step(); Near("held at the end", s.value, 10f); bench.Lift(0); bench.Step(); Near("handle anchored at the value", handle.anchorMin.x, 1f); s.wholeNumbers = true; s.value = 3.4f; Near("whole numbers", s.value, 3f); s.SetValueWithoutNotify(6f); Near("silent change", last, 3f); Near("silent change moves the handle", handle.anchorMin.x, 0.6f);
            var tg = Panel(root, "t1", 400f, 100f, 50f, 50f); var th = Panel(root, "t2", 500f, 100f, 50f, 50f); var group = With<ToggleGroup>(Node(root, "group")); var t1 = With<Toggle>(tg); var t2 = With<Toggle>(th); t1.isOn = true; t2.isOn = false; t1.group = group; t2.group = group; bench.Step(); bench.Touch(0, 525f, 125f); bench.Step(); bench.Lift(0); bench.Step(); Same("toggle group: one at a time", t1.isOn + "," + t2.isOn, "False,True"); bench.Touch(0, 525f, 125f); bench.Step(); bench.Lift(0); bench.Step(); Same("toggle group: the last one stays on", t2.isOn, true);
            EventSystem.current.SetSelectedGameObject(t2.gameObject); bench.Navigation.Move = new Vector2(-1f, 0f); bench.Step(); Same("stick moves the selection", EventSystem.current.currentSelectedGameObject.name, "t1"); bench.Navigation = default; bench.Step(); bench.Navigation.Submit = true; bench.Step(); bench.Step(); bench.Navigation = default; bench.Step(); Same("submit presses it once", t1.isOn, true);
        }

        static void Scrolling()
        {
            var root = bench.Canvas().transform; var view = Panel(root, "list", 100f, 100f, 300f, 400f); view.gameObject.AddComponent<RectMask2D>(); var content = Node(view.transform, "content"); content.anchorMin = new Vector2(0f, 1f); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1f); content.sizeDelta = new Vector2(0f, 1000f); var s = With<ScrollRect>(view); s.content = content; s.viewport = view.rectTransform; s.horizontal = false; s.inertia = true; s.decelerationRate = 0.135f;
            int clicks = 0; var item = Panel(content, "item", 0f, 0f, 300f, 60f); item.rectTransform.anchorMin = item.rectTransform.anchorMax = new Vector2(0f, 1f); item.rectTransform.pivot = new Vector2(0f, 1f); item.rectTransform.anchoredPosition = new Vector2(0f, -200f); With<Button>(item).onClick.AddListener(() => clicks++); bench.Step(); Near("starts at the top", s.verticalNormalizedPosition, 1f);
            bench.Touch(0, 200f, 280f); bench.Step(); bench.Lift(0); bench.Step(); Same("a tap reaches the row", clicks, 1); bench.Touch(0, 200f, 280f); bench.Step(); for (int i = 1; i <= 10; i++) { bench.Touch(0, 200f, 280f + i * 12f); bench.Step(); }
            Near("content follows the finger from where the drag began", content.anchoredPosition.y, 120f - 12f, 12.01f); float at = content.anchoredPosition.y; bench.Lift(0); bench.Step(); Same("dragging the list does not press the row", clicks, 1); That("it glides on after release", content.anchoredPosition.y > at + 5f, (content.anchoredPosition.y - at).ToString("0.0")); float v0 = s.velocity.y; for (int i = 0; i < 60; i++) bench.Step(); Near("speed after one second is 13.5 % of what it was", s.velocity.y / v0, 0.135f, 0.004f); for (int i = 0; i < 400; i++) bench.Step(); Near("and it stops", s.velocity.y, 0f); That("inside its range", content.anchoredPosition.y <= 600f && content.anchoredPosition.y >= 0f, content.anchoredPosition.y.ToString("0"));
            s.verticalNormalizedPosition = 0f; bench.Step(); Near("bottom: content offset", content.anchoredPosition.y, 600f); bench.Touch(0, 200f, 200f); bench.Step(); for (int i = 1; i <= 30; i++) { bench.Touch(0, 200f, 200f + i * 10f); bench.Step(); } float over = content.anchoredPosition.y - 600f; That("rubber band past the end", over > 40f && over < 200f, over.ToString("0.0")); bench.Lift(0); for (int i = 0; i < 90; i++) bench.Step(); Near("springs back", content.anchoredPosition.y, 600f, 0.5f);
            s.movementType = ScrollRect.MovementType.Clamped; bench.Touch(0, 200f, 200f); bench.Step(); for (int i = 1; i <= 30; i++) { bench.Touch(0, 200f, 200f + i * 10f); bench.Step(); } Near("clamped stops at the end", content.anchoredPosition.y, 600f, 0.01f); bench.Lift(0); bench.Step(); bench.Mouse(200f, 200f, false, 1f); float before = content.anchoredPosition.y; s.scrollSensitivity = 30f; bench.Step(); bench.Step(); That("mouse wheel scrolls up", content.anchoredPosition.y < before - 10f, (content.anchoredPosition.y - before).ToString("0.0"));
        }
    }
}
