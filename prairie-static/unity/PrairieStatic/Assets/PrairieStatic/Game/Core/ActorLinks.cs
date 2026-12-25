using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>
    /// The vehicles as they stand on screen, for views that attach something to them: water on a windshield, spray behind a wheel, smoke from a hood.
    /// Provided by the vehicles view. It runs before the camera, so in every later view the poses are already this frame's.
    /// </summary>
    public interface IVehicleModels
    {
        /// <summary>The placed model with its nodes, or null when this vehicle is not drawn.</summary>
        ModelInstance Of(int vehicleId);
        /// <summary>The glass of one window (Windshield, RearGlass, GlassFL ...), or null when it is gone or not modelled. Its UVs are metres on the pane, v up.</summary>
        Renderer Pane(int vehicleId, VehiclePart part);
    }

    /// <summary>The people as they stand on screen, for views that need a hand or a head: a breath, a wet sleeve, a lens at the eye.</summary>
    public interface IPeopleModels
    {
        /// <summary>Id 0 is the player, others are residents. Null when the person is not drawn. Bones are found by name.</summary>
        ModelInstance Of(int personId);
    }
}
