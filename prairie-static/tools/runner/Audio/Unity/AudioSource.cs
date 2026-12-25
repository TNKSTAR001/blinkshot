using System.Collections.Generic;
using PrairieStatic.Runner.Audio;

namespace UnityEngine
{
    /// <summary>
    /// Plays clips from its object's position. One main clip plus any number of one-shots, all sharing this source's volume, pitch, place and filters.
    /// Changes are heard within about 10 ms and never click.
    /// </summary>
    public sealed class AudioSource : AudioBehaviour
    {
        float vol = 1f, speed = 1f, blend, side, near = 1f, far = 500f, doppler = 1f, wide; int rank = 128; bool repeat;
        AudioClip sound; float cue; bool registered;
        internal bool held;
        internal Playback main; internal readonly List<Playback> plays = new List<Playback>(2);
        // Doppler state, owned by AudioSystem.
        internal Vector3 lastPosition, velocity; internal bool tracked;

        public AudioClip clip { get => sound; set { if (ReferenceEquals(sound, value)) return; if (main != null) StopMain(); sound = value; cue = 0; } }
        public float volume { get => vol; set => vol = Mathf.Clamp01(value); }
        public float pitch { get => speed; set => speed = Mathf.Clamp(value, -3f, 3f); }
        public bool loop { get => repeat; set { repeat = value; if (main != null) { main.Loop = value; (main.Source as StreamSource)?.SetLoop(value); } } }
        public bool mute { get; set; }
        public bool playOnAwake { get; set; } = true;
        /// <summary>0 flat stereo, 1 fully placed in the world.</summary>
        public float spatialBlend { get => blend; set => blend = Mathf.Clamp01(value); }
        public float panStereo { get => side; set => side = Mathf.Clamp(value, -1f, 1f); }
        public float minDistance { get => near; set => near = Mathf.Max(0.001f, value); }
        public float maxDistance { get => far; set => far = Mathf.Max(0.01f, value); }
        public AudioRolloffMode rolloffMode { get; set; } = AudioRolloffMode.Logarithmic;
        public float dopplerLevel { get => doppler; set => doppler = Mathf.Clamp(value, 0f, 5f); }
        /// <summary>Degrees between the outer channels as heard, 0 to 360.</summary>
        public float spread { get => wide; set => wide = Mathf.Clamp(value, 0f, 360f); }
        /// <summary>0 most important, 256 least.</summary>
        public int priority { get => rank; set => rank = Mathf.Clamp(value, 0, 256); }
        public bool bypassEffects { get; set; }
        public bool bypassListenerEffects { get; set; }
        public bool bypassReverbZones { get; set; }
        public float reverbZoneMix { get; set; } = 1f;
        public bool ignoreListenerPause { get; set; }
        public bool ignoreListenerVolume { get; set; }
        public bool spatialize { get; set; }
        public bool spatializePostEffects { get; set; }
        public AudioVelocityUpdateMode velocityUpdateMode { get; set; }
#if PS_HAS_CURVES
        AnimationCurve rolloff, blendCurve, spreadCurve;
        public void SetCustomCurve(AudioSourceCurveType type, AnimationCurve curve)
        {
            switch (type) { case AudioSourceCurveType.CustomRolloff: rolloff = curve; rolloffMode = AudioRolloffMode.Custom; break; case AudioSourceCurveType.SpatialBlend: blendCurve = curve; break; case AudioSourceCurveType.Spread: spreadCurve = curve; break; }
        }
        public AnimationCurve GetCustomCurve(AudioSourceCurveType type) => type == AudioSourceCurveType.CustomRolloff ? rolloff : type == AudioSourceCurveType.SpatialBlend ? blendCurve : type == AudioSourceCurveType.Spread ? spreadCurve : null;
        internal float CustomRolloff(float t) => rolloff != null ? rolloff.Evaluate(t) : 1f - t;
        internal float BlendAt(float t) => blendCurve != null ? Mathf.Clamp01(blendCurve.Evaluate(t)) : blend;
        internal float SpreadAt(float t) => spreadCurve != null ? Mathf.Clamp01(spreadCurve.Evaluate(t)) * 360f : wide;
#else
        internal float CustomRolloff(float t) => 1f - t;
        internal float BlendAt(float t) => blend;
        internal float SpreadAt(float t) => wide;
#endif

        public bool isPlaying { get { if (held) return false; for (int i = 0; i < plays.Count; i++) if (!AudioSystem.Ended(plays[i])) return true; return false; } }
        /// <summary>True while the sound keeps its place in time but is too quiet or too unimportant to be mixed.</summary>
        public bool isVirtual => main != null && main.Slot < 0;

