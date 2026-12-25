using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>Light from fires, and the embers that fly from them. A fire's light breathes with the slow pulse of the whole flame; it does not jitter.</summary>
    public sealed class FireGlow
    {
        const int MaxLights = 5; struct Hearth { public Vector3 At; public float Heat; public uint Id; } readonly Hearth[] _h = new Hearth[MaxLights]; int _count; double _loose; uint _n;
        /// <summary>Luminous intensity of a megawatt of flame in scene units at 1 m: about 13 000 candela over a sky that gives a white card 1 000 cd/m2.</summary>
        const float PerMegawatt = 4.2f;
        public int Hearths => _count;
        public void Clear() { _count = 0; _loose = 0.0; _n = 0; }

        public void Step(float dt, double time, double simTime, SimContext sim, ParticleWind wind, ParticleSparks sparks, ParticleBatch<SparkVertex> batch, LightField lights, in ParticleView view, float density, bool still)
        {
            var nodes = sim.Fire?.Nodes; _count = 0; if (nodes == null) return;
            // Nodes near one another share a light. A grass fire is a line of a few such hearths, which is how it lights the smoke and the ground.
            for (int i = 0; i < nodes.Count; i++)
            {
                FireNode n = nodes[i]; if (n.HeatRelease < 0.02f || n.Sheltered && n.Oxygen < 0.5f) continue; Vector3 p = Conv.V(n.Position); p.y += 0.5f * n.FlameHeight; int near = -1; float best = float.MaxValue; for (int k = 0; k < _count; k++) { float d = (_h[k].At - p).sqrMagnitude; if (d < best) { best = d; near = k; } }
                if (near < 0 || best > 13f * 13f && _count < MaxLights) { _h[_count++] = new Hearth { At = p, Heat = n.HeatRelease, Id = (uint)n.Id }; continue; } ref Hearth h = ref _h[near]; float w = n.HeatRelease / (h.Heat + n.HeatRelease); h.At += (p - h.At) * w; h.Heat += n.HeatRelease;
            }
            for (int i = 0; i < _count; i++)
            {
                ref Hearth h = ref _h[i]; float pace = 1.5f / Mathf.Sqrt(Mathf.Max(0.5f, Mathf.Sqrt(h.Heat))), breath = still ? 1f : 1f + 0.10f * SimNoise.Time1(time * pace, h.Id) + 0.05f * SimNoise.Time1(time * pace * 2.7, h.Id + 91u); float power = PerMegawatt * Mathf.Pow(h.Heat, 0.85f) * breath;
                lights.Submit(LocalLight.Point(h.At + Vector3.up * (0.4f + 0.25f * Mathf.Sqrt(h.Heat)), new Color(1f, 0.47f, 0.145f) * (1.45f * power), Mathf.Clamp(22f * Mathf.Sqrt(Mathf.Max(0.2f, h.Heat)), 14f, 170f)));
                SparkArcs.Glow(batch, h.At, new Color(1f, 0.42f, 0.12f), Mathf.Clamp(5f * Mathf.Sqrt(h.Heat), 2.5f, 45f), 0.05f * Mathf.Min(2.5f, h.Heat) * breath, 3f);
                if (dt <= 0f || (h.At - view.Eye).sqrMagnitude > 160f * 160f) continue; _loose += dt * Mathf.Min(46f, 5f + 9f * h.Heat) * density; int n = (int)System.Math.Min(5.0, _loose); _loose -= n; if (_loose > 5.0) _loose = 0.0;
                for (int k = 0; k < n; k++)
                {
                    // Small sparks that live a second or two in the rising gas. The embers that can start another fire are the simulation's own, below.
                    var dice = new ParticleDice(h.Id, ++_n); ref Spark s = ref sparks.Add(); float r = 0.8f + Mathf.Sqrt(h.Heat); s.Position = h.At + new Vector3(dice.Bell() * r, dice.Range(-0.4f, 0.6f), dice.Bell() * r); s.Velocity = dice.Ball() * 1.4f + Vector3.up * dice.Range(1.5f, 5f); s.Radius = dice.Range(0.0015f, 0.004f); s.Heat = dice.Range(1250f, 1500f); s.Cooling = dice.Range(130f, 330f); s.Drag = 3.2f; s.Lift = 9.81f + dice.Range(2f, 9f); s.Life = dice.Range(0.8f, 3f); s.Crackles = !still;
                }
            }
            Embers(time - simTime, sim, batch, view);
        }

        /// <summary>The simulation's embers with the streak they draw in a twentieth of a second. The list reorders itself, so nothing is remembered per ember.</summary>
        static void Embers(double ahead, SimContext sim, ParticleBatch<SparkVertex> batch, in ParticleView view)
        {
            var embers = sim.Fire.Embers; if (embers == null) return; float lead = Mathf.Clamp((float)ahead, -0.05f, 0.05f);
            for (int i = 0; i < embers.Count; i++)
            {
                EmberState e = embers[i]; Vector3 v = Conv.V(e.Velocity), p = Conv.V(e.Position) + v * lead; if (view.Depth(p, 1f) < 0f) continue; float heat = Mathf.Lerp(1050f, 1420f, Mathf.Clamp01(e.Life / 6f)); Vector3 tail = v * -0.05f;
                batch.Add(new SparkVertex { Centre = p, Color = ParticleSparks.Pack(ParticleSparks.HeatColor(heat)), Tail = new Vector4(tail.x, tail.y, tail.z, 0.006f + 0.35f * Mathf.Min(0.02f, e.Mass)), Look = new Vector4(ParticleSparks.Radiance(heat) * 1.4f, 0f, 0f, 0f) });
            }
        }
    }
}
