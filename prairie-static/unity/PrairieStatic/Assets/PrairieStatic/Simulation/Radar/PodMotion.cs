using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// The body of a ground pod: 22 kg of steel, a low cone about half a metre across with a slim mast. It stays put on weight and friction. When the wind beats
    /// those it slides; when it slides into something, or the wind gets under it, it tumbles as a heavy plate until it settles somewhere else, any way up.
    /// Pose.Position is the middle of the base, +Y its axis, +Z the side marked north.
    /// </summary>
    internal sealed class PodMotion
    {
        public enum Phase : byte { Planted, Sliding, Tumbling }

        public const float Mass = 22f, Radius = 0.27f, ConeHeight = 0.2f, MastHeight = 1.2f; const float CentreHeight = 0.07f;
        /// <summary>
        /// Drag and down force of the pod standing upright, as areas against the wind at mast height, m2. The cone turns a little of the wind into weight.
        /// On grass this lets go near 69 m/s, on gravel near 58, on wet mud near 48: a pod survives most of a tornado but not the core of a violent one.
        /// </summary>
        const float DragArea = 0.06f, DownArea = 0.02f;
        /// <summary>Tumbling: base area and plate force coefficient, edge drag area, moments of inertia across and about the axis, kg m2.</summary>
        const float PlateArea = 0.22f, PlateForce = 1.15f, EdgeArea = 0.05f, InertiaAcross = 0.5f, InertiaAxis = 0.8f;
        /// <summary>Height at which the wind pushes and the half width it has to tip over, m.</summary>
        const float PushHeight = 0.35f, TipArm = 0.25f;
        const int Substeps = 4;

        public Pose3 Pose = Pose3.Identity; public Phase Now; public Vec3 Velocity, Spin;
        /// <summary>Metres slid or thrown since it was set down.</summary>
        public float Travelled; float _snag, _quiet;

        public Vec3 Up => Pose.Rotation.Up;
        /// <summary>Upright enough, 30 degrees, for a vane to turn freely.</summary>
        public bool Upright => Pose.Rotation.Up.Y > 0.866f;
        public bool Moving => Now != Phase.Planted;
        public float TiltDeg => MathF.Acos(MathX.Clamp(Up.Y, -1f, 1f)) * MathX.Rad2Deg;

        public void PutDown(in Pose3 pose) { Pose = pose; Now = Phase.Planted; Velocity = Spin = Vec3.Zero; Travelled = 0f; _snag = 0f; _quiet = 0f; }

        /// <summary>Grip between a rubber-footed steel base and the ground. Water halves the bite of soil more than that of pavement.</summary>
        public static float Grip(SurfaceType s, float wetness)
        {
            float w = MathX.Saturate(wetness);
            switch (s)
            {
                case SurfaceType.Grass: case SurfaceType.Wheat: return 0.62f * (1f - 0.25f * w); case SurfaceType.Stubble: return 0.66f * (1f - 0.25f * w); case SurfaceType.Dirt: return 0.55f * (1f - 0.35f * w); case SurfaceType.Clay: return 0.55f * (1f - 0.4f * w);
                case SurfaceType.Gravel: return 0.5f * (1f - 0.1f * w); case SurfaceType.Asphalt: case SurfaceType.Concrete: case SurfaceType.BridgeDeck: return 0.72f * (1f - 0.2f * w); case SurfaceType.Rock: return 0.6f * (1f - 0.2f * w);
                case SurfaceType.Mud: return 0.34f; case SurfaceType.Water: case SurfaceType.RiverBed: return 0.3f; case SurfaceType.Metal: return 0.35f * (1f - 0.3f * w); default: return 0.45f;
            }
        }
        /// <summary>Metres it slides on average before an edge catches: tufts and ruts hold it soon, pavement hardly ever.</summary>
        static float SnagDistance(SurfaceType s) { switch (s) { case SurfaceType.Asphalt: case SurfaceType.Concrete: case SurfaceType.BridgeDeck: case SurfaceType.Metal: return 45f; case SurfaceType.Gravel: case SurfaceType.Rock: return 7f; case SurfaceType.Mud: return 5f; default: return 6f; } }

        /// <summary>Wind at mast height that would start to move an upright pod on this ground, m/s.</summary>
        public static float HoldsTo(SurfaceType s, float wetness, float density)
        {
            float mu = Grip(s, wetness), slide = mu * Mass * SimConstants.Gravity / MathF.Max(1e-4f, DragArea - mu * DownArea), tip = TipArm * Mass * SimConstants.Gravity / (DragArea * PushHeight - DownArea * TipArm); return MathF.Sqrt(2f * MathF.Min(slide, tip) / MathF.Max(0.3f, density));
        }

        /// <summary>Does the wind move a pod that is standing or lying still? Starts it if so.</summary>
        public bool Try(Vec2 wind, float density, in GroundHit ground, SimRandom rng)
        {
            float s = wind.Length, q = 0.5f * density * s * s, g = Mass * SimConstants.Gravity, mu = Grip(ground.Surface, ground.Wetness); Vec2 way = s > 0.01f ? wind / s : Vec2.Zero; bool up = Upright;
            // Lying on its cone it has more side to push on and air under it, so it goes sooner.
            float drag = up ? DragArea : 0.085f, down = up ? DownArea : -0.02f, press = MathF.Max(0f, g * ground.Normal.Y + q * down), pull = Vec2.Dot(ground.Normal.XZ, way) * g; if (q * drag + pull <= mu * press) return false;
            _snag = Travelled + rng.Exponential(SnagDistance(ground.Surface)); Now = q * drag * PushHeight > TipArm * press ? Phase.Tumbling : Phase.Sliding; if (Now == Phase.Tumbling) Trip(way, 1.5f); return true;
        }

        /// <summary>A blow, N s, from something that hit it. Big ones start it moving.</summary>
        public void Strike(in Vec3 impulse, SimRandom rng)
        {
            Vec3 dv = impulse / Mass; float s = dv.Length; if (!Moving && s < 0.8f) return; Velocity += dv; if (Now == Phase.Planted) { _snag = Travelled + rng.Exponential(3f); Now = s > 3.5f ? Phase.Tumbling : Phase.Sliding; } if (s > 3.5f) { Now = Phase.Tumbling; Trip(dv.XZ.Normalized, s); }
        }

        /// <summary>Its leading edge has caught: speed turns into rotation over that edge and a hop.</summary>
        void Trip(Vec2 way, float speed) { if (way.SqrLength < 0.5f) way = new Vec2(0f, 1f); Spin += Vec3.Cross(Vec3.Up, Vec3.FromXZ(way, 0f)) * MathX.Clamp(speed / 0.35f, 2f, 28f); Velocity += new Vec3(0f, MathX.Clamp(0.3f * speed, 0.6f, 5f), 0f); _quiet = 0f; }

        /// <summary>One tick of sliding or tumbling. Returns the fastest speed at which it hit something solid this tick, with where and what, or 0.</summary>
        public float Step(SimContext ctx, in Vec3 wind, float density, float dt, ContactHit[] buffer, SimRandom rng, out ContactHit struck)
        {
            GroundHit ground = Ground(ctx, Pose.Position); struck = default; if (Now == Phase.Sliding) Slide(wind, density, ground, dt, rng); else if (Now == Phase.Tumbling) Tumble(wind, density, ground, dt); if (Now == Phase.Planted || ctx.Collision == null) return 0f;
            float hardest = 0f; int n = ctx.Collision.OverlapSphere(Pose.Position + Up * 0.1f, Radius, ColliderFlags.Solid, buffer);
            for (int i = 0; i < n; i++)
            {
                Vec3 normal = buffer[i].Normal; float into = -Vec3.Dot(Velocity, normal); if (MathF.Abs(normal.Y) > 0.7f) continue; // tops and floors are the ground's business
                Pose.Position += normal * buffer[i].Depth; if (into <= 0f) continue; Velocity += normal * (1.25f * into); Spin *= 0.7f; if (into > hardest) { hardest = into; struck = buffer[i]; } if (Now == Phase.Sliding && into > 3f) { Now = Phase.Tumbling; Trip(Velocity.XZ.Normalized, into); }
            }
            return hardest;
        }

        /// <summary>Terrain, deck or floor under a point. Falls back to bare terrain when there is no collision world.</summary>
        public static GroundHit Ground(SimContext ctx, in Vec3 p)
        {
            if (ctx.Collision != null && ctx.Collision.ProbeGround(new Vec3(p.X, p.Y + 0.3f, p.Z), 0.4f, 60f, out GroundHit g)) return g;
            if (ctx.Terrain == null) return new GroundHit { Height = p.Y, Normal = Vec3.Up, Surface = SurfaceType.Grass };
            return new GroundHit { Height = ctx.Terrain.Height(p.X, p.Z), Normal = ctx.Terrain.Normal(p.X, p.Z), Surface = ctx.Terrain.Surface(p.X, p.Z), Wetness = ctx.Ground != null ? ctx.Ground.Wetness(p.X, p.Z) : 0f };
        }

        void Slide(in Vec3 wind, float density, in GroundHit ground, float dt, SimRandom rng)
        {
            // Fell off an edge: a ditch, a deck, a bank.
            if (Pose.Position.Y - ground.Height > 0.25f) { Now = Phase.Tumbling; Trip(Velocity.XZ.Normalized, Velocity.Length); return; }
            Vec2 v = Velocity.XZ, rel = wind.XZ - v; float s = rel.Length, q = 0.5f * density * s * s, g = Mass * SimConstants.Gravity, press = MathF.Max(0f, g * ground.Normal.Y + q * DownArea), mu = 0.85f * Grip(ground.Surface, ground.Wetness);
            v += (rel * (0.5f * density * s * DragArea) + ground.Normal.XZ * g) * (dt / Mass); float speed = v.Length, brake = mu * press / Mass * dt; v = speed > brake ? v * (1f - brake / speed) : Vec2.Zero; speed = v.Length;
            Vec2 p = Pose.Position.XZ + v * dt; Travelled += speed * dt; Velocity = new Vec3(v.X, 0f, v.Y);
            // It scrapes round as it goes, one way or the other depending on what drags.
            Quat turn = Quat.Yaw(speed * dt * 0.6f * MathF.Sin(1.7f * Travelled + Pose.Position.X)); Pose = new Pose3(new Vec3(p.X, ground.Height, p.Y), (Quat.FromTo(Up, ground.Normal) * turn * Pose.Rotation).Normalized);
            if (Travelled >= _snag) { _snag = Travelled + rng.Exponential(SnagDistance(ground.Surface)); if (speed > 2.2f) { Now = Phase.Tumbling; Trip(v / speed, speed); return; } Velocity = Velocity * 0.2f; }
            if (speed <= 0f) { Velocity = Vec3.Zero; Now = Phase.Planted; } // friction has caught up with the wind
        }

        void Tumble(in Vec3 wind, float density, in GroundHit ground, float dt)
        {
            float h = dt / Substeps, mu = 0.8f * Grip(ground.Surface, ground.Wetness); Quat rot = Pose.Rotation; Vec3 com = Pose.Position + rot.Up * CentreHeight, start = com, on = new Vec3(Pose.Position.X, ground.Height, Pose.Position.Z), n = ground.Normal; bool touched = false;
            for (int k = 0; k < Substeps; k++)
            {
                Vec3 axis = rot.Up, rel = wind - Velocity; float s = rel.Length, along = Vec3.Dot(rel, axis); Vec3 flat = rel - axis * along; float side = flat.Length;
                // A plate in moving air: force along its axis, acting upwind of the middle, which is what turns it over and over. Its own spinning resists.
                Vec3 push = axis * (0.5f * density * PlateArea * PlateForce * s * along), torque = Vec3.Zero; if (side > 0.1f && s > 0.1f) torque = Vec3.Cross(flat * (-0.35f * Radius / s), push); torque -= Spin * (0.3f * density * PlateArea * Radius * Radius * s);
                Velocity += (push + rel * (0.5f * density * EdgeArea * s)) * (h / Mass) - new Vec3(0f, SimConstants.Gravity * h, 0f); Spin += Turned(rot, torque) * h; float rate = Spin.Length; if (rate > 60f) Spin *= 60f / rate;
                com += Velocity * h; rot = rot.Integrate(Spin, h);
                float deepest = 0f; for (int i = 0; i < 7; i++)
                {
                    // Six points round the rim and the top of the cone.
                    float a = i * (MathX.TwoPi / 6f); Vec3 r = rot.Rotate(i == 6 ? new Vec3(0f, ConeHeight - CentreHeight, 0f) : new Vec3(MathF.Cos(a) * Radius, -CentreHeight, MathF.Sin(a) * Radius)); float depth = Vec3.Dot(on - com - r, n); if (depth <= 0f) continue; touched = true; if (depth > deepest) deepest = depth;
                    Vec3 v = Velocity + Vec3.Cross(Spin, r); float vn = Vec3.Dot(v, n); if (vn >= 0f) continue; float bounce = vn < -1f ? 1.22f : 1f, j = -bounce * vn / Yield(rot, r, n); Push(rot, r, n * j);
                    Vec3 slip = v - n * vn; float vs = slip.Length; if (vs > 1e-3f) { Vec3 t = slip / vs; Push(rot, r, t * -MathF.Min(mu * j, vs / Yield(rot, r, t))); }
                }
                com += n * (deepest * 0.6f);
            }
            Travelled += (com - start).Length; Pose = new Pose3(com - rot.Up * CentreHeight, rot); _quiet = touched && Velocity.SqrLength < 0.16f && Spin.SqrLength < 1.2f ? _quiet + dt : 0f; if (_quiet > 0.3f) Settle(ground);
        }
        static Vec3 Turned(Quat rot, Vec3 torque) { Vec3 l = rot.InverseRotate(torque); return rot.Rotate(new Vec3(l.X / InertiaAcross, l.Y / InertiaAxis, l.Z / InertiaAcross)); }
        /// <summary>How readily a point of the body gives way along a direction, 1/kg.</summary>
        static float Yield(Quat rot, Vec3 r, Vec3 n) => 1f / Mass + Vec3.Dot(n, Vec3.Cross(Turned(rot, Vec3.Cross(r, n)), r));
        void Push(Quat rot, Vec3 r, Vec3 impulse) { Velocity += impulse / Mass; Spin += Turned(rot, Vec3.Cross(r, impulse)); }

        void Settle(in GroundHit ground)
        {
            Now = Phase.Planted; Velocity = Spin = Vec3.Zero; _quiet = 0f; Vec3 up = Up; float level = Vec3.Dot(up, ground.Normal);
            // Within a few degrees of a face it lies on that face.
            if (level > 0.93f) Pose = new Pose3(new Vec3(Pose.Position.X, ground.Height, Pose.Position.Z), (Quat.FromTo(up, ground.Normal) * Pose.Rotation).Normalized);
        }

        public void Save(SaveNode n) => n.Set("p", Pose.Position).Set("q", Pose.Rotation).Set("phase", (int)Now).Set("v", Velocity).Set("w", Spin).Set("travelled", Travelled).Set("snag", _snag).Set("quiet", _quiet);
        public void Load(SaveNode n) { Pose = new Pose3(n.GetVec3("p"), n.GetQuat("q")); Now = (Phase)MathX.Clamp(n.GetInt("phase"), 0, 2); Velocity = n.GetVec3("v"); Spin = n.GetVec3("w"); Travelled = n.GetFloat("travelled"); _snag = n.GetFloat("snag"); _quiet = n.GetFloat("quiet"); }
    }
}
