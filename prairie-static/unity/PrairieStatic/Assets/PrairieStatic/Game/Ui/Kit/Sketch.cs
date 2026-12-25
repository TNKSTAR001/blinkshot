using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Game.Ui
{
    public delegate void DrawFn(Pen pen, float w, float h);

    /// <summary>
    /// Canvas mesh drawn by the interface's pen. The drawing runs when the canvas rebuilds, which may be after the next simulation tick has started on another
    /// thread: it must use only what its owner copied during Frame.
    /// </summary>
    public sealed class SketchGraphic : MaskableGraphic
    {
        static readonly Pen Pen = new Pen();
        internal DrawFn Draw; internal Element Owner;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (Draw == null || Owner == null || Owner.Dead) return; Rect r = rectTransform.rect; if (r.width <= 0f || r.height <= 0f) return;
            Pen.Begin(vh, r, Owner.AbsX, Owner.AbsY, Owner.Kit.M.Scale); Draw(Pen, r.width, r.height);
        }
    }

    /// <summary>An element that is a drawing.</summary>
    public sealed class Sketch : Element
    {
        public readonly SketchGraphic Graphic;
        public Sketch(Element parent, string name, DrawFn draw) : base(parent, name) { Graphic = Go.AddComponent<SketchGraphic>(); Graphic.raycastTarget = false; Graphic.Draw = draw; Graphic.Owner = this; }
        public void Redraw() => Graphic.SetVerticesDirty();
        protected override void Resized() => Graphic?.SetVerticesDirty();
    }

    /// <summary>Live or stored picture.</summary>
    public sealed class Picture : Element
    {
        public readonly RawImage Image;
        public Picture(Element parent, string name) : base(parent, name) { Image = Go.AddComponent<RawImage>(); Image.raycastTarget = false; }
        public Texture Texture { get => Image.texture; set { if (Image.texture != value) Image.texture = value; } }
        /// <summary>Fills the element without stretching the picture: crops the longer side.</summary>
        public void Cover(float pictureWidth, float pictureHeight)
        {
            if (pictureWidth <= 0f || pictureHeight <= 0f || W <= 0f || H <= 0f) return; float a = pictureWidth / pictureHeight, b = W / H;
            Image.uvRect = a > b ? new Rect((1f - b / a) * 0.5f, 0f, b / a, 1f) : new Rect(0f, (1f - a / b) * 0.5f, 1f, a / b);
        }
    }
}
