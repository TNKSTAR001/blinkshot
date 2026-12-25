using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Platform
{
    public enum TouchPhaseKind : byte { None, Began, Moved, Stationary, Ended, Canceled }
    public struct TouchPoint { public int Id; public Vector2 Position, Delta; public TouchPhaseKind Phase; }

    /// <summary>Digital buttons shared by gamepad and keyboard, already mapped to meaning.</summary>
    [Flags]
    public enum PadButtons
    {
        None = 0, Action = 1, Back = 2, Camera = 4, Radar = 8, Map = 16, Headlights = 32, Horn = 64, Handbrake = 128, NextView = 256, Report = 512, Pause = 1024, Shutter = 2048, ZoomIn = 4096, ZoomOut = 8192,
        Up = 16384, Down = 32768, Left = 65536, Right = 131072, Confirm = 262144, Sprint = 524288, Brace = 1048576
    }

    /// <summary>Raw device input for this frame, in screen pixels with the origin at the bottom left.</summary>
    public interface IPlatformInput
    {
        IReadOnlyList<TouchPoint> Touches { get; }
        /// <summary>-1..1 sticks, 0..1 triggers. Keyboard fills these too.</summary>
        Vector2 MoveStick { get; }
        Vector2 LookStick { get; }
        float SteerAxis { get; }
        float ThrottleAxis { get; }
        float BrakeAxis { get; }
        PadButtons Held { get; }
        PadButtons Pressed { get; }
        /// <summary>True while a gamepad or keyboard was the last device used; touch controls hide.</summary>
        bool UsingPad { get; }
        /// <summary>Device roll for tilt steering, radians, 0 when level.</summary>
        float TiltRoll { get; }
        bool HasTilt { get; }
        void Update();
    }

    public enum HapticKind : byte { Tick, Select, Heavy, Impact, Rumble }
    public interface IHaptics { bool Available { get; } void Play(HapticKind kind, float strength01, float seconds); void Stop(); }

    public interface IPlatformInfo
    {
        /// <summary>Private writable folder for saves and photos.</summary>
        string DataPath { get; }
        string DeviceName { get; }
        /// <summary>Host shown in the settings page: "Unity" or "Preview runner".</summary>
        string HostName { get; }
        string Version { get; }
        Rect SafeArea { get; }
        /// <summary>0..1, or -1 when unknown.</summary>
        float BatteryLevel { get; }
        /// <summary>0 cool .. 1 throttling, or -1 when unknown.</summary>
        float ThermalLoad { get; }
        void SetFrameRate(int fps);
        void KeepScreenOn(bool on);
        /// <summary>Encodes a readable copy of a render texture as JPEG. Returns null when unsupported.</summary>
        byte[] EncodeJpeg(RenderTexture source, int quality);
    }

    /// <summary>
    /// The one way the game changes what the render pipeline does. The host applies shadow size, cascades, distance and texture limits from a quality
    /// level; the game moves RenderScale inside [Quality.MinRenderScale, Quality.RenderScale] to hold the frame time.
    /// </summary>
    public interface IRenderControl
    {
        /// <summary>Applies a level and sets RenderScale to its value.</summary>
        void Apply(Quality quality);
        /// <summary>3D size relative to the display. Change it in steps of 0.05 and at most a few times a second: targets are recreated.</summary>
        float RenderScale { get; set; }
        /// <summary>Last measured GPU time of a frame in milliseconds, -1 when the device does not say.</summary>
        float GpuMilliseconds { get; }
    }

    /// <summary>Stands in until a host provides a real one: remembers the numbers, changes nothing.</summary>
    public sealed class FixedRenderControl : IRenderControl
    {
        public Quality Quality { get; private set; }
        public float RenderScale { get; set; } = 1f;
        public float GpuMilliseconds => -1f;
        public void Apply(Quality quality) { Quality = quality; RenderScale = quality.RenderScale; }
    }

    /// <summary>Set once by the host before GameApp starts.</summary>
    public static class PlatformServices
    {
        public static IPlatformInput Input; public static IHaptics Haptics; public static IPlatformInfo Info;
        /// <summary>Never null; hosts replace it.</summary>
        public static IRenderControl Render = new FixedRenderControl();
        public static bool Ready => Input != null && Haptics != null && Info != null;
    }
}
