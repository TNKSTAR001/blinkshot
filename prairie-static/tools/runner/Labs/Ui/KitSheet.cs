using System;
using PrairieStatic.Game;
using PrairieStatic.Game.Ui;
using TMPro;
using UnityEngine;
using Button = PrairieStatic.Game.Ui.Button;
using Slider = PrairieStatic.Game.Ui.Slider;
using Type = PrairieStatic.Game.Ui.Type;

namespace PrairieStatic.UiLab
{
    /// <summary>The kit by itself: type, colours, marks and every control in every state.</summary>
    static class KitSheet
    {
        public static void Run(Action<UiKit, Element> fill, GameSettings settings = null, int scene = 0)
        {
            LabInput.Install(); var g = new GameContext { Settings = settings ?? new GameSettings(), Controls = new ControlState(), View = new ViewState() }; var kit = new UiKit(g); kit.Begin(0.016f); var page = new Element(kit.Pages, "Sheet"); page.Place(0f, 0f, kit.M.Width, kit.M.Height); fill(kit, page);
            for (int i = 0; i < 4; i++) { kit.Begin(0.2f); kit.Pointers.Update(LabInput.Current, 0.2f); kit.Focus.Update(LabInput.Current, 0.2f); kit.StepAnimations(); LabHost.Draw(scene, 0.2f, i == 3); } kit.Destroy(); 
        }

        public static void TypeAndColour(UiKit kit, Element p)
        {
            Ink k = kit.Ink; new Sketch(p, "Paper", (pen, w, h) => pen.Fill(0f, 0f, w, h, k.Paper)).Place(p.Inner); float x = 60f, y = 26f; var mark = new Wordmark(p, 104f); mark.Place(x, y, mark.Width, mark.Height); y += mark.Height + 14f;
            (string, TypeStyle)[] all = { ("Two houses, one bolt", Type.Display), ("Bridge at dusk", Type.Title), ("What the pen has written", Type.Heading), ("Body. The wind is out of the south and it is getting darker by the minute.", Type.Body), ("Strong. Turn around at the next gate.", Type.Strong), ("Go chasing", Type.Button), ("Label over a group", Type.Label), ("Small. Gravel until the river, then paved.", Type.Small), ("Tiny tab", Type.Tiny) };
            for (int i = 0; i < all.Length; i++) { var l = new Label(p, all[i].Item2, all[i].Item1); l.Place(x, y, 760f, l.Line); y += l.Line + 6f; }
            float fx = 900f, fy = 40f; (string, TypeStyle)[] fig = { ("957.4", Type.Figure), ("6:42 71 G 48", Type.Reading), ("0123456789 \u2212 3.2 \u00b0", Type.Value), ("18:42:07 1609 m", Type.Note), ("hPa mph \u2191\u2197\u2192\u2198\u2193", Type.Micro) }; foreach (var f in fig) { var l = new Label(p, f.Item2, f.Item1); l.Place(fx, fy, 500f, l.Line); fy += l.Line + 6f; }
            var names = new[] { "Paper", "Raised", "Selected", "Track", "Rule", "RuleStrong", "Bone", "Dim", "Faint", "Amber", "AmberDeep", "Red", "RedDeep", "Water" }; var cs = new[] { k.Paper, k.Raised, k.Selected, k.Track, k.Rule, k.RuleStrong, k.Bone, k.Dim, k.Faint, k.Amber, k.AmberDeep, k.Red, k.RedDeep, k.Water };
            new Sketch(p, "Swatches", (pen, w, h) => { for (int i = 0; i < cs.Length; i++) { float sx = i % 5 * 130f, sy = i / 5 * 92f; pen.Fill(sx, sy, 120f, 56f, cs[i]); pen.Frame(sx, sy, 120f, 56f, k.Rule); } }).Place(fx, 330f, 680f, 300f);
            for (int i = 0; i < names.Length; i++) { var l = new Label(p, Type.Small, names[i]).In(k.Dim); l.Place(fx + i % 5 * 130f, 330f + i / 5 * 92f + 56f, 120f, 30f); }
        }

        public static void Glyphs(UiKit kit, Element p)
        {
            Ink k = kit.Ink; new Sketch(p, "Paper", (pen, w, h) => pen.Fill(0f, 0f, w, h, k.Paper)).Place(p.Inner); int n = Enum.GetValues(typeof(Glyph)).Length - 1, cols = 13; float cw = (p.W - 60f) / cols, ch = (p.H - 20f) / Mathf.Ceil(n / (float)cols);
            new Sketch(p, "Marks", (pen, w, h) => { for (int i = 0; i < n; i++) { float cx = 30f + (i % cols + 0.38f) * cw, cy = 14f + (i / cols + 0.40f) * ch; pen.Icon((Glyph)(i + 1), cx - 6f, cy, 56f, k.Bone); pen.Icon((Glyph)(i + 1), cx + 44f, cy + 12f, 28f, k.Bone); } }).Place(p.Inner);
            for (int i = 0; i < n; i++) { var l = new Label(p, Type.Micro, ((Glyph)(i + 1)).ToString(), TextAlignmentOptions.Center).In(k.Faint); l.Place(30f + i % cols * cw, 14f + (i / cols + 0.40f) * ch + 34f, cw, 24f); }
        }

