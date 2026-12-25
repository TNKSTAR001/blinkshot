using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    // Where vortices come from and what holds them: the storm's low-level rotation, a parent tornado, or a request.
    public sealed partial class VortexSystem
    {
        readonly List<VortexWatch> _watches = new List<VortexWatch>(8); int _eventCursor;

        void ResetWatches() { _watches.Clear(); _eventCursor = 0; }

        VortexWatch WatchOf(int cell) { for (int i = 0; i < _watches.Count; i++) if (_watches[i].CellId == cell) return _watches[i]; return null; }

        bool TryCell(int id, out StormCellState cell)
        {
            IReadOnlyList<StormCellState> cells = _ctx.Weather?.Cells;
            if (cells != null && id != 0) for (int i = 0; i < cells.Count; i++) { StormCellState c = cells[i]; if (c.Id == id) { cell = c; return true; } }
            cell = default; return false;
        }

        // ---------------------------------------------------------------- genesis

        void WatchStorms(double time, float dt)
        {
            ReadStormEvents(); IReadOnlyList<StormCellState> cells = _ctx.Weather?.Cells; if (cells == null) return;
            for (int i = 0; i < cells.Count; i++)
            {
                StormCellState c = cells[i]; VortexWatch w = WatchOf(c.Id); if (w == null) { w = new VortexWatch { CellId = c.Id, Need = NextNeed() }; _watches.Add(w); }
                w.Follow(c, dt); if (w.Attached != 0) { ReviewHold(w, c); continue; }
                if (w.Rest > 0f) { w.Rest -= dt; continue; } if (_bias.Quiet) continue;

                // Stretching has to win for a while before a circulation organises; without supply the start that was made decays.
                float supply = Supply(c); w.Charge = MathF.Max(0f, w.Charge + (supply / 24f - 0.0035f) * dt); if (w.Charge >= w.Need) Attempt(w, c, supply, time);
            }
        }

        /// <summary>Integrated supply one attempt needs. Skewed: most storms that can will try early, some hold out for minutes.</summary>
        float NextNeed() => 0.45f + _rng.Exponential(0.45f);

        /// <summary>
        /// 0 to about 1.2: how well this storm can keep a tornado spinning right now. Rotation near the ground sets it, the
        /// mesocyclone above has to be strong enough to stretch it, and rear-flank air that is too cold to lift chokes it
        /// (Markowski et al. 2002: mostly under 4 K colder in tornadic storms, over 5 K in failures).
        /// </summary>
        static float Supply(in StormCellState c)
        {
            if (c.Phase == StormPhase.Dissipated) return 0f; float z = MathF.Max(0f, c.LowLevelVorticity);
            float rotation = MathX.SmoothStep(0.0045f, 0.0185f, z) + 0.2f * MathX.SmoothStep(0.0185f, 0.035f, z), stretch = 0.3f + 0.7f * MathX.SmoothStep(11f, 23f, c.MesoVmax);
            return rotation * stretch * (1f - 0.85f * Undercut(c));
        }
        static float Undercut(in StormCellState c) => MathX.SmoothStep(3.6f, 6.3f, c.RfdCooling) * MathX.Saturate(1.5f * c.RfdStrength);

        /// <summary>
        /// Rotation has concentrated. Whether it connects to the ground depends on how much supply there is and on how buoyant the
        /// air around it is; marginal storms mostly put down a funnel that hangs, turns and goes back up.
        /// </summary>
        void Attempt(VortexWatch w, in StormCellState c, float supply, double time)
        {
            w.Charge = 0f; w.Need = NextNeed(); float connects = MathX.SmoothStep(0.10f, 0.52f, supply) * (1f - 0.8f * Undercut(c)) * (1f - _bias.Elevated); bool ground = _rng.Next01() < connects;
            VortexBody b = Take(ground ? VortexKind.Tornado : VortexKind.ElevatedFunnel, VortexFrame.MaxNodes, 0, c.Id, _rng.NextUInt()); if (b == null) { w.Rest = 20f; return; }
            b.Natural = true; GiveTraits(b); float rare = b.Rng.Gaussian();
            if (ground)
            {
                // Peak speed is a multiple of what the mesocyclone supplies; width is drawn almost independently of it, because wide
                // weak tornadoes and narrow violent ones are both common in mobile radar data.
                b.StrengthTrait = 2.0f * MathF.Exp(0.30f * rare) * _bias.Strength; b.PeakSpeed = MathX.Clamp(b.StrengthTrait * MathF.Max(c.MesoVmax, 24f), 17f, 118f);
                b.PeakCore = MathX.Clamp(60f * MathF.Exp(0.92f * _bias.Spread * (0.15f * rare + 0.989f * b.Rng.Gaussian())) * _bias.Core, 9f, 620f); b.Speed = 2.6f; b.Circulation = b.Rng.Range(0.30f, 0.45f);
            }
            else
            {
                b.StrengthTrait = 1.4f * MathF.Exp(0.25f * rare); b.PeakSpeed = MathX.Clamp(b.StrengthTrait * c.MesoVmax, 16f, 55f); b.FlareTrait = MathF.Min(b.FlareTrait, 1f); b.PeakCore = MathX.Clamp(b.Rng.LogNormal(26f, 0.4f), 10f, 75f); b.Speed = 5f; b.Circulation = 0.7f;
                b.FloorHeight = b.Rng.Range(0.36f, 0.72f) * c.BaseHeight; b.Bottom = 0.92f * c.BaseHeight; b.FeedUntil = b.Rng.Range(50f, 170f); b.GrowRate = b.Rng.Range(0.05f, 0.09f);
            }
            b.Core = MathX.Clamp(b.PeakCore * b.Rng.Range(1.1f, 1.7f), 12f, 420f); w.Attached = b.Id;
            DriveFor(b, time, 0f, out VortexDrive d); VortexColumn.Begin(b, d, _world, time); Enter(b, time);
        }

        /// <summary>Decides when the storm and the vortex it fed have parted company, so that the storm is free to start another.</summary>
        void ReviewHold(VortexWatch w, in StormCellState c)
        {
            VortexBody b = Find(w.Attached); bool occluding = c.Phase == StormPhase.Occluding; if (b != null && occluding) b.SawOcclusion = true;
            // Once the storm has a new low-level centre the old vortex stays with the old one.
            if (b != null && !(b.SawOcclusion && !occluding) && b.Coupling > 0.3f && !(b.Speed < 0.3f * b.PeakReached && b.Trend < 0f)) return;
            w.Attached = 0; w.Charge = 0f; w.Need = NextNeed(); w.Rest = _rng.Range(35f, 100f);
        }

        // ---------------------------------------------------------------- traits

        /// <summary>
        /// What makes this vortex different from the next in the same air. Drawn once from its own stream. None of these is a
        /// shape or a rating; shapes and ratings are read off afterwards.
        /// </summary>
        void GiveTraits(VortexBody b)
        {
            SimRandom r = b.Rng;
            b.GrowRate = r.Range(0.030f, 0.066f); b.SpeedDecay = r.Range(300f, 560f); b.CirculationDecay = r.Range(42f, 78f); b.SwirlTrait = MathX.Clamp(r.LogNormal(1f, 0.26f * _bias.Spread) * _bias.Swirl, 0.5f, 3f); b.DecayTrait = MathX.Clamp(r.Gaussian(0.76f, 0.08f), 0.62f, 0.95f);
            b.FlareTrait = MathX.Clamp(r.LogNormal(0.85f, 0.55f), 0.12f, 3f); b.BendTrait = MathX.Clamp(r.Gaussian(0.25f, 0.4f), -0.5f, 1f); b.DrynessTrait = MathF.Exp(r.Gaussian(0f, 0.26f)) * _bias.Dryness; b.PatchTrait = MathX.Clamp(r.LogNormal(0.10f, 0.5f), 0.03f, 0.3f) + _bias.Patch;
            b.OrbitTrait = MathX.Clamp(r.LogNormal(72f, 0.5f), 24f, 190f); b.WanderTrait = MathX.Clamp(r.LogNormal(1f, 0.26f), 0.6f, 1.7f); b.WaverDepth = r.Range(0.08f, 0.22f); b.FeedUntil = MathX.Clamp(r.LogNormal(340f, 0.55f), 80f, 1500f); b.LiftsAtEnd = r.Chance(0.35f);
            b.OrbitPhase = r.Range(0f, MathX.TwoPi); b.HelixPhase = r.Range(0f, MathX.TwoPi); b.Coupling = b.CouplingHigh = 1f;
        }

        VortexBody Take(VortexKind kind, int nodes, int parent, int cell, uint seed)
        {
            if (_pool.Count == 0) return null; VortexBody b = _pool.Pop(); b.Id = _nextId++; b.Kind = kind; b.Nodes = nodes; b.ParentId = parent; b.CellId = cell; b.Reseed(seed); return b;
        }

        /// <summary>A body that has been given its traits and first positions joins the simulation and the archive.</summary>
        void Enter(VortexBody b, double time)
        {
            b.BornAt = time; VortexBody parent = b.Kind == VortexKind.Subvortex ? Find(b.ParentId) : null; b.HistoryIndex = _archive.Open(b, parent != null ? _archive.Histories[parent.HistoryIndex] : null);
            _bodies.Add(b); VortexPublisher.Fill(b, b.Frame); b.FrameTime = time; b.HasPrevious = false; _archive.Record(_archive.Histories[b.HistoryIndex], b.Frame, time);
        }

        // ---------------------------------------------------------------- what holds an upright vortex

        void DriveFor(VortexBody b, double time, float dt, out VortexDrive d)
        {
            d = default; bool storm = TryCell(b.CellId, out StormCellState c); VortexBody parent = b.Kind == VortexKind.Satellite ? Find(b.ParentId) : null; SampleMoisture(b, c, storm, time);
            if (b.Kind == VortexKind.Satellite && b.ParentId != 0) { if (parent != null) HeldByParent(b, parent, dt, ref d); else Orphaned(b, ref d); }
            else if (b.HomeBase > 0f) HeldByRequest(b, dt, ref d);
            else if (storm) HeldByStorm(b, c, ref d);
            else Orphaned(b, ref d);

            if (b.Kind == VortexKind.Gustnado) { d.CloudBase = 4000f; d.Lowering = 0f; d.AmbientDeficit = 0f; return; } // dust devils of the outflow: far too weak to condense anything
            if (storm)
            {
                d.CloudBase = c.BaseHeight; d.Lowering = 0.7f * c.WallCloudDepth * MathX.Saturate(c.WallCloudOpacity) * MathX.Saturate(1f - ((b.LowPoint - c.MesoCenter).Length - c.WallCloudRadius) / 900f);
                d.AmbientDeficit = 0.5f * SimConstants.RhoSurface * c.MesoVmax * c.MesoVmax * MathX.Saturate(1.4f - (b.LowPoint - c.MesoCenter).Length / MathF.Max(400f, c.MesoRadius));
                // the hook has to come most of the way round before it hides the funnel
                d.RainWrap = MathX.Saturate(c.HookStrength) * MathX.SmoothStep(150f * MathX.Deg2Rad, 265f * MathX.Deg2Rad, c.HookWrap);
            }
            else { d.CloudBase = MathF.Max(60f, b.HomeBase > 0f ? b.HomeBase : b.TopHeight); if (d.Top <= 0f) d.Top = d.CloudBase; }
        }

        void HeldByStorm(VortexBody b, in StormCellState c, ref VortexDrive d)
        {
            VortexWatch w = WatchOf(c.Id); bool attached = w != null && w.Attached == b.Id; Vec2 centre = c.MesoCenter, v = c.Motion + (w != null ? w.Drift : Vec2.Zero);
            Vec2 lean = c.Tilt * (0.3f * c.BaseHeight), low = centre - lean * 0.6f, high = centre + lean * 0.4f; d.Top = c.BaseHeight; d.OrbitRate = MathX.Clamp(0.016f + 0.7f * c.LowLevelVorticity, 0.016f, 0.05f);

            if (attached)
            {
                d.Feed = Supply(c) * 1.12f; d.LowX = low.X; d.LowZ = low.Y; d.HighX = high.X; d.HighZ = high.Y; d.LowVX = d.HighVX = v.X; d.LowVZ = d.HighVZ = v.Y;
                // peak wind keeps following what the mesocyclone can supply
                float peak = MathX.Clamp(b.StrengthTrait * MathF.Max(b.FloorHeight > 0f ? 0f : 24f, c.MesoVmax), 14f, 118f); b.PeakSpeed += (peak - b.PeakSpeed) * MathX.Approach(SimConstants.TickDt, 60f);
                if (c.Phase == StormPhase.Occluding) { d.Release = 1f / 95f; d.ReleaseHigh = 1f / 240f; }
                if (b.Age > b.FeedUntil) { float late = MathX.SmoothStep(0f, 70f, b.Age - b.FeedUntil); d.Release += late / 42f; d.ReleaseHigh += late / 80f; }
                float gap = (b.LowPoint - centre).Length / MathF.Max(300f, c.MesoRadius); d.Release += MathX.SmoothStep(0.45f, 1f, gap) / 30f;
            }
            else { Drifting(b, ref d); d.Release = 1f / 22f; d.ReleaseHigh = 1f / 55f; }

            // Let go, the foot is left in outflow: it slows, and what remains of the parent rotation carries it round to the left rear.
            // The top belongs to cloud that keeps going with the storm.
            Vec2 round = Around(b.LowPoint - centre, c), push = MathX.FromBearing(c.RfdBearing) * (0.10f * c.RfdSpeed * MathX.Saturate(c.RfdStrength));
            d.FreeLowX = 0.58f * c.Motion.X + 0.34f * round.X + push.X; d.FreeLowZ = 0.58f * c.Motion.Y + 0.34f * round.Y + push.Y;
            Vec2 above = Around(b.HighPoint - centre, c); d.FreeHighX = 1.02f * c.Motion.X + 0.30f * above.X; d.FreeHighZ = 1.02f * c.Motion.Y + 0.30f * above.Y;
        }

        /// <summary>Wind of the parent mesocyclone at an offset from its centre, m/s: solid-body inside, falling off outside.</summary>
        static Vec2 Around(Vec2 offset, in StormCellState c)
        {
            float r = offset.Length; if (r < 1f) return Vec2.Zero; float x = r / MathF.Max(300f, c.MesoRadius), v = c.MesoVmax * 2f * x / (1f + x * x); return new Vec2(-offset.Y, offset.X) * (v / r);
        }

        /// <summary>No target: each anchor keeps its own motion and only the free drift acts.</summary>
        static void Drifting(VortexBody b, ref VortexDrive d)
        {
            d.LowX = b.LowX; d.LowZ = b.LowZ; d.LowVX = b.LowVX; d.LowVZ = b.LowVZ; d.HighX = b.HighX; d.HighZ = b.HighZ; d.HighVX = b.HighVX; d.HighVZ = b.HighVZ;
        }

        /// <summary>The parent storm is gone: nothing feeds it, the foot drags to a stop and the top drifts on.</summary>
        static void Orphaned(VortexBody b, ref VortexDrive d)
        {
            Drifting(b, ref d); d.Release = 1f / 16f; d.ReleaseHigh = 1f / 30f; d.OrbitRate = 0.016f; d.FreeLowX = 0.5f * b.LowVX; d.FreeLowZ = 0.5f * b.LowVZ; d.FreeHighX = b.HighVX; d.FreeHighZ = b.HighVZ; d.Top = b.TopHeight;
        }

        /// <summary>A satellite rides in the outer flow of the main tornado, slower than the air there because its own column resists.</summary>
        static void HeldByParent(VortexBody b, VortexBody parent, float dt, ref VortexDrive d)
        {
            float x = b.Distance / MathF.Max(5f, parent.Core), pace = parent.Spin * b.PaceTrait * parent.Speed * VortexProfile.Shape(x, parent.Decay) / MathF.Max(60f, b.Distance);
            b.DistanceRate += (b.DriftTrait + 1.3f * b.Slow[VortexBody.OrbitReach].Value - b.DistanceRate) * MathX.Approach(dt, 12f); b.Bearing += pace * dt; b.Distance = MathF.Max(40f, b.Distance + b.DistanceRate * dt);
            float cos = MathF.Cos(b.Bearing), sin = MathF.Sin(b.Bearing), ahead = b.Bearing + parent.Spin * 0.10f, ca = MathF.Cos(ahead), sa = MathF.Sin(ahead), r = b.Distance; int top = parent.Nodes - 1;
            d.LowX = parent.LowX + r * cos; d.LowZ = parent.LowZ + r * sin; d.LowVX = parent.LowVX + b.DistanceRate * cos - r * pace * sin; d.LowVZ = parent.LowVZ + b.DistanceRate * sin + r * pace * cos;
            d.HighX = parent.X[top] + 0.92f * r * ca; d.HighZ = parent.Z[top] + 0.92f * r * sa; d.HighVX = parent.VX[top] + 0.92f * (b.DistanceRate * ca - r * pace * sa); d.HighVZ = parent.VZ[top] + 0.92f * (b.DistanceRate * sa + r * pace * ca);
            d.FreeLowX = 0.6f * parent.LowVX; d.FreeLowZ = 0.6f * parent.LowVZ; d.FreeHighX = parent.HighVX; d.FreeHighZ = parent.HighVZ; d.OrbitRate = 0.03f; d.Top = parent.TopHeight;
            d.Feed = b.Age < b.FeedUntil ? 1f : 0f; if (b.Age > b.FeedUntil) { d.Release = 1f / 14f; d.ReleaseHigh = 1f / 26f; }
            // Too close, it is sheared apart and its circulation joins the main one.
            if (r < 2.4f * parent.Core + b.Core) { b.Absorbed = true; } if (b.Absorbed) { d.Feed = 0f; d.Release = MathF.Max(d.Release, 1f / 8f); }
        }

        /// <summary>A requested vortex belongs to a point that moves as asked, bending gently to the left the way real tracks do.</summary>
        static void HeldByRequest(VortexBody b, float dt, ref VortexDrive d)
        {
            float a = b.HomeTurn * dt, vx = b.HomeVX - b.HomeVZ * a, vz = b.HomeVZ + b.HomeVX * a; b.HomeVX = vx; b.HomeVZ = vz; b.HomeX += vx * (double)dt; b.HomeZ += vz * (double)dt; float lean = 0.10f * b.TopHeight, l = MathF.Sqrt(vx * vx + vz * vz), ux = l > 0.5f ? vx / l : 0f, uz = l > 0.5f ? vz / l : 0f;
            d.LowX = b.HomeX - 0.5f * lean * ux; d.LowZ = b.HomeZ - 0.5f * lean * uz; d.HighX = b.HomeX + 0.5f * lean * ux; d.HighZ = b.HomeZ + 0.5f * lean * uz; d.LowVX = d.HighVX = vx; d.LowVZ = d.HighVZ = vz; d.OrbitRate = b.Kind == VortexKind.Gustnado ? 0.05f : 0.028f; d.Top = b.HomeBase;
            bool fed = b.Age < b.FeedUntil; d.Feed = fed ? 1f : 0f; if (!fed) { float rate = 1f / MathX.Clamp(0.16f * b.Lifetime, 4f, 60f); d.Release = rate; d.ReleaseHigh = 0.55f * rate; }
            d.FreeLowX = 0.6f * vx - 0.25f * vz; d.FreeLowZ = 0.6f * vz + 0.25f * vx; d.FreeHighX = 1.05f * vx; d.FreeHighZ = 1.05f * vz;
        }

        /// <summary>
        /// The air a vortex draws in: mostly from the rear flank, partly from the inflow. Sampled well outside its own core once a
        /// second. Once the storm has let go of it, it is wrapped in outflow and draws in little else. Humid rain-cooled air condenses with little pressure drop, dry inflow needs most of the lift to cloud base.
        /// </summary>
        void SampleMoisture(VortexBody b, in StormCellState c, bool storm, double time)
        {
            if (b.HomeBase > 0f) return; // asked for a given moisture
            if (b.DrynessTarget > 0f && (_ticks + b.Id * 7) % SimConstants.TickRate != 0) return; float reach = 3f * b.Core + 220f; Vec2 at = b.LowPoint;
            if (at.SqrLength <= 0f && storm) at = c.MesoCenter; Vec2 rear = MathX.FromBearing(storm ? c.RfdBearing + 2.4f : 3.9f) * reach, front = MathX.FromBearing(storm ? c.InflowBearing : 2.2f) * reach;
            float outflow = 0.6f + 0.38f * b.Loose, dew = outflow * _world.DewpointDepression(at.X + rear.X, at.Y + rear.Y, time) + (1f - outflow) * _world.DewpointDepression(at.X + front.X, at.Y + front.Y, time); b.DrynessTarget = MathX.Clamp(0.15f + 0.05f * dew, 0.25f, 0.95f); if (b.Dryness <= 0f) b.Dryness = b.DrynessTarget;
        }
    }
}
