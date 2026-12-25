using System;

namespace PrairieStatic.Sim
{
    // Roads that flames or smoke make impassable. Closing and reopening goes through IRoads, so routes change when the wind turns the smoke.
    public sealed partial class FireSystem
    {
        /// <summary>Soot that leaves a driver about 60 m of sight, g/m3, and seconds a road must stay clear before it opens again.</summary>
        const float BlindingSmoke = 0.0075f, ReopenAfter = 45f;
        struct RoadWatch { public bool Mine; public double Trouble; public int Event; }
        RoadWatch[] _roads = Array.Empty<RoadWatch>();

        void StepRoads(double time)
        {
            if (_tick % 6 != 1) return; var all = _ctx.Roads?.Roads; if (all == null || all.Count == 0) return; if (_roads.Length < all.Count) Array.Resize(ref _roads, all.Count);
            // a tenth of the network each time, so every road is looked at once a second
            for (int k = _tick / 6 % 10; k < all.Count; k += 10) if (all[k]?.Points != null) Watch(ref _roads[k], all[k], time);
        }

        void Watch(ref RoadWatch w, RoadDef road, double time)
        {
            bool quiet = _active == 0 && _smoke.Puffs.Count == 0; if (quiet && !w.Mine) return; Vec2 at = default; int node = -1;
            if (!quiet && Blocked(road, out at, out node))
            {
                w.Trouble = time; if (w.Mine || _ctx.Roads.GetStatus(road.Id).Closed) return; w.Mine = true; w.Event = node >= 0 ? _nodes.Items[node].CauseEvent : LatestIncident(); _ctx.Roads.SetClosed(road.Id, true, ClosureReason.Fire, at, node >= 0 ? new EntityRef(EntityKind.Fire, _nodes.Items[node].Id) : EntityRef.None, w.Event); return;
            }
            if (!w.Mine || time - w.Trouble < ReopenAfter) return; w.Mine = false; RoadStatus s = _ctx.Roads.GetStatus(road.Id); if (s.Closed && s.Reason == ClosureReason.Fire) _ctx.Roads.SetClosed(road.Id, false, ClosureReason.None, s.At, EntityRef.None, w.Event);
        }
        int LatestIncident() { for (int i = _incidents.Count - 1; i >= 0; i--) if (_incidents.Items[i].Active > 0) return _incidents.Items[i].LastEvent; return _incidents.Count > 0 ? _incidents.Items[_incidents.Count - 1].LastEvent : 0; }

        /// <summary>Walks the centreline looking for flames beside it, a burning building too hot to pass, or smoke too thick to drive in.</summary>
        bool Blocked(RoadDef road, out Vec2 where, out int node)
        {
            where = default; node = -1; float half = 0.5f * MathF.Max(3f, road.Width);
            for (int s = 1; s < road.Points.Length; s++)
            {
                Vec2 a = road.Points[s - 1], b = road.Points[s], d = b - a; float length = d.Length; if (length < 0.1f) continue; Vec2 along = d / length, side = along.Perp; bool flames = Near(a, b, _flames, half + 8f), smoke = _smoke.Puffs.Count > 0 && Near(a, b, _smoke.Extent, 0f), walls = Burning(); if (!flames && !smoke && !walls) continue; int steps = Math.Max(1, (int)MathF.Ceiling(length / 8f));
                for (int k = 0; k <= steps; k++)
                {
                    Vec2 p = a + d * (k / (float)steps);
                    if (flames) for (int j = 0; j < 4; j++) { float off = (j < 2 ? half + 1.5f : half + 5.5f) * ((j & 1) == 0 ? 1f : -1f); Vec2 q = p + side * off; int slot = _grid.Find(GroundCells.Index(q.X), GroundCells.Index(q.Y)); if (slot < 0) continue; int n = _grid.Node[slot]; if (n >= 0 && _nodes.Items[n].FlameHeight > 0.6f) { where = p; node = n; return true; } }
                    if (walls) for (int h = 0; h < _buildings.Count; h++) { BuildingFire f = _buildings[h]; if (f.Power > 2f && Radiant(f.Power, (f.Center.XZ - p).SqrLength) > 4.5f) { where = p; for (int c = 0; c < f.Count && node < 0; c++) if (f.Node[c] >= 0) node = f.Node[c]; return true; } }
                    if (smoke && k % 4 == 0) { float y = _ctx.Terrain != null ? _ctx.Terrain.Height(p.X, p.Y) : 0f; if (_smoke.Density(new Vec3(p.X, y + 1.6f, p.Y)) > BlindingSmoke) { where = p; return true; } }
                }
            }
            return false;
        }
        bool Burning() { for (int i = 0; i < _buildings.Count; i++) if (_buildings[i].Power > 2f) return true; return false; }
        static bool Near(Vec2 a, Vec2 b, in Aabb box, float margin) => box.Max.X >= box.Min.X && MathF.Max(a.X, b.X) >= box.Min.X - margin && MathF.Min(a.X, b.X) <= box.Max.X + margin && MathF.Max(a.Y, b.Y) >= box.Min.Z - margin && MathF.Min(a.Y, b.Y) <= box.Max.Z + margin;
    }
}
