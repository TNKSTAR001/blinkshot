using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Lifts saved trees from the version they were written in to the current one, one step at a time. A step knows only its own two versions, so old steps never change.
    /// When saved data changes shape: raise the version, add the step here in the same commit, keep a file from the old version as a test.
    /// </summary>
    public static class SaveMigrations
    {
        /// <summary>Changes a tree written by version From into one that version From + 1 would have written.</summary>
        public readonly struct Step
        {
            public readonly int From; public readonly Action<SaveNode> Apply;
            public Step(int from, Action<SaveNode> apply) { From = from; Apply = apply; }
        }

        /// <summary>Steps for a saved world (SimConstants.SaveVersion) and for a profile (Career.Version). Both formats are in their first version.</summary>
        public static readonly IReadOnlyList<Step> World = Array.Empty<Step>(), Profile = Array.Empty<Step>();

        /// <summary>Brings node to the current version and stamps it. Throws FormatException when it is newer than this build or a step is missing.</summary>
        public static void Lift(SaveNode node, int current, IReadOnlyList<Step> steps)
        {
            int v = node.GetInt("version"); if (v < 1) throw new FormatException("The save has no version"); if (v > current) throw new FormatException("The save is from a newer version of the game (" + v + ", this one reads up to " + current + ")");
            for (; v < current; v++)
            {
                bool done = false; for (int i = 0; i < steps.Count && !done; i++) if (steps[i].From == v) { steps[i].Apply(node); done = true; }
                if (!done) throw new FormatException("Nothing turns save version " + v + " into " + (v + 1));
            }
            node.Set("version", current);
        }
    }
}
