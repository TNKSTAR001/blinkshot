using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>Numbers the interface has to produce. Expected values come from the documented rules of the engine, worked out by hand, not from this implementation.</summary>
    internal static partial class Checks
    {
        static int passed; static readonly List<string> failed = new List<string>(); static Bench bench;

        public static int Everything(string widths)
        {
            using (bench = new Bench())
            {
                Console.WriteLine("GPU: " + bench.Target.Device); Part("Rectangles", Rectangles); Part("Reparenting", Reparenting); Part("Scaler", Scaler); Part("Events", Events); Part("Hands", Hands); Part("Widgets", Widgets); Part("Scrolling", Scrolling); Part("Text widths", () => TextWidths(widths)); Part("Text", Text); Part("Rich text", RichText); Part("Pixels", Pixels); Part("Cost", Cost);
            }
            Console.WriteLine(); Console.WriteLine(passed + " passed, " + failed.Count + " failed"); foreach (var f in failed) Console.WriteLine("  FAILED " + f); return failed.Count == 0 ? 0 : 1;
        }
        static void Part(string name, Action run)
        {
            Console.WriteLine(name); bench.Size(1600, 740); bench.Fresh(); int errors = PlayerLoop.ScriptErrors; try { run(); } catch (Exception e) { failed.Add(name + ": " + e); Console.WriteLine("  EXCEPTION " + e); } if (PlayerLoop.ScriptErrors != errors) That("no exceptions in scripts during " + name, false, (PlayerLoop.ScriptErrors - errors).ToString());
        }
        static void That(string name, bool ok, string detail = "") { if (ok) passed++; else failed.Add(name + (detail != "" ? " (" + detail + ")" : "")); Console.WriteLine((ok ? "  ok   " : "  FAIL ") + name + (detail != "" ? "  [" + detail + "]" : "")); }
        static void Near(string name, float got, float want, float by = 1e-3f) => That(name, Mathf.Abs(got - want) <= by, got.ToString("0.####") + (Mathf.Abs(got - want) <= by ? "" : " instead of " + want.ToString("0.####")));
        static void Near(string name, Vector2 got, Vector2 want, float by = 1e-3f) => That(name, (got - want).magnitude <= by, "" + got.x.ToString("0.###") + ", " + got.y.ToString("0.###") + ((got - want).magnitude <= by ? "" : " instead of " + want.x.ToString("0.###") + ", " + want.y.ToString("0.###")));
        static void Same<T>(string name, T got, T want) => That(name, EqualityComparer<T>.Default.Equals(got, want), got + (EqualityComparer<T>.Default.Equals(got, want) ? "" : " instead of " + want));

        static RectTransform Node(Transform parent, string name = "Node") { var g = new GameObject(name, typeof(RectTransform)); g.transform.SetParent(parent, false); return (RectTransform)g.transform; }
        /// <summary>A rectangle in pixels from the lower left of the screen.</summary>
        static T Place<T>(Transform parent, string name, float x, float y, float w, float h) where T : Component
        {
            var r = Node(parent, name); r.anchorMin = r.anchorMax = r.pivot = Vector2.zero; r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); return typeof(T) == typeof(RectTransform) ? (T)(Component)r : r.gameObject.AddComponent<T>();
        }
        static TextMeshProUGUI Label(Transform parent, string text, float w = 400f, float h = 200f, float size = 40f, string face = "BarlowCondensed-Regular") { var t = Place<TextMeshProUGUI>(parent, "Text", 100f, 100f, w, h); t.font = Resources.Load<TMP_FontAsset>("Fonts/" + face); t.fontSize = size; t.text = text; return t; }

        // ---------------------------------------------------------------- layout

        static void Rectangles()
        {
            var c = bench.Canvas(); var root = (RectTransform)c.transform; bench.Step(); Near("overlay canvas covers the screen", root.rect.size, new Vector2(1600f, 740f)); Near("its origin is the centre of the screen", root.position, new Vector2(800f, 370f));
            var a = Node(root); a.anchorMin = Vector2.zero; a.anchorMax = Vector2.one; a.offsetMin = new Vector2(10f, 20f); a.offsetMax = new Vector2(-30f, -40f); Near("stretched: size", a.rect.size, new Vector2(1560f, 680f)); Near("stretched: sizeDelta", a.sizeDelta, new Vector2(-40f, -60f)); Near("stretched: anchoredPosition", a.anchoredPosition, new Vector2(-10f, -10f));
            var k = Node(a); k.anchorMin = k.anchorMax = new Vector2(1f, 0f); k.pivot = new Vector2(1f, 0f); k.sizeDelta = new Vector2(200f, 50f); k.anchoredPosition = new Vector2(-5f, 7f); var w = new Vector3[4]; k.GetWorldCorners(w); Near("corner anchored: lower left in pixels", w[0], new Vector2(1600f - 30f - 5f - 200f, 27f)); Near("corner anchored: upper right in pixels", w[2], new Vector2(1565f, 77f));
            k.pivot = new Vector2(0f, 1f); Near("pivot keeps anchoredPosition", k.anchoredPosition, new Vector2(-5f, 7f)); k.GetWorldCorners(w); Near("and moves the rectangle", w[1], new Vector2(1565f, 27f));
            a.offsetMax = new Vector2(-130f, -40f); k.GetWorldCorners(w); Near("child follows a resized parent", w[1], new Vector2(1465f, 27f));
            k.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Right, 12f, 90f); k.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, 8f, 30f); k.GetWorldCorners(w); Near("inset from right and top: upper right", w[2], new Vector2(1470f - 12f, 700f - 8f)); Near("inset from right and top: size", k.rect.size, new Vector2(90f, 30f));
            a.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1000f); Near("size with current anchors", a.rect.width, 1000f); Near("size with current anchors: delta", a.sizeDelta.x, -600f);
            var s = Node(root); s.localScale = new Vector3(2f, 0.5f, 1f); s.sizeDelta = new Vector2(100f, 100f); s.anchoredPosition = new Vector2(50f, 0f); var t = Node(s); t.anchorMin = t.anchorMax = Vector2.zero; t.pivot = Vector2.zero; t.sizeDelta = new Vector2(10f, 10f); t.localRotation = Quaternion.Euler(0f, 0f, 90f); t.GetWorldCorners(w); Near("nested scale: anchor corner", w[0], new Vector2(750f, 345f)); Near("nested scale and quarter turn: own x axis", w[3], new Vector2(750f, 350f)); Near("nested scale and quarter turn: own y axis", w[1], new Vector2(730f, 345f));
            t.localPosition = new Vector3(5f, 6f, 0f); Near("written localPosition shows up in anchoredPosition", t.anchoredPosition, new Vector2(55f, 56f)); That("point test", RectTransformUtility.RectangleContainsScreenPoint(t, new Vector2(845f, 375f), null) && !RectTransformUtility.RectangleContainsScreenPoint(t, new Vector2(865f, 375f), null) && !RectTransformUtility.RectangleContainsScreenPoint(t, new Vector2(845f, 380f), null)); RectTransformUtility.ScreenPointToLocalPointInRectangle(s, new Vector2(860f, 380f), null, out Vector2 local); Near("screen point to local", local, new Vector2(5f, 20f));
            k.anchorMin = new Vector2(0.25f, 0f); k.anchorMax = new Vector2(0.75f, 1f); k.sizeDelta = Vector2.zero; k.anchoredPosition = Vector2.zero; Near("fractional anchors", k.rect.size, new Vector2(500f, 680f));
            Object.DestroyImmediate(k.gameObject); Near("inverted parent gives negative size, as documented", Neg(root), -100f);
        }
        static float Neg(RectTransform root) { var p = Node(root); p.sizeDelta = new Vector2(50f, 50f); var q = Node(p); q.anchorMin = Vector2.zero; q.anchorMax = Vector2.one; q.sizeDelta = new Vector2(-150f, 0f); return q.rect.width; }

        static void Reparenting()
        {
            var root = (RectTransform)bench.Canvas().transform; bench.Step(); var a = Place<RectTransform>(root, "A", 100f, 100f, 400f, 300f); var b = Place<RectTransform>(root, "B", 700f, 50f, 200f, 100f); b.localScale = Vector3.one * 2f; var c = Node(a, "C"); c.anchorMin = c.anchorMax = new Vector2(1f, 1f); c.anchoredPosition = new Vector2(-20f, -30f); c.sizeDelta = new Vector2(10f, 10f);
            Near("before: world position", c.position, new Vector2(480f, 370f)); c.SetParent(b, true); Near("kept in the world: position", c.position, new Vector2(480f, 370f)); Near("kept in the world: scale halves", c.localScale, new Vector2(0.5f, 0.5f)); Near("kept in the world: size untouched", c.rect.size, new Vector2(10f, 10f)); Near("kept in the world: anchored to the new corner", c.anchoredPosition, new Vector2(-110f - 200f, 160f - 100f));
            c.SetParent(a, false); Near("kept relative: anchoredPosition", c.anchoredPosition, new Vector2(-310f, 60f)); Near("kept relative: position", c.position, new Vector2(500f - 310f, 400f + 60f)); c.localPosition = new Vector3(1f, 2f, 0f); Near("written right after reparenting", c.localPosition, new Vector2(1f, 2f)); Near("and read back anchored", c.anchoredPosition, new Vector2(-399f, -298f));
            var d = new GameObject("D"); d.transform.SetParent(root, false); d.transform.localPosition = new Vector3(5f, 6f); var r = d.AddComponent<RectTransform>(); Near("Transform becomes RectTransform in place", r.localPosition, new Vector2(5f, 6f)); Near("with the default size", r.rect.size, new Vector2(100f, 100f)); That("same object, new transform", ReferenceEquals(d.transform, r));
            var copy = UnityEngine.Object.Instantiate(a.gameObject, root); var cr = (RectTransform)copy.transform; Near("copy: position", cr.anchoredPosition, new Vector2(100f, 100f)); Near("copy: child", ((RectTransform)cr.GetChild(0)).anchoredPosition, new Vector2(-399f, -298f)); Near("copy: size", cr.rect.size, new Vector2(400f, 300f));
        }

        static void Scaler()
        {
            var c = bench.Canvas(); var s = c.GetComponent<CanvasScaler>(); var root = (RectTransform)c.transform; s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1600f, 740f); s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            foreach (var (match, want) in new[] { (0f, 1.4625f), (1f, 1080f / 740f), (0.5f, Mathf.Sqrt(1.4625f * 1080f / 740f)) }) { s.matchWidthOrHeight = match; bench.Size(2340, 1080); bench.Step(); Near("2340 x 1080, match " + match, c.scaleFactor, want); Near("canvas times scale is the screen", root.rect.size * c.scaleFactor, new Vector2(2340f, 1080f), 0.01f); }
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; bench.Step(); Near("expand takes the smaller factor", c.scaleFactor, 1080f / 740f); s.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink; bench.Step(); Near("shrink takes the larger", c.scaleFactor, 1.4625f);
            s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; s.scaleFactor = 2f; bench.Step(); Near("constant pixel size", c.scaleFactor, 2f); s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPhysicalSize; s.physicalUnit = CanvasScaler.Unit.Points; bench.Step(); Near("points at 416 dpi", c.scaleFactor, 416f / 72f); var k = Node(root); k.anchorMin = k.anchorMax = Vector2.one; k.pivot = Vector2.one; k.sizeDelta = new Vector2(10f, 10f); var w = new Vector3[4]; k.GetWorldCorners(w); Near("corner stays in the corner", w[2], new Vector2(2340f, 1080f), 0.01f);
        }
        static class Object { public static void DestroyImmediate(UnityEngine.Object o) => UnityEngine.Object.DestroyImmediate(o); }
    }
}
