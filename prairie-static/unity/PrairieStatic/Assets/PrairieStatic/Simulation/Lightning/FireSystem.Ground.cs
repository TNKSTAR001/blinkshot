using System;

namespace PrairieStatic.Sim
{
    // Fire on the land: cells of grass, wheat and stubble, and the trees standing in them.
    public sealed partial class FireSystem
    {
        /// <summary>A fire from a single point needs about a minute before its front is wide enough to run at full speed.</summary>
        static float Growth(double since) => 0.35f + 0.65f * MathX.SmoothStep(0f, 60f, (float)since);

        /// <summary>
        /// Sets one cell alight or smouldering. inbound is the direction the front was moving when it came in, zero for a spark inside the cell, and
        /// origin the spot it came in at; lit is when this run of flames began and since the moment they reached that spot. Returns the node or -1.
        /// </summary>
        int StartGround(int slot, Vec2 inbound, Vec2 origin, int incident, double lit, double since, BurnState state, int causeEvent)
        {
            GroundFuel fuel = _grid.FuelAt(slot); if (!FireFuel.Burns(fuel) || _grid.Node[slot] >= 0 || _nodes.Count >= MaxNodes) return -1; float left = 1f - _grid.Burned[slot] / 255f; if (left < 0.2f) return -1;
            Vec3 at = _grid.Point(slot); float load = _grid.Load[slot] * left * (1f - Scoured(at)); if (load < 0.02f) return -1; FireFuel.GroundTraits t = FireFuel.Traits(fuel);
            var n = new FireNode
            {
                Fuel = new EntityRef(EntityKind.GroundCell, GroundCells.Id(at.X, at.Z)), Position = at, Radius = 0.5f * GroundCells.Size, State = state, FuelInitial = load * GroundCells.Area * FireFuel.HeatContent, Moisture = _grid.Moisture(slot), Oxygen = 1f, Temperature = state == BurnState.Flaming ? 800f : 420f, IgnitedAt = since, CauseEvent = causeEvent
            };
            n.FuelRemaining = n.FuelInitial; var b = new BurnDetail { Where = Place.Ground, Slot = slot, Building = -1, Incident = incident, Inbound = inbound, Origin = origin, Run = origin, Running = true, Lit = lit, Stepped = since };
            if (state == BurnState.Smoldering) b.Delay = MathX.Clamp(_rng.LogNormal(90f, 0.45f), 35f, 240f); int i = AddNode(n, b); _grid.Node[slot] = i; OpenDirections(i);
            ref Incident c = ref _incidents.Items[incident]; if (state == BurnState.Flaming) CountArea(ref c, load); return i;
        }
        void CountArea(ref Incident c, float load) { if (load > 0f) c.Area += GroundCells.Area; }

        /// <summary>Share of the cover a vortex has already torn away, from the ground damage map.</summary>
        float Scoured(Vec3 at) { GroundDamageMap map = _ctx.Crops?.Map; return map?.Data != null && map.ToCell(at.X, at.Z, out int x, out int z) ? 0.95f * map.Data[(z * map.Width + x) * 4 + 2] / 255f : 0f; }

