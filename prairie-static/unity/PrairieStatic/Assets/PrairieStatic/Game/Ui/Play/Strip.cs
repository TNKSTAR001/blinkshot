using System;
using PrairieStatic.Sim;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// The top edge of the screen in play: a strip of barograph paper with the clock at one end, the truck's readings at the other and the compass between. Fuel, temperature and trouble marks turn up
    /// only when there is something to say.
    /// </summary>
    public sealed class Strip : Element
    {
        readonly Situation _s; readonly Sketch _paper, _chart, _gauges; readonly Barogram _gram = new Barogram(); readonly Label _clock, _half, _pressure, _gust, _speed, _unit, _gear; public readonly Tape Tape; public readonly Button Pause; Area _trace; float _since; readonly float _h; double _gramAt; bool _fuel; int _troubleKey; Vector2 _pen; bool _metric; readonly bool _roomy;
        /// <summary>Seconds of chart on the strip.</summary>
        const float Window = 300f;

        public Strip(Element parent, Situation s, float height, Action pause) : base(parent, "Strip")
        {
            _s = s; _h = height; Metrics m = Kit.M; Solid = true; Ink k = Kit.Ink; float top = m.Safe.Y, h = height - top; _metric = Kit.Metric; _roomy = !m.Compact;
            _paper = new Sketch(this, "Paper", (p, w, ph) => { p.Fill(0f, 0f, w, ph, k.Plate); p.H(0f, w, ph - 0.7f, k.RuleStrong); }); _chart = new Sketch(this, "Chart", DrawChart); _chart.Isolate(); _gauges = new Sketch(this, "Gauges", DrawGauges);
            _clock = new Label(this, Type.Reading, "0:00", TextAlignmentOptions.Left, 1.15f); _half = new Label(this, Type.Micro, "", TextAlignmentOptions.Left, 1.1f).In(k.Dim); _pressure = new Label(this, Type.Value, "", TextAlignmentOptions.Left, 1.15f); _gust = new Label(this, Type.Value, "", TextAlignmentOptions.Left, 1.15f);
            Tape = new Tape(this); Tape.Isolate(); _speed = new Label(this, Type.Reading, "0", TextAlignmentOptions.Right, 1.15f); _unit = new Label(this, Type.Micro, "", TextAlignmentOptions.Left, 1.1f).In(k.Dim); _gear = new Label(this, Type.Reading, "P", TextAlignmentOptions.Center, 1.15f); Pause = new Button(this, null, ButtonKind.Quiet, Glyph.Pause, pause) { GlyphSize = 30f };
            Place(0f, 0f, m.Width, height); _paper.Place(Inner); float x = m.Safe.X, r = m.Safe.Right, mid = top + h * 0.5f, line = _clock.Line, cw = _clock.Size * 2.5f; _clock.Place(x, mid - line * 0.5f, cw, line); _half.Place(x + cw + 1f, mid - _half.Line * 0.5f + 4f, _metric ? 0f : 28f, _half.Line); x += cw + (_metric ? 8f : 34f);
            float tapeW = m.Compact ? 330f : 420f, tapeX = m.Width * 0.5f - tapeW * 0.5f, readW = _pressure.Size * 4.7f; _trace = new Area(x, top + 5f, tapeX - 20f - readW - 26f - x, h - 11f); _chart.Place(_trace.X, _trace.Y, _trace.W + 26f, _trace.H); _pressure.Place(_trace.Right + 30f, mid - _pressure.Line + 3f, readW, _pressure.Line); _gust.Place(_trace.Right + 30f, mid - 3f, readW, _gust.Line);
            Tape.Place(tapeX, top + 2f, tapeW, h - 4f); Pause.Place(r - m.Touch, 0f, m.Touch, height); float gearX = r - m.Touch - 58f; _gear.Place(gearX, mid - line * 0.5f, 52f, line); float unitW = _unit.Size * 2.9f; _unit.Place(gearX - unitW - 4f, mid - _unit.Line * 0.5f + 4f, unitW, _unit.Line); _speed.Place(gearX - unitW - 100f, mid - line * 0.5f, 90f, line); _gauges.Place(tapeX + tapeW + 16f, top, gearX - unitW - 100f - tapeX - tapeW - 16f, h);
            _since = 1f;
        }

        void DrawChart(Pen pen, float w, float h) { float cw = w - 26f; _pen = _gram.Draw(pen, Kit.Ink, 0f, 0f, cw, h, 1f, true, 2.4f); Barogram.Nib(pen, Kit.Ink, _pen, w, h * 0.3f); pen.Vert(0f, 0f, h, Kit.Ink.Rule); }

        void DrawGauges(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float x = w - 8f, y = h * 0.5f, step = 44f; int room = Mathf.FloorToInt((w - 8f) / step); if (_s.Troubles == null) return;
            // Small dash lights, newest nearest the speed. Their story hangs below the strip.
            if (_fuel) { Gauge(pen, x - 62f, y, _s.FuelShare, Glyph.Fuel, _s.FuelShare < 0.12f ? k.Amber : k.Dim); x -= 80f; room -= 2; }
            for (int i = 0; i < _s.Troubles.Count && room > 0; i++, room--) { Trouble t = _s.Troubles[i]; if (t.Kind == TroubleKind.LowFuel && _fuel) { room++; continue; } pen.Icon(t.Mark, x - 18f, y, 28f, t.Red ? k.Red : k.Amber, 2.6f); if (t.Red) pen.Fill(x - 32f, h - 7f, 28f, 4f, k.Red); x -= step; }
        }
        void Gauge(Pen pen, float x, float y, float v, Glyph mark, Color32 c) { pen.Icon(mark, x, y, 24f, c, 2.2f); pen.TicksDown(x + 22f, y - 16f, y + 16f, 8f, 7f, 4, 12f, Kit.Ink.RuleStrong); float at = y + 16f - 32f * v; pen.Head(x + 36f, at, -Mathf.PI * 0.5f, 10f, 5f, c); }

        public void Frame(in FrameInfo f, float reading)
        {
            Chars c = Kit.Line; Units u = new Units(_metric); if (_clock.Set(c.Clear().Clock(_s.Clock, false, _metric)) && !_metric) _half.Set(c.Clear().Add((int)(_s.Clock / 3600.0) % 24 < 12 ? "am" : "pm"));
            _since += f.RealDt; if (_s.Pen.Count > 0 && (_since >= 0.25f || _s.Now < _gramAt)) { _since = 0f; _gramAt = _s.Now; _gram.Take(_s.Pen, _s.Now - Window, _s.Now, Mathf.Max(24, (int)(_trace.W / 3f))); _chart.Redraw(); u.Pressure(c.Clear(), _s.Air.Pressure, false); _pressure.Set(c); float t = _s.Pen.Trend(60f); _pressure.Color = t < -450f ? Kit.Ink.Red : t < -180f ? Kit.Ink.Amber : Kit.Ink.Bone; _gust.Set(u.Speed(c.Clear().Add("G"), _s.Gust, false)); _gust.Color = _s.Gust >= Barogram.RedGust ? Kit.Ink.Red : _s.Gust >= Barogram.AmberGust ? Kit.Ink.Amber : Kit.Ink.Dim; }
            VehicleState t2 = _s.Truck; bool drive = t2 != null; if (drive) { _speed.Set(c.Clear().Num(u.SpeedOf(Mathf.Abs(_s.Speed)), 0)); _unit.Set(c.Clear().Add(u.SpeedUnit)); _speed.Color = _s.OverLimit > 6f ? Kit.Ink.Amber : Kit.Ink.Bone; _gear.Set(GearWord(c.Clear(), t2)); }
            else { _speed.Set(u.Speed(c.Clear(), reading, false)); _unit.Set(c.Clear().Add(u.SpeedUnit)); _speed.Color = reading >= Barogram.RedGust ? Kit.Ink.Red : reading >= Barogram.AmberGust ? Kit.Ink.Amber : Kit.Ink.Bone; }
            bool show = drive || !float.IsNaN(reading); _speed.Shown = show; _unit.Shown = show; _gear.Shown = drive; bool fuel = drive && _s.FuelShare < 0.25f; int key = _s.Troubles.Count; for (int i = 0; i < _s.Troubles.Count; i++) key = key * 31 + (int)_s.Troubles[i].Kind * 2 + (_s.Troubles[i].Red ? 1 : 0); if (fuel) key = key * 31 + (int)(_s.FuelShare * 100f); if (key != _troubleKey || fuel != _fuel) { _troubleKey = key; _fuel = fuel; _gauges.Redraw(); }
        }
        static Chars GearWord(Chars c, VehicleState t) { if (t.Controls.Gear == GearRequest.Park) return c.Add('P'); if (t.Gear < 0 || t.Controls.Gear == GearRequest.Reverse) return c.Add('R'); if (t.Gear == 0) return c.Add('N'); return t.Drive == DriveMode.TwoWheel ? c.Add('D') : t.Drive == DriveMode.FourHigh ? c.Add("4H") : c.Add("4L"); }
    }
}
