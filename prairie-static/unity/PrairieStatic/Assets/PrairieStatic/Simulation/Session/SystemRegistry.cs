using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Where a world gets its parts. SimWorld names no concrete system, so tests can put in stand-ins and a module can be exchanged without touching anything here.
    ///
    /// RegisterModules is the one method that knows every module. Its body belongs in a file outside this folder (Simulation/Wiring/SystemRegistry.Modules.cs), because this folder has to compile on
    /// its own. Until that file exists Standard() returns a registry with the four session systems only, and SimWorld says which factory is missing.
    /// </summary>
    public sealed partial class SystemRegistry
    {
        /// <summary>A fresh district definition for an id, or null when there is no such district.</summary>
        public Func<string, DistrictDef> District;
        public Func<DistrictDef, ITerrain> Terrain;
        /// <summary>Called when scenario, district, terrain and all systems are in the context but nothing has been initialised.</summary>
        public Func<SimContext, ICollisionWorld> Collision;
        public Func<IWeather> Weather; public Func<IVortices> Vortices; public Func<IGround> Ground; public Func<ICrops> Crops; public Func<IVehicles> Vehicles; public Func<IPlayer> Player; public Func<IStructures> Structures; public Func<IDebris> Debris;
        public Func<IPower> Power; public Func<ILightning> Lightning; public Func<IFire> Fire; public Func<IRadar> Radar; public Func<IInstruments> Instruments; public Func<IPhotos> Photos; public Func<IRoads> Roads;
        public Func<IComms> Comms = () => new CommsSystem(); public Func<IResidents> Residents = () => new ResidentSystem(); public Func<IMission> Mission = () => new MissionSystem(); public Func<IRecorder> Recorder = () => new RecorderSystem();

        /// <summary>The registry of the product.</summary>
        public static SystemRegistry Standard() { var r = new SystemRegistry(); RegisterModules(r); return r; }
        static partial void RegisterModules(SystemRegistry registry);

        /// <summary>Creates every part of a world and puts it into the context. Nothing is initialised yet.</summary>
        internal void Fill(SimContext c)
        {
            c.District = Need(District, nameof(District))(c.Scenario.DistrictId) ?? throw new ArgumentException("There is no district '" + c.Scenario.DistrictId + "'.");
            c.Terrain = Need(Terrain, nameof(Terrain))(c.District);
            c.Weather = Make(Weather, nameof(Weather)); c.Vortices = Make(Vortices, nameof(Vortices)); c.Ground = Make(Ground, nameof(Ground)); c.Crops = Make(Crops, nameof(Crops)); c.Vehicles = Make(Vehicles, nameof(Vehicles)); c.Player = Make(Player, nameof(Player)); c.Structures = Make(Structures, nameof(Structures));
            c.Debris = Make(Debris, nameof(Debris)); c.Power = Make(Power, nameof(Power)); c.Lightning = Make(Lightning, nameof(Lightning)); c.Fire = Make(Fire, nameof(Fire)); c.Radar = Make(Radar, nameof(Radar)); c.Instruments = Make(Instruments, nameof(Instruments)); c.Photos = Make(Photos, nameof(Photos));
            c.Comms = Make(Comms, nameof(Comms)); c.Residents = Make(Residents, nameof(Residents)); c.Roads = Make(Roads, nameof(Roads)); c.Mission = Make(Mission, nameof(Mission)); c.Recorder = Make(Recorder, nameof(Recorder));
            c.Collision = Need(Collision, nameof(Collision))(c);
        }
        static T Need<T>(T factory, string name) where T : class => factory ?? throw new InvalidOperationException("No factory for " + name + ". Add it in SystemRegistry.RegisterModules.");
        static T Make<T>(Func<T> factory, string name) where T : class => Need(factory, name)() ?? throw new InvalidOperationException("The factory for " + name + " returned nothing.");
    }
}
