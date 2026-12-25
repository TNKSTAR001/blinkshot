using System;
using PrairieStatic.Sim.Geography;

namespace PrairieStatic.Sim.Content
{
    /// <summary>
    /// The Bridge at Dusk: Calloway County where County Road 14 comes down to the Vesper River. Positions follow docs/design/DISTRICT.md;
    /// everything else is placed the way the place would have grown: elevator at the crossroads, houses up their lanes, trees where there
    /// is water or somebody planted them, fences on the section lines with a gate wherever a tractor has to get in.
    /// +X east, +Z north, metres from the crossroads of CR 14 and Section Road 31.
    /// </summary>
    static class CallowayCounty
    {
        const float Mile = 1609f, Quarter = 804.5f;
        // Right-of-way edge from the road centre: fences stand here and crops stop a step short of it.
        const float Row14 = 15.5f, RowGravel = 12.5f, RowLane = 7.5f, RowRiver = 13f;
        // Structure ids, in the order they are placed.
        const int Elevator = 1, DahlHouse = 2, DahlBarn = 3, ReyesHouse = 4, HollisShed = 5, Bridge14 = 6, Relay = 7, WaterTower = 8, Diner = 9, MotorShop = 10, FireHall = 11;

        public static DistrictDef Build(uint terrainSeed = 295)
        {
            var b = new DistrictBuilder("bridge_at_dusk", "Calloway County, Vesper River", terrainSeed, 1936);
            b.D.Bounds = new Rect2(-2600f, -1500f, 4200f, 3000f); b.D.GroundMap = new Rect2(-1536f, -1048f, 2560f, 3048f); b.D.Latitude = 37.9f; b.D.DayOfYear = 123; b.D.SolarNoon = 12.2f;
            River(b); float deck = Roads(b); Yards(b, deck); Fields(b); b.GradeLand();
            PowerLines(b); Crossroads(b); PastureAndHollis(b); DahlFarm(b); ReyesPlace(b); RiverCrossings(b); Tolliver(b); RoadSigns(b); FenceLines(b); Culverts(b); Woods(b); PeopleAndPlaces(b);
            return b.Finish();
        }

        // ---------------------------------------------------------------- land

        static void River(DistrictBuilder b)
        {
            b.D.River = new RiverDef
            {
                Name = "Vesper River", Width = 42f, BankHeight = 3.2f, NormalDepth = 1.1f,
                Centerline = new[]
                {
                    new Vec2(2300, 6200), new Vec2(2420, 5300), new Vec2(2345, 4500), new Vec2(2450, 3750), new Vec2(2352, 3050), new Vec2(2446, 2420), new Vec2(2374, 1960), new Vec2(2400, 1609), new Vec2(2452, 1230),
                    new Vec2(2388, 770), new Vec2(2346, 370), new Vec2(2400, 0), new Vec2(2456, -430), new Vec2(2380, -1000), new Vec2(2340, -1650), new Vec2(2440, -2500), new Vec2(2370, -3600), new Vec2(2420, -5000)
                }
            };
        }

        /// <summary>Lays out the road network and returns the elevation of the bridge deck.</summary>
        static float Roads(DistrictBuilder b)
        {
            int west = b.Node(-2400, 0, "CR 14 west closure"), cross = b.Node(0, 0, "Crossroads"), dahlS = b.Node(Mile, 0, "Dahl Lane south end"), bridgeW = b.Node(2355, 0, "Bridge west approach"), bridgeE = b.Node(2445, 0, "Bridge east approach"), riverRd = b.Node(3300, 0, "River Road"), mill = b.Node(3560, 0, "Mill Street"), depot = b.Node(3860, 0, "Depot Street"), east = b.Node(3900, 0, "Main Street rail crossing");
            int s31S = b.Node(0, -900, "Section 31 south end"), north = b.Node(0, Mile, "North crossroads"), s31N = b.Node(0, 2300, "Section 31 north end"), quarry = b.Node(-900, Mile, "Quarry gate"), dahlN = b.Node(Mile, Mile, "Dahl Lane north end"), fordW = b.Node(2330, Mile, "Low-water crossing west"), fordE = b.Node(2470, Mile, "Low-water crossing east"), rrQuarry = b.Node(3300, Mile, "River Road north"), rrN = b.Node(3300, 1700, "River Road turnaround"), rrS = b.Node(3300, -400, "River landing");
            int dahlGate = b.Node(800, Mile, "Dahl drive"), dahlYard = b.Node(794, 1446, "Dahl yard"), reyesGate = b.Node(1088, Mile, "Reyes drive"), reyesYard = b.Node(1092, 1232, "Reyes garage"), hollisGate = b.Node(0, 846, "Hollis lane"), hollis = b.Node(-134, 846, "Hollis shed"), subGate = b.Node(3480, 0, "Substation lane"), sub = b.Node(3480, -107, "Substation");
            int millS = b.Node(3560, -170, "Mill Street south end"), second = b.Node(3560, 170, "Mill and Second"), millN = b.Node(3560, 330, "Mill Street north end"), depotN = b.Node(3860, 170, "Depot and Second"), secondE = b.Node(3874, 170, "Second Street east end");

            const string cr14 = "County Road 14", s31 = "Section Road 31", quarryRd = "Quarry Road", river = "River Road"; SurfaceType asphalt = SurfaceType.Asphalt, gravel = SurfaceType.Gravel;
            b.Road(cr14, asphalt, 7.4f, 24.6f, 0.75f, west, cross); b.Road(cr14, asphalt, 7.4f, 24.6f, 0.75f, cross, dahlS); b.Road(cr14, asphalt, 7.4f, 24.6f, 0.75f, dahlS, bridgeW);
            var channel = new RiverChannel(b.D.River, b.D.TerrainSeed); channel.Project(2400f, 0f, 200f, out var at); float deck = channel.NormalWater(at.Station) + 5.4f;
            BridgeDef span = b.Bridge("CR 14 bridge", "bridge_pratt_1936", new Vec3(2355f, deck, 0f), new Vec3(2445f, deck, 0f), 6.7f, 0.42f, 13600f); span.StructureId = Bridge14;
            b.Road(cr14, SurfaceType.BridgeDeck, 6.7f, 15.6f, 0f, bridgeW, bridgeE).BridgeId = span.Id;
            b.Road(cr14, asphalt, 7.4f, 24.6f, 0.75f, bridgeE, riverRd); b.Road(cr14, asphalt, 7.4f, 13.4f, 0.35f, riverRd, mill); b.Road(cr14, asphalt, 7.4f, 13.4f, 0.2f, mill, depot); b.Road(cr14, asphalt, 7.4f, 13.4f, 0.2f, depot, east);
            b.Road(s31, gravel, 6.6f, 17.9f, 0.6f, s31S, cross); b.Road(s31, gravel, 6.6f, 17.9f, 0.6f, cross, hollisGate); b.Road(s31, gravel, 6.6f, 17.9f, 0.6f, hollisGate, north); b.Road(s31, gravel, 6.6f, 17.9f, 0.6f, north, s31N);
            b.Road(quarryRd, gravel, 6.4f, 17.9f, 0.6f, quarry, north); b.Road(quarryRd, gravel, 6.4f, 17.9f, 0.6f, north, dahlGate); b.Road(quarryRd, gravel, 6.4f, 17.9f, 0.6f, dahlGate, reyesGate); b.Road(quarryRd, gravel, 6.4f, 17.9f, 0.6f, reyesGate, dahlN); b.Road(quarryRd, gravel, 6.4f, 17.9f, 0.6f, dahlN, fordW);
            b.Road(quarryRd, gravel, 6.4f, 8.9f, 0f, fordW, fordE).LowWaterCrossing = true; b.Road(quarryRd, gravel, 6.4f, 15.6f, 0.6f, fordE, rrQuarry);
            b.Road("Dahl Lane", SurfaceType.Clay, 4.6f, 11.2f, 0.4f, dahlS, dahlN);
            b.Road(river, asphalt, 6.4f, 20.1f, 0.6f, rrS, riverRd); b.Road(river, asphalt, 6.4f, 20.1f, 0.6f, riverRd, rrQuarry); b.Road(river, asphalt, 6.4f, 11.2f, 0.4f, rrQuarry, rrN);
            b.Road("Dahl drive", gravel, 3.6f, 4.5f, 0f, dahlGate, dahlYard, new Vec2(800, 1540), new Vec2(799, 1500), new Vec2(796, 1470)); b.Road("Reyes drive", gravel, 3.6f, 4.5f, 0f, reyesGate, reyesYard, new Vec2(1088, 1300), new Vec2(1088.8f, 1264), new Vec2(1090, 1246)); b.Road("Hollis lane", SurfaceType.Dirt, 3.6f, 4.5f, 0f, hollisGate, hollis, new Vec2(-60, 846), new Vec2(-104, 845));
            b.Road("Substation lane", gravel, 3.6f, 4.5f, 0f, subGate, sub);
            b.Road("Mill Street", asphalt, 6f, 11.2f, 0.15f, millS, mill); b.Road("Mill Street", asphalt, 6f, 11.2f, 0.15f, mill, second); b.Road("Mill Street", asphalt, 6f, 11.2f, 0.15f, second, millN); b.Road("Second Street", asphalt, 6f, 11.2f, 0.15f, second, depotN); b.Road("Depot Street", asphalt, 6f, 11.2f, 0.15f, depotN, depot); b.Road("Second Street", asphalt, 6f, 11.2f, 0.15f, depotN, secondE);
            return deck;
        }

