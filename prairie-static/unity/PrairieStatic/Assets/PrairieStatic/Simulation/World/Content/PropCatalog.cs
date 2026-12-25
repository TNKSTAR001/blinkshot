using System;

namespace PrairieStatic.Sim.Content
{
    /// <summary>
    /// Size, weight and behaviour of every loose or planted object used in districts. The model name is the asset name.
    /// Origin is the centre of the footprint at ground level, +Z is the front, +Y is up; Half is half the overall box.
    /// </summary>
    public readonly struct PropKind
    {
        public readonly string Model; public readonly Vec3 Half; public readonly float Mass, DragArea; public readonly bool Solid, Anchored;
        public PropKind(string model, float hx, float hy, float hz, float mass, float dragArea, bool solid, bool anchored) { Model = model; Half = new Vec3(hx, hy, hz); Mass = mass; DragArea = dragArea; Solid = solid; Anchored = anchored; }
    }

    public static class PropCatalog
    {
        /// <summary>Everything the asset team has to model. Mass in kg, drag area (Cd times silhouette) in m2.</summary>
        public static readonly PropKind[] All =
        {
            // pasture and field
            new PropKind("round_bale", 0.76f, 0.78f, 0.78f, 560f, 2.3f, true, false), new PropKind("windmill_tower", 1.25f, 5.6f, 1.25f, 980f, 3.4f, true, true), new PropKind("stock_tank_round", 1.4f, 0.31f, 1.4f, 1650f, 0.6f, true, false),
            new PropKind("hay_ring", 1.22f, 0.6f, 1.22f, 95f, 0.9f, true, false), new PropKind("farm_gate", 2.45f, 0.68f, 0.06f, 58f, 0.7f, true, true), new PropKind("culvert_pipe", 0.38f, 0.38f, 1.1f, 160f, 0f, false, true),
            // farmstead
            new PropKind("grain_bin", 3.35f, 3.4f, 3.35f, 2900f, 34f, true, true), new PropKind("fuel_tank_stand", 0.6f, 1.45f, 0.95f, 310f, 2.1f, true, false), new PropKind("tractor_row_crop", 1.3f, 1.55f, 2.35f, 7400f, 7.5f, true, false),
            new PropKind("disc_harrow", 2.3f, 0.65f, 1.9f, 2500f, 2.2f, true, false), new PropKind("grain_truck_old", 1.2f, 1.45f, 3.5f, 5300f, 9.5f, true, false), new PropKind("grain_auger", 1.3f, 3.1f, 6.8f, 1550f, 6f, true, false),
            new PropKind("propane_tank", 0.52f, 0.78f, 1.5f, 1050f, 1.9f, true, false), new PropKind("mailbox_post", 0.14f, 0.66f, 0.27f, 24f, 0.18f, true, true), new PropKind("yard_light_pole", 0.14f, 4.1f, 0.14f, 330f, 1.5f, true, true),
            // houses and town
            new PropKind("garden_shed", 1.5f, 1.2f, 1.22f, 430f, 6.8f, true, false), new PropKind("trampoline", 2.1f, 0.48f, 2.1f, 78f, 9f, true, false), new PropKind("swing_set", 1.8f, 1.1f, 1.05f, 62f, 1.1f, true, false),
            new PropKind("ac_unit", 0.4f, 0.42f, 0.4f, 92f, 0.7f, true, true), new PropKind("picnic_table", 0.92f, 0.38f, 0.76f, 68f, 0.9f, true, false), new PropKind("dumpster", 0.95f, 0.72f, 0.85f, 340f, 2.6f, true, false),
            // road furniture
            new PropKind("guardrail_section", 0.1f, 0.38f, 1.9f, 120f, 0.8f, true, true), new PropKind("barricade_type3", 1.2f, 0.76f, 0.32f, 42f, 1.3f, true, false), new PropKind("bridge_gate", 0.3f, 1.15f, 0.3f, 260f, 1.2f, true, true),
            new PropKind("flood_gauge_post", 0.07f, 1.05f, 0.07f, 14f, 0.15f, true, true), new PropKind("gravel_pile", 4.2f, 1.55f, 4.2f, 62000f, 9f, true, true),
            new PropKind("sign_stop", 0.38f, 1.36f, 0.06f, 21f, 0.62f, true, true), new PropKind("sign_road_names", 0.46f, 1.45f, 0.06f, 19f, 0.35f, true, true), new PropKind("sign_speed_limit", 0.31f, 1.4f, 0.05f, 20f, 0.6f, true, true),
            new PropKind("sign_low_water", 0.46f, 1.42f, 0.05f, 22f, 0.85f, true, true), new PropKind("sign_bridge_limits", 0.62f, 1.5f, 0.06f, 34f, 1.5f, true, true), new PropKind("sign_town_limit", 1.1f, 1.25f, 0.08f, 70f, 2.6f, true, true), new PropKind("sign_coop", 2.4f, 2.3f, 0.15f, 480f, 9.5f, true, true),
            // power and relay
            new PropKind("substation_transformer", 1.7f, 1.75f, 1.25f, 19000f, 9f, true, true), new PropKind("substation_bus_frame", 4f, 3.6f, 0.4f, 1600f, 5f, true, true), new PropKind("backup_generator", 0.6f, 0.78f, 1.25f, 980f, 2.2f, true, true)
        };

        public static bool TryGet(string model, out PropKind kind) { for (int i = 0; i < All.Length; i++) if (All[i].Model == model) { kind = All[i]; return true; } kind = default; return false; }
        public static PropKind Get(string model) => TryGet(model, out var k) ? k : throw new ArgumentException("No prop called " + model);
    }
}
