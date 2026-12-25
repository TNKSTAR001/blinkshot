using System.Collections.Generic;
using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.UiLab
{
    /// <summary>Hands made of numbers: touches, a pad and a tilt that a shot can set, plus silent haptics and a device to report.</summary>
    sealed class LabInput : IPlatformInput
    {
        public static LabInput Current; public readonly List<TouchPoint> List = new List<TouchPoint>();
        public static void Install() { Current = new LabInput(); PlatformServices.Input = Current; PlatformServices.Haptics = new Quiet(); PlatformServices.Info = new Device(); }
        public IReadOnlyList<TouchPoint> Touches => List; public Vector2 MoveStick { get; set; } public Vector2 LookStick { get; set; } public float SteerAxis { get; set; } public float ThrottleAxis { get; set; } public float BrakeAxis { get; set; }
        public PadButtons Held { get; set; } public PadButtons Pressed { get; set; } public bool UsingPad { get; set; } public float TiltRoll { get; set; } public bool HasTilt { get; set; } public void Update() { }

        /// <summary>Puts a finger down, moves it or lifts it; position in canvas units from the top left.</summary>
        public void Touch(int id, float x, float y, float scale, TouchPhaseKind phase) { for (int i = 0; i < List.Count; i++) if (List[i].Id == id) { TouchPoint old = List[i]; var at = new Vector2(x * scale, Screen.height - y * scale); List[i] = new TouchPoint { Id = id, Position = at, Delta = at - old.Position, Phase = phase }; return; } List.Add(new TouchPoint { Id = id, Position = new Vector2(x * scale, Screen.height - y * scale), Phase = phase }); }
        /// <summary>After a frame: what began is held now, what ended is gone.</summary>
        public void Settle() { for (int i = List.Count - 1; i >= 0; i--) { TouchPoint t = List[i]; if (t.Phase == TouchPhaseKind.Ended || t.Phase == TouchPhaseKind.Canceled) List.RemoveAt(i); else { t.Phase = TouchPhaseKind.Stationary; t.Delta = Vector2.zero; List[i] = t; } } Pressed = 0; }

        sealed class Quiet : IHaptics { public bool Available => true; public void Play(HapticKind kind, float strength01, float seconds) { } public void Stop() { } }
        sealed class Device : IPlatformInfo { public string DataPath => "/tmp"; public string DeviceName => "Lab phone"; public string HostName => "Interface lab"; public string Version => "0.1.0 (lab)"; public Rect SafeArea => Screen.safeArea; public float BatteryLevel => 0.72f; public float ThermalLoad => 0.1f; public void SetFrameRate(int fps) { } public void KeepScreenOn(bool on) { } public byte[] EncodeJpeg(RenderTexture source, int quality) => null; }
    }
}
