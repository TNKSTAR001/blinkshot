using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Reference to a spot of open ground. Id is the 4 m cell that holds it, counted the way the fire grid counts its cells so an arc or an
    /// ember lands in the right one; Sub is the field it belongs to when something happened to a whole field.
    /// </summary>
    internal static class GroundCell
    {
        const float Size = 4f; const int Half = 16384, Row = 32768;
        static int Index(float v) => MathX.Clamp((int)MathF.Floor(v / Size), -Half, Half - 1);
        public static EntityRef At(in Vec3 p, int field = -1) => new EntityRef(EntityKind.GroundCell, (Index(p.Z) + Half) * Row + Index(p.X) + Half, field);
    }
}
