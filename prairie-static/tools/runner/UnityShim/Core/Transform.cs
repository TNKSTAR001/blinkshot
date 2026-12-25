using System;
using System.Collections;
using System.Collections.Generic;
using PrairieStatic.Runner;

namespace UnityEngine
{
    public enum Space { World = 0, Self = 1 }

    /// <summary>
    /// Local position, rotation and scale, with world values computed on demand. Writing marks the subtree dirty and stops at nodes that already
    /// are, so moving a parent many times between reads costs one walk.
    /// </summary>
    public class Transform : Component, IEnumerable
    {
        internal Transform parentTr;
        internal readonly List<Transform> kids = new List<Transform>();
        Vector3 lp; Quaternion lr = Quaternion.identity; Vector3 ls = Vector3.one;
        Matrix4x4 l2w, w2l; Quaternion wr;
        const byte DirtyMatrix = 1, DirtyInverse = 2, DirtyRotation = 4, DirtyAll = 7;
        byte dirty = DirtyAll;
        bool changed = true;
        /// <summary>Counts writes, so caches such as renderer bounds know when to refresh.</summary>
        internal int version;

        protected internal Transform() { }

        void Touch()
        {
            changed = true; version++; if (dirty == DirtyAll) return;
            dirty = DirtyAll; for (int i = 0; i < kids.Count; i++) kids[i].TouchFromParent();
        }
        void TouchFromParent()
        {
            changed = true; version++; if (dirty == DirtyAll) return;
            dirty = DirtyAll; for (int i = 0; i < kids.Count; i++) kids[i].TouchFromParent();
        }

        /// <summary>Refreshes local values that depend on layout. RectTransform overrides this to apply anchors before anyone reads them.</summary>
        internal virtual void SyncLocal() { }
        /// <summary>Called after user code wrote the local position, so RectTransform can update its anchored position.</summary>
        internal virtual void OnLocalPositionWritten() { }
        /// <summary>Called after the parent changed.</summary>
        internal virtual void OnParentChanged() { }
        /// <summary>Called after the set or order of children changed.</summary>
        internal virtual void OnChildrenChanged() { }
        /// <summary>Writes the local position without the callback.</summary>
        internal void SetLocalPositionSilently(Vector3 value) { if (lp.Equals(value)) return; lp = value; Touch(); }

        public Vector3 localPosition { get { SyncLocal(); return lp; } set { ThrowIfDestroyed(); lp = value; Touch(); OnLocalPositionWritten(); } }
        public Quaternion localRotation { get => lr; set { ThrowIfDestroyed(); lr = Quaternion.Normalize(value); Touch(); } }
        public Vector3 localScale { get => ls; set { ThrowIfDestroyed(); ls = value; Touch(); } }
        public Vector3 localEulerAngles { get => lr.eulerAngles; set => localRotation = Quaternion.Euler(value); }
        public Vector3 eulerAngles { get => rotation.eulerAngles; set => rotation = Quaternion.Euler(value); }
        public bool hasChanged { get => changed; set => changed = value; }

        internal ref readonly Matrix4x4 LocalToWorld
        {
            get
            {
                SyncLocal();
                if ((dirty & DirtyMatrix) != 0)
                {
                    if (ReferenceEquals(parentTr, null)) Matrix4x4.ComposeTRS(lp, lr, ls, out l2w);
                    else { ref readonly Matrix4x4 p = ref parentTr.LocalToWorld; Matrix4x4.ComposeTRS(lp, lr, ls, out var local); Matrix4x4.MultiplyAffine(p, local, out l2w); }
                    dirty &= unchecked((byte)~DirtyMatrix);
                }
                return ref l2w;
            }
        }
        public Matrix4x4 localToWorldMatrix => LocalToWorld;
        public Matrix4x4 worldToLocalMatrix
        {
            get
            {
                ref readonly Matrix4x4 m = ref LocalToWorld;
                if ((dirty & DirtyInverse) != 0) { Matrix4x4.InverseAffine(m, out w2l); dirty &= unchecked((byte)~DirtyInverse); }
                return w2l;
            }
        }

