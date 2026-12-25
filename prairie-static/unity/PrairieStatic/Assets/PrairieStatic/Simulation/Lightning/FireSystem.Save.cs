using System;

namespace PrairieStatic.Sim
{
    // What a fire has done and is doing. Terrain, fuel classes, building geometry and spread factors are worked out again on load.
    public sealed partial class FireSystem
    {
        public void Save(SaveNode node)
        {
            node.Set("version", 1).Set("rng", _rng).Set("tick", _tick).Set("nextId", _nextId).Set("heat", TotalHeatRelease).Set("burnedArea", BurnedArea).Set("loose", _loose).Set("flamesMin", _flames.Min).Set("flamesMax", _flames.Max);
            var w = new PackWriter(); w.Int(_grid.PageCount); for (int p = 0; p < _grid.PageCount; p++) SavePage(w, p); node.SetBytes("ground", w.ToArray());
            w = new PackWriter(); w.Int(_incidents.Count); for (int i = 0; i < _incidents.Count; i++) { Incident c = _incidents.Items[i]; w.Int(c.LastEvent); w.Double(c.Started); w.Float(c.Area); w.Float(c.NextMark); w.Int(c.Active); w.Int(c.Parts); w.Bool(c.Wet); w.Entity(c.WaterBy); w.Vec(c.At); } node.SetBytes("incidents", w.ToArray());
            w = new PackWriter(); w.Int(_buildings.Count); for (int i = 0; i < _buildings.Count; i++) SaveBuilding(w, _buildings[i]); node.SetBytes("buildings", w.ToArray());
            w = new PackWriter(); w.Int(_nodes.Count); for (int i = 0; i < _nodes.Count; i++) SaveNodeAt(w, i); node.SetBytes("nodes", w.ToArray());
            w = new PackWriter(); w.Int(_embers.Flakes.Count); for (int i = 0; i < _embers.Flakes.Count; i++) { EmberState e = _embers.Flakes.Items[i]; EmberField.Origin o = _embers.From[i]; w.Vec(e.Position); w.Vec(e.Velocity); w.Float(e.Mass); w.Float(e.Life); w.Vec(o.Air); w.Float(o.Lift); w.Float(o.Sink); w.Int(o.Node); w.Int(o.Incident); w.Int(o.Event); } node.SetBytes("embers", w.ToArray());
            w = new PackWriter(); w.Int(_smoke.Puffs.Count); for (int i = 0; i < _smoke.Puffs.Count; i++) { SmokeField.Puff p = _smoke.Puffs.Items[i]; w.Vec(p.Position); w.Float(p.Width); w.Float(p.Depth); w.Float(p.Mass); w.Float(p.Age); w.Float(p.Buoyancy); w.Float(p.Ground); w.Vec(p.Air); } node.SetBytes("smoke", w.ToArray());
            w = new PackWriter(); w.Int(_roads.Length); for (int i = 0; i < _roads.Length; i++) { w.Bool(_roads[i].Mine); w.Double(_roads[i].Trouble); w.Int(_roads[i].Event); } node.SetBytes("roads", w.ToArray());
        }

