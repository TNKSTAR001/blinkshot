using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>The sun as a light with shadows, the clock every shader reads, what the camera operator does with the exposure, and the finished picture.</summary>
    public sealed class FrameLighting : IGameView
    {
        const float ShadowStep = 0.02f;   // degrees the sun moves before its shadows follow: small enough not to show, rare enough that edges do not crawl
        GameContext _g; GameObject _object; Light _sun; FinishPass _finish; RainRings _rings; readonly PictureLook _look = new PictureLook();
        double _real; float _litFor = -10f; Vector3 _shadowDirection, _sunColor, _lastPosition; CameraMode _lastMode; bool _started, _inside;

        static readonly int ShadowSet = Shader.PropertyToID("_PsSunShadowSet");
        /// <summary>Samples per pixel for a soft edge: first those that look for what casts it, then those that blur it.</summary>
        static Vector4 Taps(QualityLevel q) => q == QualityLevel.Low ? new Vector4(0f, 1f) : q == QualityLevel.Medium ? new Vector4(4f, 4f) : q == QualityLevel.Ultra ? new Vector4(10f, 9f) : new Vector4(6f, 5f);

        public string Name => "frame"; public int Order => 20;
        /// <summary>Light of the sun on a card facing it, before cloud, and the direction toward it. For anything drawn by C# that has to agree.</summary>
        public Vector3 SunColor => _sunColor;
        public Vector3 SunDirection { get; private set; }

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; _object = new GameObject("Sun"); _object.transform.SetParent(g.Root, false); _sun = _object.AddComponent<Light>(); _sun.type = LightType.Directional; _sun.shadows = LightShadows.Soft; _sun.shadowStrength = 1f;
            _started = false; _real = 0.0; _shadowDirection = Vector3.zero; _litFor = -10f; Clock(new FrameInfo { Time = g.Sim.Time }); Sun(g.Sim.Time); yield return 0.4f;
            _finish = FinishPass.Use(); _finish.Main = g.Camera; _finish.Look = _look; if (_finish.Exposure != null) Shader.SetGlobalTexture(PsGlobals.ExposureTex, _finish.Exposure); yield return 0.8f;
            _rings = new RainRings(); FramePasses.Register(_rings); yield return 1f;
        }

        public void OnEvent(in SimEvent e) { }

        public void Frame(in FrameInfo f)
        {
            Clock(f); Sun(f.Time); Operator(f);
            _finish.Main = _g.Camera; _finish.RealDt = Mathf.Max(f.RealDt, 1e-4f); _finish.FrameIndex = f.FrameIndex; _finish.Look = _look; _rings.Set(Rain(), f.Time);
        }

        public void Teardown()
        {
            if (_rings != null) { FramePasses.Unregister(_rings); _rings.Dispose(); _rings = null; }
            if (_finish != null) { FinishPass.Release(); _finish = null; Shader.SetGlobalTexture(PsGlobals.ExposureTex, Texture2D.whiteTexture); }
            if (_object != null) Object.Destroy(_object); _object = null; _sun = null; _g = null;
        }

        // ------------------------------------------------------------ clock and sun

        void Clock(in FrameInfo f)
        {
            _real = (_real + f.RealDt) % 3600.0; Shader.SetGlobalVector(PsGlobals.Time, new Vector4((float)(f.Time % 3600.0), f.SimDt, (float)_real, f.FrameIndex & 1023));
        }

        void Sun(double time)
        {
            SimContext s = _g.Sim; Vector3 d = Conv.V(SolarPosition.Direction(s.District, s.Scenario.StartClock + time)).normalized; float height = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)), share = Daylight.DiscShare(height);
            SunDirection = d; _sunColor = Daylight.Sun(height); Shader.SetGlobalVector(PsGlobals.SunDir, new Vector4(d.x, d.y, d.z, share)); 

            // The light itself only carries the shadows; its colour is there for tools that look at it.
            if (Vector3.Angle(d, _shadowDirection) > ShadowStep || _shadowDirection == Vector3.zero) { _shadowDirection = d; _object.transform.rotation = Quaternion.LookRotation(-d, Vector3.up); }
            float peak = Mathf.Max(_sunColor.x, Mathf.Max(_sunColor.y, Mathf.Max(_sunColor.z, 1e-4f))); _sun.color = new Color(_sunColor.x / peak, _sunColor.y / peak, _sunColor.z / peak).gamma; _sun.intensity = peak;

            // Under the storm no sun reaches the ground, so there is nothing to cast. Look round a little before deciding, and wait before switching off.
            float now = (float)time; if (share > 0f && Lit(s, time)) _litFor = now; if (_litFor > now) _litFor = now; bool cast = share > 0f && now - _litFor < 4f; if (cast != (_sun.shadows != LightShadows.None)) _sun.shadows = cast ? LightShadows.Soft : LightShadows.None;
            Shader.SetGlobalVector(PsGlobals.SunColor, new Vector4(_sunColor.x, _sunColor.y, _sunColor.z, cast ? 1f : 0f)); Shader.SetGlobalVector(ShadowSet, Taps(_g.Quality.Level));
        }

        bool Lit(SimContext s, double time)
        {
            if (s.Weather == null) return true; Vector3 at = _g.View.Position;
            for (int i = 0; i < 5; i++) { float a = i * 1.5708f, r = i == 0 ? 0f : 140f; if (s.Weather.CloudShade(at.x + Mathf.Sin(a) * r, at.z + Mathf.Cos(a) * r, time) < 0.97f) return true; }
            return false;
        }

        float Rain() { IWeather w = _g.Sim.Weather; if (w == null) return 0f; Vector3 p = _g.View.Position; return _g.Sim.SampleAt(Conv.S(p)).RainRate; }

        // ------------------------------------------------------------ the operator

        /// <summary>
        /// Exposes like somebody filming a storm: slowly, for the bright band under the cloud, but never so far down that the road is lost. From a cab the window counts and the dash does not. In the
        /// viewfinder the player's own settings rule. Going from cab to field is one continuous shot; any other change of view is a cut and starts right.
        /// </summary>
        void Operator(in FrameInfo f)
        {
            ViewState v = _g.View; GameSettings set = _g.Settings; ExposurePlan p = ExposurePlan.Outdoors;
            bool inside = v.InsideVehicle && (v.Active == CameraMode.Cockpit || v.Active == CameraMode.Viewfinder), jump = (v.Position - _lastPosition).sqrMagnitude > 64f, between = (v.Active == CameraMode.Cockpit || v.Active == CameraMode.FirstPerson) && (_lastMode == CameraMode.Cockpit || _lastMode == CameraMode.FirstPerson);
            p.Cut = !_started || jump || (v.Active != _lastMode && !between); if (inside != _inside && !p.Cut) p.Open = 1.6f;
            if (inside) { p.Outward = 1f - 0.3f * v.CabOpenness; p.Gain = 1.18f; p.Highlight = 6.5f; }
            if (v.Active == CameraMode.Viewfinder) { p.Fixed = Mathf.Clamp(ExposurePlan.FromPhoto(v.Photo), 0.002f, 400f); p.Cut |= v.Active != _lastMode; p.Close = p.Open = 0.08f; }
            else if (v.Active == CameraMode.ProbeFeed || v.Active == CameraMode.TowerFeed) { p.Follow = 0.8f; p.Close = 0.35f; p.Open = 0.6f; p.Highlight = 4f; }   // small automatic cameras hunt for light quickly
            // The slider is the player's word; reduced motion only sets a lower ceiling.
            float bright = Mathf.Clamp01(set.FlashIntensity); p.FlashLimit = Mathf.Min(1.3f + 12f * bright * bright, set.ReducedMotion ? 2.5f : 100f);
            _look.Exposure = p; _look.Bloom = _g.Quality.Bloom ? 0.035f : 0f; _look.Lens = set.ReducedMotion ? 0.35f : 1f; _look.Plain = v.WorldObscured;
            _started = true; _lastMode = v.Active; _lastPosition = v.Position; _inside = inside;
        }
    }
}
