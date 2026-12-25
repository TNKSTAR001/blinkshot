namespace PrairieStatic.Sim.Landscape
{
    /// <summary>Handbook properties of the things that fly, by MaterialKind.</summary>
    internal static class MaterialFacts
    {
        /// <summary>Density, kg/m3 (green wood for vegetation).</summary>
        public static float Density(MaterialKind m)
        {
            switch (m)
            {
                case MaterialKind.Softwood: case MaterialKind.PlankBoard: case MaterialKind.ClapboardSiding: return 510f;
                case MaterialKind.Hardwood: case MaterialKind.Vegetation: return 720f;
                case MaterialKind.Plywood: return 600f; case MaterialKind.Osb: return 640f; case MaterialKind.Drywall: return 750f;
                case MaterialKind.Brick: return 1900f; case MaterialKind.Concrete: return 2350f; case MaterialKind.ReinforcedConcrete: return 2450f;
                case MaterialKind.CorrugatedSteel: case MaterialKind.StructuralSteel: case MaterialKind.StandingSeam: case MaterialKind.Tin: return 7850f;
                case MaterialKind.Glass: return 2500f; case MaterialKind.AsphaltShingle: return 1150f; case MaterialKind.VinylSiding: return 1400f;
                case MaterialKind.FiberCement: return 1400f; case MaterialKind.Insulation: return 20f; case MaterialKind.Rubber: return 1200f;
                case MaterialKind.Plastic: return 950f; case MaterialKind.Soil: return 1500f; case MaterialKind.Fabric: return 400f;
                case MaterialKind.Copper: return 8900f; case MaterialKind.Aluminium: return 2700f; default: return 800f;
            }
        }

        /// <summary>Bare metal bridges conductors. Everything else needs a wet surface and time to carbonise.</summary>
        public static bool Conducts(MaterialKind m) =>
            m == MaterialKind.CorrugatedSteel || m == MaterialKind.StructuralSteel || m == MaterialKind.StandingSeam || m == MaterialKind.Tin || m == MaterialKind.Copper || m == MaterialKind.Aluminium;

        /// <summary>Thin sheet that folds round whatever stops it, so it can stay hanging on a wire.</summary>
        public static bool Drapes(MaterialKind m) =>
            m == MaterialKind.CorrugatedSteel || m == MaterialKind.StandingSeam || m == MaterialKind.Tin || m == MaterialKind.Aluminium || m == MaterialKind.Fabric || m == MaterialKind.Plastic || m == MaterialKind.VinylSiding;

        /// <summary>Sliding friction on turf or soil before wetness.</summary>
        public static float GroundFriction(MaterialKind m)
        {
            switch (m)
            {
                case MaterialKind.CorrugatedSteel: case MaterialKind.StandingSeam: case MaterialKind.Tin: case MaterialKind.Aluminium: case MaterialKind.Copper: return 0.42f;
                case MaterialKind.StructuralSteel: return 0.45f; case MaterialKind.Glass: case MaterialKind.Plastic: case MaterialKind.VinylSiding: return 0.38f;
                case MaterialKind.Brick: case MaterialKind.Concrete: case MaterialKind.ReinforcedConcrete: case MaterialKind.Rubber: return 0.6f;
                case MaterialKind.Vegetation: return 0.62f; default: return 0.5f;
            }
        }

        /// <summary>Normal restitution against ground for a hard landing.</summary>
        public static float Bounce(MaterialKind m)
        {
            switch (m)
            {
                case MaterialKind.CorrugatedSteel: case MaterialKind.StandingSeam: case MaterialKind.Tin: case MaterialKind.Aluminium: return 0.18f;
                case MaterialKind.Softwood: case MaterialKind.Hardwood: case MaterialKind.PlankBoard: case MaterialKind.Plywood: case MaterialKind.Osb: return 0.28f;
                case MaterialKind.Rubber: return 0.5f; case MaterialKind.Insulation: case MaterialKind.Fabric: case MaterialKind.Vegetation: case MaterialKind.Drywall: return 0.06f;
                default: return 0.15f;
            }
        }
    }
}