        public void Load(SaveNode node)
        {
            Init(_ctx); node.GetRandom("rng", _rng); _tick = node.GetInt("tick"); _nextId = node.GetInt("nextId", 1); TotalHeatRelease = node.GetFloat("heat"); BurnedArea = node.GetFloat("burnedArea"); _loose = node.GetBool("loose"); _flames = new Aabb(node.GetVec3("flamesMin", Aabb.Empty.Min), node.GetVec3("flamesMax", Aabb.Empty.Max));
            byte[] ground = node.GetBytes("ground"); if (ground == null) return; var r = new PackReader(ground); for (int p = 0, n = r.Int(); p < n; p++) LoadPage(r, p);
            r = new PackReader(node.GetBytes("incidents")); for (int i = 0, n = r.Int(); i < n; i++) _incidents.Add(new Incident { LastEvent = r.Int(), Started = r.Double(), Area = r.Float(), NextMark = r.Float(), Active = r.Int(), Parts = r.Int(), Wet = r.Bool(), WaterBy = r.Entity(), At = r.Vec() });
            r = new PackReader(node.GetBytes("buildings")); int count = r.Int(); var map = new int[count]; for (int i = 0; i < count; i++) map[i] = LoadBuilding(r);
            r = new PackReader(node.GetBytes("nodes")); for (int i = 0, n = r.Int(); i < n; i++) LoadNode(r, map); _active = 0; for (int i = 0; i < _incidents.Count; i++) _incidents.Items[i].Active = 0; // counted again, in case something that burned is no longer in the district
            for (int i = 0; i < _nodes.Count; i++) if (Alight(_nodes.Items[i].State)) { _active++; _incidents.Items[_more[i].Incident].Active++; }
            r = new PackReader(node.GetBytes("embers")); for (int i = 0, n = r.Int(); i < n; i++) { var e = new EmberState { Position = r.Vec(), Velocity = r.Vec(), Mass = r.Float(), Life = r.Float() }; var o = new EmberField.Origin { Air = r.Vec(), Lift = r.Float(), Sink = r.Float(), Node = r.Int(), Incident = r.Int(), Event = r.Int() }; if (!_embers.Full) _embers.From[_embers.Flakes.Add(e)] = o; }
            r = new PackReader(node.GetBytes("smoke")); for (int i = 0, n = r.Int(); i < n; i++) _smoke.Puffs.Add(new SmokeField.Puff { Position = r.Vec(), Width = r.Float(), Depth = r.Float(), Mass = r.Float(), Age = r.Float(), Buoyancy = r.Float(), Ground = r.Float(), Air = r.Vec() }); _smoke.Measure();
            r = new PackReader(node.GetBytes("roads")); _roads = new RoadWatch[r.Int()]; for (int i = 0; i < _roads.Length; i++) _roads[i] = new RoadWatch { Mine = r.Bool(), Trouble = r.Double(), Event = r.Int() };
            for (int i = 0; i < _buildings.Count; i++) Publish(_buildings[i]);
        }

        void SavePage(PackWriter w, int page)
        {
            ref FireGrid.Page p = ref _grid.Pages[page]; w.Int(p.X); w.Int(p.Z); w.Float(p.Wind.X); w.Float(p.Wind.Y); w.Float(p.Rain); w.Float(p.Dead); w.Float(p.Air); w.Float(p.Film); w.Float(p.Wet0); w.Float(p.Wet1); w.Float(p.Wet2); w.Float(p.Wet3); w.Int(p.Touched); w.Float(p.SmokeMass); w.Float(p.SmokeHeat); w.Vec(p.SmokeAt); w.Double(p.SmokeSince); w.Double(p.Sampled);
            int first = page * FireGrid.Cells, wet = 0; for (int i = 0; i < FireGrid.Cells; i++) { w.Byte(_grid.Burned[first + i]); if (_grid.Hose[first + i] > 0f) wet++; } w.Byte((byte)wet); for (int i = 0; i < FireGrid.Cells; i++) if (_grid.Hose[first + i] > 0f) { w.Byte((byte)i); w.Float(_grid.Hose[first + i]); }
        }
        void LoadPage(PackReader r, int page)
        {
            _grid.AddPage(r.Int(), r.Int()); ref FireGrid.Page p = ref _grid.Pages[page]; p.Wind.X = r.Float(); p.Wind.Y = r.Float(); p.Rain = r.Float(); p.Dead = r.Float(); p.Air = r.Float(); p.Film = r.Float(); p.Wet0 = r.Float(); p.Wet1 = r.Float(); p.Wet2 = r.Float(); p.Wet3 = r.Float(); p.Touched = r.Int(); p.SmokeMass = r.Float(); p.SmokeHeat = r.Float(); p.SmokeAt = r.Vec(); p.SmokeSince = r.Double(); p.Sampled = r.Double();
            int first = page * FireGrid.Cells; for (int i = 0; i < FireGrid.Cells; i++) _grid.Burned[first + i] = r.Byte(); for (int k = 0, wet = r.Byte(); k < wet; k++) { int i = r.Byte() & 63; _grid.Hose[first + i] = r.Float(); } _grid.SetPace(page);
        }

