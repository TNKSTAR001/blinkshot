using PrairieStatic.Game.Platform;
using UnityEngine;

namespace PrairieStatic.Game.Urp
{
    /// <summary>Facts about the device, and the few system settings the game may change.</summary>
    public sealed class UnityInfo : IPlatformInfo
    {
        readonly ThermalMonitor _thermal = new ThermalMonitor();

        public string DataPath { get; } = Application.persistentDataPath;
        public string DeviceName => SystemInfo.deviceModel;
        public string HostName => "Unity";
        public string Version => Application.version;
        public Rect SafeArea => Screen.safeArea;
        public float BatteryLevel => SystemInfo.batteryLevel;
        public float ThermalLoad => _thermal.Load;

        /// <summary>Android paces frames itself (Optimized Frame Pacing), so vertical sync is left to the target rate.</summary>
        public void SetFrameRate(int fps) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = fps; }
        public void KeepScreenOn(bool on) => Screen.sleepTimeout = on ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;

        /// <summary>
        /// The source holds finished, display-referred colour: linear values, or any sRGB texture. Waits for the graphics chip, so call it where a
        /// short pause does not show, such as behind the shutter.
        /// </summary>
        public byte[] EncodeJpeg(RenderTexture source, int quality)
        {
            if (source == null || !source.IsCreated()) return null;
            RenderTexture previous = RenderTexture.active, encoded = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var picture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(source, encoded); RenderTexture.active = encoded;
                picture.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0, false); return picture.EncodeToJPG(Mathf.Clamp(quality, 1, 100));
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(encoded); Object.Destroy(picture); }
        }
    }
}
