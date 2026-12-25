using PrairieStatic.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// Before the frame: brings the memory of every wet pane up to date. After the opaque scene: puts the picture into the round map all drops look through (GlassWaterScene.shader). Both only while the
    /// camera is behind wet, dirty or broken glass.
    /// </summary>
    sealed class GlassScenePass : IFramePass
    {
        static readonly int SceneTex = Shader.PropertyToID("_PsGlassSceneTex"), Source = Shader.PropertyToID("_GlassSource"), Map = Shader.PropertyToID("_GlassMap"), Lens = Shader.PropertyToID("_GlassLens"), Right = Shader.PropertyToID("_GlassRight"), Up = Shader.PropertyToID("_GlassUp"), Forward = Shader.PropertyToID("_GlassForward");
        /// <summary>Scale of the projection: the map reaches 80 degrees to the sides and 62 up and down.</summary>
        static readonly Vector2 Reach = new Vector2(0.5f / 0.839f, 0.5f / 0.601f);
        readonly GlassPane[] _panes; readonly Camera _main; Material _map; RenderTexture _scene; readonly bool _ready;

        /// <summary>Set each frame: whether any pane needs the picture.</summary>
        public bool Wanted; public string Name => "Glass"; public FramePassEvent Event => FramePassEvent.AfterOpaque; public int Order => 900;
        public Texture Picture => _scene;

        public GlassScenePass(Camera main, GlassPane[] panes, int width)
        {
            _main = main; _panes = panes; Shader s = Shader.Find("Hidden/PrairieStatic/GlassWaterScene"); if (s == null) { Debug.LogError("Shader Hidden/PrairieStatic/GlassWaterScene is missing; wet glass will not bend the view."); return; }
            _map = new Material(s) { hideFlags = HideFlags.DontSave }; _scene = new RenderTexture(new RenderTextureDescriptor(width, width / 2, RenderTextureFormat.ARGBHalf, 0) { useMipMap = true, autoGenerateMips = false, sRGB = false }) { name = "Scene in drops", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            _scene.Create(); Shader.SetGlobalTexture(SceneTex, _scene); Shader.SetGlobalVector(Map, new Vector4(Reach.x, Reach.y, 1.1f, 0f)); _ready = true;
        }

        public bool Prepare(Camera camera, int width, int height) => _ready && Wanted && camera == _main;

        public void Render(CommandBuffer cmd, Camera camera, in FrameTargets t)
        {
            for (int i = 0; i < _panes.Length; i++) _panes[i].Draw(cmd);
            Transform c = camera.transform; Vector3 r = c.right, u = c.up, f = c.forward; float tall = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad), wide = tall * t.Width / Mathf.Max(1, t.Height);
            cmd.SetGlobalVector(Lens, new Vector4(wide, tall, 1f / Mathf.Max(1, t.Width), 1f / Mathf.Max(1, t.Height))); cmd.SetGlobalVector(Right, r); cmd.SetGlobalVector(Up, u); cmd.SetGlobalVector(Forward, f); cmd.SetGlobalTexture(Source, t.Color);
            cmd.SetRenderTarget(_scene, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store); cmd.DrawProcedural(Matrix4x4.identity, _map, 0, MeshTopology.Triangles, 3); cmd.GenerateMips(_scene); cmd.SetGlobalTexture(SceneTex, _scene);
        }

        public void Dispose() { if (_scene != null) { _scene.Release(); Object.Destroy(_scene); } if (_map != null) Object.Destroy(_map); _scene = null; _map = null; }
    }
}
