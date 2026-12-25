using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>The three lights the character page offers.</summary>
    public enum StageLight : byte { Daylight, StormLight, Headlamps }

    /// <summary>
    /// A small lit set, away from the district, that shows one person or vehicle on a page. Implemented by the actors; the interface only places the picture.
    /// Works with or without a running session.
    /// </summary>
    public interface IStage
    {
        /// <summary>Live picture with alpha, or null while nothing is shown. Size follows Resize.</summary>
        RenderTexture Picture { get; }
        void ShowPerson(string characterId, string outfitId, StageLight light);
        void ShowVehicle(string model, string livery, StageLight light);
        /// <summary>Turns the subject, radians, and moves the camera between full figure (0) and face (1).</summary>
        void Pose(float yaw, float closeness);
        void Resize(int width, int height);
        void Hide();
    }
}
