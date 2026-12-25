using System;

namespace PrairieStatic.Sim
{
    internal sealed partial class StructureRuntime
    {
        /// <summary>Collision shape of a part where it is now. False for parts too thin, hidden or fine to matter to people, vehicles and debris.</summary>
        public bool CollisionShape(int part, out ColliderDef def)
        {
            ComponentDef c = _parts[part]; def = default; if (!Collides(c, out ColliderFlags flags, out SurfaceType surface)) return false; Pose3 pose = LocalPose(part); Vec3 half = c.HalfExtents; ColliderShape shape = ColliderShape.Box; float energy = 0f;
            var style = new ComponentStyle(c.Style); if (style.Is("silo-ring") || style.Is("tank-shell") || style.Is("tank-bowl") || style.Is("tank-riser") || style.Is("pole") || style.Is("cone")) { shape = ColliderShape.Cylinder; half = new Vec3(MathF.Max(c.HalfExtents.X, style.Get("top", 0f)), c.HalfExtents.Y, c.HalfExtents.Z); }
            if ((flags & ColliderFlags.Breakaway) != 0) energy = MathF.Max(1f, c.BreachEnergy) * (1f - 0.5f * MathF.Min(1f, S.Components[part].Damage)); if (S.Components[part].Status == ComponentStatus.Collapsed) { flags = (flags | ColliderFlags.Loose) & ~(ColliderFlags.Breakaway | ColliderFlags.Interactive); energy = 0f; }
            half = Vec3.Max(half, new Vec3(0.02f, 0.02f, 0.02f)); def = new ColliderDef { Owner = PartRef(part), Shape = shape, Pose = S.Pose.Transform(pose), HalfExtents = half, Flags = flags, Surface = surface, BreakEnergy = energy }; return true;
        }
        static bool Collides(ComponentDef c, out ColliderFlags flags, out SurfaceType surface)
        {
            const ColliderFlags wall = ColliderFlags.Solid | ColliderFlags.BlocksSight | ColliderFlags.BlocksWind; flags = ColliderFlags.Solid; surface = SurfaceType.WoodFloor;
            switch (c.Kind)
            {
                case ComponentKind.Foundation: flags = wall | ColliderFlags.Walkable; surface = SurfaceType.Concrete; return true;
                case ComponentKind.FloorDeck: case ComponentKind.FloorJoists: case ComponentKind.Stairs: flags = wall | ColliderFlags.Walkable; return true;
                case ComponentKind.BridgeDeckPanel: flags = wall | ColliderFlags.Walkable; surface = SurfaceType.BridgeDeck; return true;
                case ComponentKind.Catwalk: flags = ColliderFlags.Solid | ColliderFlags.Walkable; surface = SurfaceType.Metal; return true;
                case ComponentKind.WallFrame: case ComponentKind.InteriorWall: case ComponentKind.HeadHouse: case ComponentKind.Gable: flags = wall; if (c.Material == MaterialKind.Concrete || c.Material == MaterialKind.ReinforcedConcrete) surface = SurfaceType.Concrete; return true;
                case ComponentKind.RoofDeck: case ComponentKind.PorchRoof: flags = wall; return true;
                case ComponentKind.MetalWallPanel: case ComponentKind.MetalRoofPanel: flags = wall | ColliderFlags.Breakaway; surface = SurfaceType.Metal; return true;
                case ComponentKind.Window: flags = ColliderFlags.Solid | ColliderFlags.BlocksWind | ColliderFlags.Breakaway | ColliderFlags.Interactive; return true;
                case ComponentKind.Door: case ComponentKind.GarageDoor: case ComponentKind.SlidingDoor: flags = wall | ColliderFlags.Breakaway | ColliderFlags.Interactive; return true;
                case ComponentKind.Siding: if (c.Material != MaterialKind.Brick && c.Material != MaterialKind.Concrete) return false; flags = wall; surface = SurfaceType.Concrete; return true;
                case ComponentKind.Chimney: case ComponentKind.SiloShell: case ComponentKind.Pier: flags = wall; surface = SurfaceType.Concrete; return true;
                case ComponentKind.Tank: case ComponentKind.ConveyorLeg: flags = wall; surface = SurfaceType.Metal; return true;
                case ComponentKind.BridgeTrussMember: case ComponentKind.BridgeRail: case ComponentKind.Mast: case ComponentKind.Beam: surface = SurfaceType.Metal; return c.Style == null || !c.Style.StartsWith("tie-rod", StringComparison.Ordinal);
                case ComponentKind.Post: case ComponentKind.PorchPost: return true;
                case ComponentKind.Furnishing: return c.Mass > 8f;
                case ComponentKind.SignPanel: flags = ColliderFlags.Solid | ColliderFlags.BlocksSight; surface = SurfaceType.Metal; return true;
                default: return false;
            }
        }
    }
}
