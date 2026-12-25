using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>Where the listener is and what stands around the ears this frame.</summary>
    internal struct Ears
    {
        public Vector3 Position; public Quaternion Inverse; /** Metres above the ground. */ public float Height;
        /// <summary>Air motion at the ear, m/s.</summary>
        public Vector3 Wind;
        /// <summary>How open the cab is, 1 when not in one; how open the building is, 1 outdoors.</summary>
        public float Cab, Room;
        /// <summary>The structure the ears are in, -1 outdoors.</summary>
        public int Structure;
        public static Ears Default => new Ears { Inverse = Quaternion.identity, Height = 1.7f, Cab = 1f, Room = 1f, Structure = -1 };
    }
}
