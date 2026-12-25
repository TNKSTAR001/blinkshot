using System.IO;
using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Runner.Host
{
    /// <summary>A build machine: no battery, no heat, no hands.</summary>
    public sealed class HostInfo : IPlatformInfo
    {
        readonly string _data; public HostInfo(string data) { _data = data; }
        public string DataPath => _data; public string DeviceName => "Build machine"; public string HostName => "Preview runner, no screen"; public string Version => Application.version; public Rect SafeArea => new Rect(0f, 0f, Screen.width, Screen.height);
        public float BatteryLevel => -1f; public float ThermalLoad => -1f; public void SetFrameRate(int fps) { } public void KeepScreenOn(bool on) { }
        public byte[] EncodeJpeg(RenderTexture source, int quality) => null;
        /// <summary>A folder nobody else uses, for runs without --data. Removed when the host ends.</summary>
        public static string Temporary() { string p = Path.Combine(Path.GetTempPath(), "prairie-static", "run-" + System.Environment.ProcessId); Directory.CreateDirectory(p); return p; }
    }
}
