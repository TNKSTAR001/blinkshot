using System;
using UnityEngine;
#if PS_ADAPTIVE_PERFORMANCE
using UnityEngine.AdaptivePerformance;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// How close the phone is to slowing itself down: 0 cool, 1 throttling, -1 unknown. Asks Adaptive Performance when a provider is running and
    /// Android's own forecast otherwise.
    /// </summary>
    sealed class ThermalMonitor
    {
        const float PollSeconds = 5f;
        float _load = -1f, _next;

        /// <summary>Cheap to read every frame; the system is asked only every few seconds.</summary>
        public float Load { get { if (Time.realtimeSinceStartup >= _next) { _next = Time.realtimeSinceStartup + PollSeconds; _load = Poll(); } return _load; } }

        static float Poll()
        {
#if PS_ADAPTIVE_PERFORMANCE
            IAdaptivePerformance ap = Holder.Instance; if (ap != null && ap.Active) { float level = ap.ThermalStatus.ThermalMetrics.TemperatureLevel; if (level >= 0f) return Mathf.Clamp01(level); }
#endif
            return Headroom();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>Android 11 and later: the share of the way to severe throttling the phone will have gone in this many seconds.</summary>
        const int ForecastSeconds = 10;
        static AndroidJavaObject _power; static bool _unavailable;

        static float Headroom()
        {
            if (_unavailable) return -1f;
            try
            {
                if (_power == null)
                {
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION")) if (version.GetStatic<int>("SDK_INT") < 30) { _unavailable = true; return -1f; }
                    _power = AndroidApplication.currentContext.Call<AndroidJavaObject>("getSystemService", "power");
                }
                float headroom = _power.Call<float>("getThermalHeadroom", ForecastSeconds); return float.IsNaN(headroom) ? -1f : Mathf.Clamp01(headroom);
            }
            catch (Exception e) { _unavailable = true; Debug.LogWarning("Temperature forecast is not available: " + e.Message); return -1f; }
        }
#else
        static float Headroom() => -1f;
#endif
    }
}
