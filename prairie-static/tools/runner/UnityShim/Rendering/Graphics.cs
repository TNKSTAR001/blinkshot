using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PrairieStatic.Runner;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public struct RenderParams
    {
        public RenderParams(Material mat) : this() { material = mat; layer = 0; renderingLayerMask = 1; shadowCastingMode = ShadowCastingMode.Off; receiveShadows = false; reflectionProbeUsage = ReflectionProbeUsage.BlendProbes; }
        public int layer { get; set; }
        public uint renderingLayerMask { get; set; }
        public int rendererPriority { get; set; }
        /// <summary>World box used for culling and sorting. Leave empty for RenderMesh to use the mesh bounds; instanced draws are culled as one with this box when it is set.</summary>
        public Bounds worldBounds { get; set; }
        /// <summary>Draw in this camera only, or in every camera when null.</summary>
        public Camera camera { get; set; }
        public MotionVectorGenerationMode motionVectorMode { get; set; }
        public ReflectionProbeUsage reflectionProbeUsage { get; set; }
        public LightProbeUsage lightProbeUsage { get; set; }
        public Material material { get; set; }
        public MaterialPropertyBlock matProps { get; set; }
        public ShadowCastingMode shadowCastingMode { get; set; }
        public bool receiveShadows { get; set; }
    }

    /// <summary>A mesh submitted for one frame.</summary>
    internal sealed class QueuedDraw
    {
        public Mesh Mesh; public int Submesh; public Material Material; public Matrix4x4 Matrix; public Bounds Bounds; public bool HasBounds; public int Layer; public Camera Camera; public ShadowCastingMode Shadows; public bool Receive;
        public readonly PropertySheet Block = new PropertySheet(); public bool HasBlock;
        /// <summary>Range in Graphics.Instances, or a count of 0 for a single object.</summary>
        public int FirstInstance, InstanceCount;
    }

    public class Graphics
    {
        internal static readonly List<QueuedDraw> Queued = new List<QueuedDraw>(256); static readonly Stack<QueuedDraw> Spare = new Stack<QueuedDraw>();
        internal static Matrix4x4[] Instances = new Matrix4x4[1024]; internal static int InstanceTotal;
        internal static void ClearQueuedDraws() { foreach (var q in Queued) { q.Mesh = null; q.Material = null; q.Camera = null; q.HasBlock = false; Spare.Push(q); } Queued.Clear(); InstanceTotal = 0; }

        static QueuedDraw Take(in RenderParams p, Mesh mesh, int submesh)
        {
            if (!mesh) throw new ArgumentNullException(nameof(mesh)); if (!p.material) throw new ArgumentNullException("rparams.material"); if ((uint)submesh >= (uint)mesh.subMeshCount) throw new ArgumentOutOfRangeException(nameof(submesh));
            var q = Spare.Count > 0 ? Spare.Pop() : new QueuedDraw(); q.Mesh = mesh; q.Submesh = submesh; q.Material = p.material; q.Layer = p.layer; q.Camera = p.camera; q.Shadows = p.shadowCastingMode; q.Receive = p.receiveShadows; q.Bounds = p.worldBounds; q.HasBounds = p.worldBounds.extents != Vector3.zero; q.FirstInstance = q.InstanceCount = 0;
            if (p.matProps != null && !p.matProps.isEmpty) { q.Block.CopyFrom(p.matProps.sheet); q.HasBlock = true; } Queued.Add(q); return q;
        }
        /// <summary>Draws a mesh this frame in every camera that sees it. Call it every frame.</summary>
        public static void RenderMesh(in RenderParams rparams, Mesh mesh, int submeshIndex, Matrix4x4 objectToWorld, Matrix4x4? prevObjectToWorld = null) => Take(rparams, mesh, submeshIndex).Matrix = objectToWorld;
        public static void RenderMeshInstanced<T>(in RenderParams rparams, Mesh mesh, int submeshIndex, T[] instanceData, int instanceCount = -1, int startInstance = 0) where T : unmanaged
        {
            if (instanceData == null) throw new ArgumentNullException(nameof(instanceData)); Instanced(rparams, mesh, submeshIndex, new ReadOnlySpan<T>(instanceData), instanceCount, startInstance);
        }
        public static void RenderMeshInstanced<T>(in RenderParams rparams, Mesh mesh, int submeshIndex, List<T> instanceData, int instanceCount = -1, int startInstance = 0) where T : unmanaged
        {
            if (instanceData == null) throw new ArgumentNullException(nameof(instanceData)); Instanced<T>(rparams, mesh, submeshIndex, CollectionsMarshal.AsSpan(instanceData), instanceCount, startInstance);
        }
        static void Instanced<T>(in RenderParams p, Mesh mesh, int submesh, ReadOnlySpan<T> data, int count, int start) where T : unmanaged
        {
            if (typeof(T) != typeof(Matrix4x4)) throw new NotSupportedException("RenderMeshInstanced takes Matrix4x4 instance data in this project, not " + typeof(T).Name + ".");
            if (!p.material.enableInstancing) throw new InvalidOperationException("Material '" + p.material.name + "' needs to enable instancing for use with RenderMeshInstanced."); int n = count < 0 ? data.Length - start : Math.Min(count, data.Length - start); if (n <= 0) return;
            var q = Take(p, mesh, submesh); q.FirstInstance = InstanceTotal; q.InstanceCount = n; if (Instances.Length < InstanceTotal + n) Array.Resize(ref Instances, Math.Max(Instances.Length * 2, InstanceTotal + n)); MemoryMarshal.Cast<T, Matrix4x4>(data.Slice(start, n)).CopyTo(Instances.AsSpan(InstanceTotal)); InstanceTotal += n;
        }

        static GraphicsBackend Backend => GraphicsBackend.Current ?? throw new InvalidOperationException("No graphics backend is running.");
        public static void ExecuteCommandBuffer(CommandBuffer buffer) { if (buffer == null) throw new ArgumentNullException(nameof(buffer)); Backend.Execute(buffer); }
        static readonly CommandBuffer Immediate = new CommandBuffer { name = "Graphics" };
        static void Now(Action<CommandBuffer> record) { Immediate.Clear(); record(Immediate); Backend.Execute(Immediate); Immediate.Clear(); }
        static RenderTargetIdentifier Target(RenderTexture t) => t ? new RenderTargetIdentifier(t) : new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
        public static void Blit(Texture source, RenderTexture dest) => Now(c => c.Blit(source, Target(dest)));
        public static void Blit(Texture source, RenderTexture dest, Vector2 scale, Vector2 offset) => Now(c => c.Blit(source, Target(dest), scale, offset));
        public static void Blit(Texture source, RenderTexture dest, Material mat) => Blit(source, dest, mat, -1);
        public static void Blit(Texture source, RenderTexture dest, Material mat, int pass) => Now(c => c.Blit(source, Target(dest), mat, pass));
        public static void CopyTexture(Texture src, Texture dst) => Now(c => c.CopyTexture(src, dst));
        public static void CopyTexture(Texture src, int srcElement, Texture dst, int dstElement) => Now(c => c.CopyTexture(src, srcElement, dst, dstElement));
        public static void CopyTexture(Texture src, int srcElement, int srcMip, Texture dst, int dstElement, int dstMip) => Now(c => c.CopyTexture(src, srcElement, srcMip, dst, dstElement, dstMip));
        public static void CopyTexture(Texture src, int srcElement, int srcMip, int srcX, int srcY, int srcWidth, int srcHeight, Texture dst, int dstElement, int dstMip, int dstX, int dstY) => Now(c => c.CopyTexture(src, srcElement, srcMip, srcX, srcY, srcWidth, srcHeight, dst, dstElement, dstMip, dstX, dstY));
        public static void SetRenderTarget(RenderTexture rt) => RenderTexture.active = rt;
    }

    public sealed class GL
    {
        /// <summary>Projection as shaders receive it: depth reversed, 1 at the near plane and 0 at the far plane. Y is never flipped in OpenGL ES.</summary>
        public static Matrix4x4 GetGPUProjectionMatrix(Matrix4x4 proj, bool renderIntoTexture)
        {
            proj.m20 = (proj.m30 - proj.m20) * 0.5f; proj.m21 = (proj.m31 - proj.m21) * 0.5f; proj.m22 = (proj.m32 - proj.m22) * 0.5f; proj.m23 = (proj.m33 - proj.m23) * 0.5f; return proj;
        }
        public static bool invertCulling { get; set; }
        public static void Flush() => GraphicsBackend.Current?.Flush();
    }

    public enum ShadowQuality { Disable = 0, HardOnly = 1, All = 2 }
    /// <summary>The few project settings the pipeline reads. The rest of Unity's list has no meaning here.</summary>
    public sealed class QualitySettings : Object
    {
        public static ShadowQuality shadows { get; set; } = ShadowQuality.All;
        public static int shadowCascades { get; set; } = 4;
        /// <summary>Metres from the camera to which the main light casts shadows.</summary>
        public static float shadowDistance { get; set; } = 150f;
        /// <summary>Cascade ends as fractions of the shadow distance.</summary>
        public static float shadowCascade2Split { get; set; } = 0.25f;
        public static Vector3 shadowCascade4Split { get; set; } = new Vector3(0.067f, 0.2f, 0.467f);
        public static AnisotropicFiltering anisotropicFiltering { get => Texture.anisotropicFiltering; set => Texture.anisotropicFiltering = value; }
        /// <summary>Drops this many of the largest mips of every texture at upload.</summary>
        public static int globalTextureMipmapLimit { get; set; }
        public static float lodBias { get; set; } = 1f;
        public static int vSyncCount { get; set; } = 1;
        public static int antiAliasing { get; set; }
        public static int maxQueuedFrames { get; set; } = 2;
        public static ColorSpace activeColorSpace => ColorSpace.Linear;
        public static ColorSpace desiredColorSpace => ColorSpace.Linear;
    }
}
