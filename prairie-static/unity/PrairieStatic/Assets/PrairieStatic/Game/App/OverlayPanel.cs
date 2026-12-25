using System;
using UnityEngine;
#if !PS_NO_CANVAS
using TMPro;
using UnityEngine.UI;
#endif

namespace PrairieStatic.Game.App
{
    /// <summary>A dark strip of monospaced text over everything else. Belongs to nobody's page, so it also works when the interface is the thing being looked into.</summary>
    public sealed class OverlayPanel : IDisposable
    {
#if PS_NO_CANVAS
        public OverlayPanel(Transform parent) { }
        public void Show(bool on) { }
        public void Set(string text) { }
        public void Dispose() { }
#else
        readonly Transform _parent; GameObject _go; TextMeshProUGUI _text; RectTransform _back; bool _failed;
        public OverlayPanel(Transform parent) { _parent = parent; }
        public void Show(bool on) { if (on && _go == null && !_failed) Make(); if (_go != null && _go.activeSelf != on) _go.SetActive(on); }
        public void Set(string text)
        {
            if (_text == null) return; _text.text = text; Vector2 size = _text.GetPreferredValues(text); _back.sizeDelta = new Vector2(size.x + 20f, size.y + 12f);
        }
        public void Dispose() { if (_go != null) UnityEngine.Object.Destroy(_go); _go = null; }

        void Make()
        {
            TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts/FieldbookMono-Regular SDF"); if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts/FieldbookMono-Regular"); if (font == null) { _failed = true; Debug.LogWarning("The developer overlay has no font."); return; }
            _go = new GameObject("Developer overlay", typeof(RectTransform)); _go.transform.SetParent(_parent, false); Canvas canvas = _go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 900;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3; CanvasScaler scaler = _go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = Mathf.Max(1f, Screen.height / 720f);
            var back = new GameObject("Panel", typeof(RectTransform)); back.transform.SetParent(_go.transform, false); Image shade = back.AddComponent<Image>(); shade.color = new Color(0.02f, 0.025f, 0.03f, 0.72f); shade.raycastTarget = false; _back = back.GetComponent<RectTransform>(); Corner(_back, new Vector2(8f, -8f));
            var line = new GameObject("Text", typeof(RectTransform)); line.transform.SetParent(back.transform, false); _text = line.AddComponent<TextMeshProUGUI>(); _text.font = font; _text.fontSize = 11f; _text.color = new Color(0.93f, 0.91f, 0.86f, 1f); _text.raycastTarget = false; _text.textWrappingMode = TextWrappingModes.NoWrap; _text.richText = false; _text.alignment = TextAlignmentOptions.TopLeft;
            RectTransform t = line.GetComponent<RectTransform>(); Corner(t, new Vector2(10f, -6f)); t.sizeDelta = new Vector2(1100f, 600f);
        }
        static void Corner(RectTransform t, Vector2 at) { t.anchorMin = t.anchorMax = t.pivot = new Vector2(0f, 1f); t.anchoredPosition = at; }
#endif
    }
}