        public Vector3 position
        {
            get { ref readonly Matrix4x4 m = ref LocalToWorld; return new Vector3(m.m03, m.m13, m.m23); }
            set => localPosition = ReferenceEquals(parentTr, null) ? value : parentTr.InverseTransformPoint(value);
        }
        /// <summary>World rotation. A mirrored (negative) scale above this node flips the turn direction, not the axes' lengths.</summary>
        public Quaternion rotation
        {
            get
            {
                SyncLocal();
                if ((dirty & DirtyRotation) != 0)
                {
                    wr = lr; for (var p = parentTr; !ReferenceEquals(p, null); p = p.parentTr)
                    {
                        if (p.ls.x < 0f || p.ls.y < 0f || p.ls.z < 0f) wr = Quaternion.Mirror(wr, p.ls);
                        else if ((p.dirty & DirtyRotation) == 0) { wr = p.wr * wr; break; }
                        wr = p.lr * wr;
                    }
                    wr = Quaternion.Normalize(wr); dirty &= unchecked((byte)~DirtyRotation);
                }
                return wr;
            }
            set
            {
                Quaternion q = value;
                if (!ReferenceEquals(parentTr, null)) q = ToParentRotation(q);
                localRotation = q;
            }
        }
        Quaternion ToParentRotation(Quaternion world)
        {
            // Undo each ancestor from the root down: inverse rotation, then the same mirror (a mirror is its own inverse).
            var p = parentTr; if (ReferenceEquals(p, null)) return world;
            Quaternion q = p.ToParentRotation(world); q = Quaternion.Inverse(p.lr) * q;
            return p.ls.x < 0f || p.ls.y < 0f || p.ls.z < 0f ? Quaternion.Mirror(q, p.ls) : q;
        }

        /// <summary>World scale as far as it can be written as three numbers; skew from rotated non-uniform parents is lost.</summary>
        public Vector3 lossyScale
        {
            get
            {
                if (ReferenceEquals(parentTr, null)) return ls;
                ref readonly Matrix4x4 m = ref LocalToWorld; Matrix4x4 r = Matrix4x4.Rotate(rotation);
                return new Vector3(r.m00 * m.m00 + r.m10 * m.m10 + r.m20 * m.m20, r.m01 * m.m01 + r.m11 * m.m11 + r.m21 * m.m21, r.m02 * m.m02 + r.m12 * m.m12 + r.m22 * m.m22);
            }
        }

        public Vector3 right { get => rotation * Vector3.right; set => rotation = Quaternion.FromToRotation(Vector3.right, value); }
        public Vector3 up { get => rotation * Vector3.up; set => rotation = Quaternion.FromToRotation(Vector3.up, value); }
        public Vector3 forward { get => rotation * Vector3.forward; set => rotation = Quaternion.LookRotation(value); }

        public void SetPositionAndRotation(Vector3 position, Quaternion rotation) { this.position = position; this.rotation = rotation; }
        public void SetLocalPositionAndRotation(Vector3 localPosition, Quaternion localRotation) { lr = Quaternion.Normalize(localRotation); this.localPosition = localPosition; }
        public void GetPositionAndRotation(out Vector3 position, out Quaternion rotation) { position = this.position; rotation = this.rotation; }
        public void GetLocalPositionAndRotation(out Vector3 localPosition, out Quaternion localRotation) { localPosition = this.localPosition; localRotation = lr; }

        public Transform parent { get => parentTr; set => SetParent(value, true); }
        public Transform root { get { var t = this; while (!ReferenceEquals(t.parentTr, null)) t = t.parentTr; return t; } }
        public int childCount => kids.Count;
        public int hierarchyCapacity { get => hierarchyCount; set { } }
        public int hierarchyCount { get { int n = 1; for (int i = 0; i < kids.Count; i++) n += kids[i].hierarchyCount; return n; } }
        public Transform GetChild(int index)
        {
            if ((uint)index >= (uint)kids.Count) throw new UnityException("Transform child out of bounds"); return kids[index];
        }
        public IEnumerator GetEnumerator() { for (int i = 0; i < kids.Count; i++) yield return kids[i]; }
        public bool IsChildOf(Transform parent) { for (var t = this; !ReferenceEquals(t, null); t = t.parentTr) if (ReferenceEquals(t, parent)) return true; return false; }

