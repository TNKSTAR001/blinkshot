namespace PrairieStatic.Sim.Landscape
{
    /// <summary>Lets flying debris take fences down. Implemented by CropSystem; absent when crops are a stand-in.</summary>
    internal interface IFenceTargets { void StrikeFences(Vec2 from, Vec2 to, EntityRef by, int causeEvent); }
}
