using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>
    /// A small wood-frame house for fire tests: 10 m by 8 m, one living room, an attic with trusses, insulation and a board deck under asphalt
    /// shingles. Every part is a real ComponentDef, so the fire finds its way by contact, cover and rooms exactly as it does in the game.
    /// </summary>
    static class TestHouse
    {
        public const float HalfX = 5f, HalfZ = 4f, Eave = 2.7f, Ridge = 4.9f;
        public const int Living = 0, Attic = 1;

        sealed class Builder
        {
            public readonly List<ComponentDef> Parts = new List<ComponentDef>();
            public int Add(string name, ComponentKind kind, MaterialKind material, Vec3 at, Vec3 half, float fuel, bool sheltered, int room, float opening = 0f, float roll = 0f, float exposed = 0f)
            {
                Parts.Add(new ComponentDef { Id = Parts.Count, Name = name, Kind = kind, Material = material, Local = new Pose3(at, Quat.AxisAngle(Vec3.Right, roll)), HalfExtents = half, FuelLoad = fuel, Sheltered = sheltered, Room = room, OpeningArea = opening, ExposedArea = exposed, Mass = 50f });
                return Parts.Count - 1;
            }
        }

        public static StructureInstance Build(int id = 1, Vec3 at = default, float heading = 0f, float atticVents = 0.5f)
        {
            var b = new Builder(); float slope = MathF.Atan2(Ridge - Eave, HalfZ), run = 0.5f * MathF.Sqrt(HalfZ * HalfZ + (Ridge - Eave) * (Ridge - Eave));
            b.Add("Slab", ComponentKind.Foundation, MaterialKind.Concrete, new Vec3(0, 0.05f, 0), new Vec3(HalfX, 0.1f, HalfZ), 0, true, Living);
            foreach (int side in new[] { -1, 1 })
            {
                string z = side > 0 ? "North" : "South", x = side > 0 ? "East" : "West";
                b.Add(z + " wall frame", ComponentKind.WallFrame, MaterialKind.Softwood, new Vec3(0, 1.4f, side * (HalfZ - 0.1f)), new Vec3(HalfX, 1.25f, 0.05f), 2600, true, Living); b.Add(z + " siding", ComponentKind.Siding, MaterialKind.ClapboardSiding, new Vec3(0, 1.4f, side * (HalfZ + 0.02f)), new Vec3(HalfX, 1.3f, 0.02f), 2200, false, Living, 6f, 0f, 26f);
                b.Add(x + " wall frame", ComponentKind.WallFrame, MaterialKind.Softwood, new Vec3(side * (HalfX - 0.1f), 1.4f, 0), new Vec3(0.05f, 1.25f, HalfZ - 0.2f), 2200, true, Living); b.Add(x + " siding", ComponentKind.Siding, MaterialKind.ClapboardSiding, new Vec3(side * (HalfX + 0.02f), 1.4f, 0), new Vec3(0.02f, 1.3f, HalfZ), 1800, false, Living, 5f, 0f, 21f);
                b.Add(x + " gable", ComponentKind.Gable, MaterialKind.PlankBoard, new Vec3(side * (HalfX - 0.05f), 0.5f * (Eave + Ridge), 0), new Vec3(0.02f, 0.5f * (Ridge - Eave), 0.5f * HalfZ), 700, false, Attic, 3f, 0f, 9f);
                b.Add(z + " window", ComponentKind.Window, MaterialKind.Glass, new Vec3(1.5f, 1.5f, side * HalfZ), new Vec3(0.6f, 0.6f, 0.02f), 0, false, Living, 1.4f, 0f, 1.4f);
            }
            for (int k = 0; k < 4; k++) b.Add("Furnishings " + (k + 1), ComponentKind.Furnishing, MaterialKind.Fabric, new Vec3(-3.4f + 2.2f * k, 0.6f, k % 2 == 0 ? 2.4f : -2.2f), new Vec3(1.05f, 0.5f, 0.6f), 900, true, Living);
            for (int k = 0; k < 4; k++) b.Add("Ceiling " + (k + 1), ComponentKind.Ceiling, MaterialKind.Drywall, new Vec3(-3.75f + 2.5f * k, Eave, 0), new Vec3(1.25f, 0.01f, HalfZ - 0.15f), 0, true, Living);
            for (int k = 0; k < 4; k++) b.Add("Attic insulation " + (k + 1), ComponentKind.Ceiling, MaterialKind.Insulation, new Vec3(-3.75f + 2.5f * k, Eave + 0.12f, 0), new Vec3(1.2f, 0.09f, HalfZ - 0.3f), 260, true, Attic);
            for (int k = 0; k < 5; k++) b.Add("Truss " + (k + 1), ComponentKind.Truss, MaterialKind.Softwood, new Vec3(-4.6f + 2.3f * k, 0.5f * (Eave + Ridge) - 0.05f, 0), new Vec3(0.04f, 0.5f * (Ridge - Eave) - 0.05f, HalfZ - 0.2f), 520, true, Attic);
            foreach (int side in new[] { -1, 1 })
                for (int k = 0; k < 4; k++)
                {
                    string name = (side > 0 ? "North" : "South") + " roof ", panel = ", panel " + (k + 1); var mid = new Vec3(-3.75f + 2.5f * k, 0.5f * (Eave + Ridge), side * 0.5f * HalfZ); float tilt = side * slope;
                    b.Add(name + "deck" + panel, ComponentKind.RoofDeck, MaterialKind.PlankBoard, mid + new Vec3(0, 0.05f, 0), new Vec3(1.25f, 0.012f, run), 480, true, Attic, 5.5f, tilt); b.Add(name + "shingles" + panel, ComponentKind.RoofCover, MaterialKind.AsphaltShingle, mid + new Vec3(0, 0.10f, 0), new Vec3(1.25f, 0.008f, run + 0.1f), 420, false, Attic, 0f, tilt, 11f);
                }
            var a = new StructureArchetype
            {
                Id = "test_house", DisplayName = "Test house", Components = b.Parts.ToArray(), Connections = Array.Empty<ConnectionDef>(), HalfExtents = new Vec3(HalfX, 0.5f * Ridge, HalfZ), Footprint = new Vec2(2 * HalfX, 2 * HalfZ), EaveHeight = Eave, RidgeHeight = Ridge,
                Rooms = new[] { new RoomDef { Id = Living, Name = "Living room", Volume = 190f, Center = new Vec3(0, 1.4f, 0), HalfExtents = new Vec3(HalfX - 0.1f, 1.28f, HalfZ - 0.1f), LeakArea = 0.3f }, new RoomDef { Id = Attic, Name = "Attic", Volume = 85f, Center = new Vec3(0, 0.5f * (Eave + Ridge), 0), HalfExtents = new Vec3(HalfX, 0.5f * (Ridge - Eave), HalfZ), LeakArea = atticVents, Attic = true } }
            };
            return new StructureInstance { Id = id, Archetype = a, Pose = new Pose3(at, Quat.Yaw(heading)), Components = new ComponentState[a.Components.Length], Connections = Array.Empty<ConnectionState>(), Rooms = new RoomState[2], RemainingComponents = a.Components.Length };
        }

        public static int Find(StructureInstance s, string name) { for (int i = 0; i < s.Archetype.Components.Length; i++) if (s.Archetype.Components[i].Name == name) return i; throw new ArgumentException(name); }
        /// <summary>Tears parts off the way wind would, by name prefix.</summary>
        public static int Remove(StructureInstance s, string prefix) { int n = 0; for (int i = 0; i < s.Components.Length; i++) if (s.Archetype.Components[i].Name.StartsWith(prefix, StringComparison.Ordinal)) { s.Components[i].Status = ComponentStatus.Detached; n++; } return n; }
        /// <summary>World position of the middle of a part.</summary>
        public static Vec3 At(StructureInstance s, string name) => s.Pose.TransformPoint(s.Archetype.Components[Find(s, name)].Local.Position);
    }
}