        /// <summary>Everything that needed a grader: lots, building pads and field entrances. Structures are placed here because each stands on its own pad.</summary>
        static void Yards(DistrictBuilder b, float deck)
        {
            SurfaceType gravel = SurfaceType.Gravel, dirt = SurfaceType.Dirt, grass = SurfaceType.Grass, concrete = SurfaceType.Concrete, asphalt = SurfaceType.Asphalt;
            // Co-op yard with the pull-off in front of it, the truck entrance to the east and the scale entrance off Section 31.
            b.Pad(124, 90, 98, 58, gravel, 13f); b.Pad(62, 17.5f, 26, 10.5f, gravel, 5f); b.Pad(192, 18, 9, 15, gravel, 5f); b.Pad(15, 100, 13, 7, gravel, 4f);
            b.Structure("grain_elevator_1955", "Vesper Valley Co-op elevator", 120, 92, 180f, 31, 20, 0.95f, 0.8f, "whitewash", concrete, 0.05f);
            // Dahl place: a gravel loop between the house and the barn.
            b.Pad(790, 1430, 30, 22, gravel, 9f); b.Pad(770, 1452, 16, 7, dirt, 5f);
            b.Structure("farmhouse_1948", "Dahl farmhouse", 835, 1392, 0f, 9, 9, 0.82f, 0.7f, "white", grass, 0.3f); b.Structure("postframe_barn_1978", "Dahl barn", 742, 1452, 90f, 8, 14, 0.9f, 0.72f, "red", dirt, 0.1f);
            // Reyes place: concrete in front of the garage, which stands at the south end of the west front.
            b.Structure("ranch_2012", "Reyes ranch house", 1120, 1238, 270f, 13, 9, 1.06f, 0.95f, "sand", grass, 0.2f); b.Pad(1103, 1232, 12f, 4.2f, concrete, 4f);
            b.Structure("postframe_shed_1969", "Hollis machine shed", -148, 872, 180f, 7, 11, 0.7f, 0.5f, "galvanized", dirt, 0.05f, "unoccupied"); b.Pad(-146, 851, 12, 10, dirt, 6f);
            var bridge = b.Structure("bridge_pratt_1936", "CR 14 bridge", 2400, 0, 90f, 0, 0, 0.95f, 0.7f, "aluminum"); bridge.SnapToGround = false; bridge.Position = new Vec3(2400f, deck, 0f);
            b.Structure("relay_station", "Vesper Valley relay", 3318, 70, 180f, 12, 12, 1.08f, 0.92f, "block", gravel, 0.1f); b.Pad(3309, 74, 6, 9, gravel, 4f);
            b.Structure("water_tower", "Tolliver water tower", 3720, 260, 180f, 10, 10, 1.05f, 0.9f, "pale_blue", gravel, 0.1f);
            b.Pad(3404, -22.5f, 38, 14, asphalt, 5f); b.Structure("diner", "Crossing Diner", 3412, -46, 0f, 12, 8, 0.98f, 0.85f, "cream", concrete, 0.1f);
            // Town edge. Older houses along Mill Street, newer ones on Second, two metal buildings on Main.
            b.Pad(3470, 20, 20, 9, gravel, 4f); b.Structure("postframe_shed_1969", "Tolliver Motor and Tow", 3470, 42, 180f, 7, 11, 0.9f, 0.8f, "grey", concrete, 0.1f, "occupied"); b.Pad(3522, 17, 16, 10, concrete, 4f); b.Structure("postframe_barn_1978", "Tolliver Volunteer Fire", 3522, 42, 180f, 8, 14, 1.05f, 0.9f, "brick_red", concrete, 0.1f, "occupied");
            b.Structure("small_house", "14 Mill Street", 3537, 96, 90f, 7, 7, 0.88f, 0.7f, "white"); b.Structure("farmhouse_1948", "18 Mill Street", 3534, 134, 90f, 9, 9, 0.85f, 0.7f, "yellow"); b.Structure("small_house", "26 Mill Street", 3537, 214, 90f, 7, 7, 0.9f, 0.8f, "pale_green"); b.Structure("small_house", "15 Mill Street", 3583, 74, 270f, 7, 7, 0.86f, 0.65f, "blue"); b.Structure("small_house", "19 Mill Street", 3583, 112, 270f, 7, 7, 0.92f, 0.8f, "white"); b.Structure("small_house", "29 Mill Street", 3583, 236, 270f, 7, 7, 0.84f, 0.6f, "tan");
            b.Structure("ranch_2012", "8 Second Street", 3640, 142, 0f, 13, 9, 1f, 0.9f, "clay"); b.Structure("small_house", "12 Second Street", 3694, 146, 0f, 7, 7, 0.92f, 0.8f, "white"); b.Structure("small_house", "20 Second Street", 3752, 146, 0f, 7, 7, 0.9f, 0.75f, "sage"); b.Structure("small_house", "11 Second Street", 3648, 195, 180f, 7, 7, 0.9f, 0.75f, "grey"); b.Structure("small_house", "23 Second Street", 3806, 195, 180f, 7, 7, 0.88f, 0.7f, "cream");
            b.Pad(3480, -122, 20, 17, gravel, 5f);
            b.Driveway(3556, 86.5f, 3540, 86.5f); b.Driveway(3556, 145.5f, 3536, 145.5f); b.Driveway(3556, 204.5f, 3540, 204.5f); b.Driveway(3564, 64.5f, 3580, 64.5f); b.Driveway(3564, 102.5f, 3580, 102.5f); b.Driveway(3564, 245.5f, 3580, 245.5f); b.Driveway(3634, 166, 3634, 149); b.Driveway(3684.5f, 166, 3684.5f, 149); b.Driveway(3742.5f, 166, 3742.5f, 149); b.Driveway(3658, 174, 3658, 192); b.Driveway(3796, 174, 3796, 192); b.Driveway(3728, 174, 3728, 252);
            // Places to turn a truck around where the maintained road stops, and a crew pull-out at the bridge.
            b.Pad(-900, Mile, 15, 12, gravel, 6f); b.Pad(0, 2300, 10, 11, gravel, 6f); b.Pad(0, -900, 10, 11, gravel, 6f); b.Pad(3300, 1702, 12, 10, asphalt, 6f); b.Pad(3300, -402, 13, 12, gravel, 6f); b.Pad(2309, 9.5f, 14, 4.5f, gravel, 3.5f); b.Pad(16, 1622, 8, 8, gravel, 4f);
            // Field entrances. Bearing points into the field.
            b.Approach(-600, 0, 0f, 4.9f, Row14, true); b.Approach(-260, 0, 0f, 4.9f, Row14, true); b.Approach(-1250, 0, 0f, 4.9f, Row14, true); b.Approach(-420, 0, 180f, 4.9f, Row14, false); b.Approach(-1500, 0, 180f, 4.9f, Row14, false); b.Approach(520, 0, 0f, 4.9f, Row14, false); b.Approach(610, 0, 180f, 4.9f, Row14, false); b.Approach(1230, 0, 180f, 4.9f, Row14, false); b.Approach(1190, 0, 0f, 4.9f, Row14, true); b.Approach(2010, 0, 0f, 4.9f, Row14, true); b.Approach(1900, 0, 180f, 4.9f, Row14, false); b.Approach(2890, 0, 0f, 4.9f, Row14, true); b.Approach(2700, 0, 180f, 4.9f, Row14, true);
            b.Approach(0, 420, 90f, 3.8f, RowGravel, false); b.Approach(0, 330, 270f, 3.8f, RowGravel, true); b.Approach(0, 1180, 90f, 3.8f, RowGravel, false); b.Approach(0, 1260, 270f, 3.8f, RowGravel, true); b.Approach(0, -380, 90f, 3.8f, RowGravel, false); b.Approach(0, -310, 270f, 3.8f, RowGravel, false); b.Approach(0, 1950, 90f, 3.8f, RowGravel, false); b.Approach(0, 2020, 270f, 3.8f, RowGravel, false);
            b.Approach(-520, Mile, 180f, 3.7f, RowGravel, true); b.Approach(-430, Mile, 0f, 3.7f, RowGravel, false); b.Approach(380, Mile, 180f, 3.7f, RowGravel, false); b.Approach(450, Mile, 0f, 3.7f, RowGravel, false); b.Approach(1290, Mile, 0f, 3.7f, RowGravel, true); b.Approach(1390, Mile, 180f, 3.7f, RowGravel, false); b.Approach(1980, Mile, 180f, 3.7f, RowGravel, true); b.Approach(2060, Mile, 0f, 3.7f, RowGravel, false); b.Approach(2860, Mile, 180f, 3.7f, RowGravel, true);
        }

