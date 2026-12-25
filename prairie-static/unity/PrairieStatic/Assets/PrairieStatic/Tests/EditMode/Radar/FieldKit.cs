using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>A pickup with two probe cradles and a roof station, a player beside it, and a relay that can be switched off: what the instrument and photo tests share.</summary>
    public static class FieldKit
    {
        public static readonly EntityRef Player = new EntityRef(EntityKind.Player, 0);
        /// <summary>A good spot for a probe: open ground, a short walk from the truck.</summary>
        public static readonly Vec3 Spot = new Vec3(4f, 0f, 6f);

        public static VehicleState Truck(int id, Vec3 at, float heading = 0f)
        {
            var def = new VehicleDef
            {
                Model = "test_pickup", Mass = 2600f, Length = 6f, Width = 2f, Height = 1.9f,
                Wheels = new[] { new WheelDef { HubLocal = new Vec3(-0.85f, 0.4f, 1.8f), Radius = 0.4f, Width = 0.27f }, new WheelDef { HubLocal = new Vec3(0.85f, 0.4f, 1.8f), Radius = 0.4f, Width = 0.27f }, new WheelDef { HubLocal = new Vec3(-0.85f, 0.4f, -1.8f), Radius = 0.4f, Width = 0.27f }, new WheelDef { HubLocal = new Vec3(0.85f, 0.4f, -1.8f), Radius = 0.4f, Width = 0.27f } },
                Slots = new[]
                {
                    new GearSlotDef { Name = "Probe cradle, left", Local = new Vec3(-0.42f, 0.88f, -2.35f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe" }, new GearSlotDef { Name = "Probe cradle, right", Local = new Vec3(0.42f, 0.88f, -2.35f), HalfExtents = new Vec3(0.34f, 0.24f, 0.34f), Accepts = "probe" },
                    new GearSlotDef { Name = "Roof station", Local = new Vec3(0f, 1.94f, -0.45f), HalfExtents = new Vec3(0.18f, 0.32f, 0.18f), Accepts = "weather_station" }
                }
            };
            var body = MotionState.At(at, Quat.Yaw(heading)); return new VehicleState { Id = id, Def = def, Body = body, PreviousBody = body, Upright = true, SlotItems = new[] { -1, -1, 0 }, Occupants = new[] { -1, -1 }, Wheels = new WheelState[4] };
        }

        public static SimContext World(ulong seed = 3, params string[] gear)
        {
            var ctx = TestWorld.Create(seed); ctx.District.Vehicles = new[] { new VehicleSpawnDef { Id = 1, Model = "test_pickup", PlayerOwned = true, Gear = gear.Length > 0 ? gear : new[] { "probe", "probe", "camera", "anemometer", "weather_station", "radio" } } };
            ((StubVehicles)ctx.Vehicles).List.Add(Truck(1, new Vec3(-6f, 0f, 0f))); ctx.Comms = new Relay(); ((StubCollision)ctx.Collision).Ground = ctx.Ground; return ctx;
        }
        public static InstrumentSystem Instruments(SimContext ctx) { var s = new InstrumentSystem(); s.Init(ctx); ctx.Instruments = s; return s; }
        public static VehicleState Truck(SimContext ctx) => ctx.Vehicles.All[0];
        public static StubWeather Air(SimContext ctx) => (StubWeather)ctx.Weather;
        public static Relay Radio(SimContext ctx) => (Relay)ctx.Comms;

        /// <summary>Takes a probe out of the truck and sets it down.</summary>
        public static ProbeState Deploy(InstrumentSystem s, int probe = 1, Vec3? at = null) { s.PickUp(probe, Player); s.Place(probe, at ?? Spot, 0f, Player); return s.Probes[probe - 1]; }

        /// <summary>Steady wind from the west with gusts of the given strength.</summary>
        public static void Wind(SimContext ctx, float speed, float turbulence = 0f, float pressure = 96000f) => Air(ctx).SampleFunc = (p, h, t) => new AtmosphereSample { Wind = new Vec3(speed, 0f, 0f), Pressure = pressure, Temperature = 28f, Dewpoint = 20f, Density = 1.12f, Turbulence = turbulence };

        public static int AddBox(SimContext ctx, EntityRef owner, Vec3 center, Vec3 half) => ctx.Collision.Add(new ColliderDef { Owner = owner, Shape = ColliderShape.Box, Pose = new Pose3(center, Quat.Identity), HalfExtents = half, Flags = ColliderFlags.Solid | ColliderFlags.BlocksSight | ColliderFlags.BlocksWind, Surface = SurfaceType.WoodFloor });

        public static List<SimEvent> Of(SimContext ctx, SimEventType type) { var l = new List<SimEvent>(); for (int i = 0; i < ctx.Events.Count; i++) if (ctx.Events[i].Type == type) l.Add(ctx.Events[i]); return l; }
        public static string Json(ISimSystem s) { var n = SaveNode.NewObject(); s.Save(n); return n.ToJson(); }

        /// <summary>The volunteer relay, reduced to one number.</summary>
        public sealed class Relay : StubSystem, IComms
        {
            public float Signal = 1f; public Func<Vec3, float> SignalFunc;
            public IReadOnlyList<RadioMessage> Messages { get; } = Array.Empty<RadioMessage>(); public IReadOnlyList<WarningArea> Warnings { get; } = Array.Empty<WarningArea>(); public IReadOnlyList<SpotterReport> Reports { get; } = Array.Empty<SpotterReport>(); public IReadOnlyList<bool> SirensActive { get; } = Array.Empty<bool>();
            public int Submit(SpotterReport report) => 0; public bool IsWarned(Vec2 position, WarningKind atLeast) => false; public void Broadcast(RadioChannel channel, string speaker, string text, int priority, int sourceEvent, string voiceKey = null) { }
            public float RelaySignal(in Vec3 position) => SignalFunc != null ? SignalFunc(position) : Signal;
        }
    }
}
