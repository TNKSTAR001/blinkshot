using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// The readable detail at the foot of a tornado: clumps of sod, stalks, limbs and sheet metal torn out where the wind is strong enough, streaks of soil
    /// running inward along the ground. The storm renderer draws the cloud these stand in front of. Nothing here is steered: pieces are let
    /// go at the ground and the simulated wind carries them in, up and round.
    /// </summary>
    public sealed class DustVortex
    {
        double _pieces, _dust; uint _n; public void Clear() { _pieces = _dust = 0.0; _n = 0; }

        public void Step(float dt, SimContext sim, ParticleWind wind, ParticlePuffs puffs, ParticleScraps scraps, in ParticleView view, float density)
        {
            for (int i = 0; i < wind.VortexCount; i++)
            {
                VortexState v = wind.Vortices[i]; if (!v.ReachesSurface || v.Kind == VortexKind.Subvortex || v.NodeCount == 0 || v.SurfaceVmax < 22f) continue; Vector3 foot = Conv.V(v.Foot); float away = new Vector2(foot.x - view.Eye.x, foot.z - view.Eye.z).magnitude; if (away > 1500f) continue;
                float core = Mathf.Max(8f, v.Nodes[0].CoreRadius), power = Mathf.Clamp01((v.SurfaceVmax - 22f) / 45f) * v.SurfaceContact, close = Mathf.Clamp01(1.3f - away / 1500f);
                _pieces += dt * 260.0 * power * close * density; _dust += dt * 26.0 * power * Mathf.Clamp01(1.4f - away / 700f) * density; Color soil = Color.Lerp(ParticleTint.DirtDust, ParticleTint.ClayDust, v.SoilRedness) * 0.85f;
                int n = (int)System.Math.Min(14.0, _pieces); _pieces -= n; if (_pieces > 20.0) _pieces = 0.0; for (int k = 0; k < n; k++) Piece(v, foot, core, away, sim, wind, scraps);
                n = (int)System.Math.Min(4.0, _dust); _dust -= n; if (_dust > 8.0) _dust = 0.0; for (int k = 0; k < n; k++) Streak(v, foot, core, away, soil, sim, wind, puffs);
            }
        }

        void Piece(in VortexState v, Vector3 foot, float core, float away, SimContext sim, ParticleWind wind, ParticleScraps scraps)
        {
            var dice = new ParticleDice(v.Seed, ++_n); float r = core * (0.55f + 1.7f * dice.Next() * dice.Next() + 0.35f * dice.Next()); Vector3 at = foot + dice.OnCircle() * r; at.y = sim.Terrain.Height(at.x, at.z) + dice.Range(0.1f, 1.5f);
            Vector3 w = wind.At(at, 2f); float speed = w.magnitude; if (speed < 24f) return; SurfaceType surface = sim.Terrain.Surface(at.x, at.z); if (surface == SurfaceType.Water) return;
            // Few big pieces, many small ones. At a distance only the big ones can be seen, so only those are made.
            float least = Mathf.Max(0.05f, away / 1500f), size = Mathf.Min(1.7f, least / Mathf.Pow(Mathf.Max(0.02f, dice.Next()), 0.62f)); if (speed < 24f + 12f * size) return; ref Scrap s = ref scraps.Add(); s.Position = at; s.Velocity = w * 0.35f + Vector3.up * dice.Range(1f, 6f); s.Ground = at.y - 0.1f; s.Life = dice.Range(5f, 12f); s.Spin = dice.Range(-7f, 7f) / (0.4f + size); s.Phase = dice.Next(); s.Axis = dice.Ball().normalized;
            float pick = dice.Next(); uint bits = dice.Bits(); bool field = surface == SurfaceType.Wheat || surface == SurfaceType.Stubble;
            if (pick < 0.40f) { s.Kind = ScrapKind.Chaff; s.HalfWidth = s.HalfLength = size * 0.5f; s.Lag = 0.35f + 0.3f * size; s.Fall = 2.5f + 2.5f * size; s.Tint = ParticleTint.Pack(field ? Color.white : new Color(0.55f, 0.62f, 0.45f)); }
            else if (pick < 0.62f) { s.Kind = ScrapKind.Straw; s.HalfLength = size * 0.6f; s.HalfWidth = size * 0.3f; s.Lag = 0.3f + 0.2f * size; s.Fall = 2.5f + 2f * size; s.Tint = ParticleTint.Pack(field ? Color.white : new Color(0.5f, 0.55f, 0.4f)); }
            else if (pick < 0.86f) { s.Kind = ScrapKind.Clod; s.HalfWidth = s.HalfLength = size * 0.32f; s.Lag = 0.7f + 0.9f * size; s.Fall = 7f + 7f * size; s.Tint = ParticleTint.Pack(ParticleTint.Soil); }
            else { bool tin = v.DebrisRubble > dice.Next(); s.Kind = tin ? ScrapKind.Panel : ScrapKind.Splinter; s.HalfWidth = size * (tin ? 0.42f : 0.2f); s.HalfLength = size * 0.7f; s.Lag = 0.6f + 0.5f * size; s.Fall = 5f + 4f * size; s.Tint = ParticleTint.Pack(tin ? new Color(0.42f, 0.43f, 0.44f) : new Color(0.8f, 0.8f, 0.8f)); }
            s.Cell = ParticleScraps.CellOf(s.Kind, bits);
        }

        void Streak(in VortexState v, Vector3 foot, float core, float away, Color soil, SimContext sim, ParticleWind wind, ParticlePuffs puffs)
        {
            var dice = new ParticleDice(v.Seed ^ 0xD057u, ++_n); float r = core * (1.0f + 1.9f * dice.Next()); Vector3 at = foot + dice.OnCircle() * r; float g = sim.Terrain.Height(at.x, at.z); Vector3 w = wind.At(new Vector3(at.x, g + 2f, at.z), 2f); float speed = w.magnitude; if (speed < 17f) return;
            float dry = 0.35f + 0.65f * DustSoil.Dry(sim.Ground?.Wetness(at.x, at.z) ?? 0f, 0.3f), size = Mathf.Lerp(1.3f, 5.5f, Mathf.Clamp01(away / 500f)) * dice.Range(0.7f, 1.4f); ref Puff p = ref puffs.Add(); p.Position = new Vector3(at.x, g + size * 0.4f, at.z); p.Ground = g; p.Radius = size; p.Grow = size * 0.35f; p.Axis = new Vector3(w.x, 0f, w.z) / speed * dice.Range(1.6f, 3.2f);
            p.Mass = 0.45f * dry * Mathf.Clamp01((speed - 15f) / 25f) * size * size * dice.Range(0.6f, 1.3f); p.Life = dice.Range(2.2f, 4.2f); p.FadeIn = 0.35f; p.Low = true; p.Sheet = PuffSheet.Dust; p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(ParticleTint.Vary(soil, 0.12f, ref dice));
        }
    }
}
