using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>
    /// The rings raindrops make on standing water and the runs they make down walls, drawn once per frame into one tile that every wet surface shares (PsWet reads it). A metre of water holds about as
    /// many rings as the rain rate asks for. Costs nothing while it is dry.
    /// </summary>
    public sealed class RainRings : IFramePass, IDisposable
    {
        const int Size = 256;
        /// <summary>rg slope of the water, b mean square of the slope (still right after shrinking, so distant water turns rough instead of flat), a how much water runs down a wall here.</summary>
        static readonly int Tex = Shader.PropertyToID("_PsRainRingTex"), Params = Shader.PropertyToID("_PsRainRingParams");
        RenderTexture _tile; Material _material; Texture2D _flat; float _rate; double _time; bool _drawn;

        public string Name => "Rain rings"; public FramePassEvent Event => FramePassEvent.Prepare; public int Order => 20;

        public RainRings()
        {
            Shader s = Shader.Find("Hidden/PrairieStatic/PostRings"); if (s != null) _material = new Material(s) { hideFlags = HideFlags.DontSave }; else Debug.LogError("Shader Hidden/PrairieStatic/PostRings is missing; rain will leave water flat.");
            _tile = new RenderTexture(new RenderTextureDescriptor(Size, Size, RenderTextureFormat.ARGBHalf, 0) { useMipMap = true, autoGenerateMips = false, sRGB = false }) { name = "Rain rings", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat, anisoLevel = 2, hideFlags = HideFlags.DontSave }; _tile.Create();
            _flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "Still water", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave }; _flat.SetPixels32(new Color32[16]); _flat.Apply(false, true); Shader.SetGlobalTexture(Tex, _flat); Shader.SetGlobalVector(Params, Vector4.zero);
        }

        /// <summary>mm/h at the camera, and the time to draw.</summary>
        public void Set(float rate, double time) { _rate = rate; _time = time; }

        public bool Prepare(Camera camera, int width, int height)
        {
            bool wanted = _material != null && _rate > 0.05f; if (wanted || !_drawn) return wanted; _drawn = false; Shader.SetGlobalTexture(Tex, _flat); Shader.SetGlobalVector(Params, Vector4.zero); return false;
        }

        public void Render(CommandBuffer cmd, Camera camera, in FrameTargets targets)
        {
            // x share of the ring slots in use, y seconds, z how steep the rings are, w 1 = the tile is live. Rings last about half a second, so 64 slots of four sizes per square metre are full at some 60 mm/h.
            float full = 1f - Mathf.Exp(-_rate / 22f); cmd.SetGlobalVector(Params, new Vector4(full, (float)(_time % 600.0), 0.35f + 0.25f * full, 1f));
            cmd.SetRenderTarget(_tile, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store); cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3); cmd.GenerateMips(_tile); cmd.SetGlobalTexture(Tex, _tile); _drawn = true;
        }

        public void Dispose() { if (_tile != null) { _tile.Release(); Object.Destroy(_tile); } if (_material != null) Object.Destroy(_material); if (_flat != null) Object.Destroy(_flat); _tile = null; _material = null; _flat = null; }
    }
}
