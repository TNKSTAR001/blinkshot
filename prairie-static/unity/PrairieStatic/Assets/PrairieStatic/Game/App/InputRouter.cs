using PrairieStatic.Game.Platform;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Pad, keyboard and tilt onto ControlState. Touch controls are interface widgets that write to the same object, so this keeps its hands off everything while touch was the last device used
    /// and lets go once when the device changes. A page that has the pad (ViewState.InterfaceHasPad) gets all of it.
    /// </summary>
    public sealed class InputRouter
    {
        /// <summary>Radians per second at full stick.</summary>
        const float LookYaw = 2.6f, LookPitch = 1.6f;
        /// <summary>A roll of about 32 degrees is full lock at tilt sensitivity 1; the first two degrees do nothing.</summary>
        const float TiltFull = 0.56f, TiltDead = 0.035f;

        bool _pad, _wrote; float _steer;
        /// <summary>Set when the build has no interface: then this also handles the back gesture, which otherwise closes pages first.</summary>
        public bool OwnsBack;

        /// <summary>dt is real seconds. playing: a chase is on and not paused.</summary>
        public void Update(GameContext g, IPlatformInput input, float dt, bool playing)
        {
            ControlState c = g.Controls; if (input.UsingPad != _pad) { _pad = input.UsingPad; LetGo(c); }
            PadButtons pressed = input.Pressed;
            if (!playing) { LetGo(c); if (OwnsBack && g.Flow.Paused && (pressed & (PadButtons.Pause | PadButtons.Back)) != 0) g.Flow.Pause(false); return; }
            if (g.View.InterfaceHasPad) { LetGo(c); return; }
            if ((pressed & PadButtons.Pause) != 0 || (OwnsBack && (pressed & PadButtons.Back) != 0)) { g.Flow.Pause(true); return; }

            PlayerState p = g.Sim?.Player?.State; bool driving = p != null && p.Mode == PlayerMode.Driving;
            if (!_pad) { if (driving && g.Settings.Steering == SteeringKind.Tilt && input.HasTilt) { c.Steer = Tilt(input.TiltRoll, g.Settings.TiltSensitivity, Speed(g, p)); _wrote = true; } return; }

            _wrote = true; PadButtons held = input.Held; Vector2 look = Stick(input.LookStick); float gain = g.Settings.LookSensitivity * dt * Mathf.Min(1f, g.View.VerticalFovDeg / 50f);   // a long lens turns slowly
            if (look != Vector2.zero) c.AddLook(new Vector2(look.x * LookYaw * gain, look.y * LookPitch * gain * (g.Settings.InvertLook ? -1f : 1f)));
            c.Horn = Has(held, PadButtons.Horn);
            if (driving)
            {
                // The wheel cannot be thrown over in one frame, and at speed a thumb asks for far more lock than it means.
                float want = Shape(input.SteerAxis) * Authority(Speed(g, p)), rate = Mathf.Abs(want) < Mathf.Abs(_steer) ? 6f : 3.2f; _steer = Mathf.MoveTowards(_steer, want, rate * dt);
                c.Steer = _steer; c.Throttle = Mathf.Clamp01(input.ThrottleAxis); c.Brake = Mathf.Clamp01(input.BrakeAxis); c.Handbrake = Has(held, PadButtons.Handbrake) ? 1f : 0f; c.Move = Vector2.zero; c.Sprint = c.Brace = false;
            }
            else { _steer = 0f; c.Steer = c.Throttle = c.Brake = c.Handbrake = 0f; c.Move = Stick(input.MoveStick); c.Sprint = Has(held, PadButtons.Sprint); c.Brace = Has(held, PadButtons.Brace); }
            Buttons(g, p, driving, pressed, held, dt);
        }

        void Buttons(GameContext g, PlayerState p, bool driving, PadButtons pressed, PadButtons held, float dt)
        {
            ControlState c = g.Controls; ViewState v = g.View; bool camera = p != null && p.Held == HeldItem.Camera;
            if (Has(pressed, PadButtons.Action)) c.Do(PlayerAction.Interact);
            if (Has(pressed, PadButtons.Camera)) c.Do(camera ? PlayerAction.LowerCamera : PlayerAction.RaiseCamera);
            if (Has(pressed, PadButtons.Shutter) && camera) c.Do(new ActionRequest { Action = PlayerAction.TakePhoto, Photo = v.Photo });
            if (Has(pressed, PadButtons.NextView)) { v.FeedId = -1; v.Requested = NextView(v.Active, driving); }
            if (Has(pressed, PadButtons.Headlights)) { if (!c.Headlights) { c.Headlights = true; c.HighBeams = false; } else if (!c.HighBeams) c.HighBeams = true; else c.Headlights = c.HighBeams = false; }
            float zoom = (Has(held, PadButtons.ZoomIn) ? 1f : 0f) - (Has(held, PadButtons.ZoomOut) ? 1f : 0f); if (zoom != 0f && camera) v.Photo.FocalLength = Mathf.Clamp(v.Photo.FocalLength * Mathf.Exp(zoom * dt * 1.1f), 18f, 300f);
        }

        /// <summary>Button order of the ordinary views. Feeds and the viewfinder have their own way in and out.</summary>
        public static CameraMode NextView(CameraMode now, bool driving)
        {
            if (!driving) return now == CameraMode.ThirdPerson ? CameraMode.FirstPerson : CameraMode.ThirdPerson;
            return now == CameraMode.Cockpit ? CameraMode.Hood : now == CameraMode.Hood ? CameraMode.Chase : CameraMode.Cockpit;
        }

        /// <summary>Steering-wheel position for a roll of the phone.</summary>
        public static float Tilt(float roll, float sensitivity, float speed)
        {
            float a = Mathf.Abs(roll) - TiltDead; if (!(a > 0f)) return 0f; float t = Mathf.Clamp01(a * sensitivity / (TiltFull - TiltDead)); return Mathf.Sign(roll) * Mathf.Pow(t, 1.3f) * Authority(speed);
        }
        /// <summary>Share of full lock the thumb may ask for: all of it at walking pace, a third at highway speed.</summary>
        public static float Authority(float speed) => Mathf.Lerp(1f, 0.34f, Mathf.Clamp01((Mathf.Abs(speed) - 4f) / 24f));

        static float Shape(float v) { float a = (Mathf.Abs(v) - 0.08f) / 0.92f; return !(a > 0f) ? 0f : Mathf.Sign(v) * (0.45f * a + 0.55f * a * a * a); }
        static Vector2 Stick(Vector2 v) { float m = v.magnitude; if (!(m > 0.14f)) return Vector2.zero; float a = Mathf.Min(1f, (m - 0.14f) / 0.82f); return v * (a * (0.35f + 0.65f * a) / m); }
        static float Speed(GameContext g, PlayerState p) { VehicleState t = p.Vehicle >= 0 ? g.Sim.Vehicles?.Get(p.Vehicle) : null; return t?.Speed ?? 0f; }
        static bool Has(PadButtons set, PadButtons b) => (set & b) != 0;
        void LetGo(ControlState c) { _steer = 0f; if (!_wrote) return; _wrote = false; c.Release(); }
    }
}
