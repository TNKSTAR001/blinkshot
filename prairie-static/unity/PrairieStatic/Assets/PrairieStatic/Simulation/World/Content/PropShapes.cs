using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Content
{
    /// <summary>One simple solid of a prop, in the prop's own frame: origin at ground level under its middle, +Z front, angles in degrees.</summary>
    public readonly struct PropPart
    {
        public readonly ColliderShape Shape; public readonly Vec3 Center, Half; public readonly float Pitch, Roll; public readonly ColliderFlags Flags;
        public PropPart(ColliderShape shape, Vec3 center, Vec3 half, ColliderFlags flags, float pitch = 0f, float roll = 0f) { Shape = shape; Center = center; Half = half; Flags = flags; Pitch = pitch; Roll = roll; }
        public Pose3 Local => new Pose3(Center, Quat.YawPitchRoll(0f, Pitch * MathX.Deg2Rad, Roll * MathX.Deg2Rad));
    }

    /// <summary>
    /// What people, trucks and debris bump into for each model in PropCatalog, and how hard a knock it takes to shift it, J. Energies are round
    /// figures from what the thing weighs and how it is planted: a sign on a breakaway post gives way to a walking-pace truck, a skid of
    /// machinery does not.
    /// </summary>
    public static class PropShapes
    {
        const ColliderFlags Wall = ColliderFlags.Solid | ColliderFlags.BlocksSight | ColliderFlags.BlocksWind, Open = ColliderFlags.Solid, Weak = ColliderFlags.Solid | ColliderFlags.Breakaway, Mound = ColliderFlags.Walkable | ColliderFlags.BlocksSight | ColliderFlags.BlocksWind;
        static PropPart Box(float x, float y, float z, float hx, float hy, float hz, ColliderFlags f, float pitch = 0f, float roll = 0f) => new PropPart(ColliderShape.Box, new Vec3(x, y, z), new Vec3(hx, hy, hz), f, pitch, roll);
        static PropPart Tube(float x, float y, float z, float radius, float half, ColliderFlags f, float pitch = 0f, float roll = 0f) => new PropPart(ColliderShape.Cylinder, new Vec3(x, y, z), new Vec3(radius, half, radius), f, pitch, roll);
        static PropPart Ball(float x, float y, float z, float radius, ColliderFlags f) => new PropPart(ColliderShape.Sphere, new Vec3(x, y, z), new Vec3(radius, radius, radius), f);
        sealed class Entry { public string Model; public float Energy; public PropPart[] Parts; public Entry(string model, float energy, params PropPart[] parts) { Model = model; Energy = energy; Parts = parts; } }

        static readonly Entry[] Table =
        {
            new Entry("round_bale", 9000f, Tube(0f, 0.78f, 0f, 0.78f, 0.76f, Wall, 0f, 90f)), new Entry("stock_tank_round", 12000f, Tube(0f, 0.31f, 0f, 1.4f, 0.31f, Open)), new Entry("hay_ring", 700f, Tube(0f, 0.6f, 0f, 1.22f, 0.6f, Open)),
            // four splayed legs that a person can walk between, and the wheel
            new Entry("windmill_tower", 0f, Tube(-0.72f, 5.05f, -0.72f, 0.05f, 5.15f, Open, 6f, -6f), Tube(0.72f, 5.05f, -0.72f, 0.05f, 5.15f, Open, 6f, 6f), Tube(-0.72f, 5.05f, 0.72f, 0.05f, 5.15f, Open, -6f, -6f), Tube(0.72f, 5.05f, 0.72f, 0.05f, 5.15f, Open, -6f, 6f), Tube(0f, 10.2f, 0.4f, 1.2f, 0.1f, Open, 90f)),
            new Entry("farm_gate", 2600f, Box(0f, 0.72f, 0f, 2.45f, 0.62f, 0.05f, ColliderFlags.Breakaway)),
            new Entry("grain_bin", 0f, Tube(0f, 2.45f, 0f, 3.35f, 2.45f, Wall), Tube(0f, 5.6f, 0f, 1.75f, 0.9f, Wall)), new Entry("fuel_tank_stand", 3500f, Tube(0f, 2.35f, 0f, 0.55f, 0.95f, Wall, 90f), Box(-0.5f, 0.95f, 0f, 0.05f, 0.95f, 0.75f, Open), Box(0.5f, 0.95f, 0f, 0.05f, 0.95f, 0.75f, Open)),
            new Entry("tractor_row_crop", 0f, Box(0f, 1.55f, -0.75f, 1.15f, 1.5f, 1.1f, Wall), Box(0f, 1.1f, 1.25f, 0.5f, 0.75f, 1.1f, Wall), Tube(0f, 0.62f, 1.55f, 0.62f, 0.95f, Open, 0f, 90f)), new Entry("disc_harrow", 0f, Box(0f, 0.5f, 0f, 2.3f, 0.5f, 1.6f, Open)),
            new Entry("grain_truck_old", 0f, Box(0f, 1.15f, 2.35f, 1.05f, 0.95f, 1.1f, Wall), Box(0f, 1.75f, -1.05f, 1.2f, 0.95f, 2.4f, Wall), Box(0f, 0.6f, -1.6f, 1.1f, 0.5f, 1f, Open)), new Entry("grain_auger", 9000f, Box(0f, 3.1f, 0f, 0.14f, 0.14f, 7.2f, Open, -23f), Box(0f, 0.6f, -1.2f, 1.3f, 0.5f, 0.3f, Open)),
            new Entry("propane_tank", 15000f, Tube(0f, 0.86f, 0f, 0.5f, 1.5f, Wall, 90f), Box(0f, 0.2f, 0f, 0.4f, 0.2f, 0.95f, Open)), new Entry("mailbox_post", 260f, Box(0f, 0.55f, 0f, 0.05f, 0.55f, 0.05f, Weak), Box(0f, 1.2f, 0.06f, 0.1f, 0.12f, 0.25f, Weak)), new Entry("yard_light_pole", 22000f, Tube(0f, 4.1f, 0f, 0.12f, 4.1f, Weak)),
            new Entry("garden_shed", 4000f, Box(0f, 1.1f, 0f, 1.5f, 1.1f, 1.22f, Wall)), new Entry("trampoline", 260f, Tube(0f, 0.88f, 0f, 2.1f, 0.06f, Open)), new Entry("swing_set", 320f, Box(-1.7f, 1.1f, 0f, 0.05f, 1.1f, 0.9f, Open), Box(1.7f, 1.1f, 0f, 0.05f, 1.1f, 0.9f, Open), Box(0f, 2.15f, 0f, 1.7f, 0.05f, 0.05f, Open)),
            new Entry("ac_unit", 1300f, Box(0f, 0.42f, 0f, 0.4f, 0.42f, 0.4f, Wall)), new Entry("picnic_table", 520f, Box(0f, 0.38f, 0f, 0.92f, 0.38f, 0.76f, Open)), new Entry("dumpster", 5200f, Box(0f, 0.72f, 0f, 0.95f, 0.72f, 0.85f, Wall)),
            new Entry("guardrail_section", 60000f, Box(0f, 0.55f, 0f, 0.08f, 0.2f, 1.9f, Open), Box(0f, 0.35f, 0f, 0.08f, 0.35f, 0.1f, Open)), new Entry("barricade_type3", 220f, Box(0f, 0.8f, 0f, 1.2f, 0.72f, 0.06f, Weak)), new Entry("bridge_gate", 15000f, Box(0f, 0.55f, 0f, 0.26f, 0.55f, 0.26f, Open), Tube(0f, 1.6f, 0f, 0.07f, 0.7f, Open)),
            new Entry("flood_gauge_post", 260f, Tube(0f, 1.05f, 0f, 0.06f, 1.05f, Weak)),
            // A cap of a sphere: people and trucks can climb a heap of gravel.
            new Entry("gravel_pile", 0f, Ball(0f, -4.91f, 0f, 6.46f, Mound)),
            new Entry("sign_stop", 460f, Box(0f, 1.05f, -0.03f, 0.03f, 1.05f, 0.03f, Weak), Box(0f, 2.35f, 0f, 0.38f, 0.38f, 0.02f, Weak)), new Entry("sign_road_names", 460f, Box(0f, 1.4f, 0f, 0.03f, 1.4f, 0.03f, Weak)), new Entry("sign_speed_limit", 460f, Box(0f, 1.05f, -0.03f, 0.03f, 1.05f, 0.03f, Weak), Box(0f, 2.4f, 0f, 0.31f, 0.38f, 0.02f, Weak)),
            new Entry("sign_low_water", 460f, Box(0f, 1.05f, -0.03f, 0.03f, 1.05f, 0.03f, Weak), Box(0f, 2.35f, 0f, 0.46f, 0.46f, 0.02f, Weak)), new Entry("sign_bridge_limits", 760f, Box(-0.4f, 1.1f, -0.03f, 0.04f, 1.1f, 0.04f, Weak), Box(0.4f, 1.1f, -0.03f, 0.04f, 1.1f, 0.04f, Weak), Box(0f, 2.3f, 0f, 0.62f, 0.68f, 0.02f, Weak)),
            new Entry("sign_town_limit", 2600f, Box(-0.9f, 0.85f, -0.04f, 0.06f, 0.85f, 0.06f, Weak), Box(0.9f, 0.85f, -0.04f, 0.06f, 0.85f, 0.06f, Weak), Box(0f, 1.8f, 0f, 1.1f, 0.68f, 0.05f, Weak | ColliderFlags.BlocksSight)), new Entry("sign_coop", 9000f, Tube(-1.9f, 1.4f, 0f, 0.1f, 1.4f, Open), Tube(1.9f, 1.4f, 0f, 0.1f, 1.4f, Open), Box(0f, 3.35f, 0f, 2.4f, 1.2f, 0.13f, Wall)),
            new Entry("substation_transformer", 0f, Box(0f, 1.75f, 0f, 1.7f, 1.75f, 1.25f, Wall)), new Entry("substation_bus_frame", 0f, Box(-3.8f, 3.6f, 0f, 0.15f, 3.6f, 0.15f, Open), Box(3.8f, 3.6f, 0f, 0.15f, 3.6f, 0.15f, Open), Box(0f, 7f, 0f, 4f, 0.15f, 0.15f, Open)), new Entry("backup_generator", 0f, Box(0f, 0.78f, 0f, 0.6f, 0.78f, 1.25f, Wall))
        };

        /// <summary>Colliders for one placed prop. A model this table does not know is a plain box of its stated size.</summary>
        public static void Build(PropDef prop, ITerrain terrain, List<ColliderDef> into)
        {
            if (!prop.Solid) return; Pose3 at = prop.Pose; if (prop.SnapToGround && terrain != null) at.Position.Y = terrain.Height(at.Position.X, at.Position.Z); var owner = new EntityRef(EntityKind.Prop, prop.Id); ColliderFlags loose = prop.Anchored ? ColliderFlags.None : ColliderFlags.Loose; Entry e = Array.Find(Table, t => t.Model == prop.Model);
            if (e == null) { into.Add(new ColliderDef { Owner = owner, Shape = ColliderShape.Box, Pose = new Pose3(at.TransformPoint(new Vec3(0f, prop.HalfExtents.Y, 0f)), at.Rotation), HalfExtents = prop.HalfExtents, Flags = Wall | loose, Surface = SurfaceType.Metal, BreakEnergy = prop.Anchored ? 0f : 9f * prop.Mass }); return; }
            foreach (PropPart p in e.Parts) into.Add(new ColliderDef { Owner = owner, Shape = p.Shape, Pose = at.Transform(p.Local), HalfExtents = p.Half, Flags = p.Flags | loose, Surface = p.Flags == Mound ? SurfaceType.Gravel : SurfaceType.Metal, BreakEnergy = e.Energy });
        }
        public static bool Knows(string model) => Array.Exists(Table, t => t.Model == model);
    }
}
