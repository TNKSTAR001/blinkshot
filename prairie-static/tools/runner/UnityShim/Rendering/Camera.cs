using System;
using System.Collections.Generic;
using PrairieStatic.Runner;

namespace UnityEngine
{
    [RequireComponent(typeof(Transform))]
    public sealed class Camera : Behaviour
    {
        public delegate void CameraCallback(Camera cam);
        public static CameraCallback onPreCull, onPreRender, onPostRender;
        internal static readonly List<Camera> Live = new List<Camera>();

        float near = 0.3f, far = 1000f, fov = 60f, orthoSize = 5f, customAspect; bool ortho; Matrix4x4 customProjection, customView; bool hasProjection, hasView, hasAspect; Rect view = new Rect(0f, 0f, 1f, 1f);
        /// <summary>View-projection of the previous frame this camera rendered, for reprojection.</summary>
        internal Matrix4x4 lastViewProjection = Matrix4x4.identity; internal bool hasLast;

        internal override void OnLive() => Live.Add(this);
        internal override void OnNotLive() => Live.Remove(this);

        public float nearClipPlane { get => near; set => near = ortho ? value : Mathf.Max(0.0001f, value); }
        public float farClipPlane { get => far; set => far = value; }
        /// <summary>Vertical angle in degrees.</summary>
        public float fieldOfView { get => fov; set => fov = Mathf.Clamp(value, 1e-5f, 179f); }
        public bool orthographic { get => ortho; set => ortho = value; }
        public float orthographicSize { get => orthoSize; set => orthoSize = value; }
        public float aspect { get => hasAspect ? customAspect : (float)pixelWidth / Mathf.Max(1, pixelHeight); set { customAspect = value; hasAspect = true; } }
        public void ResetAspect() => hasAspect = false;
        public float depth { get; set; }
        public int cullingMask { get; set; } = -1;
        public Color backgroundColor { get; set; } = new Color(0.19215687f, 0.3019608f, 0.4745098f, 0f);
        public CameraClearFlags clearFlags { get; set; } = CameraClearFlags.Skybox;
        public DepthTextureMode depthTextureMode { get; set; }
        public RenderTexture targetTexture { get; set; }
        public RenderTexture activeTexture => targetTexture;
        public bool allowHDR { get; set; } = true;
        public bool allowMSAA { get; set; } = true;
        public bool allowDynamicResolution { get; set; } = true;
        public bool useOcclusionCulling { get; set; }
        /// <summary>Per-layer draw distance; 0 uses the far plane.</summary>
        public float[] layerCullDistances { get => (float[])layerDistances.Clone(); set { if (value == null || value.Length != 32) throw new ArgumentException("Array needs to contain exactly 32 floats for layerCullDistances."); layerDistances = (float[])value.Clone(); } }
        internal float[] layerDistances = new float[32];
        public bool layerCullSpherical { get; set; }

        public Rect rect { get => view; set => view = value; }
        int TargetWidth => targetTexture ? targetTexture.width : Screen.width; int TargetHeight => targetTexture ? targetTexture.height : Screen.height;
        public Rect pixelRect
        {
            get { int w = TargetWidth, h = TargetHeight; float x0 = Mathf.Round(Mathf.Clamp01(view.xMin) * w), y0 = Mathf.Round(Mathf.Clamp01(view.yMin) * h); return new Rect(x0, y0, Mathf.Round(Mathf.Clamp01(view.xMax) * w) - x0, Mathf.Round(Mathf.Clamp01(view.yMax) * h) - y0); }
            set { float w = TargetWidth, h = TargetHeight; view = new Rect(value.x / w, value.y / h, value.width / w, value.height / h); }
        }
        public int pixelWidth => (int)pixelRect.width;
        public int pixelHeight => (int)pixelRect.height;
        public int scaledPixelWidth => GraphicsBackend.Current?.ScaledSize(pixelWidth) ?? pixelWidth;
        public int scaledPixelHeight => GraphicsBackend.Current?.ScaledSize(pixelHeight) ?? pixelHeight;