        // ---------------------------------------------------------------- fields

        static void Fields(DistrictBuilder b)
        {
            const CropType wheat = CropType.WinterWheat, pasture = CropType.Pasture, stubble = CropType.Stubble, milo = CropType.Milo, fallow = CropType.Fallow, lawn = CropType.Lawn; const string ansley = "Ansley", dahl = "Dahl", hollis = "Hollis", reyes = "Reyes", county = "Calloway County", town = "Tolliver"; float s = 1.5f, r14 = Row14 + 1f, rg = RowGravel + 1f;
            // Section west of Section 31, north of CR 14: wheat against the road, pasture around the windmill, stubble in the far corner.
            b.Field(-402, r14, -rg, Quarter - s, wheat, ansley, 0f); b.Field(-Quarter + s, r14, -404, Quarter - s, pasture, hollis); b.Field(-Mile + s, r14, -Quarter - s, Quarter - s, wheat, ansley, 90f);
            b.Field(-Quarter + s, Quarter + s, -184, Mile - rg, wheat, hollis, 90f); b.Field(-184, Quarter + s, -rg, 834, wheat, hollis, 90f); b.Field(-184, 904, -rg, Mile - rg, wheat, hollis, 90f); b.Field(-184, 834, -rg, 904, pasture, hollis, 0f, 0.45f, 0.3f); b.Field(-Mile + s, Quarter + s, -Quarter - s, Mile - rg, stubble, ansley, 0f);
            // Section east of Section 31: the co-op in the corner, wheat, the Dahl yard and the Reyes acreage cut out of the north side.
            b.Field(-rg + 2f * rg, 160, 236, Quarter - s, wheat, dahl, 0f); b.Field(236, r14, Quarter - s, Quarter - s, wheat, dahl, 0f); b.Field(Quarter + s, r14, Mile - RowLane - 1f, Quarter - s, wheat, dahl, 90f);
            b.Field(rg, Quarter + s, 672, Mile - rg, wheat, dahl, 0f); b.Field(672, Quarter + s, 915, 1318, wheat, dahl, 0f); b.Field(788, 1350, 884, 1418, lawn, dahl); b.Field(672, 1318, 788, 1528, pasture, dahl, 0f, 0.26f); b.Field(788, 1318, 884, 1350, pasture, dahl, 0f, 0.26f); b.Field(788, 1418, 884, 1528, pasture, dahl, 0f, 0.2f); b.Field(884, 1318, 915, 1528, pasture, dahl, 0f, 0.3f); b.Field(672, 1528, 790, Mile - rg, pasture, dahl); b.Field(822, 1528, 915, Mile - rg, pasture, dahl);
            b.Field(915, Quarter + s, 1066, Mile - rg, wheat, dahl, 0f); b.Field(1066, Quarter + s, 1176, 1184, wheat, dahl, 0f); b.Field(1066, 1184, 1176, 1300, lawn, reyes); b.Field(1112, 1300, 1176, Mile - rg, pasture, reyes, 0f, 0.4f); b.Field(1176, Quarter + s, Mile - RowLane - 1f, Mile - rg, wheat, dahl, 0f);
            // River bottom and bluff side.
            b.Field(Mile + RowLane + 1f, r14, 2325, Quarter - s, wheat, ansley, 0f); b.Field(Mile + RowLane + 1f, Quarter + s, 2325, Mile - rg, pasture, ansley); b.Field(2325, r14, 2372, Mile - rg, pasture, county, 0f, 0.6f); b.Field(2428, r14, 2790, Mile - rg, pasture, county, 0f, 0.5f); b.Field(2790, r14, 3300 - RowRiver - 1f, Quarter - s, pasture, hollis); b.Field(2790, Quarter + s, 3300 - RowRiver - 1f, Mile - rg, wheat, hollis, 90f);
            // South of CR 14.
            b.Field(-Quarter + s, -Quarter + s, -rg, -r14, wheat, ansley, 90f); b.Field(-Mile + s, -Quarter + s, -Quarter - s, -r14, fallow, ansley, 0f); b.Field(rg, -Quarter + s, Quarter - s, -r14, wheat, dahl, 90f); b.Field(Quarter + s, -Quarter + s, Mile - s, -r14, milo, dahl, 90f); b.Field(Mile + s, -Quarter + s, 2325, -r14, milo, ansley, 0f); b.Field(2325, -Quarter + s, 2372, -r14, pasture, county, 0f, 0.6f); b.Field(2436, -Quarter + s, 2790, -r14, pasture, county, 0f, 0.5f); b.Field(2790, -Quarter + s, 3300 - RowRiver - 1f, -r14, wheat, hollis, 0f);
            // North of Quarry Road.
            b.Field(-Quarter + s, Mile + rg, -rg, 2 * Mile, wheat, hollis, 0f); b.Field(rg, Mile + rg, Quarter - s, 2 * Mile, wheat, dahl, 90f); b.Field(Quarter + s, Mile + rg, Mile - s, 2 * Mile, pasture, reyes); b.Field(Mile + s, Mile + rg, 2325, 2 * Mile, wheat, ansley, 0f); b.Field(2325, Mile + rg, 2372, 2 * Mile, pasture, county, 0f, 0.6f); b.Field(2428, Mile + rg, 2800, 2 * Mile, pasture, county, 0f, 0.5f); b.Field(2800, Mile + rg, 3300 - s, 2 * Mile, pasture, hollis);
            // Tolliver side.
            b.Field(3314, -140, 3930, 380, lawn, town); b.Field(3314, 380, 4540, Mile - rg, pasture, county); b.Field(3930, -140, 4540, 380, lawn, town); b.Field(3314, -Quarter + s, 4540, -140, pasture, county); b.Field(3300 + s, Mile + rg, 4540, 2 * Mile, pasture, county);
            // The ring of country around the edge, so the ground never turns to bare lawn before the horizon takes over.
            b.Field(-2940, r14, -Mile - s, Quarter - s, wheat, ansley, 0f); b.Field(-2940, Quarter + s, -Mile - s, Mile - s, wheat, ansley, 90f); b.Field(-2940, Mile + s, -Mile - s, 3340, fallow, ansley, 0f); b.Field(-Mile + s, Mile + s, -Quarter - s, 3340, pasture, ansley); b.Field(-2940, -Quarter + s, -Mile - s, -r14, wheat, ansley, 90f); b.Field(-2940, -1840, -Mile - s, -Quarter - s, stubble, ansley, 0f);
            b.Field(-Mile + s, -1840, -Quarter - s, -Quarter - s, wheat, ansley, 0f); b.Field(-Quarter + s, -1840, -s, -Quarter - s, pasture, ansley); b.Field(s, -1840, Quarter - s, -Quarter - s, wheat, dahl, 0f); b.Field(Quarter + s, -1840, Mile - s, -Quarter - s, wheat, dahl, 90f); b.Field(Mile + s, -1840, 2325, -Quarter - s, wheat, ansley, 0f); b.Field(2325, -1840, 2790, -Quarter - s, pasture, county, 0f, 0.5f); b.Field(2790, -1840, 4540, -Quarter - s, pasture, county);
        }

