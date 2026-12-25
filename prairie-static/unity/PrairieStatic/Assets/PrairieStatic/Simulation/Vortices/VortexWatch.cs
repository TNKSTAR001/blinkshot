using System;

namespace PrairieStatic.Sim
{
    /// <summary>What the vortex system remembers about one storm cell between ticks.</summary>
    internal sealed class VortexWatch
    {
        public int CellId;
        /// <summary>Vortex currently growing under the storm's low-level centre, 0 when there is none.</summary>
        public int Attached;
        /// <summary>Progress of stretching toward a new circulation, and the amount this attempt needs.</summary>
        public float Charge, Need;
        /// <summary>Seconds before the storm can try again after losing or failing a circulation.</summary>
        public float Rest;
        /// <summary>Smoothed velocity of the low-level centre relative to the storm, m/s, and the offset it was measured from.</summary>
        public Vec2 Drift, Offset; public bool Seen;
        /// <summary>Latest logged event about this storm's rotation. Vortices that form point back to it.</summary>
        public int CauseEvent;

        public void Follow(in StormCellState c, float dt)
        {
            if (Seen)
            {
                Vec2 rate = (c.MesoOffset - Offset) * (1f / dt);
                // A new low-level centre taking over is a change of which centre is meant, not air moving at hundreds of metres per second.
                if (rate.SqrLength < 45f * 45f) Drift += (rate - Drift) * MathX.Approach(dt, 3f);
            }
            Offset = c.MesoOffset; Seen = true;
        }

        public void Sync(VortexStateIo io)
        {
            io.Sync("cell", ref CellId); io.Sync("attached", ref Attached); io.Sync("charge", ref Charge); io.Sync("need", ref Need); io.Sync("rest", ref Rest);
            io.Sync("drift", ref Drift); io.Sync("offset", ref Offset); io.Sync("seen", ref Seen); io.Sync("cause", ref CauseEvent);
        }
    }
}
