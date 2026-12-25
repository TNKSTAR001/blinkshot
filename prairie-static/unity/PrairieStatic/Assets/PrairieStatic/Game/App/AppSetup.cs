using System;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// What a host or a test decides before GameApp wakes up. Anything left null gets the product's own. The next GameApp takes Next and leaves an empty one, so
    /// nothing carries over from one run to another.
    /// </summary>
    public sealed class AppSetup
    {
        public static AppSetup Next = new AppSetup();

        public LaunchOptions Launch;
        public IWorldSource Worlds;
        public ISaves Saves;
        public IFramePacer Pacer;
        /// <summary>Fills the catalogue of views; GameViews.Fill when null.</summary>
        public Action<ViewCatalog> Views;
        /// <summary>The scripted driver for a decision ("stay", "probe", "bridge"; null leaves it to the driver).</summary>
        public Func<string, IPilot> Pilots;
        /// <summary>Remembers worlds between automated runs so that a picture late in a chase does not start from zero. Null remembers nothing.</summary>
        public ISnapshotShelf Snapshots;

        internal static AppSetup Take() { AppSetup s = Next ?? new AppSetup(); Next = new AppSetup(); return s; }
    }

    /// <summary>Worlds put by from earlier automated runs of exactly the same chase.</summary>
    public interface ISnapshotShelf
    {
        /// <summary>The latest world at or before a tick, or null. pilot is the scripted driver's own state, or null.</summary>
        SaveNode Find(string chase, int tick, out SaveNode pilot);
        void Keep(string chase, int tick, SaveNode world, SaveNode pilot);
    }
}
