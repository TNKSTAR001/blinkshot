using System;
using System.Collections.Generic;
using PrairieStatic.Game.Platform;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.InputSystem.LowLevel;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// Touch, mouse, gamepad, keyboard and tilt through the Input System, translated into the game's own words. The mouse counts as one more
    /// finger, which is all that playing in the editor or in a desktop mode needs.
    /// </summary>
    public sealed class UnityInput : IPlatformInput, IDisposable
    {
        /// <summary>Touch ids start at 1, so this can never be one.</summary>
        const int MouseId = -1;
        const float StickInUse = 0.3f, KeySteerPerSecond = 3.2f, KeyReleasePerSecond = 5f;

        static readonly (GamepadButton button, PadButtons meaning)[] PadMap =
        {
            (GamepadButton.South, PadButtons.Action | PadButtons.Confirm), (GamepadButton.East, PadButtons.Back), (GamepadButton.West, PadButtons.Camera), (GamepadButton.North, PadButtons.Radar),
            (GamepadButton.Select, PadButtons.Map), (GamepadButton.Start, PadButtons.Pause), (GamepadButton.LeftShoulder, PadButtons.Report), (GamepadButton.RightShoulder, PadButtons.Handbrake),
            (GamepadButton.LeftStick, PadButtons.Horn | PadButtons.Sprint), (GamepadButton.RightStick, PadButtons.NextView), (GamepadButton.LeftTrigger, PadButtons.Brace), (GamepadButton.RightTrigger, PadButtons.Shutter),
            (GamepadButton.DpadUp, PadButtons.Up | PadButtons.ZoomIn), (GamepadButton.DpadDown, PadButtons.Down | PadButtons.ZoomOut), (GamepadButton.DpadLeft, PadButtons.Left | PadButtons.Headlights), (GamepadButton.DpadRight, PadButtons.Right)
        };

        static readonly (Key key, PadButtons meaning)[] KeyMap =
        {
            (Key.E, PadButtons.Action), (Key.Enter, PadButtons.Confirm), (Key.NumpadEnter, PadButtons.Confirm), (Key.C, PadButtons.Camera), (Key.R, PadButtons.Radar), (Key.M, PadButtons.Map), (Key.L, PadButtons.Headlights),
            (Key.H, PadButtons.Horn), (Key.Space, PadButtons.Handbrake), (Key.V, PadButtons.NextView), (Key.T, PadButtons.Report), (Key.P, PadButtons.Pause), (Key.F, PadButtons.Shutter),
            (Key.Equals, PadButtons.ZoomIn), (Key.NumpadPlus, PadButtons.ZoomIn), (Key.Minus, PadButtons.ZoomOut), (Key.NumpadMinus, PadButtons.ZoomOut),
            (Key.UpArrow, PadButtons.Up), (Key.DownArrow, PadButtons.Down), (Key.LeftArrow, PadButtons.Left), (Key.RightArrow, PadButtons.Right), (Key.LeftShift, PadButtons.Sprint), (Key.LeftCtrl, PadButtons.Brace)
        };

        readonly List<TouchPoint> _touches = new List<TouchPoint>(10);
        readonly TiltSensor _tilt = new TiltSensor();
        float _keySteer;
        int _frame = -1;

        public IReadOnlyList<TouchPoint> Touches => _touches;
        public Vector2 MoveStick { get; private set; }
        public Vector2 LookStick { get; private set; }
        public float SteerAxis { get; private set; }
        public float ThrottleAxis { get; private set; }
        public float BrakeAxis { get; private set; }
        public PadButtons Held { get; private set; }
        public PadButtons Pressed { get; private set; }
        public bool UsingPad { get; private set; }
        /// <summary>Positive when the right-hand side of the screen dips, which steers right. The sensor runs only while somebody reads this.</summary>
        public float TiltRoll => _tilt.Roll;
        public bool HasTilt => TiltSensor.Present;

        public UnityInput() => EnhancedTouchSupport.Enable();
        public void Dispose() { EnhancedTouchSupport.Disable(); _tilt.Off(); }

        public void Update()
        {
            if (_frame == Time.frameCount) return; _frame = Time.frameCount;
            MoveStick = LookStick = Vector2.zero; SteerAxis = ThrottleAxis = BrakeAxis = 0f; Held = Pressed = PadButtons.None;
            ReadKeyboard(Keyboard.current); ReadPad(Gamepad.current); ReadTouches(); _tilt.Update();
        }

        void ReadTouches()
        {
            _touches.Clear(); var active = Touch.activeTouches;
            for (int i = 0; i < active.Count; i++)
            {
                Touch t = active[i]; TouchPhaseKind phase = Phase(t.phase); if (phase == TouchPhaseKind.None) continue;
                _touches.Add(new TouchPoint { Id = t.touchId, Position = t.screenPosition, Delta = t.delta, Phase = phase }); if (phase == TouchPhaseKind.Began) UsingPad = false;
            }
            Mouse mouse = Mouse.current; if (mouse == null || _touches.Count > 0) return;
            ButtonControl left = mouse.leftButton; if (!left.isPressed && !left.wasReleasedThisFrame) return;
            Vector2 delta = mouse.delta.ReadValue(); TouchPhaseKind kind = left.wasPressedThisFrame ? TouchPhaseKind.Began : left.wasReleasedThisFrame ? TouchPhaseKind.Ended : delta != Vector2.zero ? TouchPhaseKind.Moved : TouchPhaseKind.Stationary;
            _touches.Add(new TouchPoint { Id = MouseId, Position = mouse.position.ReadValue(), Delta = kind == TouchPhaseKind.Began ? Vector2.zero : delta, Phase = kind }); UsingPad = false;
        }

        static TouchPhaseKind Phase(TouchPhase phase) => phase switch
        {
            TouchPhase.Began => TouchPhaseKind.Began, TouchPhase.Moved => TouchPhaseKind.Moved, TouchPhase.Stationary => TouchPhaseKind.Stationary, TouchPhase.Ended => TouchPhaseKind.Ended, TouchPhase.Canceled => TouchPhaseKind.Canceled,
            _ => TouchPhaseKind.None
        };

        void ReadPad(Gamepad pad)
        {
            if (pad == null) return;
            Vector2 move = pad.leftStick.ReadValue(), look = pad.rightStick.ReadValue(); float gas = pad.rightTrigger.ReadValue(), brake = pad.leftTrigger.ReadValue();
            MoveStick = Vector2.ClampMagnitude(MoveStick + move, 1f); LookStick = Vector2.ClampMagnitude(LookStick + look, 1f); SteerAxis = Mathf.Clamp(SteerAxis + move.x, -1f, 1f); ThrottleAxis = Mathf.Max(ThrottleAxis, gas); BrakeAxis = Mathf.Max(BrakeAxis, brake);
            PadButtons held = PadButtons.None, pressed = PadButtons.None;
            foreach ((GamepadButton button, PadButtons meaning) in PadMap) { ButtonControl b = pad[button]; if (b.isPressed) held |= meaning; if (b.wasPressedThisFrame) pressed |= meaning; }
            Held |= held; Pressed |= pressed;
            if (held != PadButtons.None || pressed != PadButtons.None || move.magnitude > StickInUse || look.magnitude > StickInUse) UsingPad = true;
        }

        void ReadKeyboard(Keyboard keys)
        {
            if (keys == null) { _keySteer = 0f; return; }
            PadButtons held = PadButtons.None, pressed = PadButtons.None;
            foreach ((Key key, PadButtons meaning) in KeyMap) { KeyControl k = keys[key]; if (k.isPressed) held |= meaning; if (k.wasPressedThisFrame) pressed |= meaning; }
            var move = new Vector2(Axis(keys.aKey, keys.dKey), Axis(keys.sKey, keys.wKey)); var look = new Vector2(Axis(keys.leftArrowKey, keys.rightArrowKey), Axis(keys.downArrowKey, keys.upArrowKey));
            if (held != PadButtons.None || pressed != PadButtons.None || move != Vector2.zero) UsingPad = true;
            // Android reports its back gesture as Escape. Going back with a thumb is no reason to hide the touch controls, so it is left out above.
            if (keys.escapeKey.isPressed) held |= PadButtons.Back; if (keys.escapeKey.wasPressedThisFrame) pressed |= PadButtons.Back;
            // A key is all or nothing; a steering wheel takes a moment to turn.
            float rate = move.x != 0f && Mathf.Sign(move.x) == Mathf.Sign(_keySteer == 0f ? move.x : _keySteer) ? KeySteerPerSecond : KeyReleasePerSecond;
            _keySteer = Mathf.MoveTowards(_keySteer, move.x, rate * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            MoveStick = Vector2.ClampMagnitude(move, 1f); LookStick = Vector2.ClampMagnitude(look, 1f); SteerAxis = _keySteer; ThrottleAxis = Mathf.Max(0f, move.y); BrakeAxis = Mathf.Max(0f, -move.y); Held |= held; Pressed |= pressed;
        }

        static float Axis(ButtonControl negative, ButtonControl positive) => (positive.isPressed ? 1f : 0f) - (negative.isPressed ? 1f : 0f);
    }
}
