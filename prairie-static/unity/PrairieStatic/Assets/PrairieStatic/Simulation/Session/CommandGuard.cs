using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Brings a command into the range every system may rely on. Commands come from thumbs, pads, a scripted driver, a replay file or one day another machine; a single NaN would
    /// otherwise spread through the vehicle into the save. Runs before the tick, so the recorded command is the one that was used.
    /// </summary>
    public static class CommandGuard
    {
        public static PlayerCommand Clean(in PlayerCommand command)
        {
            PlayerCommand c = command; c.Move.X = Signed(c.Move.X); c.Move.Y = Signed(c.Move.Y); float m = c.Move.Length; if (m > 1f) c.Move = c.Move / m;
            c.ViewYaw = Finite(c.ViewYaw, 0f); if (MathF.Abs(c.ViewYaw) > 1000f) c.ViewYaw = MathX.WrapPi(c.ViewYaw); c.ViewPitch = MathX.Clamp(Finite(c.ViewPitch, 0f), -MathX.HalfPi, MathX.HalfPi);
            c.Drive.Steer = Signed(c.Drive.Steer); c.Drive.Throttle = MathX.Saturate(Finite(c.Drive.Throttle, 0f)); c.Drive.Brake = MathX.Saturate(Finite(c.Drive.Brake, 0f)); c.Drive.Handbrake = MathX.Saturate(Finite(c.Drive.Handbrake, 0f));
            if (c.Drive.Gear < GearRequest.Park || c.Drive.Gear > GearRequest.Drive) c.Drive.Gear = GearRequest.Automatic; if (c.Drive.Drive > DriveMode.FourLow) c.Drive.Drive = DriveMode.TwoWheel; if (c.Drive.Wipers > WiperMode.High) c.Drive.Wipers = WiperMode.Off; if (c.Drive.Signal > TurnSignal.Hazard) c.Drive.Signal = TurnSignal.Off;
            if (c.Action > PlayerAction.SelectDecision) c.Action = PlayerAction.None;
            c.Photo.FocalLength = Range(c.Photo.FocalLength, 0f, 2000f); c.Photo.Aperture = Range(c.Photo.Aperture, 0f, 64f); c.Photo.Shutter = Range(c.Photo.Shutter, 0f, 60f); c.Photo.Iso = Range(c.Photo.Iso, 0f, 409600f); c.Photo.FocusDistance = Range(c.Photo.FocusDistance, 0f, 1e6f); c.Photo.ExposureBias = Range(c.Photo.ExposureBias, -10f, 10f);
            c.PhotoAspect = Range(c.PhotoAspect, 0f, 8f);
            c.Report.Time = double.IsNaN(c.Report.Time) || double.IsInfinity(c.Report.Time) ? 0 : c.Report.Time; if (!c.Report.From.IsFinite) c.Report.From = Vec3.Zero; c.Report.BearingDeg = Finite(c.Report.BearingDeg, 0f); c.Report.Distance = Range(c.Report.Distance, 0f, 1e5f);
            c.Report.HailSize = Range(c.Report.HailSize, 0f, 300f); c.Report.WindSpeed = Range(c.Report.WindSpeed, 0f, 200f); c.Report.Confidence = MathX.Saturate(Finite(c.Report.Confidence, 0f)); c.Report.Credit = 0f; c.Report.Verified = false; if (c.Report.Kind > ReportKind.BridgeStatus) c.Report.Kind = ReportKind.None; if (c.Report.Shape > FunnelShape.DustOnly) c.Report.Shape = FunnelShape.Unknown;
            if (c.Report.Kind == ReportKind.None) c.Report = default; // a report of nothing is not a report; dropping it keeps the tape short
            return c;
        }
        internal static bool IsFinite(Vec2 v) => Vec3.FromXZ(v, 0f).IsFinite;
        static float Finite(float v, float otherwise) => float.IsNaN(v) || float.IsInfinity(v) ? otherwise : v;
        static float Signed(float v) => MathX.Clamp(Finite(v, 0f), -1f, 1f);
        static float Range(float v, float lo, float hi) => MathX.Clamp(Finite(v, lo > 0f ? lo : 0f), lo, hi);
    }
}
