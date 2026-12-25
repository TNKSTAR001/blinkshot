using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// One vehicle on screen: its model, the joints that move, and the helpers that each look after one thing. Built once from the state, posed every frame from the last two ticks, and never remembers anything
    /// that would be missing after loading a save.
    /// </summary>
    internal sealed class VehicleRig
    {
        public readonly VehicleState State; public readonly ModelInstance Model; public readonly bool StandIn; public readonly Transform Node;
        public readonly VehicleMotion Motion = new VehicleMotion(); public readonly VehicleMaterials Materials; public readonly VehicleJoint[] Parts = new VehicleJoint[(int)VehiclePart.Count];
        public VehicleWheels Wheels; public VehicleHinges Hinges; public VehiclePanes Panes; public VehicleDents Dents; public VehicleSurface Surface; public VehicleLamps Lamps; public CockpitLife Cab; public CockpitSwing Swing; public MirrorSet Mirrors;
        readonly Dictionary<string, VehicleJoint> _joints = new Dictionary<string, VehicleJoint>(StringComparer.Ordinal); readonly uint _seed;
        Renderer[] _hiddenFromSeat = Array.Empty<Renderer>(), _small = Array.Empty<Renderer>(), _shadowOnly = Array.Empty<Renderer>(); bool _seated, _far; Spring1 _shake, _heave; double _crank; bool _ran, _ranKnown; int _lod = -1; public float Distance;

        /// <summary>Cannot be seen from any seat with the body in the way, and what of it still has to throw its shadow.</summary>
        static readonly string[] Under = { "engine", "engine_bay", "radiator", "electrics", "steering", "transmission", "exhaust", "fuel_tank", "driveshafts", "axle_rear", "susp_fl", "susp_fr", "hub_fl", "hub_fr", "spare", "recovery_strap", "grille", "headlamp_l", "headlamp_r", "bumper_f", "bumper_r", "taillamp_l", "taillamp_r", "license_plate", "steps", "lens_brake_high" };
        static readonly string[] Shadows = { "wheel_fl", "wheel_fr", "wheel_rl", "wheel_rr", "frame" };
        static readonly string[] Small = { "needle_rpm", "needle_speed", "needle_fuel", "needle_oil", "needle_temp", "needle_volts", "lens_cluster", "screen_radio", "radio_handset", "radio_cb", "cup", "log_book", "road_map", "floor_mats", "lens_dome", "camera_bag", "console_lid", "engine", "engine_bay", "radiator", "electrics", "transmission", "exhaust", "steering", "driveshafts" };

        public VehicleRig(VehicleState state, GameContext g)
        {
            State = state; _seed = Mix((uint)state.Id * 2654435761u ^ Text(state.Def.Model)); string name = "vehicle_" + state.Def.Model; ModelAsset asset = VehicleStandIn.Prefer(state.Def.Model) ? null : g.Models.Load(name); StandIn = asset == null; if (StandIn) asset = VehicleStandIn.For(state.Def);
            Model = g.Models.Place(asset, g.Root); Model.Root.name = name + " " + state.Id; Node = Model.Root.transform; Materials = new VehicleMaterials(Model, g.Materials, state.Livery);
            for (int i = 0; i < Parts.Length; i++) Parts[i] = Joint(VehicleParts.Of((VehiclePart)i));
        }

        /// <summary>Everything beyond the bare model, one step per call so that loading keeps moving. Returns false when done.</summary>
        public bool Finish(GameContext g, int step)
        {
            switch (step)
            {
                case 0: Lamps = new VehicleLamps(this); return true; case 1: Wheels = new VehicleWheels(this); return true; case 2: Hinges = new VehicleHinges(this); Surface = new VehicleSurface(this); return true; case 3: Panes = new VehiclePanes(this); return true;
                case 4: Mirrors = new MirrorSet(this, g); return true; case 5: Swing = new CockpitSwing(this, g); Cab = new CockpitLife(this, g); return true; case 6: Dents = new VehicleDents(this); return true;
                default: Surface.Collect(Materials); _hiddenFromSeat = Find(Under); _shadowOnly = Find(Shadows); _small = Find(Small); return false;
            }
        }
        Renderer[] Find(string[] names) { var l = new List<Renderer>(); foreach (string n in names) { VehicleJoint j = Joint(n); if (j != null) l.AddRange(j.Node.GetComponentsInChildren<Renderer>(true)); } return l.ToArray(); }

        /// <summary>A moving node by name, or null when this model has none. Every caller gets the same one.</summary>
        public VehicleJoint Joint(params string[] names)
        {
            for (int i = 0; i < names.Length; i++) { if (!_joints.TryGetValue(names[i], out VehicleJoint j)) { j = VehicleJoint.Find(Model, names[i]); _joints[names[i]] = j; } if (j != null) return j; } return null;
        }

        /// <summary>The mesh of a joint at its finest detail level: the node's own, or that of its _LOD0 child.</summary>
        public static MeshRenderer Main(VehicleJoint j)
        {
            if (j == null) return null; Transform t = j.Node; var r = t.GetComponent<MeshRenderer>(); if (r != null) return r; string name = t.name; for (int i = 0; i < t.childCount; i++) { Transform c = t.GetChild(i); if (c.name == name + "_LOD0") return c.GetComponent<MeshRenderer>(); }
            return t.GetComponentInChildren<MeshRenderer>(true);
        }

        /// <summary>0..1, always the same for this vehicle and number.</summary>
        public float Hash(int n) => (Mix(_seed + (uint)n * 0x9E3779B9u) & 0xFFFFFF) / 16777216f;
        static uint Mix(uint h) { unchecked { h ^= h >> 16; h *= 0x85EBCA6Bu; h ^= h >> 13; h *= 0xC2B2AE35u; return h ^ h >> 16; } }
        static uint Text(string s) { uint h = 2166136261u; foreach (char c in s) h = (h ^ c) * 16777619u; return h; }

        public void Frame(GameContext g, in FrameInfo f, bool mine, bool seated)
        {
            Motion.Advance(State, in f); Pose(in f); Distance = Vector3.Distance(g.View.Position, Motion.Position); Detail(g, seated); if (Distance > 1600f) return;
            if (Distance < 320f) { Wheels.Frame(this, in f, Distance); Hinges.Frame(this, in f); Panes.Frame(this); }
            Surface.Frame(this, g, in f); Lamps.Frame(this, g, in f, Distance, mine); if (Distance < 45f || mine) { Swing.Frame(this, g, in f, seated); Cab.Frame(this, g, in f, seated); Mirrors.Frame(this, g, in f, seated); }
        }

        /// <summary>The body, with the shiver of its engine: hardly there at idle, a good rock when it catches or dies.</summary>
        void Pose(in FrameInfo f)
        {
            Vector3 p = Motion.Position; Quaternion q = Motion.Rotation; float dt = f.SimDt; bool runs = State.EngineRunning; if (!_ranKnown || Motion.Jumped) { _ranKnown = true; _ran = runs; _shake = default; _heave = default; }
            if (runs != _ran) { _ran = runs; _shake.Velocity += runs ? 0.30f : -0.42f; _heave.Velocity += runs ? 0.018f : -0.030f; }
            if (dt > 0f) { bool cranking = !runs && State.EngineRpm > 40f; _crank += Mathf.Max(0f, Motion.EngineRpm) / 60f * dt; if (cranking) _shake.Velocity += Mathf.Sin((float)(_crank * 2.0 * Math.PI % (2.0 * Math.PI))) * 1.2f * dt; _shake.Step(0f, 34f, 0.16f, dt); _heave.Step(0f, 40f, 0.22f, dt); }
            float idle = runs ? Mathf.Clamp01((State.Def.IdleRpm * 2.1f - Motion.EngineRpm) / State.Def.IdleRpm) * (0.6f + 0.4f * SimNoise.Time1(f.Time * 3.1, 17u)) : 0f, wave = idle * SimNoise.Time1(_crank, 23u);
            Shake = _shake.Value * 0.5f + wave * 0.00065f; Tremble = idle * 0.6f + Mathf.Clamp01(Motion.EngineRpm / 5000f) * 0.35f * (runs ? 1f : 0f); Node.SetPositionAndRotation(p + q * new Vector3(0f, _heave.Value + wave * 0.0002f, 0f), q * Quaternion.Euler(0f, 0f, Shake * Mathf.Rad2Deg));
        }
        /// <summary>Roll the engine gives the body now, rad, and how strongly everything light on it trembles, 0..1.</summary>
        public float Shake, Tremble;

        void Detail(GameContext g, bool seated)
        {
            float d = Distance, k = g.Quality.Level >= QualityLevel.High ? 1f : 0.7f; int lod = seated ? 0 : d < 24f * k ? 0 : d < 85f * k ? 1 : d < 260f * k ? 2 : 3; if (lod != _lod) { if (_lod < 0 || Mathf.Abs(d - Limit(_lod, lod, k)) > 1.5f) { _lod = lod; Model.SetLod(lod); } }
            bool show = d < 2600f; if (Model.Root.activeSelf != show) Model.SetVisible(show);
            if (seated != _seated)
            {
                _seated = seated; for (int i = 0; i < _hiddenFromSeat.Length; i++) _hiddenFromSeat[i].forceRenderingOff = seated; for (int i = 0; i < _shadowOnly.Length; i++) _shadowOnly[i].shadowCastingMode = seated ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
            }
            bool far = !seated && d > 16f * k; if (far != _far) { _far = far; for (int i = 0; i < _small.Length; i++) _small[i].forceRenderingOff = far; }
        }
        static float Limit(int a, int b, float k) => (Mathf.Min(a, b) == 0 ? 24f : Mathf.Min(a, b) == 1 ? 85f : 260f) * k;

        public void Destroy() { Dents?.Destroy(); Swing?.Destroy(); Cab?.Destroy(); Mirrors?.Destroy(); Materials.Destroy(); Model.Destroy(); }
    }
}
