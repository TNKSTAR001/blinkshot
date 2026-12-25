using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One upright vortex: tornado, satellite, elevated funnel or gustnado. They differ only in what feeds them, how high they
    /// reach and whether they touch the ground, never in code path.
    ///
    /// Intensity. Two quantities are driven by the parent's supply with separate time constants: the peak tangential speed, which
    /// grows by stretching, and the circulation, which has to be gathered from a wide area. The core radius is what those two
    /// imply (radius = circulation / speed), so tightening during rapid intensification and the shrinking rope at the end are
    /// consequences and not animation states.
    ///
    /// Motion. The centreline is a damped string hung between a low-level centre and the cloud base. Every node has mass; the
    /// string carries tension that rises with the strength of the vortex; the wind at each height pushes on it, the ground drags
    /// at its foot. Lean, lag, bends and the contortions of the rope stage come out of that balance.
    /// </summary>
    internal static class VortexColumn
    {
        /// <summary>Heights of the wander bands as fractions of the column, their amplitude (m) and correlation time (s).</summary>
        static readonly float[] BandHeight = { 0f, 0.10f, 0.30f, 0.62f, 1f }, BandAmplitude = { 21f, 24f, 31f, 36f, 24f }, BandTime = { 10f, 13f, 18f, 26f, 36f };
        /// <summary>Heights at which the background wind is sampled, as fractions of the column.</summary>
        static readonly float[] SteerHeight = { 0.035f, 0.25f, 0.6f, 1f };
        static readonly float[] SlowTime = { 52f, 38f, 60f, 17f, 34f, 75f, 65f, 24f };
        /// <summary>Largest acceleration the outside world may ask of a node, m/s2. Real tornadoes change speed by about 10 m/s in 5 to 10 s at most.</summary>
        const float PushLimit = 2.4f;
        /// <summary>Ceiling for the sum including tension, m/s2. Without it a bend that runs down to the free end cracks like a whip.</summary>
        const float NodeLimit = 5f;
        /// <summary>
        /// Light removed per metre by each g/m3 of condensed water. Air drawn into a funnel is lifted in seconds, which wakes up nearly
        /// every nucleus and leaves many drops of about 5 microns; ordinary cloud with 10 micron drops would be half this.
        /// </summary>
        public const float Extinction = 0.30f;
        /// <summary>Water condensed per metre of lift past saturation at about 20 C, g/m3 (2.2 g/m3 per kilometre).</summary>
        public const float WaterPerMetre = 0.0022f;
        /// <summary>Extra lift asked of the driest air a vortex with a patch trait of 1 can wrap in, m. 125 m for each degree of dew-point depression.</summary>
        const float DryLayer = 1100f;

        public static void Tick(VortexBody b, in VortexDrive d, VortexSurroundings world, double time, float dt, float[] pushX, float[] pushZ)
        {
            b.Age = (float)(time - b.BornAt);
            StepNoise(b, dt); StepIntensity(b, d, dt); StepReach(b, d, dt); StepAnchors(b, d, dt); StepSteering(b, world, time); StepNodes(b, dt, pushX, pushZ);
            StepGround(b, world, dt); StepProfile(b, time, dt); StepCondensation(b, d, time, dt); StepSurface(b); StepDust(b, dt);
        }

        // ---------------------------------------------------------------- birth

        /// <summary>Places a new column at rest relative to what holds it. Speeds start near zero, so nothing pops into view.</summary>
        public static void Begin(VortexBody b, in VortexDrive d, VortexSurroundings world, double time)
        {
            b.LowX = d.LowX; b.LowZ = d.LowZ; b.LowVX = d.LowVX; b.LowVZ = d.LowVZ; b.HighX = d.HighX; b.HighZ = d.HighZ; b.HighVX = d.HighVX; b.HighVZ = d.HighVZ;
            b.TopHeight = MathF.Max(40f, d.Top); b.Ground = world.Height(d.LowX, d.LowZ); b.Decay = b.DecayTrait; b.Flare = b.FlareTrait; b.PeakReached = b.Speed; b.MatureCore = b.Core;
            world.Surface(b.LowX, b.LowZ, b.Core, out float rough, out b.Erodibility, out b.LoftThreshold); SetRoughness(b, MathF.Exp(-rough)); b.Redness = world.SoilTint(b.LowX, b.LowZ);
            for (int i = 0; i < b.Nodes; i++)
            {
                float s = VortexFrame.HeightFraction(i, b.Nodes), share = Share(s, b.BendTrait); b.X[i] = b.LowX + (b.HighX - b.LowX) * share; b.Z[i] = b.LowZ + (b.HighZ - b.LowZ) * share;
                b.VX[i] = MathX.Lerp(b.LowVX, b.HighVX, share); b.VZ[i] = MathX.Lerp(b.LowVZ, b.HighVZ, share); b.Y[i] = b.Ground + s * b.TopHeight; b.NodeCore[i] = b.Core;
            }
        }

        // ---------------------------------------------------------------- slow variation

        static void StepNoise(VortexBody b, float dt)
        {
            for (int i = 0; i < VortexBody.SlowCount; i++) b.Slow[i].Step(dt, SlowTime[i], b.Rng);
            for (int i = 0; i < VortexBody.WanderBands; i++) { b.Wander[2 * i].Step(dt, BandTime[i], b.Rng); b.Wander[2 * i + 1].Step(dt, BandTime[i], b.Rng); }
        }

        // ---------------------------------------------------------------- circulation

        static void StepIntensity(VortexBody b, in VortexDrive d, float dt)
        {
            b.Coupling -= b.Coupling * d.Release * dt; b.CouplingHigh -= b.CouplingHigh * d.ReleaseHigh * dt;
            float feed = MathX.Clamp(d.Feed * b.Coupling * (1f + b.WaverDepth * b.Slow[VortexBody.Waver].Value), 0f, 1.25f); b.Feed += (feed - b.Feed) * MathX.Approach(dt, 5f);

            // Speed. Growth is stretching of what is already spinning, hence proportional to the speed itself and slow to start.
            float target = b.PeakSpeed * b.Feed * (1.5f - 0.5f * b.Feed), v = b.Speed, rate;
            if (v < target) rate = b.GrowRate * v * (1f - v / target);
            else
            {
                // Cut off from its supply a vortex keeps its speed for a surprisingly long time: the tube is still being drawn out, so
                // it narrows rather than slows. Only when it is a few metres across does turbulence eat it, and then within seconds.
                float thin = MathX.Sq(5f / MathF.Max(3.5f, b.Core)); rate = (target - v) / b.SpeedDecay * (1f + 20f * thin * thin * thin);
            }
            b.Speed = MathF.Max(0f, v + rate * dt); b.Trend += (rate - b.Trend) * MathX.Approach(dt, 4f); if (b.Speed > b.PeakReached) b.PeakReached = b.Speed;

            // Circulation is collected from kilometres of inflow, so it builds and drains over minutes.
            b.Circulation += (b.Feed - b.Circulation) * MathX.Approach(dt, b.Feed > b.Circulation ? 50f : b.CirculationDecay);

            float core = MathX.Clamp(b.PeakCore * b.Circulation * b.PeakSpeed / MathF.Max(b.Speed, 0.45f * b.PeakSpeed), 5f, 900f);
            b.Core *= MathF.Exp(MathF.Log(core / b.Core) * MathX.Approach(dt, 9f)); if (b.Speed > 0.8f * b.PeakReached && b.Loose < 0.2f) b.MatureCore += (b.Core - b.MatureCore) * MathX.Approach(dt, 20f);

            float loose = MathX.SmoothStep(0.25f, 0.85f, 1f - b.Coupling); loose = MathF.Max(loose, 0.3f * MathX.SmoothStep(24f, 8f, b.Core)); b.Loose += (loose - b.Loose) * MathX.Approach(dt, 11f);

            float swirl = Swirl(b.Core, b.Speed) * b.SwirlTrait * (1f + 0.13f * b.Slow[VortexBody.Breadth].Value); b.Swirl += (MathF.Max(0.05f, swirl) - b.Swirl) * MathX.Approach(dt, 14f);
            b.Decay = MathX.Clamp(b.DecayTrait + 0.04f * b.Slow[VortexBody.Breadth].Value, 0.6f, 0.98f);
            float flare = b.FlareTrait * (1f + 0.22f * b.Slow[VortexBody.Breadth].Value) * (1f - 0.65f * b.Loose); b.Flare += (MathF.Max(0.02f, flare) - b.Flare) * MathX.Approach(dt, 22f);

            // Structure of the corner flow follows the swirl ratio: below about 0.4 air converges to the axis and jets upward,
            // near 0.8 a downdraft works its way down the core, above about 1.2 it reaches the ground and the core is hollow.
            b.Hollow = 0.02f + 0.95f * MathX.SmoothStep(0.35f, 1.1f, b.Swirl); b.CoreDown = MathX.SmoothStep(0.75f, 1.35f, b.Swirl);
        }

        /// <summary>
        /// Swirl ratio to expect from size and strength: it is circulation over updraft, so it rises with the width of the core
        /// relative to the depth of the inflow and more slowly with speed.
        /// </summary>
        public static float Swirl(float core, float speed) => 0.2f + 1.55f * core / (core + 160f) * speed / (speed + 25f);

        static void StepReach(VortexBody b, in VortexDrive d, float dt)
        {
            // the cloud base above it rises and falls slowly as the storm moves
            float want = MathF.Max(40f, d.Top), rate = (want - b.TopHeight) * 0.12f; b.TopRate += (rate - b.TopRate) * MathX.Approach(dt, 2f); b.TopHeight = MathF.Max(40f, b.TopHeight + b.TopRate * dt);
            if (b.Reach < 1.45f * b.TopHeight) b.Reach += (7f + 0.28f * b.Speed) * dt;

            float bottom = 0f;
            if (b.FloorHeight > 0f)
            {
                // an elevated funnel hangs lower the harder it spins, never past its floor
                float weak = 1f - MathX.Saturate(b.Speed / MathF.Max(1f, b.PeakSpeed)); bottom = MathF.Max(b.FloorHeight, b.FloorHeight * (1f + 0.18f * b.Slow[VortexBody.Hover].Value) + 0.3f * b.TopHeight * weak); bottom = MathF.Min(bottom, 0.92f * b.TopHeight);
            }
            else if (b.LiftsAtEnd && b.Coupling < 0.5f && b.Speed < 0.5f * b.PeakReached) bottom = 0.7f * b.TopHeight;
            const float pace = 0.075f; float a = pace * pace * (bottom - b.Bottom) - 2f * pace * b.BottomRate; b.BottomRate += a * dt; b.Bottom = MathF.Max(0f, b.Bottom + b.BottomRate * dt); if (b.Bottom <= 0f && b.BottomRate < 0f) b.BottomRate = 0f;
            if (b.FloorHeight > 0f && b.Bottom < b.FloorHeight) { b.Bottom = b.FloorHeight; b.BottomRate = MathF.Max(0f, b.BottomRate); }
            b.Contact = b.FloorHeight > 0f ? 0f : (1f - MathX.SmoothStep(0f, 80f, b.Bottom)) * MathX.SmoothStep(1.5f, 7f, b.Speed);
        }

        // ---------------------------------------------------------------- motion

        /// <summary>
        /// The two centres the column hangs between follow their parent like heavy objects on soft springs: a jump in the parent
        /// becomes a bounded acceleration, never a step. As the parent lets go each drifts on its own.
        /// </summary>
        static void StepAnchors(VortexBody b, in VortexDrive d, float dt)
        {
            Follow(ref b.LowX, ref b.LowVX, ref b.LowZ, ref b.LowVZ, d.LowX, d.LowZ, d.LowVX, d.LowVZ, d.FreeLowX, d.FreeLowZ, b.Coupling, 0.11f, dt);
            Follow(ref b.HighX, ref b.HighVX, ref b.HighZ, ref b.HighVZ, d.HighX, d.HighZ, d.HighVX, d.HighVZ, d.FreeHighX, d.FreeHighZ, b.CouplingHigh, 0.15f, dt);

            // The foot circles the centre of its parent rotation. Radius and pace drift, so no two loops match.
            b.OrbitPhase += b.Spin * d.OrbitRate * MathX.Clamp(1f + 0.38f * b.Slow[VortexBody.OrbitPace].Value, 0.1f, 2f) * dt;
            float want = b.OrbitTrait * MathX.Clamp(1f + 0.45f * b.Slow[VortexBody.OrbitReach].Value, 0.15f, 2.2f) * MathX.SmoothStep(10f, 110f, b.Age); b.OrbitRadius += (want - b.OrbitRadius) * MathX.Approach(dt, 20f);
        }

        static void Follow(ref double x, ref float vx, ref double z, ref float vz, double tx, double tz, float tvx, float tvz, float fx, float fz, float held, float pace, float dt)
        {
            float k = pace * pace * held, c = 1.8f * pace * held, free = (1f - held) / 10f;
            float ax = k * (float)(tx - x) + c * (tvx - vx) + free * (fx - vx), az = k * (float)(tz - z) + c * (tvz - vz) + free * (fz - vz); Limit(ref ax, ref az, 1.5f);
            vx += ax * dt; vz += az * dt; x += vx * (double)dt; z += vz * (double)dt;
        }

        /// <summary>Smooth ceiling on a push: unchanged when small, never more than the limit.</summary>
        static void Limit(ref float x, ref float z, float limit) { float k = 1f / MathF.Sqrt(1f + (x * x + z * z) / (limit * limit)); x *= k; z *= k; }

        static void StepSteering(VortexBody b, VortexSurroundings world, double time)
        {
            if (!b.Steered) { for (int k = 0; k < VortexBody.SteerLevels; k++) { Vec3 w = SteerWind(b, world, k, time); b.SteerX[k] = w.X; b.SteerZ[k] = w.Z; } b.Steered = true; return; }
            // one level per tick, each refreshed fifteen times a second and smoothed over a few seconds: a whole column does not
            // answer to a single gust
            int level = (int)(Math.Round(b.Age * (double)SimConstants.TickRate) % VortexBody.SteerLevels); Vec3 s = SteerWind(b, world, level, time); float f = MathX.Approach(VortexBody.SteerLevels * SimConstants.TickDt, 2.5f);
            b.SteerX[level] += (s.X - b.SteerX[level]) * f; b.SteerZ[level] += (s.Z - b.SteerZ[level]) * f;
        }
        static Vec3 SteerWind(VortexBody b, VortexSurroundings world, int level, double time)
        {
            int n = b.Nodes, at = 0; while (at < n - 1 && VortexFrame.HeightFraction(at, n) < SteerHeight[level]) at++;
            return world.Wind(b.X[at], b.Z[at], MathF.Max(20f, SteerHeight[level] * b.TopHeight), time);
        }

        /// <summary>How far up a node belongs to the cloud-base centre. Bend above 0 keeps the lower part upright and throws the lean aloft.</summary>
        static float Share(float s, float bend) => MathX.Saturate(s + bend * s * (s - 1f));

        static void StepNodes(VortexBody b, float dt, float[] pushX, float[] pushZ)
        {
            int n = b.Nodes; float H = b.TopHeight, loose = b.Loose, bend = MathX.Clamp(b.BendTrait + 0.3f * b.Slow[VortexBody.Bend].Value, -0.7f, 1f);
            float cos = MathF.Cos(b.OrbitPhase), sin = MathF.Sin(b.OrbitPhase), lx = b.LowVX, lz = b.LowVZ, ll = MathF.Sqrt(lx * lx + lz * lz);
            if (ll > 1f) { lx /= ll; lz /= ll; } else { lx = 1f; lz = 0f; }
            float drag = 0.034f * MathX.Clamp(1f + 0.7f * b.Slow[VortexBody.Drag].Value, 0f, 2.6f) * MathX.Clamp(1.75f - 0.25f * MathF.Log(b.RoughInverse), 0.6f, 1.6f) * b.Contact;
            float hold = b.Coupling, sail = 0.016f + 0.10f * loose, helix = loose * b.WanderTrait * (8f + 0.075f * H); b.HelixPhase += b.Spin * (0.045f + 0.05f * loose) * dt;
            float scale = b.WanderTrait * MathX.SmoothStep(0f, 25f, b.Age);

            for (int i = 0; i < n; i++)
            {
                float s = VortexFrame.HeightFraction(i, n), h = s * H, share = Share(s, bend), low = 1f - share, ring = (1f - s) * (1f - s) * b.OrbitRadius;
                // wander, interpolated between height bands so neighbours move together
                int k = 0; while (k < VortexBody.WanderBands - 2 && s > BandHeight[k + 1]) k++;
                float w = MathX.SmoothStep(BandHeight[k], BandHeight[k + 1], s), wild = 1f + 1.5f * loose * MathX.Saturate(4f * s * (1f - s)), a0 = BandAmplitude[k] * (1f - w) * scale * wild, a1 = BandAmplitude[k + 1] * w * scale * wild;
                float along = 1.35f * (b.Wander[2 * k].Value * a0 + b.Wander[2 * k + 2].Value * a1), across = 0.85f * (b.Wander[2 * k + 1].Value * a0 + b.Wander[2 * k + 3].Value * a1);
                float alongRate = 1.35f * (b.Wander[2 * k].Rate * a0 + b.Wander[2 * k + 2].Rate * a1), acrossRate = 0.85f * (b.Wander[2 * k + 1].Rate * a0 + b.Wander[2 * k + 3].Rate * a1);
                float coil = helix * 4f * s * (1f - s), turn = b.HelixPhase + b.Spin * h / 62f;

                double tx = b.LowX * low + b.HighX * share + ring * cos + lx * along - lz * across + coil * MathF.Cos(turn), tz = b.LowZ * low + b.HighZ * share + ring * sin + lz * along + lx * across + coil * MathF.Sin(turn);
                float tvx = b.LowVX * low + b.HighVX * share + lx * alongRate - lz * acrossRate, tvz = b.LowVZ * low + b.HighVZ * share + lz * alongRate + lx * acrossRate;

                // Grip: the low-level rotation holds the foot, the updraft holds the top, the middle mostly hangs.
                float roof = MathX.Saturate(2f * s - 1f), grip = hold * 0.05f * (1f - s) * (1f - s) + 0.0025f + 0.0055f * hold + 0.013f * loose + 0.10f * roof * roof * roof, damp = 1.7f * MathF.Sqrt(grip);
                int up = 0; while (up < VortexBody.SteerLevels - 2 && s > SteerHeight[up + 1]) up++;
                float m = MathX.Saturate((s - SteerHeight[up]) / (SteerHeight[up + 1] - SteerHeight[up])), ux = MathX.Lerp(b.SteerX[up], b.SteerX[up + 1], m), uz = MathX.Lerp(b.SteerZ[up], b.SteerZ[up + 1], m);
                float push = sail + 0.05f * MathF.Exp(-h / 90f) * hold, foot = h < 200f ? drag * MathF.Exp(-h / 55f) : 0f;
                float ax = grip * (float)(tx - b.X[i]) + damp * (tvx - b.VX[i]) + push * (ux - b.VX[i]) - foot * b.VX[i], az = grip * (float)(tz - b.Z[i]) + damp * (tvz - b.VZ[i]) + push * (uz - b.VZ[i]) - foot * b.VZ[i];
                Limit(ref ax, ref az, PushLimit); pushX[i] = ax; pushZ[i] = az;
            }

            // Tension along the string and friction between neighbours, in flux form so that nothing is created. Bending waves
            // travel at roughly a seventh of the swirl speed; a slack rope lets them pile up into kinks. Past a lean of about 60
            // degrees the tube resists being drawn out any further.
            float wave = (9f + 0.14f * b.Speed) * (1f - 0.55f * loose) * (1f + b.Core / 400f), w2 = wave * wave; float fx0 = 0f, fz0 = 0f, below = 0f;
            for (int i = 0; i < n; i++)
            {
                float fx = 0f, fz = 0f, above = 0f;
                if (i < n - 1)
                {
                    above = (VortexFrame.HeightFraction(i + 1, n) - VortexFrame.HeightFraction(i, n)) * H; float dx = (float)(b.X[i + 1] - b.X[i]), dz = (float)(b.Z[i + 1] - b.Z[i]), lean = (dx * dx + dz * dz) / (above * above) / 3f;
                    float pull = w2 * (1f + MathF.Min(8f, lean * lean)) / above, rub = 0.4f * wave; fx = pull * dx + rub * (b.VX[i + 1] - b.VX[i]); fz = pull * dz + rub * (b.VZ[i + 1] - b.VZ[i]);
                }
                float width = 0.5f * (above + below); pushX[i] += (fx - fx0) / width; pushZ[i] += (fz - fz0) / width; fx0 = fx; fz0 = fz; below = above;
            }
            for (int i = 0; i < n; i++)
            {
                Limit(ref pushX[i], ref pushZ[i], NodeLimit); b.VX[i] += pushX[i] * dt; b.VZ[i] += pushZ[i] * dt; b.X[i] += b.VX[i] * (double)dt; b.Z[i] += b.VZ[i] * (double)dt;
                float s = VortexFrame.HeightFraction(i, n); b.Y[i] = b.Ground + s * H; b.VY[i] = b.GroundRate + s * b.TopRate;
            }
            if (b.Contact > 0.02f && b.SurfaceSpeed > 5f) b.Path += MathF.Sqrt(b.VX[0] * b.VX[0] + b.VZ[0] * b.VZ[0]) * dt;
        }

        // ---------------------------------------------------------------- shape of the wind

        static void SetRoughness(VortexBody b, float inverse) { b.RoughInverse = inverse; b.FrictionNorm = 1f / MathF.Log(VortexField.FrictionTop * inverse + 1f); }

        static void StepGround(VortexBody b, VortexSurroundings world, float dt)
        {
            // the foot rides over ditches and road crowns on a one-second average of the terrain
            float ground = world.Height(b.X[0], b.Z[0]), rate = (ground - b.Ground) / 1f; b.GroundRate += (rate - b.GroundRate) * MathX.Approach(dt, 0.4f); b.Ground += b.GroundRate * dt;
            int tick = (int)Math.Round(b.Age * (double)SimConstants.TickRate);
            if (b.FloorHeight <= 0f && tick % 15 == 3)
            {
                world.Surface(b.X[0], b.Z[0], b.Core, out float rough, out float erod, out float loft); float f = MathX.Approach(15f * dt, 2f);
                SetRoughness(b, b.RoughInverse + (MathF.Exp(-rough) - b.RoughInverse) * f); b.Erodibility += (erod - b.Erodibility) * f; b.LoftThreshold += (loft - b.LoftThreshold) * f;
            }
            if (tick % 30 == 11) { b.RubbleLoad += (world.Rubble(b.X[0], b.Z[0], MathF.Max(80f, 2f * b.Core)) - b.RubbleLoad) * 0.25f; b.Redness += (world.SoilTint(b.X[0], b.Z[0]) - b.Redness) * 0.05f; }
        }

        /// <summary>Speed at a height as a fraction of the vortex's peak, which sits a few tens of metres up in the corner flow.</summary>
        static float Vertical(float h, float s) { float low = h < 35f ? 1f - h / 35f : 0f; return 1f - 0.08f * low * low - 0.27f * s * MathF.Sqrt(MathF.Sqrt(s)); }
        /// <summary>Lets the wind come in over the first seconds of a vortex and go out with its last few m/s, so none of it ever pops.</summary>
        static float Ease(VortexBody b) => MathX.SmoothStep(0f, 6f, b.Age) * MathX.SmoothStep(0f, 3f, b.Speed);
        /// <summary>
        /// 1 where the vortex has reached, 0 where it has not. The strong wind of a new tornado grows upward from the ground while the
        /// rotation that was already there under the cloud tightens above it; until the two meet the middle is weak, which is where
        /// the gap between a lowering funnel and the dust below it comes from.
        /// </summary>
        static float Extent(VortexBody b, float h)
        {
            float upper = b.Reach >= 1.4f * b.TopHeight ? 1f : 1f - MathX.SmoothStep(0.7f * b.Reach, 1.05f * b.Reach, h);
            if (upper < 1f && b.Kind != VortexKind.Gustnado) upper += (1f - upper) * 0.92f * MathX.SmoothStep(0.25f, 0.95f, h / b.TopHeight) * MathX.SmoothStep(5f, 45f, b.Age);
            if (b.Bottom <= 0f) return upper;
            float rooted = b.FloorHeight > 0f ? 0f : 1f - MathX.SmoothStep(0f, 80f, b.Bottom); return upper * (rooted + (1f - rooted) * MathX.SmoothStep(b.Bottom, 1.35f * b.Bottom + 40f, h));
        }

        static void StepProfile(VortexBody b, double time, float dt)
        {
            int n = b.Nodes; float rise = (float)(time * 0.11), slow = (float)(time / 37.0), ease = Ease(b);
            for (int i = 0; i < n; i++)
            {
                float s = VortexFrame.HeightFraction(i, n), h = s * b.TopHeight; b.NodeSpeed[i] = b.Speed * ease * Vertical(h, s) * Extent(b, h);
                // slow swellings that climb the tube with the updraft; a perfectly smooth cone never happens
                float swell = 1f + (0.05f + 0.05f * b.Loose) * SimNoise.Perlin2(h / 165f - rise, slow, b.Seed); b.NodeCore[i] = b.Core * (1f + b.Flare * s * MathF.Sqrt(s)) * swell;
            }
            // Each height turns at its own rate; twist waves along the axis keep the difference between neighbours bounded, which
            // leaves a helix of steady pitch where independent rates would wind up without limit.
            double below = b.Twist[0];
            for (int i = 0; i < n; i++)
            {
                double here = b.Twist[i], above = i < n - 1 ? b.Twist[i + 1] : here; float spin = b.NodeSpeed[i] / b.NodeCore[i];
                b.Twist[i] = here + (b.Spin * spin + 0.7 * (below + above - 2 * here)) * dt; below = here;
            }
            // surface inflow: a sheet about as deep as the core is wide, never deeper than the boundary layer
            b.InflowDepth = MathX.Clamp(0.6f * b.Core + 6f, 10f, 112f); b.Inflow = (0.55f - 0.12f * MathX.Saturate(b.Swirl - 0.4f)) * b.Contact;
            float peak = VortexProfile.UpdraftPeak(b.Decay, b.Hollow), mass = b.Inflow * b.InflowDepth / b.Core * peak;
            // aloft, or once the surface sheet is gone, the storm still draws air up the tube
            b.Updraft = MathF.Min(0.95f, MathF.Max(mass, 0.3f * (1f - b.Contact))); b.UpdraftScale = b.Updraft / peak;
            b.Outer = MathX.Clamp(13f * b.Core + 6f * b.Speed + 120f, 150f, 2500f); if (b.Kind == VortexKind.Gustnado) b.Outer = MathF.Min(b.Outer, 7f * b.Core + 60f);
        }

        // ---------------------------------------------------------------- what can be seen

        /// <summary>
        /// Cloud forms where the pressure inside the vortex has fallen as far as lifting the same air to its condensation level
        /// would have taken it. Humid, rain-cooled air needs a small share of that drop; dry air needs most of it. Funnels that
        /// stop short of the ground, gaps and invisible damaging vortices are all cases of this one comparison.
        /// </summary>
        static void StepCondensation(VortexBody b, in VortexDrive d, double time, float dt)
        {
            int n = b.Nodes; float level = MathF.Max(30f, d.CloudBase - d.Lowering), rho = SimConstants.RhoSurface, centre = VortexProfile.CentreDeficit(b.Decay);
            b.Dryness += (b.DrynessTarget - b.Dryness) * MathX.Approach(dt, 12f);
            float dry = b.Dryness * b.DrynessTrait * (1f + 0.14f * b.Slow[VortexBody.Moisture].Value), drift = (float)(time / 21.0); float grow = MathX.Approach(dt, 1.4f), fade = MathX.Approach(dt, 2.2f);
            for (int i = 0; i < n; i++)
            {
                float h = VortexFrame.HeightFraction(i, n) * b.TopHeight, v2 = b.NodeSpeed[i] * b.NodeSpeed[i], radius = 0f, water = 0f, opacity = 0f;
                // Drier air wrapping in at one height has to be lifted further no matter how close the cloud is. It opens a gap there and
                // nowhere else, and where it is not strong enough for that it bites notches into the outline.
                float below = level - h, patch = DryLayer * b.PatchTrait * MathF.Max(0f, SimNoise.Perlin2(h / 520f, drift, b.Seed ^ 0x9E3779B9U) + 0.12f) * MathX.SmoothStep(20f, 220f, below);
                float need = rho * SimConstants.Gravity * (MathX.Clamp(dry, 0.2f, 1.25f) * MathF.Max(0f, below) + patch) - d.AmbientDeficit, have = rho * v2 * centre; b.Need[i] = need;
                if (have > need && have > 15f)
                {
                    // It opens out where it joins the lowered cloud base, some like a trumpet and some hardly at all. A weak whirl does so
                    // less: up there everything is close to saturation and only what the vortex itself adds can be told from the cloud.
                    float collar = 1f + MathX.Clamp(0.55f * b.Flare, 0.08f, 1.1f) * MathX.SmoothStep(level - 420f, level + 60f, h), limit = (1.4f * b.NodeCore[i] + MathF.Min(15f, 0.4f * b.NodeCore[i])) * collar;
                    float x = VortexProfile.RadiusOfDeficit(MathF.Max(need, 160f) / (rho * v2), b.Decay) * b.NodeCore[i]; radius = x / MathF.Sqrt(1f + x * x / (limit * limit));
                    float lift = (have - MathF.Max(0f, need)) / (rho * SimConstants.Gravity); water = MathF.Min(3f, WaterPerMetre * lift);
                    // water falls off as a parabola from axis to edge, so a line of sight through the middle meets two thirds of the peak
                    opacity = 1f - MathF.Exp(-Extinction * 0.667f * water * 2f * radius);
                }
                float f = radius > b.CondRadius[i] ? grow : fade; b.CondRadius[i] += (radius - b.CondRadius[i]) * f; b.Water[i] += (water - b.Water[i]) * f; b.CondOpacity[i] += (opacity - b.CondOpacity[i]) * f;
                if (b.CondRadius[i] < 0.05f && radius <= 0f) { b.CondRadius[i] = 0f; b.CondOpacity[i] = 0f; b.Water[i] = 0f; }
            }
            float wrap = d.RainWrap; b.RainWrap += (wrap - b.RainWrap) * MathX.Approach(dt, 6f);
        }

        // ---------------------------------------------------------------- surface

        /// <summary>Tangential speed at 10 m after friction, and how far out the total wind there still reaches the damaging 29 m/s (65 mph).</summary>
        static void StepSurface(VortexBody b)
        {
            const float h = 10f; float s = h / b.TopHeight, low = MathF.Log(h * b.RoughInverse + 1f) * b.FrictionNorm;
            b.SurfaceSpeed = b.FloorHeight > 0f ? 0f : b.Speed * Ease(b) * Vertical(h, s) * Extent(b, h) * low; float move = MathF.Sqrt(b.VX[0] * b.VX[0] + b.VZ[0] * b.VZ[0]) * low;
            b.DamageRadius = DamageReach(b.SurfaceSpeed, b.Core, b.Decay, b.Inflow, move, b.Outer);
        }

        /// <summary>Radius on the strong side of the track where swirl, inflow and the vortex's own motion add up to 29 m/s; 0 when they never do.</summary>
        public static float DamageReach(float speed, float core, float decay, float inflow, float move, float outer)
        {
            const float damaging = 29f; float gain = MathF.Sqrt(1f + inflow * inflow); if (speed <= 0f || Total(1f, speed * gain, decay, move) < damaging) return 0f;
            float lo = 1f, hi = MathF.Max(1.01f, outer / core); for (int i = 0; i < 12; i++) { float mid = 0.5f * (lo + hi); if (Total(mid, speed * gain, decay, move) >= damaging) lo = mid; else hi = mid; }
            return lo * core;
        }
        static float Total(float x, float speed, float decay, float move) { float u = x * x; return speed * VortexProfile.Shape(x, decay) + move * 36f / (36f + u * u); }

        /// <summary>
        /// Lofted soil and rubble, kept as its own cloud with its own memory: it can rise under a circulation nobody can see yet,
        /// and it hangs and spreads after the funnel has gone.
        /// </summary>
        static void StepDust(VortexBody b, float dt)
        {
            float wind = b.SurfaceSpeed + 0.35f * MathF.Sqrt(b.VX[0] * b.VX[0] + b.VZ[0] * b.VZ[0]) * b.Contact, over = MathF.Max(0f, wind - b.LoftThreshold), lift = over / (over + 28f);
            float soil = 7f * b.Erodibility * lift * b.Contact, rubble = b.RubbleLoad * b.Contact, load = soil + rubble;
            b.Load += (load - b.Load) * MathX.Approach(dt, load > b.Load ? 7f : b.Ended ? 22f : 38f); if (b.Load < 1e-3f && load <= 0f) b.Load = 0f;
            float share = load > 0.01f ? rubble / load : b.Rubble; b.Rubble += (share - b.Rubble) * MathX.Approach(dt, 9f);
            if (load > 0f)
            {
                // dust is raised out to where the wind still beats the threshold, and climbs with the updraft round the core
                float reach = b.Core * MathF.Max(1.15f, MathF.Pow(MathF.Max(1f, 1.25f * wind / b.LoftThreshold), 1f / b.Decay)), radius = 1.1f * MathF.Min(reach, 6f * b.Core + 60f), height = MathF.Min(0.6f * b.TopHeight, 22f + 4.2f * over * (1f + 0.25f * b.Updraft));
                b.CloudRadius += (radius - b.CloudRadius) * MathX.Approach(dt, radius > b.CloudRadius ? 9f : 26f); b.CloudHeight += (height - b.CloudHeight) * MathX.Approach(dt, height > b.CloudHeight ? 16f : 45f);
            }
            else if (b.Load > 0f) { b.CloudRadius += 1.6f * dt; b.CloudHeight = MathF.Max(8f, b.CloudHeight - 1.2f * dt); }
        }
    }
}
