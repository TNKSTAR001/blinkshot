using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>How the picture of one camera is finished. FrameLighting keeps the player's; a stage, a mirror or a photo camera may register its own, otherwise it gets the player's look with its own exposure.</summary>
    public sealed class PictureLook
    {
        public ExposurePlan Exposure = ExposurePlan.Outdoors;
        /// <summary>Share of strong light that spreads over the picture, and the displayed level above which light counts as strong.</summary>
        public float Bloom = 0.035f, BloomFrom = 1.8f;
        /// <summary>Slope through middle grey, colour strength of the middle and dark parts, and colour strength left in light far beyond white.</summary>
        public float Contrast = 1.2f, Color = 1.08f, HighlightColor = 0.5f;
        /// <summary>Darkening of the far corners. Never above 0.05.</summary>
        public float Corners = 0.04f;
        public float Sharpen = 0.35f;
        /// <summary>Strength of the lens layer, 0 ignores it.</summary>
        public float Lens = 1f;
        /// <summary>Hand the camera's alpha on, for a picture that is laid over a page.</summary>
        public bool KeepAlpha;
        /// <summary>The picture is mostly covered: leave out what nobody would see.</summary>
        public bool Plain;
    }

    /// <summary>Looks by camera.</summary>
    public static class PictureLooks
    {
        static readonly Dictionary<Camera, PictureLook> Looks = new Dictionary<Camera, PictureLook>();
        public static void Set(Camera camera, PictureLook look) { if (camera == null) return; if (look == null) Looks.Remove(camera); else Looks[camera] = look; }
        public static PictureLook Get(Camera camera) => camera != null && Looks.TryGetValue(camera, out PictureLook l) ? l : null;
    }

    /// <summary>
    /// Water and dirt on the front of the lens. Whoever draws them (Effects) sets Texture every frame it is in use and clears it afterwards; the finish pass looks through it.
    /// Texture: rg how far the view is bent, 0.5 = not at all, +-0.5 = 18 per cent of the picture's height; b how much the water blurs, 0..1; a how much light it holds back, 0..1.
    /// Any size, linear, clamped; about a quarter of the display is plenty.
    /// </summary>
    public static class LensLayer
    {
        public static Texture Texture; public static float Strength = 1f;
        public static void Clear() { Texture = null; Strength = 1f; }
    }
}