        /// <summary>World to camera space, where the camera looks along -z as in OpenGL.</summary>
        public Matrix4x4 worldToCameraMatrix
        {
            get
            {
                if (hasView) return customView; Matrix4x4 m = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one).inverse; m.m20 = -m.m20; m.m21 = -m.m21; m.m22 = -m.m22; m.m23 = -m.m23; return m;
            }
            set { customView = value; hasView = true; }
        }
        public void ResetWorldToCameraMatrix() => hasView = false;
        public Matrix4x4 cameraToWorldMatrix => worldToCameraMatrix.inverse;
        /// <summary>OpenGL convention: depth -1 at the near plane to 1 at the far plane. The pipeline converts it to reversed 0..1.</summary>
        public Matrix4x4 projectionMatrix
        {
            get { if (hasProjection) return customProjection; if (!ortho) return Matrix4x4.Perspective(fov, aspect, near, far); float h = orthoSize, w = h * aspect; return Matrix4x4.Ortho(-w, w, -h, h, near, far); }
            set { customProjection = value; hasProjection = true; }
        }
        public void ResetProjectionMatrix() => hasProjection = false;
        Matrix4x4 unjittered; bool hasUnjittered;
        public Matrix4x4 nonJitteredProjectionMatrix { get => hasUnjittered ? unjittered : projectionMatrix; set { unjittered = value; hasUnjittered = true; } }
        public bool useJitteredProjectionMatrixForTransparentRendering { get; set; } = true;
        public Matrix4x4 previousViewProjectionMatrix => hasLast ? lastViewProjection : nonJitteredProjectionMatrix * worldToCameraMatrix;
        public Matrix4x4 cullingMatrix { get => projectionMatrix * worldToCameraMatrix; set => throw new NotSupportedException("The runner does not take a separate culling matrix."); }
        /// <summary>World units per second, from the last two updates of this object.</summary>
        public Vector3 velocity => Vector3.zero;

        public static Camera main { get { foreach (var c in Live) if (c.CompareTag("MainCamera")) return c; return null; } }
        public static Camera current { get; internal set; }
        public static int allCamerasCount => Live.Count;
        public static Camera[] allCameras => Live.ToArray();
        public static int GetAllCameras(Camera[] cameras) { for (int i = 0; i < Live.Count; i++) cameras[i] = Live[i]; return Live.Count; }

        public void Render() => (GraphicsBackend.Current ?? throw new InvalidOperationException("Camera.Render needs a graphics backend.")).RenderCamera(this);
        public void Reset() { hasProjection = hasView = hasAspect = hasUnjittered = false; near = 0.3f; far = 1000f; fov = 60f; ortho = false; view = new Rect(0f, 0f, 1f, 1f); }

        // ---- spaces: viewport 0..1 from the bottom left, screen in pixels of the target, z always distance in front of the camera