        // ---------------------------------------------------------------- power

        /// <summary>
        /// Feeder 14 leaves the substation, follows the south side of CR 14 to the crossroads, turns up the east side of Section 31 and
        /// out along Quarry Road. Tolliver's own houses hang on Feeder 12, so the town stays lit when the farm branch faults.
        /// </summary>
        static void PowerLines(DistrictBuilder b)
        {
            var source = b.PowerNode(PowerNodeKind.Source, 3490, -132, 0f, 14f, 0.45f, "Vesper 69 kV tie", 1); var station = b.PowerNode(PowerNodeKind.Substation, 3480, -122, 0f, 7f, 0.4f, "Tolliver substation", 1); int f14 = b.Feeder("Feeder 14", station.Id), f12 = b.Feeder("Feeder 12", station.Id); b.Span(source.Id, station.Id, f14, 3);
            var recloser = b.PowerNode(PowerNodeKind.Switch, 3471, -96, 0f, 10.4f, 0.33f, "Recloser R14", f14); b.Span(station.Id, recloser.Id, f14); var lane = b.PowerNode(PowerNodeKind.WoodPole, 3471, -52, 0f, 10.4f, 0.32f, null, f14); b.Span(recloser.Id, lane.Id, f14); var corner = b.PowerNode(PowerNodeKind.WoodPole, 3471, -8.6f, 315f, 10.4f, 0.34f, null, f14); b.Span(lane.Id, corner.Id, f14);
            // In front of the diner the poles stand on the curb line between the two lot entrances.
            var diner = b.PowerNode(PowerNodeKind.WoodPole, 3415, -8f, 270f, 10.4f, 0.32f, null, f14); diner.Transformer = true; b.Span(corner.Id, diner.Id, f14); var lotWest = b.PowerNode(PowerNodeKind.WoodPole, 3361, -8.4f, 270f, 10.4f, 0.32f, null, f14); b.Span(diner.Id, lotWest.Id, f14); var riverRoad = b.PowerNode(PowerNodeKind.WoodPole, 3311, -12.6f, 270f, 10.4f, 0.32f, null, f14); riverRoad.Transformer = true; b.Span(lotWest.Id, riverRoad.Id, f14);
            const float line = -12.6f; int p = b.PoleRun(riverRoad.Id, 3311, line, 2510, line, f14, 3, includeStart: false);
            var eastBank = b.PowerNode(PowerNodeKind.WoodPole, 2457, line, 270f, 14.6f, 0.42f, null, f14); b.Span(p, eastBank.Id, f14); var westBank = b.PowerNode(PowerNodeKind.WoodPole, 2343, line, 270f, 14.6f, 0.42f, null, f14); b.Span(eastBank.Id, westBank.Id, f14);
            p = b.PoleRun(westBank.Id, 2343, line, 1628, line, f14, 3, includeStart: false); p = b.PoleRun(p, 1628, line, 11, line, f14, 3, includeStart: false); b.PowerNodeById(p).Heading = 315f * MathX.Deg2Rad;
            // Across CR 14 and north up the east side of Section 31, just downwind of the Hollis shed.
            const float side = 10.6f; p = b.PoleRun(p, 11, 15.5f, side, 15.6f, f14, 3, includeStart: true); p = b.PoleRun(p, side, 15.6f, side, 1597.6f, f14, 3, includeStart: false); int northCorner = p; b.PowerNodeById(p).Heading = 45f * MathX.Deg2Rad;
            // A tap along the north edge of the co-op yard: transformer bank behind the elevator, siren mast by the road.
            int tap = NearestPole(b, side, 153f); var coopTap = b.PowerNode(PowerNodeKind.WoodPole, 62, 153, 90f, 10.4f, 0.31f, null, f14); b.Span(tap, coopTap.Id, f14); var coopPole = b.PowerNode(PowerNodeKind.WoodPole, 114, 153, 90f, 10.4f, 0.33f, "Co-op transformer bank", f14); coopPole.Transformer = true; b.Span(coopTap.Id, coopPole.Id, f14);
            var coopMeter = b.Consumer("Vesper Valley Co-op", b.At(118, 113, 6f), new EntityRef(EntityKind.Structure, Elevator), f14, coopPole.Id); b.Consumer("Co-op tower camera", b.At(120, 92, 39f), new EntityRef(EntityKind.TowerCamera, 1), f14, coopMeter.Id); b.SirenSupply("Crossroads siren", b.At(24, 146, 11f), f14, coopTap.Id);
            // East along the south side of Quarry Road to the Dahl and Reyes lanes.
            p = b.PoleRun(northCorner, side, 1597.6f, 811, 1597.6f, f14, 3, includeStart: false); int dahlTap = p; p = b.PoleRun(p, 811, 1597.6f, 1099, 1597.6f, f14, 2, includeStart: false); int reyesTap = p;
            p = b.PoleRun(dahlTap, 811, 1597.6f, 828, 1424, f14, 2, 9.4f, 0.28f, false); var dahlPole = b.PowerNodeById(p); dahlPole.Transformer = true; dahlPole.Name = "Dahl transformer"; b.Consumer("Dahl farmhouse", b.At(835, 1397, 4.6f), new EntityRef(EntityKind.Structure, DahlHouse), f14, p); b.Consumer("Dahl barn", b.At(755, 1450, 4.2f), new EntityRef(EntityKind.Structure, DahlBarn), f14, p);
            p = b.PoleRun(reyesTap, 1099, 1597.6f, 1100, 1262, f14, 2, 9.4f, 0.28f, false); var reyesPole = b.PowerNodeById(p); reyesPole.Transformer = true; reyesPole.Name = "Reyes transformer"; b.Consumer("Reyes house", b.At(1116, 1247, 3.2f), new EntityRef(EntityKind.Structure, ReyesHouse), f14, p);
            b.Consumer("Vesper Valley relay", b.At(3318, 66, 3f), new EntityRef(EntityKind.Structure, Relay), f14, riverRoad.Id, true, 48f); b.Consumer("Crossing Diner", b.At(3412, -39, 4f), new EntityRef(EntityKind.Structure, Diner), f14, diner.Id);
            // Town circuit up the back of Mill Street.
            var t0 = b.PowerNode(PowerNodeKind.Switch, 3492, -98, 90f, 10.4f, 0.32f, "Recloser R12", f12); b.Span(station.Id, t0.Id, f12); int q = t0.Id; float[] route = { 3512, -58, 3546, -18, 3547, 16, 3570.5f, 56, 3570.5f, 94, 3570.5f, 134, 3571, 186, 3571, 226, 3571, 270 }; var poles = new int[route.Length / 2];
            for (int i = 0; i < poles.Length; i++) { var n = b.PowerNode(PowerNodeKind.WoodPole, route[i * 2], route[i * 2 + 1], 0f, 9.8f, 0.29f, null, f12); n.Transformer = i % 2 == 1; b.Span(q, n.Id, f12, 2); q = poles[i] = n.Id; }
            int e = poles[6]; float[] second = { 3612, 180, 3666, 180, 3720, 180, 3776, 180, 3832, 180 }; var back = new int[second.Length / 2]; for (int i = 0; i < back.Length; i++) { var n = b.PowerNode(PowerNodeKind.WoodPole, second[i * 2], second[i * 2 + 1], 90f, 9.8f, 0.29f, null, f12); n.Transformer = i % 2 == 0; b.Span(e, n.Id, f12, 2); e = back[i] = n.Id; }
            b.SirenSupply("Tolliver siren", b.At(3548, 26, 12f), f12, poles[2], true, 24f); b.Consumer("Tolliver Motor and Tow", b.At(3474, 36, 4f), new EntityRef(EntityKind.Structure, MotorShop), f12, poles[2]); b.Consumer("Tolliver Volunteer Fire", b.At(3529, 34, 4.4f), new EntityRef(EntityKind.Structure, FireHall), f12, poles[2], true, 72f); b.Consumer("Tolliver water tower", b.At(3720, 254, 3f), new EntityRef(EntityKind.Structure, WaterTower), f12, back[2]);
            int first = FireHall + 1; int[] feed = { poles[4], poles[5], poles[7], poles[3], poles[4], poles[7], back[0], back[1], back[3], back[1], back[4] };
            for (int i = 0; i < feed.Length; i++) { Vec2 home = HousePosition(i); b.Consumer(null, b.At(home.X, home.Y, 3.4f), new EntityRef(EntityKind.Structure, first + i), f12, feed[i]); }
        }
        static Vec2 HousePosition(int i) { float[] h = { 3541, 96, 3539, 134, 3541, 214, 3579, 74, 3579, 112, 3579, 236, 3640, 148, 3694, 150, 3752, 150, 3648, 191, 3806, 191 }; return new Vec2(h[i * 2], h[i * 2 + 1]); }
        static int NearestPole(DistrictBuilder b, float x, float z) { int best = 0; float d = float.MaxValue; foreach (PowerNodeDef n in b.PowerNodes) { float q = Vec2.Distance(n.Position.XZ, new Vec2(x, z)); if (n.Kind == PowerNodeKind.WoodPole && q < d) { d = q; best = n.Id; } } return best; }

