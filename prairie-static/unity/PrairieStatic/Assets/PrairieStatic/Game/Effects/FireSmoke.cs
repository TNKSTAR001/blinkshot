using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>
    /// Smoke and steam. Burning nodes are gathered into a handful of sources so that a field on fire costs no more than a barn; each source lets go
    /// of puffs that rise by their heat, lean with the wind and thin as they spread. A roof fire that nobody can see yet shows as smoke finding its way
    /// out under the eaves, because rooms fill before roofs open. Coming back from a save, the column is grown from the same state in a few steps.
    /// </summary>
    public sealed class FireSmoke
    {
        struct Source { public long Key; public Vector3 At; public float Heat, Amount, Weight, Steam, Reach, Height; public Color Tint; public double Next; public int Seen; }
        const int MaxSources = 24; readonly Source[] _s = new Source[MaxSources]; int _count, _frame; uint _n; readonly double[] _leak = new double[64];

        public int Sources => _count;
        public void Clear() { _count = 0; _n = 0; System.Array.Clear(_leak, 0, _leak.Length); }

        public void Step(float dt, double time, SimContext sim, ParticleWind wind, ParticlePuffs puffs, Vector3 eye, float density)
        {
            _frame++; Gather(sim, wind, eye); if (_count == 0) return; float total = 0f; for (int i = 0; i < _count; i++) total += Rate(_s[i]); float share = density * Mathf.Min(1f, 26f / Mathf.Max(1f, total));
            for (int i = 0; i < _count; i++) { ref Source s = ref _s[i]; s.Next += dt * Rate(s) * share; for (int k = 0; k < 3 && s.Next >= 1.0; k++) { s.Next -= 1.0; Puff(s, wind, puffs, share); } if (s.Next > 3.0) s.Next = 0.0; }
        }
        static float Rate(in Source s) => Mathf.Clamp(1.1f + 1.5f * Mathf.Sqrt(s.Heat) + 1.2f * s.Amount, 0.8f, 9f);

        /// <summary>Sums nodes into cells that grow with distance. A source keeps its place in the list, and with it its rhythm, while anything in its cell burns.</summary>
        void Gather(SimContext sim, ParticleWind wind, Vector3 eye)
        {
            var nodes = sim.Fire?.Nodes; int n = nodes?.Count ?? 0;
            for (int i = 0; i < _count; i++) { _s[i].Heat = _s[i].Amount = _s[i].Weight = _s[i].Steam = _s[i].Reach = _s[i].Height = 0f; _s[i].At = Vector3.zero; _s[i].Tint = Color.clear; }
            float cell = n > 220 ? 28f : n > 60 ? 18f : 11f;
            for (int i = 0; i < n; i++)
            {
                FireNode f = nodes[i]; if (f.State == BurnState.Unburned || f.State == BurnState.Extinguished && f.Temperature < 90f) continue; Vector3 p = Conv.V(f.Position); long key = (long)Mathf.FloorToInt(p.x / cell) * 1000003L + Mathf.FloorToInt(p.z / cell) + (n > 220 ? 7L << 40 : n > 60 ? 3L << 40 : 0L); int at = -1; for (int k = 0; k < _count; k++) if (_s[k].Key == key) { at = k; break; }
                float weight = 0.02f + f.HeatRelease + 0.3f * f.Smoke; if (at < 0) { if (_count < MaxSources) at = _count++; else continue; _s[at] = new Source { Key = key, Next = SimRandom.Value01((uint)f.Id, 9u) }; }
                ref Source s = ref _s[at]; FireFuelLook look = FireFuelLook.Of(f, sim); float wetting = Mathf.Clamp01(wind.AirAt(p.x, p.z).Rain / 40f) + Mathf.Clamp01(f.Moisture * 1.5f - 0.3f) + (f.State == BurnState.Extinguished ? 1f : 0f);
                s.At += p * weight; s.Weight += weight; s.Heat += f.HeatRelease; s.Amount += f.Smoke * look.Smoke; s.Steam += weight * Mathf.Clamp01(wetting); s.Tint += look.Now(f) * weight; s.Reach = Mathf.Max(s.Reach, f.Radius); s.Height = Mathf.Max(s.Height, f.State == BurnState.Flaming ? f.FlameHeight : 0f); s.Seen = _frame;
            }
            for (int i = _count - 1; i >= 0; i--) { if (_s[i].Seen != _frame || _s[i].Weight <= 0f) { _s[i] = _s[--_count]; continue; } float w = 1f / _s[i].Weight; _s[i].At *= w; _s[i].Tint *= w; _s[i].Steam *= w; }
        }

        void Puff(in Source s, ParticleWind wind, ParticlePuffs puffs, float share)
        {
            var dice = new ParticleDice((uint)s.Key, ++_n); float heat = Mathf.Max(0.01f, s.Heat), size = Mathf.Clamp(0.45f + 0.55f * Mathf.Sqrt(heat) + s.Reach * 0.28f, 0.35f, 5.5f) * dice.Range(0.75f, 1.25f); Vector3 at = s.At + new Vector3(dice.Bell(), 0f, dice.Bell()) * (s.Reach + size); at.y = s.At.y + s.Height * dice.Range(0.55f, 0.95f) + size * 0.3f; Vector3 w = wind.At(at, Mathf.Max(1f, s.Height));
            // Plume rise of a line of fire: speed at the flame tips goes with the fifth root of the heat; it slows as cool air is drawn in.
            float lift = 1.9f * Mathf.Pow(heat * 700f, 0.2f); ref Puff p = ref puffs.Add(); p.Position = at + w * (s.Height > 0f ? 0.25f * s.Height / Mathf.Max(1.5f, lift) : 0f); p.Rise = lift * dice.Range(0.55f, 0.9f); p.Own = dice.Ball() * (0.3f + 0.12f * lift); p.Radius = size; p.Grow = size * 0.45f + 0.35f; p.Drag = 0.9f; p.FadeIn = 0.45f;
            float thick = Mathf.Clamp(0.55f + s.Amount * 0.9f, 0.3f, 2.8f) / Mathf.Max(0.35f, share); p.Mass = Mathf.Min(4f, thick) * size * size * dice.Range(0.7f, 1.3f); p.Life = Mathf.Clamp(12f + 7f * Mathf.Sqrt(heat), 9f, 34f) * dice.Range(0.8f, 1.2f); p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell() * 0.25f; p.Sheet = PuffSheet.Smoke; p.Cell = (byte)dice.Pick(16);
            // Steam where rain or a hose meets hot fuel: a share of the puffs turn white and vanish sooner, as the droplets dry up.
            bool steam = dice.Next() < s.Steam * 0.75f; if (steam) { p.Tint = ParticleTint.Pack(ParticleTint.Steam); p.Life *= 0.4f; p.Mass *= 0.6f; } else p.Tint = ParticleTint.Pack(ParticleTint.Vary(s.Tint, 0.16f, ref dice));
        }

        /// <summary>Smoke squeezed out of closed buildings: at the eaves and gables, on the side the wind sucks at, as thick as the room behind is full.</summary>
        public void Leaks(float dt, SimContext sim, ParticleWind wind, ParticlePuffs puffs, Vector3 eye, float density)
        {
            var all = sim.Structures?.All; if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                StructureInstance s = all[i]; if (s.Rooms == null || s.Rooms.Length == 0) continue; float smoke = 0f, warm = 20f; for (int r = 0; r < s.Rooms.Length; r++) if (s.Rooms[r].Smoke > smoke) { smoke = s.Rooms[r].Smoke; warm = s.Rooms[r].Temperature; }
                if (smoke < 0.04f) continue; Vector3 origin = Conv.V(s.Pose.Position); if ((origin - eye).sqrMagnitude > 2500f * 2500f) continue; ref double next = ref _leak[i % _leak.Length]; next += dt * (3f + 9f * smoke) * density; int n = (int)System.Math.Min(4.0, next); next -= n; if (next > 4.0) next = 0.0; if (n == 0) continue;
                StructureArchetype a = s.Archetype; float hx = a.Footprint.X * 0.5f + 0.3f, hz = a.Footprint.Y * 0.5f + 0.3f; if (hx < 1f) { hx = a.HalfExtents.X; hz = a.HalfExtents.Z; } Vector3 w = wind.At(origin + Vector3.up * a.EaveHeight, a.EaveHeight); Quaternion q = Conv.Q(s.Pose.Rotation); Vector3 local = Quaternion.Inverse(q) * w;
                for (int k = 0; k < n; k++)
                {
                    // Along either eave or through a gable vent; two times in three on the lee side, where the pressure is lowest.
                    var dice = new ParticleDice((uint)s.Id + 60000u, ++_n); bool gable = dice.Chance(0.28f), lee = dice.Chance(0.72f); Vector3 at; float along = dice.Range(-0.95f, 0.95f); bool ridgeX = hx >= hz;
                    if (gable) { float e = (ridgeX ? local.x : local.z) * (lee ? 1f : -1f) >= 0f ? 1f : -1f, y = Mathf.Lerp(a.EaveHeight, a.RidgeHeight, dice.Range(0.45f, 0.85f)); at = ridgeX ? new Vector3(e * hx, y, dice.Bell() * 0.5f) : new Vector3(dice.Bell() * 0.5f, y, e * hz); }
                    else { float e = (ridgeX ? local.z : local.x) * (lee ? 1f : -1f) >= 0f ? 1f : -1f; at = ridgeX ? new Vector3(along * hx, a.EaveHeight, e * hz) : new Vector3(e * hx, a.EaveHeight, along * hz); }
                    ref Puff p = ref puffs.Add(); p.Position = origin + q * at; Vector3 outward = q * new Vector3(at.x, 0f, at.z).normalized; p.Own = outward * dice.Range(0.4f, 1.2f); p.Radius = dice.Range(0.16f, 0.34f); p.Grow = dice.Range(0.35f, 0.7f); p.Rise = 0.6f + 0.012f * Mathf.Clamp(warm - 20f, 0f, 260f); p.Mass = (0.35f + 1.6f * smoke) * p.Radius * p.Radius * 3f; p.Life = dice.Range(5f, 11f); p.FadeIn = 0.3f; p.Drag = 1.2f;
                    p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell() * 0.7f; p.Sheet = PuffSheet.Smoke; p.Cell = (byte)dice.Pick(16); float dark = Mathf.Clamp01((warm - 150f) / 350f); p.Tint = ParticleTint.Pack(Color.Lerp(new Color(0.60f, 0.58f, 0.53f), new Color(0.14f, 0.125f, 0.11f), dark));
                }
            }
        }

        /// <summary>Grows the columns that a fire already has when the world is first seen, in coarse steps of the present wind.</summary>
        public void Prewarm(float seconds, double time, SimContext sim, ParticleWind wind, ParticlePuffs puffs, Vector3 eye, float density)
        {
            const float Dt = 0.5f; for (float t = 0f; t < seconds; t += Dt) { Step(Dt, time, sim, wind, puffs, eye, density); Leaks(Dt, sim, wind, puffs, eye, density); puffs.Step(Dt, wind, sim.Terrain); }
        }
    }
}
