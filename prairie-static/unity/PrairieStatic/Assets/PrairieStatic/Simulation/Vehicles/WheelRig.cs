using System;
using PrairieStatic.Sim.VehicleDynamics;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One corner: spring, damper, stops and anti-roll bar between body and hub, a hub with its own mass on the carcass spring (that is what makes a wheel
    /// patter on washboard and leap off a kerb), the contact patch, and soft ground. Wheel spin itself is solved for all wheels together by the driveline.
    /// </summary>
    internal sealed class WheelRig
    {
        // From driveline and brakes, N m. BrakeTorque is what the pads can hold, not a signed torque.
        public float DriveTorque, BrakeTorque;
        // To the spin solver and the steering.
        /// <summary>Rolling radius, m; tyre torque on the wheel, N m; how much the tyre stiffens the spin, N m s/rad; torque of rolling resistance, N m.</summary>
        public float Radius, TyreTorque, SpinGain, RollTorque;
        /// <summary>Moment about the steering axis from tyre forces, N m, positive to the right.</summary>
        public float AlignMoment;
        /// <summary>Combined slip relative to the peak, slip needed for the peak, friction as fitted and water already swept aside for this wheel.</summary>
        public float Rho, SlipPeak, Mu, Cleared;
        /// <summary>Load, compression and carcass squash when parked, hub mass, and the load the tyre is rated at. Fixed by the definition.</summary>
        public float RestLoad, RestCompression, RestSquash, HubMass, RatedLoad;
        float _rate, _rim; Tyre _tyre; SoilBed _soil;
        /// <summary>Spring force left at full droop: soft springs are fitted compressed, so they reach their load with less travel.</summary>
        float _preload;

        /// <summary>Bump stop length, m, its linear and progressive rates, and the rebound stop; stiffness of a rim on the road, N/m.</summary>
        const float StopLength = 0.055f, StopLinear = 120000f, StopSquare = 9e6f, ReboundStop = 220000f, RimRate = 1.4e6f;
        /// <summary>Damper velocity past which the valves blow off, m/s, and the share of the slope left above it.</summary>
        const float Knee = 0.28f, AfterKnee = 0.34f, AfterKneeRebound = 0.62f;

        public void Init(Rig r, int i)
        {
            VehicleDef d = r.Def; WheelDef w = d.Wheels[i]; float zf = d.Wheels[0].HubLocal.Z, zr = d.Wheels[d.Wheels.Length - 1].HubLocal.Z, share = MathX.Saturate((d.CenterOfMass.Z - zr) / (zf - zr));
            RestLoad = d.Mass * SimConstants.Gravity * 0.5f * (w.HubLocal.Z > d.CenterOfMass.Z ? share : 1f - share); RestCompression = MathF.Min(RestLoad / w.SpringRate, 0.55f * w.Travel); _preload = RestLoad - w.SpringRate * RestCompression; RestSquash = RestLoad / Carcass(d, w, 1f); HubMass = 0.024f * d.Mass; RatedLoad = d.Mass * SimConstants.Gravity * 0.25f; Radius = w.Radius;
        }
        /// <summary>Vertical rate of an inflated carcass, about 250 kN/m for a light-truck tyre. A flat one is a folded sidewall.</summary>
        static float Carcass(VehicleDef d, WheelDef w, float pressure01) => 3900f * d.Tire.PressureKpa * w.Width * (0.10f + 0.90f * pressure01);
        /// <summary>
        /// Cornering stiffness per newton relative to the rated load. Total stiffness follows sin(2 atan(Fz / 1.6 rated)) (Pacejka), so a heavily loaded
        /// tyre turns less for its load: the source of steady understeer, and of what an anti-roll bar does to balance.
        /// </summary>
        static float LoadShare(float x) => x < 0.05f ? 1.39f : 1.39f / (1f + MathX.Sq(x / 1.6f));
        public Vec3 HubLocal(WheelDef w, float compression) => new Vec3(w.HubLocal.X, w.HubLocal.Y - RestSquash + compression - RestCompression, w.HubLocal.Z);

        static bool Probe(SimContext ctx, in Vec3 from, float rise, float drop, out GroundHit g)
        {
            if (ctx.Collision != null) return ctx.Collision.ProbeGround(from, rise, drop, out g); g = default; if (ctx.Terrain == null) return false;
            g.Height = ctx.Terrain.Height(from.X, from.Z); if (g.Height > from.Y + rise || g.Height < from.Y - drop) return false; g.Normal = ctx.Terrain.Normal(from.X, from.Z); g.Surface = ctx.Terrain.Surface(from.X, from.Z); g.Owner = new EntityRef(EntityKind.World, 0);
            if (ctx.Ground != null) { g.Wetness = ctx.Ground.Wetness(from.X, from.Z); g.WaterDepth = ctx.Ground.WaterDepth(from.X, from.Z); g.SoilMoisture = ctx.Ground.SoilMoisture(from.X, from.Z); }
            return true;
        }

        /// <summary>
        /// Deepest place where the ground reaches into the tyre. Straight below, the local slope counts; ahead of the axle two more feelers let the round
        /// of the tyre meet a kerb or a corrugation before the axle is over it, pushing back and up as a real tyre does.
        /// </summary>
        static bool Touch(SimContext ctx, in Vec3 hub, in Vec3 vel, in Vec3 axle, float radius, float sink, out GroundHit g, out Vec3 normal, out Vec3 at, out float squash)
        {
            normal = Vec3.Up; at = hub; squash = 0f; if (!Probe(ctx, hub, radius * 0.8f, radius * 1.6f, out g)) return false; Vec3 n = g.Normal.SqrLength > 0.5f ? g.Normal : Vec3.Up;
            Vec3 down = axle * Vec3.Dot(n, axle) - n; float tilt = down.Length; if (tilt < 0.35f) return false; down *= 1f / tilt; // lying on its side: the hull takes over
            float reach = (hub.Y - (g.Height - sink)) * n.Y / tilt; squash = radius - reach; normal = n; at = hub + down * MathF.Min(reach, radius); Vec3 f = Vec3.Cross(axle, n); float along = Vec3.Dot(vel, f);
            if (MathF.Abs(along) > 0.3f)
            {
                f = f.Normalized * MathF.Sign(along);
                for (int k = 1; k <= 2; k++)
                {
                    Vec3 p = hub + f * (radius * 0.36f * k); if (!Probe(ctx, p, radius * 0.8f, radius * 1.2f, out GroundHit q)) continue; p.Y = q.Height - sink; Vec3 back = hub - p; float d = back.Length;
                    if (radius - d > squash && radius - d > 0f && d > 0.3f * radius) { squash = radius - d; normal = back / d; normal = (normal - axle * Vec3.Dot(normal, axle)).Normalized; at = p; g = q; }
                }
            }
            return squash > 0f;
        }

        /// <summary>Force between hub and body along the strut, N, with its slopes.</summary>
        float Strut(Rig r, WheelDef w, float antiRoll, float other, float c, float v, out float stiff, out float damp)
        {
            float force = _preload + w.SpringRate * (c - r.RideOffset) + antiRoll * (c - other); stiff = w.SpringRate + antiRoll; float over = c - (w.Travel - StopLength);
            if (over > 0f)
            {   // Rubber, bushings and frame together give back about a fifth of what they take, so a hard landing thumps instead of bouncing.
                float give = 0.58f + 0.42f * MathX.Clamp(v / 0.2f, -1f, 1f), stop = over * (StopLinear + StopSquare * over); force += stop * give; stiff += (StopLinear + 2f * StopSquare * over) * give;
            }
            else if (c < 0f) { force += ReboundStop * c; stiff += ReboundStop; }
            damp = v > 0f ? w.DampCompression : w.DampRebound; float a = MathF.Abs(v), after = v > 0f ? AfterKnee : AfterKneeRebound; if (a > Knee) { force += MathF.Sign(v) * damp * (Knee + (a - Knee) * after); damp *= after; } else force += damp * v;
            if (over > 0f) damp += 1.6f * over * (StopLinear + StopSquare * over) * (MathF.Abs(v) < 0.2f ? 1f : 0f); if (over > 0f || c < 0f) { force += 1500f * v; damp += 1500f; } return force;
        }

        public void Step(Rig r, SimContext ctx, int i, float h)
        {
            VehicleDef d = r.Def; WheelDef w = d.Wheels[i]; ref WheelState s = ref r.S.Wheels[i]; ref readonly WheelState mate = ref r.S.Wheels[i ^ 1]; Vec3 up = r.Rot.Up; float p01 = s.Detached ? 1f : s.Pressure01;
            float radius = s.Detached ? w.Radius * 0.42f : w.Radius + r.WheelBend[i] * MathF.Sin((float)(s.SpinAngle % (2.0 * Math.PI))), cs = MathF.Cos(s.SteerAngle), sn = MathF.Sin(s.SteerAngle); Vec3 hub = r.ToWorld(HubLocal(w, s.Compression)), axle = r.Rot.Rotate(new Vec3(cs, 0f, -sn)), vel = r.PointVelocity(hub) + up * _rate;
            bool touch = Touch(ctx, hub, vel, axle, radius, _soil.Depth, out GroundHit g, out Vec3 n, out Vec3 at, out float squash); Vec3 push = Vec3.Zero; float upLoad = 0f, kt = 0f, ct = 0f; s.Contact = touch; TyreTorque = SpinGain = RollTorque = AlignMoment = Rho = 0f; Radius = radius;
            if (touch)
            {
                // Carcass spring. A deep squash is mostly lost in folded sidewalls and a flexing frame; past that the rim itself is on the road.
                kt = s.Detached ? 9e5f : Carcass(d, w, p01); ct = 260f; float rim = radius * (s.Detached ? 1f : 0.25f), fold = MathX.SmoothStep(0.45f, 1f, squash / rim), load = kt * squash * (1f - 0.32f * fold * (1f + MathX.Clamp(Vec3.Dot(vel, n) / 0.3f, -1f, 1f))); if (squash > rim) { load += RimRate * (squash - rim) * (0.55f - 0.45f * MathX.Clamp(Vec3.Dot(vel, n) / 0.3f, -1f, 1f)); kt += RimRate; ct = 2500f; _rim = MathF.Max(_rim, squash - rim); } else if (_rim > 0f) Struck(r, ctx, at, n); load = MathX.Clamp(load - ct * Vec3.Dot(vel, n), 0f, 30f * RestLoad);
                Radius = radius - squash * 0.33f; Vec3 f = Vec3.Cross(axle, n).Normalized, side = Vec3.Cross(n, f), vc = r.PointVelocity(at) + up * _rate; float vx = Vec3.Dot(vc, f), vy = Vec3.Dot(vc, side), tread = s.SpinRate * Radius, speed = MathF.Sqrt(vx * vx + vy * vy);
                SurfaceGrip grip = SurfaceTable.Evaluate(g, d.Tire, speed, d.Tire.PressureKpa * MathF.Max(0.1f, p01), Cleared * (1f - MathX.SmoothStep(0.03f, 0.10f, g.WaterDepth)));
                Mu = grip.Peak * MathX.Clamp(1f - d.Tire.LoadSensitivity * (load / RatedLoad - 1f), 0.65f, 1.1f) * MathX.Lerp(0.74f, 1f, p01); float stiffness = grip.Stiffness * MathX.Lerp(0.35f, 1f, p01); if (s.Detached) { Mu = grip.Scrape; stiffness = 1f; } SlipPeak = grip.SlipPeak;
                var patch = new Tyre.Patch { Vx = vx, Vy = vy, Tread = tread, Load = load, Peak = Mu, Slide = grip.Slide, SlipPeak = grip.SlipPeak, AnglePeak = grip.AnglePeak, Cx = d.Tire.LongStiffness * stiffness, Cy = d.Tire.CorneringStiffness * stiffness * LoadShare(load / RatedLoad), SigmaX = 0.62f * w.Radius, SigmaY = 1.2f * w.Radius };
                Tyre.Result t = _tyre.Step(patch, h); float slide = MathF.Sqrt((vx - tread) * (vx - tread) + vy * vy), soil = _soil.Step(grip, hub, f, load, vx, MathF.Abs(vx - tread), w.Radius, h, out float ditch);
                float water = grip.WaterDrag * w.Width * vx * MathF.Abs(vx) * MathF.Min(1f, load / RestLoad);
                push = n * load + f * (t.Fx + soil - water) + side * (t.Fy + ditch); upLoad = Vec3.Dot(push, up); r.AddStepForce(at, push - up * upLoad); kt *= MathX.Sq(Vec3.Dot(n, up));
                TyreTorque = -t.Fx * Radius; SpinGain = t.SpinGain * Radius * Radius; RollTorque = (grip.Rolling + 0.10f * (1f - p01) * (1f - p01)) * load * Radius; Rho = t.Rho;
                // The patch pulls from behind the steering axis: caster plus a pneumatic trail that vanishes as the patch slides.
                AlignMoment = -t.Fy * (0.022f + 0.11f * w.Radius * MathF.Max(0f, 1f - t.Rho * 0.8f)) - t.Fx * 0.035f * MathF.Sign(w.HubLocal.X);
                float moving = MathX.SmoothStep(0.05f, 0.5f, slide); s.Load = load; s.LongForce = t.Fx; s.LatForce = t.Fy; s.SlipRatio = t.Kappa; s.SlipAngle = t.Alpha; s.SlipFraction = MathF.Min(1f, t.Rho) * moving; s.Friction = Mu; s.Hydroplane = grip.Hydroplane; s.WaterDepth = g.WaterDepth; s.SinkDepth = _soil.Depth; s.ContactPoint = at; s.ContactNormal = n; s.Surface = g.Surface;
            }
            else { _tyre = default; _soil.Hop(hub, vel.Flat.Length, w.Radius, h); s.Load = s.LongForce = s.LatForce = s.SlipRatio = s.SlipAngle = s.SlipFraction = s.Hydroplane = s.WaterDepth = 0f; s.SinkDepth = _soil.Depth; }

            // Hub between carcass and strut, one linearly implicit step, so stiff stops and a rigid rim stay calm at 240 Hz.
            float antiRoll = mate.Detached || s.Detached ? 0f : i < 2 ? d.AntiRollFront : d.AntiRollRear, c = s.Compression, fs = Strut(r, w, antiRoll, mate.Compression, c, _rate, out float ks, out float cd), m = HubMass / h;
            _rate = (m * _rate + upLoad - fs + (cd + ct) * _rate) / (m + (kt + ks) * h + cd + ct); c += _rate * h; float top = w.Travel + 0.05f; if (c > top) { c = top; _rate = MathF.Min(_rate, 0f); } s.Compression = c; r.AddStepForce(at, up * Strut(r, w, antiRoll, mate.Compression, c, _rate, out _, out _));
        }

        /// <summary>The rim has come off the road again after a kerb, a pothole or a landing: the damage model hears how hard it was.</summary>
        void Struck(Rig r, SimContext ctx, in Vec3 at, in Vec3 n)
        {
            float energy = 0.5f * RimRate * _rim * _rim; _rim = 0f; if (energy > 1100f) r.Damage.Hit(r, ctx, at, n * MathF.Sqrt(2f * energy * RatedLoad / SimConstants.Gravity), energy, 0f, new EntityRef(EntityKind.World, 0), CauseKind.Collision, r.CauseEvent);
        }

        public void Rest(ref WheelState s, float compression) { s.Compression = compression; s.SpinRate = 0f; _rate = _rim = 0f; _tyre = default; _soil.Clear(); }
        public void Save(SaveNode n) { n.Set("rate", _rate).Set("rim", _rim).Set("qx", _tyre.Qx).Set("qy", _tyre.Qy).Set("cleared", Cleared); _soil.Save(n); }
        public void Load(SaveNode n) { _rate = n.GetFloat("rate"); _rim = n.GetFloat("rim"); _tyre.Qx = n.GetFloat("qx"); _tyre.Qy = n.GetFloat("qy"); Cleared = n.GetFloat("cleared"); _soil.Load(n); }
    }
}
