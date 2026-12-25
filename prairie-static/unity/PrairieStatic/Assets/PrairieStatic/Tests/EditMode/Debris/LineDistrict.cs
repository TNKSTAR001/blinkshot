using System.Collections.Generic;

namespace PrairieStatic.Sim.Tests.Landscape
{
    /// <summary>
    /// A small stand-alone line in the manner of the county: tie, substation, recloser, poles running west to an elevator with a tower camera,
    /// a two-wire tap to a farm, a relay hut whose generator is started by hand, a clinic whose generator starts itself, and a second feeder.
    /// </summary>
    public sealed class LineDistrict
    {
        public const int Elevator = 11, Farm = 12, Relay = 13, Clinic = 14, Town = 15, Camera = 1, WestFeeder = 1, EastFeeder = 2;
        public readonly List<PowerNodeDef> Nodes = new List<PowerNodeDef>(); public readonly List<PowerSpanDef> Spans = new List<PowerSpanDef>();
        /// <summary>Ids of the poles of the west line in order from the recloser, and of the spans between them.</summary>
        public readonly List<int> Poles = new List<int>(), Line = new List<int>();
        public int Recloser, ElevatorNode, FarmNode, RelayNode, ClinicNode, TownNode, CameraNode, FarmService;

        public PowerNodeDef Node(PowerNodeKind kind, float x, float z, float heading, float height, float butt, int feeder, float condition = 0.86f)
        {
            var n = new PowerNodeDef { Id = Nodes.Count + 1, Kind = kind, Position = new Vec3(x, 0f, z), Heading = heading * MathX.Deg2Rad, Height = height, ButtDiameter = butt, Feeder = feeder, Condition = condition }; Nodes.Add(n); return n;
        }
        public int Span(int from, int to, int feeder, int wires = 3, bool service = false)
        {
            float l = Vec2.Distance(Nodes[from - 1].Position.XZ, Nodes[to - 1].Position.XZ); var s = new PowerSpanDef { Id = Spans.Count + 1, From = from, To = to, Feeder = feeder, Wires = wires, Service = service, Sag = l * (service ? 0.03f : 0.018f) + 0.1f, BreakTension = service ? 5500f : wires >= 3 ? 19000f : 14500f }; Spans.Add(s); return s.Id;
        }
        public int Consumer(float x, float y, float z, EntityRef serves, int feeder, int from, bool backup = false, float hours = 0f)
        {
            var n = Node(PowerNodeKind.Consumer, x, z, 0f, 0f, 0f, feeder, 1f); n.Position = new Vec3(x, y, z); n.Serves = serves; n.Backup = backup; n.BackupHours = hours; Span(from, n.Id, feeder, 1, true); return n.Id;
        }

        /// <summary>Fills the district of a context with the line. The west feeder runs along z = 0 toward -x.</summary>
        public static LineDistrict Build(SimContext ctx, int poles = 8, float spacing = 52f)
        {
            var b = new LineDistrict(); int tie = b.Node(PowerNodeKind.Source, 120f, 40f, 0f, 14f, 0.45f, WestFeeder).Id, station = b.Node(PowerNodeKind.Substation, 110f, 30f, 0f, 7f, 0.4f, WestFeeder).Id; b.Span(tie, station, WestFeeder);
            b.Recloser = b.Node(PowerNodeKind.Switch, 60f, 0f, 270f, 10.4f, 0.33f, WestFeeder).Id; b.Span(station, b.Recloser, WestFeeder); int previous = b.Recloser;
            for (int i = 0; i < poles; i++) { int p = b.Node(PowerNodeKind.WoodPole, 60f - (i + 1) * spacing, 0f, 270f, 10.4f, 0.32f, WestFeeder).Id; b.Line.Add(b.Span(previous, p, WestFeeder)); b.Poles.Add(p); previous = p; }
            float end = 60f - poles * spacing; b.Nodes[previous - 1].Transformer = true; b.ElevatorNode = b.Consumer(end - 12f, 6f, 14f, new EntityRef(EntityKind.Structure, Elevator), WestFeeder, previous); b.CameraNode = b.Consumer(end - 14f, 30f, 14f, new EntityRef(EntityKind.TowerCamera, Camera), WestFeeder, b.ElevatorNode);
            int tap = b.Node(PowerNodeKind.WoodPole, b.Nodes[b.Poles[1] - 1].Position.X, 48f, 0f, 9.4f, 0.28f, WestFeeder).Id; b.Span(b.Poles[1], tap, WestFeeder, 2); b.Nodes[tap - 1].Transformer = true; b.FarmNode = b.Consumer(b.Nodes[tap - 1].Position.X + 5f, 4f, 66f, new EntityRef(EntityKind.Structure, Farm), WestFeeder, tap); b.FarmService = b.Spans.Count;
            b.RelayNode = b.Consumer(b.Nodes[b.Poles[0] - 1].Position.X, 3f, 20f, new EntityRef(EntityKind.Structure, Relay), WestFeeder, b.Poles[0], true, 48f); b.ClinicNode = b.Consumer(b.Nodes[b.Poles[2] - 1].Position.X, 4f, 24f, new EntityRef(EntityKind.Structure, Clinic), WestFeeder, b.Poles[2], true, 0.1f);
            int town = b.Node(PowerNodeKind.WoodPole, 170f, 30f, 90f, 9.8f, 0.29f, EastFeeder).Id; b.Span(station, town, EastFeeder, 2); b.TownNode = b.Consumer(180f, 4f, 44f, new EntityRef(EntityKind.Structure, Town), EastFeeder, town);
            DistrictDef d = ctx.District; d.PowerNodes = b.Nodes.ToArray(); d.PowerSpans = b.Spans.ToArray(); d.Feeders = new[] { new FeederDef { Id = WestFeeder, Name = "West", SourceNode = station }, new FeederDef { Id = EastFeeder, Name = "East", SourceNode = station } };
            d.Cameras = new[] { new TowerCameraDef { Id = Camera, Name = "Elevator camera", Position = new Vec3(end - 14f, 38f, 14f), PowerNode = b.CameraNode, Structure = Elevator } };
            d.Places = new[] { new PlaceDef { Id = "relay", Name = "Relay", Kind = PlaceKind.RelayStation, Position = new Vec3(b.Nodes[b.Poles[0] - 1].Position.X, 0f, 24f), Radius = 12f } };
            return b;
        }
        /// <summary>Position of a pole or attachment by node id.</summary>
        public Vec3 At(int node) => Nodes[node - 1].Position;
    }
}
