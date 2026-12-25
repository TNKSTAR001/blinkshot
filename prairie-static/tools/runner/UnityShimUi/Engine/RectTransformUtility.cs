using PrairieStatic.Runner.Ui;

namespace UnityEngine
{
    public sealed class RectTransformUtility
    {
        RectTransformUtility() { }
        static readonly Vector3[] Corners = new Vector3[4];

        public static bool RectangleContainsScreenPoint(RectTransform rect, Vector2 screenPoint) => RectangleContainsScreenPoint(rect, screenPoint, null, Vector4.zero);
        public static bool RectangleContainsScreenPoint(RectTransform rect, Vector2 screenPoint, Camera cam) => RectangleContainsScreenPoint(rect, screenPoint, cam, Vector4.zero);
        public static bool RectangleContainsScreenPoint(RectTransform rect, Vector2 screenPoint, Camera cam, Vector4 offset)
        {
            if (!ScreenPointToLocalPointInRectangle(rect, screenPoint, cam, out Vector2 p)) return false; Rect r = rect.rect;
            return p.x >= r.xMin + offset.x && p.x < r.xMax - offset.z && p.y >= r.yMin + offset.y && p.y < r.yMax - offset.w;
        }
        public static bool ScreenPointToWorldPointInRectangle(RectTransform rect, Vector2 screenPoint, Camera cam, out Vector3 worldPoint)
        {
            worldPoint = Vector2.zero; Ray ray = ScreenPointToRay(cam, screenPoint); var plane = new Plane(rect.rotation * Vector3.back, rect.position); float t = 0f;
            float facing = Vector3.Dot(Vector3.Normalize(rect.position - ray.origin), plane.normal); if (facing != 0f && !plane.Raycast(ray, out t)) return false;
            worldPoint = ray.GetPoint(t); return true;
        }
        public static bool ScreenPointToLocalPointInRectangle(RectTransform rect, Vector2 screenPoint, Camera cam, out Vector2 localPoint)
        {
            localPoint = Vector2.zero; if (!ScreenPointToWorldPointInRectangle(rect, screenPoint, cam, out Vector3 w)) return false; localPoint = rect.InverseTransformPoint(w); return true;
        }
        public static Ray ScreenPointToRay(Camera cam, Vector2 screenPos) => cam != null ? CameraSpace.Ray(cam, screenPos) : new Ray(new Vector3(screenPos.x, screenPos.y, -100f), Vector3.forward);
        public static Vector2 WorldToScreenPoint(Camera cam, Vector3 worldPoint) => cam == null ? new Vector2(worldPoint.x, worldPoint.y) : CameraSpace.ToScreen(cam, worldPoint);

        /// <summary>Moves a local point to the nearest pixel boundary of its canvas.</summary>
        public static Vector2 PixelAdjustPoint(Vector2 point, Transform elementTransform, Canvas canvas)
        {
            if (elementTransform == null || canvas == null || canvas.renderMode == RenderMode.WorldSpace) return point;
            Vector3 w = elementTransform.TransformPoint(point); w.x = Mathf.Round(w.x); w.y = Mathf.Round(w.y); return elementTransform.InverseTransformPoint(w);
        }
        public static Rect PixelAdjustRect(RectTransform rectTransform, Canvas canvas)
        {
            Rect r = rectTransform.rect; Vector2 a = PixelAdjustPoint(r.min, rectTransform, canvas), b = PixelAdjustPoint(r.max, rectTransform, canvas); return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }
        /// <summary>Bounds of a branch in the space of its root.</summary>
        public static Bounds CalculateRelativeRectTransformBounds(Transform trans) => CalculateRelativeRectTransformBounds(trans, trans);
        public static Bounds CalculateRelativeRectTransformBounds(Transform root, Transform child)
        {
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo; bool any = false; Matrix4x4 m = root.worldToLocalMatrix; Grow(child);
            void Grow(Transform t)
            {
                if (t is RectTransform r) { any = true; r.GetWorldCorners(Corners); for (int i = 0; i < 4; i++) { Vector3 p = m.MultiplyPoint3x4(Corners[i]); lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); } }
                for (int i = 0; i < t.childCount; i++) Grow(t.GetChild(i));
            }
            return any ? new Bounds((lo + hi) * 0.5f, hi - lo) : new Bounds(Vector3.zero, Vector3.zero);
        }
        public static void FlipLayoutOnAxis(RectTransform rect, int axis, bool keepPositioning, bool recursive)
        {
            if (rect == null) return; if (recursive) for (int i = 0; i < rect.childCount; i++) if (rect.GetChild(i) is RectTransform k) FlipLayoutOnAxis(k, axis, false, true);
            Vector2 p = rect.pivot; p[axis] = 1f - p[axis]; rect.pivot = p; if (keepPositioning) return;
            Vector2 a = rect.anchoredPosition; a[axis] = -a[axis]; rect.anchoredPosition = a; Vector2 lo = rect.anchorMin, hi = rect.anchorMax; float t = lo[axis]; lo[axis] = 1f - hi[axis]; hi[axis] = 1f - t; rect.anchorMin = lo; rect.anchorMax = hi;
        }
    }
}
