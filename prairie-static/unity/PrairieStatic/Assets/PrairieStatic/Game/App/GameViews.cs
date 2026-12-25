using System;
using System.Collections.Generic;

namespace PrairieStatic.Game.App
{
    /// <summary>What this build can show, and what is missing from it.</summary>
    public sealed class ViewCatalog
    {
        /// <summary>Needed: cannot be left out by a launch that names the views it wants.</summary>
        public struct Entry { public string Id; public bool Persistent, Needed; public Func<IGameView> Make; }
        public readonly List<Entry> Entries = new List<Entry>(); public readonly List<string> Absent = new List<string>();
        public void Session(string id, Func<IGameView> make, bool needed = false) => Entries.Add(new Entry { Id = id, Make = make, Needed = needed });
        public void Always(string id, Func<IGameView> make) => Entries.Add(new Entry { Id = id, Make = make, Persistent = true });
        public void Missing(string id) => Absent.Add(id);
        public bool Has(string id) { for (int i = 0; i < Entries.Count; i++) if (Entries[i].Id == id) return true; return false; }
    }

    /// <summary>
    /// Every view of the game, in the order they work within a frame. This list is the only place that names them. A PS_NO_ symbol leaves one out of a build; the preview runner sets
    /// those for folders that do not exist or do not compile yet. The product has none of them.
    /// </summary>
    public static class GameViews
    {
        public static void Fill(ViewCatalog c)
        {
#if PS_NO_ACTORS
            c.Missing("actors");
#else
            c.Session("actors", () => new Actors.ActorsView());              // -10
#endif
#if PS_NO_CAMERA
            c.Missing("camera");
#else
            c.Session("camera", () => new Actors.CameraDirector());          //   0
#endif
#if PS_NO_FIELDS
            c.Missing("fields");
#else
            c.Session("fields", () => new World.EnvironmentFields());        //  10
#endif
#if PS_NO_FRAME
            c.Missing("frame");
#else
            c.Session("frame", () => new Rendering.FrameLighting());         //  20
#endif
#if PS_NO_LAND
            c.Missing("land");
#else
            c.Session("land", () => new World.LandView());                   //  30
#endif
#if PS_NO_STRUCTURES
            c.Missing("structures");
#else
            c.Session("structures", () => new Structures.StructuresView());  //  40
#endif
#if PS_NO_EFFECTS
            c.Missing("effects");
#else
            c.Session("effects", () => new Effects.EffectsView());           //  50
#endif
#if PS_NO_STORM
            c.Missing("storm");
#else
            c.Session("storm", () => new Rendering.StormRenderer());         //  60
#endif
#if PS_NO_AUDIO
            c.Missing("audio");
#else
            c.Always("audio", () => new Audio.AudioDirector());              // 100
#endif
#if PS_NO_UI
            c.Missing("interface");
#else
            c.Always("interface", () => new Ui.GameInterface());             // 110
#endif
        }
    }
}