        /// <summary>
        /// Looks up the sixteen neighbours once, when the cell lights, and how far each one's point is from where the flames came in. A road or river only one cell wide stops a diagonal or a knight's move as
        /// surely as a straight one: those need at least one of the two cells they pass between to be crossable.
        /// </summary>
        void OpenDirections(int i)
        {
            int slot = _more[i].Slot, row = i * FireGrid.Directions; _grid.Cell(slot, out int ix, out int iz); int passable = 0, burnable = 0; bool wall = false; var at = new Vec3(_more[i].Origin.X, _grid.Height[slot], _more[i].Origin.Y);
            for (int k = 0; k < FireGrid.Directions; k++)
            {
                int next = SlotOf(ix + FireGrid.StepX[k], iz + FireGrid.StepZ[k]); _next[row + k] = next; _progress[row + k] = 0f; _reach[row + k] = 0f; _toward[row + k] = Vec2.Zero; if (next < 0) continue;
                GroundFuel fuel = _grid.FuelAt(next); if (fuel == GroundFuel.Building && (k & 1) == 0) wall = true; if (fuel != GroundFuel.Barrier && fuel != GroundFuel.Building) passable |= 1 << k; if (!FireFuel.Burns(fuel)) continue; burnable |= 1 << k;
                Vec3 to = _grid.Point(next) - at; Vec2 flat = to.XZ; float length = MathF.Max(0.3f, flat.Length); _toward[row + k] = flat / length; _reach[row + k] = FireFuel.SlopeFactor(to.Y / length) / length;
            }
            for (int k = 0; k < FireGrid.Directions; k++) { int side = (k & 1) == 1 ? 1 : (k & 3) == 2 ? 2 : 0; if (side == 0) continue; int a = (k - side) & 15, c = (k + side) & 15; if ((passable >> a & 1) == 0 && (passable >> c & 1) == 0) burnable &= ~(1 << k); }
            _more[i].Open = (ushort)burnable; _more[i].NearWall = wall;
        }

        void StepOutdoors(int i, double time)
        {
            float dt = (float)(time - _more[i].Stepped); if (!(dt > 0f)) return; dt = MathF.Min(dt, 1f); _more[i].Stepped = time;
            if (_more[i].Where == Place.Tree) { StepTree(i, time, dt); return; }
            _grid.Pages[_more[i].Slot / FireGrid.Cells].Touched = _tick;
            switch (_nodes.Items[i].State) { case BurnState.Smoldering: SmoulderGround(i, time, dt); break; case BurnState.Flaming: case BurnState.Decaying: BurnGround(i, time, dt); break; case BurnState.Extinguished: CoolGround(i, time, dt); break; case BurnState.BurnedOut: _nodes.Items[i].Temperature += (_grid.Pages[_more[i].Slot / FireGrid.Cells].Air - _nodes.Items[i].Temperature) * MathF.Min(1f, dt / 40f); break; }
        }

        // ---------------------------------------------------------------- a flaming cell

