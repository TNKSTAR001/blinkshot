using System;
using System.Collections.Generic;
using System.Diagnostics;
using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PrairieStatic.Game
{
    /// <summary>
    /// The game. The only component a scene needs: creates everything else, owns the frame and decides what comes after what (GameApp.Flow.cs). Hosts and tests set AppSetup.Next before adding it.
    ///
    /// With the simulation on its own thread the world changes hands twice per frame. BeginFrame takes it back before any script runs; ReleasePass gives it away once the frame is on its way to the
    /// graphics chip. In between it stands still, so whatever reads it sees one finished moment. A host that lets the interface handle touches before MonoBehaviour.Update calls BeginFrame itself first.
    /// </summary>
    public sealed partial class GameApp : MonoBehaviour
    {
        public static GameApp Current { get; private set; }
        /// <summary>Waits for the simulation thread. Call before anything touches the world in a new frame; cheap when there is nothing to wait for.</summary>
        public static void BeginFrame() { if (Current != null) Current.Gate(); }
        /// <summary>For a host that does not draw this frame. Drawing it would have given the world to the simulation thread on the way.</summary>
        public static void EndFrame() { if (Current != null) Current.HandOver(Current._g.Camera); }

        readonly GameContext _g = new GameContext(); readonly ViewDeck _deck = new ViewDeck(); readonly ViewCatalog _catalog = new ViewCatalog(); readonly LoadPlan _plan = new LoadPlan(); readonly WorldMaker _maker = new WorldMaker();
        readonly FrameClock _clock = new FrameClock(); readonly ResolutionGovernor _governor = new ResolutionGovernor(); readonly InputRouter _router = new InputRouter(); readonly WorldGuard _guard = new WorldGuard();
        readonly HashSet<IFramePass> _ownPasses = new HashSet<IFramePass>();
        LaunchOptions _launch; IWorldSource _worlds; ISaves _saves; SaveWriter _writer; IFramePacer _pacer; IPlatformInput _input; IPlatformInfo _info; IHaptics _haptics; PlayerHands _hands; ReleasePass _release; Func<string, IPilot> _pilots;
        GameSession _session; Exception _simError; int _frame; bool _worker, _automated, _busyWithPhoto, _screenOn; float _noticeAge, _writeSettingsIn, _frameSeconds;

        public GameContext Context => _g; public LaunchOptions Launch => _launch; public ViewDeck Views => _deck; public ViewCatalog Catalog => _catalog; public GameSession Session => _session; public LoadPlan Loading => _plan;
        /// <summary>True while the simulation thread has the world.</summary>
        public bool WorldAway => _session != null && !_session.Pump.Held;
        public ResolutionGovernor Governor => _governor;

        void Awake()
        {
            if (Current != null && Current != this) { Debug.LogWarning("There is a GameApp already; the second one is ignored."); enabled = false; return; }
            Current = this; AppSetup setup = AppSetup.Take(); _launch = setup.Launch ?? new LaunchOptions(); _automated = _launch.Automated; _worker = _launch.Worker ?? (!_launch.Strict && SystemInfo.processorCount >= 4);
            _worlds = setup.Worlds ?? DefaultWorlds(); _saves = setup.Saves ?? (_automated ? new MemorySaves() : DefaultSaves()); _writer = new SaveWriter(_saves); _pacer = setup.Pacer ?? new PlainPacer(); _pilots = setup.Pilots ?? DefaultPilots();
            _input = PlatformServices.Input ?? NoInput.Instance; _info = PlatformServices.Info ?? new PlainInfo(); _haptics = PlatformServices.Haptics ?? NoHaptics.Instance;
            if (gameObject.GetComponent<FrameGate>() == null) gameObject.AddComponent<FrameGate>();

            _g.Settings = new GameSettings(); _g.Quality = Quality.For(_g.Settings.Quality); _g.Controls = new ControlState(); _g.View = new ViewState(); _g.Materials = new MaterialLibrary(); _g.Models = new ModelLibrary(_g.Materials); _g.Lights = new LightField();
            _g.Sound = SilentSound.Instance; _g.Captions = NoCaptions.Instance; _g.Flow = this; _g.Camera = MakeCamera(); _hands = new PlayerHands(_g);
            (setup.Views ?? GameViews.Fill)(_catalog); if (!Shows("camera")) _catalog.Session("plain camera", () => new PlainDirector(), true);
            DebugParts bare = (Shows("land") ? 0 : DebugParts.Ground) | (Shows("structures") ? 0 : DebugParts.Structures) | (Shows("actors") ? 0 : DebugParts.Actors) | (Shows("storm") ? 0 : DebugParts.Air); if (_launch.Only.Count > 0 && !_launch.DebugView) bare = DebugParts.None;
            _catalog.Session("debug", () => new DebugView(bare, () => _launch.DebugView || (_g.Settings.DeveloperOverlay && _g.Settings.DeveloperShapes)), true);
            _clock.Smooth = !_automated; _release = new ReleasePass(HandOver); FramePasses.Register(_release); _ownPasses.Add(_release);
            BeginAutomation(setup); StartWork(Boot());
        }

        bool Shows(string view) => _catalog.Has(view) && _launch.Wants(view, false);

        Camera MakeCamera()
        {
            var go = new GameObject("Camera") { tag = "MainCamera" }; go.transform.SetParent(transform, false); Camera c = go.AddComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.010f, 0.012f, 0.015f, 1f); c.nearClipPlane = 0.08f; c.farClipPlane = 14000f; c.fieldOfView = 55f; c.allowHDR = true; c.allowMSAA = false; c.useOcclusionCulling = false; return c;
        }

        void Update() { if (Current == this) Step(Time.unscaledDeltaTime); }

        /// <summary>One frame of the game up to the point where the camera renders. seconds is the real time since the last one.</summary>
        public void Step(float seconds)
        {
            Gate(); _frame++; float real = Mathf.Clamp(seconds, 0f, 0.1f); _frameSeconds = seconds; _input.Update(); _auto?.Begin();
            TakeRequest(); PollOutlook(); Work(); if (_simError != null) SimulationFailed();

            bool playing = _state == FlowState.Chase && !_paused && Live; _router.OwnsBack = !_catalog.Has("interface") || !_launch.Interface;
            if (_session == null || _session.Pump.Pilot == null) _router.Update(_g, _input, real, playing); else FollowPilot();
            FrameInfo f = Advance(seconds, real);

            _g.Lights.Begin(_g.View.Position, _g.Quality.LocalLights);
            if (Live) { while (_session.Events.TryNext(_g.Sim.Events, out SimEvent e)) { _photos?.Event(in e); _overlay?.Event(in e); _deck.Event(in e); } }
            _deck.Frame(in f, Live || _warming > 0, int.MinValue, 99); _g.Lights.Upload(); _deck.Frame(in f, Live || _warming > 0, 100, int.MaxValue);
            if (Live) _photos?.Frame(_g, ExposePhoto); KeepUp(in f); Pace(in f); _overlay?.Frame(this, in f);
        }

        /// <summary>The session is complete: its views are built and it is on screen.</summary>
        bool Live => _session != null && _session.Announced;

        FrameInfo Advance(float seconds, float real)
        {
            float rate = WorldRate(real), step = _clock.Step(seconds) * rate; var f = new FrameInfo { RealDt = real, FrameIndex = _frame, Paused = rate <= 0f, Alpha = 1f };
            if (_session == null) return f; SimPump pump = _session.Pump;
            if (Live) { try { pump.Advance(step); } catch (Exception e) { _simError = e; } } else pump.Advance(0f);
            f.SimDt = pump.SimDt; f.Time = pump.Time; f.Alpha = pump.Alpha; f.Tick = _session.Sim.Tick; return f;
        }

        /// <summary>How fast time passes in the world: it stands still under a pause and in the review, and comes gently to rest behind the result.</summary>
        float WorldRate(float real)
        {
            if (!Live || _simError != null) return 0f;
            switch (_state)
            {
                case FlowState.Title: case FlowState.Outlook: return _session.Ticket.Backdrop ? 1f : 0f;
                case FlowState.Chase: _rest = 1f; return _paused ? 0f : 1f;
                case FlowState.Result: _rest = Mathf.Max(0f, _rest - real / 1.4f); return _rest * _rest;
                default: return 0f;
            }
        }
        float _rest = 1f;

        void Gate()
        {
            _guard.Open(); if (_session == null || _session.Pump.Held) return; try { _session.Pump.Hold(); } catch (Exception e) { _simError = e; }
        }

        /// <summary>From here to the next BeginFrame the world belongs to the simulation thread.</summary>
        void HandOver(Camera camera)
        {
            if (_busyWithPhoto || camera != _g.Camera || !Live || _simError != null) return;
            if (_launch.Strict) { _guard.Close(_session.Sim); return; }
            float rate = _state == FlowState.Chase ? _paused ? 0f : 1f : _state == FlowState.Title || _state == FlowState.Outlook ? _session.Ticket.Backdrop ? 1f : 0f : 0f; if (rate <= 0f) return;
            _session.Pump.Release(_clock.Next);
        }

        /// <summary>Frame rate, resolution, heat and the screen's own sleep timer.</summary>
        void Pace(in FrameInfo f)
        {
            IRenderControl render = PlatformServices.Render; if (_automated) return;
            float scale = render.RenderScale, want = _governor.Update(_g.Quality, scale, _frameSeconds, render.GpuMilliseconds, _pacer.CpuMilliseconds, _info.ThermalLoad, _g.Settings.DynamicResolution && Live);
            if (_launch.RenderScale > 0f) want = _launch.RenderScale; if (Mathf.Abs(want - scale) > 0.001f) render.RenderScale = want;
            if (_governor.Fps != _fpsNow) { _fpsNow = _governor.Fps; _pacer.SetTarget(_fpsNow); _clock.Expect(_fpsNow); }
            bool on = _state == FlowState.Chase && !_paused || _state == FlowState.Loading; if (on != _screenOn) { _screenOn = on; _info.KeepScreenOn(on); }
        }
        int _fpsNow;

        void OnApplicationPause(bool away) { if (away && Current == this) StepAside(); }
        /// <summary>A call, the notification shade, another window: nobody is driving, so stop.</summary>
        void OnApplicationFocus(bool focused) { if (!focused && Current == this && !_automated && !Application.isEditor) StepAside(); }

        /// <summary>
        /// The game may be frozen or killed at any moment after this returns, so everything worth keeping goes to disk now. Android allows a few seconds; the wait ends well before that, and whatever
        /// is still being written then is finished by its own thread, or leaves the previous complete save in place.
        /// </summary>
        void StepAside()
        {
            Gate(); _haptics.Stop(); _g.Controls.Release(); if (_state == FlowState.Chase) _paused = true;
            if (_simError == null && Live) { if (_session.Finished) Settle(); else if (_session.Counts) SaveChase(false); }
            WriteSettings(); if (!_writer.Flush(2500)) Debug.LogWarning("The last save was still being written when the game had to make way.");
        }

        void OnDestroy()
        {
            if (Current != this) return; StepAside(); StopWork(); DropOutlook(); EndSession(); _photos?.Dispose(); _overlay?.Dispose(); _deck.DropAll(); _guard.Open(); FramePasses.Unregister(_release); _writer.Stop(); _maker.Stop(); Current = null;
        }
    }
}
