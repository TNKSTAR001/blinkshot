namespace PrairieStatic.Sim
{
    /// <summary>
    /// Connects what an instrument or a camera recorded to what really caused it, by the rule every module shares: a vortex owns the wind when it supplies
    /// at least 60 % of the speed, and the cause is then its touchdown; otherwise the parent storm owns it. Reads the log backwards, so it is called when
    /// something is logged, never every tick.
    /// </summary>
    internal static class WindTruth
    {
        const float VortexShare = 0.6f; const int MaxLookBack = 20000;

        public static bool OwnedByVortex(in AtmosphereSample air) => air.DominantVortex != 0 && air.VortexSpeed >= VortexShare * air.Wind.Length;

        public static void Resolve(SimContext ctx, in AtmosphereSample air, in Vec3 at, out EntityRef source, out int causeEvent)
        {
            if (OwnedByVortex(air)) { source = new EntityRef(EntityKind.Vortex, air.DominantVortex); causeEvent = Touchdown(ctx, air.DominantVortex); return; }
            source = Storm(ctx, at); causeEvent = 0;
        }

        /// <summary>Latest touchdown of a vortex, else the event that formed it, else the same for its parent. 0 when the log knows nothing.</summary>
        public static int Touchdown(SimContext ctx, int vortex)
        {
            for (int depth = 0; vortex != 0 && depth < 4; depth++)
            {
                var self = new EntityRef(EntityKind.Vortex, vortex); int found = LastEvent(ctx, self, SimEventType.TornadoTouchdown); if (found == 0) found = LastEvent(ctx, self, SimEventType.VortexFormed); if (found != 0) return found;
                int parent = 0; var live = ctx.Vortices?.Live; if (live != null) for (int i = 0; i < live.Count; i++) { VortexState v = live[i]; if (v.Id == vortex) { parent = v.ParentId; break; } }
                if (parent == vortex) break; vortex = parent;
            }
            return 0;
        }

        /// <summary>The nearest storm, which owns hail, rain and straight-line wind.</summary>
        public static EntityRef Storm(SimContext ctx, in Vec3 at)
        {
            var cells = ctx.Weather?.Cells; if (cells == null || cells.Count == 0) return EntityRef.None; int best = 0; float near = float.MaxValue;
            for (int i = 0; i < cells.Count; i++) { StormCellState c = cells[i]; float d = (c.MesoCenter - at.XZ).SqrLength; if (d < near) { near = d; best = c.Id; } }
            return new EntityRef(EntityKind.StormCell, best);
        }

        public static int LastEvent(SimContext ctx, EntityRef subject, SimEventType type)
        {
            var log = ctx.Events; if (log == null) return 0;
            for (int i = log.Count - 1, seen = 0; i >= 0 && seen < MaxLookBack; i--, seen++) { SimEvent e = log[i]; if (e.Type == type && e.Subject.Kind == subject.Kind && e.Subject.Id == subject.Id) return e.Id; }
            return 0;
        }
    }
}