        void BurnGround(int i, double time, float dt)
        {
            ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; int slot = b.Slot, page = slot / FireGrid.Cells, row = i * FireGrid.Directions; FireGrid.Page air = _grid.Pages[page]; // copied: lighting a neighbour can move the arrays
            FireFuel.GroundTraits t = FireFuel.Traits((GroundFuel)_grid.Fuel[slot]); float energy = n.FuelInitial, load = energy / (FireFuel.HeatContent * GroundCells.Area), film = _grid.Hose[slot];
            // Flames return about 35 kW/m2 to the fuel under them. That is what water has to beat: a hose does it in a moment, rain only as a cloudburst.
            if (film > 0f) { film = MathF.Max(0f, film - 0.035f / FireFuel.WaterHeat * dt); _grid.Hose[slot] = film; _grid.Refresh(slot); }
            float drown = 0.5f * air.Rain / 3600f * FireFuel.WaterHeat / 0.035f; n.Moisture = _grid.Moisture(slot); b.Soaked = air.Dead + film / load >= t.Extinction || drown >= 1f ? b.Soaked + dt : MathF.Max(0f, b.Soaked - dt);
            if (b.Soaked > 0.4f) { Change(i, BurnState.Extinguished, time); n.Temperature = 360f; _grid.Burned[slot] = (byte)MathF.Max(_grid.Burned[slot], 255f * (1f - n.FuelRemaining / energy)); return; }

            bool spark = b.Reborn || b.Inbound.SqrLength < 0.5f; float growth = Growth(time - b.Lit), steady = air.Head * _grid.Ready[slot] * (spark ? 1f : FireFuel.Heading(air.Stretch, Vec2.Dot(b.Inbound, air.Toward))), speed = steady * growth; bool crossing = b.Front < 1f && steady > FireFuel.CreepLimit;
            if (crossing) { float step = MathF.Min(1f - b.Front, speed * dt / (spark ? 0.5f * GroundCells.Size : GroundCells.Size)); b.Front += step; b.Pool += energy * step; b.Speed = speed; }
            float release = b.Pool * (1f - MathF.Exp(-dt / (0.5f * t.Residence))); b.Pool -= release; n.FuelRemaining = MathF.Max(0f, energy * (1f - b.Front) + b.Pool); n.HeatRelease = release / dt * (1f - 0.5f * drown);
            float strength = MathF.Sqrt(MathX.Saturate(4f * b.Pool / energy)), length = FireFuel.FlameLength(1000f * FireFuel.HeatContent * load * b.Speed); n.FlameHeight = MathF.Max(0.15f, length * strength); n.Temperature = 380f + 470f * strength;
            // soot: about a hundredth of the fuel in clean flames, several times that where wet or dying fuel smokes
            float soot = MathX.Lerp(0.045f, 0.010f, strength) * (1f + 2f * MathX.Saturate(n.Moisture / t.Extinction)); float grams = release / FireFuel.HeatContent * 1000f * soot; n.Smoke = MathX.Saturate(grams / dt / 25f); Vec3 top = n.Position + new Vec3(0f, 0.7f * n.FlameHeight + 0.5f, 0f);
            if (n.State == BurnState.Flaming && !crossing && strength < 0.35f) Change(i, BurnState.Decaying, time); int id = n.Id, incident = b.Incident, cause = n.CauseEvent; float flame = n.FlameHeight, heat = n.HeatRelease; double lit = b.Lit;
            if (!b.Marked && b.Front > 0.4f) { b.Marked = true; _ctx.Crops?.MarkBurned(n.Position.X, n.Position.Z, 2.9f, 1f); BurnedArea += GroundCells.Area; TouchTrees(slot, flame, i); }
            if (b.NearWall && (id + _tick / GroundEvery) % 4 == 0) HeatWallsNear(i, 4f * dt); AddSmoke(page, grams, release, top); MaybeThrow(i, top, new Vec3(air.Wind.X, 0f, air.Wind.Y), 0.0016f * release * MathX.Saturate((flame - 0.8f) / 2f) * MathX.Saturate(air.Wind.Length / 8f), 2.5f + 1.1f * flame, 0.12f); // scraps of stem and leaf: many, light, soon burnt out

            bool moving = false, wet = false; if (_more[i].Running && air.Head > 0.02f) RunHead(i, air, growth, dt, time);
            int open = _more[i].Open;
            for (int k = 0; k < FireGrid.Directions; k++)
            {
                if ((open >> k & 1) == 0) continue; int next = _next[row + k]; if (_grid.Node[next] >= 0 || _grid.Burned[next] > 200) { open &= ~(1 << k); continue; } _grid.Pages[next / FireGrid.Cells].Touched = _tick;
                float run = air.Head * FireFuel.Heading(air.Stretch, Vec2.Dot(_toward[row + k], air.Toward)) * _grid.Ready[next]; if (run <= FireFuel.CreepLimit) { if (_grid.Ready[next] <= 0f && FireFuel.CuringFactor(_grid.Cured[next]) > 0.02f) wet = true; continue; }
                moving = true; run *= growth; float rate = run * _reach[row + k], p = _progress[row + k] + rate * dt; if (p < 1f) { _progress[row + k] = p; continue; }
                double when = time - (p - 1f) / rate; int made = StartGround(next, _toward[row + k], _grid.Point(next).XZ, incident, lit, when, BurnState.Flaming, cause); _progress[row + k] = 1f; if (made >= 0) { open &= ~(1 << k); Milestone(made, i, run); } else if (_nodes.Count < MaxNodes) open &= ~(1 << k);
            }
            _more[i].Open = (ushort)open; if (moving && time - _nodes.Items[i].IgnitedAt < 900.0) return; if (_more[i].Pool > 0.01f * energy || crossing) return;
            if (wet) _incidents.Items[incident].Wet = true; ref FireNode end = ref _nodes.Items[i]; _grid.Burned[slot] = (byte)MathF.Max(_grid.Burned[slot], 255f * (1f - end.FuelRemaining / energy)); Change(i, BurnState.BurnedOut, time);
        }

