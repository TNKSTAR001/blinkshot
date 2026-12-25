using System;
using System.Diagnostics;

namespace UnityEngine
{
    public class Time
    {
        static double now, unscaledNow, fixedNow, levelStart; static float delta, unscaledDelta, smooth, scale = 1f, fixedStep = 0.02f, maxDelta = 1f / 3f; static int frames, rendered; static bool inFixed;
        static readonly Stopwatch Wall = Stopwatch.StartNew();

        public static float time => (float)(inFixed ? fixedNow : now);
        public static double timeAsDouble => inFixed ? fixedNow : now;
        public static float timeSinceLevelLoad => (float)(now - levelStart);
        public static double timeSinceLevelLoadAsDouble => now - levelStart;
        public static float deltaTime => inFixed ? fixedStep : delta;
        public static float unscaledTime => (float)unscaledNow;
        public static double unscaledTimeAsDouble => unscaledNow;
        public static float unscaledDeltaTime => unscaledDelta;
        public static float smoothDeltaTime => smooth;
        public static float fixedTime => (float)fixedNow;
        public static double fixedTimeAsDouble => fixedNow;
        public static float fixedDeltaTime { get => fixedStep; set => fixedStep = Mathf.Max(0.0001f, value); }
        public static float fixedUnscaledDeltaTime => fixedStep;
        /// <summary>Longest step scripts will see after a stall.</summary>
        public static float maximumDeltaTime { get => maxDelta; set => maxDelta = value; }
        public static float timeScale { get => scale; set => scale = Mathf.Clamp(value, 0f, 100f); }
        public static int frameCount => frames;
        public static int renderedFrameCount => rendered;
        /// <summary>Wall clock since start, also in fixed-step runs. Never feed it to anything that must repeat.</summary>
        public static float realtimeSinceStartup => (float)Wall.Elapsed.TotalSeconds;
        public static double realtimeSinceStartupAsDouble => Wall.Elapsed.TotalSeconds;
        /// <summary>When above zero every frame advances by this much, whatever the clock says.</summary>
        public static float captureDeltaTime { get; set; }
        public static int captureFramerate { get => captureDeltaTime > 0f ? Mathf.RoundToInt(1f / captureDeltaTime) : 0; set => captureDeltaTime = value > 0 ? 1f / value : 0f; }
        public static bool inFixedTimeStep => inFixed;

        internal static void Advance(float wallDelta)
        {
            if (captureDeltaTime > 0f) wallDelta = captureDeltaTime;
            unscaledDelta = wallDelta; unscaledNow += wallDelta; delta = Mathf.Min(wallDelta, maxDelta) * scale; now += delta; frames++;
            smooth = frames <= 1 ? delta : smooth + (delta - smooth) * 0.2f;
        }
        internal static void StepFixed(bool begin) { if (begin) fixedNow += fixedStep; inFixed = begin; }
        internal static void CountRendered() => rendered++;
        internal static void Reset() { now = unscaledNow = fixedNow = levelStart = 0; delta = unscaledDelta = smooth = 0f; scale = 1f; frames = rendered = 0; inFixed = false; captureDeltaTime = 0f; }
    }
}
