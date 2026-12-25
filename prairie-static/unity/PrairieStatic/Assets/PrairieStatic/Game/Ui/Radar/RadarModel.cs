using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// What the workstation is set to and which sweep it is showing. One for the whole interface, so the tablet and the full page always agree and a rebuilt screen comes back as it was.
    /// </summary>
    public sealed class RadarModel
    {
        public const int LoopFrames = 10; const float StepSeconds = 0.36f, HoldSeconds = 1.3f;
        public readonly SweepStore Store = new SweepStore(); public readonly List<RadarScan> Frames = new List<RadarScan>(LoopFrames);
        public RadarProduct Product = RadarProduct.Reflectivity; public int SiteIndex, TiltIndex; public bool Looping { get; private set; } public bool Roads = true, Warnings = true, Marks = true, Probes = true, Rings = true, HeadingUp;
        public RadarSiteDef Site { get; private set; } public RadarScan Shown { get; private set; } public Texture2D Sweep { get; private set; } public int Index { get; private set; } = -1; public bool Online { get; private set; } = true;
        /// <summary>Seconds since the shown sweep was finished.</summary>
        public double Age { get; private set; }
        /// <summary>Which way the storm is going: from the marked rotation when there is one, otherwise from the day's sounding.</summary>
        public Vec2 Motion { get; private set; }
        /// <summary>Changes whenever something on the page has to be drawn again.</summary>
        public int Version { get; private set; }
        SimContext _known; int _count = -1; double _heard; float _step; bool _pinned; int _pickedIndex;

        public void Reset() { Store.Clear(); Frames.Clear(); Shown = null; Sweep = null; Index = -1; _known = null; _count = -1; Site = null; Looping = false; _pinned = false; Version++; }
        public void Choose(RadarProduct p) { if (Product == p) return; Product = p; Version++; }
        public void ChooseTilt(int i) { if (Site == null || Site.Tilts == null) return; i = Mathf.Clamp(i, 0, Site.Tilts.Length - 1); if (i == TiltIndex) return; TiltIndex = i; _count = -1; _pinned = false; Version++; }
        public void ChooseSite(int i) { if (i == SiteIndex) return; SiteIndex = i; TiltIndex = 0; _count = -1; _pinned = false; Version++; }
        public void Loop(bool on) { if (Looping == on) return; Looping = on; _pinned = false; _step = 0f; if (!on) Index = Frames.Count - 1; Version++; }
        /// <summary>Holds one sweep of the loop still.</summary>
        public void Pin(int index) { Looping = false; _pickedIndex = Mathf.Clamp(index, 0, Mathf.Max(0, Frames.Count - 1)); _pinned = _pickedIndex < Frames.Count - 1; Index = _pickedIndex; Version++; }
        public float Tilt => Site != null && Site.Tilts != null && Site.Tilts.Length > 0 ? Site.Tilts[Mathf.Clamp(TiltIndex, 0, Site.Tilts.Length - 1)] : 0.5f;
        /// <summary>The picture is older than two sweeps should take.</summary>
        public bool Old => Site != null && Shown != null && Age > Site.SecondsPerTilt * Mathf.Max(1, Site.Tilts.Length) * 2.2;

        /// <summary>Once per frame while a chase or its review runs. visible: somebody is looking, so textures may be made.</summary>
        public void Frame(SimContext s, double now, float signal, bool visible, float dt)
        {
            if (s == null || s.Radar == null) { if (_known != null) Reset(); return; } if (_known != s) { Reset(); _known = s; }
            IReadOnlyList<RadarSiteDef> sites = s.Radar.Sites; if (sites.Count == 0) return; SiteIndex = Mathf.Clamp(SiteIndex, 0, sites.Count - 1); if (Site != sites[SiteIndex]) { Site = sites[SiteIndex]; _count = -1; Version++; }
            // Without the relay nothing new arrives; what is already on the tablet stays, with its age.
            bool online = signal >= 0.12f && s.Radar.SiteOnline(Site.Id); if (online != Online) { Online = online; Version++; } if (online || now < _heard) _heard = now;
            IReadOnlyList<RadarScan> scans = s.Radar.Scans(Site.Id); if (scans.Count != _count)
            {
                RadarScan was = Frames.Count > 0 ? Frames[Frames.Count - 1] : null; _count = scans.Count; Frames.Clear(); float tilt = Tilt; for (int i = scans.Count - 1; i >= 0 && Frames.Count < LoopFrames; i--) if (Mathf.Abs(scans[i].Tilt - tilt) < 0.05f && scans[i].EndTime <= _heard + 0.01) Frames.Add(scans[i]); Frames.Reverse();
                if (Frames.Count > 0 && Frames[Frames.Count - 1] != was && _pinned) _pickedIndex = Mathf.Max(0, _pickedIndex - (Frames.Count == LoopFrames ? 1 : 0)); Version++;
            }
            else if (Frames.Count > 0 && Frames[Frames.Count - 1].EndTime < _heard - 600.0 && online) _count = -1;
            if (Frames.Count == 0) { Shown = null; Sweep = null; Index = -1; if (Product == RadarProduct.RainTotal && visible) Store.StepRain(s.Weather, s.District, dt); return; }
            if (Looping) { _step += dt; float hold = Index >= Frames.Count - 1 ? HoldSeconds : StepSeconds; if (_step >= hold) { _step = 0f; Index = Index >= Frames.Count - 1 ? 0 : Index + 1; Version++; } Index = Mathf.Clamp(Index, 0, Frames.Count - 1); } else Index = _pinned ? Mathf.Clamp(_pickedIndex, 0, Frames.Count - 1) : Frames.Count - 1;
            if (visible)
            {
                // The older picture stays until the newer one is ready, so nothing flashes.
                RadarScan want = Frames[Index]; if (Looping) for (int i = 0; i < Frames.Count; i++) Store.Get(Frames[i], Site.Nyquist); Texture2D t = Store.Get(want, Site.Nyquist); if (t != null && (Shown != want || Sweep != t)) { Shown = want; Sweep = t; Version++; } Store.Step(); if (Product == RadarProduct.RainTotal) { bool ready = Store.RainReady; Store.StepRain(s.Weather, s.District, dt); if (ready != Store.RainReady) Version++; }
                if (Shown != null && Frames.IndexOf(Shown) < 0) { Shown = null; Sweep = null; Version++; }
            }
            Age = Shown != null ? System.Math.Max(0.0, now - Shown.EndTime) : 0.0; Vec2 m = s.Weather?.Sounding != null ? s.Weather.Sounding.StormMotionRight : default; if (Shown != null) { float best = 0.35f; for (int i = 0; i < Shown.Markers.Count; i++) if (Shown.Markers[i].Kind != RadarMarkerKind.HailCore && Shown.Markers[i].Confidence > best && Vec2.Dot(Shown.Markers[i].Motion, Shown.Markers[i].Motion) > 1f) { best = Shown.Markers[i].Confidence; m = Shown.Markers[i].Motion; } } Motion = m;
        }

        /// <summary>What the radar measured over a place, or not-a-number.</summary>
        public float ValueAt(Vec2 p, IWeather weather, out float beamHeight)
        {
            beamHeight = float.NaN; if (Site == null) return float.NaN; if (Product == RadarProduct.RainTotal) return weather != null ? weather.RainTotal(p.X, p.Y) : float.NaN; if (Shown == null || !RadarGeometry.TryLocate(Site, Shown, p, out int ray, out int gate)) return float.NaN;
            float range = RadarGeometry.GateRange(Shown, gate); beamHeight = RadarGeometry.Rise(Shown.Tilt, range) + Site.AntennaHeight; int i = ray * Shown.Gates + gate;
            switch (Product)
            {
                case RadarProduct.Reflectivity: return Shown.Reflectivity[i]; case RadarProduct.Velocity: return Shown.Velocity[i]; case RadarProduct.CorrelationCoefficient: return Shown.Correlation[i]; case RadarProduct.SpectrumWidth: return Shown.Width[i];
                default: { float v = Shown.Velocity[i]; if (float.IsNaN(v)) return v; Vec2 d = p - Site.Position.XZ; float l = Mathf.Max(1f, d.Length); v -= Vec2.Dot(d, Motion) / l; float n = Site.Nyquist; while (v > n) v -= 2f * n; while (v < -n) v += 2f * n; return v; }
            }
        }
        /// <summary>The value in words: what it is, then what it usually means.</summary>
        public static Chars Describe(Chars c, Units u, RadarProduct p, float v)
        {
            if (float.IsNaN(v)) return c.Add(p == RadarProduct.RainTotal ? "No reading" : "Nothing there");
            switch (p)
            {
                case RadarProduct.Reflectivity: return c.Num(v, 0).Add(" dBZ, ").Add(v < 20f ? "next to nothing" : v < 30f ? "light rain" : v < 40f ? "rain" : v < 50f ? "heavy rain" : v < 57f ? "downpour or small hail" : v < 65f ? "hail" : "big hail");
                case RadarProduct.Velocity: case RadarProduct.StormRelativeVelocity: return Mathf.Abs(v) < 1f ? c.Add("No wind along the beam") : u.Speed(c, Mathf.Abs(v)).Add(v < 0f ? " toward the radar" : " away from the radar");
                case RadarProduct.CorrelationCoefficient: return c.Num(v, 2).Add(v < 0.8f ? ", not rain: something solid" : v < 0.93f ? ", mixed: hail, or bits of things" : ", plain rain");
                case RadarProduct.SpectrumWidth: return u.Speed(c, v).Add(v < 4f ? ", smooth" : v < 8f ? ", bumpy" : ", torn up"); default: return u.Rain(c, v).Add(v < 25f ? " so far" : v < 55f ? ", ditches running" : ", low crossings under");
            }
        }
    }
}
