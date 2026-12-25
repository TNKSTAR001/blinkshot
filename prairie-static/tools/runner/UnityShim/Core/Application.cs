using System;
using System.IO;
using PrairieStatic.Runner;

namespace UnityEngine
{
    public enum RuntimePlatform { OSXEditor = 0, OSXPlayer = 1, WindowsPlayer = 2, WindowsEditor = 7, IPhonePlayer = 8, Android = 11, LinuxPlayer = 13, LinuxEditor = 16, WebGLPlayer = 17 }
    public enum NetworkReachability { NotReachable = 0, ReachableViaCarrierDataNetwork = 1, ReachableViaLocalAreaNetwork = 2 }
    public enum SystemLanguage { English = 10, Unknown = 42 }
    public enum ScreenOrientation { Portrait = 1, PortraitUpsideDown = 2, LandscapeLeft = 3, LandscapeRight = 4, AutoRotation = 5 }
    public class SleepTimeout { public const int NeverSleep = -1; public const int SystemSetting = -2; }
    public enum ColorSpace { Uninitialized = -1, Gamma = 0, Linear = 1 }
    public enum DeviceType { Unknown = 0, Handheld = 1, Console = 2, Desktop = 3 }
    public enum BatteryStatus { Unknown = 0, Charging = 1, Discharging = 2, NotCharging = 3, Full = 4 }

    public class Application
    {
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public delegate void LowMemoryCallback();
        public static event LogCallback logMessageReceived;
        public static event LogCallback logMessageReceivedThreaded;
        public static event LowMemoryCallback lowMemory;
        public static event Action<bool> focusChanged;
        public static event Action quitting;
        public static event Func<bool> wantsToQuit;
        public static event Events.UnityAction onBeforeRender;

        public static bool isPlaying => true;
        public static bool isEditor => false;
        public static bool isFocused { get; private set; } = true;
        public static bool isBatchMode => RunnerHost.Headless;
        public static bool isMobilePlatform => platform == RuntimePlatform.Android;
        public static bool isConsolePlatform => false;
        public static bool runInBackground { get; set; }
        public static RuntimePlatform platform => RunnerHost.Platform;
        public static string unityVersion => "6000.3.31f1-runner";
        public static string version => RunnerHost.Version;
        public static string productName => "Prairie Static";
        public static string companyName => "Prairie Static";
        public static string identifier => RunnerHost.Identifier;
        public static string persistentDataPath { get { Directory.CreateDirectory(RunnerHost.DataPath); return RunnerHost.DataPath; } }
        public static string temporaryCachePath { get { string p = Path.Combine(RunnerHost.DataPath, "cache"); Directory.CreateDirectory(p); return p; } }
        public static string dataPath => RunnerHost.ResourcePath ?? "";
        public static string streamingAssetsPath => Path.Combine(dataPath, "StreamingAssets");
        public static int targetFrameRate { get; set; } = -1;
        public static NetworkReachability internetReachability => NetworkReachability.NotReachable;
        public static SystemLanguage systemLanguage => SystemLanguage.English;

        public static void Quit() => Quit(0);
        public static void Quit(int exitCode)
        {
            if (wantsToQuit != null) foreach (Func<bool> ask in wantsToQuit.GetInvocationList()) if (!ask()) return;
            RunnerHost.ExitCode = exitCode; PlayerLoop.QuitRequested = true;
        }
        /// <summary>Opening links is a host matter and the game never needs it offline.</summary>
        public static void OpenURL(string url) => Debug.Log("OpenURL ignored: " + url);

        internal static void RaiseLog(string text, string stack, LogType type) { logMessageReceived?.Invoke(text, stack, type); logMessageReceivedThreaded?.Invoke(text, stack, type); }
        internal static void RaiseBeforeRender() => onBeforeRender?.Invoke();
        internal static void RaiseQuitting() => quitting?.Invoke();
        internal static void RaiseLowMemory() => lowMemory?.Invoke();
        internal static void SetFocus(bool focused) { if (isFocused == focused) return; isFocused = focused; focusChanged?.Invoke(focused); }
    }

    public struct Resolution { public int width { get; set; } public int height { get; set; } public override string ToString() => width + " x " + height; }

