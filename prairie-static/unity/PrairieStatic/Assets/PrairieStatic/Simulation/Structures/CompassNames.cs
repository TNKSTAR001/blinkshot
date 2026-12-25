using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Turns the generators' {F}, {B}, {L}, {R} into words. A placed building speaks in compass directions ("West garage door"), because that is how
    /// people in a survey talk; an archetype on its own says front, back, left and right.
    /// </summary>
    internal static class CompassNames
    {
        static readonly string[] Points = { "North", "East", "South", "West" };

        /// <summary>Copy of the archetype whose component names are resolved. Everything else is shared with the original.</summary>
        public static StructureArchetype Apply(StructureArchetype a, float? heading)
        {
            string f = "Front", b = "Back", l = "Left", r = "Right"; if (heading.HasValue) { int q = (int)MathF.Floor(MathX.WrapTwoPi(heading.Value) / MathX.HalfPi + 0.5f) & 3; f = Points[q]; r = Points[(q + 1) & 3]; b = Points[(q + 2) & 3]; l = Points[(q + 3) & 3]; }
            var parts = new ComponentDef[a.Components.Length]; for (int i = 0; i < parts.Length; i++) { ComponentDef c = a.Components[i]; string name = Resolve(c.Name, f, b, l, r); parts[i] = ReferenceEquals(name, c.Name) ? c : Renamed(c, name); }
            return new StructureArchetype { Id = a.Id, DisplayName = a.DisplayName, Construction = a.Construction, YearBuilt = a.YearBuilt, Components = parts, Connections = a.Connections, Rooms = a.Rooms, HalfExtents = a.HalfExtents, Footprint = a.Footprint, EaveHeight = a.EaveHeight, RidgeHeight = a.RidgeHeight, SurveyFamily = a.SurveyFamily, EntryLocal = a.EntryLocal, ShelterLocal = a.ShelterLocal, HasBasement = a.HasBasement };
        }
        static string Resolve(string s, string f, string b, string l, string r)
        {
            if (s == null || s.IndexOf('{') < 0) return s; return s.Replace("{F}", f).Replace("{B}", b).Replace("{L}", l).Replace("{R}", r).Replace("{f}", f.ToLowerInvariant()).Replace("{b}", b.ToLowerInvariant()).Replace("{l}", l.ToLowerInvariant()).Replace("{r}", r.ToLowerInvariant());
        }
        static ComponentDef Renamed(ComponentDef c, string name) => new ComponentDef
        {
            Id = c.Id, Name = name, Kind = c.Kind, Material = c.Material, Local = c.Local, HalfExtents = c.HalfExtents, Mass = c.Mass, ExposedArea = c.ExposedArea, Zone = c.Zone, Room = c.Room, OpeningArea = c.OpeningArea, LeakArea = c.LeakArea, BreachEnergy = c.BreachEnergy, HailResistance = c.HailResistance,
            FuelLoad = c.FuelLoad, Sheltered = c.Sheltered, SupportedBy = c.SupportedBy, MinSupports = c.MinSupports, Style = c.Style, DamageIndicator = c.DamageIndicator
        };
    }
}
