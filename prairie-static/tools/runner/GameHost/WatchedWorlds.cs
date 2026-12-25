using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;

namespace PrairieStatic.Runner.Host
{
    /// <summary>Four times a second: where the player and the truck were, and the nearest circulation on the ground.</summary>
    public struct TrackPoint
    {
        public int Tick; public PlayerMode Mode; public Vec3 Player, Truck, Foot; public float Speed, Wind, Distance; public int Vortex, Bodies, Fires;
        public string Line() => FormattableString.Invariant($"{Tick / 60.0:0.00},{Mode},{Player.X:0.00},{Player.Y:0.00},{Player.Z:0.00},{Truck.X:0.00},{Truck.Y:0.00},{Truck.Z:0.00},{Speed:0.00},{(Vortex < 0 ? "" : Vortex.ToString(CultureInfo.InvariantCulture))},{Foot.X:0.0},{Foot.Z:0.0},{Wind:0.0},{Distance:0},{Bodies},{Fires}");
        public const string Head = "seconds,mode,east,up,north,truck_east,truck_up,truck_north,truck_speed,tornado,foot_east,foot_north,surface_wind,distance,debris,fires";
    }

    /// <summary>
    /// Puts a silent observer between the application and the world. It only reads what views read too, runs on whichever thread runs the ticks, and travels with the remembered worlds, so the
    /// track of a run that started from one is still whole.
    /// </summary>
    public sealed class WatchedWorlds : IWorldSource
    {
        readonly IWorldSource _inner; readonly bool _fingerprints; public readonly List<WatchedWorld> Made = new List<WatchedWorld>();
        public WatchedWorlds(IWorldSource inner, bool fingerprints) { _inner = inner; _fingerprints = fingerprints; }
        public string DefaultScenario => _inner.DefaultScenario; public ScenarioDef Scenario(string id) => _inner.Scenario(id);
        public IWorld Create(ScenarioDef scenario) => Watch(_inner.Create(scenario), null);
        public IWorld Load(SaveNode save) { SaveNode track = save["track"]; return Watch(_inner.Load(save), track); }
        IWorld Watch(IWorld world, SaveNode track) { var w = new WatchedWorld(world, track, _fingerprints); lock (Made) Made.Add(w); return w; }
        /// <summary>The world of the run: the last one that somebody played in.</summary>
        public WatchedWorld Of(SimContext sim) { lock (Made) for (int i = Made.Count - 1; i >= 0; i--) if (Made[i].Context == sim) return Made[i]; return null; }
    }

    public sealed class WatchedWorld : IWorld
    {
        const int Every = 15; readonly IWorld _w; readonly bool _fingerprints; readonly VortexState[] _vortices = new VortexState[16]; readonly StringBuilder _lines = new StringBuilder(); public readonly List<TrackPoint> Track = new List<TrackPoint>(4096);
        /// <summary>One hash of the whole saved state per simulated minute, to find the first minute in which two runs differ.</summary>
        public readonly List<string> Fingerprints = new List<string>(); public readonly int StartedAt;

        public WatchedWorld(IWorld world, SaveNode track, bool fingerprints)
        {
            _w = world; _fingerprints = fingerprints; StartedAt = world.Context.Tick; if (track == null || track.Kind != SaveNodeKind.String) return; _lines.Append(track.AsString);
            foreach (string line in track.AsString.Split('\n')) if (line.Length > 0) Track.Add(Read(line));
        }
        public SimContext Context => _w.Context; public string Id => _w.Id;
        public void Costs(List<SystemCost> into) => _w.Costs(into);
        public SaveNode Save() { SaveNode n = _w.Save(); n.Set("track", _lines.ToString()); return n; }
        /// <summary>The save alone, as the game would write it.</summary>
        public SaveNode PlainSave() => _w.Save();

        public void Tick(in PlayerCommand command)
        {
            _w.Tick(in command); SimContext c = _w.Context; if (c.Tick % Every == 0) Note(c);
            if (_fingerprints && c.Tick % 3600 == 0) using (var h = System.Security.Cryptography.SHA256.Create()) Fingerprints.Add(Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(_w.Save().ToJson()))).Substring(0, 16));
        }

        void Note(SimContext c)
        {
            var p = new TrackPoint { Tick = c.Tick, Vortex = -1, Distance = -1f }; PlayerState me = c.Player?.State; if (me != null) { p.Player = me.Position; p.Mode = me.Mode; }
            if (c.Vehicles != null && c.Vehicles.All.Count > 0) { VehicleState t = me != null && me.Vehicle >= 0 ? c.Vehicles.Get(me.Vehicle) : c.Vehicles.All[0]; p.Truck = t.Body.Position; p.Speed = t.Speed; }
            int n = c.Vortices != null ? c.Vortices.GetVortices(c.Time, _vortices) : 0;
            for (int i = 0; i < n; i++) { VortexState v = _vortices[i]; if (v.Kind != VortexKind.Tornado || v.SurfaceContact <= 0.05f) continue; float d = Vec2.Distance(new Vec2(v.Foot.X, v.Foot.Z), new Vec2(p.Player.X, p.Player.Z)); if (p.Vortex < 0 || d < p.Distance) { p.Vortex = v.Id; p.Foot = v.Foot; p.Wind = v.SurfaceVmax; p.Distance = d; } }
            p.Bodies = c.Debris != null ? c.Debris.Bodies.Count : 0; p.Fires = c.Fire != null ? c.Fire.Nodes.Count : 0; Track.Add(p); _lines.Append(p.Line()).Append('\n');
        }

        static TrackPoint Read(string line)
        {
            string[] s = line.Split(','); float F(int i) => s[i].Length == 0 ? 0f : float.Parse(s[i], CultureInfo.InvariantCulture); if (s.Length < 16) throw new FormatException("Bad track line");
            return new TrackPoint { Tick = (int)Math.Round(double.Parse(s[0], CultureInfo.InvariantCulture) * 60), Mode = (PlayerMode)Enum.Parse(typeof(PlayerMode), s[1]), Player = new Vec3(F(2), F(3), F(4)), Truck = new Vec3(F(5), F(6), F(7)), Speed = F(8), Vortex = s[9].Length == 0 ? -1 : int.Parse(s[9], CultureInfo.InvariantCulture), Foot = new Vec3(F(10), 0f, F(11)), Wind = F(12), Distance = F(13), Bodies = (int)F(14), Fires = (int)F(15) };
        }
        public string TrackText => TrackPoint.Head + "\n" + _lines;
    }
}
