using System;
using PrairieStatic.Runner;
using PrairieStatic.Runner.Ui;
using UnityEngine.EventSystems;

namespace UnityEngine
{
    /// <summary>
    /// A rectangle placed relative to its parent's rectangle. Anchors are fractions of the parent; sizeDelta is added to the anchored size; anchoredPosition is the
    /// pivot's offset from the anchor point. The rectangle and local position are kept up to date on every write and pushed to children, so reads are always current.
    /// </summary>
    public sealed class RectTransform : Transform
    {
        public enum Edge { Left = 0, Right = 1, Top = 2, Bottom = 3 }
        public enum Axis { Horizontal = 0, Vertical = 1 }
        public delegate void ReapplyDrivenProperties(RectTransform driven);
        /// <summary>Editor-only in practice; never raised here.</summary>
#pragma warning disable 67
        public static event ReapplyDrivenProperties reapplyDrivenProperties;
#pragma warning restore 67

        Vector2 aMin = new Vector2(0.5f, 0.5f), aMax = new Vector2(0.5f, 0.5f), piv = new Vector2(0.5f, 0.5f), delta = new Vector2(100f, 100f), pos;
        Rect box;

        // Filled in by the components on this object, so walking a canvas needs no component lookups.
        internal UI.Graphic graphic; internal Canvas canvas; internal CanvasGroup group; internal UI.RectMask2D mask;

        public Vector2 anchorMin { get => aMin; set { if (aMin == value) return; aMin = value; Refit(); } }
        public Vector2 anchorMax { get => aMax; set { if (aMax == value) return; aMax = value; Refit(); } }
        public Vector2 pivot { get => piv; set { if (piv == value) return; piv = value; Refit(); } }
        public Vector2 sizeDelta { get => delta; set { if (delta == value) return; delta = value; Refit(); } }
        public Vector2 anchoredPosition { get => pos; set { if (pos == value) return; ThrowIfDestroyed(); pos = value; Place(); } }
        public Vector3 anchoredPosition3D
        {
            get => new Vector3(pos.x, pos.y, localPosition.z);
            set { pos = value; Vector3 p = localPosition; p.z = value.z; SetLocalPositionSilently(p); Place(); }
        }
        /// <summary>Lower left corner relative to the lower left anchor.</summary>
        public Vector2 offsetMin
        {
            get => pos - Vector2.Scale(delta, piv);
            set { Vector2 d = value - offsetMin; delta -= d; pos += Vector2.Scale(d, Vector2.one - piv); Refit(); }
        }
        /// <summary>Upper right corner relative to the upper right anchor.</summary>
        public Vector2 offsetMax
        {
            get => pos + Vector2.Scale(delta, Vector2.one - piv);
            set { Vector2 d = value - offsetMax; delta += d; pos += Vector2.Scale(d, piv); Refit(); }
        }
        /// <summary>The rectangle in local space: the pivot is at the origin.</summary>
        public Rect rect => box;
        public Object drivenByObject => canvas != null && canvas.DrivesTransform ? canvas : null;

        Rect ParentRect => parentTr is RectTransform p ? p.box : default;
        Vector2 AnchorPoint(in Rect parent) => new Vector2(parent.x + parent.width * Mathf.LerpUnclamped(aMin.x, aMax.x, piv.x), parent.y + parent.height * Mathf.LerpUnclamped(aMin.y, aMax.y, piv.y));

        void Place() { Rect pr = ParentRect; Vector2 a = AnchorPoint(pr); Vector3 p = localPosition; p.x = a.x + pos.x; p.y = a.y + pos.y; SetLocalPositionSilently(p); }

        /// <summary>Recomputes size and place. Children follow when the rectangle itself changed.</summary>
        void Refit()
        {
            ThrowIfDestroyed(); Rect pr = ParentRect; Vector2 size = new Vector2(pr.width * (aMax.x - aMin.x) + delta.x, pr.height * (aMax.y - aMin.y) + delta.y); var fresh = new Rect(-piv.x * size.x, -piv.y * size.y, size.x, size.y);
            Place(); if (fresh.Equals(box)) return; box = fresh;
            for (int i = 0; i < kids.Count; i++) if (kids[i] is RectTransform k) k.Refit();
            if (go.activeInTree) Broadcast.Dimensions(go);
        }

        // SetParent(parent, true) works out a local position that keeps the world place, then reports the new parent, then the written position. The value is remembered
        // across the refit in between, which would otherwise replace it with the anchored one.
        Vector3 kept; bool hasKept;
        internal override void OnParentChanged() { kept = localPosition; Refit(); hasKept = true; }
        /// <summary>The reparenting is over; from now on a written position means what it says.</summary>
        internal void ParentSettled() => hasKept = false;
        internal override void OnLocalPositionWritten()
        {
            if (hasKept) { hasKept = false; SetLocalPositionSilently(kept); }
            Vector2 a = AnchorPoint(ParentRect); Vector3 p = localPosition; pos = new Vector2(p.x - a.x, p.y - a.y);
        }
        internal override void SyncLocal() => hasKept = false;
        internal override void OnAttached()
        {
            // Taking over from a plain Transform: stay where it was.
            Vector3 p = localPosition; Refit(); SetLocalPositionSilently(p); OnLocalPositionWritten(); for (int i = 0; i < kids.Count; i++) if (kids[i] is RectTransform k) k.Refit();
        }
        internal override void CopyTo(Component target, Cloner.Map map)
        {
            base.CopyTo(target, map); var t = (RectTransform)target; t.aMin = aMin; t.aMax = aMax; t.piv = piv; t.delta = delta; t.pos = pos; t.Refit();
        }

