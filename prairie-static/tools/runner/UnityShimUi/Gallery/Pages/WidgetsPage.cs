using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Everything that can be pressed, dragged or filled.</summary>
    public static class WidgetsPage
    {
        public static Button Hovered, Held; public static ScrollRect List; public static Slider Dragged;

        public static void Build(Transform root)
        {
            var s = Kit.Sheet(root, "Widgets").transform; Kit.Heading(s, "Buttons", 48f, 32f, 460f); Kit.Button(s, "Drive", 48f, 72f, 222f, 60f); Hovered = Kit.Button(s, "Under the mouse", 286f, 72f, 222f, 60f); Held = Kit.Button(s, "Held down", 48f, 144f, 222f, 60f); Kit.Button(s, "Not now", 286f, 144f, 222f, 60f).interactable = false;
            Kit.Heading(s, "Switches", 48f, 230f, 460f); Kit.Toggle(s, "Radio beeps", 48f, 264f, true); Kit.Toggle(s, "Tilt steering", 48f, 306f, false); var g = Kit.Node(s, "Group", 0f, 0f, 0f, 0f).gameObject.AddComponent<ToggleGroup>(); Kit.Toggle(s, "60 frames", 286f, 264f, false, g); Kit.Toggle(s, "120 frames", 286f, 306f, true, g);
            Kit.Heading(s, "Sliders", 48f, 376f, 460f); Kit.Text(s, "Engine", 48f, 414f, 120f, 30f, 22f, Kit.Regular, Kit.Dim); Kit.Slider(s, 168f, 412f, 250f, 28f, 0.2f); Kit.Text(s, "20", 440f, 412f, 68f, 30f, 24f, Kit.Mono, Kit.Bone, TextAlignmentOptions.TopRight); Kit.Text(s, "Wind", 48f, 462f, 120f, 30f, 22f, Kit.Regular, Kit.Dim); Dragged = Kit.Slider(s, 168f, 460f, 250f, 28f, 0.65f); var n = Kit.Text(s, "65", 440f, 460f, 68f, 30f, 24f, Kit.Mono, Kit.Bone, TextAlignmentOptions.TopRight); Dragged.onValueChanged.AddListener(v => n.SetText("{0:0}", v * 100f));
            for (int i = 0; i < 5; i++) { Kit.Slider(s, 60f + i * 92f, 524f, 40f, 150f, 0.15f + i * 0.19f, true); Kit.Text(s, new[] { "31", "62", "125", "250", "500" }[i], 48f + i * 92f, 680f, 64f, 24f, 18f, Kit.Mono, Kit.Faint, TextAlignmentOptions.Top); }

            Kit.Heading(s, "Panels keep their corners", 556f, 32f, 480f); Kit.Frame(s, 556f, 72f, 60f, 60f); Kit.Frame(s, 632f, 72f, 180f, 60f); Kit.Frame(s, 828f, 72f, 208f, 132f); Kit.Frame(s, 556f, 148f, 256f, 56f); var hollow = Kit.Frame(s, 850f, 94f, 164f, 88f); hollow.fillCenter = false;
            Kit.Heading(s, "Filled", 556f, 230f, 480f); var methods = new[] { Image.FillMethod.Horizontal, Image.FillMethod.Vertical, Image.FillMethod.Radial90, Image.FillMethod.Radial180, Image.FillMethod.Radial360 };
            for (int i = 0; i < 5; i++) { float x = 556f + i * 98f; var under = Kit.Box(s, x, 268f, 84f, 84f, Kit.Track); under.sprite = Kit.Disc; var f = Kit.Box(s, x, 268f, 84f, 84f, i == 4 ? Kit.Amber : Kit.Bone); f.sprite = Kit.Disc; f.type = Image.Type.Filled; f.fillMethod = methods[i]; f.fillAmount = 0.65f; f.fillOrigin = i == 4 ? (int)Image.Origin360.Top : 0; Kit.Text(s, methods[i].ToString(), x, 358f, 84f, 20f, 15f, Kit.Regular, Kit.Faint, TextAlignmentOptions.Top); }
            Kit.Heading(s, "Simple, kept in shape, tiled, cropped, turned", 556f, 398f, 480f); var pic = Map(); var sprite = Sprite.Create(pic, new Rect(0f, 0f, 256f, 128f), new Vector2(0.5f, 0.5f), 100f); for (int i = 0; i < 2; i++) { Kit.Box(s, 556f + i * 98f, 436f, 88f, 88f, Kit.Raised); var im = Kit.Box(s, 556f + i * 98f, 436f, 88f, 88f, Color.white); im.sprite = sprite; im.preserveAspect = i == 1; }
            var tile = Kit.Box(s, 752f, 436f, 88f, 88f, Color.white); tile.sprite = Sprite.Create(Hatch(), new Rect(0f, 0f, 16f, 16f), Vector2.zero, 100f); tile.type = Image.Type.Tiled; var crop = Kit.Add<RawImage>(s, "Crop", 850f, 436f, 88f, 88f); crop.texture = pic; crop.uvRect = new Rect(0.3f, 0.2f, 0.25f, 0.5f); var turned = Kit.Add<RawImage>(s, "Turned", 961f, 449f, 62f, 62f); turned.texture = pic; turned.uvRect = new Rect(0.5f, 0f, 0.5f, 1f); turned.rectTransform.pivot = new Vector2(0.5f, 0.5f); turned.rectTransform.anchoredPosition = new Vector2(992f, -480f); turned.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 30f);
            Kit.Heading(s, "Meshes made by scripts", 556f, 550f, 480f); var pen = Kit.Add<Trace>(s, "Pen", 556f, 590f, 480f, 110f); pen.color = Kit.Bone; pen.Width = 1.6f; pen.Points = Pen(480f, 110f); pen.raycastTarget = false; pen.rectTransform.pivot = new Vector2(0f, 1f); for (int i = 0; i <= 24; i++) Kit.Line(s, 556f + i * 20f, 700f, 0f, i % 6 == 0 ? 10f : 5f);

            Kit.Heading(s, "A list that scrolls", 1084f, 32f, 468f); Kit.Frame(s, 1084f, 72f, 468f, 470f); var window = Kit.Add<Image>(s, "Window", 1092f, 80f, 436f, 454f); window.color = Color.clear; window.gameObject.AddComponent<RectMask2D>(); var content = Kit.Node(window.transform, "Content", 0f, 0f, 436f, 16 * 64f); List = window.gameObject.AddComponent<ScrollRect>(); List.content = content; List.viewport = window.rectTransform; List.horizontal = false;
            string[] places = { "Dunmore co-op", "Harlan farm", "Route 9 overpass", "Pull-off, mile 12", "Substation road", "Cutter elevator", "Water tower", "Rail crossing", "Clay pit", "Gravel yard", "West bridge", "Old schoolhouse", "Tree line", "County barn", "Feed store", "Airstrip" };
            for (int i = 0; i < 16; i++) { var row = Kit.Box(content, 0f, i * 64f, 436f, 64f, i == 2 ? Kit.Selected : new Color32(0x16, 0x1B, 0x1F, 255), "Row"); row.gameObject.AddComponent<Button>(); Kit.Text(row.transform, places[i], 16f, 0f, 280f, 64f, 26f, Kit.Medium, Kit.Bone, TextAlignmentOptions.Left); Kit.Text(row.transform, (3.1f + i * 1.7f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " mi", 280f, 0f, 140f, 64f, 22f, Kit.Mono, i == 2 ? Kit.Amber : Kit.Dim, TextAlignmentOptions.Right); Kit.Line(row.transform, 16f, 63.3f, 404f, 0f); }
            var rail = Kit.Box(s, 1536f, 84f, 6f, 446f, Kit.Track, "Rail"); var thumb = Kit.Box(rail.transform, 0f, 0f, 6f, 40f, Kit.Dim, "Thumb"); Kit.Pin(thumb.rectTransform, Vector2.zero, Vector2.one, Vector2.zero); var bar = rail.gameObject.AddComponent<Scrollbar>(); bar.direction = Scrollbar.Direction.BottomToTop; bar.handleRect = thumb.rectTransform; bar.targetGraphic = thumb; List.verticalScrollbar = bar;
            Kit.Heading(s, "Groups fade as one", 1084f, 566f, 468f); for (int i = 0; i < 4; i++) { var node = Kit.Node(s, "Fade", 1084f + i * 120f, 606f, 108f, 96f); node.gameObject.AddComponent<CanvasGroup>().alpha = 1f - i * 0.28f; Kit.Frame(node, 0f, 0f, 108f, 96f); Kit.Text(node, (100 - i * 28).ToString(), 0f, 10f, 108f, 50f, 40f, Kit.MonoMedium, Kit.Bone, TextAlignmentOptions.Top); Kit.Text(node, "per cent", 0f, 62f, 108f, 24f, 17f, Kit.Regular, Kit.Dim, TextAlignmentOptions.Top); }
        }

        public static Vector2[] Pen(float w, float h)
        {
            var p = new Vector2[240]; for (int i = 0; i < p.Length; i++) { float t = i / (p.Length - 1f), y = 0.28f + 0.03f * Mathf.Sin(t * 46f) + 0.018f * Mathf.Sin(t * 113f + 1f) + 0.12f * t; float k = (t - 0.7f) / 0.022f; y += 0.62f * Mathf.Exp(-k * k) - 0.22f * Mathf.Exp(-(k - 2.4f) * (k - 2.4f)); p[i] = new Vector2(t * w, -h + y * h); } return p;
        }
        /// <summary>A scrap of radar-like picture, so that cropping and turning can be seen.</summary>
        static Texture2D Map()
        {
            var t = new Texture2D(256, 128, TextureFormat.RGBA32, true, false) { name = "Map" }; var p = new Color32[256 * 128]; for (int y = 0; y < 128; y++) for (int x = 0; x < 256; x++) { float n = Mathf.PerlinNoise(x * 0.03f, y * 0.03f) * 0.7f + Mathf.PerlinNoise(x * 0.09f + 9f, y * 0.09f) * 0.3f; Color32 c = Color32.Lerp(Kit.Raised, Kit.Dim, Mathf.Clamp01((Mathf.Floor(n * 9f) / 9f - 0.2f) * 1.4f)); if (x % 32 == 0 || y % 32 == 0) c = Kit.Rule; if (Mathf.Abs(x - 128) < 2 && y > 64) c = Kit.Amber; p[y * 256 + x] = c; } t.SetPixels32(p); t.Apply(); return t;
        }
        static Texture2D Hatch() { var t = new Texture2D(16, 16, TextureFormat.RGBA32, false, false) { name = "Hatch", wrapMode = TextureWrapMode.Repeat }; var p = new Color32[256]; for (int i = 0; i < 256; i++) p[i] = (i % 16 + i / 16) % 8 < 2 ? Kit.RuleStrong : Kit.Raised; t.SetPixels32(p); t.Apply(); return t; }
    }

    /// <summary>Clipping, order, nested canvases, turned and scaled branches, and canvases seen through a camera.</summary>
    public static class MasksPage
    {
        public static void Build(Transform root)
        {
            var s = Kit.Sheet(root, "Masks").transform; Kit.Heading(s, "Masks within masks", 48f, 32f, 480f); Stage(s, 48f, 72f, 230f, 230f, false, 0); Stage(s, 298f, 72f, 230f, 230f, true, 0); Kit.Text(s, "one mask", 48f, 308f, 230f, 24f, 17f, Kit.Regular, Kit.Faint); Kit.Text(s, "a second inside it", 298f, 308f, 230f, 24f, 17f, Kit.Regular, Kit.Faint);
            Stage(s, 48f, 360f, 230f, 230f, false, 40); Stage(s, 298f, 360f, 230f, 230f, true, 40); Kit.Text(s, "soft edge", 48f, 596f, 230f, 24f, 17f, Kit.Regular, Kit.Faint); Kit.Text(s, "soft edge, second inside it", 298f, 596f, 230f, 24f, 17f, Kit.Regular, Kit.Faint);
            Kit.Heading(s, "Order", 576f, 32f, 440f); var a = Kit.Box(s, 576f, 72f, 150f, 110f, Kit.Track); var sub = Kit.Node(s, "Nested", 626f, 102f, 150f, 110f); sub.gameObject.AddComponent<Canvas>(); Kit.Frame(sub, 0f, 0f, 150f, 110f); Kit.Text(sub, "nested canvas, in place", 12f, 12f, 126f, 80f, 20f, Kit.Regular, Kit.Bone); var b = Kit.Box(s, 676f, 142f, 150f, 110f, Kit.C(0xEBA53C, 200)); b.name = "Later sibling"; Kit.Text(b.transform, "later sibling, 78 % solid", 12f, 60f, 126f, 60f, 20f, Kit.Medium, Kit.Paper);
            var top = Kit.Node(s, "On top", 860f, 72f, 150f, 110f); var tc = top.gameObject.AddComponent<Canvas>(); tc.overrideSorting = true; tc.sortingOrder = 4; Kit.Frame(top, 0f, 0f, 150f, 110f); Kit.Text(top, "own sorting, drawn last", 12f, 12f, 126f, 80f, 20f, Kit.Regular, Kit.Bone); var after = Kit.Box(s, 900f, 152f, 116f, 100f, Kit.Selected); Kit.Text(after.transform, "later, yet below", 12f, 36f, 100f, 60f, 20f, Kit.Regular, Kit.Dim);
            Kit.Heading(s, "Turned and scaled", 576f, 290f, 440f); for (int i = 0; i < 9; i++) { var t = Kit.Text(s, "Inflow " + i * 15 + "°", 600f, 560f, 300f, 40f, 26f, Kit.Medium, i % 2 == 0 ? Kit.Bone : Kit.Dim, TextAlignmentOptions.Left); t.rectTransform.pivot = new Vector2(0f, 0.5f); t.margin = new Vector4(70f, 0f, 0f, 0f); t.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 11.25f - 2f); }
            for (int i = 0; i < 4; i++) { var t = Kit.Text(s, "Gust front", 860f, 420f + i * 62f, 156f, 40f, 20f, Kit.SemiBold, Kit.Bone); t.rectTransform.localScale = new Vector3(0.6f + i * 0.45f, 0.6f + i * 0.45f, 1f); }
            Kit.Heading(s, "Through a camera", 1064f, 32f, 488f);
            var eye = new GameObject("Eye"); eye.transform.SetParent(root, false); var cam = eye.AddComponent<Camera>(); cam.fieldOfView = 40f; cam.transform.position = new Vector3(0f, 0f, -10f);
            for (int i = 0; i < 3; i++)
            {
                var g = new GameObject("Sign " + i, typeof(RectTransform), typeof(Canvas)); g.transform.SetParent(root, false); var c = g.GetComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace; c.worldCamera = cam; var r = (RectTransform)g.transform; r.sizeDelta = new Vector2(400f, 160f); r.localScale = Vector3.one * 0.0066f; r.position = new Vector3(4.1f, 1.75f - i * 1.55f, 0f); r.rotation = Quaternion.Euler(0f, -50f + i * 50f, 0f);
                Kit.Frame(r, 0f, 0f, 400f, 160f); Kit.Text(r, "DUNMORE", 24f, 18f, 352f, 80f, 64f, Kit.SemiBold, Kit.Bone, TextAlignmentOptions.TopLeft, 6f); Kit.Text(r, "Population 412", 24f, 98f, 352f, 40f, 30f, Kit.Regular, Kit.Dim);
            }
            var note = Kit.Text(s, "World-space canvases with perspective: the letters stay crisp because the edge width comes from the pixel, not from the size of the text.", 1064f, 640f, 488f, 70f, 20f, Kit.Regular, Kit.Faint);
        }
        static void Stage(Transform s, float x, float y, float w, float h, bool inner, int soft)
        {
            Kit.Box(s, x - 1f, y - 1f, w + 2f, h + 2f, Kit.Rule); Kit.Box(s, x, y, w, h, Kit.Paper); var m = Kit.Node(s, "Mask", x, y, w, h); m.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(soft, soft); Transform inside = m;
            if (inner) { var k = Kit.Node(m, "Inner", 40f, 60f, 260f, 110f); k.gameObject.AddComponent<RectMask2D>(); inside = k; }
            var turn = Kit.Node(inside, "Turn", inner ? 75f : 115f, inner ? 55f : 115f, 0f, 0f); turn.localRotation = Quaternion.Euler(0f, 0f, 18f); for (int i = -9; i < 10; i++) Kit.Box(turn, i * 34f, -260f, 15f, 520f, i == 0 ? Kit.Amber : Kit.Track); Kit.Text(turn, "WALL CLOUD", -240f, -40f, 480f, 90f, 74f, Kit.SemiBold, Kit.Bone, TextAlignmentOptions.Center);
        }
    }
}
