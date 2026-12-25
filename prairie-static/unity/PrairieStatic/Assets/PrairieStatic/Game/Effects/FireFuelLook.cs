using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>What a burning thing looks like from the outside: how dirty its flame and smoke are.</summary>
    public struct FireFuelLook
    {
        /// <summary>Colour of the soot-laden smoke of open flame and of the pale smoke of smouldering, linear albedo.</summary>
        public Color Flaming, Smoldering;
        /// <summary>How much smoke a megawatt makes, 1 = dry grass. Flame colour against that of dry wood.</summary>
        public float Smoke; public Color Flame;

        // Albedo follows the share of soot: tar, tyres and plastics give black smoke, dry plants brown-grey, wet straw a dense yellowish white made of tar droplets and steam.
        static readonly FireFuelLook Grass = new FireFuelLook { Flaming = new Color(0.40f, 0.35f, 0.29f), Smoldering = new Color(0.72f, 0.69f, 0.60f), Smoke = 1f, Flame = new Color(1f, 0.86f, 0.72f) };
        static readonly FireFuelLook Straw = new FireFuelLook { Flaming = new Color(0.34f, 0.27f, 0.20f), Smoldering = new Color(0.74f, 0.70f, 0.55f), Smoke = 1.35f, Flame = new Color(1f, 0.90f, 0.74f) };
        static readonly FireFuelLook Wood = new FireFuelLook { Flaming = new Color(0.17f, 0.15f, 0.135f), Smoldering = new Color(0.58f, 0.56f, 0.53f), Smoke = 1.2f, Flame = Color.white };
        static readonly FireFuelLook Tar = new FireFuelLook { Flaming = new Color(0.022f, 0.020f, 0.019f), Smoldering = new Color(0.30f, 0.29f, 0.27f), Smoke = 3f, Flame = new Color(1f, 0.72f, 0.50f) };
        static readonly FireFuelLook Cloth = new FireFuelLook { Flaming = new Color(0.07f, 0.065f, 0.06f), Smoldering = new Color(0.45f, 0.44f, 0.41f), Smoke = 2f, Flame = new Color(1f, 0.85f, 0.70f) };

        public static FireFuelLook Of(in FireNode n, SimContext sim)
        {
            if (n.Fuel.Kind == EntityKind.StructureComponent && sim.Structures != null)
            {
                StructureInstance s = sim.Structures.Get(n.Fuel.Id); if (s == null || n.Fuel.Sub < 0 || n.Fuel.Sub >= s.Archetype.Components.Length) return Wood; ComponentDef c = s.Archetype.Components[n.Fuel.Sub];
                switch (c.Material) { case MaterialKind.AsphaltShingle: case MaterialKind.Rubber: case MaterialKind.Plastic: case MaterialKind.VinylSiding: return Tar; case MaterialKind.Insulation: case MaterialKind.Fabric: return Cloth; case MaterialKind.Vegetation: return Straw; default: return Wood; }
            }
            if (n.Fuel.Kind == EntityKind.Vehicle) return Tar; SurfaceType surface = sim.Terrain.Surface(n.Position.X, n.Position.Z); return surface == SurfaceType.Wheat || surface == SurfaceType.Stubble ? Straw : Grass;
        }

        /// <summary>Smoke colour now: from open flame through damp fuel, where most of what rises is steam, to a smoulder.</summary>
        public Color Now(in FireNode n)
        {
            float pale = n.State == BurnState.Smoldering ? 1f : n.State == BurnState.Decaying ? 0.6f : Mathf.Clamp01(n.Moisture * 2.2f) * 0.8f; return Color.Lerp(Flaming, Smoldering, pale);
        }
    }
}
