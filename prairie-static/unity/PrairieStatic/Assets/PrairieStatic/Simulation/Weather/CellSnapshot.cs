using System;

namespace PrairieStatic.Sim
{
    /// <summary>One active downburst as the flow field sees it: ground position, radius of its strongest ring of wind and that wind's speed.</summary>
    [Serializable]
    internal struct DownburstState { public float X, Z, Radius, Speed; }

    /// <summary>
    /// A storm cell at one instant: the public state plus the few extra numbers the flow field needs. This is what is archived, so past
    /// wind can be rebuilt from exactly the storm the player saw.
    /// </summary>
    [Serializable]
    internal struct CellSnapshot
    {
        public const int MaxBursts = 3;
        public StormCellState S;
        /// <summary>0..1+ how far rear-flank air has wrapped around the low-level centre (1 = cut off from the inflow).</summary>
        public float Wrap;
        /// <summary>Compass bearing from the low-level centre toward the open inflow notch.</summary>
        public float NotchBearing;
        /// <summary>Pressure fall at the surface under the mesocyclone, Pa.</summary>
        public float MesoLow;
        public DownburstState B0, B1, B2;

        /// <summary>
        /// State between two snapshots of the same cell, dt seconds apart. Position follows the stored motion (cubic), bearings turn the short way and everything
        /// else is linear: fields change over many seconds and snapshots are at most half a second apart.
        /// </summary>
        public static void Lerp(in CellSnapshot a, in CellSnapshot b, float t, float dt, out CellSnapshot r)
        {
            r = t < 0.5f ? a : b; if (t <= 0f || t >= 1f) return;
            float t2 = t * t, t3 = t2 * t, h0 = 2 * t3 - 3 * t2 + 1, h1 = (t3 - 2 * t2 + t) * dt, h2 = 3 * t2 - 2 * t3, h3 = (t3 - t2) * dt; ref StormCellState s = ref r.S;
            s.Position = new Vec2(a.S.Position.X * h0 + a.S.Motion.X * h1 + b.S.Position.X * h2 + b.S.Motion.X * h3, a.S.Position.Y * h0 + a.S.Motion.Y * h1 + b.S.Position.Y * h2 + b.S.Motion.Y * h3);
            s.Motion = Vec2.Lerp(a.S.Motion, b.S.Motion, t); s.Age = L(a.S.Age, b.S.Age, t); s.Intensity = L(a.S.Intensity, b.S.Intensity, t);
            s.BaseHeight = L(a.S.BaseHeight, b.S.BaseHeight, t); s.TopHeight = L(a.S.TopHeight, b.S.TopHeight, t); s.Overshoot = L(a.S.Overshoot, b.S.Overshoot, t);
            s.UpdraftRadius = L(a.S.UpdraftRadius, b.S.UpdraftRadius, t); s.UpdraftSpeed = L(a.S.UpdraftSpeed, b.S.UpdraftSpeed, t); s.Tilt = Vec2.Lerp(a.S.Tilt, b.S.Tilt, t);
            s.AnvilOffset = Vec2.Lerp(a.S.AnvilOffset, b.S.AnvilOffset, t); s.AnvilRadius = L(a.S.AnvilRadius, b.S.AnvilRadius, t); s.AnvilDepth = L(a.S.AnvilDepth, b.S.AnvilDepth, t);
            s.MesoOffset = Vec2.Lerp(a.S.MesoOffset, b.S.MesoOffset, t); s.MesoRadius = L(a.S.MesoRadius, b.S.MesoRadius, t); s.MesoVmax = L(a.S.MesoVmax, b.S.MesoVmax, t);
            s.MesoPhase = MathX.Lerp(a.S.MesoPhase, b.S.MesoPhase, t); s.LowLevelVorticity = L(a.S.LowLevelVorticity, b.S.LowLevelVorticity, t);
            s.WallCloudOffset = Vec2.Lerp(a.S.WallCloudOffset, b.S.WallCloudOffset, t); s.WallCloudRadius = L(a.S.WallCloudRadius, b.S.WallCloudRadius, t); s.WallCloudDepth = L(a.S.WallCloudDepth, b.S.WallCloudDepth, t); s.WallCloudOpacity = L(a.S.WallCloudOpacity, b.S.WallCloudOpacity, t);
            s.TailCloudBearing = A(a.S.TailCloudBearing, b.S.TailCloudBearing, t); s.TailCloudLength = L(a.S.TailCloudLength, b.S.TailCloudLength, t); s.TailCloudOpacity = L(a.S.TailCloudOpacity, b.S.TailCloudOpacity, t);
            s.InflowBandStrength = L(a.S.InflowBandStrength, b.S.InflowBandStrength, t); s.InflowBearing = A(a.S.InflowBearing, b.S.InflowBearing, t);
            s.ClearSlotStrength = L(a.S.ClearSlotStrength, b.S.ClearSlotStrength, t); s.ClearSlotBearing = A(a.S.ClearSlotBearing, b.S.ClearSlotBearing, t); s.ClearSlotHalfWidth = L(a.S.ClearSlotHalfWidth, b.S.ClearSlotHalfWidth, t);
            s.FlankBearing = A(a.S.FlankBearing, b.S.FlankBearing, t); s.FlankLength = L(a.S.FlankLength, b.S.FlankLength, t); s.InflowSpeed = L(a.S.InflowSpeed, b.S.InflowSpeed, t);
            s.RfdStrength = L(a.S.RfdStrength, b.S.RfdStrength, t); s.RfdSpeed = L(a.S.RfdSpeed, b.S.RfdSpeed, t); s.RfdBearing = A(a.S.RfdBearing, b.S.RfdBearing, t); s.RfdRadius = L(a.S.RfdRadius, b.S.RfdRadius, t); s.RfdCooling = L(a.S.RfdCooling, b.S.RfdCooling, t);
            s.CoreOffset = Vec2.Lerp(a.S.CoreOffset, b.S.CoreOffset, t); s.CoreBearing = A(a.S.CoreBearing, b.S.CoreBearing, t); s.CoreHalfLength = L(a.S.CoreHalfLength, b.S.CoreHalfLength, t); s.CoreHalfWidth = L(a.S.CoreHalfWidth, b.S.CoreHalfWidth, t);
            s.PeakRain = L(a.S.PeakRain, b.S.PeakRain, t); s.PeakHail = L(a.S.PeakHail, b.S.PeakHail, t); s.MaxHailSize = L(a.S.MaxHailSize, b.S.MaxHailSize, t); s.CoreCooling = L(a.S.CoreCooling, b.S.CoreCooling, t);
            s.HookStrength = L(a.S.HookStrength, b.S.HookStrength, t); s.HookWrap = L(a.S.HookWrap, b.S.HookWrap, t); s.GustFrontRadius = L(a.S.GustFrontRadius, b.S.GustFrontRadius, t); s.GustFrontSpeed = L(a.S.GustFrontSpeed, b.S.GustFrontSpeed, t);
            s.FlashRate = L(a.S.FlashRate, b.S.FlashRate, t); s.GroundFlashRate = L(a.S.GroundFlashRate, b.S.GroundFlashRate, t);
            r.Wrap = L(a.Wrap, b.Wrap, t); r.NotchBearing = A(a.NotchBearing, b.NotchBearing, t); r.MesoLow = L(a.MesoLow, b.MesoLow, t);
            B(a.B0, b.B0, t, ref r.B0); B(a.B1, b.B1, t, ref r.B1); B(a.B2, b.B2, t, ref r.B2);
        }
        static float L(float a, float b, float t) => a + (b - a) * t;
        static float A(float a, float b, float t) => MathX.WrapTwoPi(a + MathX.DeltaAngle(a, b) * t);
        /// <summary>A slot is reused for a new burst only after the old one has died out, so a jump in position happens at zero speed.</summary>
        static void B(in DownburstState a, in DownburstState b, float t, ref DownburstState r)
        {
            bool sameBurst = b.Radius >= a.Radius; r = sameBurst ? new DownburstState { X = L(a.X, b.X, t), Z = L(a.Z, b.Z, t), Radius = L(a.Radius, b.Radius, t) } : b.Speed > 0f ? b : a; r.Speed = L(a.Speed, b.Speed, t);
        }
    }
}
