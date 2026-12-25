using NUnit.Framework;
using UnityEngine;

namespace PrairieStatic.Game.Tests
{
    public sealed class MaterialLibraryTests
    {
        static MaterialLibrary With(string entries) { var lib = new MaterialLibrary(); lib.AddPack("test", "{\"materials\":{" + entries + "}}"); return lib; }

        [Test] public void Every_material_gets_all_three_maps_even_when_it_names_none()
        {
            MaterialLibrary lib = With("\"plain\":{\"color\":[0.5,0.4,0.3]}"); Material m = lib.Get("plain");
            Assert.That(m.GetTexture("_BaseMap"), Is.SameAs(lib.White)); Assert.That(m.GetTexture("_NormalMap"), Is.SameAs(lib.Flat)); Assert.That(m.GetTexture("_MaskMap"), Is.SameAs(lib.White));
            Assert.That(m.GetFloat("_Metallic"), Is.EqualTo(0f)); Assert.That(m.GetFloat("_Smoothness"), Is.EqualTo(0.35f).Within(1e-5f));
        }

        [Test] public void Clean_glass_carries_no_dirt_and_is_smooth()
        {
            MaterialLibrary lib = With("\"pane\":{\"shader\":\"Glass\",\"color\":[0.9,0.95,0.93,0.1]}"); Material m = lib.Get("pane");
            Assert.That(m.shader.name, Is.EqualTo("PrairieStatic/Glass")); Assert.That(m.GetTexture("_BaseMap"), Is.SameAs(lib.Clear)); Assert.That(m.GetTexture("_NormalMap"), Is.SameAs(lib.Flat));
            Assert.That(m.GetFloat("_Smoothness"), Is.EqualTo(0.97f).Within(1e-5f)); Assert.That(((Texture2D)m.GetTexture("_BaseMap")).GetPixel(0, 0).a, Is.EqualTo(0f));
        }

        [Test] public void Unknown_names_give_a_visible_material_and_are_reported()
        {
            MaterialLibrary lib = With("\"a\":{}"); Assert.That(lib.Get("no_such_thing"), Is.Not.Null); Assert.That(lib.Missing, Is.EqualTo(new[] { "no_such_thing" })); Assert.That(lib.Get("a"), Is.SameAs(lib.Get("a")));
        }

        [Test] public void Tiling_is_repeats_per_unit_and_one_when_absent()
        {
            MaterialLibrary lib = With("\"tile\":{\"tiling\":[0.5,0.25]},\"none\":{}"); Assert.That(lib.Tiling("tile"), Is.EqualTo(new Vector2(0.5f, 0.25f))); Assert.That(lib.Tiling("none"), Is.EqualTo(Vector2.one));
            Assert.That(lib.Get("tile").GetTextureScale("_BaseMap"), Is.EqualTo(new Vector2(0.5f, 0.25f)));
        }

        [Test] public void Extra_numbers_reach_the_shader()
        {
            Assert.That(With("\"skin\":{\"floats\":{\"_Reflectance\":0.03}}").Get("skin").GetFloat("_Reflectance"), Is.EqualTo(0.03f).Within(1e-6f));
        }

        [Test] public void Extra_colours_reach_the_shader()
        {
            Color c = With("\"leaf\":{\"shader\":\"Foliage\",\"colors\":{\"_Transmission\":[0.8,1,0.4]}}").Get("leaf").GetColor("_Transmission"); Assert.That(c.r, Is.EqualTo(0.8f).Within(0.004f)); Assert.That(c.b, Is.EqualTo(0.4f).Within(0.004f));
        }
    }
}
