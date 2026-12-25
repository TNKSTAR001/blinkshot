using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Ui;

namespace UnityEngine
{
    /// <summary>What one graphic contributes to its canvas: geometry, texture, material, tint and clip.</summary>
    public sealed class CanvasRenderer : Component
    {
        internal readonly UiGeometry geometry = new UiGeometry();
        internal Texture texture; internal Material material; internal TextStyle style; internal Color tint = Color.white; internal bool hidden;
        /// <summary>Position in the canvas draw order after the last rebuild, -1 when not drawn.</summary>
        internal int order = -1;
        internal Rect clip; internal bool clipped; internal Vector2 soft;

        internal override void OnNotLive() { order = -1; }
        internal override void ReleaseResources() { geometry.Clear(); texture = null; material = null; }
        internal void Changed() { geometry.version++; UiSystem.LookChanged(this); }

        public bool cull { get => hidden; set { if (hidden == value) return; hidden = value; UiSystem.LookChanged(this); } }
        public bool cullTransparentMesh { get; set; } = true;
        public bool hasRectClipping => clipped;
        public bool hasPopInstruction { get; set; }
        public int absoluteDepth => order;
        public int relativeDepth => order;
        public bool hasMoved => true;
        public int materialCount { get; set; } = 1;
        public int popMaterialCount { get; set; }
        public Vector2 clippingSoftness { get => soft; set { if (soft == value) return; soft = value; UiSystem.LookChanged(this); } }

        public void SetColor(Color color) { if (tint == color) return; tint = color; UiSystem.LookChanged(this); }
        public Color GetColor() => tint;
        public void SetAlpha(float alpha) { if (tint.a == alpha) return; tint.a = alpha; UiSystem.LookChanged(this); }
        public float GetAlpha() => tint.a;
        public float GetInheritedAlpha() => UiSystem.InheritedAlpha(go.tr);
        public void SetTexture(Texture texture) { if (ReferenceEquals(this.texture, texture)) return; this.texture = texture; UiSystem.LookChanged(this); }
        public void SetMaterial(Material material, Texture texture) { SetMaterial(material, 0); SetTexture(texture); }
        public void SetMaterial(Material material, int index) { if (index != 0 || ReferenceEquals(this.material, material)) return; this.material = material; UiSystem.LookChanged(this); }
        public Material GetMaterial() => material;
        public Material GetMaterial(int index) => index == 0 ? material : null;
        public void Clear() { if (geometry.vertexCount == 0) return; geometry.Clear(); Changed(); }

        public void EnableRectClipping(Rect rect) { if (clipped && clip == rect) return; clipped = true; clip = rect; UiSystem.LookChanged(this); }
        public void DisableRectClipping() { if (!clipped) return; clipped = false; UiSystem.LookChanged(this); }

        static readonly List<Vector3> Points = new List<Vector3>(); static readonly List<Vector2> Uvs = new List<Vector2>(); static readonly List<Color32> Colors = new List<Color32>(); static readonly List<int> Triangles = new List<int>();
        /// <summary>Copies the mesh. The usual way in is Graphic.OnPopulateMesh, which skips the Mesh object.</summary>
        public void SetMesh(Mesh mesh)
        {
            geometry.Clear(); if (mesh) MeshReader.Read(mesh, geometry, Points, Uvs, Colors, Triangles); Changed();
        }
        public Mesh GetMesh() => null;

        internal override void CopyTo(Component target, PrairieStatic.Runner.Cloner.Map map) { var c = (CanvasRenderer)target; c.cullTransparentMesh = cullTransparentMesh; c.tint = tint; c.hidden = hidden; }
    }
}
