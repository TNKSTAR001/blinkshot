using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Remembers which roads this module blocked and with what, so a road opens again only when the last blocking object is gone and only if it
    /// is still closed for that reason. Trees, large resting debris and downed conductors each keep one of these.
    /// </summary>
    internal sealed class RoadHazards
    {
        struct Block { public int Road, Owner; }
        Block[] _blocks = new Block[32]; int _count;
        readonly ClosureReason _reason;
        public RoadHazards(ClosureReason reason) { _reason = reason; }

        /// <summary>
        /// Road whose driving surface lies under the straight object from a to b, or -1. Distance between samples stays below a lane width.
        /// </summary>
        public static int RoadUnder(IRoads roads, Vec2 a, Vec2 b, out Vec2 at)
        {
            at = a; if (roads?.Roads == null || roads.Roads.Count == 0) return -1;
            int n = 1 + (int)(Vec2.Distance(a, b) / 2.5f); if (n > 16) n = 16;
            for (int i = 0; i <= n; i++)
            {
                Vec2 p = Vec2.Lerp(a, b, i / (float)n); int id = roads.NearestRoad(p, out _, out float distance, out _); if (id < 0) continue;
                float half = HalfWidth(roads, id); if (half > 0f && distance <= half) { at = p; return id; }
            }
            return -1;
        }

        static float HalfWidth(IRoads roads, int id)
        {
            var list = roads.Roads; for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i].Width * 0.5f; return 0f;
        }

        public void Close(IRoads roads, int road, int owner, Vec2 at, EntityRef source, int causeEvent)
        {
            if (roads == null || road < 0) return;
            for (int i = 0; i < _count; i++) if (_blocks[i].Road == road && _blocks[i].Owner == owner) return;
            if (_count == _blocks.Length) Array.Resize(ref _blocks, _count * 2);
            _blocks[_count++] = new Block { Road = road, Owner = owner };
            if (!roads.GetStatus(road).Closed) roads.SetClosed(road, true, _reason, at, source, causeEvent);
        }

        /// <summary>The object is gone. Reopens every road that nothing else of ours blocks.</summary>
        public void Clear(IRoads roads, int owner, EntityRef source, int causeEvent)
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                if (_blocks[i].Owner != owner) continue;
                int road = _blocks[i].Road; for (int k = i + 1; k < _count; k++) _blocks[k - 1] = _blocks[k]; _count--;
                bool still = false; for (int k = 0; k < _count; k++) if (_blocks[k].Road == road) still = true;
                if (still || roads == null) continue;
                RoadStatus s = roads.GetStatus(road); if (s.Closed && s.Reason == _reason) roads.SetClosed(road, false, ClosureReason.None, s.At, source, causeEvent);
            }
        }

        public void Save(SaveNode node, string key) { var a = node.Array_(key); for (int i = 0; i < _count; i++) { a.Add(_blocks[i].Road); a.Add(_blocks[i].Owner); } }
        public void Load(SaveNode node, string key)
        {
            var a = node[key]; _count = 0; int n = a.Count / 2; if (n > _blocks.Length) _blocks = new Block[n + 16];
            for (int i = 0; i < n; i++) _blocks[_count++] = new Block { Road = a[i * 2].AsInt, Owner = a[i * 2 + 1].AsInt };
        }
        public void Reset() { _count = 0; }
    }
}
