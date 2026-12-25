using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// One vehicle as the solver sees it: public state plus everything private. The body is integrated about its centre of mass; VehicleState.Body
    /// is the published pose of the local origin. All vectors are world space unless a name says Local.
    /// </summary>
    internal sealed class Rig
    {
        public readonly VehicleState S; public readonly VehicleDef Def; public SimRandom Rng;

        // Rigid body.
        public Vec3 Com, Vel, Omega; public Quat Rot = Quat.Identity; public float InvMass; public Vec3 InvInertiaLocal;
        /// <summary>Loads about Com that stay constant through a tick (air), and loads that belong to one substep (wheels, contacts, anchors).</summary>
        public Vec3 TickForce, TickTorque, StepForce, StepTorque;

        // Private state of each part. Every class saves and loads itself.
        public readonly WheelRig[] Wheels; public readonly Powertrain Power = new Powertrain(); public readonly HullContacts Hull = new HullContacts();
        public readonly Steering Steer = new Steering(); public readonly Brakes Brakes = new Brakes(); public readonly RigWatch Watch = new RigWatch(); public readonly Wading Water = new Wading();
        public readonly Cabin Cabin = new Cabin(); public readonly VehicleDamage Damage = new VehicleDamage(); public readonly Deployment Deploy = new Deployment();

        // What one half tells the other.
        /// <summary>Body lowered on its suspension by a deployed interceptor, m. Written by Deployment, read by the suspension.</summary>
        public float RideOffset;
        /// <summary>Coolant left, 0..1. Drained by Damage, read by the powertrain's heat balance.</summary>
        public float CoolantLevel = 1f;
        /// <summary>Road-wheel angle a bent tie rod adds, rad, positive right, and how far each rim is out of true, m. Written by Damage, read by steering and suspension.</summary>
        public float SteerPull; public readonly float[] WheelBend = new float[4];
        /// <summary>Event id to give as the cause of whatever this vehicle does next (a gust, a hit), 0 when nothing special is going on.</summary>
        public int CauseEvent;
        /// <summary>Added by the body author: pressures around the body (written by VehicleAero, read by Cabin and Damage) and the hinged panels of this model.</summary>
        public readonly AirLoads Air; public readonly HingeDef[] Hinges;

        public Rig(VehicleState s, SimRandom rng)
        {
            S = s; Def = s.Def; Rng = rng; InvMass = 1f / Def.Mass; InvInertiaLocal = new Vec3(1f / Def.InertiaDiagonal.X, 1f / Def.InertiaDiagonal.Y, 1f / Def.InertiaDiagonal.Z);
            Wheels = new WheelRig[Def.Wheels.Length]; for (int i = 0; i < Wheels.Length; i++) { Wheels[i] = new WheelRig(); Wheels[i].Init(this, i); }
            Air = new AirLoads(Def); Hinges = VehicleDefs.Hinges(Def);
        }

        public Vec3 ToWorld(in Vec3 local) => Com + Rot.Rotate(local - Def.CenterOfMass);
        public Vec3 ToLocal(in Vec3 world) => Rot.InverseRotate(world - Com) + Def.CenterOfMass;
        public Vec3 PointVelocity(in Vec3 world) => Vel + Vec3.Cross(Omega, world - Com);
        /// <summary>Inverse inertia times a world-space angular impulse or torque.</summary>
        public Vec3 InvInertia(in Vec3 v) => Rot.Rotate(Vec3.Scale(Rot.InverseRotate(v), InvInertiaLocal));
        public void AddTickForce(in Vec3 at, in Vec3 force) { TickForce += force; TickTorque += Vec3.Cross(at - Com, force); }
        public void AddStepForce(in Vec3 at, in Vec3 force) { StepForce += force; StepTorque += Vec3.Cross(at - Com, force); }
        public void AddImpulse(in Vec3 at, in Vec3 impulse) { Vel += impulse * InvMass; Omega += InvInertia(Vec3.Cross(at - Com, impulse)); }
        /// <summary>Effective mass felt by an impulse along a unit direction at a point.</summary>
        public float EffectiveMass(in Vec3 at, in Vec3 dir) { Vec3 c = Vec3.Cross(at - Com, dir); return 1f / (InvMass + Vec3.Dot(c, InvInertia(c))); }

        /// <summary>
        /// Semi-implicit Euler for the centre of mass. Rotation carries angular momentum, which only torque can change, through a midpoint step; what
        /// little energy the step could add is taken out, so a tumbling body neither speeds up nor grinds to a halt by itself.
        /// </summary>
        public void Integrate(float h) { ApplyForces(h); Move(h); }
        /// <summary>First half of a step: loads and gravity change the velocities. Contacts are solved between the two halves, so a body at rest stays at rest.</summary>
        public void ApplyForces(float h)
        {
            Vel += ((TickForce + StepForce) * InvMass - new Vec3(0f, SimConstants.Gravity, 0f)) * h; Omega += InvInertia(TickTorque + StepTorque) * h; StepForce = StepTorque = Vec3.Zero;
        }
        public void Move(float h)
        {
            Com += Vel * h; Vec3 l = Rot.Rotate(Vec3.Scale(Rot.InverseRotate(Omega), Def.InertiaDiagonal)); float before = Vec3.Dot(Omega, l);
            Quat mid = Rot.Integrate(Omega, h * 0.5f); Rot = Rot.Integrate(mid.Rotate(Vec3.Scale(mid.InverseRotate(l), InvInertiaLocal)), h); Omega = InvInertia(l); float after = Vec3.Dot(Omega, l); if (after > before && after > 0f) Omega *= MathF.Sqrt(before / after);
        }
        /// <summary>Shifts the body as an impulse at a point would, without touching its velocity: undoes overlap without adding energy.</summary>
        public void Nudge(in Vec3 at, in Vec3 dir, float distance) { Vec3 c = Vec3.Cross(at - Com, dir); float mass = 1f / (InvMass + Vec3.Dot(c, InvInertia(c))); Vec3 p = dir * (distance * mass); Vec3 turn = InvInertia(Vec3.Cross(at - Com, p)); Com += p * InvMass; Rot = Rot.Integrate(turn, 1f); }

        /// <summary>Copies the solver's body into the public state.</summary>
        public void Publish() { S.Body.Rotation = Rot; S.Body.Position = Com - Rot.Rotate(Def.CenterOfMass); S.Body.AngularVelocity = Omega; S.Body.Velocity = PointVelocity(S.Body.Position); }
        /// <summary>Puts the body somewhere, at rest or moving, and publishes it as both this and the previous tick.</summary>
        public void Teleport(in Pose3 pose, in Vec3 velocity) { Rot = pose.Rotation.Normalized; Com = pose.Position + Rot.Rotate(Def.CenterOfMass); Vel = velocity; Omega = Vec3.Zero; Publish(); S.PreviousBody = S.Body; }
    }
}