        public static void Controls(UiKit kit, Element p)
        {
            Ink k = kit.Ink; float t = kit.M.Touch; new Sketch(p, "Paper", (pen, w, h) => pen.Fill(0f, 0f, w, h, k.Paper)).Place(p.Inner); float x = 40f, y = 24f;
            Button B(string text, ButtonKind kind, Glyph g, float w, bool on = true) { var b = new Button(p, text, kind, g) { Enabled = on }; b.Place(x, y, w, t); x += w + 14f; return b; }
            B("Go chasing", ButtonKind.Primary, Glyph.None, 260f); B("Continue", ButtonKind.Plate, Glyph.Play, 260f); B("Not now", ButtonKind.Quiet, Glyph.None, 200f); B("Give up the chase", ButtonKind.Danger, Glyph.None, 320f); B("Not yet", ButtonKind.Plate, Glyph.Lock, 220f, false); B("No", ButtonKind.Primary, Glyph.None, 120f, false);
            x = 40f; y += t + 16f; B("Lights", ButtonKind.Tool, Glyph.Lights, t); B("Wipers", ButtonKind.Tool, Glyph.Wipers, t).On = true; B("Camera", ButtonKind.Tool, Glyph.Camera, t); B("Radar", ButtonKind.Tool, Glyph.Radar, t).Attention = true; B(null, ButtonKind.Tool, Glyph.Horn, t); var a = B("Set the probe down", ButtonKind.Primary, Glyph.Probe, 420f); a.Progress = 0.45f; var l = B("Vesper Plains", ButtonKind.Plate, Glyph.Tower, 420f).Left(); l.Sub = "Sweep 40 s old"; l.Value = "0.5\u00b0";
            x = 40f; y += t + 16f; new Segmented(p, new[] { "Auto", "2H", "4H", "4L" }, 1, null).Place(x, y, 480f, t); var s = new Segmented(p, new[] { "Wheel", "Slider", "Tilt" }, 0, null); s.SetEnabled(2, false); s.Place(560f, y, 460f, t); new Slider(p, 0f, 1f, 0.05f, 0.65f, null) { Rest = 0.8f }.Place(1060f, y, 480f, t);
            y += t + 16f; var sw = new Switch(p, "Captions", "What people say, along the bottom of the screen.", true, null); float need = sw.Need(560f); sw.Place(40f, y, 560f, need); var s2 = new Switch(p, "Left-handed", "Mirrors the wheel and the pedals.", false, null); s2.Place(660f, y, 560f, s2.Need(560f)); y += need + 14f;
            var h1 = new HoldButton(p, Glyph.Bridge, "Cross the bridge", "Four minutes to the river. The low road is under water.", null, null); h1.Place(40f, y, 420f, h1.Need(420f)); h1.Down(new Finger()); h1.Step(0.3f); var h2 = new HoldButton(p, Glyph.Probe, "Leave the camera pod", "It watches, you do not.", "You have no camera pod left.", null); h2.Place(480f, y, 420f, h2.Need(420f)); y += 130f;
            var pressed = new Button(p, "Pressed", ButtonKind.Plate, Glyph.Check); pressed.Place(940f, y - 130f, 240f, t); pressed.Down(new Finger { At = new Vector2(950f, y - 120f) }); var pt = new Button(p, "Horn", ButtonKind.Tool, Glyph.Horn); pt.Place(1200f, y - 130f, t, t); pt.Down(new Finger { At = new Vector2(1210f, y - 120f) });
            new Sketch(p, "Plate", (pen, w, h) => { pen.Fill(0f, 0f, w, h, k.Raised); pen.Corners(0f, 0f, w, h, 22f, k.Bone, 4f); pen.Ticks(10f, w - 10f, 20f, 10f, 8f, 5, 16f, k.Dim); pen.Dashes(10f, 60f, w - 10f, 80f, 12f, 8f, 2f, k.Amber); pen.Arc(60f, 120f, 30f, 0f, 4f, 4f, k.Red); pen.Hatch(120f, 90f, 100f, 50f, 9f, 1.6f, k.Dim); pen.Diamond(260f, 115f, 18f, k.Amber, true); pen.Diamond(310f, 115f, 18f, k.Amber, false); pen.Disc(360f, 115f, 16f, k.Bone); pen.Ring(410f, 115f, 16f, 3f, k.Bone); pen.Sector(480f, 130f, 14f, 34f, -1f, 1f, k.Dim); }).Place(1000f, y - 20f, 560f, 150f);
        }
    }
}
