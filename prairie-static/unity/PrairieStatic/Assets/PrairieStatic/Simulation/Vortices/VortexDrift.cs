using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Smooth random drift: an Ornstein-Uhlenbeck process seen through a first-order lag. The plain process has the right
    /// correlation time but its velocity is unbounded from one tick to the next, which reads as jitter once it drives a position.
    /// The lag removes that and gives the exact rate of change, so followers can match velocity as well as position.
    /// Starts at zero, so nothing steps when a vortex is born.
    /// </summary>
    [Serializable]
    internal struct VortexDrift
    {
        const float Lag = 0.35f;
        /// <summary>1 / standard deviation of the lagged process, which is sqrt(1 / (1 + Lag)).</summary>
        const float Unit = 1.1619f;

        float _raw, _value, _rate;
        /// <summary>Unit variance once settled.</summary>
        public float Value => _value * Unit;
        /// <summary>Rate of change of Value, 1/s.</summary>
        public float Rate => _rate * Unit;

        public void Step(float dt, float tau, SimRandom rng)
        {
            float k = MathF.Exp(-dt / tau); _raw = _raw * k + MathF.Sqrt(1f - k * k) * rng.Gaussian();
            _rate = (_raw - _value) / (Lag * tau); _value += _rate * dt;
        }
        /// <summary>Puts the process in its settled state at birth, for traits that should not all start from the mean.</summary>
        public void Settle(SimRandom rng) { _raw = rng.Gaussian(); _value = _raw / Unit; _rate = 0f; }

        public void Sync(VortexStateIo io, string key)
        {
            io.Sync(key + ".r", ref _raw); io.Sync(key + ".v", ref _value); io.Sync(key + ".d", ref _rate);
        }
    }
}
