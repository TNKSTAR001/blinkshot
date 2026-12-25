using PrairieStatic.Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// Puts every pass registered in FramePasses into the URP frame. Only game cameras get them: the scene view and previews have no storm to
    /// draw, and their frames must not mix with the game camera's temporal history.
    /// </summary>
    [DisallowMultipleRendererFeature("Prairie Static Frame")]
    public sealed class PsRendererFeature : ScriptableRendererFeature
    {
        PsFramePass[] _stages;

        public override void Create()
        {
            name = "Prairie Static Frame";
            _stages = new[]
            {
                new PsFramePass(FramePassEvent.Prepare, RenderPassEvent.BeforeRenderingShadows),
                new PsFramePass(FramePassEvent.AfterOpaque, RenderPassEvent.AfterRenderingOpaques),
                new PsFramePass(FramePassEvent.AfterTransparent, RenderPassEvent.AfterRenderingTransparents),
                new PsFramePass(FramePassEvent.Finish, RenderPassEvent.AfterRenderingPostProcessing)
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            ref CameraData camera = ref renderingData.cameraData;
            if (camera.cameraType != CameraType.Game || camera.renderType != CameraRenderType.Base) return;
            foreach (PsFramePass stage in _stages) if (stage.HasWork) renderer.EnqueuePass(stage);
        }
    }
}
