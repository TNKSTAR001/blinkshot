using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// A scenario as it stands in a save. The whole description is stored, not only its id: the seed and options are the player's, and a later version of the game may ship different numbers
    /// under the same id without changing an evening that is half played.
    /// </summary>
    public static class ScenarioCodec
    {
        public static void Save(ScenarioDef d, SaveNode n)
        {
            n.Set("id", d.Id).Set("title", d.Title).Set("subtitle", d.Subtitle).Set("district", d.DistrictId).Set("mission", d.MissionId).Set("seed", d.Seed).Set("startClock", d.StartClock).Set("maxDuration", d.MaxDuration).Set("soilMoisture", d.SoilMoisture).Set("riverStage", d.RiverStage);
            EnvironmentDef e = d.Environment ?? new EnvironmentDef(); n.Object("environment").Set("temperature", e.SurfaceTemperature).Set("dewpoint", e.SurfaceDewpoint).Set("pressure", e.SurfacePressure).Set("capTemperature", e.CapTemperature).Set("capHeight", e.CapHeight).Set("lapseRate", e.LapseRate).Set("tropopause", e.TropopauseHeight).Set("gustiness", e.Gustiness);
            SaveNode h = n.Object("environment").Array_("hodograph"); if (e.Hodograph != null) for (int i = 0; i < e.Hodograph.Length; i++) h.Add(e.Hodograph[i]);
            SaveNode storms = n.Array_("storms");
            if (d.Storms != null) foreach (StormSeedDef s in d.Storms) if (s != null) storms.AddObject().Set("position", s.Position).Set("motion", s.Motion).Set("mode", (int)s.Mode).Set("age", s.Age).Set("intensity", s.Intensity).Set("lifetime", s.Lifetime).Set("radius", s.UpdraftRadius).Set("seed", (double)s.Seed).Set("cyclePeak", s.CyclePeak);
            ScenarioOptions o = d.Options ?? new ScenarioOptions(); n.Object("options").Set("vehicleDamage", o.VehicleDamage).Set("playerInjury", o.PlayerInjury).Set("infiniteFuel", o.InfiniteFuel).Set("traffic", o.Traffic).Set("assistedDriving", o.AssistedDriving).Set("earnings", o.EarningsMultiplier).Set("tornado", o.TornadoProfile);
        }

        public static ScenarioDef Load(SaveNode n)
        {
            if (n.Kind != SaveNodeKind.Object || n.GetString("id") == null) throw new FormatException("The save has no scenario");
            var d = new ScenarioDef { Id = n.GetString("id"), Title = n.GetString("title"), Subtitle = n.GetString("subtitle"), DistrictId = n.GetString("district"), MissionId = n.GetString("mission"), Seed = n.GetULong("seed"), StartClock = n.GetDouble("startClock"), MaxDuration = n.GetDouble("maxDuration"), SoilMoisture = n.GetFloat("soilMoisture"), RiverStage = n.GetFloat("riverStage") };
            SaveNode e = n["environment"]; var std = new EnvironmentDef();
            d.Environment = new EnvironmentDef { SurfaceTemperature = e.GetFloat("temperature", std.SurfaceTemperature), SurfaceDewpoint = e.GetFloat("dewpoint", std.SurfaceDewpoint), SurfacePressure = e.GetFloat("pressure", std.SurfacePressure), CapTemperature = e.GetFloat("capTemperature", std.CapTemperature), CapHeight = e.GetFloat("capHeight", std.CapHeight), LapseRate = e.GetFloat("lapseRate", std.LapseRate), TropopauseHeight = e.GetFloat("tropopause", std.TropopauseHeight), Gustiness = e.GetFloat("gustiness", std.Gustiness) };
            SaveNode h = e["hodograph"]; d.Environment.Hodograph = new float[h.Count]; for (int i = 0; i < h.Count; i++) d.Environment.Hodograph[i] = h[i].AsFloat;
            SaveNode storms = n["storms"]; d.Storms = new StormSeedDef[storms.Count]; var plain = new StormSeedDef();
            for (int i = 0; i < storms.Count; i++) { SaveNode s = storms[i]; d.Storms[i] = new StormSeedDef { Position = s.GetVec2("position"), Motion = s.GetVec2("motion"), Mode = (StormMode)s.GetInt("mode", (int)plain.Mode), Age = s.GetFloat("age"), Intensity = s.GetFloat("intensity", plain.Intensity), Lifetime = s.GetFloat("lifetime", plain.Lifetime), UpdraftRadius = s.GetFloat("radius", plain.UpdraftRadius), Seed = (uint)s.GetDouble("seed"), CyclePeak = s.GetFloat("cyclePeak", plain.CyclePeak) }; }
            SaveNode o = n["options"]; var p = new ScenarioOptions();
            d.Options = new ScenarioOptions { VehicleDamage = o.GetBool("vehicleDamage", p.VehicleDamage), PlayerInjury = o.GetBool("playerInjury", p.PlayerInjury), InfiniteFuel = o.GetBool("infiniteFuel", p.InfiniteFuel), Traffic = o.GetBool("traffic", p.Traffic), AssistedDriving = o.GetBool("assistedDriving", p.AssistedDriving), EarningsMultiplier = o.GetFloat("earnings", p.EarningsMultiplier), TornadoProfile = o.GetString("tornado", p.TornadoProfile) };
            return d;
        }

        /// <summary>A copy that shares nothing, so a world cannot be changed from outside through the definition it was made from.</summary>
        public static ScenarioDef Copy(ScenarioDef d) { SaveNode n = SaveNode.NewObject(); Save(d, n); return Load(n); }
    }
}
