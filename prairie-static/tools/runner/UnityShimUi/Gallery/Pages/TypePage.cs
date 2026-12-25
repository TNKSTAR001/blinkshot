using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Faces, sizes, alignment, wrapping, cutting and markup.</summary>
    public static class TypePage
    {
        public static void Build(Transform root)
        {
            var s = Kit.Sheet(root, "Type").transform; Kit.Text(s, "PRAIRIE STATIC", 48f, 26f, 700f, 100f, 72f, Kit.SemiBold, Kit.Bone, TextAlignmentOptions.TopLeft, 14f); Kit.Text(s, "Interface specimen", 640f, 66f, 400f, 40f, 24f, Kit.Regular, Kit.Dim);
            Kit.Heading(s, "Sizes", 48f, 128f, 560f); float y = 160f;
            foreach (var (size, face) in new[] { (64f, Kit.SemiBold), (48f, Kit.Medium), (36f, Kit.Regular), (28f, Kit.Medium), (24f, Kit.Regular), (20f, Kit.Medium), (17f, Kit.Regular), (14f, Kit.Medium), (11f, Kit.Regular) }) { Kit.Text(s, size.ToString("0"), 48f, y, 40f, size * 1.2f, 15f, Kit.Mono, Kit.Faint, TextAlignmentOptions.CaplineLeft); var t = Kit.Text(s, "Rotating wall cloud 4.2 mi W of the co-op", 92f, y, 516f, size * 1.2f, size, face, Kit.Bone); t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Ellipsis; y += size * 1.2f + 3f; }
            Kit.Heading(s, "Instrument figures", 48f, 566f, 560f); var a = Kit.Text(s, "18:40:40  245° at 32 mph\n18:41:11  251° at 47 mph", 48f, 600f, 400f, 70f, 26f, Kit.MonoMedium, Kit.Bone); a.characterSpacing = -3f; Kit.Text(s, "<mspace=0.46em>1111.1\n4704.8</mspace>", 420f, 598f, 90f, 80f, 32f, Kit.Medium, Kit.Amber, TextAlignmentOptions.TopRight); Kit.Text(s, "1111.1\n4704.8", 520f, 598f, 88f, 80f, 32f, Kit.Medium, Kit.Dim, TextAlignmentOptions.TopRight); Kit.Text(s, "equal cells      as drawn", 420f, 676f, 188f, 20f, 14f, Kit.Regular, Kit.Faint, TextAlignmentOptions.TopRight);

            Kit.Heading(s, "Alignment", 650f, 128f, 420f); var names = new[] { TextAlignmentOptions.TopLeft, TextAlignmentOptions.Top, TextAlignmentOptions.TopRight, TextAlignmentOptions.Left, TextAlignmentOptions.Center, TextAlignmentOptions.Right, TextAlignmentOptions.BottomLeft, TextAlignmentOptions.Bottom, TextAlignmentOptions.BottomRight };
            for (int i = 0; i < 9; i++) { float x = 650f + i % 3 * 142f, yy = 164f + i / 3 * 74f; Kit.Frame(s, x, yy, 136f, 68f); var t = Kit.Text(s, "Gust\nfront", x + 8f, yy + 8f, 120f, 52f, 22f, Kit.Regular, Kit.Bone, names[i]); t.lineSpacing = -8f; }
            const string story = "The rear flank downdraft wraps around the circulation and the inflow is cut off; the old tornado leans, narrows to a rope and is gone while a new one forms to the east.";
            Kit.Heading(s, "Setting", 650f, 400f, 420f); Kit.Text(s, story, 650f, 434f, 200f, 200f, 20f, Kit.Regular, Kit.Dim); Kit.Text(s, story, 870f, 434f, 200f, 200f, 20f, Kit.Regular, Kit.Dim, TextAlignmentOptions.TopJustified); var loose = Kit.Text(s, "Letterspaced\nand open", 650f, 632f, 200f, 70f, 20f, Kit.Medium, Kit.Dim, TextAlignmentOptions.TopLeft, 12f); loose.lineSpacing = 30f; var tight = Kit.Text(s, "Tight and\nclose set", 870f, 632f, 200f, 70f, 20f, Kit.Medium, Kit.Dim, TextAlignmentOptions.TopLeft, -3f); tight.lineSpacing = -20f;

            Kit.Heading(s, "When it does not fit", 1112f, 128f, 440f); float[] h = { 70f, 70f, 70f }; var modes = new[] { TextOverflowModes.Ellipsis, TextOverflowModes.Truncate, TextOverflowModes.Overflow }; for (int i = 0; i < 3; i++) { float x = 1112f + i * 150f; Kit.Frame(s, x, 164f, 140f, 78f); var t = Kit.Text(s, i == 2 ? "Overflow runs on below the frame of its box" : modes[i] + " drops what the box cannot hold any more", x + 8f, 172f, 124f, 62f, 20f, Kit.Regular, Kit.Bone); t.overflowMode = modes[i]; }
            Kit.Frame(s, 1112f, 296f, 290f, 54f); var fit = Kit.Text(s, "Auto size finds the largest that fits", 1122f, 302f, 270f, 42f, 20f, Kit.Medium, Kit.Bone, TextAlignmentOptions.Left); fit.enableAutoSizing = true; fit.fontSizeMin = 10f; fit.fontSizeMax = 60f; Kit.Frame(s, 1412f, 296f, 140f, 54f); var fit2 = Kit.Text(s, "Largest", 1422f, 302f, 120f, 42f, 20f, Kit.Medium, Kit.Bone, TextAlignmentOptions.Center); fit2.enableAutoSizing = true; fit2.fontSizeMin = 10f; fit2.fontSizeMax = 60f;
            Kit.Heading(s, "Markup", 1112f, 378f, 440f);
            Kit.Text(s, "<b>Heavier</b>, <i>slanted</i>, <u>ruled under</u>, <s>struck out</s>, <mark=#EBA53C50>marked</mark>, <color=#EBA53C>watch</color> and <color=#F0573E>danger</color>\nCAPE 3400 J kg<sup>-1</sup>, area 25 m<sup>2</sup>, T<sub>d</sub> 22 °C\n<smallcaps>Small Capitals</smallcaps> and <uppercase>upper case</uppercase>\n<size=140%>Large</size> <size=70%>small</size> <voffset=0.3em>raised</voffset> <cspace=0.2em>spaced</cspace>\nLeft<pos=50%>half way<align=right>\n<align=center>centred by a tag</align>\n<indent=8%>A hanging paragraph keeps its indent when it wraps, as notes in a field book do.</indent>", 1112f, 412f, 440f, 240f, 22f, Kit.Regular, Kit.Bone);
            Kit.Text(s, "← ↑ → ↓  ▲ ▼ ■ □  × ÷ − ±  ° ′ ″  « » “ ” ‘ ’ …\nÉté à Köln, façade, Ångström, naïve, Łódź?", 1112f, 652f, 440f, 60f, 20f, Kit.Mono, Kit.Dim).characterSpacing = -4f;
        }
    }

    /// <summary>White letters over a bright evening sky, with and without help.</summary>
    public static class SkyPage
    {
        /// <summary>A stand-in for the brightest thing the camera can see: pale straw at the horizon under a dark base, with cloud texture.</summary>
        static Texture2D Sky()
        {
            const int w = 512, h = 256; var p = new Color32[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float v = y / (float)h, u = x / (float)w, n = 0f, a = 0.5f, f = 5f; for (int o = 0; o < 5; o++) { n += a * Mathf.PerlinNoise(u * f * 2f + o * 7.3f, v * f + o * 3.1f); a *= 0.5f; f *= 2.1f; }
                float low = Mathf.Exp(-v * 3.2f), cloud = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.75f, n + v * 0.45f)); var bright = new Color(1f, 0.93f, 0.78f) * (0.55f + 0.55f * low); var dark = new Color(0.27f, 0.31f, 0.36f) * (0.7f + 0.6f * n); var c = Color.Lerp(bright, dark, cloud * Mathf.Clamp01(v * 1.6f)); c.a = 1f; p[y * w + x] = c;
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, false) { name = "Evening sky", wrapMode = TextureWrapMode.Clamp }; t.SetPixels32(p); t.Apply(); return t;
        }
        public static void Build(Transform root)
        {
            var s = Kit.Sheet(root, "Sky").transform; var sky = Kit.Add<RawImage>(s, "Sky", 0f, 0f, 1600f, 740f); sky.texture = Sky(); sky.raycastTarget = false; Kit.Pin(sky.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f));
            string[] title = { "Nothing", "Underlay", "Outline", "Outline and underlay" }; for (int k = 0; k < 4; k++)
            {
                float x = 40f + k * 392f; void Dress(TextMeshProUGUI t)
                {
                    var m = t.fontMaterial; if ((k & 1) != 0) { m.EnableKeyword("UNDERLAY_ON"); m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0.005f, 0.006f, 0.008f, k == 3 ? 0.6f : 0.85f)); m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.25f); m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.35f); m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.45f); m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.35f); }
                    if (k >= 2) { t.outlineColor = new Color(0.005f, 0.006f, 0.008f, 1f); t.outlineWidth = 0.3f; m.SetFloat(ShaderUtilities.ID_FaceDilate, 0.15f); }
                }
                Dress(Kit.Text(s, title[k], x, 32f, 380f, 40f, 24f, Kit.Medium, Kit.Bone)); Dress(Kit.Text(s, "47", x, 60f, 200f, 120f, 96f, Kit.MonoMedium, Kit.Bone)); Dress(Kit.Text(s, "mph", x + 124f, 126f, 100f, 40f, 28f, Kit.Regular, Kit.Bone)); Dress(Kit.Text(s, "Tornado warning until 7:15", x, 190f, 380f, 50f, 36f, Kit.SemiBold, Kit.Amber)); Dress(Kit.Text(s, "Take the farm road south, then east. Do not stop under the overpass.", x, 240f, 350f, 90f, 24f, Kit.Regular, Kit.Bone));
                Dress(Kit.Text(s, "Large hail and damaging wind", x, 330f, 380f, 40f, 20f, Kit.Medium, Kit.Bone)); Dress(Kit.Text(s, "18:40:40  245°  −12.5 °C", x, 362f, 380f, 40f, 18f, Kit.Mono, Kit.Bone)); Dress(Kit.Text(s, "Smallest that is ever used in play", x, 392f, 380f, 40f, 15f, Kit.Regular, Kit.Bone)); Dress(Kit.Text(s, "PRAIRIE", x, 440f, 380f, 110f, 88f, Kit.SemiBold, Kit.Bone, TextAlignmentOptions.TopLeft, 8f)); Dress(Kit.Text(s, "→ 0.4 mi  N 12° E", x, 560f, 380f, 60f, 34f, Kit.Medium, Kit.Bone)); Dress(Kit.Text(s, "Shelter now", x, 612f, 380f, 60f, 44f, Kit.SemiBold, Kit.Red));
            }
        }
    }
}
