using PrairieStatic.Game.Platform;

namespace PrairieStatic.Game.Ui
{
    /// <summary>What a press sounds and feels like. Clips are under Resources/Audio; a missing one stays silent.</summary>
    public sealed class Feel
    {
        public const string Press = "ui_press", Tick = "ui_tick", Open = "ui_sheet_open", Close = "ui_sheet_close", Refuse = "ui_refuse", Send = "ui_radio_send", Shutter = "camera_shutter", Pencil = "ui_pencil", Attention = "ui_attention";
        readonly GameContext _g;
        public Feel(GameContext g) { _g = g; }

        public void Sound(string clip, float gain = 1f) => (_g.Sound ?? SilentSound.Instance).PlayUi(clip, gain);
        public void Buzz(HapticKind kind, float strength = 1f, float seconds = 0f)
        {
            IHaptics h = PlatformServices.Haptics; float s = strength * _g.Settings.Haptics; if (h != null && h.Available && s > 0.01f) h.Play(kind, s, seconds);
        }
        public void Pressed() { Buzz(HapticKind.Tick, 0.6f); Sound(Press, 0.7f); }
        public void Detent() { Buzz(HapticKind.Tick, 0.35f); Sound(Tick, 0.4f); }
        public void Refused() { Buzz(HapticKind.Heavy, 0.4f); Sound(Refuse); }
    }
}
