using System;

namespace PrairieStatic.Sim
{
    // Fire in buildings: components that light each other, rooms that fill with heat and smoke and starve or breathe through their openings.
    public sealed partial class FireSystem
    {
        /// <summary>Heat a kilogram of air can support, MJ.</summary>
        const float AirHeat = 3.0f;
        /// <summary>Seconds in full flame that count as one unit of heat for the structure module.</summary>
        const float HeatUnit = 90f;
        // totals of the building being stepped, by room: heat MW, soot g/s, hottest node
        float[] _roomHeat = new float[8], _roomSoot = new float[8]; int[] _roomNode = new int[8];

        StructureInstance FindStructure(int id) { var all = _ctx.Structures?.All; if (all != null) for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].Id == id) return all[i]; return null; }

        /// <summary>Fire data of a building, created the first time anything heats it. -1 when the structure has no parts to burn.</summary>
        int BuildingFor(int id)
        {
            StructureInstance s = FindStructure(id); for (int i = 0; i < _buildings.Count; i++) if (_buildings[i].StructureId == id) { Refresh(_buildings[i], s); return i; }
            if (s?.Archetype?.Components == null || s.Components == null || s.Components.Length == 0) return -1; var h = new BuildingFire(s); _buildings.Add(h); FitRooms(h.Rooms); SampleAir(h, _ctx.Time); for (int r = 0; r < h.Rooms; r++) h.Heat[r] = h.Air; return _buildings.Count - 1;
        }
        /// <summary>Loading a save may have replaced the structure object; the parts are the same.</summary>
        static void Refresh(BuildingFire h, StructureInstance s) { if (s != null && !ReferenceEquals(s, h.Home) && s.Components != null && s.Components.Length >= h.Count) h.Home = s; }
        /// <summary>Drops a building that was struck or warmed and never caught, so a long storm does not collect every roof it touched.</summary>
        void Forget(int index)
        {
            int last = _buildings.Count - 1; if (index != last) { _buildings[index] = _buildings[last]; for (int i = 0; i < _nodes.Count; i++) if (_more[i].Where == Place.Building && _more[i].Building == last) _more[i].Building = index; } _buildings.RemoveAt(last);
        }
        void FitRooms(int rooms) { if (_roomHeat.Length >= rooms) return; _roomHeat = new float[rooms]; _roomSoot = new float[rooms]; _roomNode = new int[rooms]; }

        void SampleAir(BuildingFire h, double time)
        {
            if (_ctx.Weather == null) return; Vec3 p = h.Home.Pose.Position; float up = MathF.Max(3f, 0.7f * h.Top); AtmosphereSample a = _ctx.Weather.SampleAtmosphere(p + new Vec3(0f, up, 0f), up, time); if (a.Wind.IsFinite) h.Wind = a.Wind; h.Rain = a.RainRate > 0f ? MathF.Min(400f, a.RainRate) : 0f;
            if (a.Temperature > -60f && a.Temperature < 70f) { h.Air = a.Temperature; h.Dead = FireFuel.DeadMoisture(a.Temperature, Humidity(a)); }
        }

        static float Humidity(in AtmosphereSample a) => a.Dewpoint > -80f && a.Dewpoint < 45f ? FireFuel.RelativeHumidity(a.Temperature, a.Dewpoint) : 45f;

        /// <summary>
        /// Looks for the part that takes the heat. Lightning and faults run through a building, so the driest thing within reach under the strike
        /// counts even when the surface it hit is soaked; an ember or a match only touches what it lands on.
        /// </summary>
        void ExamineBuilding(int id, Vec3 position, float energy, CauseKind cause, ref Finding best)
        {
            int index = BuildingFor(id); if (index < 0) return; BuildingFire h = _buildings[index]; h.UpdateOpen(); Vec3 l = h.Home.Pose.InverseTransformPoint(position); bool current = cause == CauseKind.LightningStrike || cause == CauseKind.ElectricalFault; int inside = h.RoomAt(l);
            for (int c = 0; c < h.Count; c++)
            {
                if (!h.Burnable[c] || h.Node[c] != BuildingFire.Idle || h.Home.Components[c].Status > ComponentStatus.Loosened) continue; float away;
                if (current)
                {
                    Aabb b = h.Box[c]; float dx = MathF.Max(0f, MathF.Max(b.Min.X - l.X, l.X - b.Max.X)), dz = MathF.Max(0f, MathF.Max(b.Min.Z - l.Z, l.Z - b.Max.Z)), below = MathF.Max(0f, l.Y - b.Max.Y), above = MathF.Max(0f, b.Min.Y - l.Y); float side = MathF.Sqrt(dx * dx + dz * dz); if (side > 1.3f || below > 3.5f || above > 0.8f) continue; away = side + 0.6f * below;
                }
                else { if (!h.Reached(c) && (inside < 0 || h.Room[c] != inside)) continue; away = h.Distance(c, l); if (away > 0.9f) continue; }
                FireFuel.SolidTraits t = h.Traits[c]; float m = h.Moisture(c); var f = new Finding { Where = Place.Building, Index = c, Building = index, Fuel = new EntityRef(EntityKind.StructureComponent, id, h.Defs[c].Id), At = h.WorldOf(c), Energy = energy / (1f + 0.2f * away), Need = FireFuel.HeatToFlame(t.Heat, m, t.Extinction), Share = t.Smoulder, Moisture = m, Extinction = t.Extinction }; Weigh(ref best, ref f); if (best.Index != c || best.Where != Place.Building) continue;
                bool dry = !h.Reached(c); best.Note = f.Outcome == IgnitionOutcome.Flame ? dry ? "dry material under cover caught at once" : "the surface caught at once" : f.Outcome == IgnitionOutcome.Smolder ? dry ? "smouldering in dry material under cover, out of the rain" : "smouldering in the timber" : m >= t.Extinction ? "too wet to burn" : "not enough heat to light timber";
            }
        }

        int StartPart(int building, int c, int incident, double time, BurnState state, int causeEvent)
        {
            BuildingFire h = _buildings[building]; if (h.Node[c] != BuildingFire.Idle || _nodes.Count >= MaxNodes) return -1; ComponentDef d = h.Defs[c]; Vec3 e = h.Box[c].HalfExtents; h.Busy = true;
            var n = new FireNode { Fuel = new EntityRef(EntityKind.StructureComponent, h.StructureId, d.Id), Position = h.WorldOf(c), Radius = MathX.Clamp(MathF.Max(e.X, e.Z), 0.3f, 4f), State = state, FuelInitial = d.FuelLoad, FuelRemaining = d.FuelLoad, Moisture = h.Moisture(c), Oxygen = 1f, Temperature = state == BurnState.Flaming ? 600f : 430f, IgnitedAt = time, Sheltered = !h.Reached(c), CauseEvent = causeEvent };
            int i = AddNode(n, new BurnDetail { Where = Place.Building, Slot = c, Building = building, Incident = incident, Lit = time, Stepped = time, Vigour = 0.06f, Delay = state == BurnState.Smoldering ? MathX.Clamp(_rng.LogNormal(140f, 0.4f), 70f, 300f) : 0f }); h.Node[c] = i; _incidents.Items[incident].Parts++; return i;
        }

        /// <summary>Adds heat to an idle part and lights it when it has had enough. Water on it is boiled off first.</summary>
        void Warm(int building, int c, float dose, int from, string note)
        {
            BuildingFire h = _buildings[building]; if (!h.Burnable[c] || h.Node[c] != BuildingFire.Idle || !(dose > 0f) || h.Home.Components[c].Status > ComponentStatus.Loosened) return; FireFuel.SolidTraits t = h.Traits[c]; h.Busy = true;
            if (h.Water[c] > 0.01f) { h.Water[c] = MathF.Max(0f, h.Water[c] - 0.9f * dose); return; } float dry = 1f - h.Moisture(c) / t.Extinction; if (dry <= 0f) return; h.Preheat[c] += dose * MathF.Min(1f, 1.4f * dry); if (h.Preheat[c] < 1f || _nodes.Count >= MaxNodes) return;
            ref FireNode n = ref _nodes.Items[from]; int incident = _more[from].Incident, room = h.Room[c], ev = n.CauseEvent; h.Preheat[c] = 0f;
            if (Newsworthy(h, c)) { ev = Log(SimEventType.FireSpread, CauseKind.Fire, new EntityRef(EntityKind.StructureComponent, h.StructureId, h.Defs[c].Id), new EntityRef(EntityKind.Fire, n.Id), n.CauseEvent, h.WorldOf(c), n.HeatRelease, h.Moisture(c), room >= 0 ? h.Heat[room] : h.Air, note); _incidents.Items[incident].LastEvent = ev; }
            StartPart(building, c, incident, _ctx.Time, BurnState.Flaming, ev);
        }
        /// <summary>A house has hundreds of parts. The log gets a line when fire reaches a new room or a new kind of part, or after ten quiet seconds; the rest carry the cause of the part that lit them.</summary>
        bool Newsworthy(BuildingFire h, int c)
        {
            ulong kind = 1UL << ((int)h.Defs[c].Kind & 63); uint room = h.Room[c] >= 0 ? 1u << (h.Room[c] & 31) : 0u; if ((h.ToldKinds & kind) != 0 && (h.ToldRooms & room) == room && _ctx.Time - h.ToldAt < 10.0) return false; h.ToldKinds |= kind; h.ToldRooms |= room; h.ToldAt = _ctx.Time; return true;
        }

        // ---------------------------------------------------------------- one building, five times a second

        void StepBuilding(int index, double time)
        {
            BuildingFire h = _buildings[index]; int step = (_tick + 5 * index) / BuildingEvery; bool second = step % 5 == 0; if (!h.Busy) { if (second && h.Untouched()) Forget(index); return; } const float dt = BuildingDt; Refresh(h, FindStructure(h.StructureId)); if (second) { SampleAir(h, time); h.UpdateOpen(); }
            for (int r = 0; r < h.Rooms; r++) { _roomHeat[r] = _roomSoot[r] = 0f; _roomNode[r] = -1; }
            bool busy = false; float power = 0f; Vec3 center = Vec3.Zero; int hottest = -1; float top = 0f;
            for (int c = 0; c < h.Count; c++)
            {
                int i = h.Node[c]; if (i < 0) { if (second) DryAndCool(h, c, ref busy); continue; } busy = true; if (_nodes.Items[i].State == BurnState.BurnedOut) { _nodes.Items[i].Temperature += (h.Air - _nodes.Items[i].Temperature) * dt / 60f; continue; }
                if (_nodes.Items[i].State == BurnState.Extinguished) { CoolPart(h, c, i, time); continue; } BurnPart(index, h, c, i, time, second); float q = _nodes.Items[i].HeatRelease; power += q; center += _nodes.Items[i].Position * q; if (q > top) { top = q; hottest = i; }
            }
            h.Power = power; if (power > 0f) h.Center = center / power; for (int r = 0; r < h.Rooms; r++) StepRoom(index, h, r, second, ref busy); Mix(h); Publish(h);
            if (second && hottest >= 0 && power > 0.3f) { HeatGroundAround(h, hottest, time); HeatNeighbours(index, h, hottest); } h.Busy = busy;
        }

        void DryAndCool(BuildingFire h, int c, ref bool busy)
        {
            // Rain keeps wetting what it can reach; a breeze and a warm room dry it again.
            float rain = 0.4f * h.Rain * h.Open[c] / 3600f, warmth = h.Room[c] >= 0 ? h.Heat[h.Room[c]] : h.Air; h.Water[c] = MathX.Clamp(h.Water[c] + rain - (0.10f + 0.04f * h.Wind.Flat.Length * h.Open[c] + 0.01f * MathF.Max(0f, warmth - 30f)) / 3600f, 0f, 1.5f); if (h.Preheat[c] > 0f) { h.Preheat[c] *= 1f - 1f / 300f; if (h.Preheat[c] < 0.0005f) h.Preheat[c] = 0f; busy = true; } // small flames add well under a thousandth at a time: only the last trace is dropped
        }

        void BurnPart(int building, BuildingFire h, int c, int i, double time, bool second)
        {
            const float dt = BuildingDt; ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; ComponentDef d = h.Defs[c]; FireFuel.SolidTraits t = h.Traits[c]; ComponentState now = h.Home.Components[c]; bool away = now.Status > ComponentStatus.Loosened, down = away; Vec3 at = h.WorldOf(c); if (now.Status == ComponentStatus.Destroyed || now.Status == ComponentStatus.Burned) { h.Wear[c] = 1f; Change(i, BurnState.BurnedOut, time); return; }
            if (now.Status == ComponentStatus.Detached)
            {
                // a burning piece that has come off keeps burning where it flies and where it lands
                if (now.DebrisId > 0 && _ctx.Debris != null && _ctx.Debris.TryGet(now.DebrisId, out DebrisBody body)) { at = body.Body.Position; down = body.Resting; } else at.Y = (_ctx.Terrain != null ? _ctx.Terrain.Height(at.X, at.Z) : h.Home.Pose.Position.Y) + 0.4f;
            }
            float open = away ? 1f : h.Open[c]; int room = away ? -1 : h.Room[c]; bool outside = away || room < 0 || (d.ExposedArea > 0f && !d.Sheltered); float air = outside ? 1f : MathF.Max(open, h.Oxygen[room]), breath = outside ? 1f : MathF.Max(open, MathX.Saturate((h.Oxygen[room] - 0.45f) / 0.35f));
            n.Position = at; n.Sheltered = open < 0.2f; n.Oxygen = air; n.Moisture = h.Moisture(c);
            // Burning timber gets about 28 kW/m2 back from its own flames; rain or a hose that takes more than that away puts it out.
            float flux = h.Rain * open / 3600f, drown = flux * FireFuel.WaterHeat / 0.028f + h.Water[c] / 0.12f; if (h.Water[c] > 0f) h.Water[c] = MathF.Max(0f, h.Water[c] - 0.0108f * MathF.Max(0.15f, b.Vigour) * dt);

            if (n.State == BurnState.Smoldering)
            {
                b.Soaked = drown > 0.6f ? b.Soaked + dt : MathF.Max(0f, b.Soaked - dt); if (b.Soaked > 15f) { Change(i, BurnState.Extinguished, time); n.Temperature = 240f; return; }
                float slow = MathF.Min(n.FuelRemaining, 0.00006f * n.FuelInitial * dt), soot = slow / FireFuel.HeatContent * 1000f * 0.10f; n.FuelRemaining -= slow; n.HeatRelease = slow / dt; n.FlameHeight = 0f; n.Temperature = 480f; n.Smoke = 0.15f; b.Charred += slow / n.FuelInitial; b.Dose += 0.10f * dt / HeatUnit; Vent(h, room, outside, n.HeatRelease, soot / dt, i, at, dt); Deliver(h, c, i, 0.03f);
                b.Delay -= dt * MathX.Saturate((air - 0.30f) / 0.4f) * MathX.Saturate(1.5f * (1f - n.Moisture / t.Extinction)) * MathX.Saturate(1f - drown); if (b.Delay > 0f) return;
                Change(i, BurnState.Flaming, time); b.Vigour = 0.06f; if (b.Starved) { b.Starved = false; return; } n.CauseEvent = Log(SimEventType.FireIgnited, CauseKind.Fire, n.Fuel, new EntityRef(EntityKind.Fire, n.Id), n.CauseEvent, at, h.Power, n.Moisture, (float)(time - n.IgnitedAt), n.Sheltered ? "smoulder broke into flame under cover" : "smoulder broke into flame"); _incidents.Items[b.Incident].LastEvent = n.CauseEvent; return;
            }

            float fan = outside ? 1f + 0.04f * MathF.Min(25f, h.Wind.Flat.Length) : 1f, target = breath * MathF.Max(0f, 1f - 0.8f * drown) * MathX.Saturate(1.5f * (1f - MathF.Min(n.Moisture, 0.9f * t.Extinction) / t.Extinction) + 0.1f);
            if (b.Vigour < target) b.Vigour += b.Vigour * (1f - b.Vigour / target) * fan * dt / 28f; else b.Vigour += (target - b.Vigour) * MathF.Min(1f, dt / 12f);
            if (drown >= 1f) { b.Vigour -= dt * MathF.Min(0.25f, 0.004f + 0.03f * (drown - 1f)); if (b.Vigour < 0.02f) { Change(i, BurnState.Extinguished, time); n.Temperature = 380f; Deliver(h, c, i, 0f); return; } }
            else if (b.Vigour < 0.03f && breath < 0.05f) { Change(i, BurnState.Smoldering, time); b.Starved = true; b.Delay = 20f; return; } // starved of air: it waits, hot, for an opening

            float v = MathF.Max(0.01f, b.Vigour), burnt = MathF.Min(n.FuelRemaining, 1.7f * n.FuelInitial / t.BurnTime * v * MathF.Min(1f, 4f * n.FuelRemaining / n.FuelInitial + 0.03f) * dt), smoke = burnt / FireFuel.HeatContent * 1000f * t.Soot * (1f + 3f * (1f - breath)); n.FuelRemaining -= burnt; n.HeatRelease = burnt / dt; n.Temperature = 520f + 420f * v; n.Smoke = MathX.Saturate(smoke / dt / 25f); n.FlameHeight = Plume(n.HeatRelease, 0.6f * n.Radius);
            b.Charred += burnt / n.FuelInitial; b.Dose += v * dt / HeatUnit; h.Wear[c] = MathF.Min(1f, h.Wear[c] + v * dt / t.Fail); Vent(h, room, outside, n.HeatRelease, smoke / dt, i, at, dt); Deliver(h, c, i, 0.04f);
            if (outside || open > 0.3f) MaybeThrow(i, at + new Vec3(0f, 0.5f * n.FlameHeight + 0.5f, 0f), h.Wind, 0.05f * burnt * (0.4f + 0.06f * MathF.Min(20f, h.Wind.Flat.Length)), 3f + 0.8f * n.FlameHeight, 0.45f);
            if (!away) SpreadToTouching(building, h, c, i, v * (0.35f + 0.65f * breath), outside, second); else if (down && second && n.HeatRelease > 0.05f) DropFire(at, i, time);
            if (!away && second && outside && n.HeatRelease > 0.12f && h.Box[c].Min.Y < 1.2f) DropFire(at + (at - h.Home.Pose.Position).Flat.Normalized * 2.4f, i, time);
            n = ref _nodes.Items[i]; if (n.State == BurnState.Flaming && n.FuelRemaining < 0.25f * n.FuelInitial) Change(i, BurnState.Decaying, time); if (n.FuelRemaining > 0.02f * n.FuelInitial) return; h.Wear[c] = 1f; b.Charred = 1f; Deliver(h, c, i, 0f); Change(i, BurnState.BurnedOut, time);
        }

        /// <summary>Heat and smoke go into the room, or straight out when the part burns in the open.</summary>
        void Vent(BuildingFire h, int room, bool outside, float heat, float soot, int node, Vec3 at, float dt)
        {
            if (outside || room < 0) { int slot = SlotOf(at.X, at.Z); if (slot >= 0) AddSmoke(slot / FireGrid.Cells, soot * dt, heat * dt, at + new Vec3(0f, 1f, 0f)); return; }
            _roomHeat[room] += heat; _roomSoot[room] += soot; if (_roomNode[room] < 0 || heat > _nodes.Items[_roomNode[room]].HeatRelease) _roomNode[room] = node;
        }

        /// <summary>
        /// Passes heat and char to the structure module in portions, so it can weaken joints without being called for every flicker. Heat counts
        /// units of ninety seconds in full flame, char adds up to 1 when the part has burnt away.
        /// </summary>
        void Deliver(BuildingFire h, int c, int i, float atLeast) { ref BurnDetail b = ref _more[i]; if (b.Dose < atLeast || (b.Dose <= 0f && b.Charred <= 0f)) return; _ctx.Structures?.ApplyHeat(h.StructureId, h.Defs[c].Id, MathF.Min(1f, b.Dose), MathF.Min(1f, b.Charred), _nodes.Items[i].CauseEvent); b.Dose = b.Charred = 0f; }

        void SpreadToTouching(int building, BuildingFire h, int c, int i, float strength, bool outside, bool second)
        {
            const float dt = BuildingDt; Vec3 wind = h.Home.Pose.InverseTransformDirection(h.Wind); float u = wind.Flat.Length;
            for (int k = h.NearStart[c]; k < h.NearStart[c + 1]; k++)
            {
                int o = h.Near[k]; if (h.Home.Components[o].Status > ComponentStatus.Loosened) continue; float w = h.NearWeight[k]; if (outside && u > 2f) w *= MathX.Clamp(1f + 0.05f * Vec3.Dot((h.Box[o].Center - h.Box[c].Center).Normalized, wind), 0.4f, 2.2f); // flames lean downwind along a wall or roof
                if (h.Burnable[o]) { if (h.Node[o] == BuildingFire.Idle) Warm(building, o, strength * w * dt / h.Traits[o].Catch, i, w > 1.2f ? "flames climbed into it from below" : "caught from the part beside it"); continue; }
                float limit = HeatLimit(h.Defs[o]); if (limit <= 0f) continue; Expose(h, o, strength * w * dt / limit, i); if (second && Metal(h.Defs[o].Material)) _ctx.Structures?.ApplyHeat(h.StructureId, h.Defs[o].Id, MathF.Min(1f, strength * w / HeatUnit), 0f, _nodes.Items[i].CauseEvent);
            }
        }

        /// <summary>Seconds of full flame until a part that does not burn itself stops being a barrier or a support. 0 = it does not care.</summary>
        static float HeatLimit(ComponentDef d)
        {
            switch (d.Material)
            {
                case MaterialKind.Glass: return 25f; case MaterialKind.Drywall: return 900f; case MaterialKind.Insulation: case MaterialKind.Fabric: case MaterialKind.Plastic: return 500f; case MaterialKind.Aluminium: return 420f;
                case MaterialKind.StructuralSteel: case MaterialKind.CorrugatedSteel: case MaterialKind.Tin: case MaterialKind.StandingSeam: return 1200f; default: return 0f;
            }
        }
        static bool Metal(MaterialKind m) => m == MaterialKind.StructuralSteel || m == MaterialKind.CorrugatedSteel || m == MaterialKind.Tin || m == MaterialKind.StandingSeam || m == MaterialKind.Aluminium || m == MaterialKind.Copper;
        /// <summary>Wears out a part that does not burn. The structure module hears of it in twentieths; at the last one a pane falls out or a board comes down.</summary>
        void Expose(BuildingFire h, int c, float dose, int node)
        {
            if (h.Wear[c] >= 1f || !(dose > 0f)) return; int before = (int)(20f * h.Wear[c]); h.Wear[c] = MathF.Min(1f, h.Wear[c] + dose); int steps = (int)(20f * h.Wear[c]) - before; bool gone = h.Wear[c] >= 1f; if (steps <= 0) return; if (gone) h.UpdateOpen();
            if (!Metal(h.Defs[c].Material)) _ctx.Structures?.ApplyHeat(h.StructureId, h.Defs[c].Id, MathF.Min(1f, 0.05f * steps), gone ? 1f : h.Defs[c].Material == MaterialKind.Glass ? 0f : 0.05f * steps, _nodes.Items[node].CauseEvent);
        }

        // ---------------------------------------------------------------- rooms

        void StepRoom(int building, BuildingFire h, int r, bool second, ref bool busy)
        {
            const float dt = BuildingDt; float windward = 0f, leeward = 0f, burnt = 0f, q = _roomHeat[r]; RoomState[] rooms = h.Home.Rooms; if (rooms != null && r < rooms.Length) { windward = Positive(rooms[r].OpeningWindward); leeward = Positive(rooms[r].OpeningLeeward); }
            for (int c = 0; c < h.Count; c++) if (h.Outer[c] && h.Room[c] == r && h.Wear[c] >= 1f && h.Home.Components[c].Status <= ComponentStatus.Loosened) burnt += h.Defs[c].OpeningArea;
            // Hot gas leaves at the top of an opening and air enters below it, about half a kilogram a second per square metre. An attic draws like a
            // chimney, in at the soffits and out at the ridge, up to three times as hard once it is hot. Wind through two sides does far more.
            float leak = MathF.Max(0.02f, h.Leak[r]), draught = h.RoomDefs[r].Attic ? 0.55f + 1.1f * MathX.Saturate((h.Heat[r] - 50f) / 350f) : 0.55f, area = windward + leeward + burnt + leak, air = 0.55f * (windward + leeward + burnt) + draught * leak + 0.35f * 1.1f * h.Wind.Flat.Length * MathF.Min(windward + 0.5f * burnt, leeward + 0.5f * burnt), volume = h.Volume(r), mass = 1.1f * volume; Vec3 e = h.RoomDefs[r].HalfExtents; float walls = MathF.Max(20f, 8f * (e.X * e.Y + e.Y * e.Z + e.X * e.Z));
            h.Oxygen[r] = MathX.Clamp(h.Oxygen[r] + dt * (air * (1f - h.Oxygen[r]) - q / AirHeat) / mass, 0.05f, 1f);
            // gas temperature rise after McCaffrey, Quintiere and Harkleroad
            float rise = q < 0.002f ? 0f : MathF.Min(1050f, 6.85f * MathF.Cbrt(q * q * 1e6f / (MathF.Max(0.3f, 1.1f * area) * 0.03f * walls))), aim = h.Air + rise; h.Heat[r] += (aim - h.Heat[r]) * MathF.Min(1f, dt / (aim > h.Heat[r] ? 14f : 45f));
            float leaving = air / 1.1f * h.Smoke[r]; h.Smoke[r] = MathF.Max(0f, h.Smoke[r] + dt * (_roomSoot[r] / volume - h.Smoke[r] * (air / mass + 0.0012f)));
            if (leaving > 0.01f) { Vec3 roof = h.Home.Pose.Position + new Vec3(0f, h.Top + 0.5f, 0f); if (h.Power > 0f) { roof.X = h.Center.X; roof.Z = h.Center.Z; } int slot = SlotOf(roof.X, roof.Z); if (slot >= 0) AddSmoke(slot / FireGrid.Cells, leaving * dt, 0.7f * q * dt, roof); }
            float t = h.Heat[r]; if (t > h.Air + 4f || h.Smoke[r] > 0.002f) busy = true; int hot = _roomNode[r]; if (t < 250f || hot < 0) return;
            // Above about 550 deg C the hot layer lights everything in the room within seconds: flashover.
            float glow = MathF.Pow((t + 273f) / 873f, 4f) * dt / 22f;
            for (int c = 0; c < h.Count; c++)
            {
                if (h.Room[c] != r && h.Beyond[c] != r) continue; if (h.Burnable[c]) { if (t > 380f && h.Node[c] == BuildingFire.Idle) Warm(building, c, glow * 80f / h.Traits[c].Catch, hot, "hot gas under the ceiling lit it"); continue; }
                float limit = HeatLimit(h.Defs[c]); if (limit > 0f && (h.Defs[c].Material == MaterialKind.Glass || t > 450f)) Expose(h, c, dt * (t - 200f) / 350f / limit, hot);
            }
        }
        static float Positive(float v) => v > 0f ? MathF.Min(v, 400f) : 0f;

        /// <summary>Rooms joined by an open door or a hole in a ceiling or partition share their air, smoke and heat; round a shut door it only seeps.</summary>
        void Mix(BuildingFire h)
        {
            for (int c = 0; c < h.Count; c++)
            {
                int a = h.Room[c], b = h.Beyond[c]; if (a < 0 || b < 0) continue; float hole = h.Gap(c); if (hole <= 0f) continue; float va = h.Volume(a), vb = h.Volume(b), x = MathF.Min(0.25f, 0.4f * hole * BuildingDt / MathF.Min(va, vb)), wa = vb / (va + vb), wb = va / (va + vb);
                float o = (h.Oxygen[b] - h.Oxygen[a]) * x, s = (h.Smoke[b] - h.Smoke[a]) * x, t = (h.Heat[b] - h.Heat[a]) * x; h.Oxygen[a] += o * wa; h.Oxygen[b] -= o * wb; h.Smoke[a] += s * wa; h.Smoke[b] -= s * wb; h.Heat[a] += t * wa; h.Heat[b] -= t * wb;
            }
        }

        /// <summary>Room smoke and temperature belong to the structure's state, where views, doors and residents read them.</summary>
        static void Publish(BuildingFire h) { RoomState[] rooms = h.Home.Rooms; if (rooms == null) return; for (int r = 0; r < h.Rooms && r < rooms.Length; r++) { rooms[r].Smoke = 1f - MathF.Exp(-2.5f * h.Smoke[r]); rooms[r].Temperature = h.Heat[r]; } }

        // ---------------------------------------------------------------- out, cooling, coming back

        void CoolPart(BuildingFire h, int c, int i, double time)
        {
            const float dt = BuildingDt; ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; FireFuel.SolidTraits t = h.Traits[c]; ComponentStatus now = h.Home.Components[c].Status; if (now == ComponentStatus.Destroyed || now == ComponentStatus.Burned) { h.Wear[c] = 1f; Change(i, BurnState.BurnedOut, time); return; } // smashed or consumed since: nothing left to come back
            float open = now > ComponentStatus.Loosened ? 1f : h.Open[c]; h.Water[c] = MathF.Min(1.5f, h.Water[c] + 0.4f * h.Rain * open / 3600f * dt);
            // Char on timber stores about 9 kJ per square metre and degree. Boiling water draws on it; left alone it takes a quarter of an hour to cool.
            float boiled = MathF.Min(h.Water[c], 0.0022f * MathX.Saturate((n.Temperature - 90f) / 200f) * dt); h.Water[c] -= boiled; n.Temperature += (h.Air - n.Temperature) * dt / 800f - boiled * 2600f / 9f; n.Moisture = h.Moisture(c); n.Sheltered = open < 0.2f; n.Smoke = 0.08f * MathX.Saturate((n.Temperature - 100f) / 200f);
            if (h.Room[c] >= 0) _roomSoot[h.Room[c]] += 0.6f * n.Smoke; if (n.Temperature < 185f || h.Water[c] > 0.02f || h.Rain * open > 4f || n.Moisture > 0.7f * t.Extinction || n.FuelRemaining < 0.1f * n.FuelInitial || time - b.Out < 30.0) return;
            b.Soaked = 0f; b.Starved = false; b.Delay = MathX.Clamp(_rng.LogNormal(70f, 0.35f), 35f, 160f); Change(i, BurnState.Smoldering, time); Rekindled(i, "heat deep in the timber outlasted the water");
        }

        void WetBuildings(Vec3 position, float radius, float perArea, EntityRef by)
        {
            for (int k = 0; k < _buildings.Count; k++)
            {
                BuildingFire h = _buildings[k]; Vec3 l = h.Home.Pose.InverseTransformPoint(position); if (l.X * l.X + l.Z * l.Z > MathX.Sq(h.Radius + radius) || l.Y > h.Top + radius + 2f) continue; int inside = h.RoomAt(l);
                // a stream turned to steam in a burning room takes the heat out of the gas under the ceiling
                if (inside >= 0 && h.Heat[inside] > 110f) h.Heat[inside] = MathF.Max(110f, h.Heat[inside] - perArea * MathX.Pi * radius * radius * 2600f / (1.1f * h.Volume(inside)));
                for (int c = 0; c < h.Count; c++)
                {
                    // from outside a stream only wets what the sky could; from within it also reaches the room it is in
                    if (!h.Reached(c) && (inside < 0 || (h.Room[c] != inside && h.Beyond[c] != inside))) continue; if (h.Distance(c, l) > radius) continue; h.Water[c] = MathF.Min(1.5f, h.Water[c] + perArea); int i = h.Node[c]; if (i >= 0) _incidents.Items[_more[i].Incident].WaterBy = by;
                }
            }
        }

        // ---------------------------------------------------------------- between buildings and the land

        /// <summary>Radiant heat from flames of the given power at a distance, kW/m2. Three tenths of the heat leaves as radiation.</summary>
        static float Radiant(float megawatts, float distanceSquared) => 300f * megawatts / (12.566f * MathF.Max(1f, distanceSquared));
        /// <summary>A house well alight shines from its walls, not from its middle: how far out from the centre of the fire to measure, m.</summary>
        static float Flank(BuildingFire h) => 0.6f * h.Radius * MathX.Saturate(h.Power / 10f);

        void DropFire(Vec3 at, int from, double time)
        {
            int slot = SlotOf(at.X, at.Z); if (slot < 0 || !FireFuel.Burns(_grid.FuelAt(slot)) || _grid.Node[slot] >= 0 || _grid.Burned[slot] > 200 || _grid.Ready[slot] < 0.03f) return; int cause = _nodes.Items[from].CauseEvent, incident = _more[from].Incident; int ev = _incidents.Items[incident].Area > 0f ? cause : Log(SimEventType.FireSpread, CauseKind.Fire, new EntityRef(EntityKind.GroundCell, GroundCells.Id(at.X, at.Z)), new EntityRef(EntityKind.Fire, _nodes.Items[from].Id), cause, at, _nodes.Items[from].HeatRelease, _grid.Moisture(slot), 0f, "burning material lit the grass"); int made = StartGround(slot, Vec2.Zero, at.XZ, incident, time, time, BurnState.Flaming, ev); if (made >= 0) _incidents.Items[incident].LastEvent = ev;
        }

        /// <summary>Dry grass lights where a burning building shines more than about 11 kW/m2 on it.</summary>
        void HeatGroundAround(BuildingFire h, int from, double time)
        {
            float reach = MathF.Min(28f, MathF.Sqrt(300f * h.Power / (12.566f * 11f)) + Flank(h)); if (reach < 2f) return; int x0 = GroundCells.Index(h.Center.X - reach), x1 = GroundCells.Index(h.Center.X + reach), z0 = GroundCells.Index(h.Center.Z - reach), z1 = GroundCells.Index(h.Center.Z + reach);
            for (int iz = z0; iz <= z1; iz++) for (int ix = x0; ix <= x1; ix++) { var p = new Vec3((ix + 0.5f) * GroundCells.Size, h.Center.Y, (iz + 0.5f) * GroundCells.Size); if ((p - h.Center).SqrLength < reach * reach) DropFire(p, from, time); }
        }

        void HeatNeighbours(int index, BuildingFire h, int from)
        {
            var all = _ctx.Structures?.All; if (all == null || h.Power < 3f) return; float flank = Flank(h), reach = MathF.Sqrt(300f * h.Power / (12.566f * 12.5f)) + flank;
            for (int s = 0; s < all.Count; s++)
            {
                StructureInstance o = all[s]; if (o?.Archetype == null || o.Id == h.StructureId) continue; float half = o.Archetype.HalfExtents.X + o.Archetype.HalfExtents.Z; if ((o.Pose.Position - h.Center).Flat.Length > reach + half) continue; int b = BuildingFor(o.Id); if (b < 0) continue; BuildingFire t = _buildings[b]; Vec3 l = t.Home.Pose.InverseTransformPoint(h.Center);
                for (int c = 0; c < t.Count; c++) { if (!t.Burnable[c] || !t.Reached(c)) continue; float flux = Radiant(h.Power, MathX.Sq(MathF.Max(1f, t.Distance(c, l) - flank))); if (flux > 12.5f) Warm(b, c, (flux - 12.5f) / 30f / t.Traits[c].Catch, from, "radiant heat from the building beside it"); }
            }
        }

        /// <summary>A grass fire at the foot of a wall: tall flames over dry fuel can take hold of siding, short grass burns out before they do.</summary>
        void HeatWallsNear(int i, float seconds)
        {
            Vec3 p = _nodes.Items[i].Position + new Vec3(0f, 0.6f, 0f); float flame = _nodes.Items[i].FlameHeight; if (flame < 0.6f) return; var all = _ctx.Structures?.All; if (all == null) return;
            for (int s = 0; s < all.Count; s++)
            {
                StructureInstance o = all[s]; if (o?.Archetype == null) continue; Vec3 l = o.Pose.InverseTransformPoint(p), e = o.Archetype.HalfExtents; if (MathF.Abs(l.X) > e.X + 5f || MathF.Abs(l.Z) > e.Z + 5f) continue; int b = BuildingFor(o.Id); if (b < 0) continue; BuildingFire h = _buildings[b]; h.Busy = true; float reach = 2f + 0.7f * flame;
                for (int c = 0; c < h.Count; c++) { if (!h.Burnable[c] || !h.Reached(c)) continue; float d = h.Distance(c, l); if (d < reach) Warm(b, c, seconds * MathF.Min(1f, 0.6f * (reach - d)) / h.Traits[c].Catch, i, "grass fire reached the wall"); }
            }
        }
    }
}
