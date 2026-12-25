using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Wheel, pedals, camera area and buttons that work at the same time. Runs on the phone as well, where it shows what the screen really reports.</summary>
    public sealed class HandsPage : MonoBehaviour
    {
        public Wheel Steer; public Pedal Gas, Brake; public LookPad Look; public int Horns; TextMeshProUGUI reading, log; readonly List<string> lines = new List<string>(); static HandsPage page;

        public static HandsPage Build(Transform root)
        {
            var s = Kit.Sheet(root, "Hands").transform; page = s.gameObject.AddComponent<HandsPage>(); page.Make(s); return page;
        }
        void Make(Transform s)
        {
            Kit.Heading(s, "Several fingers at once", 48f, 32f, 460f); reading = Kit.Text(s, "", 48f, 72f, 460f, 200f, 26f, Kit.Mono, Kit.Bone); reading.characterSpacing = -3f; Kit.Heading(s, "What the screen reported", 1064f, 32f, 488f); log = Kit.Text(s, "", 1064f, 72f, 488f, 290f, 20f, Kit.Mono, Kit.Dim); log.characterSpacing = -4f; log.lineSpacing = 6f;
            var pad = Kit.Frame(s, 556f, 72f, 460f, 330f, "Camera"); Look = pad.gameObject.AddComponent<LookPad>(); Kit.Text(pad.transform, "Camera", 20f, 14f, 200f, 30f, 20f, Kit.Regular, Kit.Faint); Look.Cross = Kit.Node(pad.transform, "Cross", 230f, 165f, 0f, 0f); Kit.Box(Look.Cross, -22f, -0.75f, 44f, 1.5f, Kit.Bone); Kit.Box(Look.Cross, -0.75f, -22f, 1.5f, 44f, Kit.Bone);
            var hub = Kit.Add<Image>(s, "Wheel", 80f, 372f, 320f, 320f); hub.color = Color.clear; Steer = hub.gameObject.AddComponent<Wheel>(); var arc = Kit.Box(hub.transform, 0f, 0f, 320f, 320f, Kit.Track); arc.sprite = Kit.Disc; arc.raycastTarget = false; Steer.Arc = Kit.Box(hub.transform, 0f, 0f, 320f, 320f, Kit.Amber); Steer.Arc.sprite = Kit.Disc; Steer.Arc.type = Image.Type.Filled; Steer.Arc.fillMethod = Image.FillMethod.Radial360; Steer.Arc.fillOrigin = (int)Image.Origin360.Top; Steer.Arc.raycastTarget = false; var cover = Kit.Box(hub.transform, 5f, 5f, 310f, 310f, Kit.Paper); cover.sprite = Kit.Disc; cover.raycastTarget = false;
            Steer.Rim = Kit.Node(hub.transform, "Rim", 160f, 160f, 0f, 0f); Ring(Steer.Rim, 136f, 26f, Kit.Track); Ring(Steer.Rim, 148f, 1.5f, Kit.RuleStrong); Ring(Steer.Rim, 123f, 1.5f, Kit.RuleStrong); Kit.Box(Steer.Rim, -124f, -10f, 86f, 20f, Kit.Track); Kit.Box(Steer.Rim, 38f, -10f, 86f, 20f, Kit.Track); Kit.Box(Steer.Rim, -10f, 38f, 20f, 86f, Kit.Track); Ring(Steer.Rim, 30f, 18f, Kit.Track); Kit.Box(Steer.Rim, -2.5f, -149f, 5f, 26f, Kit.Bone);
            Brake = MakePedal(s, "Brake", 1130f); Gas = MakePedal(s, "Gas", 1350f); var horn = Kit.Button(s, "Horn", 700f, 560f, 180f, 72f); horn.onClick.AddListener(() => { Horns++; Note("horn", 0, "click"); });
        }
        static Pedal MakePedal(Transform s, string name, float x) { var f = Kit.Frame(s, x, 392f, 180f, 300f, name); var p = f.gameObject.AddComponent<Pedal>(); p.Fill = Kit.Box(f.transform, 4f, 4f, 172f, 292f, Kit.C(0xEBA53C, 90)); p.Fill.sprite = Kit.Disc; p.Fill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.zero); p.Fill.type = Image.Type.Filled; p.Fill.fillMethod = Image.FillMethod.Vertical; p.Fill.fillAmount = 0f; p.Fill.raycastTarget = false; Kit.Text(f.transform, name.ToUpperInvariant(), 0f, 250f, 180f, 30f, 22f, Kit.Medium, Kit.Bone, TextAlignmentOptions.Top, 9f); return p; }
        static void Ring(Transform parent, float radius, float width, Color32 c) { var t = Kit.Add<Trace>(parent, "Ring", 0f, 0f, 0f, 0f); t.color = c; t.Width = width; t.Closed = true; t.raycastTarget = false; var p = new Vector2[96]; for (int i = 0; i < p.Length; i++) { float a = i * Mathf.PI * 2f / p.Length; p[i] = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius; } t.Points = p; }

        public static void Note(string who, int finger, string what)
        {
            if (page == null) return; page.lines.Add((Time.unscaledTime * 1000f).ToString("0").PadLeft(6) + "  " + finger.ToString().PadLeft(2) + "  " + who.PadRight(7) + what); if (page.lines.Count > 11) page.lines.RemoveAt(0); page.log.text = string.Join("\n", page.lines);
        }
        void Update() { reading.SetText("steer {0:0}°\ngas   {1:0} %\nbrake {2:0} %\nlook  {3:0}° {4:0}°\nhorn  {5:0}", Steer.Degrees, Gas.Value * 100f, Brake.Value * 100f, Look.Angles.x, Look.Angles.y, Horns); }
    }

    public sealed class Wheel : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public RectTransform Rim; public Image Arc; public float Degrees; float grip; bool held;
        float Angle(PointerEventData e) { RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out Vector2 p); p -= ((RectTransform)transform).rect.center; return Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg; }
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
        public void OnPointerDown(PointerEventData e) { held = true; grip = Angle(e); HandsPage.Note("wheel", e.pointerId, "press"); }
        public void OnDrag(PointerEventData e) { float a = Angle(e); Degrees = Mathf.Clamp(Degrees + Mathf.DeltaAngle(grip, a), -150f, 150f); grip = a; }
        public void OnPointerUp(PointerEventData e) { held = false; HandsPage.Note("wheel", e.pointerId, "release"); }
        void Update() { if (!held) Degrees = Mathf.MoveTowards(Degrees, 0f, 360f * Time.deltaTime); Rim.localRotation = Quaternion.Euler(0f, 0f, -Degrees); Arc.fillClockwise = Degrees >= 0f; Arc.fillAmount = Mathf.Abs(Degrees) / 360f; }
    }
    public sealed class Pedal : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public Image Fill; public float Value; bool held; float want;
        void Set(PointerEventData e) { var r = (RectTransform)transform; RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position, e.pressEventCamera, out Vector2 p); want = Mathf.Clamp01(Mathf.InverseLerp(r.rect.yMin, r.rect.yMax - 20f, p.y)); }
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
        public void OnPointerDown(PointerEventData e) { held = true; Set(e); HandsPage.Note(name.ToLowerInvariant(), e.pointerId, "press"); }
        public void OnDrag(PointerEventData e) => Set(e);
        public void OnPointerUp(PointerEventData e) { held = false; HandsPage.Note(name.ToLowerInvariant(), e.pointerId, "release"); }
        void Update() { Value = Mathf.MoveTowards(Value, held ? want : 0f, 6f * Time.deltaTime); Fill.fillAmount = Value; }
    }
    public sealed class LookPad : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Cross; public Vector2 Angles;
        public void OnBeginDrag(PointerEventData e) => HandsPage.Note("camera", e.pointerId, "drag begins");
        public void OnDrag(PointerEventData e) { Angles += e.delta * 0.2f; Cross.anchoredPosition = new Vector2(230f + Mathf.Clamp(Angles.x * 2f, -200f, 200f), -165f + Mathf.Clamp(Angles.y * 2f, -140f, 140f)); }
        public void OnEndDrag(PointerEventData e) => HandsPage.Note("camera", e.pointerId, "drag ends");
    }
}
