using System;

namespace PrairieStatic.Sim.VehicleDynamics
{
    /// <summary>
    /// Shear force of one contact patch. The state is the force per newton of load that the bent carcass currently holds, so one model covers rolling
    /// slip, sliding and standing still: while rolling it relaxes toward the slip curve over the relaxation length, and with the wheel locked at rest it
    /// is a plain spring that keeps a parked truck where it is. Steady state follows a combined-slip curve with its peak at the slip the surface asks for.
    /// </summary>
    internal struct Tyre
    {
        /// <summary>Held force per load, along and across the wheel.</summary>
        public float Qx, Qy;

        public struct Patch
        {
            /// <summary>Velocity of the patch over the ground along and across the wheel, and tread speed (spin times rolling radius), m/s.</summary>
            public float Vx, Vy, Tread;
            public float Load, Peak, Slide, SlipPeak, AnglePeak;
            /// <summary>Slip stiffness per load along (per unit slip) and across (per rad), and relaxation lengths, m.</summary>
            public float Cx, Cy, SigmaX, SigmaY;
        }
        public struct Result
        {
            /// <summary>Force on the vehicle, N, and how fast Fx answers tread speed within one step, N s/m (for an implicit spin update).</summary>
            public float Fx, Fy, SpinGain;
            /// <summary>Slip ratio, slip angle and combined slip relative to the peak (1 = peak, above = sliding).</summary>
            public float Kappa, Alpha, Rho;
        }

        /// <summary>0 at no slip, 1 with zero slope at rho = 1, falling (or on loose stone rising) to the sliding value. s0 is the initial slope.</summary>
        public static float Curve(float rho, float s0, float slide)
        {
            if (rho < 1f) return rho * s0 / (1f + (s0 - 2f) * rho + rho * rho);
            float u = (rho - 1f) / 2.2f; return slide + (1f - slide) / (1f + u * u);
        }

        public Result Step(in Patch p, float h)
        {
            var o = new Result(); if (p.Load <= 1f || p.Peak <= 1e-3f) { Qx = Qy = 0f; return o; }
            float sx = p.Vx - p.Tread, sy = p.Vy, slide = MathF.Sqrt(sx * sx + sy * sy), roll = MathF.Max(MathF.Abs(p.Vx), MathF.Abs(p.Tread)), over = MathF.Max(roll, 1e-3f);
            float kappa = -sx / over, tan = -sy / over, nx = kappa / p.SlipPeak, ny = tan / p.AnglePeak, rho = MathF.Sqrt(nx * nx + ny * ny);
            o.Kappa = -sx / MathF.Max(roll, 1f); o.Alpha = MathF.Atan(-sy / MathF.Max(roll, 1f)); o.Rho = rho;

            // Direction: below the peak along normalised slip, past it straight against the sliding velocity.
            float dx, dy; if (rho > 1e-6f) { dx = nx / rho; dy = ny / rho; } else { dx = 0f; dy = 0f; }
            if (rho > 1f && slide > 1e-6f) { float w = MathX.SmoothStep(1f, 3f, rho); dx += (-sx / slide - dx) * w; dy += (-sy / slide - dy) * w; float l = MathF.Sqrt(dx * dx + dy * dy); if (l > 1e-6f) { dx /= l; dy /= l; } }
            float slope = MathF.Max(1.05f, (p.Cx * p.SlipPeak * dx * dx + p.Cy * p.AnglePeak * dy * dy) / p.Peak);
            float force = p.Peak * Curve(rho, slope, p.Slide);

            // Carcass stiffness per load, 1/m, and the rate at which fresh tread takes over.
            float kx = p.Cx / p.SigmaX, ky = p.Cy / p.SigmaY, k = kx * dx * dx + ky * dy * dy, rate = force > 1e-5f ? k * slide / force : roll / p.SigmaX;
            // Near standstill the rubber sticks: below most of its limit it only winds up and does not renew itself, so nothing creeps.
            float held = MathF.Sqrt(Qx * Qx + Qy * Qy) / p.Peak, stuck = 1f - MathX.SmoothStep(0.15f, 0.6f, roll), renew = rate * MathX.Lerp(1f, MathX.SmoothStep(0.55f, 0.95f, held), stuck);
            float x = renew * h, keep = MathF.Exp(-x), gain = x > 1e-4f ? (1f - keep) / x : 1f;
            Qx = Qx * keep + force * dx * rate * h * gain; Qy = Qy * keep + force * dy * rate * h * gain;
            float limit = p.Peak * MathF.Max(1f, p.Slide), q = MathF.Sqrt(Qx * Qx + Qy * Qy); if (q > limit) { Qx *= limit / q; Qy *= limit / q; }

            // Rubber damping matters only while the patch sticks; it settles the rocking after a stop.
            float damp = 0.10f * stuck, fx = Qx - damp * kx * 0.12f * sx, fy = Qy - damp * ky * 0.12f * sy; q = MathF.Sqrt(fx * fx + fy * fy); if (q > limit) { fx *= limit / q; fy *= limit / q; }
            o.Fx = fx * p.Load; o.Fy = fy * p.Load; o.SpinGain = p.Load * kx * h * gain; return o;
        }
    }
}
