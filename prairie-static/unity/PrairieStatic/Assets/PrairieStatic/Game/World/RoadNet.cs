using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using PrairieStatic.Sim.Geography;
using UnityEngine;

namespace PrairieStatic.Game.World
{
    /// <summary>
    /// Plan of the road network for drawing. The chains are the ones the simulation grades its terrain with, so a spot is on a road here exactly when
    /// the truck feels a road there. Chains are ordered small to large; where two overlap the larger one is on top.
    /// </summary>
    public sealed class RoadNet
    {
        const float Cell = 64f, Look = 34f;

        /// <summary>One road seen from a spot. Inside is metres within the outer edge of the shoulder, negative beyond it.</summary>
        public struct Hit { public int Chain, Slot; public float Station, Lateral, Distance, Half, Shoulder, Inside; }

        public readonly RoadChain[] Chains; readonly DistrictDef _def; readonly Rect2 _area; readonly int _nx, _nz; readonly int[] _start, _items;

        public RoadNet(DistrictDef def)
        {
            _def = def; Chains = RoadChain.BuildAll(def); for (int i = 0; i < Chains.Length; i++) Chains[i].Junctions = Meetings(i);
            _area = new Rect2(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (RoadChain c in Chains) foreach (Vec2 p in c.Line.Points) { _area.MinX = Mathf.Min(_area.MinX, p.X - Look); _area.MinZ = Mathf.Min(_area.MinZ, p.Y - Look); _area.MaxX = Mathf.Max(_area.MaxX, p.X + Look); _area.MaxZ = Mathf.Max(_area.MaxZ, p.Y + Look); }
            if (Chains.Length == 0) _area = new Rect2(0f, 0f, 1f, 1f);
            _nx = (int)(_area.Width / Cell) + 1; _nz = (int)(_area.Depth / Cell) + 1; var lists = new List<int>[_nx * _nz];
            for (int c = 0; c < Chains.Length; c++) for (int s = 0; s < Chains[c].Line.SegmentCount; s++)
            {
                Vec2 a = Chains[c].Line.Points[s], b = Chains[c].Line.Points[s + 1]; const float reach = Look + Cell * 0.7072f;
                int x0 = Col(Mathf.Min(a.X, b.X) - Look), x1 = Col(Mathf.Max(a.X, b.X) + Look), z0 = Row(Mathf.Min(a.Y, b.Y) - Look), z1 = Row(Mathf.Max(a.Y, b.Y) + Look);
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    var q = new Vec2(_area.MinX + (x + 0.5f) * Cell, _area.MinZ + (z + 0.5f) * Cell); if (MathX.DistanceToSegment(q, a, b, out _) > reach) continue;
                    (lists[z * _nx + x] ?? (lists[z * _nx + x] = new List<int>(2))).Add(c << 16 | s);
                }
            }
            _start = new int[lists.Length + 1]; var items = new List<int>(); for (int i = 0; i < lists.Length; i++) { _start[i] = items.Count; if (lists[i] != null) items.AddRange(lists[i]); } _start[lists.Length] = items.Count; _items = items.ToArray();
        }
        int Col(float x) => Mathf.Clamp((int)((x - _area.MinX) / Cell), 0, _nx - 1);
        int Row(float z) => Mathf.Clamp((int)((z - _area.MinZ) / Cell), 0, _nz - 1);

        public RoadDef Road(int chain, int slot) => _def.Roads[Chains[chain].Roads[slot]];

        /// <summary>Where this chain runs into bigger ones: the same rule the terrain grades by, so the flared mouths match.</summary>
        RoadChain.Junction[] Meetings(int index)
        {
            RoadChain c = Chains[index]; var met = new List<RoadChain.Junction>();
            for (int k = 0; k < c.Roads.Length; k++) for (int end = 0; end < 2; end++)
            {
                if (end == 0 && k > 0) continue; RoadDef r = _def.Roads[c.Roads[k]]; float station = end == 0 ? c.RoadStart[k] : c.RoadEnd[k]; Vec2 p = c.Line.PointAt(station, out _);
                for (int j = index + 1; j < Chains.Length; j++)
                {
                    RoadChain big = Chains[j]; if (!big.Line.Project(p.X, p.Y, 1.5f, out Centerline.Projection at)) continue; int slot = big.SlotAt(at.Station);
                    met.Add(new RoadChain.Junction { Station = station, HalfWidth = _def.Roads[big.Roads[slot]].Width * 0.5f + big.Build[slot].Shoulder, Stop = r.SpeedLimit > 9f && r.Surface == SurfaceType.Gravel && r.Width > 5f });
                    if (station < 0.5f) c.JoinedAtStart = true; if (station > c.Line.Length - 0.5f) c.JoinedAtEnd = true; break;
                }
            }
            return met.ToArray();
        }

        /// <summary>Every road close to a spot, small ones first. Returns how many were written.</summary>
        public int Gather(float x, float z, Span<Hit> hits)
        {
            if (x < _area.MinX || z < _area.MinZ || x >= _area.MaxX || z >= _area.MaxZ) return 0; int cell = Row(z) * _nx + Col(x), a = _start[cell], end = _start[cell + 1], count = 0; var q = new Vec2(x, z);
            while (a < end && count < hits.Length)
            {
                int chain = _items[a] >> 16, seg = -1; Centerline line = Chains[chain].Line; float best = Look * Look;
                for (; a < end && _items[a] >> 16 == chain; a++) { int s = _items[a] & 0xFFFF; MathX.DistanceToSegment(q, line.Points[s], line.Points[s + 1], out float t); float dd = (q - Vec2.Lerp(line.Points[s], line.Points[s + 1], t)).SqrLength; if (dd < best) { best = dd; seg = s; } }
                if (seg < 0) continue; RoadChain c = Chains[chain]; Centerline.Projection p = line.OnSegment(q, seg); if (p.Overshoot > 0f && (p.AtStart ? c.JoinedAtStart : c.JoinedAtEnd)) continue;
                ref Hit h = ref hits[count++]; h.Chain = chain; h.Slot = c.SlotAt(p.Station); h.Station = p.Station; h.Lateral = p.Lateral; h.Distance = p.Distance; h.Half = c.HalfWidth(p.Station, Road(chain, h.Slot)); h.Shoulder = c.Build[h.Slot].Shoulder; h.Inside = h.Half + h.Shoulder - h.Distance;
                if (p.Station > c.BridgeStart && p.Station < c.BridgeEnd) h.Inside = -100f; // the deck is not ground
            }
            return count;
        }

        /// <summary>Metres inside the outer edge of the nearest road's shoulder, negative outside, -100 when none is near.</summary>
        public float Inside(float x, float z)
        {
            Span<Hit> hits = stackalloc Hit[8]; int n = Gather(x, z, hits); float best = -100f; for (int i = 0; i < n; i++) best = Mathf.Max(best, hits[i].Inside); return best;
        }
    }
}
