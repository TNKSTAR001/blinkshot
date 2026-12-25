using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>
    /// What lies on the outside: water, dust, mud. The state says how much; the mesh says where, because dirt and water follow its vertex colours up from the sills and into the seams. Dust and mud come straight
    /// from the state. Wetness follows the rain at the vehicle with the slowness of a drying car, and starts from the water the state reports on the glass, so a loaded truck is not dry in a downpour.
    /// </summary>
    internal sealed class VehicleSurface
    {
        static readonly int WetId = Shader.PropertyToID("_Wetness"), DustId = Shader.PropertyToID("_Dust"), MudId = Shader.PropertyToID("_Mud"), PoolId = Shader.PropertyToID("_Pool");
        public float Wetness, Dust, Mud; readonly List<Material> _list = new List<Material>(); readonly float _old; float _sentWet = -1f, _sentDust = -1f, _sentMud = -1f, _rain, _look; bool _started;

        public VehicleSurface(VehicleRig rig) { _old = VehicleLivery.OldDust(rig.State.Livery); }

        /// <summary>Takes the materials that carry weather, once all parts have been given theirs.</summary>
        public void Collect(VehicleMaterials m) { _list.Clear(); foreach (Material x in m.All) if (m.Weathers(x)) _list.Add(x); _sentWet = _sentDust = _sentMud = -1f; }

        public void Frame(VehicleRig rig, GameContext g, in FrameInfo f)
        {
            VehicleState s = rig.State; SimContext sim = g.Sim; _look -= f.SimDt;
            if (_look <= 0f && sim.Weather != null)
            {
                _look = 0.4f + rig.Hash(5) * 0.2f; Vec3 at = s.Body.Position + new Vec3(0f, 1.6f, 0f); _rain = sim.SampleAt(at).RainRate; if (_rain > 0.05f && sim.Structures != null && sim.Structures.IsSheltered(at, out _, out _)) _rain = 0f;
            }
            float wet = _rain > 0.1f ? Mathf.Clamp01(0.30f + _rain / 22f) : 0f; wet = Mathf.Max(wet, s.GlassWater * 0.9f); if (!_started || rig.Motion.Jumped) { _started = true; Wetness = wet; }
            Wetness = wet > Wetness ? Mathf.MoveTowards(Wetness, wet, f.SimDt * (0.02f + _rain * 0.012f)) : Mathf.MoveTowards(Wetness, wet, f.SimDt * (0.0035f + 0.0006f * rig.Motion.Wind.magnitude));
            Dust = Mathf.Clamp01((_old + s.GlassDirt * 0.95f) * (1f - 0.85f * Wetness)); Mud = Mathf.Clamp01(s.MudLevel);
            if (Mathf.Abs(Wetness - _sentWet) > 0.006f) { _sentWet = Wetness; float pool = Mathf.Clamp01(Wetness * 1.4f - 0.5f); for (int i = 0; i < _list.Count; i++) { _list[i].SetFloat(WetId, Wetness); _list[i].SetFloat(PoolId, pool); } }
            if (Mathf.Abs(Dust - _sentDust) > 0.006f) { _sentDust = Dust; for (int i = 0; i < _list.Count; i++) _list[i].SetFloat(DustId, Dust); }
            if (Mathf.Abs(Mud - _sentMud) > 0.006f) { _sentMud = Mud; for (int i = 0; i < _list.Count; i++) _list[i].SetFloat(MudId, Mud); }
        }
    }
}
