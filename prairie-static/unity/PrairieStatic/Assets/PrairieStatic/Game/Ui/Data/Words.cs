using PrairieStatic.Sim;

namespace PrairieStatic.Game.Ui
{
    /// <summary>Plain names for things the simulation keeps as numbers. Short, warm, dry; the technical word goes in brackets or one tap away.</summary>
    public static class Words
    {
        public static string Warning(WarningKind k)
        {
            switch (k) { case WarningKind.Watch: return "Storm watch"; case WarningKind.SevereStorm: return "Severe storm warning"; case WarningKind.Tornado: return "Tornado warning"; case WarningKind.TornadoConfirmed: return "Tornado on the ground"; default: return "Flash flood warning"; }
        }
        /// <summary>What to do about a warning that covers the place you are in.</summary>
        public static string WarningAdvice(WarningKind k, bool driving)
        {
            switch (k)
            {
                case WarningKind.Watch: return "Nothing yet. Keep the truck pointed at a way out.";
                case WarningKind.SevereStorm: return "Hail and hard wind are likely. Glass breaks first.";
                case WarningKind.Tornado: return driving ? "You are inside the box. Know your road south or east before you need it." : "You are inside the box. Stay close to the truck or a basement.";
                case WarningKind.TornadoConfirmed: return driving ? "It is down and you are in its path. Drive at right angles to it, or get to a basement." : "It is down and you are in its path. Basement, or the lowest inside room.";
                default: return "Turn around at water over the road. A foot of it will float the truck.";
            }
        }
        public static Glyph WarningGlyph(WarningKind k) => k == WarningKind.FlashFlood ? Glyph.Flood : k == WarningKind.SevereStorm ? Glyph.Hail : k == WarningKind.Watch ? Glyph.Eye : Glyph.Tornado;
        public static bool IsRed(WarningKind k) => k == WarningKind.Tornado || k == WarningKind.TornadoConfirmed;

        public static string Channel(RadioChannel c) { switch (c) { case RadioChannel.WeatherRadio: return "Weather desk"; case RadioChannel.CoOpNet: return "Spotter net"; case RadioChannel.CountyDispatch: return "Dispatch"; default: return "Chasers"; } }

        public static readonly ReportKind[] ReportKinds = { ReportKind.Tornado, ReportKind.Funnel, ReportKind.WallCloud, ReportKind.Hail, ReportKind.Wind, ReportKind.Damage, ReportKind.Flooding, ReportKind.PowerLine, ReportKind.Fire, ReportKind.BridgeStatus };
        public static string Report(ReportKind k)
        {
            switch (k)
            {
                case ReportKind.WallCloud: return "Wall cloud"; case ReportKind.Funnel: return "Funnel"; case ReportKind.Tornado: return "Tornado"; case ReportKind.Hail: return "Hail"; case ReportKind.Wind: return "Wind"; case ReportKind.Damage: return "Damage";
                case ReportKind.Flooding: return "Water over road"; case ReportKind.Fire: return "Fire"; case ReportKind.PowerLine: return "Wires down"; case ReportKind.BridgeStatus: return "Bridge out"; default: return "Report";
            }
        }
        public static Glyph ReportGlyph(ReportKind k)
        {
            switch (k)
            {
                case ReportKind.WallCloud: return Glyph.WallCloud; case ReportKind.Funnel: return Glyph.Funnel; case ReportKind.Tornado: return Glyph.Tornado; case ReportKind.Hail: return Glyph.Hail; case ReportKind.Wind: return Glyph.Wind; case ReportKind.Damage: return Glyph.Damage;
                case ReportKind.Flooding: return Glyph.Flood; case ReportKind.Fire: return Glyph.Fire; case ReportKind.PowerLine: return Glyph.PowerLine; case ReportKind.BridgeStatus: return Glyph.Bridge; default: return Glyph.Report;
            }
        }
        public static string Shape(FunnelShape s) { switch (s) { case FunnelShape.Cone: return "Cone"; case FunnelShape.Rope: return "Rope"; case FunnelShape.Stovepipe: return "Stovepipe"; case FunnelShape.Wedge: return "Wedge"; case FunnelShape.MultipleVortex: return "Several"; case FunnelShape.DustOnly: return "Dust only"; default: return "Can't tell"; } }

        public static string Probe(ProbeStatus s) { switch (s) { case ProbeStatus.InVehicle: return "In the truck"; case ProbeStatus.Carried: return "In your hands"; case ProbeStatus.Placing: return "Setting it down"; case ProbeStatus.Deployed: return "On the ground, recording"; case ProbeStatus.Displaced: return "Moved by the wind"; case ProbeStatus.Retrieved: return "Picked up"; default: return "Destroyed"; } }

        /// <summary>Survey word for a rating. The rating itself always comes from what was found broken.</summary>
        public static string Rating(EfRating r) { switch (r) { case EfRating.EF0: return "EF0, light"; case EfRating.EF1: return "EF1, moderate"; case EfRating.EF2: return "EF2, considerable"; case EfRating.EF3: return "EF3, severe"; case EfRating.EF4: return "EF4, devastating"; case EfRating.EF5: return "EF5, incredible"; default: return "EFU, nothing to rate"; } }

