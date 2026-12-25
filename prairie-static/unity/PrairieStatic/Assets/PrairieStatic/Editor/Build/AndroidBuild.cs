using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if UNITY_ANDROID
using Unity.Android.Types;
using UnityEditor.Android;
#endif

namespace PrairieStatic.Editor
{
    /// <summary>
    /// The two Android builds, from the menu or with -executeMethod. A command line build also needs -buildTarget Android, because the editor cannot
    /// change platform while it runs without a window. Files go to Builds/Android next to Assets, or to the folder of -customBuildPath.
    /// </summary>
    public static class AndroidBuild
    {
        const string VersionCode = "PS_VERSION_CODE", DefaultFolder = "Builds/Android";

        [MenuItem("Prairie Static/Build/Android Development APK", priority = 20)]
        public static void DevelopmentApk() => Build("dev.apk", bundle: false, BuildOptions.Development | BuildOptions.CompressWithLz4, Il2CppCompilerConfiguration.Release);

        [MenuItem("Prairie Static/Build/Android Release AAB", priority = 21)]
        public static void ReleaseAab()
        {
            using (ReleaseSigning.FromEnvironment()) Build("release.aab", bundle: true, BuildOptions.CompressWithLz4HC, Il2CppCompilerConfiguration.Master);
        }

        /// <summary>For build servers that keep the key away from the editor: the same bundle with Unity's debug signature, to be signed by tools/dev/sign_bundle.sh. The store refuses it as it is.</summary>
        public static void ReleaseAabToSign() => Build("needs-signing.aab", bundle: true, BuildOptions.CompressWithLz4HC, Il2CppCompilerConfiguration.Master);

        static void Build(string suffix, bool bundle, BuildOptions options, Il2CppCompilerConfiguration optimisation)
        {
            UseAndroid(); ProjectSetup.Run();
            NamedBuildTarget android = NamedBuildTarget.Android; Il2CppCompilerConfiguration optimisationBefore = PlayerSettings.GetIl2CppCompilerConfiguration(android);
            int codeBefore = PlayerSettings.Android.bundleVersionCode; bool bundleBefore = EditorUserBuildSettings.buildAppBundle;
            try
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(android, optimisation); PlayerSettings.Android.bundleVersionCode = Code(codeBefore); EditorUserBuildSettings.buildAppBundle = bundle; KeepSymbols(bundle);
                string file = Path.Combine(Folder(), "prairie-static-" + PlayerSettings.bundleVersion + "-" + suffix); Directory.CreateDirectory(Path.GetDirectoryName(file));
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { DemoScene.Path }, locationPathName = file, targetGroup = BuildTargetGroup.Android, target = BuildTarget.Android, options = options | BuildOptions.StrictMode });
                if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("The Android build ended with " + report.summary.result + " and " + report.summary.totalErrors + " errors.");
                Debug.Log("Built " + file + ", " + new FileInfo(file).Length / (1024 * 1024) + " MB, in " + report.summary.totalTime.TotalMinutes.ToString("0.0") + " minutes.");
            }
            finally
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(android, optimisationBefore); PlayerSettings.Android.bundleVersionCode = codeBefore; EditorUserBuildSettings.buildAppBundle = bundleBefore; AssetDatabase.SaveAssets();
            }
        }

        static void UseAndroid()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android)) throw new BuildFailedException("Android Build Support is not installed. Add it to editor " + Application.unityVersion + " in the Unity Hub, with its SDK, NDK and OpenJDK.");
            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android) return;
            if (Application.isBatchMode) throw new BuildFailedException("Start the editor with -buildTarget Android.");
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(NamedBuildTarget.Android, BuildTarget.Android)) throw new BuildFailedException("The editor could not switch to Android.");
        }

        /// <summary>The store accepts a version code once, so a build server passes a rising number.</summary>
        static int Code(int otherwise)
        {
            string text = Environment.GetEnvironmentVariable(VersionCode); if (string.IsNullOrEmpty(text)) return otherwise;
            return int.TryParse(text, out int code) && code > 0 ? code : throw new BuildFailedException(VersionCode + " has to be a whole number above zero.");
        }

        static string Folder() { string[] a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-customBuildPath"); return i >= 0 && i + 1 < a.Length ? Path.GetDirectoryName(Path.GetFullPath(a[i + 1])) : DefaultFolder; }

        /// <summary>Function names for crash reports travel inside the bundle, where the store picks them up and players never download them.</summary>
        static void KeepSymbols(bool bundle)
        {
#if UNITY_ANDROID
            UserBuildSettings.DebugSymbols.level = bundle ? DebugSymbolLevel.SymbolTable : DebugSymbolLevel.None; UserBuildSettings.DebugSymbols.format = DebugSymbolFormat.IncludeInBundle;
#endif
        }
    }
}
