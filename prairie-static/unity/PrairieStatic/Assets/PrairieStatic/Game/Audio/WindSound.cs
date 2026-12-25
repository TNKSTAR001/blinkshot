using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Air moving past things. Its loudness follows the wind at the ears between recordings made at known speeds. Gusts are looked for upwind, so the
    /// rush through the wheat is on its way before it leans on the listener.
    /// </summary>
    internal sealed class WindSound : SoundPart
    {
        struct Grove { public Vector3 Position; public float Size, Height; public int Count, Tree; }
        readonly List<Grove> _groves = new List<Grove>(64); Ladder _open, _crop, _cab, _wires; readonly Ladder[] _trees = new Ladder[2]; readonly Slot[] _treeSlot = new Slot[2]; readonly int[] _treeWanted = { -1, -1 };
        Emitter _whistle, _buffet, _house, _barn, _howl, _truss, _fence; Slot _wire, _eaves, _fencing; int _wireWanted = -1, _eavesWanted = -1, _fenceWanted = -1; Vector3 _wireAt, _eavesAt, _fenceAt; float _wireAcross = 1f, _slow, _gustRest, _upwind, _leaves = 1f, _cabMean;

        public override void Open(SoundScene s)
        {
            var f = s.Field; _open = new Ladder(f, Hearing.World, SoundGroup.Weather, 0f, "wind_open_light", "wind_open_medium", "wind_open_strong"); _crop = new Ladder(f, Hearing.World, SoundGroup.Weather, 0f, "wind_wheat_light", "wind_wheat_strong");
            _cab = new Ladder(f, Hearing.Close, SoundGroup.Weather, 0f, "wind_truck_low", "wind_truck_high"); _wires = new Ladder(f, Hearing.World, SoundGroup.Weather, 0f, "wind_wires_low", "wind_wires_high");
            for (int i = 0; i < 2; i++) { _trees[i] = new Ladder(f, Hearing.World, SoundGroup.Weather, 0f, "wind_trees_light", "wind_trees_strong"); _treeSlot[i] = default; _treeWanted[i] = -1; }
            _whistle = f.Loop("wind_door_whistle", Hearing.Close); _buffet = f.Loop("wind_window_buffet", Hearing.Close); _house = f.Loop("wind_inside_house", Hearing.Close); _barn = f.Loop("wind_inside_barn", Hearing.Close); _howl = f.Loop("wind_structure_howl", Hearing.World); _truss = f.Loop("wind_wires_low", Hearing.World); _fence = f.Loop("wind_wires_low", Hearing.World);
            _wire = _eaves = _fencing = default; _slow = 0f; _gustRest = 2f; _cabMean = 0f; Plant(s);
        }

        // Trees are gathered into groves of about fifty metres: a shelter belt is a row of them, a lone cottonwood one of its own.
        void Plant(SoundScene s)
        {
            _groves.Clear(); var trees = s.Sim.District?.Trees; if (trees == null) return; var cells = new Dictionary<long, int>();
            for (int i = 0; i < trees.Length; i++)
            {
                var t = trees[i]; long key = ((long)Mathf.FloorToInt(t.Position.X / 50f) << 32) ^ (uint)Mathf.FloorToInt(t.Position.Y / 50f); float size = t.CrownRadius * t.Height; if (size <= 0f) continue;
                var p = new Vector3(t.Position.X, (s.Sim.Terrain?.Height(t.Position.X, t.Position.Y) ?? 0f) + t.Height * 0.6f, t.Position.Y);
                if (!cells.TryGetValue(key, out int at)) { cells[key] = _groves.Count; _groves.Add(new Grove { Position = p, Size = size, Height = t.Height * 0.6f, Count = 1, Tree = i }); continue; }
                var g = _groves[at]; float w = size / (g.Size + size); g.Position = Vector3.Lerp(g.Position, p, w); g.Height = Mathf.Lerp(g.Height, t.Height * 0.6f, w); g.Size += size; g.Count++; _groves[at] = g;
            }
        }

        public override void Frame(SoundScene s)
        {
            float dt = s.SimDt; if ((_slow -= dt) <= 0f) { _slow = 0.35f; Survey(s); }
            float u = s.Speed; bool cropped = s.Crop && s.Surface != SurfaceType.Water; float stand = s.CropStanding;
            _open.Set(u, cropped ? -2.5f * stand : 0f); if (cropped) _crop.Set(u, Db.FromAmplitude(Mathf.Max(0.02f, stand))); else _crop.Silence();
            Trees(s, u); Lines(s, u); Buildings(s, u); if (s.InCab && s.Truck != null) Cab(s); else { _cab.Silence(); _whistle?.Silence(); _buffet?.Silence(); }
            if (dt > 0f) Gusts(s, dt);
        }

        void Trees(SoundScene s, float u)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!_treeSlot[i].Follow(_treeWanted[i], s.SimDt)) { _trees[i].Silence(); continue; } var g = _groves[_treeSlot[i].Id];
                // One big cottonwood is the measure; a belt of them adds up as power. Stripped limbs no longer hiss.
                _trees[i].Set(u, _treeSlot[i].Db + 5f * Mathf.Log10(Mathf.Clamp(g.Size / 90f, 0.2f, 12f)) + (i == 0 ? Db.FromAmplitude(Mathf.Max(0.1f, _leaves)) : 0f), g.Position, g.Height, Mathf.Clamp01(12f / Mathf.Max(12f, Vector3.Distance(g.Position, s.Ear))) * 0.6f);
            }
        }

        void Lines(SoundScene s, float u)
        {
            // Singing wires: vortices shed at a pitch that rises with the wind across them.
            float across = u * _wireAcross; if (_wire.Follow(_wireWanted, s.SimDt) && across > 2.5f) _wires.Set(across, _wire.Db, _wireAt, 8f, 0.25f, Mathf.Clamp(Mathf.Pow(across / Mathf.Clamp(across, 10f, 22f), 0.5f), 0.6f, 1.4f)); else _wires.Silence();
            if (_fence != null) { if (_fencing.Follow(_fenceWanted, s.SimDt) && u > 7f) _fence.Set(_fence.Sound.Spl - 9f + 45f * Mathf.Log10(u / 14f) + _fencing.Db, _fenceAt, 1f, Mathf.Clamp(1.5f * Mathf.Pow(u / 14f, 0.4f), 1.2f, 2.2f)); else _fence.Silence(); if (_fence.Placed) _fence.Radius = 1.6f; }
        }

        void Buildings(SoundScene s, float u)
        {
            bool near = _eaves.Follow(_eavesWanted, s.SimDt); var b = near ? s.Sim.Structures.Get(_eaves.Id) : null; string kind = b?.Archetype?.Id;
            bool bridge = kind != null && kind.StartsWith("bridge", System.StringComparison.Ordinal); float howl = 45f * Mathf.Log10(Mathf.Max(1f, u) / 22f) + _eaves.Db;
            if (_howl != null) { if (b != null && !bridge && u > 6f) _howl.Set(_howl.Sound.Spl + howl, _eavesAt, 5f, Mathf.Clamp(Mathf.Pow(u / 22f, 0.3f) * (b.Archetype.EaveHeight > 9f ? 0.72f : 1f), 0.6f, 1.25f)); else _howl.Silence(); }
            if (_truss != null) { if (bridge && u > 3f) { _truss.Radius = 14f; _truss.Set(_truss.Sound.Spl + 6f + 40f * Mathf.Log10(u / 14f) + _eaves.Db, _eavesAt, 5f, Mathf.Clamp(0.52f * Mathf.Pow(u / 14f, 0.35f), 0.4f, 0.8f), 2400f); } else _truss.Silence(); }
            float indoors = 42f * Mathf.Log10(Mathf.Max(1f, u) / 22f); if (_house != null) if (s.House != null && !s.Tin) _house.Set(_house.Sound.Spl + indoors + (s.RoomOpen > 0.3f ? 4f : 0f)); else _house.Silence();
            if (_barn != null) if (s.House != null && s.Tin) _barn.Set(_barn.Sound.Spl + indoors + (s.RoomOpen > 0.3f ? 4f : 0f)); else _barn.Silence();
        }

        /// <summary>Round the cab it is the wind relative to the truck that counts: head-on it only rushes, across the doors it leans, whistles and rocks.</summary>
        void Cab(SoundScene s)
        {
            Vector3 rel = s.Wind - s.TruckVelocity; float speed = rel.magnitude + 0.6f * (s.Speed - s.Resolved); if (speed < 0.5f) { _cab.Silence(); _whistle?.Silence(); _buffet?.Silence(); return; }
            Vector3 local = Quaternion.Inverse(s.TruckRotation) * rel; float side = Mathf.Abs(local.x) / Mathf.Max(0.5f, rel.magnitude), sign = Mathf.Sign(local.x); _cabMean += (speed - _cabMean) * Conv.Follow(s.SimDt, 12f);
            _cab.Set(speed, 3f * side - 1f);
            var hurt = s.Truck.PartDamage; float seal = local.x > 0f ? hurt[(int)VehiclePart.DoorFL] : hurt[(int)VehiclePart.DoorFR]; // wind from the left blows towards +x
            if (_whistle != null)
            {
                if (speed > 11f) { _whistle.Width = 0.35f; _whistle.Set(_whistle.Sound.Spl + 60f * Mathf.Log10(speed / 24f) + 9f * side - 6f + 9f * seal, s.OnTruck(-0.75f * sign, 1.55f, 0.35f), 1.5f, Mathf.Clamp(Mathf.Pow(speed / 24f, 0.32f), 0.75f, 1.3f)); _whistle.Radius = 3f; } else _whistle.Silence();
            }
            if (_buffet != null)
            {
                // An open window is a bottle blown across: strongest when half the glass is down and the air runs past the opening.
                float open = s.CabOpen, mouth = open < 0.03f ? 0f : Mathf.Sin(Mathf.Clamp01(open * 1.25f) * 2.4f); if (mouth > 0.02f && speed > 6f) _buffet.Set(_buffet.Sound.Spl + 48f * Mathf.Log10(speed / 22f) + Db.FromAmplitude(mouth) - 5f + 4f * side, Mathf.Clamp(Mathf.Pow(speed / 22f, 0.25f), 0.8f, 1.2f)); else _buffet.Silence();
            }
        }

        /// <summary>Looks a second or so upwind. When clearly stronger air is on its way there, one swell starts, timed to pass as the wind here rises.</summary>
        void Gusts(SoundScene s, float dt)
        {
            _gustRest -= dt; float mean = Mathf.Max(2f, s.Mean); Vector3 flow = s.Wind; flow.y = 0f; if (s.Resolved < 1f) return; flow /= Mathf.Max(0.1f, flow.magnitude); Vector3 at = s.Ear - flow * Mathf.Clamp(mean * 1.3f, 6f, 45f);
            float up = Conv.V(s.Sim.Weather.SampleWind(Conv.S(at), s.Height, s.Time)).magnitude + 0.7f * (s.Speed - s.Resolved), rise = up - _upwind; _upwind += rise * Conv.Follow(dt, 0.5f);
            float over = up - mean; if (_gustRest > 0f || rise < 0.1f || over < Mathf.Max(1.8f, 0.2f * mean)) return;
            _gustRest = 3.2f + 3f * s.Next(); float db = 46f * Mathf.Log10(up / 17f);
            if (s.InCab && s.CabOpen < 0.5f) { float rel = (s.Wind - s.TruckVelocity).magnitude; if (rel + over < _cabMean * 1.12f) return; s.Field.Flat(s.Bank.Pick("gust_truck"), 46f * Mathf.Log10(Mathf.Max(4f, rel + over) / 21f), Hearing.Close, SoundGroup.Weather, 0.92f + 0.16f * s.Next()); return; }
            if (s.House != null && s.RoomOpen < 0.6f) return; // indoors a gust is heard in the frame, not in the grass
            s.Field.Flat(s.Bank.Pick(s.Crop && s.CropStanding > 0.35f ? "gust_wheat" : "gust_swell"), db, Hearing.World, SoundGroup.Weather, 0.92f + 0.16f * s.Next());
        }

        /// <summary>Which grove, wire, fence and building are near enough to be heard. A few times a second is plenty.</summary>
        void Survey(SoundScene s)
        {
            var sim = s.Sim; int first = -1, second = -1; float a = 0.004f, b = 0.004f;
            for (int i = 0; i < _groves.Count; i++) { float d2 = (_groves[i].Position - s.Ear).sqrMagnitude; if (d2 > 220f * 220f) continue; float w = _groves[i].Size / (d2 + 60f); if (w > a) { second = first; b = a; first = i; a = w; } else if (w > b) { second = i; b = w; } }
            // Keep the same loop on the same grove when the two change rank.
            if (first == _treeWanted[1] || second == _treeWanted[0] && second >= 0) { int t = first; first = second; second = t; }
            _treeWanted[0] = first; _treeWanted[1] = second; if (first >= 0 && sim.Crops != null) { int t = _groves[first].Tree; _leaves = t < sim.Crops.Trees.Count ? 1f - sim.Crops.Trees[t].Defoliation : 1f; }

            _wireWanted = -1; var spans = sim.District?.PowerSpans; var nodes = sim.District?.PowerNodes;
            if (spans != null && sim.Power != null)
            {
                float best = 60f; for (int i = 0; i < spans.Length; i++)
                {
                    var d = spans[i]; if (d.Service || i >= sim.Power.Spans.Count || !sim.Power.Spans[i].Intact || (uint)d.From >= (uint)nodes.Length || (uint)d.To >= (uint)nodes.Length) continue; Vector3 p = Conv.V(nodes[d.From].Position), q = Conv.V(nodes[d.To].Position), along = q - p; along.y = 0f; float len = along.magnitude; if (len < 1f) continue; along /= len;
                    float t = Mathf.Clamp(Vector3.Dot(s.Ear - p, along), 0f, len); Vector3 near = p + along * t; near.y = p.y + nodes[d.From].Height; float dist = Vector3.Distance(near, s.Ear); if (dist >= best) continue; best = dist; _wireWanted = i; _wireAt = near; Vector3 w = s.Wind; w.y = 0f; _wireAcross = w.sqrMagnitude < 0.1f ? 0f : Mathf.Abs(Vector3.Cross(w.normalized, along).y);
                }
            }
            _eavesWanted = -1; var all = sim.Structures?.All; if (all != null && s.House == null)
            {
                float best = 42f; for (int i = 0; i < all.Count; i++)
                {
                    var h = all[i]; if (h.Archetype == null) continue; Vector3 c = Conv.V(h.Pose.Position); var half = h.Archetype.HalfExtents; float reach = Mathf.Max(half.X, half.Z); if (Mathf.Abs(c.x - s.Ear.x) > reach + 42f || Mathf.Abs(c.z - s.Ear.z) > reach + 42f) continue;
                    var local = h.Pose.InverseTransformPoint(Conv.S(s.Ear)); var edge = new Vec3(MathX.Clamp(local.X, -half.X, half.X), Mathf.Max(3f, h.Archetype.EaveHeight), MathX.Clamp(local.Z, -half.Z, half.Z)); Vector3 p = Conv.V(h.Pose.TransformPoint(edge)); float d = Vector3.Distance(p, s.Ear); if (d < best) { best = d; _eavesWanted = h.Id; _eavesAt = p; }
                }
            }
            _fenceWanted = -1; var fences = sim.District?.Fences; if (fences != null && s.House == null)
            {
                float best = 9f; var ear = new Vec2(s.Ear.x, s.Ear.z);
                for (int i = 0; i < fences.Length; i++) { var pts = fences[i].Points; if (pts == null || !fences[i].BarbedWire) continue; for (int k = 0; k + 1 < pts.Length; k++) { float d = MathX.DistanceToSegment(ear, pts[k], pts[k + 1], out float t); if (d < best) { best = d; _fenceWanted = i; Vec2 q = pts[k] + (pts[k + 1] - pts[k]) * t; _fenceAt = new Vector3(q.X, s.Ground + 1f, q.Y); } } }
            }
        }
    }
}