        /// <summary>
        /// Follows the head of the fire as a point that runs straight downwind from cell to cell, so its speed and course do not depend on how the
        /// wind lies to the grid. Fresh fuel lights where the point crosses into it. The sixteen neighbours take care of flanks and rear.
        /// </summary>
        void RunHead(int i, in FireGrid.Page air, float growth, float dt, double time)
        {
            const float size = GroundCells.Size; ref BurnDetail b = ref _more[i]; int slot = b.Slot; Vec2 d = air.Toward; _grid.Cell(slot, out int ix, out int iz);
            float tx = d.X > 1e-4f ? ((ix + 1) * size - b.Run.X) / d.X : d.X < -1e-4f ? (ix * size - b.Run.X) / d.X : float.MaxValue, tz = d.Y > 1e-4f ? ((iz + 1) * size - b.Run.Y) / d.Y : d.Y < -1e-4f ? (iz * size - b.Run.Y) / d.Y : float.MaxValue; bool east = tx <= tz; float way = MathF.Max(0f, east ? tx : tz); if (!(way < 100f)) { b.Running = false; return; }
            int next = SlotOf(ix + (east ? Math.Sign(d.X) : 0), iz + (east ? 0 : Math.Sign(d.Y))); if (next < 0 || !FireFuel.Burns(_grid.FuelAt(next)) || _grid.Burned[next] > 200) { b.Running = false; return; }
            float speed = air.Head * _grid.Ready[slot] * growth * FireFuel.SlopeFactor((_grid.Height[next] - _grid.Height[slot]) / size), run = speed * dt; if (run < way) { b.Run += d * run; return; } b.Run += d * way; int other = _grid.Node[next];
            if (other >= 0) { ref BurnDetail o = ref _more[other]; b.Running = false; if (o.Running && Vec2.Dot(b.Run - o.Run, d) > 0f) o.Run = b.Run; return; } // the cell ahead already burns; whichever head is further on carries on
            if (air.Head * _grid.Ready[next] <= FireFuel.CreepLimit) return; // too wet or green ahead: it waits at the edge while this cell burns
            int made = StartGround(next, d, b.Run, b.Incident, b.Lit, time - (run - way) / speed, BurnState.Flaming, _nodes.Items[i].CauseEvent); if (made >= 0) { b.Running = false; Milestone(made, i, speed); } else if (_nodes.Count < MaxNodes) b.Running = false;
        }

        /// <summary>One FireSpread line each time an outdoor fire has grown fourfold: enough to tell its story without filling the log with cells.</summary>
        void Milestone(int node, int parent, float speed)
        {
            ref Incident c = ref _incidents.Items[_more[node].Incident]; if (c.Area < c.NextMark) return; c.NextMark *= 4f; ref FireNode n = ref _nodes.Items[node];
            c.LastEvent = n.CauseEvent = Log(SimEventType.FireSpread, CauseKind.Fire, n.Fuel, new EntityRef(EntityKind.Fire, _nodes.Items[parent].Id), c.LastEvent, n.Position, c.Area, speed, TotalHeatRelease, "burnt area m2, front speed m/s, heat MW");
        }

        // ---------------------------------------------------------------- smoulder, embers left behind, cold ground

