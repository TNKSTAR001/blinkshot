using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// A rectangle in canvas units with the origin at the top left and y down. Layouts are written by cutting pieces off a page, so nothing needs a
    /// layout group and a whole screen can be rebuilt for another size in one pass.
    /// </summary>
    public struct Area
    {
        public float X, Y, W, H;
        public Area(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float Right => X + W;
        public float Bottom => Y + H;
        public float MidX => X + W * 0.5f;
        public float MidY => Y + H * 0.5f;
        public bool Contains(float x, float y) => x >= X && y >= Y && x < X + W && y < Y + H;

        public Area CutTop(float h) { h = Mathf.Min(h, H); var a = new Area(X, Y, W, h); Y += h; H -= h; return a; }
        public Area CutBottom(float h) { h = Mathf.Min(h, H); H -= h; return new Area(X, Y + H, W, h); }
        public Area CutLeft(float w) { w = Mathf.Min(w, W); var a = new Area(X, Y, w, H); X += w; W -= w; return a; }
        public Area CutRight(float w) { w = Mathf.Min(w, W); W -= w; return new Area(X + W, Y, w, H); }
        public Area Inset(float all) => Inset(all, all, all, all);
        public Area Inset(float x, float y) => Inset(x, y, x, y);
        public Area Inset(float left, float top, float right, float bottom) => new Area(X + left, Y + top, Mathf.Max(0f, W - left - right), Mathf.Max(0f, H - top - bottom));
        public Area Grow(float all) => new Area(X - all, Y - all, W + 2f * all, H + 2f * all);
        /// <summary>The i-th of n equal columns with a gap between them.</summary>
        public Area Column(int i, int n, float gap) { float w = (W - gap * (n - 1)) / n; return new Area(X + i * (w + gap), Y, w, H); }
        public Area Row(int i, int n, float gap) { float h = (H - gap * (n - 1)) / n; return new Area(X, Y + i * (h + gap), W, h); }
        /// <summary>Same place seen in a mirror standing at the middle of the given width.</summary>
        public Area Mirror(float width) => new Area(width - X - W, Y, W, H);
        /// <summary>Distance from a point to the rectangle, 0 inside.</summary>
        public float Distance(float x, float y)
        {
            float dx = Mathf.Max(Mathf.Max(X - x, x - (X + W)), 0f), dy = Mathf.Max(Mathf.Max(Y - y, y - (Y + H)), 0f); return Mathf.Sqrt(dx * dx + dy * dy);
        }
        public static Area Centered(float cx, float cy, float w, float h) => new Area(cx - w * 0.5f, cy - h * 0.5f, w, h);
    }
}
