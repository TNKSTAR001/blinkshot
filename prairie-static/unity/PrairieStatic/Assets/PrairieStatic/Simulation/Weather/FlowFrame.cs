namespace PrairieStatic.Sim
{
    /// <summary>All storms and the gust pattern prepared for one instant. Building one costs about as much as a few samples, so frames are reused for every query at the same time.</summary>
    internal sealed class FlowFrame
    {
        public double Time = double.NaN; public int Count; public CellFlow[] Cells; public GustField Gust;
        /// <summary>Queries using this frame right now, and when it was last picked; guarded by the owner's lock.</summary>
        public int Readers; public long LastUse;
        public FlowFrame(int cells) { Cells = new CellFlow[cells]; }
    }
}