        void SmoulderGround(int i, double time, float dt)
        {
            ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; int slot = b.Slot, page = slot / FireGrid.Cells; FireGrid.Page air = _grid.Pages[page]; FireFuel.GroundTraits t = FireFuel.Traits((GroundFuel)_grid.Fuel[slot]);
            float film = _grid.Hose[slot]; if (film > 0f) { _grid.Hose[slot] = MathF.Max(0f, film - 0.004f / FireFuel.WaterHeat * dt); _grid.Refresh(slot); }
            float m = n.Moisture = _grid.Moisture(slot), dry = 1f - m / t.Extinction; b.Soaked = dry <= 0f ? b.Soaked + dt : MathF.Max(0f, b.Soaked - dt); if (b.Soaked > 6f) { Change(i, BurnState.Extinguished, time); n.Temperature = 180f; return; }
            float burnt = 0.0006f * n.FuelInitial * dt; n.FuelRemaining = MathF.Max(0f, n.FuelRemaining - burnt); n.HeatRelease = burnt / dt; n.Smoke = 0.12f; n.FlameHeight = 0f; n.Temperature = 460f; AddSmoke(page, burnt / FireFuel.HeatContent * 1000f * 0.10f, burnt, n.Position + new Vec3(0f, 0.4f, 0f));
            // wind feeds a smoulder; damp fuel holds it back
            b.Delay -= dt * MathX.Saturate(1.6f * dry) * (0.6f + 0.08f * MathF.Min(air.Wind.Length, 15f)); if (b.Delay > 0f) return; b.Lit = time; b.Speed = 0f; Change(i, BurnState.Flaming, time); ref Incident c = ref _incidents.Items[b.Incident]; CountArea(ref c, 1f);
            c.LastEvent = n.CauseEvent = Log(SimEventType.FireIgnited, CauseKind.Fire, n.Fuel, new EntityRef(EntityKind.Fire, n.Id), n.CauseEvent, n.Position, 0f, m, (float)(time - n.IgnitedAt), "smoulder broke into flame");
        }

        /// <summary>Where water knocked the flames down the ash stays hot. If it dries before it cools, the fire comes back.</summary>
        void CoolGround(int i, double time, float dt)
        {
            ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; int slot = b.Slot; ref FireGrid.Page air = ref _grid.Pages[slot / FireGrid.Cells]; FireFuel.GroundTraits t = FireFuel.Traits((GroundFuel)_grid.Fuel[slot]);
            float water = _grid.Hose[slot] + air.Film, boiled = MathF.Min(water, 0.0022f * MathX.Saturate((n.Temperature - 90f) / 200f) * dt); if (_grid.Hose[slot] > 0f) { _grid.Hose[slot] = MathF.Max(0f, _grid.Hose[slot] - boiled); _grid.Refresh(slot); }
            // ash and stubble hold about 3 kJ per square metre and degree; boiling water takes heat out of that store
            n.Temperature += (air.Air - n.Temperature) * MathF.Min(1f, dt / 170f) - boiled * 2600f / 3f; n.Moisture = _grid.Moisture(slot); n.Smoke = 0.06f * MathX.Saturate((n.Temperature - 100f) / 200f); AddSmoke(slot / FireGrid.Cells, 0.35f * n.Smoke * dt, 0f, n.Position + new Vec3(0f, 0.3f, 0f));
            if (n.Temperature < 175f || n.Moisture > 0.75f * t.Extinction || n.FuelRemaining < 0.15f * n.FuelInitial || time - b.Out < 15.0 || air.Wind.Length < 1.5f) return;
            b.Lit = time; b.Soaked = 0f; b.Reborn = true; Change(i, BurnState.Flaming, time); Rekindled(i, "hot ash dried out and flared up");
        }
        void Rekindled(int i, string note) { ref FireNode n = ref _nodes.Items[i]; ref Incident c = ref _incidents.Items[_more[i].Incident]; c.Wet = false; c.WaterBy = EntityRef.None; c.LastEvent = n.CauseEvent = Log(SimEventType.FireRekindled, CauseKind.Fire, n.Fuel, new EntityRef(EntityKind.Fire, n.Id), Math.Max(c.LastEvent, n.CauseEvent), n.Position, n.Temperature, n.Moisture, n.FuelRemaining, note); }

