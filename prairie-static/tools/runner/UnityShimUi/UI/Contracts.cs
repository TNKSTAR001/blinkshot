using System;

namespace UnityEngine.UI
{
    public enum CanvasUpdate { Prelayout = 0, Layout = 1, PostLayout = 2, PreRender = 3, LatePreRender = 4, MaxUpdateValue = 5 }
    public interface ICanvasElement { void Rebuild(CanvasUpdate executing); Transform transform { get; } void LayoutComplete(); void GraphicUpdateComplete(); bool IsDestroyed(); }
    public interface IMaterialModifier { Material GetModifiedMaterial(Material baseMaterial); }
    public interface IMaskable { void RecalculateMasking(); }
    public interface IClippable { GameObject gameObject { get; } void RecalculateClipping(); RectTransform rectTransform { get; } void Cull(Rect clipRect, bool validRect); void SetClipRect(Rect value, bool validRect); void SetClipSoftness(Vector2 clipSoftness); }
    public interface IClipper { void PerformClipping(); }
    public interface IMeshModifier { void ModifyMesh(Mesh mesh); void ModifyMesh(VertexHelper verts); }
    public interface ILayoutElement
    {
        void CalculateLayoutInputHorizontal(); void CalculateLayoutInputVertical();
        float minWidth { get; } float preferredWidth { get; } float flexibleWidth { get; } float minHeight { get; } float preferredHeight { get; } float flexibleHeight { get; } int layoutPriority { get; }
    }
}
