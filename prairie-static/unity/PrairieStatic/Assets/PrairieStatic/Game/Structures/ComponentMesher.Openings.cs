using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Part of a component that stays behind when the component goes: the casing of a door that blew off, the sash of a window that lost its glass. It has a number
    /// and a pose of its own and follows the wall it is nailed to.
    /// </summary>
    public struct Remainder { public int Component, Holder; }

    public sealed partial class ComponentMesher
    {
        /// <summary>Pieces beyond the components themselves; piece number = number of components + place in this list.</summary>
        public readonly List<Remainder> Remainders = new List<Remainder>();
        /// <summary>Sash, casing and tracks of the component being drawn.</summary>
        int StaysBehind() { int holder = -1; foreach (int s in _c.SupportedBy) if (s >= 0 && s < _a.Components.Length) { holder = s; if (_a.Components[s].Kind == ComponentKind.WallFrame) break; } Remainders.Add(new Remainder { Component = _c.Id, Holder = holder }); return _a.Components.Length + Remainders.Count - 1; }

        void Opening(Layer layer)
        {
            ComponentShapes.Build(_c, _shape, true); PieceBuffer b = Layers[(int)layer], glass = Layers[(int)Layer.Glass]; bool window = _c.Kind == ComponentKind.Window, garage = _name == "garage-sectional", barn = _name == "door-sliding-barn"; int frame = barn ? _c.Id : StaysBehind(); int panes = 0;
            for (int i = 0; i < _shape.Parts.Count; i++)
            {
                SolidPart p = _shape.Parts[i]; if (p.Tone == SolidTone.Glass) { Pane(glass, p, panes++); continue; }
                bool stays = window || !garage && !barn && i < 7 || garage && p.Tone == SolidTone.Dark; Look look = Look.Of(_c, _name, p.Tone, p.Material, _room); if (window && _name == "window-storefront") look = new Look(Finish.Enamel, Paint.Trim); if (_name == "door-panel" && p.Tone == SolidTone.Main) look = new Look(Finish.Painted, _room >= 0 && _c.Zone == CpZone.Interior ? Paint.Trim : Paint.Door);
                b.Piece = stays ? frame : _c.Id; Solid(b, p, look, 0.0035f, i);
            }
            if (garage) { b.Piece = frame; Casing(b, 0.09f); } b.Piece = _c.Id; if (window && _room >= 0 && _name != "window-industrial" && _name != "window-storefront") Curtains(frame);
        }

        /// <summary>Boards round an opening that has none in its description.</summary>
        void Casing(PieceBuffer b, float w)
        {
            Vector3 h = Conv.V(_c.HalfExtents); b.Finish = Finish.Painted; b.Extra = (int)Paint.Trim; b.Grain = Grain.AlongU; float z = h.z + 0.012f, t = 0.012f;
            b.Box(new Vector3(-h.x - w * 0.5f, 0f, z), new Vector3(w * 0.5f, h.y, t), PieceBuffer.All, 0.003f); b.Box(new Vector3(h.x + w * 0.5f, 0f, z), new Vector3(w * 0.5f, h.y, t), PieceBuffer.All, 0.003f); b.Box(new Vector3(0f, h.y + w * 0.5f, z), new Vector3(h.x + w, w * 0.5f, t), PieceBuffer.All, 0.003f);
        }

        /// <summary>
        /// One sheet of glass. UV: metres to the right of the middle of the opening and metres above the floor of the room, which is what the drawn room behind it needs. Colour: place on the pane, a random number, and 255.
        /// </summary>
        void Pane(PieceBuffer b, in SolidPart p, int number)
        {
            b.Finish = Finish.Glass; b.Piece = _c.Id; b.Extra = (Hash(_seed + 5u) & 1023) / 1024f; Vector3 c = Conv.V(p.Local.Position), h = Conv.V(p.HalfExtents); float floor = _room >= 0 ? _a.Rooms[_room].Center.Y - _a.Rooms[_room].HalfExtents.Y : 0f, up = _c.Local.Position.Y - floor; byte r = (byte)(Hash(_seed + 77u * (uint)number) & 255);
            int i = b.Count; for (int k = 0; k < 4; k++)
            {
                float sx = k == 0 || k == 1 ? 1f : -1f, sy = k == 1 || k == 2 ? 1f : -1f; float x = c.x + sx * h.x, y = c.y + sy * h.y; int v = b.Vertex(new Vector3(x, y, c.z), Vector3.forward, Vector3.left, -1f, new Vector2(-x, up + y)); b.Vertices[v].Color = new Color32((byte)(sx > 0f ? 0 : 255), (byte)(sy > 0f ? 255 : 0), r, 255);
            }
            b.Triangle(i, i + 1, i + 2); b.Triangle(i, i + 2, i + 3);
        }

        /// <summary>Two drawn-back curtains on a rod. How far they are closed comes from the same random number as in the drawn room.</summary>
        void Curtains(int frame)
        {
            PieceBuffer b = Layers[(int)Layer.Rooms]; Vector3 h = Conv.V(_c.HalfExtents); float closed = CurtainShare(_seed), z = -h.z - 0.05f; b.Piece = frame; b.Finish = Finish.Cloth; b.Grain = Grain.AlongV; float w = (h.x + 0.08f) * closed, top = h.y + 0.10f, bottom = -h.y - 0.12f; const int folds = 14, rows = 5;
            for (int s = -1; s <= 1; s += 2)
            {
                int first = b.Count; for (int r = 0; r <= rows; r++) for (int i = 0; i <= folds; i++)
                {
                    float t = i / (float)folds, y = Mathf.Lerp(top, bottom, r / (float)rows), hang = 0.6f + 0.4f * r / rows, x = s * (h.x + 0.08f - w * t), dz = 0.028f * hang * ((i & 1) == 0 ? 1f : -1f) + 0.008f * Mathf.Sin(i * 1.7f + _seed); b.Extra = (int)Paint.Curtain + Mathf.Min(0.9f, 0.9f * r / rows);
                    b.Vertex(new Vector3(x, y, z + dz), new Vector3((i & 1) == 0 ? 0.35f : -0.35f, 0f, 0.93f).normalized, Vector3.left, -1f, new Vector2(-s * w * t * 1.6f, y));
                }
                for (int r = 0; r < rows; r++) for (int i = 0; i < folds; i++) { int a = first + r * (folds + 1) + i, c = a + folds + 1; if (s > 0) { b.Triangle(c, a, a + 1); b.Triangle(c, a + 1, c + 1); } else { b.Triangle(c, a + 1, a); b.Triangle(c, c + 1, a + 1); } }
            }
            b.Finish = Finish.Enamel; b.Extra = (int)Paint.Dark; b.Rod(new Vector3(-h.x - 0.16f, top + 0.01f, z), new Vector3(h.x + 0.16f, top + 0.01f, z), 0.011f, 0.011f, 6); b.Piece = _c.Id;
        }
        internal static float CurtainShare(uint seed) => 0.22f + 0.5f * (Hash(seed + 5u) & 1023) / 1024f * ((Hash(seed + 5u) & 1023) / 1024f);
    }
}