    public sealed class Screen
    {
        public static int width => RunnerHost.ScreenWidth;
        public static int height => RunnerHost.ScreenHeight;
        public static float dpi => RunnerHost.Dpi;
        /// <summary>Pixels clear of cutouts and rounded corners, origin at the bottom left.</summary>
        public static Rect safeArea => RunnerHost.SafeArea.width > 0f ? RunnerHost.SafeArea : new Rect(0f, 0f, width, height);
        public static Rect[] cutouts => Array.Empty<Rect>();
        public static Resolution currentResolution => new Resolution { width = width, height = height };
        public static bool fullScreen { get; set; } = true;
        public static ScreenOrientation orientation { get; set; } = ScreenOrientation.LandscapeLeft;
        public static bool autorotateToPortrait { get; set; }
        public static bool autorotateToPortraitUpsideDown { get; set; }
        public static bool autorotateToLandscapeLeft { get; set; } = true;
        public static bool autorotateToLandscapeRight { get; set; } = true;
        public static int sleepTimeout { get; set; } = SleepTimeout.SystemSetting;
        public static float brightness { get; set; } = 1f;
        public static void SetResolution(int width, int height, bool fullscreen) { }
    }

    public sealed class SystemInfo
    {
        public const string unsupportedIdentifier = "n/a";
        public static string deviceModel => RunnerHost.DeviceModel;
        public static string deviceName => RunnerHost.DeviceModel;
        public static DeviceType deviceType => RunnerHost.Platform == RuntimePlatform.Android ? DeviceType.Handheld : DeviceType.Desktop;
        public static string operatingSystem => Environment.OSVersion.ToString();
        public static int processorCount => Environment.ProcessorCount;
        public static string processorType => System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        public static int systemMemorySize => (int)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20);
        public static int graphicsMemorySize => systemMemorySize / 2;
        public static float batteryLevel => RunnerHost.BatteryLevel;
        public static BatteryStatus batteryStatus => BatteryStatus.Unknown;
        public static string graphicsDeviceName => GraphicsBackend.Current?.DeviceName ?? "none";
        public static string graphicsDeviceVersion => GraphicsBackend.Current?.DeviceVersion ?? "none";
        public static Rendering.GraphicsDeviceType graphicsDeviceType => GraphicsBackend.Current != null ? Rendering.GraphicsDeviceType.OpenGLES3 : Rendering.GraphicsDeviceType.Null;
        public static int graphicsShaderLevel => 45;
        public static int maxTextureSize => GraphicsBackend.Current?.MaxTextureSize ?? 4096;
        public static int maxTexture3DSize => 2048;
        public static bool usesReversedZBuffer => true;
        /// <summary>OpenGL ES convention: v = 0 is the bottom row, also in render textures.</summary>
        public static bool graphicsUVStartsAtTop => false;
        public static bool supportsInstancing => true;
        public static bool supports3DTextures => true;
        public static bool supports2DArrayTextures => true;
        public static bool supportsShadows => true;
        public static bool supportsComputeShaders => false;
        public static bool supportsVibration => RunnerHost.Platform == RuntimePlatform.Android;
        public static bool supportsRenderTextures => true;
        public static bool SupportsRenderTextureFormat(RenderTextureFormat format) => GraphicsBackend.Current == null || GraphicsBackend.Current.SupportsRenderTextureFormat(format);
        public static bool SupportsTextureFormat(TextureFormat format) => GraphicsBackend.Current == null || GraphicsBackend.Current.SupportsTextureFormat(format);
    }

    public struct LayerMask
    {
        static readonly string[] Names = new string[32] { "Default", "TransparentFX", "Ignore Raycast", null, "Water", "UI", null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null };
        int m_Mask;
        public int value { get => m_Mask; set => m_Mask = value; }
        public static implicit operator int(LayerMask mask) => mask.m_Mask;
        public static implicit operator LayerMask(int intVal) => new LayerMask { m_Mask = intVal };
        public static string LayerToName(int layer) => Names[layer] ?? "";
        public static int NameToLayer(string layerName) => Array.IndexOf(Names, layerName);
        public static int GetMask(params string[] layerNames) { int m = 0; foreach (string n in layerNames) { int l = NameToLayer(n); if (l >= 0) m |= 1 << l; } return m; }
        /// <summary>Stands in for the project's Tags and Layers settings.</summary>
        internal static void SetName(int layer, string name) => Names[layer] = name;
    }
}
