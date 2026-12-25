using System;

namespace PrairieStatic.Sim.Landscape
{
    /// <summary>
    /// Species constants for the tree model. The tree is a tapered cantilever with a sail on top: drag on what is left of the crown bends the
    /// trunk and turns the root plate, and whichever gives first decides between a snapped and an uprooted tree. Crowns stream in strong wind,
    /// so drag grows more slowly than speed squared. With the variability below, medians land near the hardwood and softwood damage indicators:
    /// small limbs 27 m/s, large branches 33, uprooted 40, snapped 48, only stubs left 62 (3 s gusts at 10 m).
    /// </summary>
    public readonly struct TreeTraits
    {
        /// <summary>Bending strength of green wood with knots, Pa; green density, kg/m3.</summary>
        public readonly float Rupture, Density;
        /// <summary>Root anchorage: overturning moment per height times diameter squared, N m / m3, in moist but not wet soil (tree-pulling tests: 40 to 70 kN m / m3).</summary>
        public readonly float Anchorage;
        /// <summary>Share of the height carrying crown; drag coefficient on its silhouette at 10 m/s; how fast that coefficient falls with speed.</summary>
        public readonly float CrownDepth, Drag, Streaming;
        /// <summary>Speeds that take half the leaves and half the limbs, m/s.</summary>
        public readonly float LeafMedian, LimbMedian;
        TreeTraits(float rupture, float density, float anchorage, float depth, float drag, float streaming, float leaf, float limb) { Rupture = rupture; Density = density; Anchorage = anchorage; CrownDepth = depth; Drag = drag; Streaming = streaming; LeafMedian = leaf; LimbMedian = limb; }

        public static TreeTraits For(TreeSpecies s)
        {
            switch (s)
            {
                case TreeSpecies.Cottonwood: return new TreeTraits(31e6f, 790f, 52e3f, 0.70f, 0.58f, 0.70f, 36f, 41f);  // weak, brittle, wet ground
                case TreeSpecies.Elm: return new TreeTraits(42e6f, 860f, 60e3f, 0.66f, 0.56f, 0.70f, 38f, 45f);
                case TreeSpecies.RedCedar: return new TreeTraits(41e6f, 610f, 58e3f, 0.92f, 0.62f, 0.55f, 50f, 52f);     // dense evergreen cone, tough limbs, shallow roots
                case TreeSpecies.Oak: return new TreeTraits(45e6f, 1000f, 70e3f, 0.62f, 0.55f, 0.65f, 40f, 48f);
                case TreeSpecies.Hackberry: return new TreeTraits(38e6f, 800f, 62e3f, 0.66f, 0.56f, 0.70f, 38f, 44f);
                case TreeSpecies.DeadSnag: return new TreeTraits(18e6f, 480f, 34e3f, 0.60f, 0.16f, 0f, 1f, 34f);          // bare, dry, rotten at the foot
                default: return new TreeTraits(60e6f, 700f, 110e3f, 0.95f, 0.45f, 0.9f, 44f, 62f);                       // shrubs bend flat rather than break
            }
        }

        /// <summary>Height at which this tree breaks when the trunk goes, m. Stable per tree so views can cut the mesh there.</summary>
        public static float BreakHeight(in TreeDef t) => t.Height * (0.10f + 0.20f * SimRandom.Value01(t.Seed, 0xB4EAu));

        /// <summary>Seeded lognormal factor for one property of one individual.</summary>
        internal static float Vary(uint seed, uint property, float sigma)
        {
            // sum of four uniforms is close enough to a normal and keeps the tails bounded
            float n = (SimRandom.Value01(seed, property) + SimRandom.Value01(seed, property + 101u) + SimRandom.Value01(seed, property + 202u) + SimRandom.Value01(seed, property + 303u) - 2f) * 1.732f; return MathF.Exp(sigma * n);
        }
    }
}