        // ---------------------------------------------------------------- places

        static void Crossroads(DistrictBuilder b)
        {
            b.Prop("sign_coop", 171, 28.5f, 180f); b.Prop("grain_bin", 192, 112); b.Prop("grain_bin", 192, 121.5f); b.Prop("grain_bin", 201.5f, 112); b.Prop("grain_bin", 201.5f, 121.5f); b.Prop("grain_auger", 180, 128, 60f);
            b.Prop("grain_truck_old", 86, 61, 88f); b.Prop("grain_truck_old", 170, 58, 268f); b.Prop("dumpster", 156, 118, 180f); b.Prop("propane_tank", 208, 74, 90f); b.Prop("fuel_tank_stand", 206, 60, 90f);
            b.Prop("yard_light_pole", 44, 46); b.Prop("yard_light_pole", 152, 44); b.Prop("yard_light_pole", 210, 96); b.Prop("yard_light_pole", 64, 136); b.Prop("picnic_table", 160, 112, 20f);
        }

        static void PastureAndHollis(DistrictBuilder b)
        {
            // Windmill with its tank and a hay ring, bales in loose rows where the baler dropped them.
            b.Prop("windmill_tower", -610, 480, 15f); b.Prop("stock_tank_round", -605.6f, 477.4f); b.Prop("hay_ring", -586, 498); b.Prop("hay_ring", -622, 446);
            float[] bales = { -742, 150, -690, 171, -636, 158, -571, 176, -512, 163, -455, 182, -728, 262, -668, 279, -601, 268, -540, 291, -478, 277, -752, 612, -694, 640, -629, 622, -566, 651, -505, 634, -447, 655, -700, 722, -611, 741, -530, 729 };
            for (int i = 0; i < bales.Length; i += 2) b.Prop("round_bale", bales[i], bales[i + 1], b.Rng.Range(0f, 180f)); for (int i = 0; i < 6; i++) b.Prop("round_bale", -575.5f + i * 1.7f, 24.6f, 90f); // stacked end to end inside the road gate
            b.Prop("disc_harrow", -171, 868, 190f); b.Prop("grain_truck_old", -129, 878, 172f); b.Prop("fuel_tank_stand", -133, 862, 90f);
        }

        static void DahlFarm(DistrictBuilder b)
        {
            b.Prop("mailbox_post", 796.4f, Mile - 4.6f, 0f); b.Prop("tractor_row_crop", 774, 1437, 125f); b.Prop("disc_harrow", 752, 1430, 20f); b.Prop("grain_truck_old", 727, 1437, 268f); b.Prop("fuel_tank_stand", 778, 1459, 180f); b.Prop("grain_bin", 712, 1487); b.Prop("grain_bin", 721, 1487); b.Prop("grain_auger", 731, 1492, 250f);
            b.Prop("propane_tank", 852, 1408, 0f); b.Prop("yard_light_pole", 812, 1408); b.Prop("ac_unit", 846.6f, 1391, 90f); b.Prop("garden_shed", 858, 1376, 270f); b.Prop("stock_tank_round", 716, 1463); b.Prop("hay_ring", 703, 1452); b.Prop("swing_set", 820, 1372, 40f);
            for (int i = 0; i < 9; i++) b.Prop("round_bale", 722f + (i % 5) * 1.75f, 1472.5f + (i / 5) * 1.75f, 90f);
        }

