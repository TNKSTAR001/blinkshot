using System.Collections.Generic;
using PrairieStatic.Sim;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>What part of the county a map shows. Turn is the compass bearing (radians) that points up.</summary>
    public struct MapFrame
    {
        public Vec2 Centre; public float Scale, W, H, Sin, Cos; float _turn;
        public float Turn { get => _turn; set { _turn = value; Sin = Mathf.Sin(value); Cos = Mathf.Cos(value); } }
        public MapFrame(Vec2 centre, float unitsPerMetre, float turn, float w, float h) { Centre = centre; Scale = unitsPerMetre; W = w; H = h; _turn = turn; Sin = Mathf.Sin(turn); Cos = Mathf.Cos(turn); }
        public Vector2 To(Vec2 p) { float e = p.X - Centre.X, n = p.Y - Centre.Y; return new Vector2(W * 0.5f + (e * Cos - n * Sin) * Scale, H * 0.5f - (e * Sin + n * Cos) * Scale); }
        public Vec2 From(Vector2 s) { float x = (s.x - W * 0.5f) / Scale, y = (H * 0.5f - s.y) / Scale; return new Vec2(Centre.X + x * Cos + y * Sin, Centre.Y - x * Sin + y * Cos); }
        public bool Sees(Vector2 s, float margin) => s.x > -margin && s.y > -margin && s.x < W + margin && s.y < H + margin;
        /// <summary>Fits a rectangle of country into the frame.</summary>
        public static MapFrame Fit(float west, float south, float east, float north, float w, float h, float margin) { float s = Mathf.Min((w - margin * 2f) / Mathf.Max(1f, east - west), (h - margin * 2f) / Mathf.Max(1f, north - south)); return new MapFrame(new Vec2((west + east) * 0.5f, (south + north) * 0.5f), s, 0f, w, h); }
    }

    /// <summary>
    /// The county in ink: section lines, roads by surface, the river, bridges, the town, power lines. Shared by the radar, the outlook and the review, so a road looks the same everywhere.
    /// </summary>
    public sealed class DistrictMap
    {
        DistrictDef _d; readonly List<byte> _closed = new List<byte>(); Vector2[] _p = new Vector2[256];
        public DistrictDef District => _d;
        public bool Buildings = true, Fields, Power;
        /// <summary>Copies closures that a person could know about. Call in Frame before drawing.</summary>
        public void Take(DistrictDef d, IRoads roads) { _d = d; _closed.Clear(); if (d == null) return; for (int i = 0; i < d.Roads.Length; i++) _closed.Add(roads != null && roads.GetStatus(d.Roads[i].Id).Closed ? (byte)1 : (byte)0); }
        public int ClosedCount { get { int n = 0; for (int i = 0; i < _closed.Count; i++) n += _closed[i]; return n; } }

        public void Draw(Pen pen, Ink k, in MapFrame f, float strength = 1f)
        {
            if (_d == null) return; float px = f.Scale; Color32 river = Ink.Fade(k.Water, strength), paved = Ink.Fade(k.RuleStrong, strength), dirt = Ink.Fade(k.Rule, strength);
            if (Fields && px > 0.02f) for (int i = 0; i < _d.Fields.Length; i++) { FieldDef a = _d.Fields[i]; if (a.Crop != CropType.WinterWheat) continue; Vector2 lo = f.To(new Vec2(a.Area.MinX, a.Area.MaxZ)), hi = f.To(new Vec2(a.Area.MaxX, a.Area.MinZ)); if (hi.x < 0f || lo.x > f.W || hi.y < 0f || lo.y > f.H || Mathf.Abs(f.Turn) > 0.01f) continue; float x0 = Mathf.Max(0f, lo.x), y0 = Mathf.Max(0f, lo.y), x1 = Mathf.Min(f.W, hi.x), y1 = Mathf.Min(f.H, hi.y); if (x1 - x0 > 4f && y1 - y0 > 4f) pen.Hatch(x0 + 2f, y0 + 2f, x1 - x0 - 4f, y1 - y0 - 4f, 11f, 1f, Ink.Fade(k.Rule, 0.55f * strength)); }
            if (_d.River != null && _d.River.Centerline != null) Line(pen, f, _d.River.Centerline, Mathf.Clamp(_d.River.Width * px, 2.4f, 40f), river);
            for (int pass = 0; pass < 2; pass++) for (int i = 0; i < _d.Roads.Length; i++)
            {
                RoadDef r = _d.Roads[i]; bool hard = r.Surface == SurfaceType.Asphalt || r.Surface == SurfaceType.Concrete || r.Surface == SurfaceType.BridgeDeck; if (hard != (pass == 1)) continue; if (!hard && px < 0.004f) continue;
                bool shut = i < _closed.Count && _closed[i] != 0; Line(pen, f, r.Points, Mathf.Clamp(r.Width * px * 0.7f, hard ? 2.2f : 1.4f, 12f), shut ? k.Amber : hard ? paved : dirt); if (shut) Cross(pen, k, f, r);
            }
            if (px > 0.03f) for (int i = 0; i < _d.Bridges.Length; i++) { BridgeDef b = _d.Bridges[i]; Vector2 a = f.To(b.Start.XZ), c = f.To(b.End.XZ); if (!f.Sees(a, 40f)) continue; Vector2 d = (c - a).normalized, n = new Vector2(-d.y, d.x) * Mathf.Max(5f, b.Width * px * 0.8f); pen.Line(a.x + n.x, a.y + n.y, c.x + n.x, c.y + n.y, 2f, k.Dim); pen.Line(a.x - n.x, a.y - n.y, c.x - n.x, c.y - n.y, 2f, k.Dim); }
            if (Power && px > 0.03f) for (int i = 0; i < _d.PowerSpans.Length; i++) { PowerSpanDef s = _d.PowerSpans[i]; if (s.Service) continue; Vector2 a, b; if (!Node(s.From, f, out a) || !Node(s.To, f, out b) || !f.Sees(a, 200f)) continue; pen.Line(a.x, a.y, b.x, b.y, 1.2f, dirt); }
            if (Buildings && px > 0.035f) for (int i = 0; i < _d.Structures.Length; i++) { Vector2 a = f.To(_d.Structures[i].Position.XZ); if (!f.Sees(a, 10f)) continue; float s = Mathf.Clamp(14f * px, 4f, 14f); pen.Fill(a.x - s * 0.5f, a.y - s * 0.5f, s, s, paved); }
            else if (px > 0.0015f) for (int i = 0; i < _d.Places.Length; i++) if (_d.Places[i].Kind == PlaceKind.Town) { Vector2 a = f.To(_d.Places[i].Position.XZ); if (f.Sees(a, 10f)) pen.Frame(a.x - 6f, a.y - 6f, 12f, 12f, paved, 2.2f); }
        }
        bool Node(int id, in MapFrame f, out Vector2 at) { for (int i = 0; i < _d.PowerNodes.Length; i++) if (_d.PowerNodes[i].Id == id) { at = f.To(_d.PowerNodes[i].Position.XZ); return true; } at = default; return false; }
        void Line(Pen pen, in MapFrame f, Vec2[] pts, float weight, Color32 c)
        {
            if (pts == null || pts.Length < 2) return; if (_p.Length < pts.Length) _p = new Vector2[pts.Length * 2]; bool any = false; Vector2 last = default; int n = 0;
            for (int i = 0; i < pts.Length; i++) { Vector2 s = f.To(pts[i]); if (i > 0 && Touches(last, s, f)) any = true; if (n == 0 || (s - _p[n - 1]).sqrMagnitude > 1f) _p[n++] = s; last = s; } if (any && n > 1) pen.Path(_p, n, weight, c);
        }
        static bool Touches(Vector2 a, Vector2 b, in MapFrame f) => Mathf.Max(a.x, b.x) > -10f && Mathf.Max(a.y, b.y) > -10f && Mathf.Min(a.x, b.x) < f.W + 10f && Mathf.Min(a.y, b.y) < f.H + 10f;
        void Cross(Pen pen, Ink k, in MapFrame f, RoadDef r) { Vec2 m = r.Points[r.Points.Length / 2]; if (r.Points.Length == 2) m = Vec2.Lerp(r.Points[0], r.Points[1], 0.5f); Vector2 s = f.To(m); if (!f.Sees(s, 10f)) return; pen.Fill(s.x - 11f, s.y - 11f, 22f, 22f, k.Paper); pen.Icon(Glyph.Close, s.x, s.y, 18f, k.Amber, 3f); }
    }

    /// <summary>Names on a map. Labels are reused; the ones that would land on another name or off the edge stay hidden, most important first.</summary>
    public sealed class MapNames
    {
        readonly Element _root; readonly List<Label> _labels = new List<Label>(); readonly List<Area> _taken = new List<Area>(); int _used; readonly TypeStyle _style;
        public MapNames(Element root, in TypeStyle style) { _root = root; _style = style; }
        public void Begin() { _used = 0; _taken.Clear(); }
        /// <summary>Keeps a patch free of names.</summary>
        public void Block(in Area a) => _taken.Add(a);
        public bool Put(Vector2 at, string text, Color32 c, in MapFrame f, float dx = 12f, float dy = -11f)
        {
            if (string.IsNullOrEmpty(text) || !f.Sees(at, 0f)) return false; Label l; if (_used < _labels.Count) l = _labels[_used]; else { l = new Label(_root, _style, "", TextAlignmentOptions.Left, 1.35f); _labels.Add(l); } l.Text = text; float w = l.TextWidthCached, h = l.Line; var a = new Area(at.x + dx, at.y + dy, w, h);
            if (a.Right > f.W - 4f) a.X = at.x - dx - w; if (a.Bottom > f.H - 4f) a.Y = f.H - 4f - h; if (a.Y < 2f) a.Y = 2f; if (a.X < 2f) return false; for (int i = 0; i < _taken.Count; i++) { Area t = _taken[i]; if (a.X < t.Right + 4f && a.Right > t.X - 4f && a.Y < t.Bottom && a.Bottom > t.Y) return false; }
            _taken.Add(a); l.Color = c; l.Place(a); l.Shown = true; _used++; return true;
        }
        public void End() { for (int i = _used; i < _labels.Count; i++) _labels[i].Shown = false; }
    }
}
