using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>
    /// The previous picture of the player's camera, a quarter as large and with distances. Wet ground looks into it for what stands on it and for the storm above, and it knows where things
    /// stand so close together that little sky gets in between. One frame old is good enough: every point asks where it was then. Shader side: Include/SurfaceNear.hlsl.
    /// </summary>
    public sealed class NearField : IDisposable
    {
        static readonly int Source = Id("_PostSource"), Texel = Id("_PostTexel"), Lens = Id("_NearLens"), Clip = Id("_NearClip"), Rough = Id("_PsNearRough"),
            MatrixId = Id("_PsNearMatrix"), Params = Id("_PsNearParams"), Size = Id("_PsNearTexel"), Picture = Id("_PsNearTex"), Shade = Id("_PsNearShadeTex");
        static int Id(string n) => Shader.PropertyToID(n);

        /// <summary>The camera it follows; every other camera draws without.</summary>
        public Camera Main;
        /// <summary>Steps of a mirrored ray, 0 = contact shade only.</summary>
        public int Steps = 8;
        /// <summary>How far round a point it looks for neighbours, metres.</summary>
        public float Radius = 1.1f;

        readonly Material _material; readonly RenderTextureFormat _wide, _pair; readonly Binder _bind; readonly Keeper _keep; RenderTexture _picture, _shade; Matrix4x4 _matrix; Vector4 _params; Vector3 _position, _forward; bool _valid;

        public NearField()
        {
            Shader s = Shader.Find("Hidden/PrairieStatic/PostNear"); if (s != null) _material = new Material(s) { name = "PostNear", hideFlags = HideFlags.DontSave }; else Debug.LogError("Shader Hidden/PrairieStatic/PostNear is missing; wet ground will mirror only the sky.");
            _wide = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat; _pair = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf) ? RenderTextureFormat.RGHalf : _wide;
            _bind = new Binder(this); _keep = new Keeper(this); FramePasses.Register(_bind); FramePasses.Register(_keep); Shader.SetGlobalVector(Params, Vector4.zero); Shader.SetGlobalTexture(Picture, Texture2D.blackTexture); Shader.SetGlobalTexture(Shade, Texture2D.whiteTexture);
        }
        public void Dispose()
        {
            FramePasses.Unregister(_bind); FramePasses.Unregister(_keep); Shader.SetGlobalVector(Params, Vector4.zero); Shader.SetGlobalTexture(Picture, Texture2D.blackTexture); Shader.SetGlobalTexture(Shade, Texture2D.whiteTexture);
            Free(ref _picture); Free(ref _shade); if (_material != null) Object.Destroy(_material);
        }
        static void Free(ref RenderTexture t) { if (t == null) return; t.Release(); Object.Destroy(t); t = null; }

        /// <summary>Forget the previous picture, after a cut.</summary>
        public void Cut() => _valid = false;

        void Bind(CommandBuffer cmd, Camera camera)
        {
            bool on = _valid && camera == Main && _picture != null; if (on) { Transform t = camera.transform; float moved = (t.position - _position).sqrMagnitude; if (moved > 100f || Vector3.Dot(t.forward, _forward) < 0.6f) on = false; else _params.w = moved > 0.0016f ? 1f : 0f; }
            _params.y = Steps; cmd.SetGlobalVector(Params, on ? _params : Vector4.zero); if (!on) return;
            cmd.SetGlobalMatrix(MatrixId, _matrix); cmd.SetGlobalTexture(Picture, _picture); cmd.SetGlobalTexture(Shade, _shade); cmd.SetGlobalVector(Size, new Vector4(1f / _picture.width, 1f / _picture.height, _picture.width, _picture.height));
        }

        void Keep(CommandBuffer cmd, Camera camera, in FrameTargets t)
        {
            int w = Mathf.Clamp((t.OutputWidth > 0 ? t.OutputWidth : t.Width) / 4, 16, 640), h = Mathf.Max(8, Mathf.RoundToInt(w * (t.Height / (float)Mathf.Max(1, t.Width))));
            if (_picture == null || Mathf.Abs(_picture.width - w) > 2 || Mathf.Abs(_picture.height - h) > 2)
            {
                Free(ref _picture); Free(ref _shade); _picture = new RenderTexture(new RenderTextureDescriptor(w, h, _wide, 0) { sRGB = false, useMipMap = true, autoGenerateMips = false, msaaSamples = 1 }) { name = "Previous picture", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; _picture.Create();
                _shade = new RenderTexture(new RenderTextureDescriptor(w, h, _pair, 0) { sRGB = false, useMipMap = false, autoGenerateMips = false, msaaSamples = 1 }) { name = "Contact shade", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave }; _shade.Create();
            }
            w = _picture.width; h = _picture.height; Matrix4x4 p = camera.projectionMatrix; float high = 1f / Mathf.Max(p.m11, 1e-4f), texels = h * 0.5f / high;
            cmd.SetGlobalVector(Lens, new Vector4(1f / Mathf.Max(p.m00, 1e-4f), high, texels, Radius)); cmd.SetGlobalVector(Clip, new Vector4(1f / camera.nearClipPlane, 1f / camera.farClipPlane));
            Draw(cmd, 0, t.Color, t.Width, t.Height, _picture); cmd.GenerateMips(_picture);
            cmd.GetTemporaryRT(Rough, new RenderTextureDescriptor(w, h, _pair, 0) { sRGB = false, useMipMap = false, autoGenerateMips = false, msaaSamples = 1 }, FilterMode.Point);
            Draw(cmd, 1, _picture, w, h, Rough); Draw(cmd, 2, Rough, w, h, _shade); cmd.ReleaseTemporaryRT(Rough);
            Transform at = camera.transform; _matrix = p * camera.worldToCameraMatrix; _position = at.position; _forward = at.forward; _params = new Vector4(1f, Steps, texels, 0f); _valid = true;
        }
        void Draw(CommandBuffer cmd, int pass, RenderTargetIdentifier source, int w, int h, RenderTargetIdentifier target)
        {
            cmd.SetGlobalTexture(Source, source); cmd.SetGlobalVector(Texel, new Vector4(1f / w, 1f / h, w, h)); cmd.SetRenderTarget(target, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store); cmd.DrawProcedural(Matrix4x4.identity, _material, pass, MeshTopology.Triangles, 3);
        }

        sealed class Binder : IFramePass
        {
            readonly NearField _o; public Binder(NearField o) { _o = o; }
            public string Name => "Bind previous picture"; public FramePassEvent Event => FramePassEvent.Prepare; public int Order => -50;
            public bool Prepare(Camera camera, int width, int height) => true;
            public void Render(CommandBuffer cmd, Camera camera, in FrameTargets targets) => _o.Bind(cmd, camera);
        }
        sealed class Keeper : IFramePass
        {
            readonly NearField _o; public Keeper(NearField o) { _o = o; }
            public string Name => "Keep picture"; public FramePassEvent Event => FramePassEvent.AfterTransparent; public int Order => 1000;
            public bool Prepare(Camera camera, int width, int height) => camera == _o.Main && _o._material != null && width > 32 && height > 32;
            public void Render(CommandBuffer cmd, Camera camera, in FrameTargets targets) => _o.Keep(cmd, camera, targets);
        }
    }
}
