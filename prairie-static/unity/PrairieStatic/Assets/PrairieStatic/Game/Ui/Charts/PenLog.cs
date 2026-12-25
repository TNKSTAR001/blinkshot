using System;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    public struct PenMark { public double Time; public float Pressure, Gust; }

    /// <summary>
    /// What the pen has written: pressure and gust where the player is, twice a second. A ring of fixed size, so an hour of chasing costs the same as a minute.
    /// </summary>
    public sealed class PenLog
    {
        readonly PenMark[] _ring; int _next, _count; public PenLog(int capacity = 1200) { _ring = new PenMark[capacity]; }
        public int Count => _count;
        /// <summary>0 is the oldest.</summary>
        public PenMark this[int i] => _ring[(_next - _count + i + _ring.Length * 2) % _ring.Length];
        public PenMark Last => _count > 0 ? this[_count - 1] : default;
        public void Clear() { _count = _next = 0; }
        public void Add(double time, float pressure, float gust) { _ring[_next] = new PenMark { Time = time, Pressure = pressure, Gust = gust }; _next = (_next + 1) % _ring.Length; if (_count < _ring.Length) _count++; }
        /// <summary>First entry not older than a time.</summary>
        public int From(double time) { int a = 0, b = _count; while (a < b) { int m = (a + b) / 2; if (this[m].Time < time) a = m + 1; else b = m; } return a; }
        /// <summary>Pressure change over the last few seconds, Pa.</summary>
        public float Trend(float seconds) { if (_count < 2) return 0f; PenMark last = Last; int i = From(last.Time - seconds); return last.Pressure - this[Mathf.Min(i, _count - 1)].Pressure; }
    }

    /// <summary>
    /// The barograph. Pressure is the pen line in the upper lane; gusts are short bars standing on the lower edge, in their own lane with their own scale. Time lines are curved,
    /// because a pen on an arm draws them that way.
    /// </summary>
    public sealed class Barogram
    {
        /// <summary>Gust above which a person has trouble standing, and above which things start to break, m/s.</summary>
        public const float AmberGust = 26f, RedGust = 40f;
        Vector2[] _line = new Vector2[512]; float[] _gust = new float[512]; int _n; float _low, _high; double _from, _to; public float Range { get; private set; } = 800f; bool _ranged;
        public int Points => _n;
        public double From => _from;
        public double To => _to;
        public float High => _high;

        /// <summary>Copies the part of a log that will be drawn. Call in Frame; Draw may run later. buckets: how many columns the chart has room for.</summary>
        public void Take(PenLog log, double from, double to, int buckets) { Begin(from, to, buckets); for (int i = Mathf.Max(0, log.From(from) - 1); i < log.Count; i++) { PenMark m = log[i]; Put(m.Time, m.Pressure, m.Gust); } End(); }

        // ---- from any source, oldest first
        int _buckets; double _width; int _cell; float _sum, _peak; int _have; float _first, _min, _max;
        public void Begin(double from, double to, int buckets)
        {
            _buckets = Mathf.Clamp(buckets, 8, 2000); if (_line.Length < _buckets * 3) { _line = new Vector2[_buckets * 3]; _gust = new float[_buckets * 3]; }
            _from = from; _to = Math.Max(from + 1.0, to); _width = (_to - _from) / _buckets; _n = 0; _cell = int.MinValue; _have = 0; _low = float.MaxValue; _high = float.MinValue;
        }
        public void Put(double time, float pressure, float gust)
        {
            if (time > _to + _width || float.IsNaN(pressure)) return; int cell = (int)Math.Floor(time / _width); if (cell != _cell) { Flush(); _cell = cell; _min = float.MaxValue; _max = float.MinValue; _peak = 0f; _sum = 0f; }
            _have++; _sum += pressure; if (_have == 1) _first = pressure; _min = Mathf.Min(_min, pressure); _max = Mathf.Max(_max, pressure); _peak = Mathf.Max(_peak, gust);
        }
        void Flush()
        {
            if (_have == 0) return; float at = (float)((_cell + 0.5) * _width - _from), mean = _sum / _have; _have = 0; if (_n + 2 >= _line.Length) return;
            // A spike shorter than a column must still show: the column then gets both of its extremes.
            if (_max - _min > 60f && _n > 0) { bool down = _first - _min > _max - _first; Point(at - (float)_width * 0.25f, down ? _min : _max); Point(at + (float)_width * 0.25f, down ? _max : _min); _gust[_n - 1] = 0f; _gust[_n - 2] = _peak; }
            else { Point(at, mean); _gust[_n - 1] = _peak; }
        }
        void Point(float at, float pressure) { _line[_n++] = new Vector2(at, pressure); _low = Mathf.Min(_low, pressure); _high = Mathf.Max(_high, pressure); }
        public void End()
        {
            Flush(); if (_n == 0) { _low = 95900f; _high = 96100f; } float need = 600f; while (need < (_high - _low) * 1.12f) need *= 2f;
            // The scale doubles rather than creeps, and only comes back when there is plenty of room.
            if (!_ranged || need > Range || need < Range * 0.5f) { Range = need; _ranged = true; }
        }

        float Mid => (_high + _low) * 0.5f;
        float PY(float pressure, float top, float h) => top + h * (0.5f - (pressure - Mid) / Range);

        /// <summary>
        /// Draws into a rectangle. minutes: spacing of the time lines. upTo: share of the width already written (1 = all). quiet: only the line, for headings.
        /// Returns the position of the pen.
        /// </summary>
        public Vector2 Draw(Pen pen, Ink ink, float x, float y, float w, float h, float minutes, bool grid, float weight = 2.2f, float gustScale = 45f, bool gusts = true)
        {
            float laneP = gusts ? h * 0.62f : h, topG = y + laneP + 2f, laneG = h - laneP - 2f; double span = _to - _from; if (grid) Paper(pen, ink, x, y, w, h, laneP, minutes, gusts);
            var last = new Vector2(x + w, y + laneP * 0.5f); if (_n == 0) return last; Vector2[] pts = pen.Scratch(_n + 1); float k = (float)(w / span), cell = w / _buckets; int m = 0;
            if (gusts) for (int i = 0; i < _n; i++)
            {
                float g = _gust[i]; if (g <= 0.2f) continue; float gx = x + _line[i].x * k; if (gx < x || gx > x + w) continue; float gh = Mathf.Clamp01(g / gustScale) * laneG;
                Color32 c = g >= RedGust ? ink.Red : g >= AmberGust ? ink.Amber : Ink.Fade(ink.Dim, 0.75f); pen.Fill(gx - cell * 0.28f, topG + laneG - gh, Mathf.Max(pen.Pixel, cell * 0.56f), gh, c);
            }
            for (int i = 0; i < _n; i++) { float px = x + _line[i].x * k; if (px < x - cell || px > x + w + cell) continue; pts[m++] = new Vector2(Mathf.Clamp(px, x, x + w), PY(_line[i].y, y, laneP)); }
            pen.Path(pts, m, weight, ink.Bone); return m > 0 ? pts[m - 1] : last;
        }

        void Paper(Pen pen, Ink ink, float x, float y, float w, float h, float laneP, float minutes, bool gusts)
        {
            Color32 rule = Ink.Fade(ink.Rule, 0.9f); double step = minutes * 60.0, span = _to - _from; float k = (float)(w / span); pen.H(x, x + w, y + laneP * 0.5f, rule); if (gusts) pen.H(x, x + w, y + laneP + 1f, ink.Rule);
            for (double t = Math.Ceiling(_from / step) * step; t < _to; t += step) TimeLine(pen, x + (float)(t - _from) * k, y, h, rule, x, x + w);
        }
        /// <summary>A time line bends the way the pen arm swings.</summary>
        public static void TimeLine(Pen pen, float x, float y, float h, Color32 c, float left, float right)
        {
            float r = h * 2.1f, px = 0f, py = 0f; for (int i = 0; i <= 6; i++) { float v = i / 6f, dy = (v - 0.5f) * h, bx = x + (r - Mathf.Sqrt(r * r - dy * dy)) - h * 0.03f, by = y + v * h; if (i > 0 && bx <= right && px <= right && bx >= left && px >= left) pen.Line(px, py, bx, by, 1.2f, c); px = bx; py = by; }
        }
        /// <summary>The arm and nib at the right end of a live chart.</summary>
        public static void Nib(Pen pen, Ink ink, Vector2 at, float right, float pivotY) { pen.Line(at.x + 7f, at.y, right, pivotY, 1.6f, ink.Dim); pen.Head(at.x - 1f, at.y, -Mathf.PI * 0.5f, 11f, 4.5f, ink.Bone); }
    }
}
