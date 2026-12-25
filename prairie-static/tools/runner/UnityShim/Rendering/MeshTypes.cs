using System;

namespace UnityEngine
{
    [Serializable]
    public struct BoneWeight : IEquatable<BoneWeight>
    {
        float m_W0, m_W1, m_W2, m_W3; int m_B0, m_B1, m_B2, m_B3;
        public float weight0 { get => m_W0; set => m_W0 = value; }
        public float weight1 { get => m_W1; set => m_W1 = value; }
        public float weight2 { get => m_W2; set => m_W2 = value; }
        public float weight3 { get => m_W3; set => m_W3 = value; }
        public int boneIndex0 { get => m_B0; set => m_B0 = value; }
        public int boneIndex1 { get => m_B1; set => m_B1 = value; }
        public int boneIndex2 { get => m_B2; set => m_B2 = value; }
        public int boneIndex3 { get => m_B3; set => m_B3 = value; }
        public bool Equals(BoneWeight o) => m_W0 == o.m_W0 && m_W1 == o.m_W1 && m_W2 == o.m_W2 && m_W3 == o.m_W3 && m_B0 == o.m_B0 && m_B1 == o.m_B1 && m_B2 == o.m_B2 && m_B3 == o.m_B3;
        public override bool Equals(object o) => o is BoneWeight b && Equals(b);
        public override int GetHashCode() => HashCode.Combine(m_W0, m_W1, m_W2, m_W3, m_B0, m_B1, m_B2, m_B3);
        public static bool operator ==(BoneWeight lhs, BoneWeight rhs) => lhs.Equals(rhs);
        public static bool operator !=(BoneWeight lhs, BoneWeight rhs) => !lhs.Equals(rhs);
    }
    public struct CombineInstance
    {
        public Mesh mesh { get; set; }
        public int subMeshIndex { get; set; }
        public Matrix4x4 transform { get; set; }
        public Vector4 lightmapScaleOffset { get; set; }
        public Vector4 realtimeLightmapScaleOffset { get; set; }
    }
}
namespace UnityEngine.Rendering
{
    public enum VertexAttribute { Position = 0, Normal = 1, Tangent = 2, Color = 3, TexCoord0 = 4, TexCoord1 = 5, TexCoord2 = 6, TexCoord3 = 7, TexCoord4 = 8, TexCoord5 = 9, TexCoord6 = 10, TexCoord7 = 11, BlendWeight = 12, BlendIndices = 13 }
    public enum VertexAttributeFormat { Float32 = 0, Float16 = 1, UNorm8 = 2, SNorm8 = 3, UNorm16 = 4, SNorm16 = 5, UInt8 = 6, SInt8 = 7, UInt16 = 8, SInt16 = 9, UInt32 = 10, SInt32 = 11 }

    public struct VertexAttributeDescriptor : IEquatable<VertexAttributeDescriptor>
    {
        public VertexAttribute attribute { get; set; }
        public VertexAttributeFormat format { get; set; }
        public int dimension { get; set; }
        public int stream { get; set; }
        public VertexAttributeDescriptor(VertexAttribute attribute = VertexAttribute.Position, VertexAttributeFormat format = VertexAttributeFormat.Float32, int dimension = 3, int stream = 0) { this.attribute = attribute; this.format = format; this.dimension = dimension; this.stream = stream; }
        internal int Bytes => dimension * ComponentBytes(format);
        internal static int ComponentBytes(VertexAttributeFormat f)
        {
            switch (f)
            {
                case VertexAttributeFormat.Float32: case VertexAttributeFormat.UInt32: case VertexAttributeFormat.SInt32: return 4;
                case VertexAttributeFormat.Float16: case VertexAttributeFormat.UNorm16: case VertexAttributeFormat.SNorm16: case VertexAttributeFormat.UInt16: case VertexAttributeFormat.SInt16: return 2;
                default: return 1;
            }
        }
        public bool Equals(VertexAttributeDescriptor o) => attribute == o.attribute && format == o.format && dimension == o.dimension && stream == o.stream;
        public override bool Equals(object o) => o is VertexAttributeDescriptor d && Equals(d);
        public override int GetHashCode() => HashCode.Combine(attribute, format, dimension, stream);
        public override string ToString() => "(attr=" + attribute + " fmt=" + format + " dim=" + dimension + " stream=" + stream + ")";
        public static bool operator ==(VertexAttributeDescriptor lhs, VertexAttributeDescriptor rhs) => lhs.Equals(rhs);
        public static bool operator !=(VertexAttributeDescriptor lhs, VertexAttributeDescriptor rhs) => !lhs.Equals(rhs);
    }
    public struct SubMeshDescriptor
    {
        public SubMeshDescriptor(int indexStart, int indexCount, MeshTopology topology = MeshTopology.Triangles) : this() { this.indexStart = indexStart; this.indexCount = indexCount; this.topology = topology; }
        public Bounds bounds { get; set; }
        public MeshTopology topology { get; set; }
        public int indexStart { get; set; }
        public int indexCount { get; set; }
        public int baseVertex { get; set; }
        public int firstVertex { get; set; }
        public int vertexCount { get; set; }
        public override string ToString() => "(topo=" + topology + " indices=" + indexStart + "," + indexCount + " vertices=" + firstVertex + "," + vertexCount + " basevtx=" + baseVertex + " bounds=" + bounds + ")";
    }
}
