using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>A finger on the glass, in canvas units from the top left.</summary>
    public sealed class Finger
    {
        public int Id = -1; public Vector2 At, Start, Delta; public float Since, Travel; public Control Owner; public bool Fresh, Ghost; public float GhostFor; public Vector2 Velocity;
        /// <summary>Position inside an element.</summary>
        public Vector2 In(Element e) => new Vector2(At.x - e.AbsX, At.y - e.AbsY);
    }

    /// <summary>Anything that reacts to a finger or to the pad. A finger belongs to the control it landed on until it lifts, so three thumbs can do three things.</summary>
    public abstract class Control : Element
    {
        bool _enabled = true;
        /// <summary>Extra reach round the visible shape. Filled in by default so that no target is smaller than 48 dp.</summary>
        public float Margin = -1f;
        public bool Touchable = true;
        /// <summary>Fills a large area behind other controls.</summary>
        public bool Backdrop;
        /// <summary>Held controls (wheel, pedals, stick) survive a wet thumb losing contact for a moment.</summary>
        public bool Sticky;
        protected Control(Element parent, string name) : base(parent, name) { }

        public bool Enabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; if (!value) Kit.Pointers.Forget(this); EnabledChanged(); } }
        protected virtual void EnabledChanged() { }

        public virtual bool Hit(float x, float y) => x >= 0f && y >= 0f && x < W && y < H;
        /// <summary>Distance to the shape when the point is within the finger margin, else -1.</summary>
        public virtual float Reach(float x, float y)
        {
            float mx = Margin >= 0f ? Margin : Mathf.Max(0f, (Kit.M.Touch - W) * 0.5f), my = Margin >= 0f ? Margin : Mathf.Max(0f, (Kit.M.Touch - H) * 0.5f);
            if (x < -mx || y < -my || x > W + mx || y > H + my) return -1f; return Inner.Distance(x, y);
        }
        /// <summary>True while the control wants sideways (or up and down) movement for itself, so a list does not take the finger.</summary>
        public virtual bool HoldsHorizontal => false;
        public virtual bool HoldsVertical => false;

        public virtual void Down(Finger f) { }
        public virtual void Move(Finger f) { }
        /// <summary>The finger lifted.</summary>
        public virtual void Up(Finger f) { }
        /// <summary>The finger was taken away: a call came in, a list started to scroll, the page closed. Let go and do nothing.</summary>
        public virtual void Lost(Finger f) { }

        // ---- pad
        public virtual bool Focusable => Enabled && Touchable;
        public virtual void Confirm() { }
        /// <summary>Direction pressed while focused. True when the control used it.</summary>
        public virtual bool Nudge(int dx, int dy) => false;
        /// <summary>Where the focus marks go, in the control's own coordinates.</summary>
        public virtual Area FocusArea => Inner;
    }
}
