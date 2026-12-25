using System;
using PrairieStatic.Game.App;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// Lets automated runs open any state of the game: from the command line in the editor and on a PC (-launch '{"page":"chase"}'), and on a
    /// phone with  adb shell am start -n com.prairiestatic.game/com.unity3d.player.UnityPlayerActivity --es launch '{"page":"chase"}'
    /// Development builds only, because any other app on the phone could send the same request.
    /// </summary>
    static class LaunchReader
    {
        const string Word = "launch";

        /// <summary>Null when nothing was asked for, which is how a player starts the game.</summary>
        public static LaunchOptions Read()
        {
            if (!Debug.isDebugBuild) return null;
            string json = Text(); if (string.IsNullOrEmpty(json)) return null;
            try { return LaunchOptions.Parse(json); }
            catch (FormatException e) { Debug.LogError("The launch options are not usable, so the game starts normally: " + e.Message); return null; }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static string Text()
        {
            try { using AndroidJavaObject intent = AndroidApplication.currentActivity.Call<AndroidJavaObject>("getIntent"); return intent?.Call<string>("getStringExtra", Word); }
            catch (AndroidJavaException e) { Debug.LogWarning("The launch request could not be read: " + e.Message); return null; }
        }
#else
        static string Text() { string[] a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-" + Word); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
#endif
    }
}
