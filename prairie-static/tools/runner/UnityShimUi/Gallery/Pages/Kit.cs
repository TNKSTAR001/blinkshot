using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>The few building blocks all pages share. Positions are units from the upper left of the parent, y down, on a sheet of 1600 x 740.</summary>
    public static class Kit
    {
        public static readonly Color32 Paper = C(0x0F1316), Raised = C(0x161B1F), Selected = C(0x20272C), Track = C(0x2C343A), Rule = C(0x3D454A), RuleStrong = C(0x73756F), Bone = C(0xECE4D2), Dim = C(0xBDB7A7), Faint = C(0x8F8C81), Amber = C(0xEBA53C), Red = C(0xF0573E);
        public const string Regular = "BarlowCondensed-Regular", Medium = "BarlowCondensed-Medium", SemiBold = "BarlowCondensed-SemiBold", Mono = "FieldbookMono-Regular", MonoMedium = "FieldbookMono-Medium";
        public static Color32 C(int rgb, byte a = 255) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, a);

        public static Canvas Sheet(Transform parent, string name, int order = 0)
        {
            var g = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); g.transform.SetParent(parent, false); var c = g.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = g.GetComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1600f, 740f); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 0.5f; return c;
        }
        public static RectTransform Node(Transform parent, string name, float x, float y, float w, float h)
        {
            var g = new GameObject(name, typeof(RectTransform)); var r = (RectTransform)g.transform; r.SetParent(parent, false); r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); return r;
        }
        public static T Add<T>(Transform parent, string name, float x, float y, float w, float h) where T : Component => Node(parent, name, x, y, w, h).gameObject.AddComponent<T>();
        public static Image Box(Transform parent, float x, float y, float w, float h, Color32 c, string name = "Box") { var i = Add<Image>(parent, name, x, y, w, h); i.color = c; return i; }
        /// <summary>A rule one device pixel wide at 1080 lines.</summary>
        public static Image Line(Transform parent, float x, float y, float w, float h) => Box(parent, x, y, Mathf.Max(w, 0.7f), Mathf.Max(h, 0.7f), Rule, "Rule");
        public static TextMeshProUGUI Text(Transform parent, string text, float x, float y, float w, float h, float size, string face, Color32 c, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, float spacing = 0f)
        {
            var t = Add<TextMeshProUGUI>(parent, "Text", x, y, w, h); t.font = Resources.Load<TMP_FontAsset>("Fonts/" + face); t.fontSize = size; t.color = c; t.alignment = align; t.characterSpacing = spacing; t.raycastTarget = false; t.text = text; return t;
        }
        /// <summary>Small letterspaced capitals over a hairline, as on a printed form.</summary>
        public static void Heading(Transform parent, string text, float x, float y, float w) { Text(parent, text.ToUpperInvariant(), x, y, w, 24f, 17f, Medium, Faint, TextAlignmentOptions.TopLeft, 9f); Line(parent, x, y + 25f, w, 0f); }

        static Sprite plate;
        /// <summary>Hairline frame with register ticks in the corners: 48 px, 16 px of it border.</summary>
        public static Sprite Plate
        {
            get
            {
                if (plate) return plate; const int n = 48; var p = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    int dx = Mathf.Min(x, n - 1 - x), dy = Mathf.Min(y, n - 1 - y); bool edge = dx == 3 && dy >= 3 || dy == 3 && dx >= 3, tick = dx <= 12 && dy == 0 || dy <= 12 && dx == 0; p[y * n + x] = edge ? C(0x73756F) : tick ? C(0xECE4D2) : dx > 3 && dy > 3 ? C(0x161B1F) : new Color32(0x16, 0x1B, 0x1F, 0);
                }
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false, false) { name = "Plate", filterMode = FilterMode.Bilinear }; t.SetPixels32(p); t.Apply(); plate = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 146f, 0, SpriteMeshType.FullRect, new Vector4(16f, 16f, 16f, 16f)); plate.name = "Plate"; return plate;
            }
        }
        public static Image Frame(Transform parent, float x, float y, float w, float h, string name = "Plate") { var i = Add<Image>(parent, name, x, y, w, h); i.sprite = Plate; i.type = Image.Type.Sliced; return i; }

        static Sprite disc;
        public static Sprite Disc
        {
            get
            {
                if (disc) return disc; const int n = 128; var p = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float d = Mathf.Sqrt((x - 63.5f) * (x - 63.5f) + (y - 63.5f) * (y - 63.5f)); p[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(62.5f - d) * 255f)); }
                var t = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { name = "Disc" }; t.SetPixels32(p); t.Apply(); disc = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 100f); return disc;
            }
        }
        public static Button Button(Transform parent, string text, float x, float y, float w, float h)
        {
            var face = Frame(parent, x, y, w, h, text); face.color = Color.white; var b = face.gameObject.AddComponent<Button>(); var c = b.colors; c.normalColor = Color.white; c.highlightedColor = new Color(1.25f, 1.25f, 1.25f); c.pressedColor = new Color(2.1f, 2.1f, 2f); c.selectedColor = Color.white; c.disabledColor = new Color(1f, 1f, 1f, 0.35f); c.fadeDuration = 0.06f; b.colors = c;
            var t = Text(face.transform, text.ToUpperInvariant(), 0f, 0f, w, h, 24f, SemiBold, Bone, TextAlignmentOptions.Center, 6f); t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one; t.rectTransform.pivot = new Vector2(0.5f, 0.5f); t.rectTransform.anchoredPosition = Vector2.zero; t.rectTransform.sizeDelta = Vector2.zero; return b;
        }
        public static Slider Slider(Transform parent, float x, float y, float w, float h, float value, bool vertical = false)
        {
            var root = Add<Image>(parent, "Slider", x, y, w, h); root.color = Color.clear; var s = root.gameObject.AddComponent<Slider>(); var track = Box(root.transform, 0f, 0f, 0f, 0f, Track, "Track"); Pin(track.rectTransform, vertical ? new Vector2(0.5f, 0f) : new Vector2(0f, 0.5f), vertical ? new Vector2(0.5f, 1f) : new Vector2(1f, 0.5f), vertical ? new Vector2(3f, 0f) : new Vector2(0f, 3f));
            var fill = Box(root.transform, 0f, 0f, 0f, 0f, Bone, "Fill"); Pin(fill.rectTransform, track.rectTransform.anchorMin, track.rectTransform.anchorMax, track.rectTransform.sizeDelta); var area = Node(root.transform, "Area", 0f, 0f, 0f, 0f); Pin(area, Vector2.zero, Vector2.one, Vector2.zero); var handle = Box(area, 0f, 0f, 0f, 0f, Bone, "Handle"); handle.rectTransform.pivot = new Vector2(0.5f, 0.5f); handle.rectTransform.sizeDelta = vertical ? new Vector2(0f, 8f) : new Vector2(8f, 0f); handle.rectTransform.anchoredPosition = Vector2.zero;
            s.direction = vertical ? UnityEngine.UI.Slider.Direction.BottomToTop : UnityEngine.UI.Slider.Direction.LeftToRight; s.fillRect = fill.rectTransform; s.handleRect = handle.rectTransform; s.targetGraphic = handle; s.value = value; return s;
        }
        public static void Pin(RectTransform r, Vector2 min, Vector2 max, Vector2 grow) { r.pivot = new Vector2(0.5f, 0.5f); r.anchorMin = min; r.anchorMax = max; r.anchoredPosition = Vector2.zero; r.sizeDelta = grow; }
        public static Toggle Toggle(Transform parent, string text, float x, float y, bool on, ToggleGroup group = null)
        {
            var hit = Add<Image>(parent, text, x, y, 260f, 44f); hit.color = Color.clear; var box = Frame(hit.transform, 0f, 8f, 28f, 28f, "Box"); var mark = Box(box.transform, 0f, 0f, 0f, 0f, Bone, "Mark"); Pin(mark.rectTransform, Vector2.zero, Vector2.one, new Vector2(-14f, -14f)); Text(hit.transform, text, 42f, 0f, 220f, 44f, 26f, Regular, Bone, TextAlignmentOptions.Left);
            var t = hit.gameObject.AddComponent<Toggle>(); t.graphic = mark; t.targetGraphic = box; t.isOn = on; if (group != null) t.group = group; return t;
        }
    }

    /// <summary>An open or closed line of even width, drawn as a mesh. Points in local units.</summary>
    public sealed class Trace : MaskableGraphic
    {
        public Vector2[] Points = System.Array.Empty<Vector2>(); public int Count = -1; public float Width = 2f; public bool Closed;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); int n = Count < 0 ? Points.Length : Count; if (n < 2) return; Color32 c = color; float h = Width * 0.5f; for (int i = 0; i < n; i++)
            {
                Vector2 p = Points[i], a = i > 0 ? Points[i - 1] : Closed ? Points[n - 1] : p, b = i < n - 1 ? Points[i + 1] : Closed ? Points[0] : p, u = (p - a).normalized, v = (b - p).normalized; if (u == Vector2.zero) u = v; if (v == Vector2.zero) v = u; Vector2 t = (u + v).normalized; if (t == Vector2.zero) t = v; var s = new Vector2(-t.y, t.x); float k = h / Mathf.Max(0.4f, Vector2.Dot(s, new Vector2(-v.y, v.x))); vh.AddVert(p - s * k, c, Vector2.zero); vh.AddVert(p + s * k, c, Vector2.zero);
            }
            for (int i = 0; i < (Closed ? n : n - 1); i++) { int a = i * 2, b = (i + 1) % n * 2; vh.AddTriangle(a, a + 1, b + 1); vh.AddTriangle(a, b + 1, b); }
        }
        public void Changed() => SetVerticesDirty();
    }
}