        static void SaveBuilding(PackWriter w, BuildingFire h)
        {
            w.Int(h.StructureId); w.Int(h.Count); w.Int(h.Rooms); w.Vec(h.Wind); w.Float(h.Rain); w.Float(h.Dead); w.Float(h.Air); w.Float(h.Power); w.Vec(h.Center); w.Bool(h.Busy); w.UInt((uint)h.ToldKinds); w.UInt((uint)(h.ToldKinds >> 32)); w.UInt(h.ToldRooms); w.Double(h.ToldAt);
            for (int c = 0; c < h.Count; c++) w.Bool(h.Node[c] == BuildingFire.Spent); w.Floats(h.Preheat, 0, h.Count); w.Floats(h.Water, 0, h.Count); w.Floats(h.Wear, 0, h.Count); w.Floats(h.Open, 0, h.Count); w.Floats(h.Heat, 0, h.Rooms); w.Floats(h.Smoke, 0, h.Rooms); w.Floats(h.Oxygen, 0, h.Rooms);
        }
        /// <summary>Returns the building's index, or -1 when that structure no longer exists or has changed shape since the save.</summary>
        int LoadBuilding(PackReader r)
        {
            int id = r.Int(), count = r.Int(), rooms = r.Int(); StructureInstance s = FindStructure(id); BuildingFire h = s?.Archetype?.Components != null && s.Components != null && s.Components.Length > 0 ? new BuildingFire(s) : null; bool fits = h != null && h.Count == count && h.Rooms == rooms; Vec3 wind = r.Vec(); float rain = r.Float(), dead = r.Float(), air = r.Float(), power = r.Float(); Vec3 center = r.Vec(); bool busy = r.Bool(); ulong kinds = r.UInt(); kinds |= (ulong)r.UInt() << 32; uint told = r.UInt(); double at = r.Double();
            var spent = new bool[count]; for (int c = 0; c < count; c++) spent[c] = r.Bool(); var parts = new float[4][]; for (int k = 0; k < 4; k++) { parts[k] = new float[count]; r.Floats(parts[k], 0, count); } var gas = new float[3][]; for (int k = 0; k < 3; k++) { gas[k] = new float[rooms]; r.Floats(gas[k], 0, rooms); }
            if (!fits) return -1; h.Wind = wind; h.Rain = rain; h.Dead = dead; h.Air = air; h.Power = power; h.Center = center; h.Busy = busy; h.ToldKinds = kinds; h.ToldRooms = told; h.ToldAt = at; for (int c = 0; c < count; c++) h.Node[c] = spent[c] ? BuildingFire.Spent : BuildingFire.Idle;
            Array.Copy(parts[0], h.Preheat, count); Array.Copy(parts[1], h.Water, count); Array.Copy(parts[2], h.Wear, count); Array.Copy(parts[3], h.Open, count); Array.Copy(gas[0], h.Heat, rooms); Array.Copy(gas[1], h.Smoke, rooms); Array.Copy(gas[2], h.Oxygen, rooms); FitRooms(rooms); _buildings.Add(h); return _buildings.Count - 1;
        }

