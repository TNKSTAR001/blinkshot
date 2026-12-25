using System;
using System.Globalization;

namespace UnityEngine
{
    public enum LogType { Error = 0, Assert = 1, Warning = 2, Log = 3, Exception = 4 }
    public enum LogOption { None = 0, NoStacktrace = 1 }

    public class Debug
    {
        /// <summary>Where messages go. Headless hosts print, the Android host forwards to logcat.</summary>
        internal static Action<LogType, string> Sink = DefaultSink;
        static void DefaultSink(LogType type, string text)
        {
            var o = type == LogType.Log ? Console.Out : Console.Error; o.WriteLine(type == LogType.Log ? text : "[" + type + "] " + text);
        }
        public static bool isDebugBuild { get; internal set; } = true;
        public static bool developerConsoleVisible { get; set; }

        static string Text(object message) => message == null ? "Null" : message is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture) : message.ToString();
        static void Emit(LogType type, string text, string stack = "") { Sink?.Invoke(type, text); Application.RaiseLog(text, stack, type); }

        public static void Log(object message) => Emit(LogType.Log, Text(message));
        public static void Log(object message, Object context) => Log(message);
        public static void LogFormat(string format, params object[] args) => Emit(LogType.Log, string.Format(CultureInfo.InvariantCulture, format, args));
        public static void LogFormat(Object context, string format, params object[] args) => LogFormat(format, args);
        public static void LogWarning(object message) => Emit(LogType.Warning, Text(message));
        public static void LogWarning(object message, Object context) => LogWarning(message);
        public static void LogWarningFormat(string format, params object[] args) => Emit(LogType.Warning, string.Format(CultureInfo.InvariantCulture, format, args));
        public static void LogError(object message) => Emit(LogType.Error, Text(message));
        public static void LogError(object message, Object context) => LogError(message);
        public static void LogErrorFormat(string format, params object[] args) => Emit(LogType.Error, string.Format(CultureInfo.InvariantCulture, format, args));
        public static void LogException(Exception exception) => LogException(exception, null);
        public static void LogException(Exception exception, Object context)
            => Emit(LogType.Exception, exception.GetType().Name + ": " + exception.Message + (Object.IsNull(context) ? "" : "  (" + context.name + ")") + "\n" + exception.StackTrace, exception.StackTrace);
        [System.Diagnostics.Conditional("UNITY_ASSERTIONS")] public static void Assert(bool condition) { if (!condition) Emit(LogType.Assert, "Assertion failed"); }
        [System.Diagnostics.Conditional("UNITY_ASSERTIONS")] public static void Assert(bool condition, object message) { if (!condition) Emit(LogType.Assert, Text(message)); }
        [System.Diagnostics.Conditional("UNITY_ASSERTIONS")] public static void Assert(bool condition, string message) { if (!condition) Emit(LogType.Assert, message); }
        [System.Diagnostics.Conditional("UNITY_ASSERTIONS")] public static void AssertFormat(bool condition, string format, params object[] args) { if (!condition) Emit(LogType.Assert, string.Format(CultureInfo.InvariantCulture, format, args)); }
        public static void LogAssertion(object message) => Emit(LogType.Assert, Text(message));
        /// <summary>Gizmo lines only exist in the Unity editor.</summary>
        public static void DrawLine(Vector3 start, Vector3 end) { }
        public static void DrawLine(Vector3 start, Vector3 end, Color color) { }
        public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration) { }
        public static void DrawRay(Vector3 start, Vector3 dir) { }
        public static void DrawRay(Vector3 start, Vector3 dir, Color color) { }
        public static void DrawRay(Vector3 start, Vector3 dir, Color color, float duration) { }
        public static void Break() { }
    }
}