        public void SetParent(Transform p) => SetParent(p, true);
        public void SetParent(Transform parent, bool worldPositionStays)
        {
            ThrowIfDestroyed(); if (IsNull(parent)) parent = null; if (ReferenceEquals(parent, parentTr)) return;
            if (!ReferenceEquals(parent, null) && parent.IsChildOf(this)) { Debug.LogError("Cannot set the parent of '" + name + "' to one of its own children."); return; }
            Matrix4x4 world = default; Quaternion turn = default; if (worldPositionStays) { world = LocalToWorld; turn = rotation; }
            SceneEvents.ParentChanging?.Invoke(this); DetachFromParent(); parentTr = parent; if (!ReferenceEquals(parent, null)) { parent.kids.Add(this); parent.NotifyChildren(); }
            if (worldPositionStays)
            {
                Matrix4x4 local = ReferenceEquals(parent, null) ? world : parent.worldToLocalMatrix * world;
                lp = local.GetPosition(); lr = Quaternion.Normalize(ToParentRotation(turn));
                Matrix4x4 r = Matrix4x4.Rotate(lr);
                ls = new Vector3(r.m00 * local.m00 + r.m10 * local.m10 + r.m20 * local.m20, r.m01 * local.m01 + r.m11 * local.m11 + r.m21 * local.m21, r.m02 * local.m02 + r.m12 * local.m12 + r.m22 * local.m22);
            }
            dirty = 0; Touch(); OnParentChanged(); if (worldPositionStays) OnLocalPositionWritten(); go.RefreshActive(); SceneEvents.ParentChanged?.Invoke(this);
        }
        internal void DetachFromParent()
        {
            if (ReferenceEquals(parentTr, null)) return; var old = parentTr; old.kids.Remove(this); parentTr = null; dirty = 0; Touch(); old.NotifyChildren();
        }
        void NotifyChildren() { OnChildrenChanged(); SceneEvents.ChildrenChanged?.Invoke(this); }
        /// <summary>Takes over another transform's place in the tree and its local values.</summary>
        internal void Adopt(Transform old)
        {
            lp = old.lp; lr = old.lr; ls = old.ls; parentTr = old.parentTr;
            if (!ReferenceEquals(parentTr, null)) parentTr.kids[parentTr.kids.IndexOf(old)] = this;
            foreach (var k in old.kids) { k.parentTr = this; kids.Add(k); }
            old.kids.Clear(); old.parentTr = null; dirty = 0; Touch();
        }
        public void DetachChildren() { while (kids.Count > 0) kids[kids.Count - 1].SetParent(null, true); }
        public int GetSiblingIndex() => ReferenceEquals(parentTr, null) ? 0 : parentTr.kids.IndexOf(this);
        public void SetSiblingIndex(int index)
        {
            if (ReferenceEquals(parentTr, null)) return; var list = parentTr.kids; list.Remove(this); list.Insert(Mathf.Clamp(index, 0, list.Count), this); parentTr.NotifyChildren();
        }
        public void SetAsFirstSibling() => SetSiblingIndex(0);
        public void SetAsLastSibling() => SetSiblingIndex(int.MaxValue);
        /// <summary>Child by name, or by a path such as "body/door_fl".</summary>
        public Transform Find(string n)
        {
            if (n == null) throw new ArgumentNullException(nameof(n)); int slash = n.IndexOf('/'); string head = slash < 0 ? n : n.Substring(0, slash);
            for (int i = 0; i < kids.Count; i++) if (kids[i].go.name == head) { if (slash < 0) return kids[i]; var found = kids[i].Find(n.Substring(slash + 1)); if (!ReferenceEquals(found, null)) return found; }
            return null;
        }

