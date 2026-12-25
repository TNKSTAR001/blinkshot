using System.Collections.Generic;
using PrairieStatic.Game;

namespace PrairieStatic.UiLab
{
    /// <summary>The list of pictures.</summary>
    static partial class Shots
    {
        public static void Add(List<Shot> all)
        {
            all.Add(new Shot { Name = "kit-type", Scene = 0, Run = _ => KitSheet.Run(KitSheet.TypeAndColour) }); all.Add(new Shot { Name = "kit-type-contrast", Scene = 0, Run = _ => KitSheet.Run(KitSheet.TypeAndColour, new GameSettings { HighContrastInterface = true }) });
            all.Add(new Shot { Name = "kit-glyphs", Scene = 0, Run = _ => KitSheet.Run(KitSheet.Glyphs) }); all.Add(new Shot { Name = "kit-controls", Scene = 0, Run = _ => KitSheet.Run(KitSheet.Controls) });
        }
    }
}