        /// <summary>Canvas drives its root: place, scale and size follow the screen.</summary>
        internal void Drive(Vector3 position, Vector2 size, float scale)
        {
            if (aMin != Vector2.zero || aMax != Vector2.zero || piv != new Vector2(0.5f, 0.5f)) { aMin = aMax = Vector2.zero; piv = new Vector2(0.5f, 0.5f); }
            if (localScale != new Vector3(scale, scale, scale)) localScale = new Vector3(scale, scale, scale);
            delta = size; pos = position; Vector3 p = position; Refit(); SetLocalPositionSilently(p);
        }

        public void ForceUpdateRectTransforms() { }
        public void GetLocalCorners(Vector3[] fourCornersArray)
        {
            if (fourCornersArray == null || fourCornersArray.Length < 4) { Debug.LogError("Calling GetLocalCorners with an array that is null or has less than 4 elements."); return; }
            fourCornersArray[0] = new Vector3(box.xMin, box.yMin); fourCornersArray[1] = new Vector3(box.xMin, box.yMax); fourCornersArray[2] = new Vector3(box.xMax, box.yMax); fourCornersArray[3] = new Vector3(box.xMax, box.yMin);
        }
        /// <summary>Clockwise from the lower left.</summary>
        public void GetWorldCorners(Vector3[] fourCornersArray)
        {
            if (fourCornersArray == null || fourCornersArray.Length < 4) { Debug.LogError("Calling GetWorldCorners with an array that is null or has less than 4 elements."); return; }
            GetLocalCorners(fourCornersArray); Matrix4x4 m = localToWorldMatrix; for (int i = 0; i < 4; i++) fourCornersArray[i] = m.MultiplyPoint3x4(fourCornersArray[i]);
        }

        public void SetInsetAndSizeFromParentEdge(Edge edge, float inset, float size)
        {
            int axis = edge == Edge.Top || edge == Edge.Bottom ? 1 : 0; bool far = edge == Edge.Top || edge == Edge.Right; float at = far ? 1f : 0f;
            Vector2 lo = aMin, hi = aMax, d = delta, p = pos; lo[axis] = at; hi[axis] = at; d[axis] = size; p[axis] = far ? -inset - size * (1f - piv[axis]) : inset + size * piv[axis];
            aMin = lo; aMax = hi; delta = d; pos = p; Refit();
        }
        public void SetSizeWithCurrentAnchors(Axis axis, float size)
        {
            int i = (int)axis; Vector2 d = delta; d[i] = size - ParentRect.size[i] * (aMax[i] - aMin[i]); sizeDelta = d;
        }
    }

    /// <summary>Delivers the hierarchy messages that UIBehaviour exposes as virtual methods.</summary>
    internal static class Broadcast
    {
        public static void Dimensions(GameObject g)
        {
            var c = g.components; for (int i = 1; i < c.Count; i++) if (c[i] is UIBehaviour u && u.awoken) u.SendDimensionsChange();
        }
        public static void ParentChanging(Transform t)
        {
            var c = t.go.components; for (int i = 1; i < c.Count; i++) if (c[i] is UIBehaviour u && u.awoken) u.SendParentChanging(); for (int i = 0; i < t.kids.Count; i++) ParentChanging(t.kids[i]);
        }
        public static void ParentChanged(Transform t)
        {
            var c = t.go.components; for (int i = 1; i < c.Count; i++) if (c[i] is UIBehaviour u && u.awoken) u.SendParentChanged(); for (int i = 0; i < t.kids.Count; i++) ParentChanged(t.kids[i]);
        }
        /// <summary>A canvas or canvas group above these objects changed in a way they may care about.</summary>
        public static void GroupChanged(Transform t)
        {
            var c = t.go.components; for (int i = 1; i < c.Count; i++) if (c[i] is UIBehaviour u && u.awoken) u.SendGroupChanged(); for (int i = 0; i < t.kids.Count; i++) if (t.kids[i].go.activeInTree) GroupChanged(t.kids[i]);
        }
        public static void CanvasChanged(Transform t)
        {
            var c = t.go.components; for (int i = 1; i < c.Count; i++) if (c[i] is UIBehaviour u && u.awoken) u.SendCanvasChanged(); for (int i = 0; i < t.kids.Count; i++) CanvasChanged(t.kids[i]);
        }
    }
}
