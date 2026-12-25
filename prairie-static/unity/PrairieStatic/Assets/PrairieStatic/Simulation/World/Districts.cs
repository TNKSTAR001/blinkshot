using System;
using PrairieStatic.Sim.Content;

namespace PrairieStatic.Sim
{
    /// <summary>Districts the game ships with. Each call builds a fresh definition, so callers may adjust their copy.</summary>
    public static class Districts
    {
        /// <summary>Calloway County for the first playable chase. See docs/design/DISTRICT.md.</summary>
        public static DistrictDef BridgeAtDusk() => CallowayCounty.Build();
        /// <summary>Level ground for wind_lab and strike_lab: twin ranch houses, a dry and a soaked grass plot, and a sheltered roof.</summary>
        public static DistrictDef TestRange() => TestRangeSite.Build();
    }
}
