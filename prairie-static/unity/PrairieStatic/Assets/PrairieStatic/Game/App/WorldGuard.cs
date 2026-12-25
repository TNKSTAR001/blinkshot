using PrairieStatic.Sim;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// Finds code that reads the world while the worker could be running it. For checks with ticks inline: every system is taken out of the context where the worker would start and put back
    /// where the next frame waits for it, so a late reader fails at once with its own name in the stack instead of once a week with a torn number.
    /// </summary>
    public sealed class WorldGuard
    {
        SimContext _of; SimContext _kept;
        public bool Closed => _of != null;

        public void Close(SimContext c) { if (_of != null || c == null) return; _kept = new SimContext(); Copy(c, _kept); Copy(new SimContext { Scenario = c.Scenario, District = c.District }, c); _of = c; }
        public void Open() { if (_of == null) return; Copy(_kept, _of); _of = null; _kept = null; }

        static void Copy(SimContext a, SimContext b)
        {
            b.Scenario = a.Scenario; b.District = a.District; b.Tick = a.Tick; b.Time = a.Time; b.Events = a.Events; b.Command = a.Command; b.Terrain = a.Terrain; b.Collision = a.Collision; b.Ground = a.Ground; b.Roads = a.Roads;
            b.Weather = a.Weather; b.Vortices = a.Vortices; b.Crops = a.Crops; b.Vehicles = a.Vehicles; b.Player = a.Player; b.Structures = a.Structures; b.Debris = a.Debris; b.Power = a.Power; b.Lightning = a.Lightning; b.Fire = a.Fire;
            b.Radar = a.Radar; b.Instruments = a.Instruments; b.Photos = a.Photos; b.Comms = a.Comms; b.Residents = a.Residents; b.Mission = a.Mission; b.Recorder = a.Recorder;
        }
    }
}
