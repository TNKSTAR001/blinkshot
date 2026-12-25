namespace PrairieStatic.Sim
{
    /// <summary>
    /// Who gets the blame for wind on a vehicle, by the rule every module uses: a vortex owns it when it supplies at least 60 % of the speed, and the cause
    /// is then its touchdown; otherwise it is straight-line wind of the nearest storm. Reads the log backwards, so call it for events, not every tick.
    /// </summary>
    internal static class WindBlame
    {
        public static void Resolve(SimContext ctx, in AtmosphereSample air, in Vec3 at, out EntityRef source, out int causeEvent)
        {
            source = EntityRef.None; causeEvent = 0; if (ctx == null) return;
            if (air.DominantVortex != 0 && air.VortexSpeed >= 0.6f * air.Wind.Length) { source = new EntityRef(EntityKind.Vortex, air.DominantVortex); causeEvent = Touchdown(ctx, air.DominantVortex); return; }
            source = Storm(ctx, at);
        }
        /// <summary>The nearest storm, for hail and straight-line wind.</summary>
        public static EntityRef Storm(SimContext ctx, in Vec3 at)
        {
            var cells = ctx.Weather?.Cells; if (cells == null || cells.Count == 0) return EntityRef.None; int best = 0; float near = float.MaxValue;
            for (int i = 0; i < cells.Count; i++) { float d = (cells[i].Position - at.XZ).SqrLength; if (d < near) { near = d; best = cells[i].Id; } }
            return new EntityRef(EntityKind.StormCell, best);
        }
        /// <summary>Latest touchdown of a vortex, else the event that formed it, else the same for its parent. 0 when the log knows nothing.</summary>
        public static int Touchdown(SimContext ctx, int vortex)
        {
            if (ctx.Events == null) return 0;
            for (int depth = 0; vortex != 0 && depth < 4; depth++)
            {
                int formed = 0;
                for (int i = ctx.Events.Count - 1; i >= 0; i--)
                {
                    SimEvent e = ctx.Events[i]; if (e.Subject.Kind != EntityKind.Vortex || e.Subject.Id != vortex) continue;
                    if (e.Type == SimEventType.TornadoTouchdown) return e.Id; if (e.Type == SimEventType.VortexFormed && formed == 0) formed = e.Id;
                }
                if (formed != 0) return formed; int parent = 0; var live = ctx.Vortices?.Live; if (live != null) for (int i = 0; i < live.Count; i++) if (live[i].Id == vortex) parent = live[i].ParentId;
                if (parent == vortex) break; vortex = parent;
            }
            return 0;
        }
    }
}
