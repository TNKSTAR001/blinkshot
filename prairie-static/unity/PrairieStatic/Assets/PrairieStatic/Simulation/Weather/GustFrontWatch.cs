using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Logs the moment outflow reaches places people care about: named places, bridges, buildings, and wherever the player is. Twice a second is plenty. Only observes; the storm is the same with or without it.
    /// </summary>
    internal sealed class GustFrontWatch
    {
        const float Rearm = 150f; const int MaxPlaces = 48;
        readonly Vec2[] _places; readonly string[] _names; int _count; readonly double[] _outSince; // last time a place was in cold air, one extra slot for the player

        public GustFrontWatch(DistrictDef d)
        {
            _places = new Vec2[MaxPlaces + 1]; _names = new string[MaxPlaces + 1]; _outSince = new double[MaxPlaces + 1]; if (d == null) return;
            if (d.Places != null) foreach (PlaceDef p in d.Places) if (p != null) Add(p.Position.XZ, p.Name); if (d.Bridges != null) foreach (BridgeDef b in d.Bridges) if (b != null) Add((b.Start.XZ + b.End.XZ) * 0.5f, b.Name); if (d.Structures != null) foreach (StructurePlacement s in d.Structures) if (s != null) Add(s.Position.XZ, s.Name);
        }
        void Add(Vec2 p, string name) { if (_count >= MaxPlaces) return; for (int i = 0; i < _count; i++) if ((_places[i] - p).Length < 120f) return; _places[_count] = p; _names[_count++] = string.IsNullOrEmpty(name) ? "a farmstead" : name; }
        public void Reset() { for (int i = 0; i < _outSince.Length; i++) _outSince[i] = -1e9; }

        public void Scan(SimContext ctx, FlowFrame now, WeatherSystem weather, double time, IStormLog log)
        {
            if (now.Count == 0) return; int n = _count; if (ctx.Player?.State != null) { _places[n] = ctx.Player.State.Position.XZ; _names[n] = "the player"; n++; }
            Altitude alt = Altitude.At(10f); for (int i = 0; i < n; i++)
            {
                Vec2 p = _places[i]; FlowSum s = FlowSum.Start; int lead = -1; float most = 0f; bool rear = false; for (int c = 0; c < now.Count; c++) { now.Cells[c].AddFlow(ref s, p.X, p.Y, alt, out CellPlace at); float w = MathF.Max(at.Rear, at.Forward); if (w > most) { most = w; lead = c; rear = at.Rear >= at.Forward; } }
                float share = 1f - s.Warm; if (share < 0.5f) continue; bool arrived = time - _outSince[i] > Rearm; _outSince[i] = time; if (!arrived || lead < 0 || time < 2.0) continue; StormCellModel m = weather.Model(now.Cells[lead].Id); if (m == null) continue;
                // Arrival gust: outflow speed over open ground with a peak three deviations above the mean.
                float inv = s.ColdWeight > 1e-4f ? 1f / s.ColdWeight : 0f, vx = s.ColdX * inv + s.SharedX, vz = s.ColdZ * inv + s.SharedZ, gust = MathF.Sqrt(vx * vx + vz * vz) * (1f + 2.4f * s.ColdGust * inv);
                log.Raise(SimEventType.GustFrontArrived, m, p, CauseKind.Wind, new EntityRef(EntityKind.StormCell, m.Id), m.PhaseEvent, gust, share, (rear ? "rear-flank gust front at " : "forward-flank outflow at ") + _names[i]);
            }
        }
        public void Save(SaveNode n) { SaveNode a = n.Array_("cold"); for (int i = 0; i < _outSince.Length; i++) a.Add(_outSince[i]); }
        public void Load(SaveNode n) { SaveNode a = n["cold"]; for (int i = 0; i < _outSince.Length && i < a.Count; i++) _outSince[i] = a[i].AsDouble; }
    }
}
