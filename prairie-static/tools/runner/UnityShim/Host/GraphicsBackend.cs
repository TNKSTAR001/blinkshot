using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Runner
{
    /// <summary>
    /// What the shim needs from whoever draws. Everything is called on the main thread with the graphics context current. The shim holds data and
    /// keeps an opaque slot on each resource (the "gpu" fields) for the backend's own objects.
    /// </summary>
    public abstract class GraphicsBackend
    {
        /// <summary>The running backend, or null in tests that only need game objects and data.</summary>
        public static GraphicsBackend Current { get; set; }

        public abstract string DeviceName { get; }
        public abstract string DeviceVersion { get; }
        public abstract int MaxTextureSize { get; }
        public abstract bool SupportsRenderTextureFormat(RenderTextureFormat format);
        public abstract bool SupportsTextureFormat(TextureFormat format);

        /// <summary>Size of a camera's 3D target for an output of the given size, after resolution scaling.</summary>
        internal virtual int ScaledSize(int outputPixels) => outputPixels;
        /// <summary>Draws all enabled cameras in order, then the overlay.</summary>
        internal abstract void RenderFrame();
        internal abstract void RenderCamera(Camera camera);
        internal abstract void Execute(CommandBuffer buffer);
        internal abstract void ReadPixels(RenderTexture source, int x, int y, int width, int height, Color[] destination);

        /// <summary>Uploads now and frees the CPU pixels.</summary>
        internal abstract void UploadAndForget(Texture texture);
        internal abstract void Upload(Mesh mesh);
        internal abstract void CreateTarget(RenderTexture target);
        internal abstract void GenerateMips(RenderTexture target);
        internal abstract IntPtr NativeTexture(Texture texture);
        internal abstract void Release(Texture texture);
        internal abstract void Release(Mesh mesh);
        internal abstract void Release(Material material);
        internal abstract void Release(Renderer renderer);
        internal virtual void Warmup() { }
        internal virtual void Flush() { }
    }
}
