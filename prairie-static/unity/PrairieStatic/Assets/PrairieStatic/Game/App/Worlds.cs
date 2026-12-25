using System.Collections.Generic;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>A world as the application sees it. The real one wraps SimWorld; tests bring their own.</summary>
    public interface IWorld
    {
        /// <summary>The same object for the whole life of the world.</summary>
        SimContext Context { get; }
        /// <summary>Names this one evening for the books and the photo folder. A retry gets a new name, a reloaded save keeps its own.</summary>
        string Id { get; }
        /// <summary>Advances exactly one tick. Runs on the simulation thread in worker mode.</summary>
        void Tick(in PlayerCommand command);
        /// <summary>Everything needed to go on from here. Shares nothing with the world, so it can be written to disk while the world runs on.</summary>
        SaveNode Save();
        /// <summary>Adds what each system costs, for the developer overlay and automated runs. May add nothing.</summary>
        void Costs(List<SystemCost> into);
    }

    /// <summary>Makes worlds. Scenario runs on the main thread; Create and Load run on a loading thread and never touch the engine.</summary>
    public interface IWorldSource
    {
        /// <summary>Behind the title page, and what a first press of "start" opens.</summary>
        string DefaultScenario { get; }
        /// <summary>A fresh description the caller may change before Create. Null when there is no such scenario.</summary>
        ScenarioDef Scenario(string id);
        IWorld Create(ScenarioDef scenario);
        /// <summary>Throws FormatException when the tree is not a save this version can open.</summary>
        IWorld Load(SaveNode save);
    }

    /// <summary>Turns a person's hands into the next tick's command. Called on the main thread only.</summary>
    public interface ICommandSource { void Next(out PlayerCommand command); }

    /// <summary>
    /// Plays instead of a person: the scripted driver of an automated run. Called right before the tick, on whichever thread that runs, so it may read the
    /// world and nothing else.
    /// </summary>
    public interface IPilot
    {
        void Next(SimContext world, out PlayerCommand command);
        /// <summary>What it needs to go on after its world has been saved and loaded again.</summary>
        void Save(SaveNode node);
        void Load(SaveNode node);
    }
}
