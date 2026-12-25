using System.Collections.Generic;
using PrairieStatic.Sim;
using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>
    /// The radar as something you can hold: picture below, county on top, yourself in the middle. Drag to move, pinch to zoom, tap to read the value under your finger. The truck's own mark keeps moving
    /// between sweeps, which is the whole point of having it.
    /// </summary>
    public sealed class RadarMap : Control
    {
        struct Mark { public Vector2 At; public RadarMarkerKind Kind; public float Confidence, Reach; public Vector2 Motion; public bool Tapped; }
        struct Spot { public Vector2 At; public Glyph Glyph; public Color32 Color; }
        readonly RadarModel _m; readonly Situation _s; readonly RadarPicture _radar = new RadarPicture(); readonly Picture _picture; readonly Sketch _ground, _county, _over, _self; readonly MapNames _names; readonly DistrictMap _map = new DistrictMap { Buildings = false };
        MapFrame _f; float _scale = 0.021f; Vec2 _centre; Finger _one, _two; Vector2 _pinchMiddle; float _pinchSpread, _travel; int _version = -1; float _refresh; Vector2 _me; float _meTurn; bool _dirty = true, _picked; Vec2 _pick; Label _value, _valueSub; Element _tag; bool _heading; RadarProduct _pickProduct; int _pickVersion;
        readonly List<Mark> _marks = new List<Mark>(24); readonly List<Spot> _spots = new List<Spot>(16); Vector2[] _poly = new Vector2[64]; readonly List<int> _polyFrom = new List<int>(8); readonly List<Color32> _polyColor = new List<Color32>(8); readonly List<bool> _polyRed = new List<bool>(8); int _polyCount; Vector2 _site; float _ring, _ringCount; readonly bool _large; readonly Label[] _ringLabels = new Label[5];
        /// <summary>Keeps yourself in the middle.</summary>
        public bool Follow = true; public System.Action Moved; public System.Action Tapped;

        public RadarMap(Element parent, RadarModel m, Situation s, bool large) : base(parent, "Radar map")
        {
            _m = m; _s = s; _large = large; _scale = large ? 0.03f : 0.021f; Margin = 0f; Backdrop = true; Sticky = true; Mask(); _ground = new Sketch(this, "Paper", (p, w, h) => p.Fill(0f, 0f, w, h, Kit.Ink.Paper)); _picture = new Picture(this, "Sweep"); _picture.Isolate(); _county = new Sketch(this, "County", DrawCounty); _county.Isolate(); _over = new Sketch(this, "Marks", DrawOver); _over.Isolate();
            var names = new Element(this, "Names"); names.Isolate(); _names = new MapNames(names, large ? Type.Small : Type.Tiny); for (int i = 0; i < _ringLabels.Length; i++) _ringLabels[i] = new Label(names, Type.Micro, "", TextAlignmentOptions.Center, 1.2f).In(Kit.Ink.Dim); _self = new Sketch(this, "Self", DrawSelf); _self.Isolate();
            _tag = new Element(this, "Value") { Shown = false }; _tag.Isolate(); new Sketch(_tag, "Plate", (p, w, h) => { p.Fill(0f, 0f, w, h, Kit.Ink.Paper); p.Frame(0f, 0f, w, h, Kit.Ink.RuleStrong); }).Place(0f, 0f, 10f, 10f); _value = new Label(_tag, Type.SmallStrong, "", TextAlignmentOptions.Left, 1.3f); _valueSub = new Label(_tag, Type.Micro, "", TextAlignmentOptions.Left, 1.2f).In(Kit.Ink.Dim);
        }
        public override bool HoldsHorizontal => true; public override bool HoldsVertical => true; public override bool Focusable => false;
        public MapFrame View => _f;
        protected override void Resized() { if (_ground == null) return; _ground.Place(Inner); _picture.Place(Inner); _county.Place(Inner); _over.Place(Inner); _self.Place(Inner); _radar.Resize(Mathf.RoundToInt(W * Kit.M.Scale), Mathf.RoundToInt(H * Kit.M.Scale)); _dirty = true; }
        protected override void Disposed() => _radar.Release();
        public void Zoom(float factor) { _scale = Mathf.Clamp(_scale * factor, 0.0018f, 0.5f); _dirty = true; }
        public void Recentre() { Follow = true; _dirty = true; Moved?.Invoke(); }
        public void Redraw() => _dirty = true;

        public override void Down(Finger f) { if (_one == null) { _one = f; _travel = 0f; } else if (_two == null) { _two = f; Spread(); } }
        void Spread() { _pinchMiddle = (_one.At + _two.At) * 0.5f; _pinchSpread = Mathf.Max(20f, Vector2.Distance(_one.At, _two.At)); }
        public override void Move(Finger f)
        {
            if (_one == null) return; _travel += f.Delta.magnitude;
            if (_two != null)
            {
                Vector2 mid = (_one.At + _two.At) * 0.5f; float spread = Mathf.Max(20f, Vector2.Distance(_one.At, _two.At)), k = Mathf.Clamp(_scale * spread / _pinchSpread, 0.0018f, 0.5f) / _scale; Vector2 origin = new Vector2(AbsX, AbsY);
                // The place between the two fingers stays between them.
                Vec2 held = _f.From(_pinchMiddle - origin); _scale *= k; _pinchSpread = spread; _pinchMiddle = mid; if (Follow && (mid - origin - new Vector2(W * 0.5f, H * 0.5f)).magnitude > 90f || !Follow) { if (Follow) { Follow = false; Moved?.Invoke(); } Frame(held, mid - origin); } _dirty = true; return;
            }
            if (f != _one || _travel < Pointers.Slop) return; if (Follow) { Follow = false; Moved?.Invoke(); } Vec2 a = _f.From(Vector2.zero), b = _f.From(f.Delta); _centre -= b - a; _dirty = true; Settle();
        }
        void Frame(Vec2 held, Vector2 at) { _f = new MapFrame(_centre, _scale, _f.Turn, W, H); Vec2 now = _f.From(at); _centre += held - now; Settle(); }
        void Settle() { _f = new MapFrame(_centre, _scale, _f.Turn, W, H); }
        public override void Up(Finger f) { bool tap = _two == null && f == _one && _travel < Pointers.Slop && f.Since < 0.6f; Lost(f); if (!tap) return; if (Tapped != null) { Tapped(); return; } Vector2 p = f.In(this); Vec2 at = _f.From(p); if (_picked && (_f.To(_pick) - p).magnitude < 44f) _picked = false; else { _picked = true; _pick = at; } Kit.Feel.Detent(); _dirty = true; }
        public override void Lost(Finger f) { if (f == _one) { _one = _two; _two = null; _travel = 100f; } else if (f == _two) { _two = null; _travel = 100f; } }

        /// <summary>Once per frame while visible.</summary>
        public void Frame(SimContext sim, float dt)
        {
            if (sim == null || W <= 1f) return; float turn = _m.HeadingUp ? _s.HeadingDeg * Mathf.Deg2Rad : 0f; if (Follow) { Vec2 to = _s.At.XZ; if (Vec2.Distance(to, _centre) * _scale > Kit.M.Pixel) { _centre = to; _dirty = true; } }
            if (Mathf.Abs(MathX.WrapPi(turn - _f.Turn)) > 0.006f || _f.W != W || _f.H != H || _f.Scale != _scale) _dirty = true; _refresh += dt; if (_version != _m.Version || _refresh > 1f) { _version = _m.Version; _refresh = 0f; _dirty = true; }
            if (_dirty)
            {
                _dirty = false; _f = new MapFrame(_centre, _scale, turn, W, H); _radar.Draw(_f, Kit.M.Scale, _m.Site, _m.Shown, _m.Sweep, _m.Product, _m.Motion, Kit.G.Settings.RadarColors, _m.Store); _picture.Texture = _radar.Output; _picture.Shown = _radar.Output != null; Collect(sim); _county.Redraw(); _over.Redraw(); Names(sim); Pick(sim); _me = new Vector2(-1000f, 0f);
            }
            else if (_picked && (_pickVersion != _m.Version || _pickProduct != _m.Product)) Pick(sim);
            Vector2 me = _f.To(_s.At.XZ); float nose = (_s.OnFoot ? _s.ViewDeg : _s.HeadingDeg) * Mathf.Deg2Rad - _f.Turn; if ((me - _me).sqrMagnitude > 0.2f || Mathf.Abs(nose - _meTurn) > 0.02f) { _me = me; _meTurn = nose; _self.Redraw(); }
        }

        void Collect(SimContext s)
        {
            _map.Take(s.District, s.Roads); _marks.Clear(); _spots.Clear(); _polyFrom.Clear(); _polyColor.Clear(); _polyRed.Clear(); _polyCount = 0; Ink k = Kit.Ink;
            if (_m.Marks && _m.Shown != null) for (int i = 0; i < _m.Shown.Markers.Count && _marks.Count < 24; i++) { RadarMarker r = _m.Shown.Markers[i]; Vector2 a = _f.To(r.Position); if (!_f.Sees(a, 60f)) continue; _marks.Add(new Mark { At = a, Kind = r.Kind, Confidence = r.Confidence, Reach = Mathf.Clamp(r.Diameter * 0.5f * _scale, 12f, 70f), Motion = _f.To(r.Position + r.Motion * 600f) - a }); }
            if (_m.Warnings && s.Comms != null) { IReadOnlyList<WarningArea> all = s.Comms.Warnings; for (int i = 0; i < all.Count; i++) { WarningArea w = all[i]; if (!w.Active || w.Polygon == null || w.Polygon.Length < 3) continue; if (_poly.Length < _polyCount + w.Polygon.Length) System.Array.Resize(ref _poly, (_polyCount + w.Polygon.Length) * 2); _polyFrom.Add(_polyCount); _polyColor.Add(Words.IsRed(w.Kind) ? k.Red : w.Kind == WarningKind.Watch ? k.Dim : k.Amber); _polyRed.Add(w.Kind != WarningKind.Watch); for (int j = 0; j < w.Polygon.Length; j++) _poly[_polyCount++] = _f.To(w.Polygon[j]); } } _polyFrom.Add(_polyCount);
            if (_m.Probes && s.Instruments != null) { IReadOnlyList<ProbeState> p = s.Instruments.Probes; for (int i = 0; i < p.Count; i++) if (p[i].Status == ProbeStatus.Deployed || p[i].Status == ProbeStatus.Displaced) _spots.Add(new Spot { At = _f.To(p[i].Pose.Position.XZ), Glyph = Glyph.Probe, Color = p[i].Status == ProbeStatus.Displaced ? k.Amber : k.Bone }); }
            if (_s.HasGoal) _spots.Add(new Spot { At = _f.To(_s.Goal.XZ), Glyph = Glyph.Flag, Color = k.Bone }); _site = _m.Site != null ? _f.To(_m.Site.Position.XZ) : new Vector2(-1000f, 0f);
            float unit = Kit.Metric ? 1000f : 1609.344f; _ring = unit; foreach (float n in RingSteps) { _ring = n * unit; if (_ring * _scale > (_large ? 110f : 84f)) break; }
        }
        static readonly float[] RingSteps = { 0.25f, 0.5f, 1f, 2f, 5f, 10f, 20f, 50f, 100f };

        void DrawCounty(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; Vector2 me = _f.To(_centre);
            if (_m.Roads) _map.Draw(pen, k, _f, 0.95f); if (_m.Rings) { float most = Mathf.Sqrt(w * w + h * h) * 0.6f; for (int i = 1; i < 8; i++) { float r = i * _ring * _scale; if (r > most) break; pen.Ring(me.x, me.y, r, 1.2f, Ink.Fade(k.Dim, 0.55f)); } }
        }
        void DrawOver(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink;
            for (int i = 0; i + 1 < _polyFrom.Count; i++) { int a = _polyFrom[i], n = _polyFrom[i + 1] - a; Vector2[] p = pen.Scratch(n + 2); for (int j = 0; j < n; j++) p[j] = _poly[a + j]; pen.Path(p, n, _polyRed[i] ? 7f : 4f, Ink.Fade(k.Paper, 0.8f), true); for (int j = 0; j < n; j++) p[j] = _poly[a + j]; pen.Path(p, n, _polyRed[i] ? 3.4f : 2f, _polyColor[i], true); }
            if (_f.Sees(_site, 10f)) { pen.Ring(_site.x, _site.y, 8f, 2f, k.Bone); pen.Disc(_site.x, _site.y, 2.5f, k.Bone); }
            for (int i = 0; i < _marks.Count; i++)
            {
                Mark m = _marks[i]; float x = m.At.x, y = m.At.y; Color32 c = m.Kind == RadarMarkerKind.TornadicRotation || m.Kind == RadarMarkerKind.DebrisSignature ? k.Red : m.Kind == RadarMarkerKind.Rotation ? k.Amber : k.Bone; float r = m.Reach;
                if (m.Kind == RadarMarkerKind.HailCore) { pen.Diamond(x, y, 11f, k.Paper, true); pen.Diamond(x, y, 9f, c, false, 2.4f); continue; } if (m.Kind == RadarMarkerKind.DebrisSignature) { pen.Diamond(x, y, 14f, k.Paper, true); pen.Diamond(x, y, 11f, c, true); continue; }
                // The thin ring is where the turning was seen; the heavy part of it is how sure the computer is.
                pen.Ring(x, y, r, 5f, Ink.Fade(k.Paper, 0.75f)); pen.Ring(x, y, r, 1.6f, c); pen.Arc(x, y, r, 0f, Mathf.PI * 2f * Mathf.Clamp01(m.Confidence), 5f, c); pen.Icon(Glyph.Swap, x, y, 0f, c); if (m.Motion.sqrMagnitude > 900f) { Vector2 d = m.Motion.normalized; float a = Mathf.Atan2(d.x, -d.y); pen.Line(x + d.x * r, y + d.y * r, x + m.Motion.x, y + m.Motion.y, 2.2f, c); for (int t = 1; t <= 3; t++) pen.Line(x + m.Motion.x * t / 4f - d.y * 6f, y + m.Motion.y * t / 4f + d.x * 6f, x + m.Motion.x * t / 4f + d.y * 6f, y + m.Motion.y * t / 4f - d.x * 6f, 2f, c); pen.Head(x + m.Motion.x + d.x * 10f, y + m.Motion.y + d.y * 10f, a, 13f, 6.5f, c); }
            }
            for (int i = 0; i < _spots.Count; i++) { Spot p = _spots[i]; if (!_f.Sees(p.At, 0f)) continue; pen.Fill(p.At.x - 14f, p.At.y - 14f, 28f, 28f, k.Paper); pen.Frame(p.At.x - 14f, p.At.y - 14f, 28f, 28f, p.Color, 2f); pen.Icon(p.Glyph, p.At.x, p.At.y, 21f, p.Color, 2.2f); }
            if (_picked) { Vector2 a = _f.To(_pick); pen.Ring(a.x, a.y, 9f, 4.5f, k.Paper); pen.Ring(a.x, a.y, 9f, 2.2f, k.Bone); pen.Vert(a.x, a.y - 24f, a.y - 9f, k.Bone, 2f); }
            if (_m.HeadingUp) { float x = w - 40f, y = 44f; pen.Disc(x, y, 24f, k.Plate); pen.Ring(x, y, 24f, 1.4f, k.RuleStrong); pen.Icon(Glyph.North, x, y, 32f, k.Bone, 0f, -_f.Turn); }
        }
        void DrawSelf(Pen pen, float w, float h)
        {
            Ink k = Kit.Ink; float x = _me.x, y = _me.y; if (!_f.Sees(_me, 0f)) { Vector2 m = new Vector2(w, h) * 0.5f, d = (_me - m).normalized; float t = Mathf.Min((w * 0.5f - 18f) / Mathf.Max(0.01f, Mathf.Abs(d.x)), (h * 0.5f - 18f) / Mathf.Max(0.01f, Mathf.Abs(d.y))); pen.Head(m.x + d.x * t, m.y + d.y * t, Mathf.Atan2(d.x, -d.y), 20f, 10f, k.Bone); return; }
            Vector2 f = new Vector2(Mathf.Sin(_meTurn), -Mathf.Cos(_meTurn)), r = new Vector2(-f.y, f.x), c = new Vector2(x, y); pen.Triangle(c + f * 20f, c - f * 14f + r * 13f, c - f * 14f - r * 13f, k.Paper); pen.Triangle(c + f * 15f, c - f * 10f + r * 9f, c - f * 10f - r * 9f, k.Bone); pen.Line(x + f.x * 24f, y + f.y * 24f, x + f.x * 46f, y + f.y * 46f, 2f, k.Bone);
        }

        void Names(SimContext s)
        {
            _names.Begin(); Ink k = Kit.Ink; Vector2 me = _f.To(_s.At.XZ); _names.Block(Area.Centered(me.x, me.y, 40f, 40f)); Units u = new Units(Kit.Metric);
            for (int i = 0; i < _ringLabels.Length; i++) { Label l = _ringLabels[i]; float r = (i + 1) * _ring * _scale; bool on = _m.Rings && r < H * 0.5f - 6f && r < 2000f; l.Shown = on; if (!on) continue; Vector2 c = _f.To(_centre); Chars t = Kit.Line.Clear(); float v = (i + 1) * _ring / (u.Metric ? 1000f : 1609.344f); t.Num(v, v < 0.99f ? v < 0.3f ? 2 : 1 : 0).Add(' ').Add(u.FarUnit); l.Set(t); l.Place(c.x + r * 0.707f + 4f, c.y + r * 0.707f - 4f, 64f, l.Line); l.Align = TextAlignmentOptions.Left; _names.Block(new Area(c.x + r * 0.707f, c.y + r * 0.707f - 4f, 64f, l.Line)); }
            if (_m.Roads && s.District != null) { PlaceDef[] p = s.District.Places; for (int i = 0; i < p.Length; i++) if (p[i].Kind == PlaceKind.Town) _names.Put(_f.To(p[i].Position.XZ), p[i].Name, k.Bone, _f); if (_large && _scale > 0.05f) for (int i = 0; i < p.Length; i++) if (p[i].Kind != PlaceKind.Town && p[i].Kind != PlaceKind.ParkingSpot) _names.Put(_f.To(p[i].Position.XZ), p[i].Name, k.Dim, _f); }
            if (_m.Site != null) _names.Put(_site, _m.Site.Code, k.Dim, _f); _names.End();
        }
        void Pick(SimContext s)
        {
            _pickVersion = _m.Version; _pickProduct = _m.Product; _tag.Shown = _picked; if (!_picked) return; float v = _m.ValueAt(_pick, s.Weather, out float up); Units u = new Units(Kit.Metric); _value.Set(RadarModel.Describe(Kit.Line.Clear(), u, _m.Product, v));
            Chars c = Kit.Line.Clear(); u.Distance(c, Vec2.Distance(_pick, _s.At.XZ)).Add(' ').Add(Compass.Point(_s.Bearing(_pick))).Add(" of you"); if (!float.IsNaN(up)) { c.Add(", beam "); u.Height(c, up).Add(" up"); } _valueSub.Set(c); Vector2 a = _f.To(_pick); float w = Mathf.Max(_value.TextWidthCached, _valueSub.TextWidthCached) + 28f, h = _value.Line + _valueSub.Line + 12f, x = Mathf.Clamp(a.x - w * 0.5f, 6f, Mathf.Max(6f, W - w - 6f)), y = a.y - 24f - h < 6f ? a.y + 26f : a.y - 24f - h; _tag.Shown = _f.Sees(a, 0f); _tag.Place(x, y, w, h); _tag.Kids[0].Place(0f, 0f, w, h); _value.Place(14f, 5f, w - 20f, _value.Line); _valueSub.Place(14f, 5f + _value.Line, w - 20f, _valueSub.Line);
        }
    }
}
