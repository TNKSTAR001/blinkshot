using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>A number that travels to its target and stops: quick start, soft landing, no bounce. With reduced motion it simply arrives.</summary>
    public struct Glide
    {
        float _from, _t, _seconds; public float Value, Target;
        public Glide(float value) { _from = Value = Target = value; _t = _seconds = 0f; }
        public bool Moving => Value != Target;
        public void To(float target, float seconds) { if (target == Target) return; _from = Value; Target = target; _t = 0f; _seconds = seconds; }
        public void Jump(float value) { _from = Value = Target = value; }
        /// <summary>Advances by real time. True while the value changed.</summary>
        public bool Step(float dt, bool still)
        {
            if (Value == Target) return false; _t += dt; if (still || _seconds <= 0f || _t >= _seconds) { Value = Target; return true; }
            float u = 1f - _t / _seconds; Value = Target + (_from - Target) * u * u * u; return true;
        }
    }
}
