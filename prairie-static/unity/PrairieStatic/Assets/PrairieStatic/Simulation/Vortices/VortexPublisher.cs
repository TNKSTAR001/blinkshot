using System;

namespace PrairieStatic.Sim
{
    /// <summary>Turns working state into the frame that queries read, and a frame into the VortexState that the rest of the game sees.</summary>
    internal static class VortexPublisher
    {
        public static void Fill(VortexBody b, float[] f)
        {
            f[VortexFrame.Vmax] = PeakOf(b); f[VortexFrame.SurfaceVmax] = b.SurfaceSpeed; f[VortexFrame.Decay] = b.Decay; f[VortexFrame.Outer] = b.Outer; f[VortexFrame.Inflow] = b.Inflow; f[VortexFrame.Updraft] = b.Updraft; f[VortexFrame.CoreDown] = b.CoreDown; f[VortexFrame.Swirl] = b.Swirl;
            f[VortexFrame.MoveX] = b.VX[0]; f[VortexFrame.MoveZ] = b.VZ[0]; f[VortexFrame.Contact] = b.Contact; f[VortexFrame.Load] = b.Load; f[VortexFrame.CloudRadius] = b.CloudRadius; f[VortexFrame.CloudHeight] = b.CloudHeight; f[VortexFrame.Rubble] = b.Rubble; f[VortexFrame.Redness] = b.Redness;
            f[VortexFrame.RainWrap] = b.RainWrap; f[VortexFrame.DamageRadius] = b.DamageRadius; f[VortexFrame.Path] = b.Path; f[VortexFrame.Stage] = (float)b.Stage; f[VortexFrame.Ground] = b.Ground; f[VortexFrame.Top] = b.TopHeight;
            f[VortexFrame.InflowDepth] = MathF.Max(1f, b.InflowDepth); f[VortexFrame.Hollow] = b.Hollow; f[VortexFrame.RoughInverse] = b.RoughInverse; f[VortexFrame.FrictionNorm] = b.FrictionNorm; f[VortexFrame.UpdraftScale] = b.UpdraftScale;

            bool tube = b.Kind == VortexKind.HorizontalTube; int n = b.Nodes; float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue, minH = float.MaxValue, maxH = float.MinValue;
            for (int i = 0, o = VortexFrame.Header; i < n; i++, o += VortexFrame.Stride)
            {
                float x = (float)b.X[i], z = (float)b.Z[i], h = tube ? b.Aux[i] : VortexFrame.HeightFraction(i, n) * b.TopHeight;
                f[o + VortexFrame.X] = x; f[o + VortexFrame.Y] = b.Y[i]; f[o + VortexFrame.Z] = z; f[o + VortexFrame.VX] = b.VX[i]; f[o + VortexFrame.VY] = b.VY[i]; f[o + VortexFrame.VZ] = b.VZ[i]; f[o + VortexFrame.Core] = b.NodeCore[i]; f[o + VortexFrame.Tan] = b.NodeSpeed[i];
                f[o + VortexFrame.CondRadius] = b.CondRadius[i]; f[o + VortexFrame.CondOpacity] = b.CondOpacity[i]; f[o + VortexFrame.Twist] = (float)b.Twist[i]; f[o + VortexFrame.Water] = b.Water[i]; f[o + VortexFrame.Height] = h;
                if (x < minX) minX = x; if (x > maxX) maxX = x; if (z < minZ) minZ = z; if (z > maxZ) maxZ = z; if (h < minH) minH = h; if (h > maxH) maxH = h;
            }
            VortexFrame.Slopes(f, n, tube); float reach = MathF.Max(b.Outer, b.Load > 0f ? 1.27f * b.CloudRadius + 1f : 0f);
            f[VortexFrame.MinX] = minX - reach; f[VortexFrame.MaxX] = maxX + reach; f[VortexFrame.MinZ] = minZ - reach; f[VortexFrame.MaxZ] = maxZ + reach;
            f[VortexFrame.MinH] = tube ? minH - b.Outer : 0f; f[VortexFrame.MaxH] = tube ? maxH + b.Outer : b.TopHeight + (b.Kind == VortexKind.Subvortex || b.Kind == VortexKind.Gustnado ? 0.25f * b.TopHeight : VortexField.CloudFade);
        }
        static float PeakOf(VortexBody b) { float v = 0f; for (int i = 0; i < b.Nodes; i++) if (b.NodeSpeed[i] > v) v = b.NodeSpeed[i]; return v; }

        /// <summary>Fills a state from a frame. The caller supplies the node array.</summary>
        public static void Describe(VortexHistory r, ReadOnlySpan<float> f, double time, ref VortexState s)
        {
            s.Id = r.Id; s.ParentId = r.ParentId; s.CellId = r.CellId; s.Seed = r.Seed; s.Kind = r.Kind; s.Stage = (VortexStage)(int)f[VortexFrame.Stage]; s.BornAt = r.BornAt; s.Age = (float)(time - r.BornAt); s.NodeCount = r.Nodes; s.Spin = r.Spin;
            s.Vmax = f[VortexFrame.Vmax]; s.SurfaceVmax = f[VortexFrame.SurfaceVmax]; s.DecayExponent = f[VortexFrame.Decay]; s.OuterRadius = f[VortexFrame.Outer]; s.InflowRatio = f[VortexFrame.Inflow]; s.UpdraftRatio = f[VortexFrame.Updraft]; s.CoreDowndraft = f[VortexFrame.CoreDown]; s.Swirl = f[VortexFrame.Swirl];
            s.Translation = new Vec2(f[VortexFrame.MoveX], f[VortexFrame.MoveZ]); s.SurfaceContact = f[VortexFrame.Contact]; s.DebrisLoad = f[VortexFrame.Load]; s.DebrisRadius = f[VortexFrame.CloudRadius]; s.DebrisHeight = f[VortexFrame.CloudHeight]; s.DebrisRubble = f[VortexFrame.Rubble]; s.SoilRedness = f[VortexFrame.Redness];
            s.RainWrap = f[VortexFrame.RainWrap]; s.DamageRadius = f[VortexFrame.DamageRadius]; s.PathLength = f[VortexFrame.Path];
            VortexNode[] nodes = s.Nodes;
            for (int i = 0, o = VortexFrame.Header; i < r.Nodes; i++, o += VortexFrame.Stride)
            {
                ref VortexNode n = ref nodes[i]; n.Position = new Vec3(f[o + VortexFrame.X], f[o + VortexFrame.Y], f[o + VortexFrame.Z]); n.Velocity = new Vec3(f[o + VortexFrame.VX], f[o + VortexFrame.VY], f[o + VortexFrame.VZ]);
                n.CoreRadius = f[o + VortexFrame.Core]; n.Vtan = f[o + VortexFrame.Tan]; n.CondensationRadius = f[o + VortexFrame.CondRadius]; n.CondensationOpacity = f[o + VortexFrame.CondOpacity]; n.TwistPhase = f[o + VortexFrame.Twist];
            }
        }
    }
}