        void SaveNodeAt(PackWriter w, int i)
        {
            ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; w.Int(n.Id); w.Entity(n.Fuel); w.Vec(n.Position); w.Float(n.Radius); w.Byte((byte)n.State); w.Float(n.HeatRelease); w.Float(n.FuelRemaining); w.Float(n.FuelInitial); w.Float(n.Moisture); w.Float(n.Smoke); w.Float(n.FlameHeight); w.Float(n.Oxygen); w.Float(n.Temperature); w.Double(n.IgnitedAt); w.Bool(n.Sheltered); w.Int(n.CauseEvent);
            w.Byte((byte)b.Where); w.Int(b.Slot); w.Int(b.Building); w.Int(b.Incident); w.Float(b.Front); w.Float(b.Pool); w.Float(b.Speed); w.Float(b.Inbound.X); w.Float(b.Inbound.Y); w.Float(b.Origin.X); w.Float(b.Origin.Y); w.Float(b.Run.X); w.Float(b.Run.Y); w.Int(b.Open); w.Byte((byte)((b.NearWall ? 1 : 0) | (b.Marked ? 2 : 0) | (b.Reborn ? 4 : 0) | (b.Starved ? 8 : 0) | (b.Running ? 16 : 0))); w.Float(b.Vigour); w.Float(b.Dose); w.Float(b.Charred); w.Float(b.Delay); w.Float(b.Soaked); w.Double(b.Lit); w.Double(b.Stepped); w.Double(b.Out);
            if (b.Where == Place.Ground) for (int k = 0; k < FireGrid.Directions; k++) if ((b.Open >> k & 1) != 0) w.Float(_progress[i * FireGrid.Directions + k]);
        }
        void LoadNode(PackReader r, int[] buildings)
        {
            var n = new FireNode { Id = r.Int(), Fuel = r.Entity(), Position = r.Vec(), Radius = r.Float(), State = (BurnState)r.Byte(), HeatRelease = r.Float(), FuelRemaining = r.Float(), FuelInitial = r.Float(), Moisture = r.Float(), Smoke = r.Float(), FlameHeight = r.Float(), Oxygen = r.Float(), Temperature = r.Float(), IgnitedAt = r.Double(), Sheltered = r.Bool(), CauseEvent = r.Int() };
            var b = new BurnDetail { Where = (Place)r.Byte(), Slot = r.Int(), Building = r.Int(), Incident = r.Int(), Front = r.Float(), Pool = r.Float(), Speed = r.Float(), Inbound = new Vec2(r.Float(), r.Float()), Origin = new Vec2(r.Float(), r.Float()), Run = new Vec2(r.Float(), r.Float()), Open = (ushort)r.Int() }; byte flags = r.Byte(); b.NearWall = (flags & 1) != 0; b.Marked = (flags & 2) != 0; b.Reborn = (flags & 4) != 0; b.Starved = (flags & 8) != 0; b.Running = (flags & 16) != 0; b.Vigour = r.Float(); b.Dose = r.Float(); b.Charred = r.Float(); b.Delay = r.Float(); b.Soaked = r.Float(); b.Lit = r.Double(); b.Stepped = r.Double(); b.Out = r.Double();
            int row = _nodes.Count * FireGrid.Directions; bool lost = _nodes.Count >= MaxNodes; if (b.Where == Place.Building) { b.Building = b.Building >= 0 && b.Building < buildings.Length ? buildings[b.Building] : -1; lost |= b.Building < 0; } else if (b.Where == Place.Tree) { TreeDef[] trees = _ctx.District?.Trees; lost |= trees == null || (uint)b.Slot >= (uint)trees.Length; } lost |= (uint)b.Incident >= (uint)_incidents.Count;
            if (!lost) { int i = _nodes.Add(n); _more[i] = b; Link(i); if (b.Where == Place.Ground) { _grid.FuelAt(b.Slot); OpenDirections(i); _more[i].Open = b.Open; _more[i].NearWall = b.NearWall; } }
            if (b.Where == Place.Ground) for (int k = 0; k < FireGrid.Directions; k++) if ((b.Open >> k & 1) != 0) { float p = r.Float(); if (!lost) _progress[row + k] = p; }
        }
    }
}
