using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim.Tests
{
    /// <summary>Crops for fire tests: fields given by a function, a record of what was marked burnt, trees that remember being damaged.</summary>
    sealed class FieldCrops : StubSystem, ICrops
    {
        public Func<float, float, FieldDef> Fields; public readonly List<Vec3> Burns = new List<Vec3>(); public readonly List<TreeState> TreeList = new List<TreeState>(); public readonly List<int> Burned = new List<int>();
        public GroundDamageMap Map { get; } = new GroundDamageMap(new Rect2(-1024, -1024, 1024, 1024), 512, 512); public IReadOnlyList<TreeState> Trees => TreeList; public IReadOnlyList<FenceState> Fences { get; } = Array.Empty<FenceState>();
        public FieldDef FieldAt(float x, float z) => Fields?.Invoke(x, z);
        public void MarkBurned(float x, float z, float radius, float amount) => Burns.Add(new Vec3(x, amount, z));
        public void Flatten(in Vec3 position, float radius, float amount, float heading) { }
        public void DamageTree(int tree, TreeDamage damage, float heading, EntityRef source, CauseKind cause, int causeEvent) { if (damage == TreeDamage.Burned) Burned.Add(tree); }
    }

    /// <summary>
    /// A flat square of open country with a fire system in it. Wind is given by where it blows from in compass degrees. Air defaults to a dry
    /// afternoon (32 C, dew point 2 C, dead grass at about 5 % moisture).
    /// </summary>
    sealed class FireWorld
    {
        public readonly SimContext Ctx; public readonly FireSystem Fire = new FireSystem(); public readonly StubWeather Weather; public readonly StubGround Ground; public readonly FieldCrops Crops = new FieldCrops(); public readonly StubStructures Structures; public readonly FlatTerrain Land; public readonly StubRoads Roads;
        public EventLog Log => (EventLog)Ctx.Events;

        public FireWorld(float windSpeed = 6f, float windFrom = 180f, ulong seed = 1, float temperature = 32f, float dewpoint = 2f)
        {
            Ctx = TestWorld.Create(seed); Weather = (StubWeather)Ctx.Weather; Ground = (StubGround)Ctx.Ground; Structures = (StubStructures)Ctx.Structures; Land = (FlatTerrain)Ctx.Terrain; Roads = (StubRoads)Ctx.Roads; Ctx.Crops = Crops; Ctx.Fire = Fire;
            Weather.Temperature = temperature; Weather.Dewpoint = dewpoint; Wind(windSpeed, windFrom); Fire.Init(Ctx);
        }
        public void Wind(float speed, float from) { Vec2 w = MathX.WindVector(from, speed); Weather.Wind = new Vec3(w.X, 0f, w.Y); }
        public void Run(double seconds, Action eachTick = null) => TestWorld.Run(Ctx, seconds, eachTick, Fire);
        /// <summary>A spark hot enough to light any dry grass, with an event to hang the story on.</summary>
        public IgnitionOutcome Spark(float x, float z, float energy = 2f) => Fire.TryIgnite(EntityRef.None, new Vec3(x, 0f, z), energy, CauseKind.ElectricalFault, new EntityRef(EntityKind.PowerSpan, 1), 0);

        public static bool Alight(in FireNode n) => n.State == BurnState.Smoldering || n.State == BurnState.Flaming || n.State == BurnState.Decaying;
        public int Count(BurnState state) { int k = 0; foreach (FireNode n in Fire.Nodes) if (n.State == state) k++; return k; }
        /// <summary>Furthest flame from the origin along a compass bearing, m.</summary>
        public float Reach(float bearing) { Vec2 d = MathX.FromBearing(bearing * MathX.Deg2Rad); float best = 0f; foreach (FireNode n in Fire.Nodes) if (Alight(n)) best = MathF.Max(best, Vec2.Dot(n.Position.XZ, d)); return best; }
        public List<SimEvent> Events(SimEventType type) { var r = new List<SimEvent>(); for (int i = 0; i < Log.Count; i++) if (Log[i].Type == type) r.Add(Log[i]); return r; }

        /// <summary>One crop everywhere, optionally with a strip of something else.</summary>
        public void Plant(CropType crop, float moisture, float height = 0f) { var f = new FieldDef { Id = 1, Area = new Rect2(-5000, -5000, 5000, 5000), Crop = crop, Moisture = moisture, Height = height }; Crops.Fields = (x, z) => f; }
        public StructureInstance AddHouse(StructureInstance s) { Structures.List.Add(s); return s; }
    }
}
