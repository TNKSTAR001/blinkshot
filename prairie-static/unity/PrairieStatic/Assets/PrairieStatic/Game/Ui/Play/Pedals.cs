using PrairieStatic.Game.Platform;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// Brake and gas as two plates under one thumb. Higher on the plate is harder on the pedal and the top quarter is all of it, so a stab at the upper half in a panic stops the truck. The thumb
    /// can slide from one to the other without lifting; two thumbs can hold both.
    /// </summary>
    public sealed class Pedals : Control
    {
        readonly Sketch _back, _fill; readonly Label _brakeWord, _gasWord; Finger _a, _b; bool _aBrake, _bBrake; float _brake, _gas, _shownBrake = -1f, _shownGas = -1f; public float Brake => _brake; public float Gas => _gas;
        /// <summary>Set by the truck: the anti-lock system or traction control is working, so the plate shivers.</summary>
        public bool BrakeWorking, GasWorking; const float Gap = 16f;
        public Pedals(Element parent) : base(parent, "Pedals")
        {
            Sticky = true; Margin = 14f; _back = new Sketch(this, "Plates", DrawBack); _fill = new Sketch(this, "Travel", DrawFill); _fill.Isolate(); _brakeWord = new Label(this, Type.Tiny, "Brake", TextAlignmentOptions.Center, 1.2f).In(Kit.Ink.Dim); _gasWord = new Label(this, Type.Tiny, "Gas", TextAlignmentOptions.Center, 1.2f).In(Kit.Ink.Dim);
        }
        public override bool Focusable => false; public override bool HoldsHorizontal => true; public override bool HoldsVertical => true;
        float Plate => (W - Gap) * 0.5f;
        float BrakeX => Kit.M.Mirrored ? Plate + Gap : 0f;
        float GasX => Kit.M.Mirrored ? 0f : Plate + Gap;
        float BrakeTop => H * 0.13f;
        protected override void Resized() { if (_back == null) return; _back.Place(0f, 0f, W, H); _fill.Place(0f, 0f, W, H); _brakeWord.Place(BrakeX, H - 32f, Plate, 26f); _gasWord.Place(GasX, H - 32f, Plate, 26f); }
        void DrawBack(Pen pen, float w, float h) { One(pen, BrakeX, BrakeTop, h - BrakeTop); One(pen, GasX, 0f, h); }
        void One(Pen pen, float x, float y, float h)
        {
            Ink k = Kit.Ink; pen.Fill(x, y, Plate, h, k.PlateLight); pen.Frame(x, y, Plate, h, k.RuleStrong); float foot = y + h - 40f, top = y + 12f; pen.TicksDown(x + Plate - 2f, top, foot, (foot - top) / 12f, -8f, 3, -15f, k.RuleStrong);
        }
        void DrawFill(Pen pen, float w, float h) { Travel(pen, BrakeX, BrakeTop, h - BrakeTop, _brake, BrakeWorking); Travel(pen, GasX, 0f, h, _gas, GasWorking); }
        void Travel(Pen pen, float x, float y, float h, float v, bool working)
        {
            if (v <= 0.005f) return; Ink k = Kit.Ink; float foot = y + h - 40f, top = y + 12f, at = foot - (foot - top) * v; pen.Fill(x + 2f, at, Plate - 4f, y + h - at - 2f, Ink.Fade(k.Bone, 0.34f)); pen.Fill(x, at - 3f, Plate, 6f, k.Bone); if (working) pen.Hatch(x + 2f, at, Plate - 4f, y + h - at - 2f, 16f, 2f, k.Bone);
        }

        bool OnBrake(float x, bool was, bool fresh) { float edge = (Plate + Gap * 0.5f), side = Kit.M.Mirrored ? W - x : x; return fresh ? side < edge : was ? side < edge + 14f : side < edge - 14f; }
        float Amount(Finger f, bool brake) { float y = f.In(this).y, top = brake ? BrakeTop : 0f, foot = H - 40f, u = Mathf.Clamp01((foot + 14f - y) / ((foot - top) * 0.76f)); return Mathf.Max(0.06f, u * (0.55f + 0.45f * u)); }

        public override void Down(Finger f) { if (_a == null) { _a = f; _aBrake = OnBrake(f.In(this).x, false, true); } else if (_b == null) { _b = f; _bBrake = OnBrake(f.In(this).x, false, true); } Kit.Feel.Buzz(HapticKind.Tick, 0.45f); Sum(); }
        public override void Move(Finger f) { if (f == _a) { bool was = _aBrake; _aBrake = OnBrake(f.In(this).x, was, false); if (was != _aBrake) Kit.Feel.Buzz(HapticKind.Tick, 0.45f); } else if (f == _b) _bBrake = OnBrake(f.In(this).x, _bBrake, false); Sum(); }
        public override void Up(Finger f) => Lost(f);
        public override void Lost(Finger f) { if (f == _a) { _a = _b; _aBrake = _bBrake; _b = null; } else if (f == _b) _b = null; Sum(); }
        void Sum()
        {
            _brake = _gas = 0f; if (_a != null) { if (_aBrake) _brake = Amount(_a, true); else _gas = Amount(_a, false); }
            if (_b != null) { if (_bBrake) _brake = Mathf.Max(_brake, Amount(_b, true)); else _gas = Mathf.Max(_gas, Amount(_b, false)); }
            Show(_brake, _gas);
        }
        /// <summary>Shows pedal positions that come from somewhere else.</summary>
        public void Show(float brake, float gas) { if (Mathf.Abs(brake - _shownBrake) < 0.01f && Mathf.Abs(gas - _shownGas) < 0.01f) return; _shownBrake = brake; _shownGas = gas; if (_a == null) { _brake = brake; _gas = gas; } _fill.Redraw(); }
        public bool Held => _a != null;
        public void Reset() { _a = _b = null; _brake = _gas = 0f; _shownBrake = -1f; Show(0f, 0f); }
    }
}
