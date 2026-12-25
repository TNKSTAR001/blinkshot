namespace PrairieStatic.Sim
{
    public enum DeployPhase : byte { None, Checking, Lowering, Anchoring, Deployed, Retracting, Failed }
    /// <summary>State of an interceptor's skirts and ground anchors, for the interface and the review.</summary>
    [System.Serializable]
    public sealed class DeploymentState
    {
        public DeployPhase Phase; public float Progress;
        /// <summary>Four skirts and four anchors: 0..1 seal, 0..1 share of the anchor's rated hold in this soil, and whether an anchor has pulled out.</summary>
        public float[] SkirtSeal = new float[4], AnchorHold = new float[4], AnchorLoad = new float[4]; public bool[] AnchorFailed = new bool[4];
        /// <summary>Why it will not deploy, or what let go, in plain words. Null when all is well.</summary>
        public string Reason;
    }

    /// <summary>Lowering, skirts and anchors as simulated parts. Vehicles without them never leave None. Body author.</summary>
    internal sealed class Deployment
    {
        public readonly DeploymentState State = new DeploymentState();
        public void Tick(Rig r, SimContext ctx, double time, float dt) { }
        /// <summary>Anchor and skirt forces for one substep, through r.AddStepForce.</summary>
        public void Step(Rig r, SimContext ctx, float h) { }
        public void Save(SaveNode n) { }
        public void Load(SaveNode n) { }
    }
}
