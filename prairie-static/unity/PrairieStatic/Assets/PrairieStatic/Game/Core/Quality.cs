using UnityEngine;

namespace PrairieStatic.Game
{
    public enum QualityLevel : byte { Low, Medium, High, Ultra }

    /// <summary>
    /// How expensively the same world is drawn. Nothing here may change what a player can detect: storm silhouette, visibility through
    /// rain, funnel and debris visibility, tracks and damage are identical at every level.
    /// </summary>
    public sealed class Quality
    {
        public QualityLevel Level;
        /// <summary>Internal 3D resolution relative to the display, before dynamic scaling, and the floor dynamic scaling may reach.</summary>
        public float RenderScale, MinRenderScale;
        /// <summary>Cloud target size divisor, march steps through the storm, steps toward the sun, and frames of temporal accumulation.</summary>
        public int StormDivisor, StormSteps, StormLightSteps, StormHistory;
        public int ShadowSize, ShadowCascades; public float ShadowDistance;
        /// <summary>Real stalks and grass blades out to here, cards out to the second distance, density multiplier.</summary>
        public float CropNear, CropMid, VegetationDensity;
        public float TreeLod0, TreeLod1, PropDistance, StructureDetailDistance;
        public int LocalLights, RainStreaks, Particles, DebrisDrawn;
        public bool SoftParticles, Bloom, PlanarPuddles;
        public int TextureLimit;

        public static Quality For(QualityLevel level) => level switch
        {
            QualityLevel.Low => new Quality
            {
                Level = level, RenderScale = 0.62f, MinRenderScale = 0.5f, StormDivisor = 4, StormSteps = 40, StormLightSteps = 3, StormHistory = 16, ShadowSize = 1024, ShadowCascades = 2, ShadowDistance = 90f,
                CropNear = 14f, CropMid = 70f, VegetationDensity = 0.45f, TreeLod0 = 30f, TreeLod1 = 120f, PropDistance = 260f, StructureDetailDistance = 120f, LocalLights = 6, RainStreaks = 1200, Particles = 1200,
                DebrisDrawn = 120, SoftParticles = false, Bloom = true, PlanarPuddles = false, TextureLimit = 1
            },
            QualityLevel.Medium => new Quality
            {
                Level = level, RenderScale = 0.72f, MinRenderScale = 0.55f, StormDivisor = 4, StormSteps = 56, StormLightSteps = 4, StormHistory = 12, ShadowSize = 1536, ShadowCascades = 3, ShadowDistance = 130f,
                CropNear = 20f, CropMid = 110f, VegetationDensity = 0.7f, TreeLod0 = 45f, TreeLod1 = 180f, PropDistance = 400f, StructureDetailDistance = 180f, LocalLights = 8, RainStreaks = 2400, Particles = 2500,
                DebrisDrawn = 220, SoftParticles = true, Bloom = true, PlanarPuddles = false, TextureLimit = 0
            },
            QualityLevel.Ultra => new Quality
            {
                Level = level, RenderScale = 1f, MinRenderScale = 0.7f, StormDivisor = 2, StormSteps = 96, StormLightSteps = 6, StormHistory = 8, ShadowSize = 2048, ShadowCascades = 4, ShadowDistance = 240f,
                CropNear = 38f, CropMid = 220f, VegetationDensity = 1.25f, TreeLod0 = 90f, TreeLod1 = 320f, PropDistance = 900f, StructureDetailDistance = 400f, LocalLights = 16, RainStreaks = 6000, Particles = 7000,
                DebrisDrawn = 400, SoftParticles = true, Bloom = true, PlanarPuddles = true, TextureLimit = 0
            },
            _ => new Quality
            {
                Level = QualityLevel.High, RenderScale = 0.85f, MinRenderScale = 0.6f, StormDivisor = 3, StormSteps = 72, StormLightSteps = 5, StormHistory = 10, ShadowSize = 2048, ShadowCascades = 3, ShadowDistance = 180f,
                CropNear = 28f, CropMid = 160f, VegetationDensity = 1f, TreeLod0 = 65f, TreeLod1 = 240f, PropDistance = 600f, StructureDetailDistance = 260f, LocalLights = 12, RainStreaks = 4000, Particles = 4500,
                DebrisDrawn = 320, SoftParticles = true, Bloom = true, PlanarPuddles = false, TextureLimit = 0
            }
        };
    }
}
