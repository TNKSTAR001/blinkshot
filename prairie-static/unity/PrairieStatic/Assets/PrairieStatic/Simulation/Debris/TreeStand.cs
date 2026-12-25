using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Every tree in the district: leaves and limbs go gradually, which sheds load; then the trunk or the roots fail and the tree falls downwind
    /// as a real pendulum, taking whatever wires, roofs, fences and vehicles its trunk sweeps through.
    /// </summary>
    internal sealed class TreeStand
    {
        const float CalmSpeed = 13f;         // m/s near the ground; below this trees cost one table lookup
        const int Slot = 6;                  // ticks between load updates of one tree
        const float RestAngle = 1.46f;       // rad, a fallen crown props its trunk a few degrees off the ground
        const float GustPeak = 1.2f;         // share of the unresolved gust spread that lasts long enough to bend a tree
        const float Sway = 1.18f;            // dynamic overshoot of a swaying crown over the static load

        struct Body
        {
            // from the definition and seed
            public float Ground, Trunk, Roots, Sail, Arm, Mass, Leaf, Limb, Break;
            // live
            public float Load, FallRate, Push, Shed; public int Crown, Stub, FallEvent; public EntityRef Struck; public bool Falling, FromRoot;
        }

        readonly SimContext _ctx; readonly GroundMarch _march; readonly WindAttribution _blame; readonly FenceLines _fences; readonly RoadHazards _roads = new RoadHazards(ClosureReason.Debris);
        public readonly TreeDef[] Defs; public readonly TreeState[] States; readonly Body[] _b; readonly System.Collections.Generic.Dictionary<int, int> _index;

        public TreeStand(SimContext ctx, GroundMarch march, WindAttribution blame, FenceLines fences)
        {
            _ctx = ctx; _march = march; _blame = blame; _fences = fences; Defs = ctx.District?.Trees ?? Array.Empty<TreeDef>(); States = new TreeState[Defs.Length]; _b = new Body[Defs.Length]; _index = new System.Collections.Generic.Dictionary<int, int>(Defs.Length);
            for (int i = 0; i < Defs.Length; i++)
            {
                TreeDef d = Defs[i]; TreeTraits t = TreeTraits.For(d.Species); float h = MathF.Max(1f, d.Height), r = MathF.Max(0.02f, d.TrunkRadius), depth = t.CrownDepth * h, width = 2f * MathF.Max(0.3f, d.CrownRadius);
                float top = MathF.Max(0.3f, h - TreeTraits.BreakHeight(d));
                _b[i] = new Body
                {
                    Ground = ctx.Terrain != null ? ctx.Terrain.Height(d.Position.X, d.Position.Y) : 0f,
                    // section modulus of the stem at the break, tapering linearly to a third of its diameter at the tip
                    Trunk = t.Rupture * MathX.Pi / 4f * MathX.Cube(r * (1f - 0.67f * (h - top) / h)) * TreeTraits.Vary(d.Seed, 1u, 0.17f),
                    Roots = t.Anchorage * h * MathX.Sq(2f * r) * TreeTraits.Vary(d.Seed, 2u, 0.20f),
                    Sail = MathX.Pi / 4f * width * depth, Arm = h - 0.52f * depth, Break = h - top,
                    Mass = 0.42f * MathX.Pi * r * r * h * t.Density * 1.6f, // stem volume by form factor, limbs and leaves add 60 %
                    Leaf = t.LeafMedian * TreeTraits.Vary(d.Seed, 3u, 0.08f), Limb = t.LimbMedian * TreeTraits.Vary(d.Seed, 4u, 0.09f)
                };
                if (!_index.ContainsKey(d.Id)) _index.Add(d.Id, i);
            }
            RegisterAll();
        }
        public bool TryIndex(int id, out int index) => _index.TryGetValue(id, out index);

        public void Tick(int tick, float dt)
        {
            for (int i = 0; i < _b.Length; i++)
            {
                if (_b[i].Falling) { Fall(i, dt); continue; }
                if ((tick + i) % Slot != 0) continue;
                if (States[i].Fallen) { if (States[i].LeanAngle < 1.2f && (tick + i) % (Slot * 10) == 0) SettleFurther(i); continue; }
                float near = _march.RecentWind(Defs[i].Position.X, Defs[i].Position.Y);
                if (near < 0f ? (tick + i) % (Slot * 10) != 0 && _b[i].Load <= 0f : near < CalmSpeed) { _b[i].Load = 0f; continue; }
                Bend(i, dt * Slot);
            }
        }

        void Bend(int i, float dt)
        {
            if (_ctx.Weather == null) return;
            ref Body b = ref _b[i]; ref TreeState s = ref States[i]; TreeDef d = Defs[i]; TreeTraits t = TreeTraits.For(d.Species);
            var p = new Vec3(d.Position.X, b.Ground + b.Arm, d.Position.Y); AtmosphereSample a = _ctx.Weather.SampleAtmosphere(p, b.Arm, _ctx.Time);
            float v = a.Wind.Flat.Length + GustPeak * a.Turbulence; if (!(v > 8f)) { b.Load = 0f; return; }

            // Leaves and limbs: each speed strips the weaker ones and leaves the rest, faster the harder it blows.
            float leaves = CropTraits.NormalCdf((v - b.Leaf) / (0.17f * b.Leaf)), limbs = CropTraits.NormalCdf((v - b.Limb) / (0.19f * b.Limb)), pace = 0.35f * MathX.Sq(v / b.Limb);
            if (a.HailSize > 25f && a.HailRate > 4f) leaves = MathF.Max(leaves, MathX.Saturate((a.HailSize - 20f) / 60f)); // big stones strip foliage without wind
            if (leaves > s.Defoliation) s.Defoliation += (leaves - s.Defoliation) * (1f - MathF.Exp(-2f * pace * dt));
            float before = s.LimbLoss; if (limbs > s.LimbLoss) s.LimbLoss += (limbs - s.LimbLoss) * (1f - MathF.Exp(-pace * dt));

            float streamed = t.Drag * (v > 10f ? MathF.Pow(v / 10f, -t.Streaming) : 1f), sail = b.Sail * (1f - 0.55f * s.Defoliation) * (1f - 0.85f * s.LimbLoss);
            float q = 0.5f * (a.Density > 0.2f ? a.Density : SimConstants.RhoSurface) * v * v, stem = 0.6f * d.Height * 1.4f * d.TrunkRadius; // bare trunk as a rough cylinder
            float crown = q * streamed * sail * Sway, shaft = q * stem * Sway;
            float atRoot = crown * b.Arm + shaft * 0.5f * d.Height, atBreak = crown * MathF.Max(0.1f, b.Arm - b.Break) + shaft * MathF.Max(0f, 0.5f * d.Height - b.Break);
            float soil = _ctx.Ground != null ? MathX.Saturate(_ctx.Ground.SoilMoisture(d.Position.X, d.Position.Y)) : 0.2f, roots = b.Roots * (1.12f - 0.58f * soil); // saturated soil keeps about half its grip
            float root = atRoot / roots, trunk = atBreak / b.Trunk, demand = MathF.Max(root, trunk); b.Load += (demand - b.Load) * MathX.Approach(dt, demand > b.Load ? 0.6f : 1.2f);

            // A root plate starts to lift before it lets go: a lasting lean of up to twelve degrees.
            if (root > 0.8f && root < 1.2f && d.Species != TreeSpecies.Shrub) { s.LeanAngle = MathF.Max(s.LeanAngle, MathF.Min(0.21f, s.LeanAngle + (root - 0.8f) * 0.12f * dt)); s.LeanHeading = MathX.Bearing(a.Wind.XZ); }

            if (b.Load >= 1f && d.Species != TreeSpecies.Shrub)
            {
                _blame.Resolve(a, p, _ctx, out EntityRef by, out int cause); b.Push = 0.5f * demand * MathF.Min(b.Roots, b.Trunk) / Inertia(b.Mass, d.Height);
                Topple(i, root >= trunk ? TreeDamage.Uprooted : TreeDamage.TrunkSnapped, MathX.Bearing(a.Wind.XZ), by, CauseKind.Wind, cause, v); return;
            }
            TreeDamage reached = s.LimbLoss > 0.2f ? TreeDamage.LimbsBroken : s.Defoliation > 0.4f ? TreeDamage.LeavesStripped : TreeDamage.None;
            if (reached > s.Damage)
            {
                _blame.Resolve(a, p, _ctx, out EntityRef by, out int cause);
                s.Damage = reached; s.LastEvent = Log(i, reached, by, a.HailSize > 25f && v < b.Leaf * 0.7f ? CauseKind.Hail : CauseKind.Wind, cause, v);
            }
            b.Shed += s.LimbLoss - before; if (b.Shed > 0.22f && d.Height > 5f) { b.Shed -= 0.22f; ThrowLimb(i, a); }
            if (s.LimbLoss > 0.6f && b.Crown != 0) { _ctx.Collision?.Remove(b.Crown); b.Crown = 0; } // a stripped crown hides and shelters nothing
        }
        static float Inertia(float mass, float length) => MathF.Max(1f, mass * length * length / 3f);

        int Log(int i, TreeDamage damage, EntityRef source, CauseKind cause, int causeEvent, float value1)
        {
            TreeDef d = Defs[i]; if (_ctx.Events == null) return 0;
            return _ctx.Events.Add(new SimEvent { Type = SimEventType.TreeDamaged, Cause = cause, Subject = new EntityRef(EntityKind.Tree, d.Id), Source = source, CauseId = causeEvent, Position = new Vec3(d.Position.X, _b[i].Ground + _b[i].Arm, d.Position.Y), Value0 = (float)damage, Value1 = value1 });
        }

        /// <summary>One broken limb for every fifth of the crown lost: big enough to dent a roof, few enough to simulate.</summary>
        void ThrowLimb(int i, in AtmosphereSample a)
        {
            if (_ctx.Debris == null) return; TreeDef d = Defs[i]; uint key = d.Seed ^ (uint)(States[i].LimbLoss * 1000f);
            float length = MathX.Clamp(d.CrownRadius * (0.45f + 0.4f * SimRandom.Value01(key, 1u)), 1.2f, 4.5f), butt = 0.022f * length, yaw = SimRandom.Value01(key, 2u) * MathX.TwoPi, spread = 0.16f * length;
            var pose = MotionState.At(new Vec3(d.Position.X, _b[i].Ground + _b[i].Arm, d.Position.Y) + new Vec3(MathF.Sin(yaw), 0.3f, MathF.Cos(yaw)) * (0.6f * d.CrownRadius), Quat.YawPitchRoll(yaw, 0.3f, 0f));
            pose.Velocity = a.Wind * 0.25f; pose.AngularVelocity = new Vec3(SimRandom.Value01(key, 3u) - 0.5f, SimRandom.Value01(key, 4u) - 0.5f, SimRandom.Value01(key, 5u) - 0.5f) * 4f;
            _ctx.Debris.Spawn(new DebrisBody
            {
                Shape = DebrisShape.Branch, Material = MaterialKind.Vegetation, Style = d.Species == TreeSpecies.RedCedar ? "limb-cedar" : "limb-broadleaf", Origin = new EntityRef(EntityKind.Tree, d.Id), Body = pose,
                HalfExtents = new Vec3(spread, spread * 0.6f, length * 0.5f), Mass = MathX.Pi * butt * butt * length * 720f * 1.7f, Vortex = a.DominantVortex
            }, States[i].LastEvent);
        }

        void Topple(int i, TreeDamage damage, float heading, EntityRef by, CauseKind cause, int causeEvent, float value1)
        {
            ref Body b = ref _b[i]; ref TreeState s = ref States[i];
            s.Damage = damage; s.LeanHeading = heading; s.Defoliation = MathF.Max(s.Defoliation, 0.3f); s.LeanAngle = MathF.Max(s.LeanAngle, 0.05f); s.LastEvent = b.FallEvent = Log(i, damage, by, cause, causeEvent, value1);
            b.Falling = true; b.FromRoot = damage == TreeDamage.Uprooted; b.FallRate = MathF.Max(b.FallRate, 0.12f); b.Struck = EntityRef.None; b.Load = 1f;
            if (s.Collider != 0) { _ctx.Collision?.Remove(s.Collider); s.Collider = 0; } if (b.Crown != 0) { _ctx.Collision?.Remove(b.Crown); b.Crown = 0; }
            if (!b.FromRoot) b.Stub = AddTrunk(i, 0f, b.Break, 0f, 0f);
        }

        Vec3 Pivot(int i) => new Vec3(Defs[i].Position.X, _b[i].Ground + (_b[i].FromRoot ? 0f : _b[i].Break), Defs[i].Position.Y);
        float FallLength(int i) => Defs[i].Height - (_b[i].FromRoot ? 0f : _b[i].Break);

        void Fall(int i, float dt)
        {
            ref Body b = ref _b[i]; ref TreeState s = ref States[i]; float length = FallLength(i), from = s.LeanAngle;
            // uniform rod about its foot, still pushed by the wind that felled it while the crown is up in it
            b.FallRate += (1.5f * SimConstants.Gravity / length * MathF.Sin(from) + b.Push * MathF.Cos(from)) * dt; float to = MathF.Min(RestAngle, from + b.FallRate * dt);
            Vec3 pivot = Pivot(i); float inertia = Inertia(b.Mass * length / MathF.Max(1f, Defs[i].Height), length), energy = 0.5f * inertia * b.FallRate * b.FallRate; var self = new EntityRef(EntityKind.Tree, Defs[i].Id);
            StrikeWires(i, pivot, length, from, to, energy, self); b.FallRate *= FallingStem.StrikeVehicles(_ctx.Vehicles, pivot, length, Defs[i].TrunkRadius, s.LeanHeading, from, to, b.FallRate, energy, self, b.FallEvent);
            if (StrikeSolid(i, pivot, length, to, energy, inertia, self)) { Land(i, from); return; }
            s.LeanAngle = to; if (to >= RestAngle) Land(i, to);
        }

        void StrikeWires(int i, in Vec3 pivot, float length, float from, float to, float energy, EntityRef self)
        {
            var spans = _ctx.District?.PowerSpans; var power = _ctx.Power; if (spans == null || power == null || spans.Length == 0) return;
            Vec2 tip = pivot.XZ + MathX.FromBearing(States[i].LeanHeading) * length;
            for (int k = 0; k < spans.Length && k < power.Spans.Count; k++)
            {
                if (!power.Spans[k].Intact) continue; int id = spans[k].Id; Vec2 a = power.WirePoint(id, 0f, 0).XZ, b = power.WirePoint(id, 1f, 0).XZ;
                if (!Shapes.Cross(pivot.XZ, tip, a, b, out float along, out float t)) continue;
                float reach = along * length, first = float.MaxValue; Vec3 at = default;
                for (int w = 0; w < Math.Max(1, spans[k].Wires); w++)
                {
                    Vec3 p = power.WirePoint(id, t, w); float up = p.Y - pivot.Y, angle = MathF.Atan2(reach, up); if (up * up + reach * reach > length * length || angle >= first) continue; first = angle; at = p;
                }
                if (first > to || first <= from) continue;
                power.HitSpan(id, energy, at, self, _b[i].FallEvent); _b[i].FallRate *= 0.85f;
            }
        }

        /// <summary>True when something solid holds the trunk up.</summary>
        bool StrikeSolid(int i, in Vec3 pivot, float length, float angle, float energy, float inertia, EntityRef self)
        {
            var world = _ctx.Collision; if (world == null || angle < 0.12f) return false; float heading = States[i].LeanHeading, skip = Defs[i].TrunkRadius + 0.4f; Vec3 dir = Shapes.Tipped(angle, heading);
            float reach = length * 0.9f - skip; if (reach <= 0f || !world.Raycast(pivot + dir * skip, dir, reach, ColliderFlags.Solid, out RayHit hit) || hit.Terrain) return false;
            if (hit.Owner.Equals(_b[i].Struck) || hit.Collider == _b[i].Stub) return false; _b[i].Struck = hit.Owner;
            float s = MathF.Max(1f, hit.Distance + skip), speed = _b[i].FallRate * s; Vec3 impulse = Shapes.Tipped(angle + MathX.HalfPi, heading) * (inertia / (s * s) * speed); int cause = _b[i].FallEvent;
            switch (hit.Owner.Kind)
            {
                case EntityKind.StructureComponent: case EntityKind.Structure:
                    _ctx.Structures?.ApplyImpact(hit.Owner.Id, hit.Owner.Kind == EntityKind.StructureComponent ? hit.Owner.Sub : -1, hit.Point, impulse, energy, self, cause);
                    if (world.TryGet(hit.Collider, out _)) return true; _b[i].FallRate *= 0.6f; return false; // the part gave way: keep going through it
                case EntityKind.Pole:
                    _ctx.Power?.DamagePole(hit.Owner.Id, PoleImpact.MomentRatio(energy, _ctx.District, hit.Owner.Id), heading, self, CauseKind.DebrisImpact, cause); _b[i].FallRate *= 0.6f; return false;
                default: _b[i].FallRate *= 0.7f; return false;
            }
        }

        void Land(int i, float angle)
        {
            ref Body b = ref _b[i]; ref TreeState s = ref States[i]; b.Falling = false; b.FallRate = 0f; s.LeanAngle = angle; s.Fallen = true; TreeDef d = Defs[i];
            Vec3 pivot = Pivot(i), tip = pivot + Shapes.Tipped(angle, s.LeanHeading) * FallLength(i); var self = new EntityRef(EntityKind.Tree, d.Id); s.Collider = AddTrunk(i, b.FromRoot ? 0f : b.Break, FallLength(i) * 0.75f, angle, s.LeanHeading);
            if (angle < 1.2f) return; // hung up on something: nothing below is touched yet
            _fences.Crush(pivot.XZ, tip.XZ, self, CauseKind.DebrisImpact, b.FallEvent);
            for (int k = 1; k <= 4; k++) { Vec2 p = Vec2.Lerp(pivot.XZ, tip.XZ, 0.25f * k); _march.Flatten(p.X, p.Y, MathF.Max(0.5f, d.CrownRadius * (k < 2 ? 0.2f : 0.7f)), 1f, s.LeanHeading); }
            if (d.TrunkRadius > 0.09f && d.Height > 5f) { int road = RoadHazards.RoadUnder(_ctx.Roads, pivot.XZ, tip.XZ, out Vec2 at); if (road >= 0) _roads.Close(_ctx.Roads, road, d.Id, at, self, b.FallEvent); }
        }

        /// <summary>A tree leaning on a house keeps leaning only while the house is there.</summary>
        void SettleFurther(int i)
        {
            var world = _ctx.Collision; if (world == null) return; ref Body b = ref _b[i]; ref TreeState s = ref States[i]; float length = FallLength(i), skip = Defs[i].TrunkRadius + 0.4f; Vec3 dir = Shapes.Tipped(s.LeanAngle + 0.03f, s.LeanHeading);
            if (s.Collider != 0) { world.Remove(s.Collider); s.Collider = 0; }
            if (world.Raycast(Pivot(i) + dir * skip, dir, MathF.Max(0.1f, length * 0.9f - skip), ColliderFlags.Solid, out RayHit hit) && !hit.Terrain && hit.Collider != b.Stub) { s.Collider = AddTrunk(i, b.FromRoot ? 0f : b.Break, length * 0.75f, s.LeanAngle, s.LeanHeading); return; }
            s.Fallen = false; b.Falling = true; b.FallRate = 0.1f; b.Push = 0f; b.Struck = EntityRef.None;
        }

        /// <summary>Damage decided elsewhere: a truck, a strike, fire, a heavy piece of roof.</summary>
        public void Damage(int id, TreeDamage damage, float heading, EntityRef source, CauseKind cause, int causeEvent)
        {
            if (!TryIndex(id, out int i)) return; ref TreeState s = ref States[i]; if (damage <= s.Damage && !(damage == TreeDamage.Burned && s.Heat < 1f)) return; if (float.IsNaN(heading)) heading = 0f;
            switch (damage)
            {
                case TreeDamage.LeavesStripped: s.Defoliation = MathF.Max(s.Defoliation, 0.8f); break;
                case TreeDamage.LimbsBroken: s.LimbLoss = MathF.Max(s.LimbLoss, 0.4f); s.Defoliation = MathF.Max(s.Defoliation, 0.4f); break;
                case TreeDamage.TrunkSnapped: case TreeDamage.Uprooted: if (s.Fallen || _b[i].Falling) return; _b[i].Push = 0f; Topple(i, damage, heading, source, cause, causeEvent, 0f); return;
                case TreeDamage.Burned: s.Heat = 1f; s.Defoliation = 1f; s.LimbLoss = MathF.Max(s.LimbLoss, 0.35f); if (_b[i].Crown != 0) { _ctx.Collision?.Remove(_b[i].Crown); _b[i].Crown = 0; } break;
                default: return;
            }
            s.Damage = damage; s.LastEvent = Log(i, damage, source, cause, causeEvent, 0f);
        }

        /// <summary>A vehicle or other body reported hitting a trunk: snap it when the energy is there.</summary>
        public void TakeImpact(in ImpactReport r, float breakEnergy)
        {
            if (!TryIndex(r.Owner.Id, out int i) || States[i].Fallen || _b[i].Falling || breakEnergy <= 0f || r.Energy < breakEnergy) return;
            Damage(r.Owner.Id, TreeDamage.TrunkSnapped, MathX.Bearing(r.Impulse.XZ), r.Source, r.Source.Kind == EntityKind.Vehicle ? CauseKind.Collision : CauseKind.DebrisImpact, r.CauseEvent);
        }

        /// <summary>Energy to shear a trunk of radius r at bumper height, J: about 85 kJ at 30 cm diameter.</summary>
        static float ShearEnergy(float r) => 2.5e7f * r * r * r;

        int AddTrunk(int i, float baseHeight, float length, float angle, float heading)
        {
            if (_ctx.Collision == null || Defs[i].TrunkRadius < 0.04f || length < 0.3f) return 0; TreeDef d = Defs[i]; Vec3 up = Shapes.Tipped(angle, heading); float r = d.TrunkRadius;
            Vec3 foot = new Vec3(d.Position.X, _b[i].Ground + baseHeight, d.Position.Y); if (angle > 1f) foot.Y = _b[i].Ground + r; // a felled stem lies on the ground beside its stump
            return _ctx.Collision.Add(new ColliderDef
            {
                Owner = new EntityRef(EntityKind.Tree, d.Id), Shape = ColliderShape.Cylinder, Pose = new Pose3(foot + up * (length * 0.5f), Shapes.Tip(angle, heading)), HalfExtents = new Vec3(r, length * 0.5f, r),
                Flags = ColliderFlags.Solid, Surface = SurfaceType.WoodFloor, BreakEnergy = ShearEnergy(r)
            });
        }

        void RegisterAll()
        {
            for (int i = 0; i < Defs.Length; i++)
            {
                ref TreeState s = ref States[i]; ref Body b = ref _b[i]; s.Collider = b.Crown = b.Stub = 0; if (_ctx.Collision == null) continue;
                if (s.Fallen) { if (!b.FromRoot) b.Stub = AddTrunk(i, 0f, b.Break, 0f, 0f); s.Collider = AddTrunk(i, b.FromRoot ? 0f : b.Break, FallLength(i) * 0.75f, s.LeanAngle, s.LeanHeading); continue; }
                if (b.Falling) { if (!b.FromRoot) b.Stub = AddTrunk(i, 0f, b.Break, 0f, 0f); continue; }
                s.Collider = AddTrunk(i, 0f, MathF.Max(1.5f, 0.45f * Defs[i].Height), 0f, 0f);
                if (s.LimbLoss <= 0.6f && s.Damage != TreeDamage.Burned) b.Crown = _ctx.Collision.Add(new ColliderDef
                {
                    Owner = new EntityRef(EntityKind.Tree, Defs[i].Id), Shape = ColliderShape.Sphere, Pose = new Pose3(new Vec3(Defs[i].Position.X, b.Ground + b.Arm, Defs[i].Position.Y), Quat.Identity),
                    HalfExtents = new Vec3(0.85f * MathF.Max(0.3f, Defs[i].CrownRadius), 0f, 0f), Flags = ColliderFlags.BlocksSight | ColliderFlags.BlocksWind, Surface = SurfaceType.Grass
                });
            }
        }
        void UnregisterAll()
        {
            if (_ctx.Collision == null) return;
            for (int i = 0; i < Defs.Length; i++) { if (States[i].Collider != 0) _ctx.Collision.Remove(States[i].Collider); if (_b[i].Crown != 0) _ctx.Collision.Remove(_b[i].Crown); if (_b[i].Stub != 0) _ctx.Collision.Remove(_b[i].Stub); }
        }

        public void Save(SaveNode node)
        {
            var list = node.Array_("trees");
            for (int i = 0; i < Defs.Length; i++)
            {
                TreeState s = States[i]; Body b = _b[i]; if (s.Damage == TreeDamage.None && s.Defoliation == 0f && s.LimbLoss == 0f && s.LeanAngle == 0f && b.Load == 0f) continue;
                list.AddObject().Set("i", i).Set("d", (int)s.Damage).Set("f", s.Defoliation).Set("l", s.LimbLoss).Set("a", s.LeanAngle).Set("h", s.LeanHeading).Set("t", s.Heat).Set("down", s.Fallen).Set("e", s.LastEvent)
                    .Set("load", b.Load).Set("rate", b.FallRate).Set("push", b.Push).Set("shed", b.Shed).Set("fe", b.FallEvent).Set("falling", b.Falling).Set("root", b.FromRoot).Set("struck", b.Struck);
            }
            _roads.Save(node, "treeRoads");
        }
        public void Load(SaveNode node)
        {
            UnregisterAll(); var list = node["trees"];
            for (int i = 0; i < Defs.Length; i++) { States[i] = default; ref Body b = ref _b[i]; b.Load = b.FallRate = b.Push = b.Shed = 0f; b.FallEvent = 0; b.Struck = EntityRef.None; b.Falling = b.FromRoot = false; }
            for (int k = 0; k < list.Count; k++)
            {
                var o = list[k]; int i = o.GetInt("i", -1); if (i < 0 || i >= Defs.Length) continue; ref TreeState s = ref States[i]; ref Body b = ref _b[i];
                s.Damage = (TreeDamage)o.GetInt("d"); s.Defoliation = o.GetFloat("f"); s.LimbLoss = o.GetFloat("l"); s.LeanAngle = o.GetFloat("a"); s.LeanHeading = o.GetFloat("h"); s.Heat = o.GetFloat("t"); s.Fallen = o.GetBool("down"); s.LastEvent = o.GetInt("e");
                b.Load = o.GetFloat("load"); b.FallRate = o.GetFloat("rate"); b.Push = o.GetFloat("push"); b.Shed = o.GetFloat("shed"); b.FallEvent = o.GetInt("fe"); b.Falling = o.GetBool("falling"); b.FromRoot = o.GetBool("root"); b.Struck = o.GetEntity("struck");
            }
            _roads.Load(node, "treeRoads"); RegisterAll();
        }
    }
}
