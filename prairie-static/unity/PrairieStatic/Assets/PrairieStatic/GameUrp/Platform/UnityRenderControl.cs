using PrairieStatic.Game.Platform;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// Applies the game's quality levels to Unity and changes the 3D resolution while the game runs. Each level is a Unity quality level of the
    /// same name with its own pipeline asset, so everything except the render scale is fixed in the project and visible in the inspector.
    /// </summary>
    public sealed class UnityRenderControl : IRenderControl
    {
        const float MinScale = 0.3f, MaxScale = 1f, SmallestStep = 0.01f;

        readonly int _startLevel = QualitySettings.GetQualityLevel();
        UniversalRenderPipelineAsset _asset; float _assetScale;

        public void Apply(Quality quality)
        {
            RestoreScale(); if (QualitySettings.GetQualityLevel() != (int)quality.Level) QualitySettings.SetQualityLevel((int)quality.Level, true);
            RenderScale = quality.RenderScale;
        }

        public float RenderScale
        {
            get => Asset != null ? _asset.renderScale : 1f;
            set { float scale = Mathf.Clamp(value, MinScale, MaxScale); if (Asset != null && Mathf.Abs(_asset.renderScale - scale) >= SmallestStep) _asset.renderScale = scale; }
        }

        public float GpuMilliseconds => FrameTimes.GpuMilliseconds;

        UniversalRenderPipelineAsset Asset
        {
            get
            {
                var current = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (current != _asset) { RestoreScale(); _asset = current; if (_asset != null) _assetScale = _asset.renderScale; }
                return _asset;
            }
        }

        void RestoreScale() { if (_asset != null) _asset.renderScale = _assetScale; _asset = null; }

        /// <summary>In the editor both the asset and the active level outlive play mode, so they go back to what they were.</summary>
        internal void Restore()
        {
            RestoreScale();
#if UNITY_EDITOR
            if (QualitySettings.GetQualityLevel() != _startLevel) QualitySettings.SetQualityLevel(_startLevel, false);
#endif
        }
    }
}
