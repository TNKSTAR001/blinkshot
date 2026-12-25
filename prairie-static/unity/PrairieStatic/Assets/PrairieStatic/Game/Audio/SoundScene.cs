using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>What every part needs to know about this frame, looked up once: where the ears are, what the air does there, what is overhead.</summary>
    internal sealed class SoundScene
    {
        public readonly SoundField Field; public readonly SoundCaptions Captions; public GameContext Game; public SimContext Sim; public SoundBank Bank => Field.Bank;
        public double Time; public float SimDt, RealDt; public bool Frozen, /** Title and outlook pages: the district lives on quietly behind them. */ Backdrop;

        public Vector3 Ear, EarVelocity; public Quaternion Head = Quaternion.identity; public float Ground, Height;
        public AtmosphereSample Air; public Vector3 Wind;
        /// <summary>Horizontal wind with the gusts too small for the simulation added, its mean over the last quarter minute, and the plain resolved speed, m/s.</summary>
        public float Speed, Mean, Resolved;
        public bool InCab; public float CabOpen = 1f, RoomOpen = 1f;
        /// <summary>The building over the listener, or null. Tin: what the rain falls on is sheet metal.</summary>
        public StructureInstance House; public bool Tin; public int Room = -1;
        public SurfaceType Surface; public bool Crop; public float CropStanding;
        /// <summary>The truck that matters: the one the player sits in, else the nearest one close by.</summary>
        public VehicleState Truck; public Vector3 TruckPosition, TruckForward, TruckVelocity; public float TruckDistance; public Quaternion TruckRotation;
        /// <summary>0..1 daylight left for things that sing.</summary>
        public float Daylight = 1f;
        float _flutter, _flutterTo, _slow; bool _first; readonly EarsMemory _memory = new EarsMemory();
        sealed class EarsMemory { public Vector3 Position; public bool Valid; }

        public SoundScene(SoundField field, SoundCaptions captions) { Field = field; Captions = captions; }
        public void Open(GameContext g) { Game = g; Sim = g.Sim; _first = true; _memory.Valid = false; House = null; Truck = null; _slow = 0f; }

        public Vector3 At(in Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        /// <summary>Compass bearing from the ears, degrees.</summary>
        public float Bearing(in Vector3 p) { float b = Mathf.Atan2(p.x - Ear.x, p.z - Ear.z) * Mathf.Rad2Deg; return b < 0f ? b + 360f : b; }
        public float Next() => Bank.Next();
        /// <summary>True with the given chance per second.</summary>
        public bool Chance(float perSecond) => SimDt > 0f && Bank.Next() < perSecond * SimDt;

        public void Look(in FrameInfo f)
        {
            var g = Game; var v = g.View; Time = f.Time; SimDt = f.SimDt; RealDt = f.RealDt; Frozen = f.Paused || f.SimDt <= 0f; Ear = v.Position; Head = v.Rotation;
            // Cutting to another camera is not a journey: no speed, no Doppler.
            Vector3 step = Ear - _memory.Position; EarVelocity = _memory.Valid && SimDt > 0f && step.sqrMagnitude < 25f ? Vector3.Lerp(EarVelocity, step / SimDt, 0.3f) : Vector3.zero; _memory.Position = Ear; _memory.Valid = true;
            Ground = Sim.Terrain != null ? Sim.Terrain.Height(Ear.x, Ear.z) : 0f; Height = Mathf.Max(0.3f, Ear.y - Ground); Air = Sim.Weather.SampleAtmosphere(Conv.S(Ear), Height, Time); Wind = Conv.V(Air.Wind);
            Resolved = new Vector2(Wind.x, Wind.z).magnitude; Flutter(); if (_first) Mean = Resolved; Mean += (Resolved - Mean) * Conv.Follow(SimDt, 14f);
            InCab = v.InsideVehicle; CabOpen = InCab ? Mathf.Clamp01(v.CabOpenness) : 1f;
            if ((_slow -= SimDt) <= 0f || _first) { _slow = 0.25f; Slowly(); }
            RoomOpen = InCab ? 1f : Mathf.Clamp01(1f - v.Shelter); if (House != null && Room >= 0 && Room < House.Rooms.Length) { var r = House.Rooms[Room]; RoomOpen = Mathf.Max(RoomOpen, Mathf.Clamp01((r.OpeningWindward + r.OpeningLeeward) / 7f)); }
            Vehicles(f); _first = false;
        }

        // Unresolved gusts: a wandering share of their spread, two to four changes a second.
        void Flutter()
        {
            if (SimDt > 0f && Bank.Next() < SimDt * 3f) _flutterTo = (Bank.Next() + Bank.Next() + Bank.Next() - 1.5f) * 1.6f; _flutter += (_flutterTo - _flutter) * Conv.Follow(SimDt, 0.22f); Speed = Mathf.Max(0f, Resolved + _flutter * Air.Turbulence);
        }

        void Slowly()
        {
            Field.Air.SetClimate(Air.Temperature, Air.Dewpoint, Air.Pressure); House = null; Room = -1; Tin = false; Vec3 p = Conv.S(Ear);
            if (!InCab && Sim.Structures != null && Sim.Structures.IsSheltered(p, out int structure, out int room)) { House = Sim.Structures.Get(structure); Room = room; Tin = House != null && IsTin(House); }
            Surface = Sim.Terrain != null ? Sim.Terrain.Surface(Ear.x, Ear.z) : SurfaceType.Grass; Crop = false; CropStanding = 0f; var field = Sim.Crops?.FieldAt(Ear.x, Ear.z);
            if (field != null && (field.Crop == CropType.WinterWheat || field.Crop == CropType.Milo) && Surface != SurfaceType.Asphalt && Surface != SurfaceType.Gravel) { Crop = true; CropStanding = Standing(Ear.x, Ear.z); }
            else if (Sim.Crops != null) { CropStanding = Beside(); Crop = CropStanding > 0.05f; }
            if (Sim.District != null && Sim.Scenario != null) { SolarPosition.Compute(Sim.District, Sim.Clock, out _, out float up); Daylight = Mathf.Clamp01((up * Mathf.Rad2Deg + 5f) / 9f) * (1f - 0.55f * Sim.Weather.CloudShade(Ear.x, Ear.z, Time)); }
        }
        /// <summary>Roads run between fields: standing crop a few steps to either side is what one hears there.</summary>
        float Beside()
        {
            float best = 0f; for (int i = 0; i < 4; i++)
            {
                float x = Ear.x + (i == 0 ? 14f : i == 1 ? -14f : 0f), z = Ear.z + (i == 2 ? 14f : i == 3 ? -14f : 0f); var f = Sim.Crops.FieldAt(x, z);
                if (f != null && (f.Crop == CropType.WinterWheat || f.Crop == CropType.Milo)) best = Mathf.Max(best, 0.55f * Standing(x, z));
            }
            return best;
        }
        float Standing(float x, float z) { var m = Sim.Crops.Map; if (m == null || !m.ToCell(x, z, out int cx, out int cz)) return 1f; int i = (cz * m.Width + cx) * 4; return 1f - Math.Max(m.Data[i], Math.Max(m.Data[i + 2], m.Data[i + 3])) / 255f; }

        internal static bool IsTin(StructureInstance s) { string id = s.Archetype?.Id ?? ""; return id.StartsWith("postframe", StringComparison.Ordinal) || id == "relay_station" || id == "diner" || id.StartsWith("grain", StringComparison.Ordinal); }

        void Vehicles(in FrameInfo f)
        {
            Truck = null; TruckDistance = float.MaxValue; var all = Sim.Vehicles?.All; if (all == null) return; int mine = Sim.Player != null && Sim.Player.State.Mode != PlayerMode.OnFoot ? Sim.Player.State.Vehicle : -1;
            for (int i = 0; i < all.Count; i++)
            {
                var v = all[i]; var pose = Conv.Between(v.PreviousBody, v.Body, f.Alpha); Vector3 p = Conv.V(pose.Position); float d = Vector3.Distance(p, Ear); if (v.Id == mine && InCab) d = 0f; if (d >= TruckDistance || d > 220f) continue;
                Truck = v; TruckDistance = d; TruckPosition = p; TruckRotation = Conv.Q(pose.Rotation); TruckVelocity = Conv.V(v.Body.Velocity);
            }
            if (Truck != null) { TruckForward = TruckRotation * Vector3.forward; TruckDistance = Vector3.Distance(TruckPosition, Ear); }
        }
        public Vector3 OnTruck(in Vec3 local) => TruckPosition + TruckRotation * new Vector3(local.X, local.Y, local.Z);
        public Vector3 OnTruck(float x, float y, float z) => TruckPosition + TruckRotation * new Vector3(x, y, z);

        public Ears Ears() => new Ears { Position = Ear, Inverse = Quaternion.Inverse(Head), Height = Height, Wind = Wind, Cab = CabOpen, Room = RoomOpen, Structure = House?.Id ?? -1 };
    }
}
