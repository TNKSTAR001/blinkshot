using System;
using System.Collections.Generic;
using PrairieStatic.Game;
using PrairieStatic.Game.Structures;
using PrairieStatic.Sim;
using PrairieStatic.Sim.Tests;
using UnityEngine;

/// <summary>A flat field with a few buildings on it, wind that rises as scripted, and the real structure module.</summary>
sealed class LabWorld
{
    public readonly SimContext Sim; public readonly StructureSystem Structures; public readonly LabDebris Debris = new LabDebris(); public readonly GameContext Game; public readonly StructuresView View; int _frame;

    /// <param name="wind">m/s at 10 m over time; it blows toward the compass bearing (degrees).</param>
    public LabWorld(StructurePlacement[] placements, Func<double, float> wind, float bearing)
    {
        Sim = TestWorld.Create(7); Sim.Events.Add(new SimEvent { Type = SimEventType.TornadoTouchdown, Subject = new EntityRef(EntityKind.Vortex, 1) }); var w = (StubWeather)Sim.Weather;
        w.SampleFunc = (p, h, t) => { float v = wind(t) * MathF.Pow(MathX.Clamp(h, 1f, 300f) / 10f, 1f / 9.5f), r = (bearing + 12f * MathF.Sin((float)t * 1.1f)) * MathF.PI / 180f; return new AtmosphereSample { Wind = new Vec3(MathF.Sin(r) * v, 0f, MathF.Cos(r) * v), Density = SimConstants.RhoSurface, Pressure = 96000f, DominantVortex = 1, VortexSpeed = v }; };
        Sim.District.Structures = placements; Structures = new StructureSystem(); Sim.Structures = Structures; Sim.Debris = Debris; Debris.Init(Sim); Structures.Init(Sim);
        Game = new GameContext { Sim = Sim, Settings = new GameSettings(), Quality = Quality.For(QualityLevel.High), Controls = new ControlState(), View = new ViewState(), Materials = new MaterialLibrary(), Models = new ModelLibrary(), Lights = new LightField(), Root = new GameObject("session").transform }; Game.Materials.LoadAll(); View = new StructuresView();
    }
    public void Build() { IEnumerator<float> b = View.Build(Game); while (b.MoveNext()) { } }
    public void Run(double seconds) => TestWorld.Run(Sim, seconds, Debris, Structures);
    /// <summary>One picture of the state as it is, seen from a place in the world.</summary>
    public void Frame(Vector3 camera, float dt = 1f / 60f) { Game.View.Position = camera; View.Frame(new FrameInfo { RealDt = dt, SimDt = dt, Time = Sim.Time, Alpha = 1f, Tick = Sim.Tick, FrameIndex = _frame++ }); }
}

/// <summary>Plates and boards in the wind, good enough to see where a building's pieces go until the real debris module is there.</summary>
sealed class LabDebris : StubSystem, IDebris
{
    readonly List<DebrisBody> _all = new List<DebrisBody>(); int _next = 1; SimContext _ctx; public IReadOnlyList<DebrisBody> Bodies => _all;
    public override void Init(SimContext ctx) { _ctx = ctx; _all.Clear(); }
    public int Spawn(in DebrisBody body, int causeEvent) { DebrisBody b = body; b.Id = _next++; b.CauseEvent = causeEvent; _all.Add(b); return b.Id; }
    public bool TryGet(int id, out DebrisBody body) { foreach (DebrisBody b in _all) if (b.Id == id) { body = b; return true; } body = default; return false; }
    public void Remove(int id) => _all.RemoveAll(b => b.Id == id); public float AirborneLoad(in Vec3 position, float radius) => 0f; public int QueryResting(Vec2 center, float radius, List<int> ids) => 0;
    static Quat Turn(Vec3 v) { float a = v.Length; return a < 1e-7f ? Quat.Identity : Quat.AxisAngle(v / a, a); }
    public override void Tick(double time, float dt)
    {
        for (int i = 0; i < _all.Count; i++)
        {
            DebrisBody b = _all[i]; b.PreviousBody = b.Body; if (b.Resting) { _all[i] = b; continue; } ref MotionState m = ref b.Body; Vec3 h = b.HalfExtents; Vec3 air = _ctx.Weather.SampleAtmosphere(m.Position, MathF.Max(1f, m.Position.Y), time).Wind, rel = air - m.Velocity; float v = rel.Length; Vec3 n = m.Rotation.Forward; float area = 4f * h.X * h.Y, face = v > 0.1f ? Vec3.Dot(rel, n) / v : 0f;
            Vec3 f = n * (0.6f * v * v * area * 1.1f * face) + rel * (0.6f * v * area * 0.12f) + new Vec3(0f, 0.6f * v * v * area * 0.25f * MathF.Abs(face) - b.Mass * 9.81f, 0f); m.Velocity += f * (dt / b.Mass); if (m.Velocity.Length > 90f) m.Velocity *= 90f / m.Velocity.Length; Vec3 torque = Vec3.Cross(n, rel) * (0.02f * v * area / MathF.Max(1f, b.Mass)); m.AngularVelocity = (m.AngularVelocity + torque * dt) * (1f - 0.25f * dt); if (m.AngularVelocity.Length > 12f) m.AngularVelocity *= 12f / m.AngularVelocity.Length;
            m.Position += m.Velocity * dt; m.Rotation = (Turn(m.AngularVelocity * dt) * m.Rotation).Normalized; Vec3 x = m.Rotation.Right * h.X, y = m.Rotation.Up * h.Y, z = m.Rotation.Forward * h.Z; float low = m.Position.Y - MathF.Abs(x.Y) - MathF.Abs(y.Y) - MathF.Abs(z.Y);
            if (low < 0f)
            {
                m.Position.Y -= low; if (m.Velocity.Y < 0f) m.Velocity.Y *= -0.2f; m.Velocity.X *= 0.9f; m.Velocity.Z *= 0.9f; m.AngularVelocity *= 0.9f; Vec3 up = n.Y >= 0f ? n : n * -1f; Vec3 lay = Vec3.Cross(up, Vec3.Up); m.Rotation = (Turn(lay * MathF.Min(1f, 6f * dt)) * m.Rotation).Normalized;
                if (up.Y > 0.998f && m.Velocity.Flat.Length < 4f) { b.Resting = true; b.RestTime = time; m.Velocity = Vec3.Zero; m.AngularVelocity = Vec3.Zero; m.Position.Y = h.Z; }
            }
            _all[i] = b;
        }
    }
}
