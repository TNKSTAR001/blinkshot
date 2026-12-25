using UnityEngine;
using UnityEngine.InputSystem;

namespace PrairieStatic.Game.Urp
{
    /// <summary>
    /// How far the phone is turned like a steering wheel. Uses the fused gravity vector where the phone offers one, then its attitude, then the
    /// plain accelerometer. Runs only while the value is being read, because motion sensors cost battery.
    /// </summary>
    sealed class TiltSensor
    {
        const float SleepAfterSeconds = 2f, SamplesPerSecond = 60f;
        /// <summary>Below this share of gravity in the plane of the screen the phone is lying flat and its roll means nothing.</summary>
        const float FlatLimit = 0.2f;

        Sensor _running; float _roll, _lastRead = float.NegativeInfinity;

        public static bool Present => Best() != null;
        /// <summary>Radians, 0 level, positive with the right-hand side down.</summary>
        public float Roll { get { _lastRead = Time.realtimeSinceStartup; return _roll; } }

        static Sensor Best() => GravitySensor.current != null ? GravitySensor.current : AttitudeSensor.current != null ? AttitudeSensor.current : (Sensor)Accelerometer.current;

        public void Update()
        {
            if (Time.realtimeSinceStartup - _lastRead > SleepAfterSeconds) { Off(); return; }
            Sensor best = Best(); if (best != _running) { Off(); _running = best; if (best == null) return; InputSystem.EnableDevice(best); best.samplingFrequency = SamplesPerSecond; }
            if (best == null || !best.wasUpdatedThisFrame) return;
            Vector3 down = Down(best); if (new Vector2(down.x, down.y).magnitude < FlatLimit * down.magnitude || down == Vector3.zero) return;
            // The Input System already turns the axes to match the screen, so x is right and y is up as the player sees them.
            float roll = Mathf.Atan2(down.x, -down.y), blend = best is Accelerometer ? 0.25f : 0.6f; // the accelerometer also feels every bump of the hand
            _roll = Mathf.LerpAngle(_roll * Mathf.Rad2Deg, roll * Mathf.Rad2Deg, blend) * Mathf.Deg2Rad; _roll = Mathf.DeltaAngle(0f, _roll * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        }

        static Vector3 Down(Sensor sensor) => sensor switch
        {
            GravitySensor g => g.gravity.ReadValue(),
            AttitudeSensor a => Quaternion.Inverse(a.attitude.ReadValue()) * Vector3.back, // the attitude turns device axes into east, north, up
            Accelerometer m => m.acceleration.ReadValue(),
            _ => Vector3.zero
        };

        public void Off() { if (_running != null && _running.added) InputSystem.DisableDevice(_running); _running = null; }
    }
}
