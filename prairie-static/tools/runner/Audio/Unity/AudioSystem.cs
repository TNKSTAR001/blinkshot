using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>One sound in progress. Slot is -1 while it is virtual: counted forward but not mixed.</summary>
    internal sealed class Playback
    {
        public AudioSource Owner; public AudioClip Clip; public SampleSource Source; public float Scale; public bool Loop, Keep; public int Slot, Generation; public double Position; public long StartAt;
        public float Loudness, Quiet, Step; public VoiceTarget Target;
    }

    /// <summary>
    /// Turns AudioSource settings into voice targets once per frame, decides which sounds deserve a real voice, and drives the output. Hosts call Start once and
    /// Update every frame after LateUpdate; everything else happens on the audio thread.
    /// </summary>
    public static class AudioSystem
    {
        /// <summary>Sounds mixed at the same time. The pool has more slots than this so fading tails never steal from new sounds.</summary>
        public static int MaxVoices = 64;
        const float SpeedOfSound = 343f, Inaudible = 0.0001f;

        public static readonly Mixer Mixer = new Mixer();
        internal static readonly List<AudioSource> Sources = new List<AudioSource>(); internal static readonly List<AudioListener> Listeners = new List<AudioListener>();
        static readonly Stack<Playback> Pool = new Stack<Playback>(); static Playback[] order = new Playback[256];
        static readonly Comparer ByImportance = new Comparer();
        static long lastClock; static bool warnedNoListener, warnedReverse;
        static Vector3 earPosition, earVelocity, earRight = Vector3.right, earForward = Vector3.forward; static bool earTracked, earPresent;
        static IAudioOutput output; static Thread thread; static volatile bool running;

        /// <summary>Counts for the performance overlay.</summary>
        public static int RealVoices { get; private set; }
        public static int VirtualVoices { get; private set; }
        public static string OutputName => output?.Name ?? "offline";

        // ---------------------------------------------------------------- host side

        /// <summary>Starts sound with a real device. Without this call the mixer only runs when Render is called.</summary>
        public static void Start(IAudioOutput device)
        {
            if (running) return; output = device; running = true; AudioFeed.StartThread(); Mixer.MasterVolume = 1f;
            thread = new Thread(OutputLoop) { IsBackground = true, Name = "AudioMix", Priority = ThreadPriority.Highest }; thread.Start();
        }
        /// <summary>Fades out and releases the device, for when the app goes to the background.</summary>
        public static void Stop()
        {
            if (!running) return; Mixer.MasterVolume = 0f; Thread.Sleep(60); running = false; thread.Join(1000); thread = null; output.Close(); output = null; AudioFeed.StopThread();
        }

        static void OutputLoop()
        {
            var device = output; var block = new float[device.PreferredFrames * 2];
            try { device.ThreadStarted(); while (running) { Mixer.Run(block); if (!device.Write(block, block.Length / 2)) Thread.Sleep(10); } }
            catch (Exception e) { Debug.LogError("Sound stopped: " + e); }
        }

        /// <summary>Offline rendering: mixes the next frames in step with the caller, decoding on the same thread.</summary>
        public static void Render(Span<float> stereo)
        {
            if (running) throw new InvalidOperationException("A sound device is already driving the mixer"); int at = 0;
            while (at < stereo.Length) { int n = Math.Min(4096, stereo.Length - at); while (AudioFeed.Pump()) { } Mixer.Run(stereo.Slice(at, n)); at += n; }
        }

        // ---------------------------------------------------------------- per frame

        public static void Update(float deltaTime)
        {
            TrackListener(deltaTime);
            long now = Mixer.Clock; double passed = now - lastClock; lastClock = now; int count = 0;
            for (int i = 0; i < Sources.Count; i++)
            {
                var s = Sources[i]; if (s.plays.Count == 0) { s.tracked = false; continue; }
                TrackSource(s, deltaTime);
                for (int j = s.plays.Count - 1; j >= 0; j--)
                {
                    var p = s.plays[j];
                    if (p.Slot < 0 && !p.Target.Hold) p.Position += passed * p.Step;
                    if (Ended(p)) { s.plays.RemoveAt(j); if (ReferenceEquals(s.main, p)) s.main = null; Recycle(p); continue; }
                    Aim(s, p); p.Quiet = p.Loudness < Inaudible ? p.Quiet + deltaTime : 0f;
                    if (count == order.Length) Array.Resize(ref order, count * 2); order[count++] = p;
                }
            }
            if (count > MaxVoices) Array.Sort(order, 0, count, ByImportance);
            int real = 0;
            for (int i = 0; i < count; i++) { var p = order[i]; p.Keep = p.Quiet < 0.25f && real < MaxVoices; if (p.Keep) real++; }
            for (int i = 0; i < count; i++) { var p = order[i]; if (!p.Keep && p.Slot >= 0) MakeVirtual(p); }
            for (int i = 0; i < count; i++) { var p = order[i]; if (p.Keep) { if (p.Slot >= 0) Mixer.Set(p.Slot, p.Target); else MakeReal(p, true); } order[i] = null; }
            RealVoices = real; VirtualVoices = count - real;
            UpdateListenerFilters();
        }

        sealed class Comparer : IComparer<Playback>
        {
            // Lower priority numbers win, then the louder sound. A sound already being heard gets a small bonus so two equals do not take turns.
            public int Compare(Playback a, Playback b)
            {
                int c = a.Owner.priority.CompareTo(b.Owner.priority); if (c != 0) return c;
                float x = a.Loudness * (a.Slot >= 0 ? 1.25f : 1f), y = b.Loudness * (b.Slot >= 0 ? 1.25f : 1f); return y.CompareTo(x);
            }
        }

        static void TrackListener(float dt)
        {
            earPresent = Listeners.Count > 0; if (!earPresent) { earTracked = false; return; }
            var t = Listeners[0].transform; Vector3 p = t.position; earVelocity = Velocity(p, ref earPosition, earVelocity, ref earTracked, dt); earRight = t.right; earForward = t.forward;
        }
        static void TrackSource(AudioSource s, float dt) { Vector3 p = s.transform.position; s.velocity = Velocity(p, ref s.lastPosition, s.velocity, ref s.tracked, dt); }

        /// <summary>Speed from successive positions, smoothed over about 80 ms. Jumps faster than sound are teleports, not motion.</summary>
        static Vector3 Velocity(Vector3 now, ref Vector3 last, Vector3 before, ref bool tracked, float dt)
        {
            Vector3 v = Vector3.zero;
            if (tracked && dt > 1e-5f) { v = (now - last) / dt; if (v.sqrMagnitude > SpeedOfSound * SpeedOfSound) v = Vector3.zero; else v = before + (v - before) * (1f - MathF.Exp(-dt / 0.08f)); }
            tracked = true; last = now; return v;
        }

        static void UpdateListenerFilters()
        {
            var t = new VoiceTarget { LowCutoff = 22000f, LowQ = 1f, HighCutoff = 10f, HighQ = 1f };
            if (earPresent)
            {
                var l = Listeners[0]; if (l.TryGetComponent(out AudioLowPassFilter low) && low.isActiveAndEnabled) { t.Low = true; t.LowCutoff = low.cutoffFrequency; t.LowQ = low.lowpassResonanceQ; }
                if (l.TryGetComponent(out AudioHighPassFilter high) && high.isActiveAndEnabled) { t.High = true; t.HighCutoff = high.cutoffFrequency; t.HighQ = high.highpassResonanceQ; }
            }
            Mixer.Listener = t;
        }

        // ---------------------------------------------------------------- one sound

        /// <summary>Works out speed, gains and filters for a sound from its source and the listener.</summary>
        static void Aim(AudioSource s, Playback p)
        {
            ref var t = ref p.Target; bool stereo = p.Clip.channels > 1;
            float level = s.mute ? 0f : s.volume * p.Scale * (s.ignoreListenerVolume ? 1f : AudioListener.volume); if (!earPresent) { level = 0f; WarnNoListener(); }

            // Flat part: equal power for mono, balance for stereo.
            float ll, lr = 0, rl = 0, rr, pan = s.panStereo;
            if (stereo) { ll = pan <= 0f ? 1f : MathF.Cos(pan * MathF.PI * 0.5f); rr = pan >= 0f ? 1f : MathF.Cos(-pan * MathF.PI * 0.5f); } else { Pan(pan, out ll, out lr); rr = 0; }

            float shift = 1f, blend = s.spatialBlend;
            Vector3 d = s.lastPosition - earPosition; float dist = d.magnitude, unit = Mathf.Clamp01(dist / s.maxDistance); blend = s.BlendAt(unit);
            if (blend > 0f)
            {
                float gain = Attenuation(s, dist), x = 0f, z = 1f;
                if (dist > 1e-4f) { x = Vector3.Dot(d, earRight) / dist; z = Vector3.Dot(d, earForward) / dist; }
                // Close to the head the direction loses meaning; ease it out so walking through a source does not flip sides.
                float flat = MathF.Sqrt(x * x + z * z) * Mathf.Clamp01(dist / 0.35f), angle = MathF.Atan2(x, z), half = s.SpreadAt(unit) * MathF.PI / 360f;
                float left = MathF.Sin(angle - half), right = MathF.Sin(angle + half); left *= flat; right *= flat;
                Pan(left, out float a0, out float a1); Pan(right, out float b0, out float b1); float A, B, C, D;
                if (stereo)
                {
                    // Two channels on one spot add up, so they come down 3 dB; fully apart they keep their level.
                    float k = gain * Mathf.Lerp(0.70710678f, 1f, Mathf.Clamp01(MathF.Abs(right - left) * 0.5f)); A = a0 * k; B = a1 * k; C = b0 * k; D = b1 * k;
                }
                else { A = gain * MathF.Sqrt((a0 * a0 + b0 * b0) * 0.5f); B = gain * MathF.Sqrt((a1 * a1 + b1 * b1) * 0.5f); C = D = 0; }
                ll += (A - ll) * blend; lr += (B - lr) * blend; rl += (C - rl) * blend; rr += (D - rr) * blend;
                if (s.dopplerLevel > 0f && dist > 0.01f)
                {
                    float toward = -Vector3.Dot(s.velocity, d) / dist * s.dopplerLevel, away = -Vector3.Dot(earVelocity, d) / dist * s.dopplerLevel;
                    float f = (SpeedOfSound - Mathf.Clamp(away, -300f, 300f)) / (SpeedOfSound - Mathf.Clamp(toward, -300f, 300f)); shift = 1f + (Mathf.Clamp(f, 0.25f, 4f) - 1f) * blend;
                }
            }
            t.LL = ll * level; t.LR = lr * level; t.RL = rl * level; t.RR = rr * level;
            p.Loudness = MathF.Sqrt(MathF.Max(t.LL * t.LL + t.RL * t.RL, t.LR * t.LR + t.RR * t.RR));

            float speed = s.pitch; if (speed < 0f) { speed = -speed; if (!warnedReverse) { warnedReverse = true; Debug.LogWarning("The preview runner plays negative pitch forwards."); } }
            p.Step = t.Step = MathF.Max(0.0001f, speed * shift * p.Clip.frequency / Mixer.Rate);
            t.Hold = s.held || speed == 0f || (AudioListener.pause && !s.ignoreListenerPause); t.Loop = p.Loop; t.Direct = s.bypassListenerEffects;
            t.Low = t.High = false; t.LowCutoff = 22000f; t.HighCutoff = 10f; t.LowQ = t.HighQ = 1f;
            if (!s.bypassEffects)
            {
                if (s.TryGetComponent(out AudioLowPassFilter low) && low.isActiveAndEnabled) { t.Low = true; t.LowCutoff = low.cutoffFrequency; t.LowQ = low.lowpassResonanceQ; }
                if (s.TryGetComponent(out AudioHighPassFilter high) && high.isActiveAndEnabled) { t.High = true; t.HighCutoff = high.cutoffFrequency; t.HighQ = high.highpassResonanceQ; }
            }
        }

        /// <summary>Equal-power pan: left and right squared always add to one.</summary>
        internal static void Pan(float x, out float left, out float right) { float a = (Mathf.Clamp(x, -1f, 1f) + 1f) * (MathF.PI * 0.25f); left = MathF.Cos(a); right = MathF.Sin(a); }

        internal static float Attenuation(AudioSource s, float dist)
        {
            float min = s.minDistance, max = MathF.Max(s.maxDistance, min + 0.001f);
            switch (s.rolloffMode)
            {
                case AudioRolloffMode.Linear: return dist <= min ? 1f : Mathf.Clamp01((max - dist) / (max - min));
                case AudioRolloffMode.Custom: return Mathf.Clamp01(s.CustomRolloff(Mathf.Clamp01(dist / max)));
                default: return dist <= min ? 1f : min / MathF.Min(dist, max);
            }
        }

        static void WarnNoListener() { if (warnedNoListener) return; warnedNoListener = true; Debug.LogWarning("There are no audio listeners in the scene. Please ensure there is always one audio listener in the scene"); }

        internal static Playback Play(AudioSource s, AudioClip clip, float scale, bool loop, int startFrame, long startAt)
        {
            if (Listeners.Count > 0 && !earPresent) TrackListener(0f); if (!s.tracked) TrackSource(s, 0f); else s.lastPosition = s.transform.position;
            var p = Pool.Count > 0 ? Pool.Pop() : new Playback(); p.Owner = s; p.Clip = clip; p.Scale = scale; p.Loop = loop; p.Position = startFrame; p.StartAt = startAt; p.Slot = -1; p.Quiet = 0; p.Source = null;
            Aim(s, p); if (!MakeReal(p, startFrame > 0) && p.Clip.loadState == AudioDataLoadState.Failed) { Recycle(p); return null; }
            return p;
        }

        static bool MakeReal(Playback p, bool fadeIn)
        {
            double at = p.Position; long len = Math.Max(1, p.Clip.samples); if (p.Loop) at %= len; var src = p.Clip.Open((long)at, p.Loop); if (src == null) return false;
            int slot = Mixer.Start(src, at, p.StartAt, fadeIn, p.Target, out int gen); if (slot < 0) { if (src is StreamSource) src.Release(); return false; }
            p.Source = src; p.Slot = slot; p.Generation = gen; return true;
        }
        static void MakeVirtual(Playback p)
        {
            p.Position = Mixer.Position(p.Slot); Mixer.Stop(p.Slot, p.Generation); ReleaseSource(p, p.Slot, p.Generation); p.Slot = -1; p.StartAt = 0;
        }

        // A streaming cursor may only close once the mixer has faded its voice out.
        struct Tail { public SampleSource Source; public int Slot, Generation; }
        static readonly List<Tail> Tails = new List<Tail>();
        static void ReleaseSource(Playback p, int slot, int gen)
        {
            for (int i = Tails.Count - 1; i >= 0; i--) if (!Mixer.Playing(Tails[i].Slot, Tails[i].Generation)) { Tails[i].Source.Release(); Tails.RemoveAt(i); }
            if (p.Source is StreamSource) Tails.Add(new Tail { Source = p.Source, Slot = slot, Generation = gen }); p.Source = null;
        }

        internal static bool Ended(Playback p) => p.Slot >= 0 ? !Mixer.Playing(p.Slot, p.Generation) : !p.Loop && p.Position >= p.Clip.samples;
        internal static double PositionOf(Playback p) => p.Slot >= 0 ? Mixer.Position(p.Slot) : p.Position;
        internal static void Refresh(AudioSource s) { for (int i = 0; i < s.plays.Count; i++) { var p = s.plays[i]; Aim(s, p); if (p.Slot >= 0) Mixer.Set(p.Slot, p.Target); } }
        /// <summary>Moves a playing sound: the old voice fades out while a new one fades in at the target.</summary>
        internal static void Seek(AudioSource s, Playback p, int frame) { if (p.Slot >= 0) { Mixer.Stop(p.Slot, p.Generation); ReleaseSource(p, p.Slot, p.Generation); p.Slot = -1; } p.Position = frame; p.StartAt = 0; Aim(s, p); MakeReal(p, true); }
        internal static void Retire(Playback p) { if (p.Slot >= 0) Mixer.Stop(p.Slot, p.Generation); Recycle(p); }
        static void Recycle(Playback p) { if (p.Slot >= 0) ReleaseSource(p, p.Slot, p.Generation); else p.Source = null; p.Owner = null; p.Clip = null; p.Slot = -1; if (Pool.Count < 256) Pool.Push(p); }
    }
}