        static void ReyesPlace(DistrictBuilder b)
        {
            b.Prop("mailbox_post", 1084.4f, Mile - 4.6f, 0f); b.Prop("propane_tank", 1138, 1258, 90f); b.Prop("ac_unit", 1130.6f, 1231, 90f); b.Prop("trampoline", 1142, 1229); b.Prop("swing_set", 1141, 1216, 90f); b.Prop("garden_shed", 1139, 1203, 0f); b.Prop("picnic_table", 1134, 1243, 10f); b.Prop("yard_light_pole", 1096, 1252);
        }

        static void RiverCrossings(DistrictBuilder b)
        {
            // Rail on both sides of both bridge approaches, gates for the county crew, posted limits.
            for (int i = 0; i < 6; i++) foreach (float z in new[] { -5.15f, 5.15f }) { b.Prop("guardrail_section", 2352.6f - i * 3.8f, z, 90f); b.Prop("guardrail_section", 2447.4f + i * 3.8f, z, 90f); }
            b.Prop("bridge_gate", 2329.5f, -5.9f, 270f); b.Prop("bridge_gate", 2470.5f, 5.9f, 90f); b.Sign("sign_bridge_limits", 2298, -6.4f, 90f); b.Sign("sign_bridge_limits", 2503, 6.4f, 270f);
            // Pipes through the slab of the low-water crossing, showing on both faces.
            for (int i = -2; i <= 2; i++) foreach (float side in new[] { -4.6f, 4.6f }) b.Prop("culvert_pipe", 2400f + i * 3.4f, Mile + side, 0f);
            // The ford: depth gauges in the water's edge and a warning at the top of each ramp.
            b.Prop("flood_gauge_post", 2374, Mile - 4.3f); b.Prop("flood_gauge_post", 2427, Mile + 4.3f); b.Prop("flood_gauge_post", 2374, Mile + 4.3f); b.Prop("flood_gauge_post", 2427, Mile - 4.3f); b.Sign("sign_low_water", 2262, Mile - 5.2f, 90f); b.Sign("sign_low_water", 2540, Mile + 5.2f, 270f); b.Sign("sign_low_water", Mile + 26f, Mile - 5.2f, 90f); b.Sign("sign_low_water", 3272, Mile + 5.2f, 270f);
        }

        static void Tolliver(DistrictBuilder b)
        {
            b.Sign("sign_town_limit", 3246, -7.4f, 90f); b.Prop("dumpster", 3428, -49, 90f); b.Prop("picnic_table", 3397, -40.5f, 0f); b.Prop("picnic_table", 3391.5f, -41.5f, 12f); b.Prop("yard_light_pole", 3380, -37.4f); b.Prop("yard_light_pole", 3436, -37.4f); b.Prop("propane_tank", 3400, -52.5f, 90f);
            b.Prop("substation_transformer", 3474, -118); b.Prop("substation_transformer", 3486, -118); b.Prop("substation_bus_frame", 3480, -127); b.Prop("substation_bus_frame", 3480, -111); b.Prop("backup_generator", 3326, 64, 0f); b.Prop("propane_tank", 3327.5f, 74, 0f); b.Prop("fuel_tank_stand", 3459, 52, 90f); b.Prop("dumpster", 3482, 50, 270f); b.Prop("yard_light_pole", 3498, 12); b.Prop("backup_generator", 3534, 48, 0f);
            b.Prop("propane_tank", 3525, 88, 0f); b.Prop("trampoline", 3594, 100); b.Prop("garden_shed", 3522, 121, 90f); b.Prop("swing_set", 3598, 225); b.Prop("garden_shed", 3598, 62, 270f); b.Prop("ac_unit", 3632, 151.5f); b.Prop("picnic_table", 3700, 133); b.Prop("garden_shed", 3765, 131, 180f); b.Prop("trampoline", 3745, 128); b.Prop("ac_unit", 3657, 199); b.Prop("dumpster", 3535, 60, 0f);
            foreach (float z in new[] { -2.6f, 0f, 2.6f }) b.Prop("barricade_type3", 3897, z, 270f);
        }

        static void RoadSigns(DistrictBuilder b)
        {
            // Stop signs where gravel meets pavement and where Quarry Road gives way to Section 31.
            b.Sign("sign_stop", 5.6f, -10.5f, 0f); b.Sign("sign_stop", -5.6f, 10.5f, 180f); b.Sign("sign_stop", -10.5f, Mile - 5.6f, 90f); b.Sign("sign_stop", 10.5f, Mile + 5.6f, 270f); b.Sign("sign_stop", Mile - 4.4f, 10.5f, 180f); b.Sign("sign_stop", Mile + 4.4f, Mile - 9.5f, 0f); b.Sign("sign_stop", 3300 - 5.4f, 11f, 180f); b.Sign("sign_stop", 3300 + 5.4f, -11f, 0f); b.Sign("sign_stop", 3300 - 9f, Mile - 5.4f, 90f); b.Sign("sign_stop", 3560 - 4.6f, 10f, 180f); b.Sign("sign_stop", 3860 - 4.6f, 10f, 180f);
            b.Sign("sign_road_names", 9.4f, -9.4f, 0f); b.Sign("sign_road_names", -9.4f, Mile - 9.4f, 90f); b.Sign("sign_road_names", Mile + 7.6f, 9.4f, 90f); b.Sign("sign_road_names", Mile + 7.6f, Mile - 9f, 90f); b.Sign("sign_road_names", 3300 - 8.4f, 9.4f, 90f); b.Sign("sign_road_names", 3300 - 8.4f, Mile + 8.6f, 90f); b.Sign("sign_road_names", 3560 + 7.4f, 9f, 90f); b.Sign("sign_road_names", 3560 + 7.4f, 163.5f, 0f);
            b.Sign("sign_speed_limit", -190, 6.6f, 270f); b.Sign("sign_speed_limit", 240, -6.6f, 90f); b.Sign("sign_speed_limit", 1420, 6.6f, 270f); b.Sign("sign_speed_limit", 3216, 6.6f, 270f); b.Sign("sign_speed_limit", 3338, -6.6f, 90f); b.Sign("sign_speed_limit", 5.4f, 190, 0f); b.Sign("sign_speed_limit", -5.4f, 1420, 180f); b.Sign("sign_speed_limit", 190, Mile - 5.4f, 90f); b.Sign("sign_speed_limit", 3305.4f, 200, 0f);
            // Culvert washout: this is as far west as the county lets anyone go. Same for the quarry, which shut years ago.
            foreach (float z in new[] { -2.7f, 0f, 2.7f }) b.Prop("barricade_type3", -2388, z, 90f); foreach (float z in new[] { Mile - 2f, Mile + 1.2f }) b.Prop("barricade_type3", -911, z, 90f); b.Prop("gravel_pile", -927, 1622); b.Prop("gravel_pile", -935, 1604); b.Prop("gravel_pile", -929, 1590); foreach (float x in new[] { -2f, 1.2f }) { b.Prop("barricade_type3", x, 2309, 180f); b.Prop("barricade_type3", x, -909, 0f); }
        }