        public static string Part(VehiclePart p)
        {
            switch (p)
            {
                case VehiclePart.Frame: return "Frame"; case VehiclePart.Hood: return "Hood"; case VehiclePart.Roof: return "Roof"; case VehiclePart.Windshield: return "Windshield"; case VehiclePart.RearGlass: return "Rear glass"; case VehiclePart.DoorFL: return "Driver's door"; case VehiclePart.DoorFR: return "Passenger door";
                case VehiclePart.DoorRL: return "Left rear door"; case VehiclePart.DoorRR: return "Right rear door"; case VehiclePart.GlassFL: return "Driver's window"; case VehiclePart.GlassFR: return "Passenger window"; case VehiclePart.GlassRL: return "Left rear window"; case VehiclePart.GlassRR: return "Right rear window";
                case VehiclePart.FenderL: return "Left fender"; case VehiclePart.FenderR: return "Right fender"; case VehiclePart.Bed: return "Bed"; case VehiclePart.Tailgate: return "Tailgate"; case VehiclePart.BumperF: return "Front bumper"; case VehiclePart.BumperR: return "Rear bumper"; case VehiclePart.MirrorL: return "Left mirror";
                case VehiclePart.MirrorR: return "Right mirror"; case VehiclePart.HeadlampL: return "Left headlight"; case VehiclePart.HeadlampR: return "Right headlight"; case VehiclePart.TaillampL: return "Left taillight"; case VehiclePart.TaillampR: return "Right taillight"; case VehiclePart.Radiator: return "Radiator";
                case VehiclePart.Engine: return "Engine"; case VehiclePart.Transmission: return "Transmission"; case VehiclePart.Steering: return "Steering"; case VehiclePart.Electrics: return "Electrics"; case VehiclePart.FuelTank: return "Fuel tank"; case VehiclePart.WheelFL: return "Left front wheel"; case VehiclePart.WheelFR: return "Right front wheel";
                case VehiclePart.WheelRL: return "Left rear wheel"; case VehiclePart.WheelRR: return "Right rear wheel"; case VehiclePart.RoofStation: return "Roof weather station"; case VehiclePart.LightBar: return "Light bar"; case VehiclePart.Antenna: return "Antenna"; case VehiclePart.ProbeRack: return "Probe rack"; default: return "Truck";
            }
        }
        public static readonly string[] Corners = { "Left front", "Right front", "Left rear", "Right rear" };

