using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    public enum UnitSystem : byte { UnitedStates, Metric }
    public enum SteeringKind : byte { Wheel, Slider, Tilt }
    public enum RadarPalette : byte { Standard, HighContrast, ColorSafe }

    /// <summary>Player preferences. Stored beside the saves as readable JSON; unknown or damaged values fall back to defaults one by one.</summary>
    public sealed class GameSettings
    {
        // Sound, 0..1
        public float MasterVolume = 1f, WeatherVolume = 1f, VehicleVolume = 0.85f, EffectsVolume = 1f, RadioVolume = 0.9f, InterfaceVolume = 0.6f; public bool Captions = true, SoundCaptions = true, MonoAudio;
        // Comfort, 0..1
        public float CameraShake = 0.7f, HeadMotion = 0.6f, FlashIntensity = 0.8f; public bool ReducedMotion;
        // Controls
        public bool LeftHanded, InvertLook, AssistedDriving = true; public SteeringKind Steering = SteeringKind.Wheel; public float TiltSensitivity = 1f, LookSensitivity = 1f, ControlScale = 1f, Haptics = 0.8f;
        /// <summary>Movable controls: id, then offset from the default place in reference pixels. Empty = default layout.</summary>
        public System.Collections.Generic.SortedDictionary<string, Vector2> ControlOffsets = new System.Collections.Generic.SortedDictionary<string, Vector2>(StringComparer.Ordinal);
        // Display
        public float TextScale = 1f; public bool HighContrastInterface; public RadarPalette RadarColors = RadarPalette.Standard; public UnitSystem Units = UnitSystem.UnitedStates;
        public QualityLevel Quality = QualityLevel.High; public int TargetFps = 60; public bool DynamicResolution = true, DeveloperOverlay;
        /// <summary>With the developer overlay on: plain shapes of what the simulation knows, drawn over the picture.</summary>
        public bool DeveloperShapes;

        public void Save(SaveNode n)
        {
            n.Set("version", 1);
            var s = n.Object("sound"); s.Set("master", MasterVolume).Set("weather", WeatherVolume).Set("vehicle", VehicleVolume).Set("effects", EffectsVolume).Set("radio", RadioVolume).Set("interface", InterfaceVolume)
                .Set("captions", Captions).Set("soundCaptions", SoundCaptions).Set("mono", MonoAudio);
            var c = n.Object("comfort"); c.Set("shake", CameraShake).Set("head", HeadMotion).Set("flash", FlashIntensity).Set("reducedMotion", ReducedMotion);
            var k = n.Object("controls"); k.Set("leftHanded", LeftHanded).Set("invertLook", InvertLook).Set("assist", AssistedDriving).Set("steering", Steering.ToString()).Set("tilt", TiltSensitivity).Set("look", LookSensitivity)
                .Set("scale", ControlScale).Set("haptics", Haptics);
            var o = k.Object("offsets"); foreach (var kv in ControlOffsets) o.Set(kv.Key, new Vec2(kv.Value.x, kv.Value.y));
            var d = n.Object("display"); d.Set("text", TextScale).Set("highContrast", HighContrastInterface).Set("radar", RadarColors.ToString()).Set("units", Units.ToString()).Set("quality", Quality.ToString()).Set("fps", TargetFps)
                .Set("dynamicResolution", DynamicResolution).Set("developer", DeveloperOverlay).Set("developerShapes", DeveloperShapes);
        }

        public static GameSettings Load(SaveNode n)
        {
            var g = new GameSettings(); if (n == null) return g;
            var s = n["sound"]; g.MasterVolume = U(s, "master", g.MasterVolume); g.WeatherVolume = U(s, "weather", g.WeatherVolume); g.VehicleVolume = U(s, "vehicle", g.VehicleVolume); g.EffectsVolume = U(s, "effects", g.EffectsVolume);
            g.RadioVolume = U(s, "radio", g.RadioVolume); g.InterfaceVolume = U(s, "interface", g.InterfaceVolume); g.Captions = s.GetBool("captions", g.Captions); g.SoundCaptions = s.GetBool("soundCaptions", g.SoundCaptions); g.MonoAudio = s.GetBool("mono", g.MonoAudio);
            var c = n["comfort"]; g.CameraShake = U(c, "shake", g.CameraShake); g.HeadMotion = U(c, "head", g.HeadMotion); g.FlashIntensity = U(c, "flash", g.FlashIntensity); g.ReducedMotion = c.GetBool("reducedMotion", g.ReducedMotion);
            var k = n["controls"]; g.LeftHanded = k.GetBool("leftHanded", g.LeftHanded); g.InvertLook = k.GetBool("invertLook", g.InvertLook); g.AssistedDriving = k.GetBool("assist", g.AssistedDriving); g.Steering = E(k, "steering", g.Steering);
            g.TiltSensitivity = R(k, "tilt", g.TiltSensitivity, 0.3f, 2.5f); g.LookSensitivity = R(k, "look", g.LookSensitivity, 0.2f, 3f); g.ControlScale = R(k, "scale", g.ControlScale, 0.7f, 1.5f); g.Haptics = U(k, "haptics", g.Haptics);
            var o = k["offsets"]; foreach (string id in o.Keys) { Vec2 v = o.GetVec2(id); if (Mathf.Abs(v.X) < 4000f && Mathf.Abs(v.Y) < 4000f) g.ControlOffsets[id] = new Vector2(v.X, v.Y); }
            var d = n["display"]; g.TextScale = R(d, "text", g.TextScale, 0.85f, 1.6f); g.HighContrastInterface = d.GetBool("highContrast", g.HighContrastInterface); g.RadarColors = E(d, "radar", g.RadarColors); g.Units = E(d, "units", g.Units);
            g.Quality = E(d, "quality", g.Quality); int fps = d.GetInt("fps", g.TargetFps); g.TargetFps = fps == 30 || fps == 60 || fps == 120 ? fps : 60; g.DynamicResolution = d.GetBool("dynamicResolution", g.DynamicResolution); g.DeveloperOverlay = d.GetBool("developer", false); g.DeveloperShapes = d.GetBool("developerShapes", false);
            return g;
        }

        static float R(SaveNode n, string key, float fallback, float min, float max) { float v = n.GetFloat(key, fallback); return v >= min && v <= max ? v : fallback; }   // NaN fails both comparisons
        static float U(SaveNode n, string key, float fallback) => R(n, key, fallback, 0f, 1f);
        static T E<T>(SaveNode n, string key, T fallback) where T : struct => Enum.TryParse(n.GetString(key), out T v) && Enum.IsDefined(typeof(T), v) ? v : fallback;
    }
}
