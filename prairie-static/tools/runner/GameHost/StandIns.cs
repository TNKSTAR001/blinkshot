using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using PrairieStatic.Sim.Tests;

namespace PrairieStatic.Runner.Host
{
    /// <summary>
    /// Fills the gaps in a registry while the simulation is being put together: a module without a factory is replaced by the simple stand-in its neighbours are tested with. The host says which ones,
    /// every time. A world with stand-ins shows how things look, not how they behave.
    /// </summary>
    public static class StandIns
    {
        public static SystemRegistry Fill(List<string> replaced)
        {
            SystemRegistry r = SystemRegistry.Standard(); replaced.Clear(); void Gap(bool missing, string name, Action fill) { if (!missing) return; replaced.Add(name); fill(); }
            Gap(r.District == null, "district", () => r.District = Flat); Gap(r.Terrain == null, "terrain", () => r.Terrain = d => new FlatTerrain()); Gap(r.Collision == null, "collision", () => r.Collision = c => new StubCollision { Terrain = c.Terrain, Ground = c.Ground });
            Gap(r.Weather == null, "weather", () => r.Weather = () => new StubWeather()); Gap(r.Vortices == null, "vortices", () => r.Vortices = () => new StubVortices()); Gap(r.Ground == null, "ground", () => r.Ground = () => new StubGround()); Gap(r.Crops == null, "crops", () => r.Crops = () => new StubCrops());
            Gap(r.Vehicles == null, "vehicles", () => r.Vehicles = () => new StubVehicles()); Gap(r.Player == null, "player", () => r.Player = () => new StubPlayer()); Gap(r.Structures == null, "structures", () => r.Structures = () => new StubStructures()); Gap(r.Debris == null, "debris", () => r.Debris = () => new StubDebris());
            Gap(r.Power == null, "power", () => r.Power = () => new StubPower()); Gap(r.Lightning == null, "lightning", () => r.Lightning = () => new StubLightning()); Gap(r.Fire == null, "fire", () => r.Fire = () => new StubFire()); Gap(r.Radar == null, "radar", () => r.Radar = () => new StubRadar());
            Gap(r.Instruments == null, "instruments", () => r.Instruments = () => new StubInstruments()); Gap(r.Photos == null, "photos", () => r.Photos = () => new StubPhotos()); Gap(r.Roads == null, "roads", () => r.Roads = () => new StubRoads()); Gap(r.Comms == null, "comms", () => r.Comms = () => new StubComms());
            Gap(r.Residents == null, "residents", () => r.Residents = () => new StubResidents()); Gap(r.Mission == null, "mission", () => r.Mission = () => new StubMission()); Gap(r.Recorder == null, "recorder", () => r.Recorder = () => new StubRecorder()); return r;
        }
        static DistrictDef Flat(string id) => new DistrictDef { Id = id, Name = "Flat ground", Bounds = new Rect2(-5000, -5000, 5000, 5000), GroundMap = new Rect2(-1024, -1024, 1024, 1024), Latitude = 37.9f, DayOfYear = 123, SolarNoon = 12.2f };
    }
}
