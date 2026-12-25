using System;

namespace UnityEngine
{
    public enum SpriteMeshType { FullRect = 0, Tight = 1 }
    public enum SpriteAlignment { Center = 0, TopLeft = 1, TopCenter = 2, TopRight = 3, LeftCenter = 4, RightCenter = 5, BottomLeft = 6, BottomCenter = 7, BottomRight = 8, Custom = 9 }
    public enum SpritePackingMode { Tight = 0, Rectangle = 1 }
    public enum SpritePackingRotation { None = 0, FlipHorizontal = 1, FlipVertical = 2, Rotate180 = 3, Any = 15 }
    public struct SecondarySpriteTexture { public string name; public Texture2D texture; }

    /// <summary>A rectangle of a texture with a pivot and nine-slice borders. Always drawn as its full rectangle.</summary>
    public sealed class Sprite : Object
    {
        Texture2D tex; Rect area; Vector2 pivotPx; Vector4 borderPx; float ppu; readonly ushort[] tris = { 0, 1, 2, 2, 1, 3 };
        Sprite() { }

        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot) => Create(texture, rect, pivot, 100f);
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit) => Create(texture, rect, pivot, pixelsPerUnit, 0);
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude) => Create(texture, rect, pivot, pixelsPerUnit, extrude, SpriteMeshType.Tight);
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType) => Create(texture, rect, pivot, pixelsPerUnit, extrude, meshType, Vector4.zero);
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType, Vector4 border) => Create(texture, rect, pivot, pixelsPerUnit, extrude, meshType, border, false);
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType, Vector4 border, bool generateFallbackPhysicsShape)
        {
            if (!texture) return null;
            if (rect.xMax > texture.width + 0.01f || rect.yMax > texture.height + 0.01f || rect.x < 0f || rect.y < 0f) throw new ArgumentException("Could not create sprite (" + rect.x + ", " + rect.y + ", " + rect.width + ", " + rect.height + ") from a " + texture.width + "x" + texture.height + " texture.");
            if (pixelsPerUnit <= 0f) throw new ArgumentException("pixelsPerUnit must be set to a positive non-zero value.");
            return new Sprite { tex = texture, area = rect, pivotPx = new Vector2(pivot.x * rect.width, pivot.y * rect.height), borderPx = border, ppu = pixelsPerUnit, name = texture.name };
        }

        public Texture2D texture => tex;
        public Rect rect => area;
        public Rect textureRect => area;
        public Vector2 textureRectOffset => Vector2.zero;
        /// <summary>In pixels from the lower left of the rectangle.</summary>
        public Vector2 pivot => pivotPx;
        /// <summary>Left, bottom, right, top in pixels.</summary>
        public Vector4 border => borderPx;
        public float pixelsPerUnit => ppu;
        public float spriteAtlasTextureScale => 1f;
        public Texture2D associatedAlphaSplitTexture => null;
        public bool packed => false;
        public SpritePackingMode packingMode => SpritePackingMode.Rectangle;
        public SpritePackingRotation packingRotation => SpritePackingRotation.None;
        public Bounds bounds => new Bounds(new Vector3((area.width * 0.5f - pivotPx.x) / ppu, (area.height * 0.5f - pivotPx.y) / ppu), new Vector3(area.width / ppu, area.height / ppu, 0.2f));
        public ushort[] triangles => (ushort[])tris.Clone();
        public Vector2[] vertices { get { Vector2 a = -pivotPx / ppu, b = a + area.size / ppu; return new[] { new Vector2(a.x, b.y), b, a, new Vector2(b.x, a.y) }; } }
        public Vector2[] uv { get { Vector4 o = OuterUv; return new[] { new Vector2(o.x, o.w), new Vector2(o.z, o.w), new Vector2(o.x, o.y), new Vector2(o.z, o.y) }; } }

        internal Vector4 OuterUv { get { float w = tex.width, h = tex.height; return new Vector4(area.xMin / w, area.yMin / h, area.xMax / w, area.yMax / h); } }
        internal Vector4 InnerUv { get { float w = tex.width, h = tex.height; return new Vector4((area.xMin + borderPx.x) / w, (area.yMin + borderPx.y) / h, (area.xMax - borderPx.z) / w, (area.yMax - borderPx.w) / h); } }
    }
}
namespace UnityEngine.Sprites
{
    public sealed class DataUtility
    {
        public static Vector4 GetInnerUV(Sprite sprite) => sprite.InnerUv;
        public static Vector4 GetOuterUV(Sprite sprite) => sprite.OuterUv;
        public static Vector4 GetPadding(Sprite sprite) => Vector4.zero;
        public static Vector2 GetMinSize(Sprite sprite) { Vector4 b = sprite.border; return new Vector2(b.x + b.z, b.y + b.w); }
    }
}
