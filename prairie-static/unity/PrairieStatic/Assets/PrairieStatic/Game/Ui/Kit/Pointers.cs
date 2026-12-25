using System.Collections.Generic;
using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Hands every finger to the control it landed on and keeps it there. Works straight from the platform's touch list, so steering, braking and looking
    /// at the same time is the normal case, and a scripted list of touches tests exactly what a thumb would do.
    /// </summary>
    public sealed class Pointers
    {
        /// <summary>Units a finger may wander before a press inside a list turns into scrolling.</summary>
        public const float Slop = 14f;
        /// <summary>A wet thumb skips. A held control waits this long, and this far, for the finger to come back before it lets go.</summary>
        const float SkipSeconds = 0.09f, SkipReach = 90f;

        readonly UiKit _kit; readonly Finger[] _fingers = new Finger[12]; readonly List<Element> _layers = new List<Element>();
        public Pointers(UiKit kit) { _kit = kit; for (int i = 0; i < _fingers.Length; i++) _fingers[i] = new Finger(); }

        /// <summary>Roots searched for a target, front to back. A solid or modal layer hides the ones behind it.</summary>
        public void AddLayer(Element root) => _layers.Add(root);
        public int Down { get { int n = 0; for (int i = 0; i < _fingers.Length; i++) if (_fingers[i].Id != -1 && !_fingers[i].Ghost) n++; return n; } }
        /// <summary>Seconds since anything touched the screen.</summary>
        public float Idle { get; private set; }

        /// <summary>The finger held by a control, or null.</summary>
        public Finger HeldBy(Control c) { for (int i = 0; i < _fingers.Length; i++) if (_fingers[i].Id != -1 && _fingers[i].Owner == c) return _fingers[i]; return null; }

        public void Update(IPlatformInput input, float dt)
        {
            Idle += dt; IReadOnlyList<TouchPoint> touches = input.Touches; int count = touches?.Count ?? 0;
            for (int i = 0; i < _fingers.Length; i++) _fingers[i].Fresh = false;
            for (int i = 0; i < count; i++)
            {
                TouchPoint t = touches[i]; if (t.Phase == TouchPhaseKind.None) continue; Idle = 0f; var at = new Vector2(t.Position.x / _kit.M.Scale, (_kit.M.PixelHeight - t.Position.y) / _kit.M.Scale); Finger f = Get(t.Id);
                switch (t.Phase)
                {
                    case TouchPhaseKind.Began: if (f != null) Release(f, false); Begin(t.Id, at); break;
                    case TouchPhaseKind.Moved: case TouchPhaseKind.Stationary: if (f == null) Begin(t.Id, at); else Drag(f, at, dt); break;
                    case TouchPhaseKind.Ended: if (f != null) { Drag(f, at, dt); if (f.Owner != null && f.Owner.Sticky) Haunt(f); else Release(f, true); } break;
                    case TouchPhaseKind.Canceled: if (f != null) Release(f, false); break;
                }
            }
            for (int i = 0; i < _fingers.Length; i++)
            {
                Finger f = _fingers[i]; if (f.Id == -1) continue; f.Since += dt;
                if (f.Ghost) { f.GhostFor += dt; if (f.GhostFor > SkipSeconds) Release(f, true); }
                // A touch that vanished without an end event would hold the throttle down for ever.
                else if (!f.Fresh) Release(f, false);
            }
        }

        Finger Get(int id) { for (int i = 0; i < _fingers.Length; i++) if (_fingers[i].Id == id && !_fingers[i].Ghost) return _fingers[i]; return null; }
        static void Haunt(Finger f) { f.Ghost = true; f.GhostFor = 0f; f.Fresh = true; }

        void Begin(int id, Vector2 at)
        {
            Finger f = null;
            for (int i = 0; i < _fingers.Length; i++) { Finger g = _fingers[i]; if (g.Id != -1 && g.Ghost && (g.At - at).sqrMagnitude < SkipReach * SkipReach) { g.Id = id; g.Ghost = false; g.Fresh = true; Drag(g, at, 0f); return; } }
            for (int i = 0; i < _fingers.Length && f == null; i++) if (_fingers[i].Id == -1) f = _fingers[i];
            if (f == null) return;
            f.Id = id; f.At = f.Start = at; f.Delta = f.Velocity = Vector2.zero; f.Since = f.Travel = 0f; f.Fresh = true; f.Ghost = false; f.Owner = Target(at); f.Owner?.Down(f); _kit.PadIdle();
        }

        Control Target(Vector2 at)
        {
            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                Element root = _layers[i]; if (!root.Shown || root.Dead) continue; Control c = root.Find(at.x - root.X, at.y - root.Y, out bool swallowed); if (c != null) return c; if (swallowed || root.Solid) return null;
            }
            return null;
        }

        void Drag(Finger f, Vector2 at, float dt)
        {
            f.Fresh = true; f.Delta = at - f.At; f.At = at; f.Travel += f.Delta.magnitude; if (dt > 1e-4f) f.Velocity = Vector2.Lerp(f.Velocity, f.Delta / dt, 0.35f); if (f.Owner == null) return;
            if (!(f.Owner is Scroll))
            {
                Vector2 d = f.At - f.Start; float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y);
                if (ax > Slop || ay > Slop)
                {
                    bool down = ay >= ax;
                    if (!(down ? f.Owner.HoldsVertical : f.Owner.HoldsHorizontal))
                        for (Element e = f.Owner.Parent; e != null; e = e.Parent) if (e is Scroll s && s.Enabled && (down ? s.CanScrollDown : s.CanScrollAcross)) { Control was = f.Owner; f.Owner = s; was.Lost(f); s.Down(f); break; }
                }
            }
            if (f.Delta.sqrMagnitude > 0f || f.Owner.Sticky) f.Owner.Move(f);
        }

        void Release(Finger f, bool lifted) { Control c = f.Owner; if (c != null && !c.Dead) { if (lifted) c.Up(f); else c.Lost(f); } f.Owner = null; f.Id = -1; f.Ghost = false; }

        /// <summary>Takes every finger away: focus lost, screen turned, page changed. The lifted fingers have to touch again to act.</summary>
        public void ReleaseAll() { for (int i = 0; i < _fingers.Length; i++) if (_fingers[i].Id != -1) { Finger f = _fingers[i]; Control c = f.Owner; f.Owner = null; if (c != null && !c.Dead) c.Lost(f); if (f.Ghost) { f.Ghost = false; f.Id = -1; } } }
        /// <summary>Lets go of anything inside an element that is being hidden or destroyed.</summary>
        public void Forget(Element e) { for (int i = 0; i < _fingers.Length; i++) { Finger f = _fingers[i]; if (f.Id != -1 && f.Owner != null && f.Owner.IsInside(e)) { Control c = f.Owner; f.Owner = null; c.Lost(f); } } }
    }
}
