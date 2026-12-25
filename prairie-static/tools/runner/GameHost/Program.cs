using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;

namespace PrairieStatic.Runner.Host
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; Thread.CurrentThread.Name = "Main";
            try
            {
                if (args.Length == 0) { Console.WriteLine(HostOptions.Usage.Trim()); return 2; } HostOptions o = HostOptions.Read(args); if (o.Help) { Console.WriteLine(HostOptions.Usage.Trim()); return 0; }
                return o.ListWhat != null ? List(o.ListWhat) : new Host(o).Run();
            }
            catch (FormatException e) { Console.Error.WriteLine("gamehost: " + e.Message); return 2; }
            catch (FileNotFoundException e) { Console.Error.WriteLine("gamehost: " + e.Message); return 2; }
            catch (Exception e) { Console.Error.WriteLine("gamehost stopped: " + e); return 1; }
        }

        static int List(string what)
        {
            switch (what)
            {
                case "views": { var c = new ViewCatalog(); GameViews.Fill(c); foreach (ViewCatalog.Entry e in c.Entries) Console.WriteLine(e.Id + (e.Persistent ? "  (also outside a chase)" : "")); foreach (string id in c.Absent) Console.WriteLine(id + "  missing from this build"); return 0; }
                case "scenarios": foreach (string id in Scenarios.Ids) { ScenarioDef d = Scenarios.Create(id); Console.WriteLine(id.PadRight(18) + d.Title + ", seed " + d.Seed + ", up to " + Summary.Span(d.MaxDuration)); } return 0;
                case "places":
                    {
                        foreach (string id in Scenarios.Ids) { ScenarioDef d = Scenarios.Create(id); DistrictDef p = SystemRegistry.Standard().District?.Invoke(d.DistrictId); if (p == null) { Console.WriteLine(id + ": the district is not wired up yet"); continue; } Console.WriteLine(id + ": " + string.Join(", ", p.Places.Select(x => x.Id))); }
                        return 0;
                    }
                default: throw new FormatException("There are lists of views, scenarios and places.");
            }
        }
    }
}
