namespace UnityEngine
{
    public struct UIVertex
    {
        public Vector3 position, normal; public Vector4 tangent; public Color32 color; public Vector4 uv0, uv1, uv2, uv3;
        public static UIVertex simpleVert = new UIVertex { normal = Vector3.back, tangent = new Vector4(1f, 0f, 0f, -1f), color = new Color32(255, 255, 255, 255) };
    }
}