        /// <summary>Five-strand wire along the pasture and the section lines, pipe corral at the barn, chain link around the substation.</summary>
        static void FenceLines(DistrictBuilder b)
        {
            const float h = 1.22f, post = 4.6f; float w = -Quarter, e = -403f;
            b.Fence(true, h, post, new Vec2(e, Row14), new Vec2(e, Quarter), new Vec2(w, Quarter), new Vec2(w, Row14), new Vec2(e, Row14)); b.Fence(true, h, post, new Vec2(-RowGravel, 18), new Vec2(-RowGravel, 828)); b.Fence(true, h, post, new Vec2(-RowGravel, 910), new Vec2(-RowGravel, Mile - RowGravel), new Vec2(-Mile + 2f, Mile - RowGravel)); b.Fence(true, h, post, new Vec2(e + 3f, Row14), new Vec2(-RowGravel - 4f, Row14)); b.Fence(true, h, post, new Vec2(w - 3f, Row14), new Vec2(-Mile + 2f, Row14), new Vec2(-Mile + 2f, Mile - RowGravel - 4f));
            b.Fence(true, h, post, new Vec2(1176, 1190), new Vec2(1176, Mile - RowGravel), new Vec2(1112, Mile - RowGravel), new Vec2(1112, 1304), new Vec2(1172, 1304)); b.Fence(true, h, post, new Vec2(236, Row14), new Vec2(Mile - 8f, Row14)); b.Fence(true, h, post, new Vec2(RowGravel + 1.5f, 168), new Vec2(RowGravel + 1.5f, Mile - RowGravel - 1.5f)); b.Fence(true, h, post, new Vec2(24, -Row14 - 1.5f), new Vec2(2300, -Row14 - 1.5f));
            b.Fence(true, h, post, new Vec2(Mile + RowLane, Row14), new Vec2(2322, Row14), new Vec2(2322, Mile - RowGravel), new Vec2(Mile + RowLane, Mile - RowGravel), new Vec2(Mile + RowLane, Row14 + 4f)); b.Fence(true, h, post, new Vec2(Quarter, Mile + RowGravel), new Vec2(Mile, Mile + RowGravel), new Vec2(Mile, 2400), new Vec2(Quarter, 2400), new Vec2(Quarter, Mile + RowGravel + 4f)); b.Fence(true, h, post, new Vec2(2472, Row14), new Vec2(3300 - RowRiver, Row14), new Vec2(3300 - RowRiver, Mile - RowGravel), new Vec2(2500, Mile - RowGravel)); b.Fence(true, h, post, new Vec2(2480, -Row14 - 1.5f), new Vec2(3300 - RowRiver, -Row14 - 1.5f), new Vec2(3300 - RowRiver, -386));
            b.Fence(false, 1.5f, 2.6f, new Vec2(728, 1441), new Vec2(728, 1440), new Vec2(698, 1440), new Vec2(698, 1466), new Vec2(720, 1466)); b.Fence(false, 2.2f, 3f, new Vec2(3475, -104.6f), new Vec2(3461, -104.6f), new Vec2(3461, -138.6f), new Vec2(3499, -138.6f), new Vec2(3499, -104.6f), new Vec2(3485, -104.6f));
        }

        /// <summary>Pipe under every road where a draw goes through, one end showing on each side.</summary>
        static void Culverts(DistrictBuilder b)
        {
            foreach (DrawLine w in b.Land.Draws) foreach (RoadDef r in b.Roads)
            {
                if (r.BridgeId >= 0 || r.LowWaterCrossing || r.Width < 4.3f) continue;
                for (int i = 1; i < w.Line.Points.Length; i++) for (int k = 1; k < r.Points.Length; k++)
                {
                    Vec2 a = w.Line.Points[i - 1], c = w.Line.Points[i], p = r.Points[k - 1], q = r.Points[k], d = c - a, e = q - p; float den = Vec2.Cross(d, e); if (MathF.Abs(den) < 1e-3f) continue; float t = Vec2.Cross(p - a, e) / den, u = Vec2.Cross(p - a, d) / den; if (t < 0f || t >= 1f || u < 0f || u > 1f) continue;
                    Vec2 x = a + d * t, n = e.Normalized.Perp; float off = r.Width * 0.5f + 5.4f; for (int side = -1; side <= 1; side += 2) { Vec2 g = x + n * (off * side); b.Prop("culvert_pipe", g.X, g.Y, MathX.Bearing(n) * MathX.Rad2Deg); }
                }
            }
        }

        // ---------------------------------------------------------------- trees

        static void Woods(DistrictBuilder b)
        {
            const TreeSpecies cottonwood = TreeSpecies.Cottonwood, elm = TreeSpecies.Elm, cedar = TreeSpecies.RedCedar, oak = TreeSpecies.Oak, hackberry = TreeSpecies.Hackberry, shrub = TreeSpecies.Shrub, snag = TreeSpecies.DeadSnag; var rng = b.Rng;
            // Shelterbelt around the south and west of the Dahl yard: cedars to windward, elms behind them, a few gaps where trees died.
            for (int i = 0; i < 42; i++) if (rng.Next01() > 0.06f) b.TryTree(cedar, 688 + i * 5.1f + rng.Range(-0.5f, 0.5f), 1326 + rng.Range(-0.4f, 0.4f), 3f); for (int i = 0; i < 25; i++) if (rng.Next01() > 0.1f) b.TryTree(elm, 700 + i * 8.2f + rng.Range(-0.8f, 0.8f), 1334 + rng.Range(-0.7f, 0.7f), 4.5f);
            for (int i = 0; i < 34; i++) if (rng.Next01() > 0.06f) b.TryTree(cedar, 679 + rng.Range(-0.4f, 0.4f), 1332 + i * 5.1f + rng.Range(-0.5f, 0.5f), 3f); for (int i = 0; i < 20; i++) if (rng.Next01() > 0.1f) b.TryTree(elm, 687 + rng.Range(-0.7f, 0.7f), 1340 + i * 8.2f + rng.Range(-0.8f, 0.8f), 4.5f);
            // Yard trees somebody planted for shade.
            float[] yard = { 851, 1398, 862, 1391, 823, 1380, 846, 1374, 806, 1396, 868, 1412, 846, 1432, 1108, 1220, 1126, 1217, 1147, 1246, 1103, 1262, 1146, 1210 }; for (int i = 0; i < yard.Length; i += 2) b.TryTree(i < 6 ? elm : i < 14 ? hackberry : oak, yard[i], yard[i + 1], 5f, i < 14 ? rng.Range(0.5f, 1f) : rng.Range(0f, 0.25f)); b.TryTree(cottonwood, 800, 1374, 6f, 0.9f);
            // Cottonwoods where the draws cross grass, thicker toward the river; cedars creeping out into the pasture.
            foreach (DrawLine w in b.Land.Draws) for (float s = 60f; s < w.Line.Length; s += 9f)
            {
                Vec2 p = w.Line.PointAt(s, out Vec2 t); if (!b.D.Bounds.Contains(p.X, p.Y) || p.X < -1580f || p.X > 3280f || p.Y < -820f || p.Y > 2450f) continue; int k = Math.Min(w.Catchment.Length - 1, (int)(s / w.Line.Length * w.Catchment.Length)); float wet = MathX.Saturate(w.Catchment[k] / 2.2f), open = FieldCrop(b, p) == CropType.Pasture ? 1f : MathX.Lerp(0.06f, 0.42f, wet), clump = MathX.SmoothStep(-0.1f, 0.5f, SimNoise.Perlin2(p.X / 85f, p.Y / 85f, 71u));
                if (rng.Next01() > (0.1f + 0.36f * wet) * open * clump * 1.22f) continue; Vec2 q = p + t.Perp * rng.Range(-15f, 15f); float u = rng.Next01(); b.TryTree(u < 0.62f ? cottonwood : u < 0.76f ? hackberry : u < 0.9f ? shrub : snag, q.X, q.Y, 6.5f);
            }
            float[] windmill = { -628, 497, -596, 505, -645, 474, -583, 471 }; for (int i = 0; i < windmill.Length; i += 2) b.TryTree(cottonwood, windmill[i], windmill[i + 1], 8f, rng.Range(0.6f, 1f));
            for (int i = 0; i < 40; i++) b.TryTree(rng.Next01() < 0.86f ? cedar : shrub, rng.Range(-795f, -410f), rng.Range(40f, 795f), 16f);
            // River woods: cottonwood and hackberry on both banks, thinning where the banks are cut.
            var river = b.Land.River.Line; for (float s = 0f; s < river.Length; s += 6.5f)
            {
                Vec2 p = river.PointAt(s, out Vec2 t); if (p.Y > 2300f || p.Y < -760f) continue; bool left = rng.Next01() < 0.5f; float clump = MathX.SmoothStep(-0.35f, 0.35f, SimNoise.Perlin2(s / 70f, left ? 3f : 19f, 91u)); if (rng.Next01() > 0.5f * clump) continue; float off = 27f + 38f * rng.Next01() * rng.Next01(); Vec2 q = p + t.Perp * (left ? off : -off); if (MathF.Abs(q.Y) < 34f || MathF.Abs(q.Y - Mile) < 24f) continue;
                float u = rng.Next01(); b.TryTree(u < 0.55f ? cottonwood : u < 0.8f ? hackberry : u < 0.94f ? shrub : snag, q.X, q.Y, 7f);
            }
            // Bur oak and cedar on the bluff slopes.
            for (int i = 0; i < 120; i++)
            {
                float z = rng.Range(-700f, 2250f), x = 2470f + 260f * MathF.Sqrt(rng.Next01()); float gully = SimNoise.Perlin2(z / 120f, x / 160f, 57u); if (gully < 0.02f) continue; b.TryTree(rng.Next01() < 0.62f ? oak : cedar, x, z, 9f);
            }
            // Town: street trees and back yards.
            float[] town = { 3549, 112, 3549, 152, 3549, 232, 3524, 104, 3519, 140, 3522, 204, 3524, 226, 3600, 84, 3602, 118, 3573, 254, 3598, 244, 3625, 128, 3655, 126, 3682, 133, 3708, 160, 3738, 158, 3768, 146, 3634, 206, 3664, 208, 3690, 210, 3792, 208, 3822, 206, 3700, 246, 3744, 276, 3442, -58, 3386, -56, 3452, 66, 3600, 24, 3640, 32, 3690, -28, 3740, 30, 3790, -30, 3620, -36 };
            for (int i = 0; i < town.Length; i += 2) b.TryTree(i % 6 == 0 ? hackberry : i % 10 == 2 ? cedar : elm, town[i], town[i + 1], 7f, rng.Range(0.2f, 1f));
            // Volunteers along fence rows, where the mower cannot reach.
            for (int i = 0; i < 46; i++) { bool ns = rng.Next01() < 0.5f; float along = rng.Range(40f, 1560f); Vec2 q = ns ? new Vec2(RowGravel + 3.2f, along) : new Vec2(along - 1560f, Mile - RowGravel - 1.6f); if (SimNoise.Perlin2(along / 130f, ns ? 2f : 8f, 33u) > 0.05f) b.TryTree(rng.Next01() < 0.55f ? shrub : rng.Next01() < 0.5f ? hackberry : cedar, q.X, q.Y, 14f, rng.Range(0f, 0.5f)); }
        }
        static CropType FieldCrop(DistrictBuilder b, Vec2 p) { foreach (FieldDef f in b.D.Fields) if (f.Area.Contains(p.X, p.Y)) return f.Crop; return CropType.Pasture; }

