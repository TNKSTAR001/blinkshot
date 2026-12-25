using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Every building the game knows how to frame. Blueprints are generated on first use and kept by the library's owner, never in static state,
    /// so two simulations in one process cannot influence each other.
    /// </summary>
    internal sealed class ArchetypeLibrary
    {
        static readonly string[] Names = { "farmhouse_1948", "ranch_2012", "small_house", "postframe_barn_1978", "postframe_shed_1969", "grain_elevator_1955", "bridge_pratt_1936", "relay_station", "water_tower", "diner" };
        readonly StructureBlueprint[] _built = new StructureBlueprint[Names.Length];

        public static IReadOnlyList<string> Ids => Names;
        public static bool Knows(string id) => Array.IndexOf(Names, id) >= 0;

        /// <summary>Null for an unknown id.</summary>
        public StructureBlueprint Get(string id)
        {
            int i = Array.IndexOf(Names, id); if (i < 0) return null;
            return _built[i] ?? (_built[i] = Generate(id));
        }
        static StructureBlueprint Generate(string id)
        {
            switch (id)
            {
                case "ranch_2012": return Archetypes.Ranch2012();
                default: return null;
            }
        }
    }
}
