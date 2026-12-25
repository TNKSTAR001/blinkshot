using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Numbers for the people who build the game: where the time goes, what the air does at the camera, what is moving and why the last things broke. Off unless switched on in the settings. Text is rebuilt four
    /// times a second, so the overlay hardly shows up in its own figures.
    /// </summary>
    public sealed class DeveloperOverlay : IDisposable
    {
        const float Every = 0.25f; const int Failures = 5;
        readonly StringBuilder _b = new StringBuilder(2048); readonly SimEvent[] _failed = new SimEvent[Failures]; int _failedAt; float _wait, _frameMs = 16.7f, _worst, _worstNow; readonly VortexState[] _vortices = new VortexState[16]; readonly List<SystemCost> _costs = new List<SystemCost>(32);
        readonly OverlayPanel _panel;

        public DeveloperOverlay(Transform parent) { _panel = new OverlayPanel(parent); }
        /// <summary>The text as shown, for hosts without a screen.</summary>
        public string Text { get; private set; } = "";
        public void Dispose() => _panel.Dispose();

        public void Event(in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.ConnectionFailed: case SimEventType.SectionCollapsed: case SimEventType.EnvelopeBreached: case SimEventType.PoleFailed: case SimEventType.ConductorFailed: case SimEventType.VehicleRollover: case SimEventType.VehicleGlassBroken: case SimEventType.TreeDamaged:
                    _failed[_failedAt++ % Failures] = e; break;
            }
        }

        public void Frame(GameApp app, in FrameInfo f)
        {
            float ms = app.FrameStep * 1000f; _frameMs += (ms - _frameMs) * 0.05f; _worstNow = Mathf.Max(_worstNow, ms); bool on = app.Context.Settings.DeveloperOverlay; _panel.Show(on); if (!on) { _wait = 0f; return; }
            if ((_wait -= f.RealDt) > 0f) return; _wait = Every; _worst = _worstNow; _worstNow = 0f; Write(app, in f); Text = _b.ToString(); _panel.Set(Text);
        }

        void Write(GameApp app, in FrameInfo f)
        {
            GameContext g = app.Context; Platform.IRenderControl r = Platform.PlatformServices.Render; _b.Length = 0;
            Line("frame ").N(_frameMs, "0.0").T(" ms, worst ").N(_worst, "0.0").T(", gpu ").N(r.GpuMilliseconds, "0.0").T(", size ").N(r.RenderScale * 100f, "0").T("%, heat ").N(app.Governor.Heat * 100f, "0").T("%, ").T(app.State.ToString()).End();
            GameSession s = app.Session; if (s == null) { Views(app); return; }
            SimPump p = s.Pump; Line("tick ").N(p.TickMs, "0.00").T(" ms x ").I(p.TicksThisFrame).T(p.Threaded ? " on its own thread, waited " : " inline").T(p.Threaded ? F(p.WaitMs, "0.0") + " ms" : "").T(", #").I(f.Tick).End();
            _costs.Clear(); s.World.Costs(_costs); if (_costs.Count > 0) { _costs.Sort(SystemCost.Dearest); Line("  "); for (int i = 0; i < _costs.Count && i < 8; i++) T(_costs[i].Name).T(" ").N(_costs[i].Milliseconds, "0.00").T("  "); End(); }
            Views(app); if (!s.Announced) return; SimContext c = s.Sim;
            if (c.Weather != null && c.Terrain != null)
            {
                AtmosphereSample a = c.SampleAt(Conv.S(g.View.Position)); float speed = Mathf.Sqrt(a.Wind.X * a.Wind.X + a.Wind.Z * a.Wind.Z), from = Mathf.Repeat(Mathf.Atan2(-a.Wind.X, -a.Wind.Z) * Mathf.Rad2Deg, 360f);
                Line("air at camera ").N(speed, "0.0").T(" m/s from ").N(from, "000").T(", up ").N(a.Wind.Y, "0.0").T(", ").N(a.Pressure * 0.01f, "0.0").T(" hPa, deficit ").N(a.PressureDeficit * 0.01f, "0.0").T(", rain ").N(a.RainRate, "0").T(" mm/h, hail ").N(a.HailSize, "0").T(" mm").End();
            }
            int flying = 0, lying = 0; if (c.Debris != null) for (int i = 0; i < c.Debris.Bodies.Count; i++) if (c.Debris.Bodies[i].Resting) lying++; else flying++;
            Line("debris ").I(flying).T(" flying, ").I(lying).T(" lying; vehicles ").I(c.Vehicles != null ? c.Vehicles.All.Count : 0).T("; fires ").I(c.Fire != null ? c.Fire.Nodes.Count : 0).T("; events ").I(c.Events.Count).End();
            if (c.Vortices != null)
            {
                int n = c.Vortices.GetVortices(f.Time, _vortices);
                for (int i = 0; i < n && i < 5; i++)
                {
                    VortexState v = _vortices[i]; if (v.NodeCount == 0) continue; float d = (Conv.V(v.Foot) - g.View.Position).magnitude;
                    Line("vortex ").I(v.Id).T(" ").T(v.Kind.ToString()).T(" ").T(v.Stage.ToString()).T(": ").N(v.SurfaceVmax, "0").T(" m/s at ground, ").N(v.Vmax, "0").T(" aloft, core ").N(v.Nodes[0].CoreRadius, "0").T(" m, swirl ").N(v.Swirl, "0.00").T(", ").N(d, "0").T(" m away").End();
                }
            }
            for (int i = 0; i < Failures; i++)
            {
                int k = _failedAt - 1 - i; if (k < 0) break; SimEvent e = _failed[k % Failures]; if (e.Type == SimEventType.None) break;
                Line("broke ").N((float)e.Time, "0.0").T(" ").T(e.Type.ToString()).T(" ").T(e.Subject.Kind.ToString()).T(" ").I(e.Subject.Id).T(": ").T(e.Cause.ToString()).T(" by ").T(e.Source.Kind.ToString()).T(" ").I(e.Source.Id).T(", ").N(e.Value0, "0.00").T(" ").N(e.Value1, "0.0").End();
            }
        }

        void Views(GameApp app)
        {
            Line("views "); float all = 0f; foreach (ViewDeck.Slot s in app.Views.Slots) { all += s.Ms; T(s.View.Name).T(" ").T(s.Broken ? "off" : F(s.Ms, "0.00")).T("  "); } T("= ").N(all, "0.00").T(" ms"); End();
        }

        DeveloperOverlay Line(string s) { _b.Append(s); return this; }
        DeveloperOverlay T(string s) { _b.Append(s); return this; }
        DeveloperOverlay I(int v) { _b.Append(v); return this; }
        DeveloperOverlay N(float v, string format) { _b.Append(F(v, format)); return this; }
        void End() => _b.Append('\n');
        static string F(float v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>What one simulation system costs: milliseconds per tick averaged over the last second, the dearest single tick, and all ticks since the world was made or loaded.</summary>
    public struct SystemCost
    {
        public string Name; public float Milliseconds, Worst; public double Total; public static readonly Comparison<SystemCost> Dearest = (a, b) => b.Milliseconds.CompareTo(a.Milliseconds);
    }
}
