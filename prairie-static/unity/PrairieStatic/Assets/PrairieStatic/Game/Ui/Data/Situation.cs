using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    public enum TroubleKind : byte { None, FlatTire, LostWheel, Floating, Stuck, Rolled, Stalled, Hot, LowFuel, Glass, Fog, Hurt, WindHard, NoSignal, Wires, Water, Steering, Count }
    /// <summary>Something wrong that the player can do something about.</summary>
    public struct Trouble { public TroubleKind Kind; public bool Red; public Glyph Mark; public string Title, Advice, Fix; }

    /// <summary>
    /// The state of play as the interface shows it, copied from the simulation once per frame. Slow facts (troubles, road name, nearest marker) refresh a few times a second so
    /// that reading them costs nothing in between.
    /// </summary>
    public sealed class Situation
    {
        readonly GameContext _g; public readonly PenLog Pen = new PenLog(); public readonly List<Trouble> Troubles = new List<Trouble>(8);
        public bool Live; public PlayerState Me; public VehicleState Truck; public Vec3 At; public float ViewDeg, HeadingDeg, Speed, FuelShare = 1f; public bool Driving, OnFoot, Down, Indoors; public double Now, Clock; public string Road, Place; public int RoadId = -1; public float OverLimit;
        public AtmosphereSample Air; public float Signal = 1f; public WarningArea Warning; public bool Sirens; public float Gust, WindFromDeg;
        /// <summary>Strongest rotation marked on the newest scans, or none.</summary>
        public bool HasRotation; public RadarMarker Rotation; public float RotationBearing, RotationDistance;
        public bool HasGoal; public Vec3 Goal; public float GoalBearing, GoalDistance; public ObjectiveState Objective;
        float _slow; double _penAt = double.NegativeInfinity; float _gustHold; SimContext _known;

        public Situation(GameContext g) { _g = g; }
        /// <summary>A session started, ended or was loaded.</summary>
        public void Reset() { Pen.Clear(); Troubles.Clear(); _penAt = double.NegativeInfinity; _slow = 0f; _known = null; Road = Place = null; Warning = null; HasRotation = HasGoal = false; Live = false; Gust = 0f; }

        public void Read(in FrameInfo f)
        {
            SimContext s = _g.Sim; if (s == null || s.Player == null) { Live = false; return; }
            if (_known != s) { Reset(); _known = s; } Live = true; Me = s.Player.State; Now = s.Time; Clock = s.Clock; At = Me.Position; Driving = Me.Mode == PlayerMode.Driving; OnFoot = Me.Mode == PlayerMode.OnFoot; Down = Me.Mode == PlayerMode.Down;
            Truck = Me.Vehicle >= 0 && Me.Mode != PlayerMode.OnFoot ? s.Vehicles?.Get(Me.Vehicle) : null; ViewDeg = Compass.Wrap(_g.View.Yaw * Mathf.Rad2Deg); HeadingDeg = ViewDeg;
            if (Truck != null) { Vec3 fwd = Truck.Body.Pose.Rotation.Rotate(Vec3.Forward); HeadingDeg = Compass.Wrap(Mathf.Atan2(fwd.X, fwd.Z) * Mathf.Rad2Deg); Speed = Truck.Speed; At = Truck.Body.Position; if (Truck.Def != null && Truck.Def.FuelCapacity > 0f) FuelShare = Mathf.Clamp01(Truck.Fuel / Truck.Def.FuelCapacity); } else Speed = Me.Velocity.Flat.Length;
            if (Now >= _penAt + 0.5 || Now < _penAt)
            {
                _penAt = Now; if (s.Weather != null) { Air = s.Weather.SampleAtmosphere(At, 2.4f, Now); float w = Air.Wind.Flat.Length + Air.Turbulence * 0.8f; WindFromDeg = MathX.WindFromDeg(Air.Wind); _gustHold = Mathf.Max(w, _gustHold - 0.6f); Gust = _gustHold; Pen.Add(Now, Air.Pressure, w); }
            }
            _slow -= f.RealDt; if (_slow <= 0f) { _slow = 0.25f; Slow(s); }
            if (HasRotation) { RotationBearing = Bearing(Rotation.Position); RotationDistance = Vec2.Distance(At.XZ, Rotation.Position); }
            if (HasGoal) { GoalBearing = Bearing(Goal.XZ); GoalDistance = Vec2.Distance(At.XZ, Goal.XZ); }
        }
        public float Bearing(Vec2 to) => MathX.Bearing(to - At.XZ) * Mathf.Rad2Deg;

        void Slow(SimContext s)
        {
            Signal = s.Comms != null ? s.Comms.RelaySignal(At) : 1f; Indoors = Me.Sheltered; Sirens = false; if (s.Comms != null) { IReadOnlyList<bool> on = s.Comms.SirensActive; for (int i = 0; on != null && i < on.Count; i++) Sirens |= on[i]; }
            Warning = null; if (s.Comms != null) { IReadOnlyList<WarningArea> all = s.Comms.Warnings; for (int i = 0; i < all.Count; i++) { WarningArea w = all[i]; if (w.Active && Rank(w.Kind) > (Warning != null ? Rank(Warning.Kind) : -1) && Shapes.Inside(w.Polygon, At.XZ)) Warning = w; } }
            Road = null; RoadId = -1; OverLimit = 0f;
            if (s.Roads != null)
            {
                int r = s.Roads.NearestRoad(At.XZ, out _, out float d, out _); if (r >= 0 && d < 14f) { IReadOnlyList<RoadDef> roads = s.Roads.Roads; for (int i = 0; i < roads.Count; i++) if (roads[i].Id == r) { Road = roads[i].Name; RoadId = r; if (roads[i].SpeedLimit > 0f) OverLimit = Speed - roads[i].SpeedLimit; } }
            }
            Place = null; float near = float.MaxValue; if (s.District != null) foreach (PlaceDef p in s.District.Places) { float d = Vec2.Distance(p.Position.XZ, At.XZ); if (d < p.Radius + 60f && d < near) { near = d; Place = p.Name; } }
            HasRotation = false; float best = 0f;
            if (s.Radar != null)
            {
                IReadOnlyList<RadarSiteDef> sites = s.Radar.Sites;
                for (int k = 0; k < sites.Count; k++) { if (sites[k].Tilts == null || sites[k].Tilts.Length == 0) continue; RadarScan scan = s.Radar.Latest(sites[k].Id, sites[k].Tilts[0]); if (scan == null || Now - scan.EndTime > 240.0) continue; for (int i = 0; i < scan.Markers.Count; i++) { RadarMarker m = scan.Markers[i]; if (m.Kind != RadarMarkerKind.Rotation && m.Kind != RadarMarkerKind.TornadicRotation) continue; float v = m.Confidence * (m.Kind == RadarMarkerKind.TornadicRotation ? 2f : 1f); if (v > best) { best = v; Rotation = m; HasRotation = true; } } }
            }
            HasGoal = false; Objective = null; if (s.Mission != null) { IReadOnlyList<ObjectiveState> o = s.Mission.Objectives; for (int i = 0; i < o.Count; i++) if (o[i].Status == ObjectiveStatus.Active && (Objective == null || Objective.Optional && !o[i].Optional)) Objective = o[i]; if (Objective != null && Objective.HasMarker) { Goal = Objective.Marker; HasGoal = true; } }
            FindTroubles(s);
        }
        static int Rank(WarningKind k) => k == WarningKind.TornadoConfirmed ? 5 : k == WarningKind.Tornado ? 4 : k == WarningKind.FlashFlood ? 3 : k == WarningKind.SevereStorm ? 2 : 1;

        void Add(TroubleKind kind, bool red, Glyph mark, string title, string advice, string fix = null) => Troubles.Add(new Trouble { Kind = kind, Red = red, Mark = mark, Title = title, Advice = advice, Fix = fix });
        static readonly string[] FlatTitles = { "Left front tire is flat", "Right front tire is flat", "Left rear tire is flat", "Right rear tire is flat" }, GoneTitles = { "Left front wheel is gone", "Right front wheel is gone", "Left rear wheel is gone", "Right rear wheel is gone" };

        void FindTroubles(SimContext s)
        {
            Troubles.Clear(); VehicleState t = Truck;
            if (Me.Health < 0.35f) Add(TroubleKind.Hurt, true, Glyph.Person, "You are badly hurt", "Get low and out of the wind. Sit in the truck and head for the hospital in Tolliver."); else if (Me.Health < 0.75f) Add(TroubleKind.Hurt, false, Glyph.Person, "You are hurt", "You move slower until you rest. Sit out the next gusts in the truck.");
            if (t != null)
            {
                if (t.Rolled) Add(TroubleKind.Rolled, true, Glyph.Truck, "The truck is over", "Stay belted while things are flying. When it is quiet, call a tow and get out.", "Call a tow");
                else if (t.Stuck) Add(TroubleKind.Stuck, false, Glyph.Truck, "Stuck", "4 LOW, wheels straight, light on the gas. If it only digs, call a tow.", "Call a tow");
                if (t.Wheels != null)
                {
                    float lift = 0f; int flat = -1, gone = -1; for (int i = 0; i < t.Wheels.Length; i++) { if (t.Wheels[i].Detached) gone = i; else if (t.Wheels[i].Punctured) flat = i; lift = Mathf.Max(lift, t.Wheels[i].Hydroplane); }
                    if (gone >= 0) Add(TroubleKind.LostWheel, true, Glyph.Tire, GoneTitles[gone & 3], "This truck is done driving. Call a tow, and mind what is coming while you wait.", "Call a tow"); if (flat >= 0) Add(TroubleKind.FlatTire, false, Glyph.Tire, FlatTitles[flat & 3], "It still rolls. Stay under 35, brake early, and keep off the clay.");
                    if (lift > 0.45f && Mathf.Abs(t.Speed) > 8f) Add(TroubleKind.Floating, true, Glyph.Flood, "Floating on water", "Off the gas. No brake, no steering, until the tires find the road again.");
                }
                if (Driving && !t.EngineRunning && !t.Rolled) Add(TroubleKind.Stalled, false, Glyph.Engine, t.Controls.Ignition ? "Engine quit" : "Engine is off", t.Fuel <= 0.05f ? "The tank is dry. Call for fuel." : "Shift to P and turn the key.", t.Fuel <= 0.05f ? "Call a tow" : "Start it");
                if (t.CoolantTemp > 112f) Add(TroubleKind.Hot, t.CoolantTemp > 120f, Glyph.Heat, "Running hot", "Ease off and keep some air moving through the grille. Stop before it seizes.");
                if (FuelShare < 0.12f && t.Fuel > 0.05f) Add(TroubleKind.LowFuel, FuelShare < 0.05f, Glyph.Fuel, "Low fuel", "The pump is in Tolliver, by the co-op. Idle less.");
                float glass = Damage(t, VehiclePart.Windshield); if (Missing(t, VehiclePart.Windshield) || glass >= 0.98f) Add(TroubleKind.Glass, true, Glyph.Glass, "Windshield is gone", "Slow down. Everything loose outside is now coming in."); else if (glass > 0.5f) Add(TroubleKind.Glass, false, Glyph.Glass, "Windshield is cracked", "One more good hit takes it. Turn the back of the truck to the hail.");
                if (Damage(t, VehiclePart.Steering) > 0.5f) Add(TroubleKind.Steering, false, Glyph.Swap, "Steering is bent", "It pulls to one side. Hold it straight and take corners slowly.");
                if (t.GlassFog > 0.4f && !t.Controls.Defrost) Add(TroubleKind.Fog, false, Glyph.Defrost, "Windows are fogging", "Warm air on the glass clears it.", "Defrost on");
            }
            else if (OnFoot && Me.WindLoad > 0.55f && !Me.Sheltered) Add(TroubleKind.WindHard, Me.WindLoad > 0.85f, Glyph.Wind, "Hard to stand up", "Crouch or hold Brace, and get something solid between you and the wind.");
            if (Signal < 0.12f) Add(TroubleKind.NoSignal, false, Glyph.Tower, "No signal", "Radar and probes show what they last heard. The age is marked on each.");
        }
        static float Damage(VehicleState t, VehiclePart p) => t.PartDamage != null && (int)p < t.PartDamage.Length ? t.PartDamage[(int)p] : 0f;
        static bool Missing(VehicleState t, VehiclePart p) => t.PartMissing != null && (int)p < t.PartMissing.Length && t.PartMissing[(int)p];
        public bool Has(TroubleKind k) { for (int i = 0; i < Troubles.Count; i++) if (Troubles[i].Kind == k) return true; return false; }
    }

    static class Shapes
    {
        public static bool Inside(Vec2[] p, Vec2 at)
        {
            if (p == null || p.Length < 3) return false; bool inside = false; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) if (p[i].Y > at.Y != p[j].Y > at.Y && at.X < (p[j].X - p[i].X) * (at.Y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X) inside = !inside; return inside;
        }
    }
}
