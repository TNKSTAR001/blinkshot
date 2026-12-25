using System.Collections.Generic;
using PrairieStatic.Game.Platform;
using UnityEngine;
using UnityEngine.UI;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Something that moves for a moment. Returns false when it has come to rest.</summary>
    public interface IAnimated { bool Animate(float dt); }

    /// <summary>
    /// The interface's toolbox: canvas, measurements, colours, type, touches, pad focus, sound and feel. One instance for the whole run. When the screen, the
    /// text size or the hand changes, screens are thrown away and built again from their state, so no widget has to know how to re-arrange itself.
    /// </summary>
    public sealed class UiKit
    {
        internal const AdditionalCanvasShaderChannels Channels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3;

        public readonly GameContext G; public readonly Metrics M = new Metrics(); public readonly Fonts Fonts; public readonly Pointers Pointers; public readonly Focus Focus; public readonly Feel Feel; public readonly Chars Line = new Chars();
        public Ink Ink { get; private set; }
        public readonly RectTransform CanvasRoot; readonly Canvas _canvas; readonly CanvasScaler _scaler; readonly GameObject _go;
        /// <summary>Layers from back to front.</summary>
        public readonly Element Play, Pages, Sheets, Dialogs, Over;
        readonly List<IAnimated> _moving = new List<IAnimated>(32); bool _contrast;
        /// <summary>Real seconds since the interface was made, and in this frame.</summary>
        public float Now { get; private set; }
        public float Dt { get; private set; }
        public bool Still => G.Settings.ReducedMotion;
        public bool Metric => G.Settings.Units == UnitSystem.Metric;
        /// <summary>True while a pad or keyboard is in use: touch controls hide, pages show focus marks.</summary>
        public bool UsingPad { get; private set; }
        /// <summary>Counts rebuilds; a screen built under an older number is out of date.</summary>
        public int Generation { get; private set; }

        public UiKit(GameContext g)
        {
            G = g; _go = new GameObject("Interface", typeof(RectTransform)); Object.DontDestroyOnLoad(_go); _canvas = _go.AddComponent<Canvas>(); _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 100; _canvas.additionalShaderChannels = Channels;
            _scaler = _go.AddComponent<CanvasScaler>(); _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; CanvasRoot = _go.GetComponent<RectTransform>();
            Fonts = new Fonts(); Feel = new Feel(g); Pointers = new Pointers(this); Ink = Ink.For(g.Settings.HighContrastInterface); _contrast = g.Settings.HighContrastInterface; M.Refresh(g.Settings, PlatformServices.Info); _scaler.scaleFactor = M.Scale;
            Play = Layer("In play"); Pages = Layer("Pages"); Sheets = Layer("Sheets"); Dialogs = Layer("Dialogs"); Over = Layer("Over"); Over.Inert = true; Focus = new Focus(this, Over); SizeLayers();
        }
        Element Layer(string name) { var e = new Element(this, null, name); Pointers.AddLayer(e); return e; }
        void SizeLayers() { var a = new Area(0f, 0f, M.Width, M.Height); Play.Place(a); Pages.Place(a); Sheets.Place(a); Dialogs.Place(a); Over.Place(a); }
        public void Destroy() { if (_go != null) Object.Destroy(_go); }
        public bool Visible { set { if (_go.activeSelf != value) _go.SetActive(value); } }

        /// <summary>First thing each frame. True when every screen has to be built again.</summary>
        public bool Begin(float dt)
        {
            Dt = dt; Now += dt; UsingPad = PlatformServices.Input != null && PlatformServices.Input.UsingPad; bool changed = M.Refresh(G.Settings, PlatformServices.Info);
            if (_contrast != G.Settings.HighContrastInterface) { _contrast = G.Settings.HighContrastInterface; Ink = Ink.For(_contrast); changed = true; }
            if (changed) { Pointers.ReleaseAll(); _scaler.scaleFactor = M.Scale; SizeLayers(); Generation++; }
            return changed;
        }
        public void Rebuilt() { Pointers.ReleaseAll(); Generation++; }

        public void Animate(IAnimated a) { if (!_moving.Contains(a)) _moving.Add(a); }
        public void StepAnimations() { for (int i = _moving.Count - 1; i >= 0; i--) if (!_moving[i].Animate(Dt)) _moving.RemoveAt(i); }
        internal void PadIdle() { }
    }
}
