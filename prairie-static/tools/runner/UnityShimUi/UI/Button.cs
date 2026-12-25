using System;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace UnityEngine.UI
{
    public class Button : Selectable, IPointerClickHandler, ISubmitHandler
    {
        [Serializable] public class ButtonClickedEvent : UnityEvent { }
        float flash = -1f; ButtonClickedEvent clicked = new ButtonClickedEvent();
        protected Button() { }
        public ButtonClickedEvent onClick { get => clicked; set => clicked = value; }
        void Press() { if (IsActive() && IsInteractable()) clicked.Invoke(); }
        public virtual void OnPointerClick(PointerEventData eventData) { if (eventData.button == PointerEventData.InputButton.Left) Press(); }
        /// <summary>Gamepad or keyboard press: clicks and shows the pressed state briefly.</summary>
        public virtual void OnSubmit(BaseEventData eventData) { Press(); if (!IsActive() || !IsInteractable()) return; DoStateTransition(SelectionState.Pressed, false); flash = colors.fadeDuration; }
        void LateUpdate() { if (flash < 0f) return; flash -= Time.unscaledDeltaTime; if (flash < 0f && IsActive()) DoStateTransition(currentSelectionState, false); }
    }

    /// <summary>On or off, optionally one of a group.</summary>
    [RequireComponent(typeof(RectTransform))]
    public class Toggle : Selectable, IPointerClickHandler, ISubmitHandler, ICanvasElement
    {
        public enum ToggleTransition { None = 0, Fade = 1 }
        [Serializable] public class ToggleEvent : UnityEvent<bool> { }
        public ToggleTransition toggleTransition = ToggleTransition.Fade;
        /// <summary>The check mark, faded in and out.</summary>
        public Graphic graphic;
        public ToggleEvent onValueChanged = new ToggleEvent();
        [SerializeField] ToggleGroup m_Group; [SerializeField] bool m_IsOn;
        protected Toggle() { }
        public ToggleGroup group { get => m_Group; set { if (m_Group) m_Group.UnregisterToggle(this); m_Group = value; if (value && IsActive()) { value.RegisterToggle(this); if (m_IsOn) value.NotifyToggleOn(this); } Draw(true); } }
        public bool isOn { get => m_IsOn; set => Set(value, true); }
        public void SetIsOnWithoutNotify(bool value) => Set(value, false);
        void Set(bool value, bool tell)
        {
            if (m_IsOn == value) return; m_IsOn = value;
            if (m_Group && m_Group.isActiveAndEnabled && IsActive() && (m_IsOn || !m_Group.AnyTogglesOn() && !m_Group.allowSwitchOff)) { m_IsOn = true; m_Group.NotifyToggleOn(this, tell); }
            Draw(toggleTransition == ToggleTransition.None); if (tell) onValueChanged.Invoke(m_IsOn);
        }
        void Draw(bool instant) { if (graphic) graphic.CrossFadeAlpha(m_IsOn ? 1f : 0f, instant ? 0f : 0.1f, true); }
        protected override void Start() => Draw(true);
        protected override void OnEnable() { base.OnEnable(); if (m_Group) m_Group.RegisterToggle(this); Draw(true); }
        protected override void OnDisable() { if (m_Group) m_Group.UnregisterToggle(this); base.OnDisable(); }
        public virtual void OnPointerClick(PointerEventData eventData) { if (eventData.button == PointerEventData.InputButton.Left && IsActive() && IsInteractable()) isOn = !isOn; }
        public virtual void OnSubmit(BaseEventData eventData) { if (IsActive() && IsInteractable()) isOn = !isOn; }
        public virtual void Rebuild(CanvasUpdate executing) { }
        public virtual void LayoutComplete() { }
        public virtual void GraphicUpdateComplete() { }
        Transform ICanvasElement.transform => transform;
    }

    /// <summary>At most one member on; exactly one unless switching off is allowed.</summary>
    [DisallowMultipleComponent]
    public class ToggleGroup : UIBehaviour
    {
        [SerializeField] bool m_AllowSwitchOff; protected System.Collections.Generic.List<Toggle> m_Toggles = new System.Collections.Generic.List<Toggle>();
        protected ToggleGroup() { }
        public bool allowSwitchOff { get => m_AllowSwitchOff; set => m_AllowSwitchOff = value; }
        public void NotifyToggleOn(Toggle toggle, bool sendCallback = true) { for (int i = 0; i < m_Toggles.Count; i++) { if (m_Toggles[i] == toggle) continue; if (sendCallback) m_Toggles[i].isOn = false; else m_Toggles[i].SetIsOnWithoutNotify(false); } }
        public void RegisterToggle(Toggle toggle) { if (!m_Toggles.Contains(toggle)) m_Toggles.Add(toggle); }
        public void UnregisterToggle(Toggle toggle) => m_Toggles.Remove(toggle);
        public bool AnyTogglesOn() { for (int i = 0; i < m_Toggles.Count; i++) if (m_Toggles[i].isOn) return true; return false; }
        public System.Collections.Generic.IEnumerable<Toggle> ActiveToggles() { foreach (var t in m_Toggles) if (t.isOn) yield return t; }
        public Toggle GetFirstActiveToggle() { for (int i = 0; i < m_Toggles.Count; i++) if (m_Toggles[i].isOn) return m_Toggles[i]; return null; }
        public void EnsureValidState() { if (!m_AllowSwitchOff && !AnyTogglesOn() && m_Toggles.Count > 0) { m_Toggles[0].isOn = true; NotifyToggleOn(m_Toggles[0]); } }
        public void SetAllTogglesOff(bool sendCallback = true) { bool old = m_AllowSwitchOff; m_AllowSwitchOff = true; for (int i = 0; i < m_Toggles.Count; i++) if (sendCallback) m_Toggles[i].isOn = false; else m_Toggles[i].SetIsOnWithoutNotify(false); m_AllowSwitchOff = old; }
        protected override void Start() { EnsureValidState(); base.Start(); }
    }
}
