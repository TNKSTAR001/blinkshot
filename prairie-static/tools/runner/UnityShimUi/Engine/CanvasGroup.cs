using PrairieStatic.Runner.Ui;

namespace UnityEngine
{
    public interface ICanvasRaycastFilter { bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera); }

    /// <summary>Opacity, interactivity and touch blocking for a whole branch. Changing alpha never rebuilds meshes.</summary>
    [DisallowMultipleComponent]
    public sealed class CanvasGroup : Behaviour, ICanvasRaycastFilter
    {
        float opacity = 1f; bool inter = true, blocks = true, ignores;
        public float alpha { get => opacity; set { value = Mathf.Clamp01(value); if (opacity == value) return; opacity = value; UiSystem.LookChanged(this); } }
        public bool interactable { get => inter; set { if (inter == value) return; inter = value; Tell(); } }
        public bool blocksRaycasts { get => blocks; set { if (blocks == value) return; blocks = value; Tell(); } }
        public bool ignoreParentGroups { get => ignores; set { if (ignores == value) return; ignores = value; Tell(); } }
        public bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera) => blocks;

        void Tell() { if (!live) return; UiSystem.LookChanged(this); Broadcast.GroupChanged(go.tr); }
        internal override void OnLive() { if (go.tr is RectTransform r) r.group = this; Tell(); }
        internal override void OnNotLive() { if (go.tr is RectTransform r && ReferenceEquals(r.group, this)) r.group = null; UiSystem.LookChanged(this); if (go.activeInTree) Broadcast.GroupChanged(go.tr); }
        internal override void CopyTo(Component target, PrairieStatic.Runner.Cloner.Map map) { var g = (CanvasGroup)target; g.opacity = opacity; g.inter = inter; g.blocks = blocks; g.ignores = ignores; }
    }
}
