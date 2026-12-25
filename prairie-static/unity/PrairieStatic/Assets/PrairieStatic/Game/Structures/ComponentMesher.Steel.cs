using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    public sealed partial class ComponentMesher
    {
        /// <summary>Built-up steel: the solids of the member with rivets where plates meet.</summary>
        void Steel(Layer layer) { ComponentShapes.Build(_c, _shape, true); Solids(layer, 0f); }

        /// <summary>Shafts, tanks and pipes: enough sides for a smooth outline and rings for shade to fall off along the height.</summary>
        void Round(Layer layer)
        {
            ComponentShapes.Build(_c, _shape, true); PieceBuffer b = Layers[(int)layer];
            for (int i = 0; i < _shape.Parts.Count; i++)
            {
                SolidPart p = _shape.Parts[i]; if (p.Shape == SolidShape.Box || p.Shape == SolidShape.Prism) { Solid(b, p, Look.Of(_c, _name, p.Tone, p.Material, _room), 0f, i); continue; }
                Look look = Look.Of(_c, _name, p.Tone, p.Material, _room); b.Finish = look.Finish; b.Extra = (int)look.Paint; b.Grain = Grain.AlongV; b.Place(Conv.V(p.Local.Position), Conv.Q(p.Local.Rotation)); float r = Mathf.Max(p.HalfExtents.X, p.HalfExtents.Z), l = p.HalfExtents.Y; int sides = r > 2f ? 48 : r > 0.6f ? 32 : r > 0.12f ? 14 : r > 0.03f ? 10 : 6;
                b.UvOffset = new Vector2(0f, _c.Local.Position.Y + p.Local.Position.Y - l); b.Rod(new Vector3(0f, -l, 0f), new Vector3(0f, l, 0f), p.HalfExtents.X, p.HalfExtents.Z, sides, true, true, Mathf.Clamp(Mathf.CeilToInt(l / 1.2f), 1, 12)); b.Place(Vector3.zero, Quaternion.identity); b.UvOffset = Vector2.zero;
            }
        }
    }
}
