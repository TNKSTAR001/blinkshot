using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game.Structures
{
    /// <summary>
    /// Materials for the things this view builds itself, by what they are. Each is looked for in the library under a few names and falls back to a plain
    /// colour of the right value, so a missing pack shows as a dull pole and not as a white one. Missing lists what had to fall back.
    /// </summary>
    internal sealed class PropMaterials
    {
        public const string Pole = "pole", Timber = "timber", Galvanised = "galvanised", Porcelain = "porcelain", Tank = "tank", Rust = "rust", Soil = "soil", Torn = "torn wood", Tin = "tin", TinRust = "rusty tin", Straw = "straw", Bark = "bark",
            Leaf = "leaf", Cedar = "cedar", Plastic = "plastic bag", Board = "board", Paint = "paint", Rubber = "rubber", Glass = "lamp glass", Lamp = "lamp", Red = "red paint", Yellow = "guard yellow", Concrete = "concrete", Brick = "brick", Shingle = "shingle",
            Panel = "panel", Insulation = "insulation", Drywall = "drywall", Cloth = "cloth", Copper = "copper", Black = "black";
        struct Recipe { public string[] Names; public Color Tint; public float Metal, Smooth; public Color Plain; public bool TwoSided; }
        static readonly Dictionary<string, Recipe> Recipes = new Dictionary<string, Recipe>
        {
            { Pole, R(new Color(1f, 1f, 1f), new Color(0.44f, 0.38f, 0.32f), 0f, 0.18f, "prop_farm_pole", "pole_wood", "utility_pole") },
            { Timber, R(new Color(0.78f, 0.75f, 0.72f), new Color(0.47f, 0.42f, 0.36f), 0f, 0.16f, "prop_farm_timber", "weathered_timber", "framing_lumber", "bld_framing_lumber") },
            { Galvanised, R(Color.white, new Color(0.60f, 0.61f, 0.61f), 0.85f, 0.45f, "prop_farm_galv", "galvanized", "galvanised") },
            { Porcelain, R(Color.white, new Color(0.34f, 0.19f, 0.13f), 0f, 0.86f, "porcelain_brown") }, { Glass, R(Color.white, new Color(0.75f, 0.78f, 0.76f), 0f, 0.9f, "lamp_glass") },
            { Tank, R(new Color(0.93f, 0.95f, 0.95f), new Color(0.62f, 0.65f, 0.65f), 0f, 0.42f, "painted_metal", "bld_painted_metal", "painted_metal_worn") }, { Paint, R(Color.white, new Color(0.80f, 0.80f, 0.77f), 0f, 0.4f, "painted_metal", "bld_painted_metal", "painted_metal_worn") },
            { Red, R(Color.white, new Color(0.62f, 0.13f, 0.09f), 0f, 0.4f, "paint_red") }, { Yellow, R(Color.white, new Color(0.86f, 0.66f, 0.12f), 0f, 0.35f, "paint_yellow") }, { Black, R(Color.white, new Color(0.12f, 0.12f, 0.12f), 0f, 0.4f, "plastic_black") },
            { Rust, R(Color.white, new Color(0.45f, 0.28f, 0.19f), 0.2f, 0.2f, "prop_farm_rust", "rusty_steel", "tin_roof_rusty", "bld_tin_roof_rusty") }, { Copper, R(Color.white, new Color(0.42f, 0.30f, 0.22f), 0.5f, 0.4f, "copper_old") },
            { Soil, R(Color.white, new Color(0.40f, 0.29f, 0.21f), 0f, 0.1f, "dirt_dry", "ground_dirt_dry") }, { Torn, R(Color.white, new Color(0.72f, 0.56f, 0.38f), 0f, 0.14f, "wood_broken", "bld_wood_broken") },
            { Tin, R(Color.white, new Color(0.63f, 0.64f, 0.64f), 0.8f, 0.42f, "corrugated_steel", "bld_corrugated_steel") }, { TinRust, R(Color.white, new Color(0.50f, 0.36f, 0.28f), 0.3f, 0.28f, "tin_roof_rusty", "bld_tin_roof_rusty") },
            { Straw, R(Color.white, new Color(0.68f, 0.57f, 0.36f), 0f, 0.12f, "hay", "crop_hay") }, { Bark, R(Color.white, new Color(0.33f, 0.27f, 0.22f), 0f, 0.12f, "bark_elm", "bark", "tree_bark") }, { Board, R(Color.white, new Color(0.64f, 0.52f, 0.37f), 0f, 0.2f, "plank_sheathing", "bld_plank_sheathing", "framing_lumber") },
            { Leaf, T(new Color(0.30f, 0.35f, 0.17f), 0.25f) }, { Cedar, T(new Color(0.20f, 0.26f, 0.15f), 0.2f) }, { Plastic, T(new Color(0.88f, 0.88f, 0.86f), 0.5f) }, { Cloth, T(new Color(0.55f, 0.52f, 0.47f), 0.1f) },
            { Rubber, R(Color.white, new Color(0.13f, 0.13f, 0.13f), 0f, 0.25f, "rubber", "bld_rubber") }, { Concrete, R(Color.white, new Color(0.66f, 0.64f, 0.60f), 0f, 0.15f, "concrete_aged", "bld_concrete_aged") }, { Brick, R(Color.white, new Color(0.55f, 0.32f, 0.25f), 0f, 0.15f, "brick_veneer", "bld_brick_veneer") },
            { Shingle, R(Color.white, new Color(0.38f, 0.37f, 0.36f), 0f, 0.1f, "asphalt_shingle", "shingle_grey", "bld_shingle_grey") }, { Panel, R(Color.white, new Color(0.70f, 0.57f, 0.40f), 0f, 0.15f, "osb", "bld_osb", "plywood") }, { Insulation, T(new Color(0.88f, 0.62f, 0.60f), 0.02f) }, { Drywall, R(Color.white, new Color(0.84f, 0.83f, 0.80f), 0f, 0.05f, "drywall", "bld_drywall") }
        };
        static Recipe R(Color tint, Color plain, float metal, float smooth, params string[] names) => new Recipe { Names = names, Tint = tint, Plain = plain, Metal = metal, Smooth = smooth };
        static Recipe T(Color plain, float smooth) => new Recipe { Names = new string[0], Tint = Color.white, Plain = plain, Smooth = smooth, TwoSided = true };

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap"), NormalMap = Shader.PropertyToID("_NormalMap"), MaskMap = Shader.PropertyToID("_MaskMap"), Metallic = Shader.PropertyToID("_Metallic"), Smoothness = Shader.PropertyToID("_Smoothness"), Emission = Shader.PropertyToID("_Emission");
        readonly MaterialLibrary _library; readonly Dictionary<string, Material> _made = new Dictionary<string, Material>(); readonly List<Material> _own = new List<Material>();
        public readonly List<string> Missing = new List<string>();
        public PropMaterials(MaterialLibrary library) { _library = library; }

        /// <summary>By one of the names above, or straight from the library.</summary>
        public Material Get(string what)
        {
            if (_made.TryGetValue(what, out Material m)) return m;
            if (!Recipes.TryGetValue(what, out Recipe r)) m = _library.Get(what);
            else
            {
                foreach (string name in r.Names) if (_library.Has(name)) { m = r.Tint == Color.white ? _library.Get(name) : Own(_library.Clone(name)); if (r.Tint != Color.white) m.SetColor(BaseColor, r.Tint); break; }
                if (m == null) { if (r.Names.Length > 0) Missing.Add(what); m = Plain(what, r.Plain, r.Metal, r.Smooth, r.TwoSided); }
            }
            m.enableInstancing = true; _made[what] = m; return m;
        }
        public Material[] Get(string[] what) { var l = new Material[what.Length]; for (int i = 0; i < l.Length; i++) l[i] = Get(what[i]); return l; }
        public Material Plain(string name, Color color, float metal, float smooth, bool twoSided)
        {
            Shader s = Shader.Find(twoSided ? "PrairieStatic/LitTwoSided" : "PrairieStatic/Lit"); if (s == null) s = Shader.Find("PrairieStatic/Lit"); var m = Own(new Material(s) { name = "line " + name });
            m.SetColor(BaseColor, color); m.SetTexture(BaseMap, _library.White); m.SetTexture(NormalMap, _library.Flat); m.SetTexture(MaskMap, _library.White); m.SetFloat(Metallic, metal); m.SetFloat(Smoothness, smooth); m.enableInstancing = true; return m;
        }
        public Material Own(Material m) { _own.Add(m); return m; }
        public void Destroy() { foreach (Material m in _own) Object.Destroy(m); _own.Clear(); _made.Clear(); }
    }
}
