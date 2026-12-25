using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// One-shots: what comes off when something breaks, lands or is hit. Each piece of the building answers with its own stuff, by the size of the part:
    /// drywall and insulation from a torn wall, granules from shingles, splinters from boards, red dust from brick, glitter from glass.
    /// Nothing lasting is made here, so a loaded save misses nothing.
    /// </summary>
    public sealed class DustBursts
    {
        readonly ParticlePuffs _puffs; readonly ParticleScraps _scraps; readonly ParticleSparks _sparks; ParticleWind _wind; Vector3 _eye; float _puffsLeft, _scrapsLeft, _density = 1f; SimContext _sim;
        public DustBursts(ParticlePuffs puffs, ParticleScraps scraps, ParticleSparks sparks) { _puffs = puffs; _scraps = scraps; _sparks = sparks; }

        public void Begin(SimContext sim, ParticleWind wind, Vector3 eye, float density) { _sim = sim; _wind = wind; _eye = eye; _density = density; }
        /// <summary>A collapse can raise hundreds of events in one tick. What it may add refills with time, so the first pieces get the most and the rest thin out.</summary>
        public void Refill(float dt) { _puffsLeft = Mathf.Min(150f * _density, _puffsLeft + 420f * _density * dt); _scrapsLeft = Mathf.Min(620f * _density, _scrapsLeft + 1500f * _density * dt); }

        int Grant(ref float left, float want) { float n = Mathf.Min(want * _density, left * 0.34f); if (n < 1f) n = n > 0.35f ? 1f : 0f; left -= n; return (int)n; }

        public void OnEvent(in SimEvent e)
        {
            if (_sim == null) return; Vector3 at = Conv.V(e.Position); float away = (at - _eye).magnitude; if (away > 2500f) return; var dice = new ParticleDice((uint)e.Id, 0xB0257u);
            switch (e.Type)
            {
                case SimEventType.ComponentDetached: Part(e, at, away, 1f, ref dice); break;
                case SimEventType.ComponentDamaged: Part(e, at, away, 0.35f * Mathf.Clamp01(e.Value0) + 0.10f, ref dice); break;
                case SimEventType.EnvelopeBreached: Breath(at, Mathf.Clamp(e.Value0, 0.3f, 14f), away, ref dice); break;
                case SimEventType.SectionCollapsed: Collapse(at, Mathf.Clamp(e.Value0, 1f, 60f), away, ref dice); break;
                case SimEventType.DebrisImpact: Landing(e, at, away, ref dice); break;
                case SimEventType.TreeDamaged: Tree(e, at, away, ref dice); break;
                case SimEventType.PoleFailed: Pieces(at + Vector3.up * 0.6f, ScrapKind.Splinter, 22, 0.05f, 0.16f, new Color(0.62f, 0.5f, 0.36f), 4f, Vector3.up, away, ref dice); Cloud(at + Vector3.up * 0.5f, ParticleTint.WoodDust, 3, 0.4f, 1.1f, 1.2f, Vector3.up, ref dice); break;
                case SimEventType.VehicleCollision: Crash(at, e.Value0, away, ref dice); break;
                case SimEventType.VehicleLanded: Cloud(at, DustSoil.Of(_sim.Terrain.Surface(at.x, at.z)).Tint, 8, 0.8f, 1.3f * Dry(at), 3f, Vector3.up * 0.4f, ref dice); break;
                case SimEventType.VehicleGlassBroken: Glass(at, 60, 2.2f, Vector3.up * 0.3f, away, ref dice); break;
                case SimEventType.TireFailed: Cloud(at + Vector3.up * 0.2f, ParticleTint.TyreSmoke, 4, 0.25f, 1.6f, 2.5f, Vector3.up * 0.4f, ref dice); Pieces(at + Vector3.up * 0.2f, ScrapKind.Shingle, 14, 0.02f, 0.06f, new Color(0.03f, 0.03f, 0.03f), 6f, Vector3.up * 0.4f, away, ref dice); break;
            }
        }

        float Dry(Vector3 at) => DustSoil.Dry(_sim.Ground?.Wetness(at.x, at.z) ?? 0f, _sim.Ground?.SoilMoisture(at.x, at.z) ?? 0.2f);

        /// <summary>A part of a building breaks or leaves.</summary>
        void Part(in SimEvent e, Vector3 at, float away, float share, ref ParticleDice dice)
        {
            ComponentDef def = null; StructureInstance s = null; if (e.Subject.Kind == EntityKind.StructureComponent && _sim.Structures != null) { s = _sim.Structures.Get(e.Subject.Id); if (s != null && e.Subject.Sub >= 0 && e.Subject.Sub < s.Archetype.Components.Length) def = s.Archetype.Components[e.Subject.Sub]; }
            Vector3 half = def != null ? Conv.V(def.HalfExtents) : new Vector3(0.6f, 0.6f, 0.05f), outward = Vector3.up; if (def != null) { Pose3 world = s.Pose.Transform(def.Local); at = Conv.V(world.Position); outward = Conv.V(world.Rotation.Rotate(Vec3.Forward)); }
            float area = Mathf.Clamp(4f * Mathf.Max(half.x * half.y, Mathf.Max(half.y * half.z, half.x * half.z)), 0.15f, 14f), size = Mathf.Sqrt(area); MaterialKind m = def != null ? def.Material : MaterialKind.Softwood; Vector3 spread = half; Quaternion turn = def != null ? Conv.Q(s.Pose.Rotation * def.Local.Rotation) : Quaternion.identity;
            _spread = spread; _turn = turn; float k = share * Mathf.Min(1.6f, 0.35f + 0.16f * area);
            switch (m)
            {
                case MaterialKind.Drywall: Cloud(at, ParticleTint.Plaster, 7f * k, 0.35f * size, 1.5f, 1.6f, outward * 0.6f, ref dice); Pieces(at, ScrapKind.Paper, 26f * k, 0.03f, 0.13f, ParticleTint.Plaster, 2.5f, outward, away, ref dice); break;
                case MaterialKind.Insulation: Cloud(at, ParticleTint.Insulation * 0.9f, 3f * k, 0.35f * size, 0.6f, 1.2f, outward, ref dice); Pieces(at, ScrapKind.Fluff, 40f * k, 0.04f, 0.17f, ParticleTint.Insulation, 2f, outward, away, ref dice); break;
                case MaterialKind.AsphaltShingle: Cloud(at, ParticleTint.Shingle * 1.6f, 2.5f * k, 0.3f * size, 0.6f, 1.5f, outward, ref dice); Pieces(at, ScrapKind.Shingle, 9f * k * area * 0.5f, 0.10f, 0.17f, ParticleTint.Shingle, 3f, outward, away, ref dice); Pieces(at, ScrapKind.Granule, 40f * k, 0.004f, 0.012f, ParticleTint.Shingle * 1.4f, 3f, outward, away, ref dice); break;
                case MaterialKind.Brick: Cloud(at, ParticleTint.Brick, 7f * k, 0.35f * size, 1.7f, 1.4f, Vector3.up * 0.3f, ref dice); Pieces(at, ScrapKind.Clod, 26f * k, 0.02f, 0.075f, ParticleTint.Brick * 0.8f, 3f, outward, away, ref dice); break;
                case MaterialKind.Concrete: case MaterialKind.ReinforcedConcrete: case MaterialKind.FiberCement: Cloud(at, ParticleTint.Concrete, 7f * k, 0.35f * size, 1.5f, 1.4f, Vector3.up * 0.3f, ref dice); Pieces(at, ScrapKind.Clod, 20f * k, 0.015f, 0.06f, ParticleTint.Concrete * 0.8f, 3f, outward, away, ref dice); break;
                case MaterialKind.Glass: Glass(at, 70f * k, 2.5f, outward, away, ref dice); break;
                case MaterialKind.CorrugatedSteel: case MaterialKind.StructuralSteel: case MaterialKind.StandingSeam: case MaterialKind.Tin: case MaterialKind.Aluminium: case MaterialKind.Copper:
                    // Sheet metal itself sheds rust, birds' nests and decades of barn dust from behind it.
                    Cloud(at, Color.Lerp(ParticleTint.StrawDust, ParticleTint.Rust, 0.35f), 6f * k, 0.32f * size, 1.0f, 1.8f, outward * 0.5f, ref dice); Pieces(at, ScrapKind.Chaff, 16f * k, 0.02f, 0.06f, Color.white, 2.5f, outward, away, ref dice); break;
                default: Cloud(at, ParticleTint.WoodDust, 4.5f * k, 0.32f * size, 0.95f, 1.6f, outward * 0.5f, ref dice); Pieces(at, ScrapKind.Splinter, 26f * k, 0.03f, 0.13f, new Color(0.85f, 0.8f, 0.72f), 3.5f, outward, away, ref dice); break;
            }
            _spread = Vector3.zero;
        }
        Vector3 _spread; Quaternion _turn = Quaternion.identity;

        /// <summary>An opening forms: the house breathes out whatever hung in it.</summary>
        void Breath(Vector3 at, float area, float away, ref ParticleDice dice)
        {
            Vector3 w = _wind.At(at, 2f); Cloud(at, Color.Lerp(ParticleTint.Plaster, ParticleTint.WoodDust, 0.4f), 2f + area * 0.7f, 0.35f + 0.10f * area, 0.7f, 2f, w.normalized * 0.4f, ref dice); Pieces(at, ScrapKind.Paper, 5f + area, 0.04f, 0.12f, new Color(0.7f, 0.67f, 0.6f), 3f, w.normalized * 0.5f + Vector3.up * 0.3f, away, ref dice); Pieces(at, ScrapKind.Splinter, 6f + area, 0.03f, 0.1f, new Color(0.85f, 0.8f, 0.72f), 3f, Vector3.up * 0.4f, away, ref dice);
        }

        /// <summary>Tons of plaster, soot and old dust driven out along the ground when a roof or wall comes down.</summary>
        void Collapse(Vector3 at, float parts, float away, ref ParticleDice dice)
        {
            _spread = new Vector3(1.5f + parts * 0.06f, 0.6f, 1.5f + parts * 0.06f); _turn = Quaternion.identity; Color c = Color.Lerp(ParticleTint.Plaster * 0.8f, ParticleTint.WoodDust, 0.45f); Cloud(at + Vector3.up * 0.7f, c, 8f + parts * 0.7f, 1.0f + 0.02f * parts, 1.5f, 4.5f, Vector3.up * 0.25f, ref dice);
            Pieces(at + Vector3.up, ScrapKind.Splinter, 30f + parts, 0.04f, 0.2f, new Color(0.85f, 0.8f, 0.72f), 5f, Vector3.up * 0.6f, away, ref dice); Pieces(at + Vector3.up, ScrapKind.Fluff, 10f + parts * 0.4f, 0.05f, 0.18f, ParticleTint.Insulation, 3f, Vector3.up * 0.6f, away, ref dice); _spread = Vector3.zero;
        }

        /// <summary>A flying piece hits. Into the ground it throws a fountain of soil whose height goes with the energy; into anything else it raises dust and splinters.</summary>
        void Landing(in SimEvent e, Vector3 at, float away, ref ParticleDice dice)
        {
            float energy = e.Value0; if (energy < 40f) return; float force = Mathf.Clamp01(Mathf.Log10(energy / 40f) / 3.4f); bool ground = e.Source.Kind == EntityKind.None || e.Source.Kind == EntityKind.GroundCell || e.Source.Kind == EntityKind.World || e.Source.Kind == EntityKind.Road || e.Source.Kind == EntityKind.Vortex || e.Source.Kind == EntityKind.StormCell;
            if (ground)
            {
                DustSoil soil = DustSoil.Of(_sim.Terrain.Surface(at.x, at.z)); float dry = Dry(at), rise = 1.5f + 6.5f * force; bool earth = soil.Clods > 0f || soil.Dust > 0.2f; Cloud(at + Vector3.up * 0.2f, soil.Tint, (2f + 9f * force) * (0.35f + 0.65f * dry), 0.3f + 0.7f * force, (0.6f + 1.2f * force) * (0.3f + 0.7f * dry), rise * 0.55f, Vector3.up, ref dice);
                if (earth) Pieces(at + Vector3.up * 0.1f, ScrapKind.Clod, 8f + 46f * force, 0.012f, 0.03f + 0.07f * force, ParticleTint.Soil, rise, Vector3.up * 1.2f, away, ref dice); Pieces(at + Vector3.up * 0.1f, ScrapKind.Chaff, (4f + 14f * force) * (soil.Scraps + 0.1f), 0.03f, 0.08f, Color.white, rise * 0.6f, Vector3.up, away, ref dice);
            }
            else { Cloud(at, ParticleTint.WoodDust, 1.5f + 4f * force, 0.25f + 0.4f * force, 0.8f, 1.8f, Vector3.up * 0.3f, ref dice); Pieces(at, ScrapKind.Splinter, 5f + 26f * force, 0.02f, 0.10f, new Color(0.85f, 0.8f, 0.72f), 2.5f + 3f * force, Vector3.up * 0.4f, away, ref dice); }
        }

        /// <summary>Leaves go first and all at once: a crown stripped in seconds is a cloud of green.</summary>
        void Tree(in SimEvent e, Vector3 at, float away, ref ParticleDice dice)
        {
            float crown = 3f, height = 8f; TreeDef[] trees = _sim.District?.Trees; if (trees != null && e.Subject.Kind == EntityKind.Tree) for (int i = 0; i < trees.Length; i++) if (trees[i].Id == e.Subject.Id) { crown = trees[i].CrownRadius; height = trees[i].Height; at = new Vector3(trees[i].Position.X, at.y, trees[i].Position.Y); break; }
            var damage = (TreeDamage)(int)e.Value0; float share = damage == TreeDamage.LeavesStripped ? 1f : damage == TreeDamage.LimbsBroken ? 0.7f : 0.5f; Vector3 middle = at + Vector3.up * (height * 0.62f); int n = Grant(ref _scrapsLeft, away > 500f ? 40f * share : 190f * share);
            for (int i = 0; i < n; i++) { ref Scrap s = ref _scraps.Add(); DustGusts.Leaf(ref s, dice.Bits(), ref dice, true); if (away > 60f) { s.HalfWidth *= 1f + away / 90f; s.HalfLength = s.HalfWidth; } s.Position = middle + Vector3.Scale(dice.Ball(), new Vector3(crown, height * 0.32f, crown)) * 1.3f; s.Velocity = _wind.At(s.Position, height * 0.6f) * 0.3f + dice.Ball(); s.Life = dice.Range(4f, 11f); s.Spin = dice.Range(-9f, 9f); s.Phase = dice.Next(); s.Axis = dice.Ball().normalized; }
            if (damage >= TreeDamage.LimbsBroken) Pieces(middle, ScrapKind.Splinter, 26f, 0.06f, 0.22f, new Color(0.75f, 0.66f, 0.52f), 3f, Vector3.up * 0.3f, away, ref dice); if (damage == TreeDamage.Uprooted) { Cloud(at + Vector3.up * 0.4f, ParticleTint.DirtDust, 7f, 0.7f, 1.2f * Dry(at), 2f, Vector3.up, ref dice); Pieces(at + Vector3.up * 0.3f, ScrapKind.Clod, 40f, 0.02f, 0.10f, ParticleTint.Soil, 4f, Vector3.up, away, ref dice); }
        }

        void Crash(Vector3 at, float energy, float away, ref ParticleDice dice)
        {
            float force = Mathf.Clamp01(Mathf.Log10(Mathf.Max(1f, energy / 500f)) / 2.7f); if (force <= 0f) return; at.y += 0.5f; Cloud(at, new Color(0.35f, 0.31f, 0.27f), 3f + 5f * force, 0.35f, 0.8f, 2.2f, Vector3.up * 0.4f, ref dice); Glass(at, 60f * force, 3f, Vector3.up * 0.4f, away, ref dice);
            Pieces(at, ScrapKind.Shingle, 22f * force, 0.012f, 0.07f, new Color(0.05f, 0.05f, 0.055f), 4f, Vector3.up * 0.5f, away, ref dice); int n = (int)(26f * force); for (int i = 0; i < n; i++) { ref Spark s = ref _sparks.Add(); s.Position = at + dice.Ball() * 0.3f; s.Velocity = dice.Ball() * 7f + Vector3.up * 2f; s.Radius = 0.0025f; s.Heat = dice.Range(1500f, 2100f); s.Cooling = 1500f; s.Life = dice.Range(0.25f, 0.8f); }
        }

        /// <summary>Tempered glass goes to gravel that catches every light on the way down.</summary>
        void Glass(Vector3 at, float count, float speed, Vector3 toward, float away, ref ParticleDice dice) => Pieces(at, ScrapKind.Glass, count, 0.006f, 0.022f, new Color(0.55f, 0.63f, 0.60f), speed, toward, away, ref dice);

        void Cloud(Vector3 at, Color tint, float count, float size, float thick, float speed, Vector3 toward, ref ParticleDice dice)
        {
            int n = Grant(ref _puffsLeft, count); size = Mathf.Clamp(size, 0.18f, 3f);
            for (int i = 0; i < n; i++)
            {
                ref Puff p = ref _puffs.Add(); p.Position = at + _turn * Vector3.Scale(_spread, new Vector3(dice.Bell(), dice.Bell(), dice.Bell())) * 1.4f + dice.Ball() * (size * 0.5f); p.Own = (toward + dice.Ball() * 0.8f) * (speed * dice.Range(0.5f, 1.3f)); p.Radius = size * dice.Range(0.7f, 1.35f); p.Grow = p.Radius * dice.Range(0.9f, 1.7f); p.Mass = thick * p.Radius * p.Radius * dice.Range(0.7f, 1.4f); p.Life = dice.Range(3f, 8f) * (0.6f + 0.5f * Mathf.Min(1.5f, size)); p.Drag = 2.2f; p.FadeIn = 0.06f;
                p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell() * 0.8f; p.Sheet = dice.Chance(0.6f) ? PuffSheet.Smoke : PuffSheet.Dust; p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(ParticleTint.Vary(tint, 0.14f, ref dice)); p.Low = true;
            }
        }

        void Pieces(Vector3 at, ScrapKind kind, float count, float small, float large, Color tint, float speed, Vector3 toward, float away, ref ParticleDice dice)
        {
            // Beyond a few hundred metres single pieces are smaller than a pixel; what remains to be seen is the cloud.
            if (large < away / 2600f) return; int n = Grant(ref _scrapsLeft, count * (away > 150f ? 0.5f : 1f));
            for (int i = 0; i < n; i++)
            {
                ref Scrap s = ref _scraps.Add(); float r = dice.Next(), size = small + (large - small) * r * r; if (size < away / 2600f) size = away / 2600f; s.Kind = kind; s.Cell = ParticleScraps.CellOf(kind, dice.Bits()); s.Position = at + _turn * Vector3.Scale(_spread, new Vector3(dice.Range(-1f, 1f), dice.Range(-1f, 1f), dice.Range(-1f, 1f))); s.Velocity = (toward * dice.Range(0.3f, 1.2f) + dice.Ball() * 0.9f) * speed; s.HalfLength = size; s.HalfWidth = size * dice.Range(0.45f, 1f); s.Tint = ParticleTint.Pack(ParticleTint.Vary(tint, 0.25f, ref dice));
                s.Phase = dice.Next(); s.Spin = dice.Range(-14f, 14f); s.Axis = dice.Ball().normalized; s.Life = dice.Range(4f, 10f);
                switch (kind)
                {
                    case ScrapKind.Clod: s.HalfWidth = size; s.Lag = 1.2f + 20f * size; s.Fall = Mathf.Min(40f, 9.81f * s.Lag); break; case ScrapKind.Granule: s.HalfWidth = size; s.Lag = 0.7f; s.Fall = 7f; s.Life = 3f; break;
                    case ScrapKind.Glass: s.Lag = 1.1f; s.Fall = 10f; s.Life = dice.Range(2f, 5f); break; case ScrapKind.Shingle: s.Lag = 0.6f; s.Fall = 5f; break; case ScrapKind.Splinter: s.HalfWidth = size * 0.45f; s.Lag = 0.55f; s.Fall = 4.2f; break;
                    case ScrapKind.Fluff: s.HalfWidth = size; s.Lag = 0.12f; s.Fall = 0.8f; s.Life += 5f; break; case ScrapKind.Paper: s.Lag = 0.2f; s.Fall = 1.6f; break; default: s.Lag = 0.15f; s.Fall = 1.2f; break;
                }
            }
        }
    }
}
