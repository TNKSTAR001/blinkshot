using System;
using PrairieStatic.Game.Platform;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// Vibration on Android phones: the maker's own tuned effects for taps, shaped pulses for impacts and rumble. Follows the player's system
    /// setting for vibration in games. Does nothing in the editor and on other systems. Needs the VIBRATE permission, which VibratePermission
    /// adds to the manifest at build time.
    /// </summary>
    public sealed class UnityHaptics : IHaptics
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        const float MaxRumbleSeconds = 4f, RumbleStepSeconds = 0.04f, TapGapSeconds = 0.03f;

        AndroidJavaObject _vibrator, _touch, _game, _tick, _select, _heavy; AndroidJavaClass _effects;
        bool _amplitude; float _busyUntil; HapticKind _playing;

        public bool Available => _vibrator != null;

        public UnityHaptics()
        {
            try
            {
                int api; using (var version = new AndroidJavaClass("android.os.Build$VERSION")) api = version.GetStatic<int>("SDK_INT");
                AndroidJavaObject context = AndroidApplication.currentContext, vibrator;
                if (api >= 31) { using var manager = context.Call<AndroidJavaObject>("getSystemService", "vibrator_manager"); vibrator = manager.Call<AndroidJavaObject>("getDefaultVibrator"); }
                else vibrator = context.Call<AndroidJavaObject>("getSystemService", "vibrator");
                if (vibrator == null || !vibrator.Call<bool>("hasVibrator")) return;
                _amplitude = vibrator.Call<bool>("hasAmplitudeControl"); _effects = new AndroidJavaClass("android.os.VibrationEffect");
                _tick = Predefined("EFFECT_TICK"); _select = Predefined("EFFECT_CLICK"); _heavy = Predefined("EFFECT_HEAVY_CLICK");
                if (api >= 33) using (var attributes = new AndroidJavaClass("android.os.VibrationAttributes")) { _touch = Usage(attributes, "USAGE_TOUCH"); _game = Usage(attributes, "USAGE_MEDIA"); }
                _vibrator = vibrator;
            }
            catch (AndroidJavaException e) { Debug.LogWarning("Vibration is not available: " + e.Message); }
        }

        AndroidJavaObject Predefined(string name) => _effects.CallStatic<AndroidJavaObject>("createPredefined", _effects.GetStatic<int>(name));
        static AndroidJavaObject Usage(AndroidJavaClass attributes, string name) => attributes.CallStatic<AndroidJavaObject>("createForUsage", attributes.GetStatic<int>(name));

        public void Play(HapticKind kind, float strength01, float seconds)
        {
            float now = Time.realtimeSinceStartup, strength = Mathf.Clamp01(strength01);
            if (_vibrator == null || strength <= 0.01f) return;
            if (now < _busyUntil && kind < _playing) return; // a tap must not cut a rumble or an impact short
            try
            {
                switch (kind)
                {
                    case HapticKind.Tick: Send(_tick, _touch); Busy(kind, now + TapGapSeconds); break;
                    case HapticKind.Select: Send(_select, _touch); Busy(kind, now + TapGapSeconds); break;
                    case HapticKind.Heavy: Send(_heavy, _touch); Busy(kind, now + TapGapSeconds); break;
                    case HapticKind.Impact: Busy(kind, now + Impact(strength)); break;
                    case HapticKind.Rumble: Busy(kind, now + Rumble(strength, Mathf.Clamp(seconds, RumbleStepSeconds, MaxRumbleSeconds))); break;
                }
            }
            catch (AndroidJavaException e) { Debug.LogWarning("Vibration failed and is switched off: " + e.Message); _vibrator = null; }
        }

        void Busy(HapticKind kind, float until) { _playing = kind; _busyUntil = until; }

        /// <summary>A hard front that dies away, like something heavy meeting the frame.</summary>
        float Impact(float strength)
        {
            int peak = Level(strength); long front = 18 + (long)(22f * strength), body = 30 + (long)(45f * strength), tail = 40 + (long)(70f * strength);
            if (_amplitude) Wave(new[] { front, body, tail }, new[] { peak, Mathf.Max(1, peak * 5 / 10), Mathf.Max(1, peak * 2 / 10) });
            else Shot(front + body / 2);
            return (front + body + tail) * 0.001f;
        }

        /// <summary>Uneven pulses rather than a steady buzz: gravel, thunder and wind are never regular.</summary>
        float Rumble(float strength, float seconds)
        {
            int steps = Mathf.Max(1, Mathf.RoundToInt(seconds / RumbleStepSeconds)); if (!_amplitude) { Shot((long)(seconds * 1000f * Mathf.Lerp(0.3f, 1f, strength))); return seconds; }
            var times = new long[steps]; var levels = new int[steps]; float phase = Time.realtimeSinceStartup * 9f;
            for (int i = 0; i < steps; i++)
            {
                float fade = Mathf.Min(1f, (steps - i) / 4f), rough = 0.45f + 0.55f * Mathf.PerlinNoise(phase + i * 0.73f, 0.5f);
                times[i] = (long)(RumbleStepSeconds * 1000f); levels[i] = Level(strength * rough * fade);
            }
            Wave(times, levels); return seconds;
        }

        static int Level(float strength) => Mathf.Clamp(Mathf.RoundToInt(strength * 255f), 1, 255);
        void Wave(long[] milliseconds, int[] levels) { using var e = _effects.CallStatic<AndroidJavaObject>("createWaveform", milliseconds, levels, -1); Send(e, _game); }
        void Shot(long milliseconds) { using var e = _effects.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, _effects.GetStatic<int>("DEFAULT_AMPLITUDE")); Send(e, _game); }
        void Send(AndroidJavaObject effect, AndroidJavaObject usage) { if (usage != null) _vibrator.Call("vibrate", effect, usage); else _vibrator.Call("vibrate", effect); }

        public void Stop()
        {
            _busyUntil = 0f; if (_vibrator == null) return;
            try { _vibrator.Call("cancel"); } catch (AndroidJavaException e) { Debug.LogWarning("Vibration could not be stopped: " + e.Message); }
        }
#else
        public bool Available => false;
        public void Play(HapticKind kind, float strength01, float seconds) { }
        public void Stop() { }
#endif
    }
}