        // ---------------------------------------------------------------- trees

        readonly struct TreeTraits
        {
            /// <summary>Fuel MJ per square metre of height, seconds it burns, ignition heat when dry, smoulder share, moisture of its fuel in dry weather, flame length that carries fire into it, ember share.</summary>
            public readonly float Load, BurnTime, Heat, Smoulder, Moisture, Reach, Embers;
            public TreeTraits(float load, float time, float heat, float smoulder, float moisture, float reach, float embers) { Load = load; BurnTime = time; Heat = heat; Smoulder = smoulder; Moisture = moisture; Reach = reach; Embers = embers; }
        }
        static TreeTraits TraitsOf(TreeSpecies s)
        {
            switch (s)
            {
                case TreeSpecies.RedCedar: return new TreeTraits(12f, 40f, 1.1f, 0.45f, 0.16f, 1.1f, 3f);   // resinous foliage to the ground: a torch
                case TreeSpecies.Shrub: return new TreeTraits(8f, 25f, 1.1f, 0.5f, 0.17f, 0.8f, 1f);
                case TreeSpecies.DeadSnag: return new TreeTraits(20f, 900f, 1.3f, 0.3f, 0.09f, 0.9f, 1.5f); // dry heartwood, slow
                default: return new TreeTraits(5f, 700f, 1.6f, 0.3f, 0.30f, 3.2f, 0.5f);                    // green broadleaf: only dead limbs and litter
            }
        }
        const float TreeExtinction = 0.36f;
        float TreeMoisture(int index, in TreeTraits t) { Vec2 p = _ctx.District.Trees[index].Position; int slot = SlotOf(p.X, p.Y); if (slot < 0) return t.Moisture; ref FireGrid.Page a = ref _grid.Pages[slot / FireGrid.Cells]; return t.Moisture + 0.4f * (a.Dead - 0.08f) + 0.6f * a.Film + 0.15f * MathX.Saturate(a.Rain / 20f) + 0.2f * a.Wet0; }

        void ExamineTree(int id, Vec3 position, float energy, ref Finding best)
        {
            int index = TreeIndex(id); if (index < 0) return; TreeDef d = _ctx.District.Trees[index]; TreeTraits t = TraitsOf(d.Species); float m = TreeMoisture(index, t); int burning = TreeNode(index); var self = new EntityRef(EntityKind.Tree, id); Vec3 at = TreeAt(index, 0.35f);
            if (burning != -1) { if (burning >= 0) best = new Finding { Any = true, Where = Place.Tree, Index = index, Fuel = self, At = at, Moisture = m, Note = "already burning" }; return; }
            var f = new Finding { Where = Place.Tree, Index = index, Building = -1, Fuel = self, At = at, Energy = energy, Need = FireFuel.HeatToFlame(t.Heat, m, TreeExtinction), Share = t.Smoulder, Moisture = m, Extinction = TreeExtinction }; Weigh(ref best, ref f); if (best.Where == Place.Tree && best.Any) best.Note = f.Outcome == IgnitionOutcome.Flame ? "the crown caught at once" : f.Outcome == IgnitionOutcome.Smolder ? "smouldering in dead wood" : "green wood, split but not alight";
        }
        int TreeIndex(int id) { TreeDef[] all = _ctx.District?.Trees; if (all != null) for (int i = 0; i < all.Length; i++) if (all[i].Id == id) return i; return -1; }
        /// <summary>Node of a burning tree, -2 when it has already burnt, -1 when it is untouched.</summary>
        int TreeNode(int index)
        {
            for (int i = 0; i < _nodes.Count; i++) if (_more[i].Where == Place.Tree && _more[i].Slot == index) return i; var now = _ctx.Crops?.Trees; return now != null && index < now.Count && now[index].Damage == TreeDamage.Burned ? -2 : -1;
        }
        Vec3 TreeAt(int index, float up) { TreeDef d = _ctx.District.Trees[index]; return new Vec3(d.Position.X, (_ctx.Terrain != null ? _ctx.Terrain.Height(d.Position.X, d.Position.Y) : 0f) + up * d.Height, d.Position.Y); }

