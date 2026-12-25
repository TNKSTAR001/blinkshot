using UnityEngine.EventSystems;

namespace UnityEngine.UI
{
    /// <summary>Chooses how many screen pixels one canvas unit covers.</summary>
    [RequireComponent(typeof(Canvas)), DisallowMultipleComponent]
    public class CanvasScaler : UIBehaviour
    {
        public enum ScaleMode { ConstantPixelSize = 0, ScaleWithScreenSize = 1, ConstantPhysicalSize = 2 }
        public enum ScreenMatchMode { MatchWidthOrHeight = 0, Expand = 1, Shrink = 2 }
        public enum Unit { Centimeters = 0, Millimeters = 1, Inches = 2, Points = 3, Picas = 4 }

        [SerializeField] ScaleMode m_UiScaleMode; [SerializeField] protected float m_ReferencePixelsPerUnit = 100f, m_ScaleFactor = 1f; [SerializeField] protected Vector2 m_ReferenceResolution = new Vector2(800f, 600f); [SerializeField] protected ScreenMatchMode m_ScreenMatchMode; [SerializeField] protected float m_MatchWidthOrHeight;
        [SerializeField] protected Unit m_PhysicalUnit = Unit.Points; [SerializeField] protected float m_FallbackScreenDPI = 96f, m_DefaultSpriteDPI = 96f, m_DynamicPixelsPerUnit = 1f; protected bool m_PresetInfoIsWorld; Canvas target;
        protected CanvasScaler() { }
        public ScaleMode uiScaleMode { get => m_UiScaleMode; set => m_UiScaleMode = value; }
        public float referencePixelsPerUnit { get => m_ReferencePixelsPerUnit; set => m_ReferencePixelsPerUnit = value; }
        public float scaleFactor { get => m_ScaleFactor; set => m_ScaleFactor = Mathf.Max(0.01f, value); }
        /// <summary>The screen size the interface was laid out for.</summary>
        public Vector2 referenceResolution { get => m_ReferenceResolution; set { m_ReferenceResolution = value; if (Mathf.Abs(value.x) < 1e-5f) m_ReferenceResolution.x = 1e-5f; if (Mathf.Abs(value.y) < 1e-5f) m_ReferenceResolution.y = 1e-5f; } }
        public ScreenMatchMode screenMatchMode { get => m_ScreenMatchMode; set => m_ScreenMatchMode = value; }
        /// <summary>0 follows the width, 1 the height, in between blends the two scales geometrically.</summary>
        public float matchWidthOrHeight { get => m_MatchWidthOrHeight; set => m_MatchWidthOrHeight = value; }
        public Unit physicalUnit { get => m_PhysicalUnit; set => m_PhysicalUnit = value; }
        public float fallbackScreenDPI { get => m_FallbackScreenDPI; set => m_FallbackScreenDPI = value; }
        public float defaultSpriteDPI { get => m_DefaultSpriteDPI; set => m_DefaultSpriteDPI = Mathf.Max(1f, value); }
        public float dynamicPixelsPerUnit { get => m_DynamicPixelsPerUnit; set => m_DynamicPixelsPerUnit = value; }

        protected override void OnEnable() { base.OnEnable(); target = GetComponent<Canvas>(); Handle(); }
        protected override void OnDisable() { SetScaleFactor(1f); SetReferencePixelsPerUnit(100f); base.OnDisable(); }
        protected virtual void Update() => Handle();
        protected virtual void Handle()
        {
            if (!target || !target.isRootCanvas) return; if (target.renderMode == RenderMode.WorldSpace) { HandleWorldCanvas(); return; }
            if (m_UiScaleMode == ScaleMode.ConstantPixelSize) HandleConstantPixelSize(); else if (m_UiScaleMode == ScaleMode.ScaleWithScreenSize) HandleScaleWithScreenSize(); else HandleConstantPhysicalSize();
        }
        protected virtual void HandleWorldCanvas() { SetScaleFactor(m_DynamicPixelsPerUnit); SetReferencePixelsPerUnit(m_ReferencePixelsPerUnit); }
        protected virtual void HandleConstantPixelSize() { SetScaleFactor(m_ScaleFactor); SetReferencePixelsPerUnit(m_ReferencePixelsPerUnit); }
        protected virtual void HandleScaleWithScreenSize()
        {
            Vector2 screen = target.renderingDisplaySize; float x = screen.x / m_ReferenceResolution.x, y = screen.y / m_ReferenceResolution.y;
            float s = m_ScreenMatchMode == ScreenMatchMode.Expand ? Mathf.Min(x, y) : m_ScreenMatchMode == ScreenMatchMode.Shrink ? Mathf.Max(x, y) : Mathf.Pow(x, 1f - Mathf.Clamp01(m_MatchWidthOrHeight)) * Mathf.Pow(y, Mathf.Clamp01(m_MatchWidthOrHeight));
            SetScaleFactor(s); SetReferencePixelsPerUnit(m_ReferencePixelsPerUnit);
        }
        protected virtual void HandleConstantPhysicalSize()
        {
            float dpi = Screen.dpi > 0f ? Screen.dpi : m_FallbackScreenDPI, perInch = m_PhysicalUnit == Unit.Centimeters ? 2.54f : m_PhysicalUnit == Unit.Millimeters ? 25.4f : m_PhysicalUnit == Unit.Inches ? 1f : m_PhysicalUnit == Unit.Points ? 72f : 6f;
            SetScaleFactor(dpi / perInch); SetReferencePixelsPerUnit(m_ReferencePixelsPerUnit * perInch / m_DefaultSpriteDPI);
        }
        protected void SetScaleFactor(float scaleFactor) { if (target) target.scaleFactor = scaleFactor; }
        protected void SetReferencePixelsPerUnit(float referencePixelsPerUnit) { if (target) target.referencePixelsPerUnit = referencePixelsPerUnit; }
    }
}
