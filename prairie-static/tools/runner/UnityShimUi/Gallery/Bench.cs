using System;
using System.Collections.Generic;
using PrairieStatic.Runner.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PrairieStatic.Runner.Gallery
{
    /// <summary>A screen, a scene and fingers: what a host does around the interface, in the order a host does it.</summary>
    internal sealed class Bench : IDisposable
    {
        public readonly Offscreen Target; public GameObject Root; public Color Background = new Color32(15, 19, 22, 255); readonly List<UiPointer> down = new List<UiPointer>(); UiPointer[] list = new UiPointer[8]; public UiNavigation Navigation;

        public Bench(int width = 1600, int height = 740) { Target = new Offscreen(width, height); GraphicsBackend.Current = new CanvasOnlyBackend { Frame = Paint }; Size(width, height); }
        public void Size(int width, int height) { Target.Resize(width, height); RunnerHost.ScreenWidth = width; RunnerHost.ScreenHeight = height; RunnerHost.SafeArea = new Rect(0f, 0f, width, height); }
        void Paint() { Target.Clear(Background); UiSystem.Render(Target.Width, Target.Height); }

        /// <summary>Empties the scene. A fresh root with an event system is ready afterwards.</summary>
        public void Fresh()
        {
            down.Clear(); if (Root) { Object.DestroyImmediate(Root); } Root = new GameObject("Bench"); var e = new GameObject("Events"); e.transform.SetParent(Root.transform, false); e.AddComponent<EventSystem>(); Step(0f);
        }
        public Canvas Canvas(string name = "Canvas", int order = 0, float scale = 1f)
        {
            var g = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); g.transform.SetParent(Root.transform, false); var c = g.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order; g.GetComponent<CanvasScaler>().scaleFactor = scale; return c;
        }

        public void Step(float seconds = 1f / 60f)
        {
            if (list.Length < down.Count) list = new UiPointer[down.Count]; for (int i = 0; i < down.Count; i++) list[i] = down[i];
            UiSystem.BeginFrame(new ReadOnlySpan<UiPointer>(list, 0, down.Count), Navigation); PlayerLoop.Update(seconds); UiSystem.UpdateCanvases(); for (int i = down.Count - 1; i >= 0; i--) if (!down[i].Down && !down[i].Mouse || down[i].Canceled) down.RemoveAt(i); else if (down[i].Scroll != Vector2.zero) { var p = down[i]; p.Scroll = Vector2.zero; down[i] = p; }
        }
        public void Draw() => PlayerLoop.Render();
        public void Frame(float seconds = 1f / 60f) { Step(seconds); Draw(); }

        int Index(int id) { for (int i = 0; i < down.Count; i++) if (down[i].Id == id) return i; return -1; }
        public void Touch(int id, float x, float y) { var p = new UiPointer { Id = id, Position = new Vector2(x, y), Down = true }; int i = Index(id); if (i < 0) down.Add(p); else down[i] = p; }
        public void Lift(int id, bool canceled = false) { int i = Index(id); if (i < 0) return; var p = down[i]; p.Down = false; p.Canceled = canceled; down[i] = p; }
        public void Mouse(float x, float y, bool pressed, float scroll = 0f) { var p = new UiPointer { Id = -1, Position = new Vector2(x, y), Down = pressed, Mouse = true, Scroll = new Vector2(0f, scroll) }; int i = Index(-1); if (i < 0) down.Add(p); else down[i] = p; }
        public IReadOnlyList<UiPointer> Fingers => down;
        public void Dispose() { if (Root) Object.DestroyImmediate(Root); Target.Dispose(); }
    }
}
