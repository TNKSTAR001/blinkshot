using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>One rendered frame. World things use Time, Alpha and SimDt; cameras and interface use RealDt.</summary>
    public struct FrameInfo
    {
        /// <summary>Real seconds since the previous frame, clamped to 0.1 so a stall does not fling anything.</summary>
        public float RealDt;
        /// <summary>Simulated seconds this frame advances the picture by. 0 while paused.</summary>
        public float SimDt;
        /// <summary>Simulation time to draw, between the last two ticks. Pass it to GetCells, GetVortices and Brightness.</summary>
        public double Time;
        /// <summary>0..1 position between the Previous* and current states.</summary>
        public float Alpha;
        public int Tick, FrameIndex;
        public bool Paused;
    }

    /// <summary>
    /// One part of the picture or the sound. Views read the simulation and never change it. Order of calls: Build once per session (stepped so
    /// the loading page keeps moving), then every frame OnEvent for each new simulation event followed by Frame, then Teardown.
    /// </summary>
    public interface IGameView
    {
        string Name { get; }
        /// <summary>Lower runs first within a frame. Camera is 0; anything that needs this frame's camera uses a higher number. See docs/design/GAME.md.</summary>
        int Order { get; }
        /// <summary>Creates what the session needs. Yield 0..1 progress at least every few milliseconds of work.</summary>
        IEnumerator<float> Build(GameContext g);
        void OnEvent(in SimEvent e);
        void Frame(in FrameInfo f);
        void Teardown();
    }

    /// <summary>
    /// A view that outlives sessions: the interface and the sound, which are needed on the title page too. Build runs once at start-up while Sim is null.
    /// SessionChanged follows every start (Sim set, session views built) and every end (Sim null again).
    /// </summary>
    public interface IPersistentView : IGameView
    {
        void SessionChanged(GameContext g);
    }

    /// <summary>
    /// Everything a view may use. One instance for the whole run. Sim and Root belong to the current session and are null outside one; views that live
    /// only during a session can rely on them from Build to Teardown.
    /// </summary>
    public sealed class GameContext
    {
        /// <summary>Read-only by convention: the only way to influence the simulation is Controls.</summary>
        public SimContext Sim;
        public GameSettings Settings;
        public Quality Quality;
        public ControlState Controls;
        public ViewState View;
        public MaterialLibrary Materials;
        public ModelLibrary Models;
        public LightField Lights;
        public ISoundBus Sound;
        public ICaptions Captions;
        public IGameFlow Flow;
        /// <summary>Null until the actors provide one; pages must cope.</summary>
        public IStage Stage;
        /// <summary>Set by the actors while a session is built, null outside one and in builds without them.</summary>
        public IVehicleModels VehicleModels; public IPeopleModels PeopleModels;
        /// <summary>The live radar picture for the tablet on the dashboard, drawn by the interface; null until there is one.</summary>
        public Texture TabletPicture;
        /// <summary>Parent of every object the session creates; destroyed with it.</summary>
        public Transform Root;
        public Camera Camera;

        // Set by the application for the pages; see AppLinks.cs.
        /// <summary>The world of the chase on the outlook page, made ahead of time and standing still at its first moment: sounding, district and options are final. Null until it is ready and outside FlowState.Outlook.</summary>
        public SimContext Outlook;
        /// <summary>The unfinished chase that ResumeSaved would open, or null.</summary>
        public SavedChase Saved;
        /// <summary>Plain messages from the application waiting to be shown.</summary>
        public readonly NoticeBoard Notices = new NoticeBoard();
        /// <summary>Null when no pictures can be kept.</summary>
        public IPhotoAlbum Album;
    }

    public enum FlowState : byte { Boot, Title, Outlook, Loading, Chase, Result, Review }

    /// <summary>What the interface may ask the application to do. Pages that need no session (settings, characters) belong to the interface itself.</summary>
    public interface IGameFlow
    {
        FlowState State { get; }
        /// <summary>0..1 while State is Loading, and a short plain note about what is being prepared.</summary>
        float LoadProgress { get; }
        string LoadNote { get; }
        bool Paused { get; }
        /// <summary>True when an unfinished chase can be picked up from the autosave.</summary>
        bool CanResume { get; }
        /// <summary>Null keeps the scenario's own seed or options.</summary>
        void ShowOutlook(string scenarioId, ulong? seed, ScenarioOptions options);
        void StartChase();
        void ResumeSaved();
        void Retry(bool newSeed);
        void Pause(bool paused);
        void SaveNow();
        void OpenReview();
        void ToTitle();
        /// <summary>Applies changed settings and quality to everything that is running.</summary>
        void SettingsChanged();
    }

    /// <summary>Hands out simulation events exactly once, in order.</summary>
    public sealed class EventCursor
    {
        int _next;
        public void Reset(IEventLog log, bool skipExisting) => _next = skipExisting && log != null ? log.Count : 0;
        public bool TryNext(IEventLog log, out SimEvent e)
        {
            if (log == null || _next >= log.Count) { e = default; return false; }
            e = log[_next++]; return true;
        }
    }
}
