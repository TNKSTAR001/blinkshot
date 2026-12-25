using UnityEngine;

namespace PrairieStatic.Runner.Ui
{
    /// <summary>Places canvases in front of a camera and converts between screen and world for them.</summary>
    internal static class CameraSpace
    {
        /// <summary>Fills the camera's view with the canvas at the given distance.</summary>
        public static void Drive(Canvas canvas, Camera camera, float plane, float scale)
        {
            float pxW = camera.pixelWidth, pxH = camera.pixelHeight; if (pxH <= 0f) return; float height = camera.orthographic ? camera.orthographicSize * 2f : 2f * plane * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad), unit = height / pxH * scale;
            canvas.rt.Drive(camera.transform.position + camera.transform.forward * plane, new Vector2(pxW, pxH) / scale, unit); Quaternion q = camera.transform.rotation; if (canvas.rt.rotation != q) canvas.rt.rotation = q;
        }
        public static Ray Ray(Camera camera, Vector2 screen) => camera.ScreenPointToRay(screen);
        public static Vector2 ToScreen(Camera camera, Vector3 world) => camera.WorldToScreenPoint(world);
    }
}
