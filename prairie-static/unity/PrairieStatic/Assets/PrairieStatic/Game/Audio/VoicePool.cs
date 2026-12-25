using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// The 48 engine sources. The listener stands still at the origin and every source sits on a small sphere around it, in the direction its sound
    /// comes from: distance is worked out elsewhere, and a truck at speed or a trip far from the origin cannot upset the engine's own arithmetic.
    /// </summary>
    internal sealed class VoicePool
    {
        public const int Size = 48, /** Voices kept free so that a new sound never waits for an old one to fade. */ Spare = 4;
        const float Sphere = 2f, StealFade = 0.045f;

        sealed class Voice
        {
            public Transform Place; public AudioSource Source; public AudioLowPassFilter Filter; public Emitter Owner; public bool Busy, Held, Stopping;
            public float Volume, Pitch, Cutoff, Blend, Pan; public Vector3 Side; public float Quiet;
        }
        readonly Voice[] _voices = new Voice[Size]; GameObject _root; bool _mono;
        public int Busy { get; private set; } public int Peak { get; private set; }

        public void Build(Transform parent)
        {
            _root = new GameObject("Ears"); _root.transform.SetParent(parent, false); _root.AddComponent<AudioListener>();
            for (int i = 0; i < Size; i++)
            {
                var o = new GameObject("Voice"); o.transform.SetParent(_root.transform, false); var s = o.AddComponent<AudioSource>(); var f = o.AddComponent<AudioLowPassFilter>(); f.lowpassResonanceQ = 1f;
                s.playOnAwake = false; s.dopplerLevel = 0f; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 50f; s.maxDistance = 100f; s.reverbZoneMix = 0f; s.bypassReverbZones = true; s.volume = 0f; f.cutoffFrequency = 22000f;
                _voices[i] = new Voice { Place = o.transform, Source = s, Filter = f, Side = Vector3.forward };
            }
        }
        public void Clear() { if (_root != null) Object.Destroy(_root); _root = null; }

        /// <summary>Finds a voice for the emitter and starts its clip there. False when every voice is taken.</summary>
        public bool Start(Emitter e, SoundBank bank, float now, double at)
        {
            Voice v = null; int slot = -1; float least = 0.05f;
            for (int i = 0; i < Size; i++)
            {
                var c = _voices[i]; if (!c.Busy) { v = c; slot = i; break; }
                // All taken: one that has nearly faded away may go early, unheard.
                if (c.Stopping && c.Volume < least) { least = c.Volume; v = c; slot = i; }
            }
            if (v == null) return false; var clip = bank.Clip(e.Sound, now); if (clip == null) { e.Leave(0.02f); return false; }
            if (v.Busy) v.Source.Stop(); var s = v.Source; v.Owner = e; v.Busy = true; v.Held = v.Stopping = false; e.Voice = slot;
            // A one-shot must keep its first instant; a loop, or a shot that is joined half way, comes up in a few hundredths of a second.
            bool abrupt = e.Shot && e.PlayFrom <= 0f && e.Age < 0.1f; v.Volume = abrupt ? e.Volume : 0f;
            s.clip = clip; s.loop = !e.Shot; s.priority = Mathf.Clamp(128 - e.Sound.Priority * 12, 0, 255); s.volume = v.Volume; v.Pitch = Mathf.Clamp(e.Pitch, 0.1f, 3f); s.pitch = v.Pitch; s.spread = 0f;
            v.Cutoff = -1f; v.Blend = -1f; v.Side = Vector3.zero; Steer(v, e);
            float from = e.Shot ? e.PlayFrom : e.PlayFrom + e.Age * e.Pitch; if (from > 0f) s.timeSamples = Mathf.Clamp((int)(from % e.Sound.Seconds * clip.frequency), 0, clip.samples - 1); else s.timeSamples = 0;
            if (at > 0.0) s.PlayScheduled(at); else s.Play(); return true;
        }
        /// <summary>Takes the voice away gently.</summary>
        public void Drop(Emitter e) { if (e.Voice < 0) return; var v = _voices[e.Voice]; if (v.Owner == e) { v.Stopping = true; v.Owner = null; } e.Voice = -1; }

        /// <summary>frozen: the world stands still, only the interface goes on.</summary>
        public void Apply(float dt, bool frozen, bool mono)
        {
            _mono = mono; int busy = 0;
            for (int i = 0; i < Size; i++)
            {
                var v = _voices[i]; if (!v.Busy) continue; busy++; var e = v.Owner;
                if (v.Stopping || e == null)
                {
                    v.Volume = Mathf.Max(0f, v.Volume - (v.Volume * 6f + 0.4f) * dt / StealFade * 0.25f); Put(v, v.Volume);
                    // The engine needs one more buffer to reach zero before the stop, or the last step clicks.
                    if (v.Volume <= 0f && (v.Quiet += dt) > 0.03f) { v.Source.Stop(); v.Source.clip = null; v.Busy = v.Stopping = false; v.Quiet = 0f; }
                    continue;
                }
                bool hold = frozen && e.Hearing != Hearing.Interface; float want = hold ? 0f : e.Volume;
                float step = want < v.Volume ? Mathf.Max(0.02f, v.Volume) * dt / 0.07f : (0.05f + v.Volume) * dt / 0.05f; v.Volume = Mathf.MoveTowards(v.Volume, want, step); Put(v, v.Volume);
                if (hold) { if (!v.Held && v.Volume < 0.001f) { v.Source.Pause(); v.Held = true; } continue; }
                if (v.Held) { v.Source.UnPause(); v.Held = false; }
                Steer(v, e);
            }
            Busy = busy; if (busy > Peak) Peak = busy;
        }
        static void Put(Voice v, float volume) { if (Mathf.Abs(v.Source.volume - volume) > 0.0004f + 0.004f * volume || volume == 0f) v.Source.volume = volume; }

        // Engine calls cost more than the arithmetic around them, so only what has moved audibly is passed on.
        void Steer(Voice v, Emitter e)
        {
            var s = v.Source; float pitch = Mathf.Clamp(e.Pitch, 0.1f, 3f); if (Mathf.Abs(pitch - v.Pitch) > 0.0008f) { v.Pitch = pitch; s.pitch = pitch; }
            float cut = Mathf.Clamp(e.Cutoff, 60f, 22000f); if (Mathf.Abs(cut - v.Cutoff) > 0.012f * cut) { bool open = cut > 19000f; if (open != v.Cutoff > 19000f || v.Cutoff < 0f) v.Filter.enabled = !open; v.Cutoff = cut; v.Filter.cutoffFrequency = cut; }
            // One ear or one speaker: everything straight ahead, so that both sides carry the whole sound.
            float blend = _mono ? 1f : e.Blend; Vector3 side = _mono ? Vector3.forward : e.Side;
            if (Mathf.Abs(blend - v.Blend) > 0.01f) { v.Blend = blend; s.spatialBlend = blend; if (e.Sound.Stereo) s.spread = _mono ? 0f : 150f; }
            if ((side - v.Side).sqrMagnitude > 0.0001f) { v.Side = side; v.Place.localPosition = side * Sphere; }
        }
        public float VolumeOf(Emitter e) => e.Voice < 0 ? 0f : _voices[e.Voice].Volume;
        public void Hush() { for (int i = 0; i < Size; i++) { var v = _voices[i]; if (v.Busy && (v.Owner == null || v.Owner.Hearing != Hearing.Interface)) { if (v.Owner != null) v.Owner.Voice = -1; v.Owner = null; v.Stopping = true; if (v.Held) { v.Source.UnPause(); v.Held = false; } } } }
    }
}
