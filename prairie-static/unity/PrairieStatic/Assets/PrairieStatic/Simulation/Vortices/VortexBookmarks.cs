using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>One vortex of a bookmark and when it begins.</summary>
    public sealed class VortexBookmarkStep
    {
        /// <summary>Seconds after the bookmark starts.</summary>
        public double At { get; }
        /// <summary>Earlier step this vortex belongs to, or -1. With a parent, Spawn.Position is the offset from the parent's foot at that moment, m.</summary>
        public int Parent { get; }
        public VortexSpawn Spawn { get; }
        public VortexBookmarkStep(double at, int parent, VortexSpawn spawn) { At = at; Parent = parent; Spawn = spawn; }
    }

    /// <summary>
    /// A reproducible case of one phenomenon: what starts where, and the moment worth looking at. Seeds and starting conditions are
    /// fixed; everything that follows is simulated, so a bookmark shows what the model does and not a recording of it.
    /// </summary>
    public sealed class VortexBookmark
    {
        public string Key { get; }
        public string Title { get; }
        /// <summary>What to look for, in a sentence.</summary>
        public string Note { get; }
        /// <summary>The kind of vortex this case is about.</summary>
        public VortexKind Kind { get; }
        /// <summary>Random seed of the vortex the case is about.</summary>
        public uint Seed { get; }
        /// <summary>ScenarioOptions.TornadoProfile that makes the same phenomenon likely in a full chase, where the storm decides.</summary>
        public string Profile { get; }
        /// <summary>Where the main vortex begins, m.</summary>
        public Vec2 Start { get; }
        /// <summary>Seconds after the start at which the phenomenon is best seen, and how long the case runs.</summary>
        public double Time { get; }
        public double Duration { get; }
        public IReadOnlyList<VortexBookmarkStep> Steps { get; }

        internal VortexBookmark(string key, string title, VortexKind kind, string profile, double time, double duration, string note, params VortexBookmarkStep[] steps)
        {
            Key = key; Title = title; Kind = kind; Profile = profile; Time = time; Duration = duration; Note = note; Steps = Array.AsReadOnly(steps); Start = steps[0].Spawn.Position; uint seed = steps[0].Spawn.Seed;
            for (int i = 0; i < steps.Length; i++) if (steps[i].Spawn.Kind == kind) { seed = steps[i].Spawn.Seed; break; } Seed = seed;
        }
    }

    /// <summary>
    /// The set of cases that Chase Review, Free Chase and the tests load by key. Subvortices are not started by hand: the
    /// multiple-vortex case only sets a wide, strongly swirling parent and they form in it by themselves.
    /// </summary>
    public static class VortexBookmarks
    {
        public const string MultipleVortex = "multiple-vortex", Satellite = "satellite", HorizontalTube = "horizontal-tube", CondensationGap = "condensation-gap", ElevatedFunnel = "elevated-funnel",
            WeakWedge = "weak-wedge", ViolentDrillBit = "violent-drill-bit", RopeOut = "rope-out", Handover = "old-rope-new-circulation";

        public static IReadOnlyList<VortexBookmark> All { get; } = Array.AsReadOnly(new[]
        {
            new VortexBookmark(MultipleVortex, "Multiple-vortex tornado", VortexKind.Subvortex, "multiple-vortex", 190, 420,
                "Suction vortices form on the wall of a wide core, circle it at different speeds, pair up, merge and vanish. Damage comes in curved streaks.",
                First(4101, 66f, 200f, 420f, 0.60f, -2300f, 250f, 12f, 3.2f, swirl: 2.1f)),
            new VortexBookmark(Satellite, "Satellite tornado", VortexKind.Satellite, "satellite", 178, 480,
                "A second, narrow tornado arcs round the south side of the main one and leaves its own damage path.",
                First(4202, 72f, 85f, 480f, 0.62f, -2300f, 250f, 12f, 3.2f), Beside(95, VortexKind.Satellite, 4203, 44f, 26f, 200f, 0.78f, 260f, -760f)),
            new VortexBookmark(HorizontalTube, "Horizontal vortex tubes", VortexKind.HorizontalTube, "horizontal", 142, 420,
                "Thin rolls of cloud are drawn round the outer circulation, stretch, lift and break up without touching the field below.",
                First(4301, 64f, 60f, 420f, 0.62f, -1700f, 380f, 12f, 3.2f), Beside(104, VortexKind.HorizontalTube, 4302, 27f, 9f, 78f, 0.5f, 210f, -330f, 95f, 150f), Beside(126, VortexKind.HorizontalTube, 4303, 24f, 7f, 62f, 0.5f, 380f, -60f, 120f, 190f)),
            new VortexBookmark(CondensationGap, "Damaging wind under a gap", VortexKind.Tornado, "gap", 200, 420,
                "Dry air keeps cloud out of the lower half. Dust and damage go on where no funnel can be seen.",
                First(4401, 58f, 52f, 420f, 0.10f, -2400f, 250f, 12f, 3.2f)),
            new VortexBookmark(ElevatedFunnel, "Funnel that never touches down", VortexKind.ElevatedFunnel, "elevated", 130, 260,
                "A rotating funnel hangs from the cloud base above an undisturbed field.",
                new VortexBookmarkStep(0, -1, new VortexSpawn { Kind = VortexKind.ElevatedFunnel, Seed = 4501, Position = new Vec2(-1600f, 420f), Motion = new Vec2(12f, 3.2f), Vmax = 46f, CoreRadius = 30f, Lifetime = 260f, TopHeight = 950f, BottomHeight = 400f, Moisture = 0.75f, Spin = 1 })),
            new VortexBookmark(WeakWedge, "Wide and weak", VortexKind.Tornado, "natural", 210, 480,
                "Very moist air under a low cloud base: a wedge wider than it is tall whose wind barely reaches moderate damage.",
                First(4601, 45f, 390f, 480f, 0.97f, -2500f, 200f, 12f, 3.2f, top: 600f, swirl: 0.7f)),
            new VortexBookmark(ViolentDrillBit, "Narrow and violent", VortexKind.Tornado, "natural", 210, 420,
                "A funnel a few dozen metres across with wind far stronger than the wedge.",
                First(4701, 104f, 18f, 420f, 0.60f, -2500f, 200f, 12f, 3.2f)),
            new VortexBookmark(RopeOut, "Roping out", VortexKind.Tornado, "natural", 296, 330,
                "Cut off from its supply, the funnel is drawn out, bends into loops and thins to a rope that still does damage where it touches.",
                First(4814, 66f, 46f, 330f, 0.88f, -2900f, 150f, 12f, 3.2f)),
            new VortexBookmark(Handover, "Old rope, new circulation", VortexKind.Tornado, "natural", 290, 480,
                "One tornado ropes out at the left rear while the next one organises ahead of it.",
                First(4901, 62f, 44f, 330f, 0.86f, -2900f, 420f, 9f, 5f), new VortexBookmarkStep(175, -1, new VortexSpawn { Kind = VortexKind.Tornado, Seed = 4902, Position = new Vec2(-300f, 250f), Motion = new Vec2(13f, 2f), Vmax = 60f, CoreRadius = 75f, Lifetime = 300f, Moisture = 0.6f, Spin = 1 }))
        });

        /// <summary>Null when there is no such case.</summary>
        public static VortexBookmark Find(string key) { IReadOnlyList<VortexBookmark> all = All; for (int i = 0; i < all.Count; i++) if (all[i].Key == key) return all[i]; return null; }

        static VortexBookmarkStep First(uint seed, float vmax, float core, float life, float moisture, float x, float z, float vx, float vz, float top = 950f, float swirl = 0f) => new VortexBookmarkStep(0, -1,
            new VortexSpawn { Kind = VortexKind.Tornado, Seed = seed, Position = new Vec2(x, z), Motion = new Vec2(vx, vz), Vmax = vmax, CoreRadius = core, Lifetime = life, Moisture = moisture, TopHeight = top, Swirl = swirl, Spin = 1 });
        static VortexBookmarkStep Beside(double at, VortexKind kind, uint seed, float vmax, float core, float life, float moisture, float east, float north, float low = 0f, float high = 0f) => new VortexBookmarkStep(at, 0,
            new VortexSpawn { Kind = kind, Seed = seed, Position = new Vec2(east, north), Motion = new Vec2(12f, 3.2f), Vmax = vmax, CoreRadius = core, Lifetime = life, Moisture = moisture, BottomHeight = low, TopHeight = high, Spin = 1 });
    }

    /// <summary>
    /// Plays a bookmark: starts its vortices at the right moments. Tick it before the vortex system. Select the "none" tornado
    /// profile for the scenario to see the case alone, or leave the storm to add its own.
    /// </summary>
    public sealed class VortexBookmarkRun : ISimSystem
    {
        readonly VortexBookmark _mark; IVortices _vortices; double _start = double.NaN; int _next; readonly int[] _ids;
        public VortexBookmarkRun(VortexBookmark mark, IVortices vortices) { _mark = mark ?? throw new ArgumentNullException(nameof(mark)); _vortices = vortices; _ids = new int[mark.Steps.Count]; }
        public string Name => "VortexBookmark";
        public VortexBookmark Mark => _mark;
        /// <summary>Simulation time of the moment worth looking at. Not a number until the first tick.</summary>
        public double Moment => _start + _mark.Time;
        /// <summary>Id of the vortex a step started, 0 while it has not.</summary>
        public int IdOf(int step) => step >= 0 && step < _ids.Length ? _ids[step] : 0;

        public void Init(SimContext ctx) { if (ctx?.Vortices != null) _vortices = ctx.Vortices; _start = double.NaN; _next = 0; Array.Clear(_ids, 0, _ids.Length); }
        public void Tick(double time, float dt)
        {
            if (_vortices == null) return; if (double.IsNaN(_start)) _start = time - dt;
            for (; _next < _mark.Steps.Count && time - _start >= _mark.Steps[_next].At; _next++)
            {
                VortexBookmarkStep s = _mark.Steps[_next]; VortexSpawn q = s.Spawn;
                if (s.Parent >= 0)
                {
                    bool found = false; IReadOnlyList<VortexState> live = _vortices.Live; q.ParentId = _ids[s.Parent];
                    for (int i = 0; i < live.Count && !found; i++) if (live[i].Id == q.ParentId) { Vec3 f = live[i].Foot; q.Position += new Vec2(f.X, f.Z); found = true; } if (!found) continue; // its parent did not last that long
                }
                _ids[_next] = _vortices.Spawn(q);
            }
        }
        public void Save(SaveNode node)
        {
            node.Set("key", _mark.Key).Set("next", _next); if (!double.IsNaN(_start)) node.Set("start", _start); var ids = new float[_ids.Length]; for (int i = 0; i < ids.Length; i++) ids[i] = _ids[i]; node.SetFloats("ids", ids);
        }
        public void Load(SaveNode node)
        {
            _next = node.GetInt("next"); _start = node.GetDouble("start", double.NaN); float[] ids = node.GetFloats("ids"); Array.Clear(_ids, 0, _ids.Length); if (ids != null) for (int i = 0; i < ids.Length && i < _ids.Length; i++) _ids[i] = (int)ids[i];
        }
    }
}
