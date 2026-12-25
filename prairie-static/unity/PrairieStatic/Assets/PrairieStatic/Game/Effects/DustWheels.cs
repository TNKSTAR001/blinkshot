using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>How readily a surface gives up dust, straw or stones, before water is counted.</summary>
    public struct DustSoil
    {
        /// <summary>Dust 0..1 per metre at 25 m/s; plant scraps; clods and stones; colour of the dust.</summary>
        public float Dust, Scraps, Clods; public Color Tint;
        public static DustSoil Of(SurfaceType s) => s switch
        {
            SurfaceType.Gravel => new DustSoil { Dust = 1f, Clods = 0.6f, Tint = ParticleTint.GravelDust }, SurfaceType.Dirt => new DustSoil { Dust = 0.9f, Clods = 0.5f, Tint = ParticleTint.DirtDust },
            SurfaceType.Clay => new DustSoil { Dust = 0.75f, Clods = 0.6f, Tint = ParticleTint.ClayDust }, SurfaceType.Stubble => new DustSoil { Dust = 0.45f, Scraps = 1f, Clods = 0.2f, Tint = ParticleTint.StrawDust },
            SurfaceType.Wheat => new DustSoil { Dust = 0.12f, Scraps = 1f, Tint = ParticleTint.StrawDust }, SurfaceType.Grass => new DustSoil { Dust = 0.10f, Scraps = 0.5f, Clods = 0.3f, Tint = ParticleTint.DirtDust },
            SurfaceType.RiverBed => new DustSoil { Dust = 0.5f, Clods = 0.6f, Tint = ParticleTint.GravelDust }, SurfaceType.Asphalt => new DustSoil { Dust = 0.045f, Tint = ParticleTint.GravelDust },
            SurfaceType.Concrete => new DustSoil { Dust = 0.05f, Tint = ParticleTint.Concrete }, SurfaceType.BridgeDeck => new DustSoil { Dust = 0.05f, Tint = ParticleTint.Concrete }, _ => default
        };
        /// <summary>Share of its dust a soil still gives at this wetness. A film of water is enough to hold it; damp soil under a dry crust gives half.</summary>
        public static float Dry(float wetness, float moisture) { float a = Mathf.Clamp01(1f - wetness * 5f), b = Mathf.Clamp01(1.35f - moisture * 1.5f); return a * a * b; }
    }

    /// <summary>What tyres throw up: dust from dry ground by speed, load and slip; clods and stones from spin; rubber smoke from a skid on pavement; and steam from a holed radiator.</summary>
    public sealed class DustWheels
    {
        sealed class Track { public readonly double[] Next = new double[8]; public readonly float[] Smoke = new float[8]; public double Steam; public float Wind; public int Seen; }
        readonly Dictionary<int, Track> _tracks = new Dictionary<int, Track>(); int _frame;
        /// <summary>Metres between puffs of one wheel.</summary>
        const float Spacing = 1.15f;

        public void Clear() => _tracks.Clear();

        public void Step(float dt, float alpha, double time, SimContext sim, ParticleWind wind, ParticlePuffs puffs, ParticleScraps scraps, Vector3 eye, float density)
        {
            _frame++; var all = sim.Vehicles.All;
            for (int v = 0; v < all.Count; v++)
            {
                VehicleState car = all[v]; Pose3 pose = Conv.Between(car.PreviousBody, car.Body, alpha); Vector3 at = Conv.V(pose.Position); float away = (at - eye).sqrMagnitude; if (away > 1400f * 1400f || car.Wheels == null) continue;
                if (!_tracks.TryGetValue(car.Id, out Track t)) { t = new Track(); for (int i = 0; i < 8; i++) t.Next[i] = car.Odometer; _tracks.Add(car.Id, t); }
                Quaternion q = Conv.Q(pose.Rotation); Vector3 move = Conv.V(car.Body.Velocity), forward = q * Vector3.forward, right = q * Vector3.right; float flat = Mathf.Sqrt(move.x * move.x + move.z * move.z);
                for (int i = 0; i < car.Wheels.Length && i < 8; i++) Wheel(car, i, t, q, at, move, forward, right, flat, dt, time, sim, puffs, scraps, density * (away > 400f * 400f ? 0.5f : 1f));
                Steam(car, t, q, at, move, time, dt, puffs);
            }
        }

        void Wheel(VehicleState car, int i, Track t, Quaternion q, Vector3 at, Vector3 move, Vector3 forward, Vector3 right, float flat, float dt, double time, SimContext sim, ParticlePuffs puffs, ParticleScraps scraps, float density)
        {
            ref WheelState w = ref car.Wheels[i]; if (w.Detached || !w.Contact) { t.Next[i] = car.Odometer; return; }
            WheelDef def = car.Def.Wheels[i]; Vector3 spot = Conv.V(w.ContactPoint); float slip = Mathf.Abs(w.SpinRate * def.Radius - Vector3.Dot(move, forward)), side = Mathf.Abs(Vector3.Dot(move, right)), scrub = Mathf.Sqrt(slip * slip + side * side), load = Mathf.Clamp(w.Load / Mathf.Max(1f, car.Def.Mass * 2.45f), 0f, 2f);
            DustSoil soil = DustSoil.Of(w.Surface); float wet = Mathf.Max(w.WaterDepth > 0.001f ? 1f : 0f, sim.Ground?.Wetness(spot.x, spot.z) ?? 0f), dry = DustSoil.Dry(wet, sim.Ground?.SoilMoisture(spot.x, spot.z) ?? 0.2f);
            bool rear = def.HubLocal.Z < 0f; float outer = Mathf.Sign(def.HubLocal.X);

            // Dust by the metre: the tyre pumps it out and the wake behind the car lifts it. The front wheels feed the rear ones, so most of it leaves at the back.
            double travelled = car.Odometer; float busy = Mathf.Clamp01((flat - 1.5f) / 5f) * Mathf.Pow(flat / 25f, 1.1f) + 0.10f * Mathf.Min(6f, scrub); float strength = soil.Dust * dry * busy * (rear ? 1f : 0.42f) * (0.45f + 0.55f * load);
            if (strength > 0.012f)
            {
                float step = Spacing / Mathf.Clamp(density, 0.25f, 1.5f) * (rear ? 1f : 1.7f) * (flat > 12f ? 1f + (flat - 12f) / 30f : 1f);
                // A spinning wheel digs without getting anywhere, so slip counts as distance too.
                t.Next[i] -= Mathf.Max(0f, scrub - 0.3f * flat) * dt * 0.5; if (travelled - t.Next[i] > 12f) t.Next[i] = travelled - step;
                for (int n = 0; n < 4 && travelled - t.Next[i] >= step; n++)
                {
                    t.Next[i] += step; float back = (float)(travelled - t.Next[i]); var dice = new ParticleDice((uint)(car.Id * 8 + i), (uint)(long)(t.Next[i] * 8.0)); float big = Mathf.Lerp(0.30f, 0.62f, Mathf.Clamp01(flat / 25f)) * dice.Range(0.8f, 1.25f);
                    ref Puff p = ref puffs.Add(); p.Position = spot - (flat > 0.5f ? move / flat : forward) * (back + 0.25f) + right * (outer * 0.12f) + Vector3.up * (big * 0.35f) + dice.Ball() * 0.16f;
                    p.Own = move * dice.Range(0.16f, 0.36f) + right * (outer * dice.Range(0.1f, 0.9f) * (0.3f + flat * 0.03f)) + Vector3.up * dice.Range(0.25f, 1.1f) * Mathf.Min(1.6f, 0.3f + flat * 0.05f) + dice.Ball() * (0.2f + 0.035f * flat);
                    p.Radius = big; p.Grow = dice.Range(0.8f, 1.5f) * (0.25f + flat / 25f); p.Mass = 2.4f * strength * dice.Range(0.6f, 1.4f) * big * big; p.Life = dice.Range(9f, 17f) * Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(strength * 1.6f)); p.Drag = 1.5f; p.FadeIn = 0.07f;
                    p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell() * 0.6f; p.Sheet = dice.Chance(0.55f) ? PuffSheet.Dust : PuffSheet.Smoke; p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(ParticleTint.Vary(soil.Tint, 0.10f, ref dice)); p.Low = true;
                }
            }
            else t.Next[i] = travelled;

            // Clods, stones and torn plants from a wheel that spins or slides.
            float throwing = scrub * (soil.Clods + soil.Scraps) * (wet > 0.5f ? 1.4f : 1f) * load; if (throwing > 1.5f)
            {
                var dice = new ParticleDice((uint)(car.Id * 8 + i) + 901u, (uint)(long)(time * 120.0)); if (dice.Chance(Mathf.Min(0.9f, throwing * 0.05f * dt * 60f)))
                {
                    ref Scrap s = ref scraps.Add(); bool plant = dice.Next() * (soil.Clods + soil.Scraps) < soil.Scraps; s.Kind = plant ? ScrapKind.Chaff : ScrapKind.Clod; s.Cell = ParticleScraps.CellOf(s.Kind, dice.Bits()); s.Position = spot - forward * 0.3f + Vector3.up * 0.1f;
                    float spin = Mathf.Sign(w.SpinRate * def.Radius - Vector3.Dot(move, forward)); s.Velocity = move * 0.75f - forward * (spin * scrub * dice.Range(0.25f, 0.7f)) + Vector3.up * dice.Range(1f, 2f + scrub * 0.4f) + dice.Ball() * 1.5f; s.HalfWidth = s.HalfLength = plant ? dice.Range(0.03f, 0.07f) : dice.Range(0.008f, 0.03f);
                    s.Lag = plant ? 0.25f : 3f; s.Fall = plant ? 1.4f : 26f; s.Life = plant ? 4f : 1.8f; s.Spin = dice.Range(-14f, 14f); s.Phase = dice.Next(); s.Axis = dice.OnCircle(); s.Tint = ParticleTint.Pack(plant ? Color.white : wet > 0.4f ? ParticleTint.Soil : soil.Tint * 0.7f);
                }
            }

            // Rubber smoke: sliding speed times load is the heat put into the tread.
            bool paved = w.Surface == SurfaceType.Asphalt || w.Surface == SurfaceType.Concrete || w.Surface == SurfaceType.BridgeDeck; float hot = paved && wet < 0.15f && scrub > 4f ? scrub * load * Mathf.Clamp01(w.SlipFraction - 0.8f) : 0f; t.Smoke[i] += hot * dt * 1.1f;
            for (int n = 0; n < 3 && t.Smoke[i] >= 1f; n++)
            {
                t.Smoke[i] -= 1f; var dice = new ParticleDice((uint)(car.Id * 8 + i) + 77u, (uint)(long)(time * 240.0) + (uint)n); ref Puff p = ref puffs.Add(); p.Position = spot + Vector3.up * 0.12f + dice.Ball() * 0.12f; p.Own = move * dice.Range(0.12f, 0.35f) + dice.Ball() * 0.8f + Vector3.up * 0.4f;
                p.Radius = 0.22f; p.Grow = dice.Range(0.9f, 1.4f); p.Mass = 0.30f * Mathf.Min(2f, hot / 8f); p.Life = dice.Range(2.2f, 4.5f); p.Rise = 0.35f; p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell(); p.Sheet = PuffSheet.Smoke; p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(ParticleTint.TyreSmoke);
            }
        }

        /// <summary>A holed radiator steams for as long as there is water in a hot engine, faster in the airstream and thinner when it is nearly dry.</summary>
        void Steam(VehicleState car, Track t, Quaternion q, Vector3 at, Vector3 move, double time, float dt, ParticlePuffs puffs)
        {
            float hole = car.PartDamage[(int)VehiclePart.Radiator], heat = Mathf.Clamp01((car.CoolantTemp - 88f) / 30f) * (car.EngineRunning ? 1f : 0.6f); float rate = hole < 0.15f ? Mathf.Clamp01((car.CoolantTemp - 118f) / 10f) * 5f : heat * (4f + 16f * hole); if (rate <= 0.05f) { t.Steam = 0.0; return; }
            t.Steam += rate * dt; for (int n = 0; n < 3 && t.Steam >= 1.0; n++)
            {
                t.Steam -= 1.0; var dice = new ParticleDice((uint)car.Id + 5501u, (uint)(long)(time * 240.0) + (uint)n); float x = dice.Range(-0.55f, 0.55f); bool hoodGone = car.PartMissing[(int)VehiclePart.Hood];
                Vector3 local = hoodGone ? new Vector3(x, 1.0f, car.Def.Length * 0.36f) : dice.Chance(0.6f) ? new Vector3(x * 1.3f, 1.02f, car.Def.Length * 0.27f) : new Vector3(x, 0.75f, car.Def.Length * 0.49f);
                ref Puff p = ref puffs.Add(); p.Position = at + q * local; p.Own = move * 0.75f + q * new Vector3(x * 0.6f, dice.Range(0.6f, 1.5f), 0.3f); p.Radius = 0.10f; p.Grow = dice.Range(0.45f, 0.8f); p.Mass = 0.035f * Mathf.Min(1.5f, rate / 8f); p.Life = dice.Range(1.2f, 2.6f); p.Rise = dice.Range(0.5f, 1.0f); p.Drag = 3f;
                p.Angle = dice.Range(0f, 6.28f); p.Spin = dice.Bell() * 1.5f; p.Sheet = PuffSheet.Smoke; p.Cell = (byte)dice.Pick(16); p.Tint = ParticleTint.Pack(ParticleTint.Steam);
            }
        }
    }
}
