using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Which part of a building a piece of geometry belongs to; each is drawn or left out as a whole.</summary>
    public enum Layer : byte
    {
        /// <summary>What is seen from the road.</summary>
        Shell,
        /// <summary>Framing, sheathing, insulation: seen once something is missing, or always in open buildings.</summary>
        Core,
        /// <summary>Partitions, ceilings, floors, furniture.</summary>
        Rooms,
        /// <summary>Window panes and the shards that replace them.</summary>
        Glass,
        /// <summary>Everything outside in few triangles and one colour per piece.</summary>
        Far,
        /// <summary>Framing in few triangles.</summary>
        FarCore,
        Count
    }

    /// <summary>
    /// Turns a component into triangles. The same call serves the standing building, the loosened piece and the one in the air, because vertices
    /// are stored in the component's own frame. Split by subject: this file chooses, Openings draws windows and doors, Steel draws bridge members and lattices.
    /// </summary>
    public sealed partial class ComponentMesher
    {
        public readonly PieceBuffer[] Layers = new PieceBuffer[(int)Layer.Count]; readonly ComponentSheets[] _sheets = new ComponentSheets[(int)Layer.Count];
        /// <summary>Colours the far version needs, in the order their numbers were handed out.</summary>
        public readonly List<Look> FarLooks = new List<Look>();
        readonly ComponentShape _shape = new ComponentShape(); readonly List<Vec2> _outline = new List<Vec2>(); readonly List<Vector2> _points = new List<Vector2>();
        StructureArchetype _a; bool[] _covered; int[] _roomBehind; readonly Dictionary<Vector3Int, float> _phases = new Dictionary<Vector3Int, float>();
        ComponentDef _c; ComponentStyle _style; string _name; int _room; uint _seed;

        public ComponentMesher() { for (int i = 0; i < Layers.Length; i++) { Layers[i] = new PieceBuffer(); _sheets[i] = new ComponentSheets(Layers[i]); } }

        /// <summary>Looks the whole building over: what covers what, which room lies behind a wall, where courses start.</summary>
        public void Begin(StructureArchetype a)
        {
            _a = a; foreach (PieceBuffer b in Layers) b.Clear(); FarLooks.Clear(); Remainders.Clear(); _phases.Clear(); int n = a.Components.Length; _covered = new bool[n]; _roomBehind = new int[n];
            foreach (ComponentDef c in a.Components)
            {
                if (IsCover(c.Kind)) foreach (int s in c.SupportedBy) if (s >= 0 && s < n) _covered[s] = true; _roomBehind[c.Id] = c.Room >= 0 ? c.Room : RoomBehind(c);
                if (c.Kind == ComponentKind.Siding || c.Kind == ComponentKind.RoofCover) { Vector3Int key = Plane(c); float low = ComponentSheets.Place(c).y - c.HalfExtents.Y; if (!_phases.TryGetValue(key, out float p) || low < p) _phases[key] = low; }
            }
        }
        internal static bool IsCover(ComponentKind k) => k == ComponentKind.Siding || k == ComponentKind.RoofCover || k == ComponentKind.WallSheathing || k == ComponentKind.MetalWallPanel || k == ComponentKind.MetalRoofPanel || k == ComponentKind.Gable || k == ComponentKind.RoofDeck;
        /// <summary>Panels that face the same way share their courses. Walls start at the ground so that corners meet; every roof slope starts at its own eave.</summary>
        static Vector3Int Plane(ComponentDef c) { Vec3 n = c.Local.Rotation.Forward; return Mathf.Abs(n.Y) < 0.3f ? Vector3Int.zero : new Vector3Int(Mathf.RoundToInt(n.X * 20f), Mathf.RoundToInt(n.Y * 20f), Mathf.RoundToInt(n.Z * 20f) + 1000 * Mathf.RoundToInt(Vec3.Dot(n, c.Local.Position) * 2f)); }
        /// <summary>Room just inside a wall: the one whose box holds a point 0.3 m behind the panel.</summary>
        int RoomBehind(ComponentDef c)
        {
            Vec3 p = c.Local.Position - c.Local.Rotation.Forward * (c.HalfExtents.Z + 0.3f); int best = -1; float closest = 1.2f;
            foreach (RoomDef r in _a.Rooms) { if (r.Attic) continue; Vec3 d = p - r.Center; float out1 = Mathf.Max(Mathf.Abs(d.X) - r.HalfExtents.X, Mathf.Max(Mathf.Abs(d.Y) - r.HalfExtents.Y, Mathf.Abs(d.Z) - r.HalfExtents.Z)); if (out1 < closest) { closest = out1; best = r.Id; } } return best;
        }

        public static Layer LayerOf(ComponentDef c, bool covered)
        {
            switch (c.Kind)
            {
                case ComponentKind.WallSheathing: case ComponentKind.RoofDeck: case ComponentKind.Gable: return covered ? Layer.Core : Layer.Shell;
                case ComponentKind.WallFrame: return c.Material == MaterialKind.Concrete || c.Material == MaterialKind.Brick ? Layer.Shell : Layer.Core;
                case ComponentKind.Truss: case ComponentKind.SillPlate: case ComponentKind.Purlin: case ComponentKind.Girt: case ComponentKind.Post: case ComponentKind.Brace: case ComponentKind.FloorJoists: case ComponentKind.FloorDeck: return Layer.Core;
                case ComponentKind.InteriorWall: case ComponentKind.Ceiling: case ComponentKind.Furnishing: return Layer.Rooms;
                case ComponentKind.Stairs: return c.Room >= 0 ? Layer.Rooms : Layer.Shell; default: return Layer.Shell;
            }
        }

        public void Add(int index)
        {
            _c = _a.Components[index]; _style = new ComponentStyle(_c.Style); _name = _style.Name; _room = _roomBehind[index]; _seed = Hash((uint)index * 7919u + 17u); foreach (PieceBuffer b in Layers) { b.Piece = index; b.Extra = 0f; b.Place(Vector3.zero, Quaternion.identity); b.UvOffset = Vector2.zero; b.Cell = 1e9f; b.Wear = b.Water = b.Streak = 0; }
            Layer layer = LayerOf(_c, _covered[index]); Fine(layer); Coarse(layer == Layer.Shell ? Layer.Far : Layer.FarCore);
        }

        /// <summary>Layer of a component and whether something else covers it. Valid after Begin.</summary>
        public Layer LayerOfPiece(int index, out bool covered) { covered = _covered[index]; return LayerOf(_a.Components[index], covered); }
        public int[] RoomsBehind() => (int[])_roomBehind.Clone();
        /// <summary>What belongs to the building as a whole rather than to one component. Call after the last Add.</summary>
        public void End() { }

        // ------------------------------------------------------------ near

        void Fine(Layer layer)
        {
            PieceBuffer b = Layers[(int)layer]; Vec3 h = _c.HalfExtents;
            switch (_name)
            {
                case "lap-siding": { ComponentSheets s = Sheet(layer, Finish.Vinyl, Paint.Wall); s.Courses(_style.Get("exposure", 0.1f), 0.1016f, 0.010f, true); return; }
                case "clapboard":
                    {
                        float back = _style.Get("back", 0f); ComponentSheets s = Sheet(layer, Finish.Clapboard, Paint.Wall); s.Courses(_style.Get("exposure", 0.1143f), 0.1143f, 0.013f, back <= 0f);
                        if (back > 0f) { ComponentSheets k = Sheet(Layer.Core, Finish.Plank, Paint.None); k.Slab(-h.Z, -h.Z + back, true, true, true); } return;
                    }
                case "shingles": case "shingles-architectural": Sheet(layer, Finish.Shingle, Paint.Roof).Courses(0.1306f, 0.1306f, 0.0055f, true); return;
                case "corrugated": { Look look = Look.Of(_c, _name, SolidTone.Main, _c.Material, _room); Sheet(layer, look.Finish, look.Paint).Waves(0.0675f, Mathf.Min(0.0085f, h.Z), 4); return; }
                case "brick-veneer": case "block": { Look look = Look.Of(_c, _name, SolidTone.Main, _c.Material, _room); ComponentSheets s = Sheet(layer, look.Finish, look.Paint); b.Cell = 0.65f; s.Slab(true, true, true); return; }
                case "stud-wall": case "stud-wall-header": case "stud-wall-cripple": case "stud-gable": StudWall(); return;
                case "interior-wall": Partition(); return;
                case "ceiling-board": { ComponentSheets s = Sheet(Layer.Rooms, Finish.Drywall, Paint.None); b.Cell = 0.9f; s.Slab(true, true, true); return; }
                case "window-double-hung": case "window-slider": case "window-picture": case "window-storefront": case "window-industrial": Opening(layer); return;
                case "door-panel": case "door-glass-slider": case "door-storefront": case "garage-sectional": case "door-sliding-barn": Opening(layer); return;
                case "laced": case "laced-box": case "channel-pair": case "i-beam": case "angle": case "angle-pair": case "eyebar": case "mast-lattice": Steel(layer); return;
                case "silo-ring": case "tank-shell": case "tank-riser": case "cone": case "tank-bowl": case "pole": case "pipe": Round(layer); return;
            }
            if (IsPanel(_c)) { Look look = Look.Of(_c, _name, SolidTone.Main, _c.Material, _room); if (look.Finish != Finish.Lumber && look.Finish != Finish.Painted) { ComponentSheets s = Sheet(layer, look.Finish, look.Paint); if (layer != Layer.Core) b.Cell = 0.8f; s.Slab(true, true, true); return; } }
            ComponentShapes.Build(_c, _shape, true); Solids(layer, Bevel());
        }
        /// <summary>Thin compared with both other sides: a sheet of something rather than a bar or a block.</summary>
        static bool IsPanel(ComponentDef c) { Vec3 h = c.HalfExtents; return h.Z < 0.12f * Mathf.Min(h.X, h.Y) && c.Kind != ComponentKind.Truss; }
        float Bevel()
        {
            switch (_c.Kind) { case ComponentKind.PorchPost: case ComponentKind.Stairs: case ComponentKind.PorchRoof: case ComponentKind.Fascia: case ComponentKind.Post: case ComponentKind.Furnishing: case ComponentKind.Beam: case ComponentKind.Pier: case ComponentKind.Foundation: return 0.006f; case ComponentKind.Siding: case ComponentKind.SignPanel: return 0.004f; default: return 0f; }
        }

        ComponentSheets Sheet(Layer layer, string finish, Paint paint)
        {
            PieceBuffer b = Layers[(int)layer]; b.Finish = finish; b.Extra = (int)paint; b.Grain = Finish.Of(finish).Grain; b.UvOffset = Vector2.zero; ComponentSheets s = _sheets[(int)layer]; s.Begin(_c, _style, _outline); s.Phase = _phases.TryGetValue(Plane(_c), out float p) && (_c.Kind == ComponentKind.Siding || _c.Kind == ComponentKind.RoofCover) ? p : 0f; return s;
        }

        /// <summary>Everything in _shape, each solid with its finish.</summary>
        void Solids(Layer layer, float bevel) { for (int i = 0; i < _shape.Parts.Count; i++) { SolidPart p = _shape.Parts[i]; if (p.Tone == SolidTone.Glass) continue; Look look = Look.Of(_c, _name, p.Tone, p.Material, _room); Solid(Layers[(int)layer], p, look, bevel, i); } }

        void Solid(PieceBuffer b, in SolidPart p, Look look, float bevel, int number)
        {
            Finish f = Finish.Of(look.Finish); b.Finish = look.Finish; b.Extra = (int)look.Paint; b.Grain = f.Grain; b.Place(Conv.V(p.Local.Position), Conv.Q(p.Local.Rotation)); uint k = Hash(_seed + (uint)number * 31u); b.UvOffset = new Vector2((k & 1023) / 1023f * 3.7f, (k >> 10 & 1023) / 1023f * 5.3f); Vector3 h = Conv.V(p.HalfExtents);
            switch (p.Shape)
            {
                case SolidShape.Box: b.Box(Vector3.zero, h, PieceBuffer.All, bevel); break;
                case SolidShape.Prism: _points.Clear(); for (int i = 0; i < p.OutlineCount; i++) _points.Add(Conv.V(_shape.Outlines[p.OutlineStart + i])); b.Prism(_points, -h.z, h.z); break;
                default: float r = Mathf.Max(h.x, h.z); b.Rod(new Vector3(0f, -h.y, 0f), new Vector3(0f, h.y, 0f), h.x, h.z, r < 0.03f ? 6 : r < 0.12f ? 10 : r < 0.6f ? 16 : 32); break;
            }
            b.Place(Vector3.zero, Quaternion.identity); b.UvOffset = Vector2.zero;
        }

        /// <summary>Studs and plates in the core, the painted board on the room side, batts between the studs.</summary>
        void StudWall()
        {
            ComponentShapes.Build(_c, _shape, true); PieceBuffer core = Layers[(int)Layer.Core], rooms = Layers[(int)Layer.Rooms]; float board = _style.Get("drywall", 0f), z0 = -_c.HalfExtents.Z + board; float last = float.NaN; int count = _shape.Parts.Count;
            for (int i = 0; i < count; i++) { SolidPart p = _shape.Parts[i]; if (p.Tone == SolidTone.Trim) continue; Solid(core, p, Look.Of(_c, _name, p.Tone, p.Material, _room), 0f, i); }
            if (board > 0f && _room >= 0) { ComponentSheets s = Sheet(Layer.Rooms, RoomFinish(), Look.RoomPaint(_room)); rooms.Cell = 0.7f; s.Slab(-_c.HalfExtents.Z, z0, false, true, true); rooms.Cell = 1e9f; s = Sheet(Layer.Core, Finish.Drywall, Paint.None); s.Slab(-_c.HalfExtents.Z, z0, true, false, false); }
            if (_name != "stud-wall" || board <= 0f) return;
            // batts fill the bays; they are what blows about once the sheathing is off
            core.Finish = Finish.Batts; core.Extra = 0f; core.Grain = Grain.AlongV; for (int i = 0; i < count; i++)
            {
                SolidPart p = _shape.Parts[i]; if (p.Tone != SolidTone.Bare || p.Shape != SolidShape.Box || p.HalfExtents.X > 0.03f || p.HalfExtents.Y < 0.3f) continue; float x = p.Local.Position.X; if (!float.IsNaN(last) && x - last > 0.06f) { float a = last + 0.021f, d = x - 0.021f, y0 = p.Local.Position.Y - p.HalfExtents.Y, y1 = p.Local.Position.Y + p.HalfExtents.Y; core.UvOffset = new Vector2((_seed & 255) / 99f + x, 0f); float z = _c.HalfExtents.Z - 0.012f, zm = z + 0.008f, m = (a + d) * 0.5f; Vector3 nl = new Vector3(0.25f, 0f, 0.97f), nr = new Vector3(-0.25f, 0f, 0.97f); core.Curved(new Vector3(d, y0, z), new Vector3(d, y1, z), new Vector3(m, y1, zm), new Vector3(m, y0, zm), nl, nl, Vector3.forward, Vector3.forward, new Vector2(0f, y0), new Vector2(m - a, y1)); core.Curved(new Vector3(m, y0, zm), new Vector3(m, y1, zm), new Vector3(a, y1, z), new Vector3(a, y0, z), Vector3.forward, Vector3.forward, nr, nr, new Vector2(m - a, y0), new Vector2(d - a, y1)); }
                last = x;
            }
            core.UvOffset = Vector2.zero;
        }
        string RoomFinish() => _a.YearBuilt > 0 && _a.YearBuilt < 1960 && _room >= 0 && (_room & 1) == 0 && _a.SurveyFamily != null && _a.SurveyFamily.Contains("residence") ? Finish.Paper : Finish.Drywall;

        void Partition()
        {
            ComponentShapes.Build(_c, _shape, true); PieceBuffer rooms = Layers[(int)Layer.Rooms]; const float t = 0.0125f; float z = _c.HalfExtents.Z; int front = RoomAt(_c.Local.Position + _c.Local.Rotation.Forward * (z + 0.3f)), back = RoomAt(_c.Local.Position - _c.Local.Rotation.Forward * (z + 0.3f)); rooms.Cell = 0.7f;
            ComponentSheets s = Sheet(Layer.Rooms, Finish.Drywall, Look.RoomPaint(front)); s.Slab(z - t, z, true, false, true); rooms.Extra = (int)Look.RoomPaint(back); s.Slab(-z, -z + t, false, true, true); rooms.Cell = 1e9f;
            for (int i = 0; i < _shape.Parts.Count; i++) { SolidPart p = _shape.Parts[i]; if (p.Tone == SolidTone.Bare) Solid(Layers[(int)Layer.Core], p, new Look(Finish.Lumber), 0f, i); }
        }
        int RoomAt(Vec3 p) { foreach (RoomDef r in _a.Rooms) { if (r.Attic) continue; Vec3 d = p - r.Center; if (Mathf.Abs(d.X) <= r.HalfExtents.X && Mathf.Abs(d.Y) <= r.HalfExtents.Y + 0.3f && Mathf.Abs(d.Z) <= r.HalfExtents.Z) return r.Id; } return -1; }

        // ------------------------------------------------------------ far

        /// <summary>One colour per solid, no thickness on sheets. The outline of roof, eaves and chimney is the same as in the near version.</summary>
        void Coarse(Layer layer)
        {
            PieceBuffer b = Layers[(int)layer]; b.Finish = Finish.Far; b.Grain = Grain.AlongV; if (_c.Kind == ComponentKind.Furnishing || _c.Kind == ComponentKind.InteriorWall || _c.Kind == ComponentKind.Ceiling) return;
            if (IsPanel(_c) || _name == "corrugated" || _c.Kind == ComponentKind.Window) { Look look = Look.Of(_c, _name, SolidTone.Main, _c.Material, _room); b.Extra = FarNumber(look); ComponentSheets s = _sheets[(int)layer]; s.Begin(_c, _style, _outline); s.Phase = 0f; s.Slab(true, true, false); return; }
            if (_name.StartsWith("stud-", StringComparison.Ordinal)) { FarStuds(b); return; }
            ComponentShapes.Build(_c, _shape, false);
            for (int i = 0; i < _shape.Parts.Count; i++)
            {
                SolidPart p = _shape.Parts[i]; Look look = Look.Of(_c, _name, p.Tone, p.Material, _room); b.Extra = FarNumber(look); b.Place(Conv.V(p.Local.Position), Conv.Q(p.Local.Rotation)); Vector3 h = Conv.V(p.HalfExtents);
                switch (p.Shape)
                {
                    case SolidShape.Box: b.Box(Vector3.zero, h); break;
                    case SolidShape.Prism: _points.Clear(); for (int k = 0; k < p.OutlineCount; k++) _points.Add(Conv.V(_shape.Outlines[p.OutlineStart + k])); b.Prism(_points, -h.z, h.z, true, true, h.z > 0.03f); break;
                    default: b.Rod(new Vector3(0f, -h.y, 0f), new Vector3(0f, h.y, 0f), h.x, h.z, h.x < 0.1f ? 4 : h.x < 0.6f ? 8 : 20, h.x > 0.05f, h.z > 0.05f); break;
                }
            }
            b.Place(Vector3.zero, Quaternion.identity);
        }
        void FarStuds(PieceBuffer b)
        {
            ComponentShapes.Build(_c, _shape, true); b.Extra = FarNumber(new Look(Finish.Lumber)); foreach (SolidPart p in _shape.Parts) { if (p.Shape != SolidShape.Box || p.Tone != SolidTone.Bare) continue; b.Place(Conv.V(p.Local.Position), Conv.Q(p.Local.Rotation)); b.Box(Vector3.zero, Conv.V(p.HalfExtents), PieceBuffer.Front | PieceBuffer.Left | PieceBuffer.Right); }
            b.Place(Vector3.zero, Quaternion.identity); if (_style.Get("drywall", 0f) > 0f) { b.Extra = FarNumber(new Look(Finish.Drywall)); ComponentSheets s = _sheets[(int)Layer.FarCore]; s.Begin(_c, _style, _outline); s.Phase = 0f; s.Slab(-_c.HalfExtents.Z, -_c.HalfExtents.Z + 0.01f, true, true, false); }
        }
        int FarNumber(Look look) { for (int i = 0; i < FarLooks.Count; i++) if (FarLooks[i].Finish == look.Finish && FarLooks[i].Paint == look.Paint) return BuildingState.FarPaints + i; FarLooks.Add(look); return BuildingState.FarPaints + FarLooks.Count - 1; }

        internal static uint Hash(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
    }
}
