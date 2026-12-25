using System;
using System.Globalization;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Turns ids, numbers and directions into the words people out here would use. Shared by the radio, the objectives, the payout and the review, so a thing has one name everywhere.
    /// These allocate: call them when something happens, never every tick.
    /// </summary>
    public static class Wording
    {
        static readonly string[] Points = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

        /// <summary>One of eight compass words for a bearing in radians.</summary>
        public static string Compass(float bearing) => Points[(int)(MathX.WrapTwoPi(bearing) / (MathX.TwoPi / 8f) + 0.5f) & 7];

        /// <summary>"6:42" from seconds after midnight. The evening is understood.</summary>
        public static string Clock(double clockSeconds)
        {
            int m = (int)Math.Floor(clockSeconds / 60.0) % 1440; if (m < 0) m += 1440; int h = m / 60 % 12; if (h == 0) h = 12; return h.ToString(CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }
        /// <summary>Whole miles per hour with the unit.</summary>
        public static string Mph(float metresPerSecond) => ((int)MathF.Round(metresPerSecond * MathX.MphPerMs)).ToString(CultureInfo.InvariantCulture) + " mph";
        /// <summary>"300 feet", "half a mile", "3 miles": as exact as a person would be.</summary>
        public static string Distance(float metres)
        {
            float feet = metres * MathX.FeetPerMetre, miles = metres / 1609.344f; if (feet < 60f) return "a few steps"; if (feet < 1000f) { float step = feet < 200f ? 10f : 50f; return ((int)(MathF.Round(feet / step) * step)).ToString(CultureInfo.InvariantCulture) + " feet"; }
            if (miles < 0.38f) return "a quarter mile"; if (miles < 0.63f) return "half a mile"; if (miles < 0.88f) return "three quarters of a mile"; if (miles < 1.25f) return "a mile"; if (miles < 1.75f) return "a mile and a half";
            return ((int)MathF.Round(miles)).ToString(CultureInfo.InvariantCulture) + " miles";
        }
        /// <summary>"40 seconds", "3 minutes".</summary>
        public static string Span(double seconds)
        {
            int s = (int)Math.Round(Math.Max(0, seconds)); if (s < 90) return s.ToString(CultureInfo.InvariantCulture) + (s == 1 ? " second" : " seconds"); int m = (int)Math.Round(s / 60.0); return m.ToString(CultureInfo.InvariantCulture) + " minutes";
        }
        /// <summary>Hail the way it is reported: by things of that size.</summary>
        public static string Hail(float mm) => mm < 9f ? "pea" : mm < 16f ? "dime" : mm < 22f ? "nickel" : mm < 28f ? "quarter" : mm < 36f ? "ping-pong ball" : mm < 48f ? "golf ball" : mm < 60f ? "tennis ball" : mm < 80f ? "baseball" : "softball";
        public static string Dollars(float amount) => (amount < 0f ? "-$" : "$") + ((int)MathF.Round(MathF.Abs(amount))).ToString("#,0", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- names of things

        /// <summary>Last words that read better with an article: "the Dahl barn", but "14 Mill Street" and "House A".</summary>
        static readonly string[] Common = { "elevator", "farmhouse", "house", "barn", "shed", "bridge", "relay", "tower", "diner", "station", "silo", "office", "church", "school", "garage" };

        public static string Structure(SimContext ctx, int id)
        {
            string name = null; var all = ctx?.District?.Structures; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id) name = all[i].Name; if (name == null) name = ctx?.Structures?.Get(id)?.Placement?.Name; if (string.IsNullOrEmpty(name)) return "a building";
            for (int i = 0; i < Common.Length; i++) if (name.EndsWith(Common[i], StringComparison.OrdinalIgnoreCase)) return "the " + name; return name;
        }

        /// <summary>"west garage door". Falls back to the kind of part when the drawing gives no name.</summary>
        public static string Component(SimContext ctx, int structure, int component)
        {
            ComponentDef[] all = ctx?.Structures?.Get(structure)?.Archetype?.Components; if (all == null || component < 0) return "part of it"; ComponentDef d = null; if (component < all.Length && all[component].Id == component) d = all[component]; else for (int i = 0; i < all.Length; i++) if (all[i].Id == component) d = all[i];
            return d == null ? "part of it" : string.IsNullOrEmpty(d.Name) ? Spaced(d.Kind.ToString()) : Lower(d.Name);
        }

        /// <summary>Joint in the words a carpenter would use for what it is.</summary>
        public static string Joint(ConnectionKind k)
        {
            switch (k)
            {
                case ConnectionKind.CommonNail: return "nails"; case ConnectionKind.RingShankNail: return "ring-shank nails"; case ConnectionKind.ToeNail: return "toe-nails"; case ConnectionKind.HurricaneClip: return "hurricane clip"; case ConnectionKind.AnchorBolt: return "anchor bolt"; case ConnectionKind.CutNail: return "cut nails";
                case ConnectionKind.Screw: return "screws"; case ConnectionKind.Bolt: return "bolt"; case ConnectionKind.Weld: return "weld"; case ConnectionKind.Rivet: return "rivets"; case ConnectionKind.HingeLatch: return "latch"; case ConnectionKind.GarageTrack: return "door track"; case ConnectionKind.GlazingFrame: return "window frame"; case ConnectionKind.Staple: return "staples";
                case ConnectionKind.Mortar: return "mortar"; case ConnectionKind.PostEmbed: return "post footing"; case ConnectionKind.Strap: return "strap"; case ConnectionKind.Pin: return "pin"; case ConnectionKind.Cable: return "cable"; default: return "joint";
            }
        }

        public static string Road(SimContext ctx, int id) { var all = ctx?.District?.Roads; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Name)) return all[i].Name; return "a road"; }
        public static string Bridge(SimContext ctx, int id) { var all = ctx?.District?.Bridges; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Name)) return "the " + all[i].Name; return "the bridge"; }
        public static string Feeder(SimContext ctx, int id) { var all = ctx?.District?.Feeders; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Name)) return all[i].Name; return "the feeder"; }
        public static string Camera(SimContext ctx, int id) { var all = ctx?.District?.Cameras; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Name)) return "the " + Lower(all[i].Name); return "the tower camera"; }
        public static string Probe(SimContext ctx, int id) { var all = ctx?.Instruments?.Probes; if (all != null) for (int i = 0; i < all.Count; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Name)) return all[i].Name; return "the probe"; }
        public static string Resident(SimContext ctx, int id) { var all = ctx?.District?.Residents; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id && !string.IsNullOrEmpty(all[i].Name)) return all[i].Name; return "someone"; }
        public static string Siren(SimContext ctx, int powerNode) { var all = ctx?.District?.Sirens; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].PowerNode == powerNode && !string.IsNullOrEmpty(all[i].Name)) return "the " + all[i].Name; return "the siren"; }
        /// <summary>What a consumer connection feeds.</summary>
        public static string PowerNode(SimContext ctx, int id)
        {
            var all = ctx?.District?.PowerNodes; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id)
            {
                if (all[i].Serves.Kind == EntityKind.Structure) return Structure(ctx, all[i].Serves.Id); if (all[i].Serves.Kind == EntityKind.TowerCamera) return Camera(ctx, all[i].Serves.Id); if (!string.IsNullOrEmpty(all[i].Name)) return "the " + all[i].Name;
            }
            return "part of the grid";
        }

        /// <summary>Where something is, by the nearest place anyone here would name: "near the elevator pull-off", "a mile west of the north crossroads".</summary>
        public static string Near(SimContext ctx, Vec2 at)
        {
            PlaceDef best = null; float d = float.MaxValue; var all = ctx?.District?.Places; if (all != null) for (int i = 0; i < all.Length; i++) { float x = Vec2.Distance(all[i].Position.XZ, at); if (x < d) { d = x; best = all[i]; } }
            if (best == null || string.IsNullOrEmpty(best.Name)) return "out in the open"; string name = Article(best.Name); if (d < best.Radius + 40f) return "at " + name; if (d < 450f) return "near " + name; return Distance(d) + " " + Compass(MathX.Bearing(at - best.Position.XZ)) + " of " + name;
        }
        /// <summary>Place names that take an article end in an ordinary word: "the co-op pull-off", but "Tolliver Motor and Tow". "CR 14 bridge, west end" is read as "the west end of the CR 14 bridge".</summary>
        static string Article(string name)
        {
            int comma = name.IndexOf(", ", StringComparison.Ordinal); if (comma > 0) return "the " + name.Substring(comma + 2) + " of " + Article(name.Substring(0, comma)); int sp = name.LastIndexOf(' '); string last = sp < 0 ? name : name.Substring(sp + 1);
            for (int i = 0; i < Spots.Length; i++) if (string.Equals(last, Spots[i], StringComparison.OrdinalIgnoreCase)) return "the " + Lower(name); return name;
        }
        static readonly string[] Spots = { "pull-off", "crossroads", "relay", "bridge", "crossing", "bluff", "farm", "place", "room", "lot", "pad", "overlook", "shelter", "elevator", "shed", "yard", "end", "gate", "station" };

        /// <summary>First letter small, unless the word is a name: "West garage door" becomes "west garage door", "Dahl barn" stays.</summary>
        public static string Lower(string s)
        {
            if (string.IsNullOrEmpty(s) || !char.IsUpper(s[0])) return s; int end = s.IndexOf(' '); string first = end < 0 ? s : s.Substring(0, end); for (int i = 0; i < Plain.Length; i++) if (string.Equals(first, Plain[i], StringComparison.OrdinalIgnoreCase)) return char.ToLowerInvariant(s[0]) + s.Substring(1); return s;
        }
        /// <summary>Capitalised first words that are ordinary words, not names.</summary>
        static readonly string[] Plain = { "North", "South", "East", "West", "Northeast", "Northwest", "Southeast", "Southwest", "Front", "Back", "Left", "Right", "Upper", "Lower", "Garage", "Roof", "Wall", "Window", "Door", "Sliding", "Attic", "Porch", "Chimney", "Gable", "Truss", "Rafter", "Deck", "Panel", "Sheet", "Tin", "Eave", "Ridge", "Corner", "Floor", "Ceiling", "Interior", "Exterior", "Main", "Side", "Rear", "Co-op", "Crossroads", "Elevator", "Tower", "Bridge", "Fire", "Motor", "Low-water", "Relay", "Community", "Town", "Shelter", "Head", "Headhouse", "Silo", "Girt", "Purlin", "Post", "Sill", "Foundation", "Stairs", "Kitchen", "Living", "Bedroom", "Bathroom", "Bath", "Hall", "Cellar", "Basement", "Office", "Loft", "Awning", "Sign", "Mast", "Antenna", "Brace", "Beam", "Pier", "Rail", "Catwalk", "Spout", "Tank", "First", "Second", "Range", "Diner", "Overlook", "Pull-off", "Parking" };

        public static string Upper(string s) => string.IsNullOrEmpty(s) || !char.IsLower(s[0]) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        static string Spaced(string pascal) { var sb = new System.Text.StringBuilder(pascal.Length + 4); for (int i = 0; i < pascal.Length; i++) { char c = pascal[i]; if (i > 0 && char.IsUpper(c)) sb.Append(' '); sb.Append(char.ToLowerInvariant(c)); } return sb.ToString(); }
    }
}