        public void Translate(Vector3 translation) => Translate(translation, Space.Self);
        public void Translate(Vector3 translation, Space relativeTo) => position += relativeTo == Space.World ? translation : TransformDirection(translation);
        public void Translate(float x, float y, float z) => Translate(new Vector3(x, y, z), Space.Self);
        public void Translate(float x, float y, float z, Space relativeTo) => Translate(new Vector3(x, y, z), relativeTo);
        public void Translate(Vector3 translation, Transform relativeTo) => position += relativeTo ? relativeTo.TransformDirection(translation) : translation;
        public void Translate(float x, float y, float z, Transform relativeTo) => Translate(new Vector3(x, y, z), relativeTo);
        public void Rotate(Vector3 eulers) => Rotate(eulers, Space.Self);
        public void Rotate(Vector3 eulers, Space relativeTo)
        {
            Quaternion q = Quaternion.Euler(eulers); if (relativeTo == Space.Self) localRotation = lr * q; else rotation = q * rotation;
        }
        public void Rotate(float xAngle, float yAngle, float zAngle) => Rotate(new Vector3(xAngle, yAngle, zAngle), Space.Self);
        public void Rotate(float xAngle, float yAngle, float zAngle, Space relativeTo) => Rotate(new Vector3(xAngle, yAngle, zAngle), relativeTo);
        public void Rotate(Vector3 axis, float angle) => Rotate(axis, angle, Space.Self);
        public void Rotate(Vector3 axis, float angle, Space relativeTo)
        {
            if (relativeTo == Space.Self) localRotation = lr * Quaternion.AngleAxis(angle, axis); else rotation = Quaternion.AngleAxis(angle, axis) * rotation;
        }
        public void RotateAround(Vector3 point, Vector3 axis, float angle)
        {
            Quaternion q = Quaternion.AngleAxis(angle, axis); Vector3 p = point + q * (position - point); Quaternion r = q * rotation; position = p; rotation = r;
        }
        public void LookAt(Transform target) { if (target) LookAt(target.position, Vector3.up); }
        public void LookAt(Transform target, Vector3 worldUp) { if (target) LookAt(target.position, worldUp); }
        public void LookAt(Vector3 worldPosition) => LookAt(worldPosition, Vector3.up);
        public void LookAt(Vector3 worldPosition, Vector3 worldUp) { Vector3 d = worldPosition - position; if (d.sqrMagnitude > 1e-12f) rotation = Quaternion.LookRotation(d, worldUp); }

        /// <summary>Points use position, rotation and scale; vectors use rotation and scale; directions use rotation only.</summary>
        public Vector3 TransformPoint(Vector3 position) => LocalToWorld.MultiplyPoint3x4(position);
        public Vector3 TransformPoint(float x, float y, float z) => TransformPoint(new Vector3(x, y, z));
        public Vector3 InverseTransformPoint(Vector3 position) => worldToLocalMatrix.MultiplyPoint3x4(position);
        public Vector3 InverseTransformPoint(float x, float y, float z) => InverseTransformPoint(new Vector3(x, y, z));
        public Vector3 TransformVector(Vector3 vector) => LocalToWorld.MultiplyVector(vector);
        public Vector3 TransformVector(float x, float y, float z) => TransformVector(new Vector3(x, y, z));
        public Vector3 InverseTransformVector(Vector3 vector) => worldToLocalMatrix.MultiplyVector(vector);
        public Vector3 InverseTransformVector(float x, float y, float z) => InverseTransformVector(new Vector3(x, y, z));
        public Vector3 TransformDirection(Vector3 direction) => rotation * direction;
        public Vector3 TransformDirection(float x, float y, float z) => TransformDirection(new Vector3(x, y, z));
        public Vector3 InverseTransformDirection(Vector3 direction) => Quaternion.Inverse(rotation) * direction;
        public Vector3 InverseTransformDirection(float x, float y, float z) => InverseTransformDirection(new Vector3(x, y, z));
        public void TransformPoints(ReadOnlySpan<Vector3> positions, Span<Vector3> transformedPositions)
        {
            if (positions.Length != transformedPositions.Length) throw new InvalidOperationException("Both spans passed to Transform.TransformPoints() must be the same length");
            Matrix4x4 m = LocalToWorld; for (int i = 0; i < positions.Length; i++) transformedPositions[i] = m.MultiplyPoint3x4(positions[i]);
        }
        public void TransformPoints(Span<Vector3> positions) => TransformPoints(positions, positions);

        internal override void CopyTo(Component target, Cloner.Map map) { var t = (Transform)target; t.lp = localPosition; t.lr = lr; t.ls = ls; t.dirty = 0; t.Touch(); }
    }
}
