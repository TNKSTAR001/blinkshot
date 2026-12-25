using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>Colours of a building that repaint a shared surface. Stored per building in its state texture; a vertex names one by number.</summary>
    public enum Paint : byte { None, Wall, Trim, Door, Dark, Roof, Bare, Porch, RoomA, RoomB, RoomC, RoomD, Wood, FabricA, FabricB, Appliance, Curtain, Sign, Neon, Bulb, Count }

    /// <summary>One kind of surface a building is made of: which library material it uses, how its pattern lies, and what it looks like without it.</summary>
    public sealed class Finish
    {
        public readonly string Name; public readonly string[] Library; public readonly Color Plain; public readonly float Smoothness, Metallic; public readonly Grain Grain;
        /// <summary>Seen from both sides, and with holes in it.</summary>
        public bool Sheet, Cutout;
        /// <summary>How much rain it soaks up, and how much weather shows on it.</summary>
        public float Porosity = 0.3f, Grime = 0.8f;
        public Finish(string name, Grain grain, Color plain, float smoothness, float metallic, params string[] library) { Name = name; Grain = grain; Plain = plain; Smoothness = smoothness; Metallic = metallic; Library = library; }

        public const string Clapboard = "clapboard", Vinyl = "vinyl", Brick = "brick", Block = "block", Silo = "silo", Concrete = "concrete", Ribbed = "ribbed", TinRoof = "tin", Shingle = "shingle", Painted = "painted", Enamel = "enamel", Lumber = "lumber", Plank = "plank",
            Osb = "osb", Plywood = "plywood", Drywall = "drywall", Paper = "paper", Batts = "batts", Floor = "floor", Lino = "lino", Cloth = "cloth", Steel = "steel", Riveted = "riveted", Asphalt = "asphalt", Felt = "felt", Splinters = "splinters", Torn = "torn", Lettering = "lettering", Glow = "glow", Glass = "glass", Far = "far";

        static Color C(float r, float g, float b) => new Color(r, g, b, 1f);
        public static readonly Finish[] All =
        {
            new Finish(Clapboard, Grain.AlongU, C(.80f, .79f, .75f), .30f, 0f, "clapboard_white_peeling", "bld_clapboard_white"), new Finish(Vinyl, Grain.AlongU, C(.78f, .77f, .74f), .42f, 0f, "vinyl_siding", "bld_vinyl_siding"),
            new Finish(Brick, Grain.AlongU, C(.48f, .27f, .21f), .20f, 0f, "brick_veneer", "bld_brick_veneer"), new Finish(Block, Grain.AlongU, C(.52f, .51f, .49f), .18f, 0f, "cinder_block", "bld_cinder_block"), new Finish(Silo, Grain.AlongV, C(.60f, .59f, .55f), .20f, 0f, "concrete_silo", "bld_concrete_silo"),
            new Finish(Concrete, Grain.AlongV, C(.50f, .49f, .46f), .20f, 0f, "concrete_aged", "bld_concrete_aged"), new Finish(Ribbed, Grain.AlongV, C(.80f, .79f, .77f), .45f, .1f, "corrugated_painted_white_chalked", "bld_corrugated_painted") { Sheet = true },
            new Finish(TinRoof, Grain.AlongV, C(.45f, .33f, .27f), .35f, .4f, "tin_roof_rusty", "bld_tin_roof_rusty") { Sheet = true }, new Finish(Shingle, Grain.AlongU, C(.25f, .25f, .26f), .12f, 0f, "asphalt_shingle", "bld_shingle_grey"),
            new Finish(Painted, Grain.AlongU, C(.80f, .79f, .76f), .38f, 0f, "painted_wood_white", "bld_painted_wood"), new Finish(Enamel, Grain.AlongV, C(.78f, .78f, .77f), .52f, .1f, "painted_metal_worn", "bld_painted_metal"),
            new Finish(Lumber, Grain.AlongV, C(.68f, .52f, .34f), .25f, 0f, "framing_lumber", "bld_framing_lumber"), new Finish(Plank, Grain.AlongU, C(.42f, .34f, .26f), .18f, 0f, "plank_sheathing", "bld_plank_sheathing"), new Finish(Osb, Grain.AlongU, C(.62f, .47f, .29f), .22f, 0f, "osb", "bld_osb"),
            new Finish(Plywood, Grain.AlongU, C(.66f, .50f, .33f), .25f, 0f, "plywood", "bld_plywood"), new Finish(Drywall, Grain.AlongV, C(.78f, .76f, .72f), .15f, 0f, "drywall", "bld_drywall"), new Finish(Paper, Grain.AlongV, C(.66f, .62f, .52f), .16f, 0f, "str_wallpaper"),
            new Finish(Batts, Grain.AlongV, C(.84f, .70f, .48f), .05f, 0f, "insulation", "bld_insulation"), new Finish(Floor, Grain.AlongU, C(.42f, .26f, .15f), .45f, 0f, "wood_floor", "bld_wood_floor"), new Finish(Lino, Grain.AlongV, C(.52f, .52f, .45f), .50f, 0f, "linoleum", "bld_linoleum"),
            new Finish(Cloth, Grain.AlongV, C(.75f, .72f, .66f), .10f, 0f, "fabric_canvas", "bld_fabric_canvas") { Sheet = true }, new Finish(Steel, Grain.AlongV, C(.38f, .38f, .35f), .35f, .3f, "bridge_steel", "bld_bridge_steel"), new Finish(Riveted, Grain.AlongV, C(.38f, .38f, .35f), .35f, .3f, "bridge_steel_riveted", "bld_bridge_steel_riveted"),
            new Finish(Asphalt, Grain.AlongV, C(.20f, .20f, .20f), .15f, 0f, "asphalt_aged", "road_bridge_deck", "road_asphalt_aged"), new Finish(Felt, Grain.AlongV, C(.09f, .09f, .09f), .15f, 0f, "roofing_felt", "rubber", "bld_rubber") { Sheet = true },
            new Finish(Splinters, Grain.AlongV, C(.66f, .50f, .33f), .15f, 0f, "wood_splinters", "bld_wood_splinters") { Sheet = true, Cutout = true }, new Finish(Torn, Grain.AlongV, C(.66f, .50f, .33f), .15f, 0f, "wood_broken", "bld_wood_broken") { Sheet = true },
            new Finish(Lettering, Grain.AlongV, C(.2f, .2f, .2f), .2f, 0f, "str_lettering") { Sheet = true, Cutout = true }, new Finish(Glow, Grain.AlongV, C(1f, .9f, .7f), .5f, 0f), new Finish(Glass, Grain.AlongV, C(.1f, .12f, .12f), .95f, 0f, "glass_dirty", "bld_glass_dirty"),
            new Finish(Far, Grain.AlongV, Color.white, 1f, 1f)
        };
        static Finish()
        {
            foreach (string s in new[] { Lumber, Plank, Osb, Plywood, Splinters, Torn, Batts, Cloth }) Of(s).Porosity = 0.9f; foreach (string s in new[] { Brick, Block, Silo, Concrete, Asphalt, Shingle, Drywall, Paper }) Of(s).Porosity = 0.55f; foreach (string s in new[] { Vinyl, Ribbed, Enamel, Steel, Riveted, Glass }) Of(s).Porosity = 0.05f;
            foreach (string s in new[] { Drywall, Paper, Batts, Floor, Lino, Cloth, Glow, Lettering, Glass }) Of(s).Grime = 0f; foreach (string s in new[] { Lumber, Osb, Plywood, Felt }) Of(s).Grime = 0.35f; Of(Silo).Grime = 1.1f;
        }
        public static Finish Of(string name) { for (int i = 0; i < All.Length; i++) if (All[i].Name == name) return All[i]; throw new ArgumentException("No finish named " + name); }
    }

    /// <summary>What one solid of a component is finished with.</summary>
    public struct Look
    {
        public string Finish; public Paint Paint; public Look(string finish, Paint paint = Paint.None) { Finish = finish; Paint = paint; }

        /// <summary>Finish of a solid from the part it belongs to. The tone says which role it plays, the material what it is made of.</summary>
        public static Look Of(ComponentDef c, string style, SolidTone tone, MaterialKind m, int room)
        {
            bool bridge = c.Kind == ComponentKind.BridgeTrussMember || c.Kind == ComponentKind.BridgeRail || c.Kind == ComponentKind.BridgeDeckPanel;
            switch (tone)
            {
                case SolidTone.Glass: return new Look(Structures.Finish.Glass);
                case SolidTone.Accent: return new Look(Structures.Finish.Enamel, Paint.Door);
                case SolidTone.Dark: return bridge ? new Look(Structures.Finish.Steel) : new Look(Structures.Finish.Enamel, c.Kind == ComponentKind.Truss ? Paint.Bare : Paint.Dark);
                case SolidTone.Trim:
                    switch (m) { case MaterialKind.Drywall: return new Look(Structures.Finish.Drywall, RoomPaint(room)); case MaterialKind.Concrete: return new Look(Structures.Finish.Concrete); case MaterialKind.Fabric: return new Look(Structures.Finish.Cloth, Paint.FabricB); }
                    if (c.Kind == ComponentKind.Furnishing) return new Look(m == MaterialKind.Fabric ? Structures.Finish.Cloth : Structures.Finish.Enamel, Paint.Appliance);
                    return new Look(m == MaterialKind.StructuralSteel || m == MaterialKind.Aluminium || m == MaterialKind.Plastic || m == MaterialKind.VinylSiding ? Structures.Finish.Enamel : Structures.Finish.Painted, Paint.Trim);
                case SolidTone.Bare: if (m == MaterialKind.Osb) return new Look(Structures.Finish.Osb); if (m == MaterialKind.PlankBoard) return new Look(Structures.Finish.Plank); if (m == MaterialKind.Hardwood) return new Look(Structures.Finish.Floor, Paint.Wood); return new Look(Structures.Finish.Lumber);
            }
            switch (m)
            {
                case MaterialKind.Softwood: return c.Kind == ComponentKind.PorchPost || c.Kind == ComponentKind.PorchRoof || c.Kind == ComponentKind.Fascia || c.Kind == ComponentKind.Stairs ? new Look(Structures.Finish.Painted, c.Kind == ComponentKind.Stairs ? Paint.Porch : Paint.Trim) : c.Kind == ComponentKind.Door ? new Look(Structures.Finish.Painted, Paint.Door) : new Look(Structures.Finish.Lumber);
                case MaterialKind.Hardwood: return c.Kind == ComponentKind.Door ? new Look(Structures.Finish.Painted, Paint.Door) : new Look(Structures.Finish.Floor, Paint.Wood);
                case MaterialKind.Plywood: return new Look(Structures.Finish.Plywood); case MaterialKind.Osb: return new Look(Structures.Finish.Osb);
                case MaterialKind.PlankBoard: return c.Kind == ComponentKind.FloorDeck || c.Kind == ComponentKind.FloorJoists ? c.Room >= 0 ? new Look(Structures.Finish.Floor) : new Look(Structures.Finish.Painted, Paint.Porch) : c.Kind == ComponentKind.PorchRoof ? new Look(Structures.Finish.Painted, Paint.Trim) : new Look(Structures.Finish.Plank);
                case MaterialKind.Drywall: return new Look(Structures.Finish.Drywall, c.Kind == ComponentKind.Ceiling ? Paint.None : RoomPaint(room));
                case MaterialKind.Brick: return new Look(Structures.Finish.Brick); case MaterialKind.ReinforcedConcrete: return new Look(c.Kind == ComponentKind.SiloShell || c.Kind == ComponentKind.HeadHouse ? Structures.Finish.Silo : Structures.Finish.Concrete);
                case MaterialKind.Concrete: return new Look(c.Kind == ComponentKind.WallFrame || c.Kind == ComponentKind.Siding || style == "block" ? Structures.Finish.Block : Structures.Finish.Concrete, c.Kind == ComponentKind.WallFrame ? Paint.Wall : Paint.None);
                case MaterialKind.CorrugatedSteel: case MaterialKind.StandingSeam: return c.Kind == ComponentKind.GarageDoor || c.Kind == ComponentKind.Furnishing ? new Look(Structures.Finish.Enamel, c.Kind == ComponentKind.GarageDoor ? Paint.Trim : Paint.Appliance) : new Look(Structures.Finish.Ribbed, c.Kind == ComponentKind.MetalRoofPanel || c.Kind == ComponentKind.RoofCover ? Paint.Roof : Paint.Wall);
                case MaterialKind.Tin: return new Look(Structures.Finish.TinRoof);
                case MaterialKind.StructuralSteel: return bridge ? new Look(Structures.Finish.Steel) : new Look(Structures.Finish.Enamel, c.Kind == ComponentKind.Door ? Paint.Door : c.Kind == ComponentKind.Furnishing ? Paint.Appliance : c.Kind == ComponentKind.Tank || c.Kind == ComponentKind.ConveyorLeg ? Paint.Wall : Paint.Bare);
                case MaterialKind.Glass: return c.Kind == ComponentKind.Door ? new Look(Structures.Finish.Enamel, Paint.Trim) : new Look(Structures.Finish.Glass);
                case MaterialKind.AsphaltShingle: return new Look(Structures.Finish.Shingle, Paint.Roof); case MaterialKind.VinylSiding: return style == "lap-siding" ? new Look(Structures.Finish.Vinyl, Paint.Wall) : new Look(Structures.Finish.Enamel, Paint.Trim); case MaterialKind.ClapboardSiding: case MaterialKind.FiberCement: return new Look(Structures.Finish.Clapboard, Paint.Wall);
                case MaterialKind.Insulation: return new Look(Structures.Finish.Batts); case MaterialKind.Rubber: return new Look(Structures.Finish.Felt); case MaterialKind.Fabric: return new Look(Structures.Finish.Cloth, c.Kind == ComponentKind.Awning ? Paint.Door : Paint.FabricA);
                case MaterialKind.Copper: return new Look(Structures.Finish.Enamel, Paint.Bare); case MaterialKind.Plastic: return new Look(Structures.Finish.Enamel, c.Kind == ComponentKind.SignPanel ? Paint.Sign : Paint.Appliance); case MaterialKind.Aluminium: return new Look(Structures.Finish.Enamel, Paint.Trim);
                default: return new Look(Structures.Finish.Enamel, Paint.Bare);
            }
        }
        public static Paint RoomPaint(int room) => room < 0 ? Paint.RoomA : (Paint)((int)Paint.RoomA + room % 4);
    }
}
