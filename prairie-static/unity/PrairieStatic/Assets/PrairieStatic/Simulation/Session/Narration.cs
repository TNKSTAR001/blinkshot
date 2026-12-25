using System;
using System.Collections.Generic;
using System.Globalization;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Turns the event log into sentences. A sentence only says what the event carries; the reason is the sentence before it, because the log links every event to the one that led to it.
    /// Used when somebody asks, never during a tick.
    /// </summary>
    public static class Narration
    {
        const float PsfPerPa = 0.0208854f, SqFtPerM2 = 10.7639f, LbPerKg = 2.20462f, AcresPerM2 = 1f / 4046.86f;

        /// <summary>The chain that ends at an event, root cause first, one sentence a step. Repeated steps on the same building are told once with a count.</summary>
        public static void Explain(SimContext ctx, int eventId, List<string> lines)
        {
            lines.Clear(); var chain = new List<SimEvent>(16); ctx.Events.GetChain(eventId, chain);
            for (int i = 0; i < chain.Count; i++)
            {
                SimEvent e = chain[i]; int more = 0; while (i + 1 < chain.Count && Alike(e, chain[i + 1])) { more++; i++; } string s = Sentence(ctx, e); if (s == null) continue; if (more > 0) s = s.Substring(0, s.Length - 1) + (more == 1 ? ", then one more." : ", then " + Number(more) + " more, one after the other."); if (lines.Count == 0 || lines[lines.Count - 1] != s) lines.Add(s);
            }
        }
        static bool Alike(in SimEvent a, in SimEvent b) => a.Type == b.Type && a.Subject.Kind == b.Subject.Kind && a.Subject.Id == b.Subject.Id && a.Subject.Sub >= 0 && a.Cause == b.Cause;
        static readonly string[] Words = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
        public static string Number(int n) => n >= 0 && n < Words.Length ? Words[n] : n.ToString(CultureInfo.InvariantCulture);
        static string Count(float n, string one, string many) { int k = (int)MathF.Round(n); return Number(k) + " " + (k == 1 ? one : many); }

        /// <summary>What to call something. Always fits after a verb: "the Dahl barn", "a power pole near the co-op pull-off", "you".</summary>
        public static string Name(SimContext ctx, EntityRef e, Vec3 at = default)
        {
            switch (e.Kind)
            {
                case EntityKind.Player: return "you"; case EntityKind.Vehicle: return Vehicle(ctx, e.Id); case EntityKind.Structure: return Wording.Structure(ctx, e.Id); case EntityKind.StructureComponent: return "the " + Wording.Component(ctx, e.Id, e.Sub) + " of " + Wording.Structure(ctx, e.Id);
                case EntityKind.StructureConnection: return "a joint in " + Wording.Structure(ctx, e.Id); case EntityKind.Debris: return Debris(ctx, e.Id); case EntityKind.GroundCell: return "the field"; case EntityKind.Tree: return Tree(ctx, e.Id); case EntityKind.Pole: return "a power pole"; case EntityKind.PowerSpan: return "a power line";
                case EntityKind.PowerNode: return Wording.PowerNode(ctx, e.Id); case EntityKind.Feeder: return Wording.Feeder(ctx, e.Id); case EntityKind.Fire: return "the fire"; case EntityKind.Lightning: return "a lightning strike"; case EntityKind.StormCell: return "the storm"; case EntityKind.Vortex: return Vortex(ctx, e.Id); case EntityKind.RadarSite: return "the radar";
                case EntityKind.Probe: return Wording.Probe(ctx, e.Id); case EntityKind.WeatherStation: return "your roof station"; case EntityKind.TowerCamera: return Wording.Camera(ctx, e.Id); case EntityKind.Resident: return Wording.Resident(ctx, e.Id); case EntityKind.Road: return Wording.Road(ctx, e.Id); case EntityKind.Bridge: return Wording.Bridge(ctx, e.Id); case EntityKind.River: return "the river";
                case EntityKind.Warning: return "the warning"; case EntityKind.Photo: return "a photograph"; case EntityKind.Report: return "your report"; case EntityKind.Objective: return "the task"; case EntityKind.Fence: return "a fence"; case EntityKind.Prop: return Prop(ctx, e.Id); case EntityKind.Crew: return "the crew"; case EntityKind.World: return "the ground"; default: return "something";
            }
        }
        static string Vehicle(SimContext ctx, int id)
        {
            VehicleSpawnDef[] all = ctx.District?.Vehicles; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id) return all[i].PlayerOwned ? "your truck" : all[i].Livery != null && all[i].Livery.IndexOf("loaner", StringComparison.Ordinal) >= 0 ? "the loaner" : all[i].Livery != null && all[i].Livery.IndexOf("county", StringComparison.Ordinal) >= 0 ? "the county truck" : "a parked car"; return "a vehicle";
        }
        static string Vortex(SimContext ctx, int id)
        {
            var tracks = ctx.Vortices?.Tracks; VortexKind k = VortexKind.Tornado; if (tracks != null) for (int i = 0; i < tracks.Count; i++) if (tracks[i].VortexId == id) k = tracks[i].Kind; var live = ctx.Vortices?.Live; if (live != null) for (int i = 0; i < live.Count; i++) if (live[i].Id == id) k = live[i].Kind;
            switch (k) { case VortexKind.Subvortex: return "a smaller vortex inside the tornado"; case VortexKind.Satellite: return "a second tornado"; case VortexKind.Gustnado: return "a dust whirl"; case VortexKind.ElevatedFunnel: return "a funnel"; case VortexKind.HorizontalTube: return "a horizontal vortex"; default: return "the tornado"; }
        }
        static string Debris(SimContext ctx, int id)
        {
            if (ctx.Debris != null && ctx.Debris.TryGet(id, out DebrisBody b)) return Piece(ctx, b.Origin); IEventLog log = ctx.Events; for (int i = 0; i < log.Count; i++) { SimEvent e = log[i]; if (e.Type == SimEventType.DebrisLofted && e.Subject.Id == id) return Piece(ctx, e.Source); } return "flying debris";
        }
        static string Piece(SimContext ctx, EntityRef from)
        {
            switch (from.Kind) { case EntityKind.StructureComponent: return "the " + Wording.Component(ctx, from.Id, from.Sub) + " from " + Wording.Structure(ctx, from.Id); case EntityKind.Structure: return "a piece of " + Wording.Structure(ctx, from.Id); case EntityKind.Tree: return "part of " + Tree(ctx, from.Id); case EntityKind.Fence: return "a piece of fence"; case EntityKind.Prop: return Prop(ctx, from.Id); case EntityKind.Vehicle: return "a part of " + Vehicle(ctx, from.Id); default: return "flying debris"; }
        }
        static string Tree(SimContext ctx, int id)
        {
            TreeDef[] all = ctx.District?.Trees; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id) switch (all[i].Species) { case TreeSpecies.Cottonwood: return "a cottonwood"; case TreeSpecies.Elm: return "an elm"; case TreeSpecies.RedCedar: return "a cedar"; case TreeSpecies.Oak: return "an oak"; case TreeSpecies.Hackberry: return "a hackberry"; case TreeSpecies.Shrub: return "a shrub"; case TreeSpecies.DeadSnag: return "a dead tree"; } return "a tree";
        }
        static string Prop(SimContext ctx, int id) { PropDef[] all = ctx.District?.Props; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Model)) { string m = all[i].Model.Replace('_', ' '); return ("aeiou".IndexOf(m[0]) >= 0 ? "an " : "a ") + m; } return "something left outside"; }
        static string Cap(string s) => Wording.Upper(s);
        static string At(SimContext ctx, in SimEvent e) => " " + Wording.Near(ctx, e.Position.XZ);

        /// <summary>One event as a sentence with a full stop, or null when it is bookkeeping nobody needs to read.</summary>
        public static string Sentence(SimContext ctx, in SimEvent e)
        {
            switch (e.Type)
            {
                // ---- the storm
                case SimEventType.StormPhaseChanged:
                    switch ((StormPhase)(int)e.Value0) { case StormPhase.Organizing: return "The storm pulled itself together."; case StormPhase.Mesocyclone: return "The storm began to rotate."; case StormPhase.WallCloud: return "The rotation worked its way down to the cloud base."; case StormPhase.Tornadic: return "The rotation reached the ground."; case StormPhase.Occluding: return "Cold air wrapped around the rotation and began to choke it."; case StormPhase.Weakening: return "The storm lost its supply of warm air."; case StormPhase.Dissipated: return "The storm fell apart."; default: return "A storm tower went up."; }
                case SimEventType.MesocycloneTightened: return "The rotation under the storm tightened.";
                case SimEventType.WallCloudFormed: return "A wall cloud came down under the base.";
                case SimEventType.RotationCollapsed: return "The rotation fell apart before anything reached the ground.";
                case SimEventType.TornadoTouchdown: return "The tornado's wind reached the ground" + At(ctx, e) + ", at about " + Wording.Mph(e.Value0) + ".";
                case SimEventType.TornadoLifted: return "It let go of the ground after " + Wording.Distance(e.Value0) + ".";
                case SimEventType.VortexFormed:
                    switch ((VortexKind)(int)e.Value0) { case VortexKind.Tornado: return "A tornado began to form under the storm."; case VortexKind.Subvortex: return "A smaller vortex spun up inside the tornado."; case VortexKind.Satellite: return "A second tornado formed beside the first."; case VortexKind.HorizontalTube: return "A horizontal vortex rolled out beside it."; case VortexKind.ElevatedFunnel: return "A funnel formed that did not reach the ground."; default: return "Dust spun up along the edge of the cold air."; }
                case SimEventType.VortexDissipated: return Cap(Name(ctx, e.Subject)) + " died out.";
                case SimEventType.CondensationGapOpened: return "The funnel came apart in the middle. The wind at the ground did not.";
                case SimEventType.CondensationGapClosed: return "Cloud filled the gap in the funnel.";
                case SimEventType.RapidIntensification: return "It strengthened by " + Wording.Mph(e.Value0) + " in half a minute.";
                case SimEventType.GustFrontArrived: return "Cold air rushed out of the storm" + At(ctx, e) + ", with gusts to " + Wording.Mph(e.Value0) + ".";
                case SimEventType.DownburstStarted: return "A column of rain-cooled air came down and spread out along the ground.";
                // ---- lightning and fire
                case SimEventType.LightningFlash: return (FlashKind)(int)e.Value1 == FlashKind.CloudToGround ? "Lightning struck" + At(ctx, e) + "." : "Lightning ran through the cloud.";
                case SimEventType.IgnitionEvaluated:
                    {
                        string what = Cap(Name(ctx, e.Subject)), wet = ((int)MathF.Round(e.Value1 * 100f)).ToString(CultureInfo.InvariantCulture) + " percent moisture"; var o = (IgnitionOutcome)(int)e.Value2;
                        return o == IgnitionOutcome.Flame ? what + " was dry enough to burn, at " + wet + "." : o == IgnitionOutcome.Smolder ? what + " caught without a flame, at " + wet + "." : what + " did not catch, at " + wet + ".";
                    }
                case SimEventType.FireIgnited: return Cap(Name(ctx, e.Subject)) + " caught fire" + (e.Subject.Kind == EntityKind.StructureComponent ? "." : At(ctx, e) + ".");
                case SimEventType.FireSmoldering: return Cap(Name(ctx, e.Subject)) + " began to smolder.";
                case SimEventType.FireSpread: return "The fire spread to " + Name(ctx, e.Subject) + ".";
                case SimEventType.FireExtinguished: return "Water put the fire out.";
                case SimEventType.FireBurnedOut: return "The fire burned itself out.";
                case SimEventType.FireRekindled: return "It flared up again from embers.";
                case SimEventType.MemberWeakened: return "The fire weakened " + Name(ctx, e.Subject) + ".";
                // ---- buildings
                case SimEventType.ConnectionFailed: return Connection(ctx, e);
                case SimEventType.ComponentDetached:
                    { string part = Cap(Name(ctx, e.Subject)); return e.Cause == CauseKind.LossOfSupport || e.Cause == CauseKind.LoadRedistribution ? part + " had nothing left to hold it and went." : e.Cause == CauseKind.InternalPressure ? part + " was pushed off from inside, in wind of " + Wording.Mph(e.Value0) + "." : e.Cause == CauseKind.DebrisImpact ? part + " was knocked loose." : e.Cause == CauseKind.Fire ? part + " burned through." : part + " tore off in wind of " + Wording.Mph(e.Value0) + "."; }
                case SimEventType.ComponentDamaged: { string part = Name(ctx, e.Subject); return e.Cause == CauseKind.Hail ? "Hail broke " + part + "." : e.Cause == CauseKind.DebrisImpact ? Cap(e.Source.IsNone ? "flying debris" : Name(ctx, e.Source)) + " hit " + part + "." : Cap(part) + " was damaged."; }
                case SimEventType.EnvelopeBreached: return "That left a hole of " + Count(MathF.Max(1f, e.Value0 * SqFtPerM2), "square foot", "square feet") + " in " + Wording.Structure(ctx, e.Subject.Id) + ", and the wind went in.";
                case SimEventType.InternalPressureJump: return e.Value0 >= 0f ? "The pressure inside jumped by " + Count(MathF.Max(1f, e.Value0 * PsfPerPa), "pound", "pounds") + " on every square foot of roof and wall." : "The pressure inside dropped by " + Count(MathF.Max(1f, -e.Value0 * PsfPerPa), "pound", "pounds") + " per square foot.";
                case SimEventType.SectionCollapsed: return Cap(Count(MathF.Max(1f, e.Value0), "part", "parts")) + " of " + Wording.Structure(ctx, e.Subject.Id) + " came down together, because what held them was gone.";
                // ---- things in the air and on the land
                case SimEventType.DebrisLofted: return "The wind carried " + Piece(ctx, e.Source) + " away" + (e.Value0 >= 1f ? ", " + Count(e.Value0 * LbPerKg, "pound", "pounds") + " of it." : ".");
                case SimEventType.DebrisImpact: return Cap(Name(ctx, e.Subject)) + " hit " + Name(ctx, e.Source) + " at " + Wording.Mph(e.Value1) + ".";
                case SimEventType.DebrisSettled: return "It came down" + At(ctx, e) + ".";
                case SimEventType.CropDamaged: return e.Cause == CauseKind.Hail ? "Hail cut down a field" + At(ctx, e) + "." : e.Value1 > 200f ? "The wind stripped the ground bare" + At(ctx, e) + "." : "The wind laid down " + (e.Value0 * AcresPerM2 >= 1.5f ? Count(e.Value0 * AcresPerM2, "acre", "acres") + " of crop" : "a strip of crop") + At(ctx, e) + ".";
                case SimEventType.TreeDamaged: { var d = (TreeDamage)(int)e.Value0; string t = Cap(Name(ctx, e.Subject)); return d == TreeDamage.Uprooted ? t + " went over, roots and all." : d == TreeDamage.TrunkSnapped ? t + " snapped." : d == TreeDamage.Burned ? t + " burned." : d == TreeDamage.LimbsBroken ? t + " lost its limbs." : t + " lost its leaves."; }
                case SimEventType.PoleFailed: return e.Cause == CauseKind.Collision ? "A power pole was hit and broke" + At(ctx, e) + "." : e.Cause == CauseKind.LoadRedistribution ? "The next pole could not hold the pull of the wires and broke." : "A power pole broke" + At(ctx, e) + ".";
                case SimEventType.FenceDowned: return "A fence went down" + At(ctx, e) + ".";
                // ---- power
                case SimEventType.ConductorFailed: return e.Cause == CauseKind.DebrisImpact ? Cap(e.Source.IsNone ? "flying debris" : Name(ctx, e.Source)) + " cut a power line" + At(ctx, e) + "." : "A power line parted" + At(ctx, e) + ".";
                case SimEventType.ElectricalArc: return "The current jumped the gap. That was the green flash.";
                case SimEventType.BreakerTripped: return e.Cause == CauseKind.Human ? "The line crew opened the breaker to work safely." : "The breaker on " + Name(ctx, e.Subject) + " opened" + (e.Value1 > 0.5f ? " and stayed open." : ".");
                case SimEventType.FeederDeenergized: return Cap(Name(ctx, e.Subject)) + " went dead, and everything on it.";
                case SimEventType.FeederRestored: return Cap(Name(ctx, e.Subject)) + " came back.";
                case SimEventType.ConsumerLostPower: return Cap(Name(ctx, e.Subject)) + " lost power.";
                case SimEventType.ConsumerPowerRestored: return Cap(Name(ctx, e.Subject)) + " had power again.";
                case SimEventType.BackupPowerStarted: return e.Source.Kind == EntityKind.Player ? "You started the generator at " + Name(ctx, e.Subject) + "." : "The generator at " + Name(ctx, e.Subject) + " took over.";
                case SimEventType.CameraFeedLost: return Cap(Name(ctx, e.Subject)) + " froze on its last picture.";
                case SimEventType.CameraFeedRestored: return Cap(Name(ctx, e.Subject)) + " came back.";
                // ---- vehicles and you
                case SimEventType.VehicleCollision: return Cap(Name(ctx, e.Subject)) + (e.Source.IsNone || e.Source.Kind == EntityKind.World ? " hit the ground at " : e.Source.Kind == EntityKind.Debris ? " was hit by " + Name(ctx, e.Source) + " at " : " hit " + Name(ctx, e.Source) + " at ") + Wording.Mph(e.Value1) + ".";
                case SimEventType.VehicleRollover: return Cap(Name(ctx, e.Subject)) + " rolled over."; case SimEventType.VehicleAirborne: return Cap(Name(ctx, e.Subject)) + " left the ground."; case SimEventType.VehicleLanded: return "It came down again."; case SimEventType.VehicleWheelLifted: return "The wind lifted a wheel of " + Name(ctx, e.Subject) + ".";
                case SimEventType.VehiclePartDamaged: return "The " + Part(e.Subject.Sub) + " of " + Name(ctx, new EntityRef(EntityKind.Vehicle, e.Subject.Id)) + (e.Value0 >= 0.95f ? " was wrecked." : " was damaged."); case SimEventType.VehicleGlassBroken: return "The " + Part(e.Subject.Sub) + " of " + Name(ctx, new EntityRef(EntityKind.Vehicle, e.Subject.Id)) + " broke."; case SimEventType.TireFailed: return "A tire went flat.";
                case SimEventType.EngineStopped: return "The engine stopped."; case SimEventType.VehicleHydroplaned: return "The tires lost the road on standing water."; case SimEventType.VehicleStuck: return Cap(Name(ctx, e.Subject)) + " got stuck."; case SimEventType.VehicleRecovered: return Cap(Name(ctx, e.Subject)) + " was put back on the road.";
                case SimEventType.PlayerEnteredVehicle: return "You got into " + (e.Source.Kind == EntityKind.Vehicle ? Name(ctx, e.Source) : "the truck") + "."; case SimEventType.PlayerExitedVehicle: return "You got out."; case SimEventType.PlayerInjured: return "You were hurt."; case SimEventType.PlayerKnockedDown: return "The wind took you off your feet."; case SimEventType.PlayerRecovered: return "You got up."; case SimEventType.OutfitChanged: return "You changed clothes.";
                // ---- instruments, pictures, reports
                case SimEventType.ProbeCarried: return "You picked up " + Name(ctx, e.Subject) + "."; case SimEventType.ProbeDeployed: return "You set " + Name(ctx, e.Subject) + " out" + At(ctx, e) + "."; case SimEventType.ProbeRetrieved: return "You brought " + Name(ctx, e.Subject) + " back.";
                case SimEventType.ProbePressureFall: return "The pressure at " + Name(ctx, e.Subject) + " fell by " + Count(MathF.Max(1f, e.Value0 / 100f), "millibar", "millibars") + " in " + Wording.Span(e.Value1) + "."; case SimEventType.ProbePeakGust: return Cap(Name(ctx, e.Subject)) + " measured a gust of " + Wording.Mph(e.Value0) + ".";
                case SimEventType.ProbeSignalLost: return "The signal from " + Name(ctx, e.Subject) + " was lost."; case SimEventType.ProbeSignalRestored: return "The signal from " + Name(ctx, e.Subject) + " came back."; case SimEventType.SensorFailed: return "A sensor on " + Name(ctx, e.Subject) + " failed."; case SimEventType.ProbeDisplaced: return Cap(Name(ctx, e.Subject)) + " was moved by the wind.";
                case SimEventType.RadarScanCompleted: return null; case SimEventType.RotationMarker: return "The radar showed rotation" + At(ctx, e) + "."; case SimEventType.DebrisSignature: return "The radar picked up debris in the air" + At(ctx, e) + ".";
                case SimEventType.PhotoTaken: return "You took a picture" + At(ctx, e) + "."; case SimEventType.ReportSubmitted: return "You reported " + Report((ReportKind)(int)e.Value0) + "."; case SimEventType.ReportVerified: return "The desk confirmed your report."; case SimEventType.ReportRejected: return "The desk could not match your report with anything.";
                // ---- the radio and the people
                case SimEventType.RadioBroadcast: return null;
                case SimEventType.WarningIssued: return (WarningKind)(int)e.Value0 == WarningKind.FlashFlood ? "The weather desk warned of high water." : "The weather desk put out " + Warning((WarningKind)(int)e.Value0) + Basis(e) + "."; case SimEventType.WarningUpdated: return "The weather desk updated the warning" + Basis(e) + "."; case SimEventType.WarningExpired: return "The warning ended.";
                case SimEventType.SirenStarted: return Cap(Wording.Siren(ctx, e.Subject.Id)) + " sounded."; case SimEventType.SirenStopped: return Cap(Wording.Siren(ctx, e.Subject.Id)) + (e.Cause == CauseKind.ElectricalFault ? " lost its power." : " stopped.");
                case SimEventType.ResidentAlerted: return Name(ctx, e.Subject) + " " + (e.Note ?? "noticed") + "."; case SimEventType.ResidentSheltered: return Name(ctx, e.Subject) + " reached shelter " + Wording.Span(e.Value0) + " later."; case SimEventType.ResidentInjured: return Name(ctx, e.Subject) + (e.Value1 > 0.5f ? e.Value0 < 0.15f ? " was shut in but not hurt." : " was trapped." : " was hurt.");
                case SimEventType.ResidentRescued: return (e.Source.Kind == EntityKind.Player ? "You" : "The fire crew") + " got " + Name(ctx, e.Subject) + " out."; case SimEventType.ResidentEvacuated: return Name(ctx, e.Subject) + " left the burning house.";
                // ---- roads and water
                case SimEventType.RoadClosed: return Cap(Name(ctx, e.Subject)) + " was blocked" + (e.Cause == CauseKind.Water ? " by water." : "."); case SimEventType.RoadReopened: return Cap(Name(ctx, e.Subject)) + " opened again."; case SimEventType.BridgeClosed: return "The crew closed " + Name(ctx, e.Subject) + (e.Cause == CauseKind.Water ? ". The river was too high." : e.Cause == CauseKind.Wind ? ". The wind was over its limit." : "."); case SimEventType.BridgeReopened: return Cap(Name(ctx, e.Subject)) + " opened again.";
                case SimEventType.CrossingFlooded: return "The river came over the low crossing."; case SimEventType.CrossingCleared: return "The low crossing came out of the water.";
                // ---- the chase
                case SimEventType.DecisionMade: return e.Note == "bridge" ? "You took the bridge." : e.Note == "probe" ? "You left the watching to the probe." : "You stayed."; case SimEventType.ObjectiveCompleted: return "That was the task done."; case SimEventType.ObjectiveFailed: return "That task was lost."; case SimEventType.ChaseCompleted: return "The chase ended."; default: return null;
            }
        }

        static string Connection(SimContext ctx, in SimEvent e)
        {
            StructureArchetype a = ctx.Structures?.Get(e.Subject.Id)?.Archetype; ConnectionDef c = null; if (a?.Connections != null) { int id = e.Subject.Sub; if (id >= 0 && id < a.Connections.Length && a.Connections[id].Id == id) c = a.Connections[id]; else for (int i = 0; i < a.Connections.Length; i++) if (a.Connections[i].Id == id) c = a.Connections[i]; }
            string wind = e.Value1 >= 1f ? " in wind of " + Wording.Mph(e.Value1) : "", house = Wording.Structure(ctx, e.Subject.Id); if (c == null) return "A joint in " + house + " gave way" + wind + ".";
            string part = Wording.Component(ctx, e.Subject.Id, c.A), joint = Wording.Joint(c.Kind); string why = e.Cause == CauseKind.LoadRedistribution ? ". It had been carrying its neighbors' load." : e.Cause == CauseKind.InternalPressure ? ", pushed from inside." : e.Cause == CauseKind.DebrisImpact ? " when it was hit." : "."; return "The " + joint + " on the " + part + " of " + house + " gave way" + wind + why;
        }
        static string Part(int part)
        {
            switch ((VehiclePart)part)
            {
                case VehiclePart.Windshield: return "windshield"; case VehiclePart.RearGlass: return "rear window"; case VehiclePart.GlassFL: case VehiclePart.GlassFR: case VehiclePart.GlassRL: case VehiclePart.GlassRR: return "side window"; case VehiclePart.DoorFL: case VehiclePart.DoorFR: case VehiclePart.DoorRL: case VehiclePart.DoorRR: return "door"; case VehiclePart.FenderL: case VehiclePart.FenderR: return "fender"; case VehiclePart.BumperF: return "front bumper"; case VehiclePart.BumperR: return "rear bumper";
                case VehiclePart.MirrorL: case VehiclePart.MirrorR: return "mirror"; case VehiclePart.HeadlampL: case VehiclePart.HeadlampR: return "headlight"; case VehiclePart.TaillampL: case VehiclePart.TaillampR: return "taillight"; case VehiclePart.FuelTank: return "fuel tank"; case VehiclePart.WheelFL: case VehiclePart.WheelFR: case VehiclePart.WheelRL: case VehiclePart.WheelRR: return "wheel"; case VehiclePart.RoofStation: return "roof station"; case VehiclePart.LightBar: return "light bar"; case VehiclePart.ProbeRack: return "probe rack";
                default: return part >= 0 && part < (int)VehiclePart.Count ? ((VehiclePart)part).ToString().ToLowerInvariant() : "body";
            }
        }
        /// <summary>What was reported, with its article.</summary>
        public static string Report(ReportKind k)
        {
            switch (k) { case ReportKind.WallCloud: return "a wall cloud"; case ReportKind.Funnel: return "a funnel"; case ReportKind.Tornado: return "a tornado"; case ReportKind.Hail: return "hail"; case ReportKind.Wind: return "damaging wind"; case ReportKind.Damage: return "damage"; case ReportKind.Flooding: return "high water"; case ReportKind.Fire: return "a fire"; case ReportKind.PowerLine: return "a line down"; case ReportKind.BridgeStatus: return "the state of the bridge"; default: return "something"; }
        }
        static string Warning(WarningKind k) => k == WarningKind.TornadoConfirmed ? "a warning for a tornado on the ground" : k == WarningKind.Tornado ? "a tornado warning" : k == WarningKind.SevereStorm ? "a severe storm warning" : "a watch";
        static string Basis(in SimEvent e) => e.Value2 > 0.5f ? " because of your report" : e.Source.Kind == EntityKind.RadarSite ? " from what the radar showed" : "";
    }
}