        int StartTree(int index, int incident, double time, BurnState state, int causeEvent)
        {
            TreeDef d = _ctx.District.Trees[index]; TreeTraits t = TraitsOf(d.Species); var n = new FireNode { Fuel = new EntityRef(EntityKind.Tree, d.Id), Position = TreeAt(index, 0.35f), Radius = MathF.Max(0.6f, d.CrownRadius), State = state, FuelInitial = MathF.Max(5f, t.Load * d.Height * d.Height), Moisture = TreeMoisture(index, t), Oxygen = 1f, Temperature = 600f, IgnitedAt = time, CauseEvent = causeEvent };
            n.FuelRemaining = n.FuelInitial; return AddNode(n, new BurnDetail { Where = Place.Tree, Slot = index, Building = -1, Incident = incident, Lit = time, Stepped = time, Vigour = 0.08f, Delay = state == BurnState.Smoldering ? MathX.Clamp(_rng.LogNormal(160f, 0.4f), 80f, 360f) : 0f });
        }

        /// <summary>Flames passing under a tree carry into it when they are long enough to reach its lowest dry growth.</summary>
        void TouchTrees(int slot, float flame, int from)
        {
            FireGrid.Page p = _grid.Pages[slot / FireGrid.Cells]; for (int k = 0; k < p.TreeCount; k++)
            {
                int index = _grid.Trees[p.TreeStart + k]; TreeDef d = _ctx.District.Trees[index]; if (_grid.Find(GroundCells.Index(d.Position.X), GroundCells.Index(d.Position.Y)) != slot) continue; TreeTraits t = TraitsOf(d.Species); if (flame < t.Reach || TreeMoisture(index, t) > TreeExtinction || TreeNode(index) != -1 || _nodes.Count >= MaxNodes) continue;
                int incident = _more[from].Incident, ev = Log(SimEventType.FireSpread, CauseKind.Fire, new EntityRef(EntityKind.Tree, d.Id), new EntityRef(EntityKind.Fire, _nodes.Items[from].Id), _nodes.Items[from].CauseEvent, TreeAt(index, 0.3f), flame, TreeMoisture(index, t), 0f, "grass fire climbed into the tree"); StartTree(index, incident, _ctx.Time, d.Species == TreeSpecies.RedCedar || d.Species == TreeSpecies.Shrub ? BurnState.Flaming : BurnState.Smoldering, ev);
            }
        }

