using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>What the last frame cost, for performance pages and tests.</summary>
    public struct UiStats { public int Canvases, DrawCalls, Vertices, RebuiltCanvases, RebuiltGraphics; }

    /// <summary>
    /// The canvas layer as the host sees it. Once per frame: <see cref="BeginFrame"/> before scripts run, <see cref="UpdateCanvases"/> after LateUpdate and
    /// <see cref="Render"/> with the finished frame's framebuffer bound. Nothing is rebuilt, uploaded or allocated in a frame in which nothing changed.
    /// </summary>
    public static class UiSystem
    {
        static readonly List<Graphic> Queue = new List<Graphic>(64), Working = new List<Graphic>(64), Fading = new List<Graphic>(16); static readonly List<Canvas> Order = new List<Canvas>(); static readonly List<Graphic> Nothing = new List<Graphic>();
        static bool installed, orderStale = true; static UiStats stats, last;

        /// <summary>Hooks into scene events and Resources. Runs by itself when the assembly is first used; calling it early is harmless and makes the order certain.</summary>
        [ModuleInitializer]
        internal static void Hook()
        {
            if (installed) return; installed = true; BuiltinShaders.Register(); TMP_FontAsset.RegisterImporters();
            SceneEvents.ParentChanging += t => Broadcast.ParentChanging(t); SceneEvents.ParentChanged += t => { if (t is RectTransform r) r.ParentSettled(); Mark(t); Broadcast.ParentChanged(t); }; SceneEvents.ChildrenChanged += t => Mark(t);
        }
        /// <summary>Call before the game starts. Safe to call again after a test reset the shader library.</summary>
        public static void Install() { Hook(); BuiltinShaders.Register(); }

        public static UiStats Stats => last;

        // ---------------------------------------------------------------- frame

        /// <summary>Routes touches, mouse and directional input. Every finger down must be listed every frame; a mouse stays listed while it hovers.</summary>
        public static void BeginFrame(ReadOnlySpan<UiPointer> pointers, UiNavigation navigation = default)
        {
            var system = EventSystem.current; if (system == null || !system.isActiveAndEnabled) return; system.router.Process(pointers); system.router.Navigate(navigation);
        }

        /// <summary>Applies screen size, runs mesh rebuilds and collects what each canvas draws.</summary>
        public static void UpdateCanvases()
        {
            stats = default; for (int i = 0; i < Canvas.Live.Count; i++) Canvas.Live[i].Refresh(); StepFades(); TextMeshProUGUI.WatchMaterials(); Rebuild();
            if (orderStale) { orderStale = false; Order.Clear(); foreach (var c in Canvas.Live) if (c.StandsAlone) Order.Add(c); Order.Sort(BySorting); for (int i = 0; i < Order.Count; i++) Order[i].renderOrder = i; }
            for (int i = 0; i < Canvas.Live.Count; i++) { var c = Canvas.Live[i]; var s = c.stream; if (s.dirty || s.Moved(c)) { s.Build(c); stats.RebuiltCanvases++; } }
            stats.Canvases = Canvas.Live.Count;
        }
        static readonly Comparison<Canvas> BySorting = (a, b) =>
        {
            // Overlay canvases lie over everything seen through a camera; among the latter the farther one goes first.
            bool ao = a.renderMode == RenderMode.ScreenSpaceOverlay, bo = b.renderMode == RenderMode.ScreenSpaceOverlay; if (ao != bo) return ao ? 1 : -1; int c = a.sortingOrder.CompareTo(b.sortingOrder); if (c != 0) return c; if (!ao) { c = b.planeDistance.CompareTo(a.planeDistance); if (c != 0) return c; } return a.birth.CompareTo(b.birth);
        };

        /// <summary>Regenerates the meshes of changed graphics now.</summary>
        internal static void Rebuild()
        {
            Canvas.RaisePre();
            // Building one graphic may dirty another (a label that resizes its frame); a few rounds settle that.
            for (int round = 0; round < 6 && Queue.Count > 0; round++)
            {
                Working.AddRange(Queue); Queue.Clear(); for (int i = 0; i < Working.Count; i++) Working[i].queued = false;
                for (int i = 0; i < Working.Count; i++) { var g = Working[i]; if (g && g.IsActive()) { try { g.Rebuild(CanvasUpdate.PreRender); } catch (Exception e) when (!PlayerLoop.ThrowOnScriptError) { PlayerLoop.ScriptErrors++; Debug.LogException(e, g); g.MarkClean(); } stats.RebuiltGraphics++; } }
                Working.Clear();
            }
            Canvas.RaiseWill();
        }

        /// <summary>
        /// Draws all canvases over the framebuffer that is bound, which must be width x height. With an sRGB target blending happens in linear light, as in Unity's linear
        /// colour space; for a plain target pass false and the shader encodes. See README.md for the GL state this leaves behind.
        /// </summary>
        public static void Render(int width, int height, bool srgbTarget = true) { UiRenderer.Draw(Order, width, height, srgbTarget, ref stats); last = stats; }
        /// <summary>The GL context is gone with everything in it. The next Render uploads again.</summary>
        public static void ContextLost() => UiRenderer.Forget();

        // ---------------------------------------------------------------- notices from components

        internal static void Enqueue(Graphic g) { if (g.queued) return; g.queued = true; Queue.Add(g); }
        internal static void Animate(Graphic g) { if (!Fading.Contains(g)) Fading.Add(g); }
        static void StepFades() { for (int i = Fading.Count - 1; i >= 0; i--) if (!Fading[i] || !Fading[i].StepTween()) Fading.RemoveAt(i); }

        static void Mark(Transform t)
        {
            for (; !ReferenceEquals(t, null); t = t.parentTr) if (t is RectTransform r && !ReferenceEquals(r.canvas, null)) { r.canvas.stream.dirty = true; return; }
        }
        /// <summary>Something appeared, vanished or changed places.</summary>
        internal static void StructureChanged(Component c) { if (ReferenceEquals(c.go, null)) return; var t = c is Transform self ? self : c.go.tr; Mark(t); if (c is Canvas) { orderStale = true; Mark(t.parentTr); } }
        internal static void OrderChanged() => orderStale = true;
        /// <summary>Same objects, different colour, texture, clip or geometry.</summary>
        internal static void LookChanged(Component c)
        {
            // The opacity of a canvas as a whole is applied while drawing; nothing in it has to be built again.
            if (ReferenceEquals(c.go, null) || c is CanvasGroup && c.go.tr is RectTransform r && !ReferenceEquals(r.canvas, null)) return; Mark(c.go.tr);
        }

        internal static float InheritedAlpha(Transform t)
        {
            float a = 1f; for (; !ReferenceEquals(t, null); t = t.parentTr) if (t is RectTransform r && r.group != null) { a *= r.group.alpha; if (r.group.ignoreParentGroups) break; } return a;
        }
        internal static List<Graphic> GraphicsOf(Canvas c) => c ? c.stream.graphics : Nothing;

        /// <summary>Forgets queues. For tests that throw their scene away.</summary>
        internal static void Reset() { Queue.Clear(); Working.Clear(); Fading.Clear(); Order.Clear(); orderStale = true; }
    }
}
