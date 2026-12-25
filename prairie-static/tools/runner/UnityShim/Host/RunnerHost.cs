using System;
using System.IO;
using UnityEngine;

namespace PrairieStatic.Runner
{
    /// <summary>Facts the host process supplies before the game starts. Everything has a usable default for headless runs.</summary>
    public static class RunnerHost
    {
        public static bool Headless { get; set; } = true;
        public static RuntimePlatform Platform { get; set; } = RuntimePlatform.LinuxPlayer;
        public static string Version { get; set; } = "0.1.0";
        public static string Identifier { get; set; } = "com.prairiestatic.preview";
        /// <summary>Private writable folder behind Application.persistentDataPath.</summary>
        public static string DataPath { get; set; } = Path.Combine(Path.GetTempPath(), "prairie-static");
        /// <summary>Folder that holds Resources, when assets come from disk.</summary>
        public static string ResourcePath { get; set; }
        public static string DeviceModel { get; set; } = "Preview runner";
        public static int ScreenWidth { get; set; } = 1280;
        public static int ScreenHeight { get; set; } = 590;
        public static float Dpi { get; set; } = 416f;
        public static Rect SafeArea { get; set; }
        public static float BatteryLevel { get; set; } = -1f;
        public static int ExitCode { get; set; }

        public static void SetLogSink(Action<LogType, string> sink) => Debug.Sink = sink ?? throw new ArgumentNullException(nameof(sink));
        /// <summary>Names a layer, as Tags and Layers does in a Unity project.</summary>
        public static void NameLayer(int layer, string name) => LayerMask.SetName(layer, name);
        public static void NotifyLowMemory() => Application.RaiseLowMemory();
    }
}
