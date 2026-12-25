using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// What the wind itself picks up: snakes of dust low over dry fields, billows where a gust front runs into standing air, and straw, leaves, chaff,
    /// paper and bags tumbling through. Places are drawn at random round the camera and asked for their real wind, ground and wetness; whatever
    /// the wind there cannot lift stays down. So dust thickens as a gust arrives, dies over wet or grassed ground, and shows where the front is.
    /// </summary>
    public sealed class DustGusts
    {
        /// <summary>Wind at 2 m that starts dry ploughed soil moving, m/s, and that which rolls litter.</summary>
        const float SoilStart = 9.5f, LitterStart = 6.5f;
        double _step; uint _n; float _before; Vector3 _lastEye; TreeDef[] _trees; int[] _near = new int[24]; int _nearCount; Vector2 _nearFor = new Vector2(float.MaxValue, 0f);

        public void Clear() { _step = 0.0; _n = 0; _nearFor = new Vector2(float.MaxValue, 0f); _trees = null; }

        public void Step(float dt, SimContext sim, ParticleWind wind, ParticlePuffs puffs, ParticleScraps scraps, in ParticleView view, float density)
        {
            // A fixed number of looks per second, so a slow frame rate raises neither more nor less.
            _step += dt * 150.0 * density; int looks = (int)System.Math.Min(12.0, _step); _step -= looks; if (_step > 12.0) _step = 0.0; FindTrees(sim, view.Eye);
            for (int i = 0; i < looks; i++) { Dust(sim, wind, puffs, view); if ((i & 1) == 0) Litter(sim, wind, scraps, view); }
        }

        void Dust(SimContext sim, ParticleWind wind, ParticlePuffs puffs, in ParticleView view)
        {
            var dice = new ParticleDice(0x51D0u, ++_n, sim.Scenario != null ? (uint)sim.Scenario.Seed : 0u);
            // Far places are asked less often but answer with bigger billows, so the work and the cover stay even with distance.
            float u = dice.Next(), away = 5f * Mathf.Pow(110f, u), turn = dice.Bell() * 1.15f + (dice.Chance(0.25f) ? 3.14159f : 0f), a = Mathf.Atan2(view.Forward.x, view.Forward.z) + turn; float x = view.Eye.x + Mathf.Sin(a) * away, z = view.Eye.z + Mathf.Cos(a) * away;
            SurfaceType surface = sim.Terrain.Surface(x, z); DustSoil soil = DustSoil.Of(surface); if (soil.Dust < 0.08f || surface == SurfaceType.Asphalt) return; float loose = Loose(sim, x, z, surface, ref soil); if (loose < 0.05f) return;
            float dry = DustSoil.Dry(sim.Ground?.Wetness(x, z) ?? 0f, sim.Ground?.SoilMoisture(x, z) ?? 0.2f); if (dry < 0.03f) return;
            Vector3 w = away < 130f ? wind.At(new Vector3(x, 0f, z), 2f) : wind.Exact(x, z, 2f); float speed = Mathf.Sqrt(w.x * w.x + w.z * w.z); if (speed < SoilStart) return;
            // Saltation carries sand and soil at a rate that grows with u (u2 - ut2); past 25 m/s the air is simply full.
            float flux = speed * (speed * speed - SoilStart * SoilStart) / (25f * 535f); float share = Mathf.Min(1f, flux) * loose * dry; if (dice.Next() > 0.25f + share) return;
            float g = sim.Terrain.Height(x, z), size = Mathf.Lerp(0.9f, 7.5f, Mathf.Clamp01(away / 380f)) * dice.Range(0.7f, 1.4f); Vector3 dir = new Vector3(w.x, 0f, w.z) / speed; bool billow = speed > 15f && dice.Chance(0.22f + 0.5f * Mathf.Clamp01(away / 300f)); ref Puff p = ref puffs.Add();
            p.Position = new Vector3(x, g + size * 0.25f, z); p.Radius = size * (billow ? 1.25f : 0.62f); p.Ground = g; p.Grow = billow ? size * 0.22f : 0.12f; p.Axis = billow ? dir * dice.Range(1.2f, 1.8f) : dir * dice.Range(3f, 6.5f) + Vector3.up * dice.Range(0f, 0.35f); p.Low = !billow; p.Follow = billow ? 0.92f : 0.85f; p.Rise = billow ? dice.Range(0.4f, 1.5f) : 0f;
            p.Mass = (billow ? 0.34f : 0.42f) * (0.25f + share) * p.Radius * p.Radius * dice.Range(0.6f, 1.3f); p.Life = dice.Range(2.2f, 4.5f) * (billow ? 1.8f : 1f); p.FadeIn = 0.55f; p.Sheet = PuffSheet.Dust; p.Cell = (byte)dice.Pick(16); p.Angle = dice.Bell() * 0.2f; p.Tint = ParticleTint.Pack(ParticleTint.Vary(soil.Tint, 0.10f, ref dice));
        }

        /// <summary>How bare the ground is, 0..1. A standing crop holds its soil; what the storm has already stripped does not.</summary>
        static float Loose(SimContext sim, float x, float z, SurfaceType surface, ref DustSoil soil)
        {
            float bare = surface switch { SurfaceType.Dirt => 1f, SurfaceType.Clay => 0.85f, SurfaceType.Gravel => 0.35f, SurfaceType.Stubble => 0.35f, SurfaceType.RiverBed => 0.5f, _ => 0f }; ICrops crops = sim.Crops; if (crops == null) return bare;
            FieldDef field = crops.FieldAt(x, z); if (field != null && field.Crop == CropType.Fallow) { bare = Mathf.Max(bare, 1f); soil.Tint = ParticleTint.DirtDust; soil.Dust = Mathf.Max(soil.Dust, 0.9f); }
            GroundDamageMap map = crops.Map; if (map != null && map.ToCell(x, z, out int cx, out int cz)) bare = Mathf.Max(bare, map.Data[(cz * map.Width + cx) * 4 + 2] / 255f); return bare;
        }

        void Litter(SimContext sim, ParticleWind wind, ParticleScraps scraps, in ParticleView view)
        {
            var dice = new ParticleDice(0x117Eu, _n, 9u); float away = 2.5f + 48f * dice.Next() * dice.Next() + 4f * dice.Next(), a = Mathf.Atan2(view.Forward.x, view.Forward.z) + dice.Bell() * 1.4f; float x = view.Eye.x + Mathf.Sin(a) * away, z = view.Eye.z + Mathf.Cos(a) * away;
            Vector3 w = wind.At(new Vector3(x, 0f, z), 2f); float speed = Mathf.Sqrt(w.x * w.x + w.z * w.z), gust = (speed - LitterStart) / 16f; if (dice.Next() > gust * 0.6f) return; float wet = sim.Ground?.Wetness(x, z) ?? 0f; if (dice.Next() < wet * 0.8f) return;
            SurfaceType surface = sim.Terrain.Surface(x, z); if (surface == SurfaceType.Water || surface == SurfaceType.WoodFloor || surface == SurfaceType.Metal) return; float ground = sim.Terrain.Height(x, z); FieldDef field = sim.Crops?.FieldAt(x, z); CropType crop = field != null ? field.Crop : CropType.Pasture;
            // Start a little upwind, so that things cross the picture instead of appearing in it.
            Vector3 dir = new Vector3(w.x, 0f, w.z) / Mathf.Max(0.1f, speed); ref Scrap s = ref scraps.Add(); s.Position = new Vector3(x, ground + dice.Range(0.02f, 0.3f) + dice.Next() * dice.Next() * Mathf.Min(4f, speed * 0.16f), z) - dir * dice.Range(1f, 4f); s.Velocity = w * 0.5f + Vector3.up * dice.Range(0.2f, 1.6f); s.Life = dice.Range(3.5f, 8f); s.Spin = dice.Range(-9f, 9f); s.Phase = dice.Next(); s.Axis = (dice.Ball() + Vector3.up * 0.1f).normalized;
            float pick = dice.Next(); int tree = Upwind(x, z, dir); uint bits = dice.Bits();
            if (tree >= 0 && pick < 0.75f) { TreeState st = sim.Crops != null && _trees[tree].Id < sim.Crops.Trees.Count ? sim.Crops.Trees[_trees[tree].Id] : default; if (st.Defoliation < 0.97f) { Leaf(ref s, bits, ref dice, true); s.Position.y = ground + _trees[tree].Height * dice.Range(0.15f, 0.8f) * 0.5f; return; } }
            if (Town(sim, x, z) && pick < 0.45f) { bool bag = (bits & 3u) == 0u; s.Kind = bag ? ScrapKind.Plastic : ScrapKind.Paper; s.HalfWidth = bag ? 0.16f : 0.105f; s.HalfLength = bag ? 0.2f : 0.14f; s.Lag = bag ? 0.10f : 0.13f; s.Fall = bag ? 0.6f : 0.9f; s.Life += 4f; s.Tint = ParticleTint.Pack(bag ? new Color(0.72f, 0.74f, 0.76f) : new Color(0.70f, 0.67f, 0.60f)); return; }
            if (crop == CropType.WinterWheat || crop == CropType.Stubble || surface == SurfaceType.Stubble || surface == SurfaceType.Wheat) { if (pick < 0.55f) Straw(ref s, bits, ref dice); else Chaff(ref s, bits, ref dice, ParticleTint.Straw * 1.5f); }
            else if (pick < 0.35f) Straw(ref s, bits, ref dice); else if (pick < 0.7f) Chaff(ref s, bits, ref dice, Color.white); else Leaf(ref s, bits, ref dice, false);
        }

        public static void Leaf(ref Scrap s, uint bits, ref ParticleDice dice, bool green)
        {
            s.Kind = green && (bits & 7u) != 0u ? ScrapKind.GreenLeaf : ScrapKind.BrownLeaf; s.Cell = ParticleScraps.CellOf(s.Kind, bits >> 3); s.HalfWidth = s.HalfLength = dice.Range(0.028f, 0.055f); s.Lag = 0.14f; s.Fall = dice.Range(0.9f, 1.6f); s.Tint = new Color32(255, 255, 255, 255);
        }
        public static void Straw(ref Scrap s, uint bits, ref ParticleDice dice)
        {
            s.Kind = ScrapKind.Straw; s.Cell = ParticleScraps.CellOf(s.Kind, bits); s.HalfLength = dice.Range(0.06f, 0.20f); s.HalfWidth = s.HalfLength * 0.55f; s.Lag = 0.22f; s.Fall = dice.Range(1.4f, 2.4f); s.Tint = new Color32(255, 255, 255, 255);
        }
        public static void Chaff(ref Scrap s, uint bits, ref ParticleDice dice, Color tint)
        {
            s.Kind = ScrapKind.Chaff; s.Cell = ParticleScraps.CellOf(s.Kind, bits); s.HalfWidth = s.HalfLength = dice.Range(0.03f, 0.075f); s.Lag = 0.09f; s.Fall = dice.Range(0.6f, 1.2f); s.Tint = new Color32(255, 255, 255, 255);
        }

        static bool Town(SimContext sim, float x, float z)
        {
            StructurePlacement[] all = sim.District?.Structures; if (all == null) return false; for (int i = 0; i < all.Length; i++) { float dx = all[i].Position.X - x, dz = all[i].Position.Z - z; if (dx * dx + dz * dz < 45f * 45f) return true; } return false;
        }

        /// <summary>Trees near the camera, refreshed as it moves.</summary>
        void FindTrees(SimContext sim, Vector3 eye)
        {
            _trees = sim.District?.Trees; if (_trees == null) { _nearCount = 0; return; } float mx = eye.x - _nearFor.x, mz = eye.z - _nearFor.y; if (mx * mx + mz * mz < 100f) return; _nearFor = new Vector2(eye.x, eye.z); _nearCount = 0;
            for (int i = 0; i < _trees.Length && _nearCount < _near.Length; i++) { float dx = _trees[i].Position.X - eye.x, dz = _trees[i].Position.Y - eye.z; if (dx * dx + dz * dz < 80f * 80f) _near[_nearCount++] = i; }
        }
        /// <summary>A tree close upwind of a place, or -1.</summary>
        int Upwind(float x, float z, Vector3 dir)
        {
            for (int i = 0; i < _nearCount; i++) { ref TreeDef t = ref _trees[_near[i]]; float dx = x - t.Position.X, dz = z - t.Position.Y, along = dx * dir.x + dz * dir.z, across = Mathf.Abs(dx * dir.z - dz * dir.x); if (along > -2f && along < 26f && across < t.CrownRadius + 2f + along * 0.15f) return _near[i]; } return -1;
        }
    }
}
