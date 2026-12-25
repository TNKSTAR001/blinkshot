using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Movable groups of touch controls.</summary>
    public enum ControlGroup : byte { Wheel, Pedals, Switches, Gearbox, Actions, Tabs, Moves, Count }

    /// <summary>
    /// Where the touch controls sit. The default place, the player's own offset, the size setting and the left-handed mirror all come together here, so the game and the layout editor
    /// can never disagree.
    /// </summary>
    public sealed class PlayLayout
    {
        public static readonly string[] Ids = { "wheel", "pedals", "switches", "gearbox", "actions", "tabs", "moves" };
        public static readonly string[] Names = { "Steering", "Pedals", "Lights and wipers", "Hand brake and gear", "View, camera, action", "Tablet buttons", "Sprint, crouch, brace" };
        readonly Area[] _at = new Area[(int)ControlGroup.Count], _home = new Area[(int)ControlGroup.Count];
        /// <summary>Size factor in use: the setting, held back when the screen is too narrow for it.</summary>
        public float Scale { get; private set; }
        /// <summary>Side of a square button, units.</summary>
        public float Key { get; private set; }
        public float StripHeight { get; private set; }
        public float Gap => 10f;
        /// <summary>Radius of the steering ring, and where its middle is inside the wheel group. The foot of the ring runs off the screen.</summary>
        public float Ring { get; private set; }
        public Area Stick { get; private set; }
        public Area Tablet { get; private set; }
        /// <summary>Column under the strip for notices and the decision card.</summary>
        public Area Slips { get; private set; }
        public bool Mirrored { get; private set; }
        float _width;

        public Area this[ControlGroup g] => _at[(int)g];
        public Area Home(ControlGroup g) => _home[(int)g];

        public void Compute(Metrics m, GameSettings s)
        {
            Area safe = m.Safe; float H = m.Height; Mirrored = m.Mirrored; _width = m.Width; StripHeight = m.Safe.Y + (m.LargeText ? 78f : 66f); float actions = m.Compact ? 392f : 470f, want = m.ControlScale * (m.Compact ? 0.88f : 1f);
            Scale = Mathf.Clamp(Mathf.Min(want, (safe.W - actions - 70f) / 830f), 0.62f, 1.5f); Key = Mathf.Max(m.Touch, 86f * Mathf.Lerp(1f, Scale, 0.5f)); Ring = 186f * Scale; float g = Gap, foot = H - Mathf.Max(12f, H - safe.Bottom), x = safe.X, r = safe.Right;
            // Everything is laid out for the right hand first and mirrored at the end, so offsets mean the same thing in both.
            if (m.Mirrored) { x = m.Width - safe.Right; r = m.Width - safe.X; }
            float ringTall = Ring + 104f * Scale, top = StripHeight + 14f; Home(ControlGroup.Wheel, x, H - ringTall - 26f, Ring * 2f, ringTall + 26f); float wheelRight = x + Ring * 2f; Home(ControlGroup.Switches, wheelRight + 16f, foot - Key * 2f - g, Key, Key * 2f + g);
            float tab = Mathf.Max(m.Touch, 80f), tabsBottom = top + tab * 5f, pw = 122f * Scale, pedals = pw * 2f + 16f, ph = Mathf.Min(234f * Scale, foot - tabsBottom - 12f); Home(ControlGroup.Pedals, r - pedals, foot - ph, pedals, ph); Home(ControlGroup.Gearbox, r - pedals - 16f - Key, foot - Key * 2f - g, Key, Key * 2f + g); Home(ControlGroup.Tabs, r - Key, top, Key, tab * 5f);
            float moves = Key * 2f + g; Home(ControlGroup.Moves, r - moves, foot - moves, moves, moves); float left = wheelRight + 16f + Key + 16f, right = r - pedals - 16f - Key - 16f, w = Mathf.Min(right - left, Key * 2f + g * 2f + 300f); Home(ControlGroup.Actions, (left + right - w) * 0.5f, foot - Key, w, Key);
            Area usable = m.Mirrored ? safe.Mirror(m.Width) : safe;
            for (int i = 0; i < _at.Length; i++)
            {
                Area a = _home[i]; if (s.ControlOffsets.TryGetValue(Ids[i], out Vector2 o)) { a.X = Mathf.Clamp(a.X + o.x, usable.X, Mathf.Max(usable.X, usable.Right - a.W)); a.Y = Mathf.Clamp(a.Y + o.y, StripHeight + 4f, Mathf.Max(StripHeight + 4f, H - a.H)); }
                _at[i] = m.Mirrored ? a.Mirror(m.Width) : a; if (m.Mirrored) _home[i] = _home[i].Mirror(m.Width);
            }
            float tw = m.Compact ? 452f : m.LargeText ? 560f : 520f; Area tabs = this[ControlGroup.Tabs]; float space = foot - ph - top - 14f; Tablet = new Area(Mirrored ? tabs.Right + 8f : tabs.X - 8f - tw, top, tw, Mathf.Max(space, tabs.H)); Slips = new Area(Mirrored ? safe.Right - 430f : safe.X, top, 430f, H - ringTall - 40f - top);
            float half = m.Width * 0.42f; Stick = new Area(Mirrored ? m.Width - half : 0f, StripHeight + 120f, half, H - StripHeight - 120f);
        }
        void Home(ControlGroup g, float x, float y, float w, float h) => _home[(int)g] = new Area(x, y, w, h);

        /// <summary>Stores a new place for a group as the offset from its home, unmirrored.</summary>
        public static void Move(GameSettings s, ControlGroup g, Vector2 offset) { if (offset.sqrMagnitude < 4f) s.ControlOffsets.Remove(Ids[(int)g]); else s.ControlOffsets[Ids[(int)g]] = offset; }
        public static Vector2 OffsetOf(GameSettings s, ControlGroup g) => s.ControlOffsets.TryGetValue(Ids[(int)g], out Vector2 o) ? o : Vector2.zero;
    }
}
