using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>One loaded world with its clock, its place in the scene and what the application remembers about it.</summary>
    public sealed class GameSession
    {
        public readonly ChaseTicket Ticket; public readonly IWorld World; public readonly SimContext Sim; public readonly SimPump Pump;
        public readonly EventCursor Events = new EventCursor(); public readonly AutosaveTimer Autosave = new AutosaveTimer();
        /// <summary>Parent of everything the session's views create.</summary>
        public GameObject Root;
        /// <summary>Views are built and the persistent ones have been told.</summary>
        public bool Announced;
        /// <summary>The result is in the books, or there is nothing to put there.</summary>
        public bool Settled;
        /// <summary>Real seconds since the chase finished, and the tick of the last save.</summary>
        public float SinceFinish; public int SavedTick = -1;

        public GameSession(ChaseTicket ticket, IWorld world, bool threaded) { Ticket = ticket; World = world; Sim = world.Context; Pump = new SimPump(world, threaded); }

        /// <summary>Played for keeps: has an unfinished state worth saving and a result to put in the books. Demonstrations and the backdrop do not.</summary>
        public bool Counts => !Ticket.Backdrop && Sim.Mission != null && !string.IsNullOrEmpty(Sim.Scenario.MissionId);
        public MissionPhase Phase => Sim.Mission?.Phase ?? MissionPhase.Observe;
        public bool Finished => Sim.Mission != null && Sim.Mission.Phase == MissionPhase.Complete && Sim.Mission.Result != null;

        public SavedChase Describe() => new SavedChase { ScenarioId = Sim.Scenario.Id, Title = Sim.Scenario.Title, Seed = Sim.Scenario.Seed, Clock = Sim.Clock, Played = Sim.Time, SavedAt = System.DateTime.Now };
    }
}