        public float time
        {
            get => sound ? timeSamples / (float)sound.frequency : 0f;
            set { if (sound) timeSamples = (int)(value * sound.frequency); }
        }
        public int timeSamples
        {
            get
            {
                if (main == null || AudioSystem.Ended(main)) return sound ? (int)(cue * sound.frequency) : 0;
                double p = AudioSystem.PositionOf(main); return (int)(sound.samples > 0 ? p % sound.samples : p);
            }
            set
            {
                if (!sound) return; if (value < 0 || value >= sound.samples) { Debug.LogError("Error executing result = instance->SetTimeSamples: position " + value + " is outside " + sound.name); return; }
                if (main != null && !AudioSystem.Ended(main)) AudioSystem.Seek(this, main, value); else cue = value / (float)sound.frequency;
            }
        }

        public void Play() => Begin(0);
        public void Play(ulong delay) => Begin(AudioSystem.Mixer.Clock + (long)(delay * (Mixer.Rate / 44100.0)));
        public void PlayDelayed(float delay) => Begin(delay <= 0f ? 0 : AudioSystem.Mixer.Clock + (long)(delay * (double)Mixer.Rate));
        /// <summary>Starts on an exact AudioSettings.dspTime.</summary>
        public void PlayScheduled(double time) => Begin((long)(time * Mixer.Rate));
        public void SetScheduledEndTime(double time) { if (main != null && main.Slot >= 0) AudioSystem.Mixer.Stop(main.Slot, main.Generation, (long)(time * Mixer.Rate)); }

        void Begin(long at)
        {
            if (!isActiveAndEnabled) { Debug.LogWarning("Can not play a disabled audio source"); return; }
            if (main != null) StopMain(); held = false; if (!sound) return;
            main = AudioSystem.Play(this, sound, 1f, repeat, (int)(cue * sound.frequency), at); cue = 0; if (main != null) plays.Add(main);
        }

        public void PlayOneShot(AudioClip clip) => PlayOneShot(clip, 1f);
        public void PlayOneShot(AudioClip clip, float volumeScale)
        {
            if (!clip) { Debug.LogWarning("PlayOneShot was called with a null AudioClip."); return; } if (!isActiveAndEnabled) { Debug.LogWarning("Can not play a disabled audio source"); return; }
            var p = AudioSystem.Play(this, clip, Mathf.Max(0f, volumeScale), false, 0, 0); if (p != null) plays.Add(p);
        }

        /// <summary>Stops the clip and every one-shot started here.</summary>
        public void Stop()
        {
            for (int i = 0; i < plays.Count; i++) AudioSystem.Retire(plays[i]); plays.Clear(); main = null; held = false; cue = 0;
        }
        void StopMain() { AudioSystem.Retire(main); plays.Remove(main); main = null; }
        public void Pause() { if (plays.Count > 0) { held = true; AudioSystem.Refresh(this); } }
        public void UnPause() { if (held) { held = false; AudioSystem.Refresh(this); } }

        public static void PlayClipAtPoint(AudioClip clip, Vector3 position) => PlayClipAtPoint(clip, position, 1f);
        public static void PlayClipAtPoint(AudioClip clip, Vector3 position, float volume)
        {
            if (!clip) return; var g = new GameObject("One shot audio"); g.transform.position = position;
            var s = g.AddComponent<AudioSource>(); s.clip = clip; s.spatialBlend = 1f; s.volume = volume; s.Play(); Destroy(g, clip.length + 0.1f);
        }

        internal override void OnLive() { if (!registered) { registered = true; AudioSystem.Sources.Add(this); } tracked = false; if (playOnAwake && sound && main == null) Play(); }
        internal override void OnNotLive() { Stop(); if (registered) { registered = false; AudioSystem.Sources.Remove(this); } }

        internal override void CopyTo(Component target, PrairieStatic.Runner.Cloner.Map map)
        {
            var t = (AudioSource)target; t.sound = sound; t.vol = vol; t.speed = speed; t.blend = blend; t.side = side; t.near = near; t.far = far; t.doppler = doppler; t.wide = wide; t.rank = rank; t.repeat = repeat;
            t.mute = mute; t.playOnAwake = playOnAwake; t.rolloffMode = rolloffMode; t.bypassEffects = bypassEffects; t.bypassListenerEffects = bypassListenerEffects; t.ignoreListenerPause = ignoreListenerPause; t.ignoreListenerVolume = ignoreListenerVolume;
        }
    }
}