        // ---------------------------------------------------------------- people

        static void PeopleAndPlaces(DistrictBuilder b)
        {
            b.Camera(new TowerCameraDef { Name = "Co-op tower camera", Position = b.At(120, 92, 39.4f), Heading = 315f * MathX.Deg2Rad, Pitch = 3f * MathX.Deg2Rad, FieldOfView = 46f, PowerNode = ConsumerFor(b, EntityKind.TowerCamera, 1), Structure = Elevator });
            b.Siren("Tolliver siren", 3548, 26, 12f, 2600f); b.Siren("Crossroads siren", 24, 146, 11f, 1900f);
            b.Resident("Ruth Dahl", DahlHouse, 833, 1390, 0.82f, 0.45f, true, "farmer"); b.Resident("Emmett Dahl", DahlHouse, 838, 1394, 0.5f, 0.6f, false, "farmer"); b.Resident("Marisol Reyes", ReyesHouse, 1121, 1234, 0.68f, 0.95f, false, "nurse"); b.Resident("Teo Reyes", ReyesHouse, 1122, 1242, 0.36f, 1f, false, "student"); b.Resident("Gil Ansley", Elevator, 98, 80, 0.6f, 0.8f, true, "scale_operator"); b.Resident("Dot Kessler", Diner, 3410, -47, 0.72f, 0.7f, true, "cook"); b.Resident("Wade Orlin", FireHall, 3523, 40, 0.9f, 0.9f, true, "firefighter");
            b.Place("tolliver", "Tolliver", PlaceKind.Town, 3620, 60, 270f, 330f); b.Place("diner_lot", "Crossing Diner lot", PlaceKind.ParkingSpot, 3392, -22, 270f, 24f); b.Place("coop_pulloff", "Co-op pull-off", PlaceKind.Overlook, 62, 24, 298f, 28f); b.Place("north_crossroads", "North crossroads", PlaceKind.ProbeSite, 15, 1621, 235f, 45f); b.Place("relay", "Vesper Valley relay", PlaceKind.RelayStation, 3318, 58, 0f, 15f);
            b.Place("shelter_tolliver", "Tolliver fire hall safe room", PlaceKind.Shelter, 3522, 26, 0f, 14f); b.Place("fire_hall", "Tolliver Volunteer Fire", PlaceKind.FireStation, 3522, 18, 180f, 16f); b.Place("motor_shop", "Tolliver Motor and Tow", PlaceKind.Workshop, 3470, 22, 0f, 16f); b.Place("dahl_farm", "Dahl farm", PlaceKind.Home, 796, 1440, 180f, 40f); b.Place("reyes_place", "Reyes place", PlaceKind.Home, 1096, 1240, 90f, 30f); b.Place("bridge_west", "CR 14 bridge, west end", PlaceKind.ParkingSpot, 2309, 9.5f, 90f, 14f); b.Place("bluff_overlook", "River Road bluff", PlaceKind.Overlook, 3294, 820, 275f, 24f); b.Place("ford", "Quarry Road crossing", PlaceKind.ParkingSpot, 2290, Mile, 90f, 24f);
            b.Vehicle("harrow_1500", 3392, -22, 270f, "faded_red", true, "probe", "probe", "camera", "anemometer", "weather_station", "radio"); b.Vehicle("calder_sedan", 3477, 21, 180f, "loaner_white", false); b.Vehicle("harrow_1500", 2309, 9.6f, 90f, "county_roads", false);
            b.D.PlayerSpawn = new Pose3(b.At(3391.4f, -24.6f), Quat.Yaw(292f * MathX.Deg2Rad));
            b.D.Radars = new[] { new RadarSiteDef { Id = 1, Code = "KVSP", Name = "Vesper Plains", Position = b.At(-14500, -9200), AntennaHeight = 24f, BeamWidth = 0.95f, GateSpacing = 250f, MaxRange = 150000f, Nyquist = 28f, SecondsPerTilt = 14f, Tilts = new[] { 0.5f, 1.3f, 2.4f, 4.0f }, RaysPerScan = 720 } };
        }
        static int ConsumerFor(DistrictBuilder b, EntityKind kind, int id) { foreach (PowerNodeDef n in b.PowerNodes) if (n.Serves.Kind == kind && n.Serves.Id == id) return n.Id; return 0; }
    }
}
