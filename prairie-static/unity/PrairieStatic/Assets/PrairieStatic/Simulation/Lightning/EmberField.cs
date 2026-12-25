using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Burning flakes carried by the real wind. Each one is pulled toward the air it is in within a fraction of a second, rises in the plume that
    /// threw it, sinks at its own terminal speed, and burns away as it flies. Where it lands is up to the wind, not to a table.
    /// </summary>
    internal sealed class EmberField
    {
        public const int Capacity = 256;
        public struct Origin
        {
            /// <summary>Air around the ember, refreshed ten times a second, and the updraft it still rides, m/s.</summary>
            public Vec3 Air; public float Lift, Sink; public int Node, Incident, Event;
        }
        public readonly PoolList<EmberState> Flakes = new PoolList<EmberState>(Capacity); public readonly Origin[] From = new Origin[Capacity];

        public void Clear() => Flakes.Clear();
        public bool Full => Flakes.Count >= Capacity;

        /// <param name="lift">Updraft over the fire, m/s.</param><param name="mass">Grams.</param><param name="life">Seconds it keeps glowing.</param>
        public void Throw(Vec3 at, Vec3 velocity, Vec3 air, float lift, float mass, float life, int node, int incident, int ev)
        {
            if (Full || !at.IsFinite) return; int i = Flakes.Add(new EmberState { Position = at, Velocity = velocity, Mass = mass, Life = life });
            // flat bark and leaf fragments: a tenth of a gram sinks at about 1.8 m/s, a gram at 3.4
            From[i] = new Origin { Air = air, Lift = lift, Sink = 3.4f * MathF.Pow(MathF.Max(0.01f, mass), 0.28f), Node = node, Incident = incident, Event = ev };
        }
        public void Remove(int i) { Flakes.RemoveSwap(i); From[i] = From[Flakes.Count]; From[Flakes.Count] = default; }

        /// <summary>Moves one ember by a tick. Returns true while it is still alight.</summary>
        public bool Move(int i, float dt)
        {
            ref EmberState e = ref Flakes.Items[i]; ref Origin o = ref From[i]; var toward = new Vec3(o.Air.X, o.Air.Y + o.Lift - o.Sink, o.Air.Z); e.Velocity += (toward - e.Velocity) * MathF.Min(1f, dt * SimConstants.Gravity / MathF.Max(0.5f, o.Sink));
            e.Position += e.Velocity * dt; o.Lift *= 1f - MathF.Min(1f, dt / 2.6f); e.Life -= dt; e.Mass *= 1f - MathF.Min(1f, dt / 40f); return e.Life > 0f;
        }
    }
}
