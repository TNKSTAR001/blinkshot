using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>Every vehicle of the district: the player's truck, the loaner, the county's and everybody else's. Runs before people and camera, so both find the poses of this frame.</summary>
    public sealed class VehiclesView : IGameView, IVehicleModels
    {
        GameContext _g; readonly List<VehicleRig> _rigs = new List<VehicleRig>(); VehicleRig _coming; int _step;

        public string Name => "Vehicles"; public int Order => -12;

        public IEnumerator<float> Build(GameContext g)
        {
            _g = g; g.VehicleModels = this; IReadOnlyList<VehicleState> all = g.Sim.Vehicles != null ? g.Sim.Vehicles.All : new VehicleState[0]; int n = Mathf.Max(1, all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var r = new VehicleRig(all[i], g); yield return (i + 0.3f) / n; for (int step = 0; r.Finish(g, step); step++) yield return (i + 0.3f + step * 0.06f) / n; _rigs.Add(r);
                while (r.Dents.Work(4f)) yield return (i + 0.8f) / n;                                                                        // a loaded wreck is a wreck from the first picture on
            }
            yield return 1f;
        }

        public void OnEvent(in SimEvent e) { }

        public void Frame(in FrameInfo f)
        {
            SimContext sim = _g.Sim; if (sim.Vehicles == null) return; Match(sim.Vehicles.All); PlayerState p = sim.Player?.State; int own = p != null ? p.Vehicle : -1; bool riding = p != null && (p.Mode == PlayerMode.Driving || p.Mode == PlayerMode.Passenger);
            // The camera that is about to be placed is not known yet; last frame's mode tells whether somebody looks out of the cab.
            bool inside = riding && !_g.View.Override && (_g.View.Active == CameraMode.Cockpit || _g.View.Active == CameraMode.Viewfinder) && _g.View.InsideVehicle; bool worked = false;
            for (int i = 0; i < _rigs.Count; i++)
            {
                VehicleRig r = _rigs[i]; bool mine = r.State.Id == own || own < 0 && i == 0; r.Frame(_g, in f, mine, inside && r.State.Id == own); if (!worked && r.Distance < 400f) worked = r.Dents.Work(0.7f);
            }
        }

        /// <summary>Follows arrivals and departures. A new vehicle is built over a few frames, far away or not.</summary>
        void Match(IReadOnlyList<VehicleState> all)
        {
            for (int i = _rigs.Count - 1; i >= 0; i--) { bool there = false; for (int k = 0; k < all.Count; k++) there |= ReferenceEquals(all[k], _rigs[i].State); if (there) continue; _rigs[i].Destroy(); _rigs.RemoveAt(i); }
            if (_coming != null) { if (_coming.Finish(_g, _step++)) return; _rigs.Add(_coming); _coming = null; return; }
            if (_rigs.Count == all.Count) return; for (int k = 0; k < all.Count; k++) if (Rig(all[k].Id) == null) { _coming = new VehicleRig(all[k], _g); _step = 0; return; }
        }

        internal VehicleRig Rig(int id) { for (int i = 0; i < _rigs.Count; i++) if (_rigs[i].State.Id == id) return _rigs[i]; return null; }
        public ModelInstance Of(int vehicleId) => Rig(vehicleId)?.Model;
        public Renderer Pane(int vehicleId, VehiclePart part) => Rig(vehicleId)?.Panes?.Of(part);

        public void Teardown()
        {
            for (int i = 0; i < _rigs.Count; i++) _rigs[i].Destroy(); _rigs.Clear(); _coming?.Destroy(); _coming = null; if (_g != null && ReferenceEquals(_g.VehicleModels, this)) _g.VehicleModels = null; _g = null;
        }
    }
}