        void StepTree(int i, double time, float dt)
        {
            ref FireNode n = ref _nodes.Items[i]; ref BurnDetail b = ref _more[i]; TreeDef d = _ctx.District.Trees[b.Slot]; TreeTraits t = TraitsOf(d.Species); int slot = SlotOf(d.Position.X, d.Position.Y); if (slot < 0) { Change(i, BurnState.BurnedOut, time); return; }
            int page = slot / FireGrid.Cells; FireGrid.Page air = _grid.Pages[page]; _grid.Pages[page].Touched = _tick; n.Moisture = TreeMoisture(b.Slot, t); float film = _grid.Hose[slot];
            if (n.State == BurnState.BurnedOut || n.State == BurnState.Extinguished) { n.Temperature += (air.Air - n.Temperature) * MathF.Min(1f, dt / 90f); return; }
            // rain and hoses reach a tree from every side
            float drown = air.Rain / 3600f * FireFuel.WaterHeat / 0.028f + film / 0.15f; b.Soaked = drown >= 1f || n.Moisture > TreeExtinction ? b.Soaked + dt : MathF.Max(0f, b.Soaked - dt); if (b.Soaked > (n.State == BurnState.Smoldering ? 20f : 8f)) { Change(i, BurnState.Extinguished, time); n.Temperature = 250f; return; }
            if (n.State == BurnState.Smoldering)
            {
                float slow = 0.0002f * n.FuelInitial * dt; n.FuelRemaining -= slow; n.HeatRelease = slow / dt; n.Smoke = 0.15f; AddSmoke(page, slow / FireFuel.HeatContent * 1000f * 0.10f, slow, n.Position); b.Delay -= dt * MathX.Saturate(1.5f * (1f - n.Moisture / TreeExtinction)) * (0.6f + 0.05f * MathF.Min(air.Wind.Length, 15f)); if (b.Delay > 0f) return;
                Change(i, BurnState.Flaming, time); _incidents.Items[b.Incident].LastEvent = n.CauseEvent = Log(SimEventType.FireIgnited, CauseKind.Fire, n.Fuel, new EntityRef(EntityKind.Fire, n.Id), n.CauseEvent, n.Position, 0f, n.Moisture, (float)(time - n.IgnitedAt), "smoulder broke into flame"); return;
            }
            b.Vigour += (MathF.Max(0f, 1f - 0.8f * drown) - b.Vigour) * MathF.Min(1f, dt * 6f / t.BurnTime); float peak = 1.7f * n.FuelInitial / t.BurnTime, burnt = MathF.Min(n.FuelRemaining, peak * b.Vigour * MathF.Min(1f, 4f * n.FuelRemaining / n.FuelInitial + 0.02f) * dt); n.FuelRemaining -= burnt; n.HeatRelease = burnt / dt;
            n.FlameHeight = Plume(n.HeatRelease, n.Radius); n.Temperature = 850f; float grams = burnt / FireFuel.HeatContent * 1000f * 0.02f; n.Smoke = MathX.Saturate(grams / dt / 25f); AddSmoke(page, grams, burnt, n.Position + new Vec3(0f, 0.5f * d.Height, 0f)); MaybeThrow(i, n.Position + new Vec3(0f, 0.6f * d.Height, 0f), new Vec3(air.Wind.X, 0f, air.Wind.Y), 0.0045f * t.Embers * burnt, 4f + 0.6f * n.FlameHeight, 0.35f);
            float spent = 1f - n.FuelRemaining / n.FuelInitial; if (spent > 0.75f && n.State == BurnState.Flaming) Change(i, BurnState.Decaying, time); if (!b.Marked && spent > 0.3f) { b.Marked = true; _ctx.Crops?.DamageTree(b.Slot < _ctx.District.Trees.Length ? d.Id : 0, TreeDamage.Burned, 0f, new EntityRef(EntityKind.Fire, n.Id), CauseKind.Fire, n.CauseEvent); }
            int cause = n.CauseEvent, incident = b.Incident; bool drops = n.HeatRelease > 0.4f && (n.Id + _tick / GroundEvery) % 10 == 0, gone = spent > 0.98f; if (drops && _grid.Node[slot] < 0 && FireFuel.Burns(_grid.FuelAt(slot)) && _grid.Ready[slot] > 0.02f && _grid.Burned[slot] < 200) { int made = StartGround(slot, Vec2.Zero, d.Position, incident, time, time, BurnState.Flaming, cause); if (made >= 0) Milestone(made, i, 0f); }
            if (gone) Change(i, BurnState.BurnedOut, time);
        }

        /// <summary>Height of a free-standing flame, m, from its heat in MW and radius (Heskestad).</summary>
        static float Plume(float megawatts, float radius) => MathX.Clamp(0.235f * MathF.Pow(MathF.Max(0f, megawatts) * 1000f, 0.4f) - 1.02f * 1.4f * radius, 0.25f * MathF.Sqrt(MathF.Max(0f, megawatts)), 25f);
    }
}
