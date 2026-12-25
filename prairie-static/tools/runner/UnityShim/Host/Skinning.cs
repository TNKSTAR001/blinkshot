using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using UnityEngine;

namespace PrairieStatic.Runner
{
    /// <summary>
    /// Linear blend skinning with up to four bones per vertex. Bone matrices are blended column by column in SIMD registers, positions, normals and tangents then need
    /// only multiplies and adds. Vertices are processed in blocks that worker threads share.
    /// </summary>
    internal static unsafe class Skinning
    {
        const int BlockSize = 2048;
        /// <summary>Layout of the second output stream: normal (3 floats) and tangent (4 floats).</summary>
        public const int PositionStride = 12, FrameStride = 28;

        static Matrix4x4[] palette = new Matrix4x4[128];
        static Vector3* srcPos, srcNrm; static Vector4* srcTan; static BoneWeight* srcWeight; static Matrix4x4* bones; static byte* outPos, outFrame; static int total, perVertex;
        static readonly WorkerPool.Body Work = RunBlock;

        /// <summary>Skins into two caller-owned buffers of vertexCount * stride bytes. The frame buffer may be null.</summary>
        public static void Run(SkinnedMeshRenderer r, in Matrix4x4 space, byte* positions, byte* frames)
        {
            var mesh = r.sharedMesh; var p = mesh.PositionsRaw; var n = mesh.NormalsRaw; var t = mesh.TangentsRaw; var w = mesh.WeightsRaw; var bind = mesh.BindPosesRaw; var list = r.BonesRaw; int count = Math.Max(1, Math.Min(bind.Length, list.Length)); if (palette.Length < count) palette = new Matrix4x4[count * 2];
            Matrix4x4 inverse = space.inverse; if (list.Length == 0 || bind.Length == 0) palette[0] = inverse * r.go.tr.localToWorldMatrix;
            else for (int i = 0; i < count; i++) { if (UnityEngine.Object.IsNull(list[i])) { palette[i] = Matrix4x4.identity; continue; } Matrix4x4.MultiplyAffine(list[i].LocalToWorld, bind[i], out var posed); Matrix4x4.MultiplyAffine(inverse, posed, out palette[i]); }
            fixed (Vector3* fp = p) fixed (Vector3* fn = n) fixed (Vector4* ft = t) fixed (BoneWeight* fw = w) fixed (Matrix4x4* fb = palette)
            {
                srcPos = fp; srcNrm = fn; srcTan = ft; srcWeight = fw; bones = fb; outPos = positions; outFrame = frames; total = mesh.vertexCount; perVertex = r.quality == SkinQuality.Bone1 ? 1 : r.quality == SkinQuality.Bone2 ? 2 : 4;
                WorkerPool.For((total + BlockSize - 1) / BlockSize, Work); srcPos = srcNrm = null; srcTan = null; srcWeight = null; bones = null; outPos = outFrame = null;
            }
        }

        static void RunBlock(int block)
        {
            int start = block * BlockSize, end = Math.Min(total, start + BlockSize); byte* dp = outPos + (long)start * PositionStride, df = outFrame == null ? null : outFrame + (long)start * FrameStride; var up = Vector128.Create(0f, 1f, 0f, 0f); var right = Vector128.Create(1f, 0f, 0f, 0f);
            for (int i = start; i < end; i++, dp += PositionStride)
            {
                Vector128<float> c0, c1, c2, c3; float* b;
                if (srcWeight == null) { b = (float*)bones; c0 = Vector128.Load(b); c1 = Vector128.Load(b + 4); c2 = Vector128.Load(b + 8); c3 = Vector128.Load(b + 12); }
                else
                {
                    float* w = (float*)(srcWeight + i); int* k = (int*)(w + 4); b = (float*)(bones + k[0]);
                    if (w[0] >= 0.9995f || perVertex == 1) { c0 = Vector128.Load(b); c1 = Vector128.Load(b + 4); c2 = Vector128.Load(b + 8); c3 = Vector128.Load(b + 12); }
                    else
                    {
                        float sum = w[0] + w[1] + (perVertex > 2 ? w[2] + w[3] : 0f), scale = sum > 1e-6f ? 1f / sum : 1f; var a = Vector128.Create(w[0] * scale); c0 = Vector128.Load(b) * a; c1 = Vector128.Load(b + 4) * a; c2 = Vector128.Load(b + 8) * a; c3 = Vector128.Load(b + 12) * a;
                        for (int j = 1; j < perVertex && w[j] > 0f; j++) { b = (float*)(bones + k[j]); a = Vector128.Create(w[j] * scale); c0 += Vector128.Load(b) * a; c1 += Vector128.Load(b + 4) * a; c2 += Vector128.Load(b + 8) * a; c3 += Vector128.Load(b + 12) * a; }
                    }
                }
                Vector3* p = srcPos + i; Store3(dp, c0 * p->x + c1 * p->y + c2 * p->z + c3); if (df == null) continue;
                Store3(df, srcNrm != null ? Unit(c0 * srcNrm[i].x + c1 * srcNrm[i].y + c2 * srcNrm[i].z, up) : up);
                if (srcTan != null) { Vector4* t = srcTan + i; Store3(df + 12, Unit(c0 * t->x + c1 * t->y + c2 * t->z, right)); *(float*)(df + 24) = t->w; } else { Store3(df + 12, right); *(float*)(df + 24) = 1f; }
                df += FrameStride;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Store3(byte* at, Vector128<float> v) { *(double*)at = v.AsDouble().ToScalar(); *(float*)(at + 8) = v.GetElement(2); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<float> Unit(Vector128<float> v, Vector128<float> fallback)
        {
            float x = v.GetElement(0), y = v.GetElement(1), z = v.GetElement(2), l = x * x + y * y + z * z; return l > 1e-20f ? v * (1f / MathF.Sqrt(l)) : fallback;
        }

        public static void Bake(SkinnedMeshRenderer r, in Matrix4x4 space, Mesh target)
        {
            var source = r.sharedMesh; int n = source.vertexCount; var pos = new Vector3[n]; var frame = new byte[n * FrameStride]; fixed (Vector3* p = pos) fixed (byte* f = frame) Run(r, space, (byte*)p, f);
            var nrm = new Vector3[n]; var tan = new Vector4[n]; for (int i = 0; i < n; i++) { nrm[i] = Unsafe.ReadUnaligned<Vector3>(ref frame[i * FrameStride]); tan[i] = Unsafe.ReadUnaligned<Vector4>(ref frame[i * FrameStride + 12]); }
            target.Clear(); target.indexFormat = source.indexFormat; target.SetVertices(pos); if (source.NormalsRaw != null) target.SetNormals(nrm); if (source.TangentsRaw != null) target.SetTangents(tan); for (int c = 0; c < 8; c++) { var uv = new System.Collections.Generic.List<Vector4>(); source.GetUVs(c, uv); if (uv.Count > 0) target.SetUVs(c, uv); }
            var col = source.colors32; if (col.Length > 0) target.SetColors(col); target.subMeshCount = source.subMeshCount; for (int s = 0; s < source.subMeshCount; s++) target.SetIndices(source.GetIndices(s), source.GetTopology(s), s, false); target.RecalculateBounds();
        }
    }
}
