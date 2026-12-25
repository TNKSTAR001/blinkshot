namespace PrairieStatic.Sim
{
    public static partial class VehicleDefs
    {
        static void SedanBody(VehicleDef d) => HarrowBody(d);
        static void BulwarkBody(VehicleDef d) => HarrowBody(d);
        static HingeDef[] SedanHinges(VehicleDef d) => new HingeDef[0];
        static HingeDef[] BulwarkHinges(VehicleDef d) => new HingeDef[0];
        static Stations SedanStations(VehicleDef d) => new Stations();
        static Stations BulwarkStations(VehicleDef d) => new Stations();
        static ShadeBox[] SedanShade(VehicleDef d) => new ShadeBox[0];
        static ShadeBox[] BulwarkShade(VehicleDef d) => new ShadeBox[0];
    }
}
