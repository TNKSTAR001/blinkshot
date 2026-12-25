using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// How big things are on this screen. The canvas is about 740 units high on a phone whatever its pixels, which makes one unit 0.55 dp:
    /// layouts are written for 1600 x 740 and stretch sideways. Taller screens get more units instead of bigger buttons.
    /// </summary>
    public sealed class Metrics
    {
        public const float RefHeight = 740f, MinWidth = 1280f, UnitsPerDp = 1.8f;

        public int PixelWidth, PixelHeight;
        /// <summary>Pixels per canvas unit.</summary>
        public float Scale = 1f;
        public float Width = 1600f, Height = RefHeight;
        /// <summary>Clear of cutouts, rounded corners and gesture bars, in units from the top left.</summary>
        public Area Safe = new Area(0f, 0f, 1600f, RefHeight);
        public float TextScale = 1f, ControlScale = 1f;
        public bool Mirrored;
        /// <summary>48 dp in units: nothing that can be touched is smaller.</summary>
        public float Touch = 88f;
        public float Pixel => 1f / Scale;
        /// <summary>16:9 and narrower: side panels give up width first.</summary>
        public bool Compact => Width < 1430f;
        /// <summary>Large text: rows wrap and strips drop their least important reading.</summary>
        public bool LargeText => TextScale > 1.21f;
        public bool Tall => Height > 860f;

        /// <summary>Lab and tests: pretend the display has this density. 0 asks the device.</summary>
        public static float DpiOverride;

        /// <summary>Reads the display and the settings. True when anything a layout depends on has changed.</summary>
        public bool Refresh(GameSettings s, IPlatformInfo info)
        {
            int pw = Mathf.Max(1, Screen.width), ph = Mathf.Max(1, Screen.height); Rect safe = info != null ? info.SafeArea : new Rect(0f, 0f, pw, ph);
            float dpi = DpiOverride > 0f ? DpiOverride : Screen.dpi, perDp = dpi >= 100f && dpi <= 900f ? dpi / 160f : ph / RefHeight * UnitsPerDp;
            float high = Mathf.Clamp(ph / perDp * UnitsPerDp, 640f, 1000f); if (high > 690f && high < 800f) high = RefHeight;
            float scale = Mathf.Min(ph / high, pw / MinWidth);
            float w = pw / scale, h = ph / scale, touch = Mathf.Clamp(48f * perDp / scale, 84f, 112f);
            if (safe.width < pw * 0.5f || safe.height < ph * 0.5f) safe = new Rect(0f, 0f, pw, ph);   // some devices report nonsense while rotating
            // Fingers wrap round the short edges and the corners are round: keep a little clear even without a cutout.
            float edge = 20f, left = Mathf.Max(edge, safe.xMin / scale), right = Mathf.Max(edge, (pw - safe.xMax) / scale), top = Mathf.Max(0f, (ph - safe.yMax) / scale), bottom = Mathf.Max(12f, safe.yMin / scale);
            var area = new Area(left, top, w - left - right, h - top - bottom);
            bool same = pw == PixelWidth && ph == PixelHeight && Mathf.Approximately(scale, Scale) && Near(area, Safe) && Mathf.Approximately(TextScale, s.TextScale) && Mathf.Approximately(ControlScale, s.ControlScale)
                && Mirrored == s.LeftHanded && Mathf.Approximately(Touch, touch);
            if (same) return false;
            PixelWidth = pw; PixelHeight = ph; Scale = scale; Width = w; Height = h; Safe = area; TextScale = s.TextScale; ControlScale = s.ControlScale; Mirrored = s.LeftHanded; Touch = touch; return true;
        }

        static bool Near(in Area a, in Area b) => Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Y - b.Y) + Mathf.Abs(a.W - b.W) + Mathf.Abs(a.H - b.H) < 0.5f;

        /// <summary>Nearest whole pixel, in units.</summary>
        public float Snap(float units) => Mathf.Round(units * Scale) / Scale;
        /// <summary>Text size after the reader's own scale.</summary>
        public float Text(float size) => size * TextScale;
        /// <summary>For strips and dials that cannot grow with the text all the way: follows it to a limit.</summary>
        public float TextUpTo(float size, float limit) => size * Mathf.Min(TextScale, limit);
    }
}