        public Vector3 WorldToViewportPoint(Vector3 position)
        {
            Matrix4x4 v = worldToCameraMatrix; Vector3 c = v.MultiplyPoint3x4(position); Vector4 p = projectionMatrix * new Vector4(c.x, c.y, c.z, 1f); if (Mathf.Abs(p.w) < 1e-12f) return Vector3.zero;
            return new Vector3(p.x / p.w * 0.5f + 0.5f, p.y / p.w * 0.5f + 0.5f, -c.z);
        }
        public Vector3 ViewportToWorldPoint(Vector3 position)
        {
            // Unproject the pixel at the depth that belongs to the wanted distance.
            Matrix4x4 proj = projectionMatrix; Vector4 at = proj * new Vector4(0f, 0f, -position.z, 1f); float w = at.w; var clip = new Vector4((position.x * 2f - 1f) * w, (position.y * 2f - 1f) * w, at.z, w);
            Vector4 cam = proj.inverse * clip; return cameraToWorldMatrix.MultiplyPoint3x4(new Vector3(cam.x / cam.w, cam.y / cam.w, cam.z / cam.w));
        }
        public Vector3 ViewportToScreenPoint(Vector3 position) { Rect r = pixelRect; return new Vector3(r.x + position.x * r.width, r.y + position.y * r.height, position.z); }
        public Vector3 ScreenToViewportPoint(Vector3 position) { Rect r = pixelRect; return new Vector3((position.x - r.x) / r.width, (position.y - r.y) / r.height, position.z); }
        public Vector3 WorldToScreenPoint(Vector3 position) => ViewportToScreenPoint(WorldToViewportPoint(position));
        public Vector3 ScreenToWorldPoint(Vector3 position) => ViewportToWorldPoint(ScreenToViewportPoint(position));
        /// <summary>Starts on the near plane.</summary>
        public Ray ViewportPointToRay(Vector3 pos)
        {
            Vector3 a = ViewportToWorldPoint(new Vector3(pos.x, pos.y, near)), b = ViewportToWorldPoint(new Vector3(pos.x, pos.y, Mathf.Max(near * 2f, near + 1f))); return new Ray(a, b - a);
        }
        public Ray ScreenPointToRay(Vector3 pos) => ViewportPointToRay(ScreenToViewportPoint(pos));
        /// <summary>Corners at a distance in camera space, in the order bottom left, top left, top right, bottom right.</summary>
        public void CalculateFrustumCorners(Rect viewport, float z, MonoOrStereoscopicEye eye, Vector3[] outCorners)
        {
            Matrix4x4 inverse = projectionMatrix.inverse; Vector4 at = projectionMatrix * new Vector4(0f, 0f, -z, 1f); Vector2[] uv = { new Vector2(viewport.xMin, viewport.yMin), new Vector2(viewport.xMin, viewport.yMax), new Vector2(viewport.xMax, viewport.yMax), new Vector2(viewport.xMax, viewport.yMin) };
            for (int i = 0; i < 4; i++) { Vector4 c = inverse * new Vector4((uv[i].x * 2f - 1f) * at.w, (uv[i].y * 2f - 1f) * at.w, at.z, at.w); outCorners[i] = new Vector3(c.x / c.w, c.y / c.w, -c.z / c.w); }
        }
        public enum MonoOrStereoscopicEye { Left = 0, Right = 1, Mono = 2 }
        public static float HorizontalToVerticalFieldOfView(float horizontalFieldOfView, float aspectRatio) => 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(horizontalFieldOfView * Mathf.Deg2Rad * 0.5f) / aspectRatio);
        public static float VerticalToHorizontalFieldOfView(float verticalFieldOfView, float aspectRatio) => 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(verticalFieldOfView * Mathf.Deg2Rad * 0.5f) * aspectRatio);
        public static float FocalLengthToFieldOfView(float focalLength, float sensorSize) => 2f * Mathf.Rad2Deg * Mathf.Atan(sensorSize * 0.5f / focalLength);
        public static float FieldOfViewToFocalLength(float fieldOfView, float sensorSize) => sensorSize * 0.5f / Mathf.Tan(fieldOfView * Mathf.Deg2Rad * 0.5f);

        public void CopyFrom(Camera other)
        {
            near = other.near; far = other.far; fov = other.fov; ortho = other.ortho; orthoSize = other.orthoSize; customAspect = other.customAspect; hasAspect = other.hasAspect; customProjection = other.customProjection; hasProjection = other.hasProjection; customView = other.customView; hasView = other.hasView; view = other.view;
            depth = other.depth; cullingMask = other.cullingMask; backgroundColor = other.backgroundColor; clearFlags = other.clearFlags; targetTexture = other.targetTexture; layerDistances = (float[])other.layerDistances.Clone(); allowDynamicResolution = other.allowDynamicResolution; transform.SetPositionAndRotation(other.transform.position, other.transform.rotation);
        }
        internal override void CopyTo(Component target, Cloner.Map map) { var c = (Camera)target; Vector3 p = c.transform.position; Quaternion r = c.transform.rotation; c.CopyFrom(this); c.transform.SetPositionAndRotation(p, r); }
    }

    /// <summary>One directional light is the main light: the brightest live one. Other types are ignored by the pipeline; the game has its own small-light system.</summary>
    [RequireComponent(typeof(Transform))]
    public sealed class Light : Behaviour
    {
        internal static readonly List<Light> Live = new List<Light>();
        internal override void OnLive() => Live.Add(this);
        internal override void OnNotLive() => Live.Remove(this);
        public LightType type { get; set; } = LightType.Point;
        /// <summary>sRGB, multiplied by intensity after conversion to linear.</summary>
        public Color color { get; set; } = Color.white;
        public float intensity { get; set; } = 1f;
        public float bounceIntensity { get; set; } = 1f;
        public float range { get; set; } = 10f;
        public float spotAngle { get; set; } = 30f;
        public float innerSpotAngle { get; set; } = 21.80208f;
        public LightShadows shadows { get; set; }
        public float shadowStrength { get; set; } = 1f;
        /// <summary>Depth bias in shadow texels, and offset along the normal in shadow texels.</summary>
        public float shadowBias { get; set; } = 0.05f;
        public float shadowNormalBias { get; set; } = 0.4f;
        public float shadowNearPlane { get; set; } = 0.2f;
        public int cullingMask { get; set; } = -1;
        public int renderingLayerMask { get; set; } = 1;
        internal override void CopyTo(Component target, Cloner.Map map)
        {
            var l = (Light)target; l.type = type; l.color = color; l.intensity = intensity; l.range = range; l.spotAngle = spotAngle; l.innerSpotAngle = innerSpotAngle; l.shadows = shadows; l.shadowStrength = shadowStrength; l.shadowBias = shadowBias; l.shadowNormalBias = shadowNormalBias; l.cullingMask = cullingMask;
        }
    }
}
