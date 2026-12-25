using System;

namespace PrairieStatic.Sim.Content
{
    /// <summary>
    /// Flat ground for controlled comparisons. Two ranch houses that differ in nothing but the ground they stand on share one row, so a
    /// scenario can weaken a single door or anchor in one of them and run the same wind over both. South of them lie a dry grass plot, a
    /// soaked grass plot and a shed whose roof keeps its contents dry.
    /// </summary>
    static class TestRangeSite
    {
        public static DistrictDef Build()
        {
            var b = new DistrictBuilder("test_range", "Calloway County test range", 0, 77); b.D.Bounds = new Rect2(-1600f, -1600f, 1600f, 1600f); b.D.GroundMap = new Rect2(-1024f, -1024f, 1024f, 1024f); b.D.Latitude = 37.9f; b.D.DayOfYear = 123; b.D.SolarNoon = 12.2f;
            int west = b.Node(-420, -90, "Range gate"), mid = b.Node(-60, -90, "Range lane"), yard = b.Node(-60, -14, "Range pad"); b.Road("Range Road", SurfaceType.Gravel, 6.4f, 13.4f, 0.4f, west, mid); b.Road("Range lane", SurfaceType.Gravel, 4.4f, 6.7f, 0f, mid, yard);
            // Same archetype, seed and workmanship: whatever happens differently has a cause someone chose.
            for (int i = 0; i < 2; i++) { var h = b.Structure("ranch_2012", i == 0 ? "House A" : "House B", 0f, i == 0 ? 45f : -45f, 270f, 13f, 9f, 1f, 1f, "sand", SurfaceType.Grass, 0f); h.Seed = 2012u; }
            b.Structure("postframe_shed_1969", "Storage shed", 150f, -180f, 180f, 7f, 11f, 0.95f, 0.9f, "galvanized", SurfaceType.Dirt, 0f, "unoccupied");
            b.Pad(-60, 0, 14, 12, SurfaceType.Gravel, 3f); b.Field(-60, -230, 0, -170, CropType.Pasture, "Range, dry plot", 0f, 0.35f, 0.05f); b.Field(40, -230, 100, -170, CropType.Pasture, "Range, soaked plot", 0f, 0.35f, 0.97f); b.Field(-1580, 220, 1580, 1580, CropType.WinterWheat, "Range"); b.Field(-1580, -1580, 1580, -320, CropType.WinterWheat, "Range", 90f);
            b.GradeLand();
            b.Prop("yard_light_pole", -44, 14); b.Prop("barricade_type3", -417, -90, 90f); b.Prop("propane_tank", 30, -20, 90f);
            b.Place("range_pad", "Range pad", PlaceKind.ParkingSpot, -60, 0, 90f, 16f); b.Place("range_overlook", "Range overlook", PlaceKind.Overlook, -200, -84, 60f, 20f); b.Place("range_shelter", "Range shelter", PlaceKind.Shelter, 150, -166, 180f, 8f);
            b.Vehicle("harrow_1500", -60, 2, 90f, "faded_red", true, "probe", "probe", "camera", "anemometer", "weather_station", "radio"); b.D.PlayerSpawn = new Pose3(b.At(-58.5f, 5.2f), Quat.Yaw(90f * MathX.Deg2Rad)); return b.Finish();
        }
    }
}
