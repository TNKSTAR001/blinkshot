using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    // Vortices that come with others: suction vortices inside a tornado, satellites beside it, rolls on sheared outflow, gustnadoes.
    public sealed partial class VortexSystem
    {
        void FormCompany(double time, float dt)
        {
            int n = _bodies.Count; // those born in this loop wait for the next tick
            for (int i = 0; i < n; i++)
            {
                VortexBody b = _bodies[i]; if (!b.IsColumn || b.Kind == VortexKind.Gustnado || b.FloorHeight > 0f) continue; TrySuction(b, time, dt);
                if (b.Kind == VortexKind.Tornado) { TrySatellite(b, time, dt); TryTube(b, time, dt); }
            }
            IReadOnlyList<StormCellState> cells = _ctx.Weather?.Cells; if (cells == null || _bias.Quiet) return; for (int i = 0; i < cells.Count; i++) TryGustnado(cells[i], time, dt);
        }

        /// <summary>Companions of a kind that still have life in them; one that is only dust settling no longer counts.</summary>
        int CountOf(VortexKind kind, int parent)
        {
            int k = 0; for (int i = 0; i < _bodies.Count; i++) { VortexBody b = _bodies[i]; if (b.Kind == kind && b.ParentId == parent && !b.Absorbed && !b.Ended && !(kind == VortexKind.Subvortex && b.Age > b.Lifetime)) k++; } return k;
        }

        /// <summary>
        /// A core that has turned into a ring is unstable, the more so the higher the swirl. Attempts come at random moments from the
        /// parent's own stream; how many live at once is a balance of births and short lives, never a count that is filled up.
        /// </summary>
        void TrySuction(VortexBody p, double time, float dt)
        {
            float ready = MathX.SmoothStep(0.82f, 1.35f, p.Swirl) * MathX.SmoothStep(22f, 42f, p.Speed) * MathX.SmoothStep(22f, 45f, p.Core) * p.Contact; if (ready <= 0f || !p.Rng.Chance(0.5f * ready * dt)) return;
            int n = CountOf(VortexKind.Subvortex, p.Id); if (n >= VortexSuction.MaxPerParent) return; uint seed = p.Rng.NextUInt(); VortexBody b = Take(VortexKind.Subvortex, VortexSuction.Nodes, p.Id, p.CellId, seed); if (b == null) return;
            if (!VortexSuction.Begin(b, p, _bodies, time)) { _nextId--; Release(b); return; } Enter(b, time);
        }

        /// <summary>
        /// Leftover rotation outside the core of a strong, well-fed tornado sometimes tightens on its own. One tornado in a couple of
        /// dozen has one; scenarios that ask for a satellite only raise how often it is tried.
        /// </summary>
        void TrySatellite(VortexBody p, double time, float dt)
        {
            float ready = MathX.SmoothStep(38f, 62f, p.Speed) * MathX.SmoothStep(0.5f, 0.9f, p.Feed) * p.Contact * MathX.SmoothStep(40f, 90f, p.Age); if (ready <= 0f || !p.Rng.Chance(ready * _bias.Satellite * dt / 5200f)) return;
            if (CountOf(VortexKind.Satellite, p.Id) > 0) return; VortexBody b = Take(VortexKind.Satellite, VortexFrame.MaxNodes, p.Id, p.CellId, p.Rng.NextUInt()); if (b == null) return; b.Natural = true; GiveTraits(b); SimRandom r = b.Rng;
            b.PeakSpeed = MathX.Clamp(r.LogNormal(0.52f, 0.2f) * p.Speed, 22f, 52f); b.PeakCore = MathX.Clamp(r.LogNormal(22f, 0.35f), 11f, 48f); float life = MathX.Clamp(r.LogNormal(105f, 0.4f), 60f, 210f); SetSatellite(b, p, r.Range(0f, MathX.TwoPi), MathX.Clamp(r.Range(480f, 1250f) + p.Core, 480f, 1500f), life);
            DriveFor(b, time, 0f, out VortexDrive d); VortexColumn.Begin(b, d, _world, time); Enter(b, time);
        }
        static void SetSatellite(VortexBody b, VortexBody p, float bearing, float distance, float life)
        {
            SimRandom r = b.Rng; b.Spin = p.Spin; b.Bearing = bearing; b.Distance = distance; b.PaceTrait = r.Range(0.5f, 0.78f); b.DriftTrait = r.Range(-3.6f, 1.6f); b.Lifetime = life; b.FeedUntil = 0.7f * life; b.OrbitTrait = r.Range(12f, 45f); b.Speed = MathF.Max(2.5f, 0.07f * b.PeakSpeed); b.Circulation = 0.5f;
            b.GrowRate = 4.6f / MathX.Clamp(0.2f * life, 8f, 45f); b.Core = b.PeakCore * r.Range(1.1f, 1.5f); b.SpeedDecay = 0.5f * life; b.CirculationDecay = 0.11f * life;
        }

        /// <summary>
        /// Rolls form where outflow slides under faster air: along the rear-flank gust front and in the strong inflow shear a few
        /// hundred metres from a tornado. Rare in an ordinary chase.
        /// </summary>
        void TryTube(VortexBody p, double time, float dt)
        {
            float shear = MathX.SmoothStep(30f, 55f, p.Speed) * p.Contact; if (shear <= 0f) return; bool storm = TryCell(p.CellId, out StormCellState c); shear *= storm ? 0.45f + 0.9f * MathX.Saturate(c.RfdStrength) : 0.8f; if (!p.Rng.Chance(shear * _bias.Tube * dt / 3000f)) return;
            if (CountOf(VortexKind.HorizontalTube, p.Id) >= 2) return; VortexBody b = Take(VortexKind.HorizontalTube, VortexTube.Nodes, p.Id, p.CellId, p.Rng.NextUInt()); if (b == null) return; SimRandom r = b.Rng; b.Natural = true;
            // the outflow side: rear flank first, wrapping round the south of a north-east moving storm
            float side = (storm ? c.RfdBearing : MathX.Bearing(new Vec2(p.LowVX, p.LowVZ)) + 0.6f) + r.Range(-0.9f, 0.9f), away = p.Core + r.Range(230f, 780f); Vec2 out_ = MathX.FromBearing(side), at = new Vec2((float)p.X[0], (float)p.Z[0]) + out_ * away;
            b.Spin = r.Chance(0.5f) ? 1 : -1; b.PeakCore = MathX.Clamp(r.LogNormal(8f, 0.4f), 4f, 19f); b.PeakSpeed = r.Range(17f, 31f); b.Lifetime = r.Range(24f, 88f); float h = r.Range(55f, 190f); b.PeakReached = 0f;
            // most lie outward from the tornado, where the inner end is carried round faster and draws them into a curl; some lie along the flow
            float axis = side + (r.Chance(0.7f) ? r.Range(-0.7f, 0.7f) : MathX.HalfPi + r.Range(-0.5f, 0.5f));
            VortexTube.Begin(b, at, h, h + r.Range(-20f, 90f), axis, MathX.Clamp(b.PeakCore * r.Range(16f, 30f), 90f, 420f), new Vec2(p.LowVX, p.LowVZ), _world); Enter(b, time);
        }

        /// <summary>
        /// Shallow whirls on the leading edge of strong outflow. They are not connected to the cloud, kick up a column of dust and
        /// are gone in a minute or two.
        /// </summary>
        void TryGustnado(in StormCellState c, double time, float dt)
        {
            float gust = MathF.Max(c.RfdSpeed * MathX.Saturate(1.25f * c.RfdStrength), c.GustFrontSpeed), ready = MathX.SmoothStep(23f, 32f, gust); if (ready <= 0f || !_rng.Chance(ready * dt / 420f)) return;
            int n = 0; for (int i = 0; i < _bodies.Count; i++) if (_bodies[i].Kind == VortexKind.Gustnado && _bodies[i].CellId == c.Id) n++; if (n >= 2) return; VortexBody b = Take(VortexKind.Gustnado, 12, 0, c.Id, _rng.NextUInt()); if (b == null) return; b.Natural = true; GiveTraits(b); SimRandom r = b.Rng;
            float bearing = c.RfdBearing + r.Range(-0.85f, 0.85f); Vec2 out_ = MathX.FromBearing(bearing), at = c.MesoCenter + out_ * (MathF.Max(500f, c.RfdRadius) * r.Range(0.93f, 1.04f)), move = c.Motion * 0.4f + out_ * (gust * r.Range(0.42f, 0.6f));
            b.PeakSpeed = r.Range(15f, 32f); b.PeakCore = r.Range(9f, 28f); float life = MathX.Clamp(r.LogNormal(60f, 0.4f), 30f, 130f); b.Spin = r.Chance(0.62f) ? 1 : -1; SetRequest(b, at, move, r.Range(60f, 190f), life); b.OrbitTrait = r.Range(6f, 22f);
            DriveFor(b, time, 0f, out VortexDrive d); VortexColumn.Begin(b, d, _world, time); Enter(b, time);
        }
    }
}
