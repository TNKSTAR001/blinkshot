using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using PrairieStatic.Game.App;
using PrairieStatic.Game.Platform;
using PrairieStatic.Game.Rendering;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Tests.App
{
    /// <summary>
    /// A world small enough to reason about: a walker that integrates its commands, a random stream, an event every half second, a mission that moves through its phases. While a tick runs, Busy is set
    /// and the two halves of Pair disagree, so anyone who looks at the wrong moment can prove it.
    /// </summary>
    public sealed class ToyWorld : IWorld
    {
        public readonly SimContext Ctx = new SimContext(); public readonly ToyMission Mission = new ToyMission(); public readonly ToyPlayer Player = new ToyPlayer(); public readonly EventLog Log = new EventLog(); readonly SimRandom _rng;
        public volatile bool Busy; public int PairA, PairB; public Thread TickedOn; public int SpinMicroseconds; public int FailAt = -1; public double Wander; public readonly List<PlayerCommand> Commands = new List<PlayerCommand>(); public readonly List<PlayerAction> Actions = new List<PlayerAction>();

        public ToyWorld(ScenarioDef def) { Ctx.Scenario = def; Ctx.District = new DistrictDef { Id = "toy", Name = "Toy" }; Ctx.Events = Log; Ctx.Mission = Mission; Ctx.Player = Player; _rng = Ctx.Rng("toy"); }
        public SimContext Context => Ctx; public string Id { get; private set; } = "toy-" + System.Threading.Interlocked.Increment(ref _made); static int _made;

        public void Tick(in PlayerCommand command)
        {
            Busy = true; TickedOn = Thread.CurrentThread; PairA++; if (SpinMicroseconds > 0) { long until = Stopwatch.GetTimestamp() + SpinMicroseconds * Stopwatch.Frequency / 1000000L; while (Stopwatch.GetTimestamp() < until) { } }
            Ctx.Tick++; Ctx.Time = Ctx.Tick / (double)SimConstants.TickRate; Log.CurrentTick = Ctx.Tick; Log.CurrentTime = Ctx.Time; Ctx.Command = command; Commands.Add(command); if (command.Action != PlayerAction.None) Actions.Add(command.Action);
            if (Ctx.Tick == FailAt) throw new InvalidOperationException("the toy broke");
            Wander += (_rng.Next01() - 0.5) * 0.1; PlayerState p = Player.State; p.PreviousPosition = p.Position; p.Position += new Vec3(command.Move.X * 0.05f + command.Drive.Steer * 0.01f, 0f, command.Move.Y * 0.05f + command.Drive.Throttle * 0.1f + (float)Wander * 0.001f); p.ViewYaw = command.ViewYaw; p.ViewPitch = command.ViewPitch;
            if (Ctx.Tick % 30 == 0) Log.Add(new SimEvent { Type = SimEventType.LightningFlash, Subject = new EntityRef(EntityKind.Lightning, Ctx.Tick), Value0 = (float)Wander, Position = p.Position });
            if (command.Action == PlayerAction.EndChase) Mission.Finish(Ctx, true); Mission.Tick(Ctx); PairB++; Busy = false;
        }

        public SaveNode Save()
        {
            if (Busy) throw new InvalidOperationException("saved in the middle of a tick"); SaveNode n = SaveNode.NewObject(); n.Set("toy", 1).Set("scenario", Ctx.Scenario.Id).Set("seed", Ctx.Scenario.Seed).Set("mission", Ctx.Scenario.MissionId).Set("tick", Ctx.Tick).Set("wander", Wander).Set("rng", _rng).Set("position", Player.State.Position).Set("yaw", Player.State.ViewYaw).Set("phase", (int)Mission.Phase).Set("length", Mission.Length);
            SaveNode e = n.Array_("events"); for (int i = 0; i < Log.Count; i++) { SimEvent x = Log[i]; e.AddObject().Set("tick", x.Tick).Set("value", x.Value0).Set("at", x.Position); } return n;
        }
        public static ToyWorld Load(SaveNode n)
        {
            if (n.GetInt("toy") != 1) throw new FormatException("not a toy"); var w = new ToyWorld(new ScenarioDef { Id = n.GetString("scenario"), Title = "Toy " + n.GetString("scenario"), Seed = n.GetULong("seed"), MissionId = n.GetString("mission"), StartClock = 66000, MaxDuration = 30 }); w.Ctx.Tick = n.GetInt("tick"); w.Ctx.Time = w.Ctx.Tick / (double)SimConstants.TickRate; w.Wander = n.GetDouble("wander"); n.GetRandom("rng", w._rng);
            w.Player.State.Position = w.Player.State.PreviousPosition = n.GetVec3("position"); w.Player.State.ViewYaw = n.GetFloat("yaw"); w.Mission.Phase = (MissionPhase)n.GetInt("phase"); w.Mission.Length = n.GetInt("length", 600); for (int i = 0; i < n["events"].Count; i++) { SaveNode e = n["events"][i]; w.Log.CurrentTick = e.GetInt("tick"); w.Log.CurrentTime = w.Log.CurrentTick / (double)SimConstants.TickRate; w.Log.Add(new SimEvent { Type = SimEventType.LightningFlash, Subject = new EntityRef(EntityKind.Lightning, w.Log.CurrentTick), Value0 = e.GetFloat("value"), Position = e.GetVec3("at") }); } return w;
        }
        public void Costs(List<SystemCost> into) => into.Add(new SystemCost { Name = "toy", Milliseconds = 0.01f });
    }

    public sealed class ToyMission : IMission
    {
        /// <summary>Ticks until the chase is over; phases change at quarters.</summary>
        public int Length = 600;
        public string Name => "Mission"; public void Init(SimContext ctx) { } public void Tick(double time, float dt) { } public void Save(SaveNode node) { } public void Load(SaveNode node) { }
        public MissionPhase Phase { get; set; } public IReadOnlyList<ObjectiveState> Objectives { get; } = Array.Empty<ObjectiveState>(); public IReadOnlyList<DecisionOption> Decisions { get; } = Array.Empty<DecisionOption>(); public string DecisionMade => null; public ChaseResult Result { get; private set; } public string Guidance => "";
        public void Tick(SimContext c) { if (c.Scenario.MissionId == null || Phase == MissionPhase.Complete) return; int t = c.Tick; Phase = t >= Length ? MissionPhase.Complete : t >= Length * 3 / 4 ? MissionPhase.Resolve : t >= Length / 2 ? MissionPhase.Observe : t >= Length / 4 ? MissionPhase.Deploy : MissionPhase.Travel; if (Phase == MissionPhase.Complete) Finish(c, false); }
        public void Finish(SimContext c, bool aborted) { if (Result != null) return; Phase = MissionPhase.Complete; Result = new ChaseResult { ScenarioId = c.Scenario.Id, Seed = c.Scenario.Seed, Duration = c.Time, Total = 100f, Aborted = aborted, Id = c.Scenario.Id + "-" + c.Scenario.Seed + "-" + c.Tick }; }
    }

    public sealed class ToyPlayer : IPlayer
    {
        public string Name => "Player"; public void Init(SimContext ctx) { } public void Tick(double time, float dt) { } public void Save(SaveNode node) { } public void Load(SaveNode node) { }
        public PlayerState State { get; } = new PlayerState { Mode = PlayerMode.OnFoot }; public Vec3 EyePosition => State.Position + new Vec3(0f, State.EyeHeight, 0f); public void Teleport(in Vec3 position, float yaw) => State.Position = State.PreviousPosition = position; public void SetAppearance(string characterId, string outfitId) { }
    }

    public sealed class ToySource : IWorldSource
    {
        public readonly List<ToyWorld> Made = new List<ToyWorld>(); public int MakeMilliseconds, Length = 600, SpinMicroseconds, FailAt = -1; public int Alive; public int MostAtOnce;
        public string DefaultScenario => "home";
        public ScenarioDef Scenario(string id) => id == "unknown" ? null : new ScenarioDef { Id = id, Title = "Toy " + id, Seed = 7, MissionId = id == "lab" ? null : "toy", StartClock = 66000, MaxDuration = 30 };
        public IWorld Create(ScenarioDef scenario) => Made_(() => new ToyWorld(scenario)); public IWorld Load(SaveNode save) => Made_(() => ToyWorld.Load(save));
        ToyWorld Made_(Func<ToyWorld> make)
        {
            int now = Interlocked.Increment(ref Alive); if (now > MostAtOnce) MostAtOnce = now; if (MakeMilliseconds > 0) Thread.Sleep(MakeMilliseconds);
            try { ToyWorld w = make(); w.Mission.Length = Length; w.SpinMicroseconds = SpinMicroseconds; w.FailAt = FailAt; lock (Made) Made.Add(w); return w; } finally { Interlocked.Decrement(ref Alive); }
        }
        public ToyWorld Last { get { lock (Made) return Made.Count == 0 ? null : Made[Made.Count - 1]; } }
    }

    /// <summary>Writes down everything that happens to it and complains when the world is looked at while a tick runs.</summary>
    public class SpyView : IGameView
    {
        public readonly string Label; readonly int _order; public readonly List<string> Diary; public int BuildSteps = 3; public float BuildMilliseconds; public int Frames, Events, Built, TornDown, Torn; public FrameInfo LastFrame; public bool ThrowInFrame, ThrowInBuild; public Transform Child; protected GameContext G;
        public SpyView(string label, int order, List<string> diary = null) { Label = label; _order = order; Diary = diary ?? new List<string>(); }
        public string Name => Label; public int Order => _order;
        public virtual IEnumerator<float> Build(GameContext g)
        {
            G = g; Built++; Diary.Add(Label + " build"); if (g.Root != null) { Child = new GameObject(Label).transform; Child.SetParent(g.Root, false); }
            for (int i = 0; i < BuildSteps; i++) { Look(); if (BuildMilliseconds > 0) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalMilliseconds < BuildMilliseconds) { } } if (ThrowInBuild) throw new InvalidOperationException(Label + " cannot be built"); yield return (i + 1f) / BuildSteps; }
        }
        public void OnEvent(in SimEvent e) { Events++; Look(); Diary.Add(Label + " " + e.Type + "@" + e.Tick); }
        public virtual void Frame(in FrameInfo f) { Frames++; LastFrame = f; Look(); if (ThrowInFrame) throw new InvalidOperationException(Label + " cannot draw"); }
        public void Teardown() { TornDown++; Diary.Add(Label + " teardown"); G = null; }
        /// <summary>A few looks at both halves of the pair with time in between: a running tick would be caught.</summary>
        protected void Look()
        {
            if (G == null || G.Sim == null || !(ToyOf(G.Sim) is ToyWorld w)) return; for (int i = 0; i < 40; i++) { if (w.Busy || w.PairA != w.PairB) { Torn++; return; } Thread.SpinWait(5); }
        }
        public static readonly Dictionary<SimContext, ToyWorld> Worlds = new Dictionary<SimContext, ToyWorld>();
        static ToyWorld ToyOf(SimContext c) { lock (Worlds) return Worlds.TryGetValue(c, out ToyWorld w) ? w : null; }
        public static void Know(ToySource s) { lock (Worlds) lock (s.Made) foreach (ToyWorld w in s.Made) Worlds[w.Ctx] = w; }
    }

    public sealed class SpyPage : SpyView, IPersistentView
    {
        public int Starts, Ends; public SpyPage(string label, int order, List<string> diary = null) : base(label, order, diary) { }
        public void SessionChanged(GameContext g) { if (g.Sim != null) Starts++; else Ends++; Diary.Add(Label + (g.Sim != null ? " start" : " end")); }
    }

    public sealed class HandInput : IPlatformInput
    {
        public IReadOnlyList<TouchPoint> Touches { get; } = new List<TouchPoint>(); public Vector2 MoveStick { get; set; } public Vector2 LookStick { get; set; } public float SteerAxis { get; set; } public float ThrottleAxis { get; set; } public float BrakeAxis { get; set; } public PadButtons Held { get; set; } public PadButtons Pressed { get; set; }
        public bool UsingPad { get; set; } public float TiltRoll { get; set; } public bool HasTilt { get; set; } public void Update() { }
    }

    /// <summary>Says "forward" for ever, or whatever the tick number makes of it. Knows nothing but the world.</summary>
    public sealed class ToyPilot : IPilot
    {
        public int Seen; public void Next(SimContext world, out PlayerCommand c) { int t = world.Tick; Seen++; c = default; c.Move = new Vec2(MathF.Sin(t * 0.07f), MathF.Cos(t * 0.013f)); c.ViewYaw = t * 0.01f; c.Drive.Steer = MathF.Sin(t * 0.31f); c.Drive.Throttle = t % 7 == 0 ? 1f : 0.3f; if (t % 101 == 5) c.Action = PlayerAction.Interact; }
        public void Save(SaveNode node) => node.Set("seen", Seen); public void Load(SaveNode node) => Seen = node.GetInt("seen");
    }

    /// <summary>Holds a running game with fakes and feeds it frames. Dispose tears it down and fails if anything stayed behind.</summary>
    public sealed class Rig : IDisposable
    {
        public readonly ToySource Worlds = new ToySource(); public readonly MemorySaves Saves; public readonly List<string> Diary = new List<string>(); public readonly List<SpyView> Spies = new List<SpyView>(); public SpyPage Page; public readonly HandInput Input = new HandInput(); public GameApp App; public GameObject Root; readonly IPlatformInput _before;
        public LaunchOptions Launch = new LaunchOptions { Worker = false }; public Action<ViewCatalog> Views; public Func<string, IPilot> Pilots = d => new ToyPilot(); public Action<SpyView> Prepare; public ISnapshotShelf Shelf; public float Dt = 1f / 60f; public bool Renders;

        public Rig(MemorySaves saves = null) { Saves = saves ?? new MemorySaves(); _before = PlatformServices.Input; PlatformServices.Input = Input; Views = c => { c.Session("alpha", () => Spy("alpha", -10)); c.Session("beta", () => Spy("beta", 40)); c.Always("page", () => Page = Page ?? new SpyPage("page", 110, Diary)); }; }
        SpyView Spy(string label, int order) { var s = new SpyView(label, order, Diary); Prepare?.Invoke(s); Spies.Add(s); return s; }
        public Rig Start() { AppSetup.Next = new AppSetup { Launch = Launch, Worlds = Worlds, Saves = Saves, Views = Views, Pilots = Pilots, Snapshots = Shelf }; Root = new GameObject("Rig"); App = Root.AddComponent<GameApp>(); return this; }

        /// <summary>What a host does in a frame, without a real screen: scripts, then the passes get ready, which is when the world may be given away.</summary>
        public void Frame(int count = 1)
        {
            for (int i = 0; i < count; i++) { GameApp.BeginFrame(); SpyView.Know(Worlds); App.Step(Dt); if (!Renders) continue; IReadOnlyList<IFramePass> all = FramePasses.All; for (int k = 0; k < all.Count; k++) all[k].Prepare(App.Context.Camera, 64, 32); }
        }
        public void Until(Func<bool> done, int frames = 4000) { for (int i = 0; i < frames; i++) { if (done()) return; Frame(); if (App.Session == null || App.State == FlowState.Outlook) Thread.Sleep(1); } throw new TimeoutException("Still " + App.State + " after " + frames + " frames"); }
        public void Until(FlowState s, int frames = 4000) => Until(() => App.State == s && (s != FlowState.Title && s != FlowState.Chase || App.Session != null && App.Session.Announced), frames);
        /// <summary>From start-up to the first moment of a chase.</summary>
        public void Play(string scenario = "home", ulong? seed = null) { if (App == null) Start(); Until(FlowState.Title); App.ShowOutlook(scenario, seed, null); Until(() => App.State == FlowState.Outlook && App.Context.Outlook != null); App.StartChase(); Until(FlowState.Chase); }
        public ToyWorld World => Worlds.Last; public int Torn { get { int n = Page != null ? Page.Torn : 0; foreach (SpyView s in Spies) n += s.Torn; return n; } }
        public void Dispose() { if (Root != null) { GameApp.BeginFrame(); UnityEngine.Object.DestroyImmediate(Root); Root = null; } PlatformServices.Input = _before; lock (SpyView.Worlds) SpyView.Worlds.Clear(); }
    }
}
