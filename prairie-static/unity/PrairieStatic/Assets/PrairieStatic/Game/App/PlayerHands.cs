using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>
    /// What the player holds and presses, as the next tick's command. Held controls repeat every tick; one-shot actions go out one per tick in the order they were
    /// pressed, so opening a door and getting in never land in the same tick.
    /// </summary>
    public sealed class PlayerHands : ICommandSource
    {
        readonly GameContext _g;
        public PlayerHands(GameContext g) { _g = g; }

        public void Next(out PlayerCommand c)
        {
            ControlState s = _g.Controls; ViewState v = _g.View; c = default;
            c.Move = new Vec2(Signed(s.Move.x), Signed(s.Move.y)); c.ViewYaw = Finite(v.Yaw); c.ViewPitch = Finite(v.Pitch); c.Sprint = s.Sprint; c.Crouch = s.Crouch; c.Brace = s.Brace;
            c.Drive = new VehicleControls
            {
                Steer = Signed(s.Steer), Throttle = Positive(s.Throttle), Brake = Positive(s.Brake), Handbrake = Positive(s.Handbrake), Gear = s.Gear, Drive = s.Drive, Wipers = s.Wipers, Signal = s.Signal,
                Ignition = s.Ignition, Headlights = s.Headlights, HighBeams = s.HighBeams, Defrost = s.Defrost, Horn = s.Horn, LightBar = s.LightBar, Assist = _g.Settings.AssistedDriving
            };
            // A gear chosen by hand is a press, not a position of the lever: one tick, one gear. The box stays in manual until Drive is asked for.
            if (s.Gear == GearRequest.ManualUp || s.Gear == GearRequest.ManualDown) s.Gear = GearRequest.Automatic;
            c.Photo = v.Photo; c.PhotoAspect = _g.Camera != null ? _g.Camera.aspect : 16f / 9f;
            if (!s.TryTakeAction(out ActionRequest a)) return;
            c.Action = a.Action; c.ActionArg = a.Arg; c.Report = a.Report; if (a.Photo.FocalLength > 0f) c.Photo = a.Photo; if (a.PhotoAspect > 0.1f) c.PhotoAspect = a.PhotoAspect;
        }

        static float Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;
        static float Signed(float v) => Mathf.Clamp(Finite(v), -1f, 1f);
        static float Positive(float v) => Mathf.Clamp01(Finite(v));
    }

    /// <summary>Nobody at the wheel: a parked truck behind the title page and a player who stands where the chase left them.</summary>
    public sealed class IdleHands : ICommandSource
    {
        public static readonly IdleHands Instance = new IdleHands();
        public void Next(out PlayerCommand c) { c = default; c.Drive.Gear = GearRequest.Park; c.Drive.Handbrake = 1f; c.Drive.Assist = true; }
    }
}