        /// <summary>A few words for an event on the review timeline. Null: not worth a mark of its own.</summary>
        public static string Event(in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.WallCloudFormed: return "Wall cloud"; case SimEventType.RotationCollapsed: return "Rotation fell apart"; case SimEventType.TornadoTouchdown: return "Tornado down"; case SimEventType.TornadoLifted: return "Tornado lifted"; case SimEventType.RapidIntensification: return "Strengthened fast";
                case SimEventType.CondensationGapOpened: return "Funnel faded, wind still down"; case SimEventType.GustFrontArrived: return "Gust front"; case SimEventType.DownburstStarted: return "Downburst"; case SimEventType.EnvelopeBreached: return "Building opened up"; case SimEventType.SectionCollapsed: return "Building came down";
                case SimEventType.PoleFailed: return "Pole down"; case SimEventType.FeederDeenergized: return "Lights out"; case SimEventType.FeederRestored: return "Power back"; case SimEventType.CameraFeedLost: return "Camera feed lost"; case SimEventType.CameraFeedRestored: return "Camera feed back"; case SimEventType.FireIgnited: return "Fire started";
                case SimEventType.FireExtinguished: return "Fire out"; case SimEventType.VehicleCollision: return "Hit something"; case SimEventType.VehicleRollover: return "Truck rolled"; case SimEventType.VehicleGlassBroken: return "Glass broke"; case SimEventType.TireFailed: return "Flat tire"; case SimEventType.VehicleStuck: return "Stuck";
                case SimEventType.VehicleRecovered: return "Towed out"; case SimEventType.PlayerInjured: return "You were hurt"; case SimEventType.PlayerKnockedDown: return "Knocked down"; case SimEventType.ProbeDeployed: return "Probe set"; case SimEventType.ProbeRetrieved: return "Probe picked up"; case SimEventType.ProbePressureFall: return "Pressure fell at the probe";
                case SimEventType.ProbePeakGust: return "Peak gust at the probe"; case SimEventType.ProbeSignalLost: return "Probe went quiet"; case SimEventType.ProbeSignalRestored: return "Probe back"; case SimEventType.ProbeDisplaced: return "Probe moved"; case SimEventType.RotationMarker: return "Rotation on radar"; case SimEventType.DebrisSignature: return "Debris on radar";
                case SimEventType.PhotoTaken: return "Picture"; case SimEventType.ReportSubmitted: return "You reported"; case SimEventType.ReportVerified: return "Report confirmed"; case SimEventType.ReportRejected: return "Report not confirmed"; case SimEventType.WarningIssued: return "Warning"; case SimEventType.WarningUpdated: return "Warning updated"; case SimEventType.SirenStarted: return "Sirens";
                case SimEventType.ResidentSheltered: return "Someone reached shelter"; case SimEventType.ResidentInjured: return "Someone was hurt"; case SimEventType.ResidentRescued: return "Someone was brought out"; case SimEventType.RoadClosed: return "Road closed"; case SimEventType.BridgeClosed: return "Bridge closed"; case SimEventType.CrossingFlooded: return "Crossing flooded";
                case SimEventType.ObjectiveCompleted: return "Task done"; case SimEventType.ObjectiveFailed: return "Task missed"; case SimEventType.DecisionMade: return "You decided"; case SimEventType.ChaseCompleted: return "Chase over"; default: return null;
            }
        }
        /// <summary>Row of the review timeline an event belongs to; -1 leaves it out.</summary>
        public static int Lane(SimEventType t)
        {
            int n = (int)t; if (t == SimEventType.LightningFlash || t == SimEventType.IgnitionEvaluated || t == SimEventType.RadarScanCompleted || t == SimEventType.RadioBroadcast) return -1; if (n >= 100 && n < 300 || t == SimEventType.RotationMarker || t == SimEventType.DebrisSignature) return 0;
            if (n >= 300 && n < 700 || n >= 1200 && n < 1300) return 1; if (n >= 700 && n < 900 || n >= 900 && n < 1000 || n >= 1300) return 2; return 3;
        }
        public static Glyph EventGlyph(SimEventType t)
        {
            switch (t)
            {
                case SimEventType.TornadoTouchdown: case SimEventType.TornadoLifted: case SimEventType.RapidIntensification: return Glyph.Tornado; case SimEventType.WallCloudFormed: return Glyph.WallCloud; case SimEventType.GustFrontArrived: case SimEventType.DownburstStarted: return Glyph.Wind;
                case SimEventType.EnvelopeBreached: case SimEventType.SectionCollapsed: case SimEventType.ComponentDetached: case SimEventType.ConnectionFailed: case SimEventType.ComponentDamaged: return Glyph.Damage; case SimEventType.PoleFailed: case SimEventType.ConductorFailed: case SimEventType.FeederDeenergized: return Glyph.PowerLine;
                case SimEventType.FireIgnited: case SimEventType.FireSpread: return Glyph.Fire; case SimEventType.TireFailed: return Glyph.Tire; case SimEventType.VehicleCollision: case SimEventType.VehicleRollover: case SimEventType.VehicleStuck: return Glyph.Truck; case SimEventType.VehicleGlassBroken: return Glyph.Glass;
                case SimEventType.PlayerInjured: case SimEventType.PlayerKnockedDown: return Glyph.Person; case SimEventType.PhotoTaken: return Glyph.Photo; case SimEventType.ReportSubmitted: case SimEventType.ReportVerified: case SimEventType.ReportRejected: return Glyph.Report; case SimEventType.WarningIssued: case SimEventType.WarningUpdated: return Glyph.Warning;
                case SimEventType.SirenStarted: return Glyph.Siren; case SimEventType.ResidentSheltered: return Glyph.Shelter; case SimEventType.CrossingFlooded: return Glyph.Flood; case SimEventType.BridgeClosed: return Glyph.Bridge; case SimEventType.DecisionMade: return Glyph.Flag; case SimEventType.RotationMarker: return Glyph.Hook;
                default: int n = (int)t; return n >= 900 && n < 950 ? Glyph.Probe : Glyph.Mark;
            }
        }
        public static string Cause(CauseKind c)
        {
            switch (c)
            {
                case CauseKind.Wind: return "Wind"; case CauseKind.InternalPressure: return "Air pressure inside"; case CauseKind.DebrisImpact: return "Something hit it"; case CauseKind.Hail: return "Hail"; case CauseKind.LightningStrike: return "Lightning"; case CauseKind.Fire: return "Fire"; case CauseKind.Water: return "Water";
                case CauseKind.Collision: return "Collision"; case CauseKind.LoadRedistribution: return "Carrying a neighbour's load"; case CauseKind.LossOfSupport: return "Nothing left holding it up"; case CauseKind.ElectricalFault: return "Electrical fault"; case CauseKind.Human: return "Somebody did it"; case CauseKind.SensorLimit: return "Beyond what the sensor can read"; case CauseKind.Schedule: return "Its time was up"; default: return "Cause unknown";
            }
        }
        public static string Crop(CropType c) { switch (c) { case CropType.WinterWheat: return "Winter wheat"; case CropType.Stubble: return "Stubble"; case CropType.Milo: return "Milo"; case CropType.Fallow: return "Fallow ground"; case CropType.Lawn: return "Yard"; default: return "Pasture"; } }
        public static string Closure(ClosureReason r) { switch (r) { case ClosureReason.Debris: return "debris on the road"; case ClosureReason.Flooding: return "water over the road"; case ClosureReason.DownedLine: return "wires down"; case ClosureReason.Fire: return "fire"; case ClosureReason.StructuralDamage: return "bridge damage"; case ClosureReason.Mud: return "mud"; default: return "closed by the county"; } }
    }
}
