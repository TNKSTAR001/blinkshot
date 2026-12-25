using UnityEngine;

namespace PrairieStatic.Game.Effects
{
    /// <summary>The camera as a few numbers, so thousands of culling tests need no engine calls.</summary>
    public struct ParticleView
    {
        public Vector3 Eye, Forward, Right, Up; public float TanX, TanY, SecX, SecY;
        /// <summary>Pixels per metre at one metre distance, and pixels on the screen.</summary>
        public float Focal, Pixels;

        public static ParticleView From(Vector3 eye, Quaternion rotation, float verticalFovDeg, float width, float height)
        {
            float ty = Mathf.Tan(verticalFovDeg * 0.5f * Mathf.Deg2Rad), tx = ty * width / Mathf.Max(1f, height);
            return new ParticleView
            {
                Eye = eye, Forward = rotation * Vector3.forward, Right = rotation * Vector3.right, Up = rotation * Vector3.up, TanX = tx, TanY = ty, SecX = Mathf.Sqrt(1f + tx * tx), SecY = Mathf.Sqrt(1f + ty * ty), Focal = 0.5f * height / ty, Pixels = width * height
            };
        }

        /// <summary>Distance along the view, or a negative number when a ball there cannot be seen.</summary>
        public float Depth(in Vector3 p, float radius)
        {
            float x = p.x - Eye.x, y = p.y - Eye.y, z = p.z - Eye.z, d = x * Forward.x + y * Forward.y + z * Forward.z; if (d < 0.2f) return -1f;
            float a = x * Right.x + y * Right.y + z * Right.z; if (a < 0f) a = -a; if (a > d * TanX + radius * SecX) return -1f;
            float b = x * Up.x + y * Up.y + z * Up.z; if (b < 0f) b = -b; return b > d * TanY + radius * SecY ? -1f : d;
        }
    }
}
