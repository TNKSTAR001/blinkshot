using System;
using PrairieStatic.Game;
using PrairieStatic.Game.App;
using UnityEngine;
#if !PS_NO_CANVAS
using PrairieStatic.Runner.Ui;
using UnityEngine.EventSystems;
#endif

namespace PrairieStatic.Runner
{
    /// <summary>
    /// The game inside a host without Unity: one definition of how it starts, what happens in a frame and in which order, and how it stops. The console host and the Android host both
    /// go through here, so a picture taken on a build machine shows the frame a phone would show.
    /// </summary>
    public static class GameDriver
    {
        static GameObject _root;
        public static GameApp App { get; private set; }

        /// <summary>The host has already filled in RunnerHost and PlatformServices, and the renderer's context is current.</summary>
        public static GameApp Start(AppSetup setup = null)
        {
            if (App != null) throw new InvalidOperationException("The game is running already."); if (setup != null) AppSetup.Next = setup;
#if !PS_NO_CANVAS
            UiSystem.Install();
#endif
            _root = new GameObject("Prairie Static");
#if !PS_NO_CANVAS
            var events = new GameObject("Event System"); events.transform.SetParent(_root.transform, false); events.AddComponent<EventSystem>();
#endif
            App = _root.AddComponent<GameApp>(); return App;
        }

#if PS_NO_CANVAS
        /// <summary>Scripts, simulation and views for one frame. seconds is the real time since the last one.</summary>
        public static void Update(float seconds) { GameApp.BeginFrame(); PlayerLoop.Update(seconds); }
#else
        public static void Update(float seconds) => Update(seconds, ReadOnlySpan<UiPointer>.Empty, default);
        /// <summary>Scripts, simulation and views for one frame. seconds is the real time since the last one; pointers lists every finger that is down.</summary>
        public static void Update(float seconds, ReadOnlySpan<UiPointer> pointers, UiNavigation navigation)
        {
            GameApp.BeginFrame(); UiSystem.BeginFrame(pointers, navigation); PlayerLoop.Update(seconds); UiSystem.UpdateCanvases();
        }
#endif
        /// <summary>Draws it. May be left out: the next Update then runs its ticks itself.</summary>
        public static void Render() => PlayerLoop.Render();

        /// <summary>The app goes to the background, or comes back.</summary>
        public static void Pause(bool away) { GameApp.BeginFrame(); PlayerLoop.Pause(away); }
        public static void Focus(bool has) { GameApp.BeginFrame(); PlayerLoop.Focus(has); }

        public static void Stop()
        {
            if (App == null) return; GameApp.BeginFrame(); UnityEngine.Object.Destroy(_root); PlayerLoop.Update(0f); _root = null; App = null;
        }
    }
}
