using UnityEngine;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.Actors
{
    public struct Footing { public float Height, Wetness, Water; public Vector3 Normal; public SurfaceType Surface; public EntityRef Owner; }

    /// <summary>What feet stand on: the simulation's own collision world, so that a picture never shows a foot in a step the body stands on. Without a world, a flat floor.</summary>
    public sealed class PersonGround
    {
        readonly ICollisionWorld _world; readonly float _floor; readonly SurfaceType _surface;
        public PersonGround(ICollisionWorld world) { _world = world; }
        public PersonGround(float floor, SurfaceType surface) { _floor = floor; _surface = surface; }

        /// <summary>The surface a foot at x, z would find when the body stands at height near. False over a drop.</summary>
        public bool Probe(float x, float z, float near, out Footing f, float rise = 0.55f, float drop = 0.75f)
        {
            if (_world == null) { f = new Footing { Height = _floor, Normal = Vector3.up, Surface = _surface }; return true; }
            if (_world.ProbeGround(new Vec3(x, near, z), rise, drop, out GroundHit h)) { f = new Footing { Height = h.Height, Normal = new Vector3(h.Normal.X, h.Normal.Y, h.Normal.Z), Surface = h.Surface, Wetness = h.Wetness, Water = h.WaterDepth, Owner = h.Owner }; return true; }
            f = new Footing { Height = near, Normal = Vector3.up }; return false;
        }
    }
}
