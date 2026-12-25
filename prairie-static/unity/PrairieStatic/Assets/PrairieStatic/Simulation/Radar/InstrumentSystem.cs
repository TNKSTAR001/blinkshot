using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Everything that measures: ground probes, roof stations, the handheld meter and the remote tower cameras. Each reads the one shared atmosphere and adds its own
    /// delay, error and failures; none of them can change the weather. Probes come from the gear list of the district's vehicles, numbered from 1 in that order, and
    /// sit in the matching cradles until someone takes them out.
    /// </summary>
    public sealed class InstrumentSystem : IInstruments
    {
        /// <summary>How far someone can reach to pick a probe up, how far a probe can be carried straight from its vehicle to its spot, m.</summary>
        const float Reach = 5f, FromVehicle = 12f;

        public string Name => "Instruments";
        SimContext _ctx; readonly List<GroundPod> _pods = new List<GroundPod>(); readonly List<ProbeState> _probes = new List<ProbeState>(); readonly List<RoofMast> _masts = new List<RoofMast>(); readonly List<StationState> _stations = new List<StationState>();
        TowerFeed[] _feeds = Array.Empty<TowerFeed>(); TowerCameraState[] _cameras = Array.Empty<TowerCameraState>(); HandMeter _hand; readonly ContactHit[] _contacts = new ContactHit[16]; int _flash;

        public IReadOnlyList<ProbeState> Probes => _probes;
        public IReadOnlyList<StationState> Stations => _stations;
        public IReadOnlyList<TowerCameraState> Cameras => _cameras;

        public void Init(SimContext ctx)
        {
            _ctx = ctx; _pods.Clear(); _probes.Clear(); _masts.Clear(); _stations.Clear(); _flash = 0; _hand = new HandMeter(ctx); var d = ctx.District;
            if (d?.Vehicles != null) foreach (var v in d.Vehicles)
            {
                if (v?.Gear == null) continue; foreach (string item in v.Gear) { string g = Plain(item); if (g.Contains("probe")) Add(_pods.Count + 1, v.Id); else if (g.Contains("weatherstation") || g.Contains("roofstation") || g.Contains("mesonet")) AddRoof(v.Id); }
            }
            // Vehicles that carry probes without the district having listed them, such as one set up by a test or a later scenario.
            var all = ctx.Vehicles?.All; if (all != null) for (int i = 0; i < all.Count; i++) { VehicleState v = all[i]; if (v.SlotItems == null || v.Def?.Slots == null) continue; for (int k = 0; k < v.SlotItems.Length && k < v.Def.Slots.Length; k++) if (v.SlotItems[k] > 0 && TakesProbe(v.Def.Slots[k]) && Pod(v.SlotItems[k]) == null) Add(v.SlotItems[k], v.Id); }
            if (d?.Props != null) foreach (var p in d.Props) if (p?.Model != null) { string m = Plain(p.Model); if (m.Contains("mesonet") || m.Contains("weathermast")) AddStation(new EntityRef(EntityKind.Prop, p.Id), new Vec3(0f, 2f * p.HalfExtents.Y, 0f)); }
            for (int i = 0; i < _pods.Count; i++) Cradle(_pods[i]);
            var cameras = d?.Cameras ?? Array.Empty<TowerCameraDef>(); _feeds = new TowerFeed[cameras.Length]; _cameras = new TowerCameraState[cameras.Length]; for (int i = 0; i < cameras.Length; i++) { _feeds[i] = new TowerFeed(ctx, cameras[i]); _cameras[i] = _feeds[i].State; }
        }

        /// <summary>Gear names as people write them: "roof-station", "weather_station" and "Ground Probe" all work.</summary>
        static string Plain(string s) => s == null ? "" : s.Replace("_", "").Replace("-", "").Replace(" ", "").ToLowerInvariant();
        static bool TakesProbe(in GearSlotDef s) => Plain(s.Accepts).Contains("probe") || s.Accepts == null && Plain(s.Name).Contains("probe");

        void Add(int id, int vehicle) { var p = new GroundPod(_ctx, id, vehicle); int at = _pods.Count; while (at > 0 && _pods[at - 1].State.Id > id) at--; _pods.Insert(at, p); _probes.Insert(at, p.State); }
        /// <summary>A probe bought or lent later. Returns its id; it rides in the given vehicle, in a free cradle if there is one.</summary>
        public int AddProbe(int vehicle) { int id = _pods.Count > 0 ? _pods[_pods.Count - 1].State.Id + 1 : 1; Add(id, vehicle); Cradle(Pod(id)); return id; }

        void AddRoof(int vehicle)
        {
            Vec3 local = new Vec3(0f, 2.2f, -0.3f); VehicleState v = Vehicle(vehicle); if (v?.Def != null) { local = new Vec3(0f, v.Def.Height + 0.4f, -0.3f); if (v.Def.Slots != null) foreach (var s in v.Def.Slots) { string a = Plain(s.Accepts), n = Plain(s.Name); if (a.Contains("station") || n.Contains("station")) { local = s.Local + new Vec3(0f, s.HalfExtents.Y, 0f); break; } } }
            AddStation(new EntityRef(EntityKind.Vehicle, vehicle, (int)VehiclePart.RoofStation), local);
        }
        /// <summary>Adds a weather station. On a vehicle the position is in its frame; on anything else it is taken from the prop's or structure's origin, or from the world's.</summary>
        public int AddStation(EntityRef mount, in Vec3 local)
        {
            Vec3 world = local; if (mount.Kind == EntityKind.Prop && _ctx.District?.Props != null) { foreach (var p in _ctx.District.Props) if (p != null && p.Id == mount.Id) { Pose3 at = p.Pose; if (p.SnapToGround && _ctx.Terrain != null) at.Position.Y = _ctx.Terrain.Height(at.Position.X, at.Position.Z); world = at.TransformPoint(local); break; } }
            else if (mount.Kind == EntityKind.Structure) { StructureInstance b = _ctx.Structures?.Get(mount.Id); if (b != null) world = b.Pose.TransformPoint(local); }
            var m = new RoofMast(_ctx, _masts.Count + 1, mount, local, world); _masts.Add(m); _stations.Add(m.State); return m.State.Id;
        }

        GroundPod Pod(int id) { for (int i = 0; i < _pods.Count; i++) if (_pods[i].State.Id == id) return _pods[i]; return null; }
        VehicleState Vehicle(int id) { var all = _ctx.Vehicles?.All; if (all != null) for (int i = 0; i < all.Count; i++) if (all[i].Id == id) return all[i]; return null; }

        /// <summary>Finds the cradle a probe is riding in, or puts it in a free one.</summary>
        void Cradle(GroundPod pod)
        {
            VehicleState v = Vehicle(pod.State.Vehicle); if (v?.Def?.Slots == null || v.SlotItems == null) return; int free = -1; int n = Math.Min(v.SlotItems.Length, v.Def.Slots.Length);
            for (int k = 0; k < n; k++) { if (!TakesProbe(v.Def.Slots[k])) continue; if (v.SlotItems[k] == pod.State.Id) { pod.Bind(v.Id, k); return; } if (free < 0 && v.SlotItems[k] < 0) free = k; }
            if (free >= 0) { v.SlotItems[free] = pod.State.Id; pod.Bind(v.Id, free); }
        }
        void Uncradle(GroundPod pod) { VehicleState v = pod.State.Status == ProbeStatus.InVehicle ? Vehicle(pod.State.Vehicle) : null; if (v?.SlotItems == null) return; for (int k = 0; k < v.SlotItems.Length; k++) if (v.SlotItems[k] == pod.State.Id) v.SlotItems[k] = -1; }

        public void Tick(double time, float dt)
        {
            int tick = _ctx.Tick; for (int i = 0; i < _pods.Count; i++) { if (_pods[i].State.Slot < 0 && _pods[i].State.Status == ProbeStatus.InVehicle && tick % 60 == 0) Cradle(_pods[i]); _pods[i].Tick(time, dt, tick, _contacts); }
            Lightning(); for (int i = 0; i < _masts.Count; i++) _masts[i].Tick(time, tick); _hand.Tick(time, tick); for (int i = 0; i < _feeds.Length; i++) { _feeds[i].Tick(time, dt, tick); _cameras[i] = _feeds[i].State; }
        }

        /// <summary>A stroke to ground within a few metres ends a probe's electronics.</summary>
        void Lightning()
        {
            var all = _ctx.Lightning?.Flashes; if (all == null) return; if (_flash > all.Count) _flash = all.Count;
            for (; _flash < all.Count; _flash++) { LightningFlash f = all[_flash]; if (f.Kind != FlashKind.CloudToGround) continue; for (int i = 0; i < _pods.Count; i++) if (_pods[i].OnGround && (f.End - _pods[i].State.Pose.Position).SqrLength < 16f) _pods[i].Destroy("Struck by lightning.", CauseKind.LightningStrike, new EntityRef(EntityKind.Lightning, f.Id), f.EventId); }
        }

        // ---------------------------------------------------------------- handling probes

        public bool CanPlace(int probe, in Vec3 position, out string reason) { PlacementReport r = CheckPlacement(probe, position); reason = r.Allowed ? r.Caution : r.Reason; return r.Allowed; }

        /// <summary>
        /// The full verdict on a spot, for a marker on the ground that shows why before anyone commits. Cheap enough to ask every frame and changes nothing.
        /// </summary>
        public PlacementReport CheckPlacement(int probe, in Vec3 position)
        {
            GroundPod pod = Pod(probe); var none = new PlacementReport(); if (pod == null) return PlacementRules.Refuse(none, PlacementLimit.NotReady, "There is no such probe."); if (pod.Wrecked) return PlacementRules.Refuse(none, PlacementLimit.NotReady, "This probe is wrecked. The workshop can replace it.");
            if (pod.OnGround) return PlacementRules.Refuse(none, PlacementLimit.NotReady, "It is already on the ground. Pick it up first."); if (pod.State.Status == ProbeStatus.InVehicle) { VehicleState v = Vehicle(pod.State.Vehicle); if (v != null && (v.Body.Position - position).SqrLength > FromVehicle * FromVehicle) return PlacementRules.Refuse(none, PlacementLimit.NotReady, "The probe is still in the truck. Take it out first."); }
            PlacementReport r = PlacementRules.Check(_ctx, position, _contacts); if (!r.Allowed) return r;
            for (int i = 0; i < _pods.Count; i++) if (_pods[i] != pod && _pods[i].OnGround && (_pods[i].State.Pose.Position - position).SqrLength < PlacementRules.ProbeGap * PlacementRules.ProbeGap) return PlacementRules.Refuse(r, PlacementLimit.OtherProbe, "Too close to the other probe. They would measure the same air.");
            if (pod.State.Battery <= 0.02f) { r.Caution = "The battery is flat. Charge it in the truck first."; r.Quality = 0f; } return r;
        }

        public bool Place(int probe, in Vec3 position, float heading, EntityRef by)
        {
            PlacementReport r = CheckPlacement(probe, position); if (!r.Allowed) return false; GroundPod pod = Pod(probe); Uncradle(pod); int carried = WindTruth.LastEvent(_ctx, new EntityRef(EntityKind.Probe, probe), SimEventType.ProbeCarried); pod.PutDown(position, float.IsNaN(heading) ? 0f : heading, by, r.Quality, carried); return true;
        }

        public bool PickUp(int probe, EntityRef by)
        {
            GroundPod pod = Pod(probe); if (pod == null) return false; ProbeStatus s = pod.State.Status; if (s == ProbeStatus.Carried || s == ProbeStatus.Placing || s == ProbeStatus.Retrieved) return false;
            if (s != ProbeStatus.InVehicle) { if (pod.Body.Moving) return false; if (by.Kind == EntityKind.Player && _ctx.Player != null && (_ctx.Player.State.Position - pod.State.Pose.Position).SqrLength > Reach * Reach) return false; } else Uncradle(pod);
            pod.Lift(by); return true;
        }

        /// <summary>Puts a carried probe into a cradle; pass -1 for the first free one.</summary>
        public bool Stow(int probe, int vehicle, int slot)
        {
            GroundPod pod = Pod(probe); if (pod == null || pod.State.Status != ProbeStatus.Carried && pod.State.Status != ProbeStatus.Placing && pod.State.Status != ProbeStatus.Retrieved) return false; VehicleState v = Vehicle(vehicle); if (v?.Def?.Slots == null || v.SlotItems == null || v.Body.Velocity.SqrLength > 2.25f) return false; int n = Math.Min(v.SlotItems.Length, v.Def.Slots.Length);
            if (slot < 0) for (int k = 0; k < n; k++) if (v.SlotItems[k] < 0 && TakesProbe(v.Def.Slots[k])) { slot = k; break; } if (slot < 0 || slot >= n || v.SlotItems[slot] >= 0 || !TakesProbe(v.Def.Slots[slot])) return false; v.SlotItems[slot] = probe; pod.Stow(vehicle, slot); return true;
        }

        /// <summary>Someone else brings it back after the chase. Its memory is read out as if it had been fetched.</summary>
        public bool Collect(int probe) { GroundPod pod = Pod(probe); if (pod == null || !pod.OnGround && pod.State.Status != ProbeStatus.Destroyed) return false; pod.Collect(); return true; }
        /// <summary>Workshop work: a wreck is replaced, anything else is mended, and the battery is charged.</summary>
        public bool Repair(int probe) { GroundPod pod = Pod(probe); if (pod == null || pod.OnGround || pod.State.Status == ProbeStatus.Destroyed) return false; pod.Repair(); return true; }
        /// <summary>Price of that work in dollars, from what is actually broken.</summary>
        public float RepairCost(int probe) => Pod(probe)?.RepairCost() ?? 0f;
        public ProbeDetail Detail(int probe) => Pod(probe)?.Detail() ?? default;

        // ---------------------------------------------------------------- other instruments

        public InstrumentSample ReadHandheld(in Vec3 position) => _hand.Read(position);
        public float SignalAt(in Vec3 from, in Vec3 to) => LinkAt(from, to).Quality;
        /// <summary>The same with what each obstacle takes from it, so the map can say why a place is out of reach.</summary>
        public LinkBudget LinkAt(in Vec3 from, in Vec3 to) => RadioLink.Between(_ctx, from, to);
        /// <summary>Turns a tower camera. Heading and pitch in radians, field of view in degrees. False while its feed is down.</summary>
        public bool AimCamera(int camera, float heading, float pitch, float fieldOfView) { TowerFeed f = Feed(camera); return f != null && f.Aim(heading, pitch, fieldOfView); }
        public bool RepairCamera(int camera) { TowerFeed f = Feed(camera); if (f == null) return false; f.Repair(); return true; }
        TowerFeed Feed(int id) { for (int i = 0; i < _feeds.Length; i++) if (_feeds[i].Def.Id == id) return _feeds[i]; return null; }

        // ---------------------------------------------------------------- save

        public void Save(SaveNode node)
        {
            node.Set("flash", _flash); var pods = node.Array_("probes"); for (int i = 0; i < _pods.Count; i++) _pods[i].Save(pods.AddObject()); var masts = node.Array_("stations"); for (int i = 0; i < _masts.Count; i++) _masts[i].Save(masts.AddObject());
            var feeds = node.Array_("cameras"); for (int i = 0; i < _feeds.Length; i++) _feeds[i].Save(feeds.AddObject()); _hand.Save(node.Object("hand"));
        }
        public void Load(SaveNode node)
        {
            _flash = node.GetInt("flash"); SaveNode pods = node["probes"]; for (int i = 0; i < pods.Count; i++) { int id = pods[i].GetInt("id"); if (Pod(id) == null) Add(id, pods[i].GetInt("vehicle", -1)); Pod(id).Load(pods[i]); }
            SaveNode masts = node["stations"]; for (int i = 0; i < masts.Count; i++) { SaveNode m = masts[i]; if (i >= _masts.Count) { var added = new RoofMast(_ctx, m.GetInt("id"), m.GetEntity("mount"), m.GetVec3("local"), m.GetVec3("fixed")); _masts.Add(added); _stations.Add(added.State); } _masts[i].Load(m); }
            SaveNode feeds = node["cameras"]; for (int i = 0; i < feeds.Count; i++) { TowerFeed f = Feed(feeds[i].GetInt("id")); if (f != null) f.Load(feeds[i]); } for (int i = 0; i < _feeds.Length; i++) _cameras[i] = _feeds[i].State; _hand.Load(node["hand"]);
        }
    }
}
