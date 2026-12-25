using System;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Everything that sounds, near and far. Each frame it works out what reaches the ears, lets the desk decide how loud that may be, and gives the
    /// 48 voices to the things that can be heard. One-shots wait here until their sound has arrived.
    /// </summary>
    internal sealed class SoundField
    {
        public const int Capacity = 176, Waiting = 96;
        /// <summary>Below this loudness (LUFS) nothing is worth a voice.</summary>
        const float Floor = -62f;

        struct Pending
        {
            public SoundDef Sound; public Vector3 Position; public float Level, Radius, Pitch, Lowpass, Width, Height, From, Trim; public double Arrival; public SoundGroup Group; public Hearing Hearing; public bool Placed; public int Structure;
        }

        public readonly SoundBank Bank; public readonly OpenAir Air = new OpenAir(); public readonly MixDesk Desk = new MixDesk(); public readonly VoicePool Voices = new VoicePool();
        readonly Emitter[] _all = new Emitter[Capacity]; readonly Emitter[] _want = new Emitter[Capacity]; readonly float[] _score = new float[Capacity]; readonly Pending[] _queue = new Pending[Waiting]; int _waiting;
        readonly float[] _group = new float[5]; Ears _ears = Ears.Default; float _clock; double _time; bool _frozen;
        /// <summary>Set by the director: extra dB for the living world, for the title page.</summary>
        public float Backdrop; public float BackdropLowpass = 22000f;
        /// <summary>True while the radio talks.</summary>
        public bool Speaking;
        /// <summary>Called when a one-shot reaches the ears, for the captions.</summary>
        public Action<Emitter> Arrived;
        public int Audible { get; private set; } public int Waiters => _waiting;

        public SoundField(SoundBank bank) { Bank = bank; for (int i = 0; i < Capacity; i++) _all[i] = new Emitter(); }
        public Emitter At(int i) => _all[i];
        public float Clock => _clock; public double Time => _time; public ref readonly Ears Ears => ref _ears;

        Emitter Take(SoundDef d, SoundGroup group, Hearing hearing)
        {
            Emitter free = null; for (int i = 0; i < Capacity; i++) if (!_all[i].Live && _all[i].Voice < 0) { free = _all[i]; break; }
            if (free == null) return null; var e = free; e.Generation++; e.Live = true; e.Shot = e.Placed = e.Leaving = e.Baked = false; e.Sound = d; e.Group = group; e.Hearing = hearing; e.Level = Db.Silent; e.Radius = Mathf.Max(0.5f, d.Radius); e.Pitch = 1f; e.Lowpass = 22000f; e.Width = 0f;
            e.Position = Vector3.zero; e.Height = 1.5f; e.Trim = 0f; e.Late = 0f; e.Age = 0f; e.Fade = 1f; e.FadeRate = 0f; e.PlayFrom = 0f; e.Volume = 0f; e.Heard = Db.Silent; e.Out = Db.Silent; e.Voice = -1; e.LastDistance = -1f; e.Side = Vector3.forward; e.Blend = 0f; return e;
        }

        /// <summary>A lasting sound, silent until its level is set. Null when the clip is unknown: owners keep the null and skip it.</summary>
        public Emitter Loop(string name, Hearing hearing, SoundGroup? group = null)
        {
            var d = Bank.Find(name); if (d == null) return null; var e = Take(d, group ?? d.Group, hearing); if (e == null) return null; e.PlayFrom = Bank.Next() * d.Seconds * 0.9f; return e;
        }

        /// <summary>A sound that happens once at a place, now. Its level is that of the real thing at the clip's radius plus db; it starts when it has travelled here.</summary>
        public void Shot(SoundDef d, in Vector3 position, float db = 0f, float height = 1.5f, float pitch = 1f, float lowpass = 22000f, float width = 0f, Hearing hearing = Hearing.World, float radius = 0f, float delay = 0f, float from = 0f, SoundGroup? group = null, int structure = -1, float trim = 0f)
        {
            if (d == null || _frozen && hearing != Hearing.Interface) return; float r = radius > 0f ? radius : Mathf.Max(0.5f, d.Radius), distance = Vector3.Distance(position, _ears.Position), level = d.Spl + db;
            // Far too faint to matter: do not even wait for it.
            if (hearing == Hearing.World && level - 20f * Mathf.Log10(Mathf.Max(1f, distance / r)) - Air.Loss(distance) < Desk.Ear - 50f) return;
            var p = new Pending { Sound = d, Position = position, Level = level, Radius = r, Pitch = pitch, Lowpass = lowpass, Width = width, Height = height, From = from, Trim = trim, Group = group ?? d.Group, Hearing = hearing, Placed = true, Structure = structure, Arrival = _time + delay + (hearing == Hearing.World ? distance / SimConstants.SpeedOfSound : 0f) };
            Enqueue(p);
        }
        /// <summary>A one-shot whose level at the ear the caller has worked out, coming from a direction. Returned so that the caller can shape it.</summary>
        public Emitter Baked(SoundDef d, float level, in Vector3 position, float width, float pitch = 1f, float from = 0f, SoundGroup? group = null)
        {
            if (d == null || _frozen) return null; var e = Take(d, group ?? d.Group, Hearing.World); if (e == null) return null; e.Shot = e.Placed = e.Baked = true; e.Level = level; e.Position = position; e.Width = width; e.Pitch = pitch; e.PlayFrom = from; return e;
        }
        /// <summary>A sound without a place: a bed event, speech, a button.</summary>
        public Emitter Flat(SoundDef d, float db, Hearing hearing, SoundGroup? group = null, float pitch = 1f, float lowpass = 22000f, float from = 0f)
        {
            if (d == null || _frozen && hearing != Hearing.Interface) return null; var e = Take(d, group ?? d.Group, hearing); if (e == null) return null; e.Shot = true; e.Level = d.Spl + db; e.Pitch = pitch; e.Lowpass = lowpass; e.PlayFrom = from; return e;
        }
        void Enqueue(in Pending p)
        {
            if (_waiting < Waiting) { _queue[_waiting++] = p; return; }
            // Full: a building is coming apart. The faintest of them will not be missed.
            int weakest = 0; float least = float.MaxValue; for (int i = 0; i < _waiting; i++) { float l = Reach(_queue[i]); if (l < least) { least = l; weakest = i; } }
            if (Reach(p) > least) _queue[weakest] = p;
        }
        float Reach(in Pending p) => p.Level - (p.Hearing == Hearing.World ? 20f * Mathf.Log10(Mathf.Max(1f, Vector3.Distance(p.Position, _ears.Position) / p.Radius)) : 0f);

        /// <summary>Silences and forgets everything of the world, for a new session. Interface sounds go on.</summary>
        public void Clear()
        {
            _waiting = 0; for (int i = 0; i < Capacity; i++) { var e = _all[i]; if (e.Live && e.Hearing != Hearing.Interface) { Voices.Drop(e); e.Live = false; e.Generation++; } }
            Desk.Rest(); Speaking = false;
        }

        public void SetVolumes(GameSettings s)
        {
            float m = MixDesk.Slider(s.MasterVolume); _group[(int)SoundGroup.Weather] = m + MixDesk.Slider(s.WeatherVolume); _group[(int)SoundGroup.Vehicle] = m + MixDesk.Slider(s.VehicleVolume);
            _group[(int)SoundGroup.Effects] = m + MixDesk.Slider(s.EffectsVolume); _group[(int)SoundGroup.Radio] = m + MixDesk.Slider(s.RadioVolume); _group[(int)SoundGroup.Interface] = m + MixDesk.Slider(s.InterfaceVolume);
        }
        /// <summary>Before anything asks for a sound this frame.</summary>
        public void Begin(in Ears ears, double time, bool frozen) { _ears = ears; _time = time; _frozen = frozen; }

        /// <summary>dt: real seconds, because clips play in real time; frozen: the world stands still.</summary>
        public void Solve(float dt, bool mono)
        {
            _clock += dt; if (!_frozen) Release();
            float world = 0f, loudest = 0f;
            for (int i = 0; i < Capacity; i++)
            {
                var e = _all[i]; if (!e.Live) continue; bool still = _frozen && e.Hearing != Hearing.Interface; if (!still) e.Age += dt;
                if (e.Leaving && (e.Fade -= e.FadeRate * dt) <= 0f || e.Shot && e.Age > e.Length - e.PlayFrom + 0.05f) { Voices.Drop(e); e.Live = false; e.Generation++; continue; }
                if (e.Level <= Db.Silent) { e.Heard = Db.Silent; continue; }
                Travel(e, dt); if (e.Hearing >= Hearing.Speech) continue; float heard = e.Heard + e.Decay; world += Db.Power(heard) * e.Fade * e.Fade; if (e.Shot && e.Age <= dt * 1.5f + 0.2f && heard > loudest) loudest = heard;
            }
            if (!_frozen) Desk.Listen(world + Soon(), loudest, dt);
            Share(dt, mono);
        }

        /// <summary>Sounds that arrive within the next hundredths of a second: the desk opens the way for them, as the ear cannot.</summary>
        float Soon() { float p = 0f; for (int i = 0; i < _waiting; i++) if (_queue[i].Arrival - _time < 0.07 && _queue[i].Sound.Priority >= 6) p += Db.Power(Reach(_queue[i]) - 3f); return p; }

        void Release()
        {
            for (int i = 0; i < _waiting;)
            {
                if (_queue[i].Arrival > _time + dtHalf) { i++; continue; }
                var p = _queue[i]; _queue[i] = _queue[--_waiting]; if (_time - p.Arrival > 1.0) continue; var e = Take(p.Sound, p.Group, p.Hearing); if (e == null) continue;
                e.Shot = true; e.Placed = p.Placed; e.Position = p.Position; e.Level = p.Level; e.Radius = p.Radius; e.Pitch = p.Pitch; e.Lowpass = p.Lowpass; e.Width = p.Width; e.Height = p.Height; e.PlayFrom = p.From; e.Trim = p.Trim; Travel(e, 0f); Arrived?.Invoke(e); Reflect(e, p);
            }
        }
        const double dtHalf = 0.008;

        /// <summary>One bounce off the ground for loud things that happen high enough up to separate it: a panel torn off a roof, a pole top arcing.</summary>
        void Reflect(Emitter e, in Pending p)
        {
            if (p.Hearing != Hearing.World || e.Late > 0f || e.Sound.Spl < 92f || _ears.Room < 0.5f) return; Vector3 d = p.Position - _ears.Position; float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z); if (flat > 140f) return;
            float late = OpenAir.ReflectionDelay(flat, Mathf.Max(0f, p.Height), Mathf.Max(0.5f, _ears.Height)); if (late < 0.0025f) return;
            // Grass and dirt give back about a third of the pressure in the middle register and hardly any treble.
            var r = Take(e.Sound, e.Group, Hearing.World); if (r == null) return; r.Shot = true; r.Placed = true; r.Position = new Vector3(p.Position.x, p.Position.y - 2f * p.Height, p.Position.z); r.Level = e.Level - 8f; r.Radius = e.Radius; r.Pitch = e.Pitch; r.Lowpass = Mathf.Min(e.Lowpass, 2600f); r.Height = 3f; r.Late = late; r.Width = 0.3f; r.PlayFrom = e.PlayFrom; Travel(r, 0f);
        }

        void Travel(Emitter e, float dt)
        {
            float level = e.Level, cutoff = e.Lowpass; Vector3 d = default; float distance = 0f;
            if (e.Placed)
            {
                d = e.Position - _ears.Position; distance = d.magnitude; e.Side = distance > 0.02f ? _ears.Inverse * (d / distance) : Vector3.forward;
                // Close to the head, and for wide things, a sound is not a point: it reaches both ears.
                e.Blend = Mathf.Clamp01(1f - e.Width) * Mathf.Clamp01(distance / 1.2f);
            }
            else e.Blend = 0f;
            if (e.Hearing == Hearing.World)
            {
                if (e.Placed && !e.Baked)
                {
                    level -= 20f * Mathf.Log10(Mathf.Max(1f, distance / e.Radius)); float along = distance > 1f ? -Vector3.Dot(_ears.Wind, d) / distance : 0f, past = OpenAir.Shadow(distance, along, e.Height, _ears.Height);
                    level -= Air.Loss(distance) + OpenAir.Ground(distance, 0.5f * (e.Height + _ears.Height)) + past; cutoff = Mathf.Min(cutoff, Air.Cutoff(distance) * (past > 0f ? 1f - 0.03f * past : 1f));
                }
                // Ears point forward: what is behind loses a little brightness, the only cue two speakers leave for it.
                if (e.Placed && e.Side.z < 0f) cutoff = Mathf.Min(cutoff, 20000f * (1f + 0.62f * e.Side.z * e.Blend));
                if (_ears.Cab < 1f) level += OpenAir.Walls(_ears.Cab, -17f, 620f, ref cutoff); if (_ears.Room < 1f) level += OpenAir.Walls(_ears.Room, -19f, 480f, ref cutoff);
            }
            else if (e.Hearing == Hearing.Close && e.Placed) level -= 20f * Mathf.Log10(Mathf.Max(1f, distance / e.Radius));
            e.Heard = level; e.Cutoff = e.Hearing >= Hearing.Speech ? cutoff : Mathf.Min(Desk.Dull(cutoff), Backdrop < 0f ? BackdropLowpass : 22000f); e.LastDistance = distance;
        }

        /// <summary>Turns levels into loudness, picks who gets a voice, and holds the sum under the ceiling.</summary>
        void Share(float dt, bool mono)
        {
            int wanted = 0, held = 0; float world = 0f;
            for (int i = 0; i < Capacity; i++)
            {
                var e = _all[i]; if (!e.Live) continue; float fade = Db.FromAmplitude(Mathf.Max(1e-6f, e.Fade));
                if (e.Level <= Db.Silent) { e.Volume = 0f; if (e.Voice >= 0) { Voices.Drop(e); } continue; }
                float loud = e.Hearing < Hearing.Speech ? Desk.Place(e.Heard) + Backdrop - Desk.Dip : MixDesk.SpeechLoudness + (e.Level - e.Sound.Spl) + (e.Hearing == Hearing.Interface ? 0.35f * (e.Sound.Spl - 60f) - 6f : 0f);
                loud += e.Trim + fade; e.Out = loud + _group[(int)e.Group]; if (e.Hearing < Hearing.Speech) world += Db.Power(loud + Desk.Dip + e.Decay);
                if (e.Out < Floor + (e.Voice >= 0 ? -3f : 0f)) { e.Volume = 0f; if (e.Voice >= 0) { Voices.Drop(e); if (e.Shot) { e.Live = false; e.Generation++; } } continue; }
                e.Volume = Mathf.Min(1f, Db.Amplitude(e.Out - e.Sound.Lufs)); _want[wanted] = e; _score[wanted++] = e.Out + e.Decay + 1.6f * e.Sound.Priority + (e.Voice >= 0 ? 3f : 0f) + (e.Hearing >= Hearing.Speech ? 40f : 0f);
            }
            Audible = wanted; Desk.Balance(Speaking, world, dt);
            int room = VoicePool.Size - VoicePool.Spare; float bar = wanted > room ? Bar(wanted, room) : float.MinValue;
            for (int i = 0; i < wanted; i++) if (_score[i] <= bar) { var e = _want[i]; Voices.Drop(e); e.Volume = 0f; if (e.Shot) { e.Live = false; e.Generation++; } _want[i] = null; } else held++;
            Headroom(wanted, dt);
            for (int i = 0; i < wanted; i++)
            {
                var e = _want[i]; if (e == null) continue; if (e.Voice >= 0) continue; if (!e.Live) continue;
                if (_frozen && e.Hearing != Hearing.Interface) continue; bool pair = e.Shot && e.Sound.Spl >= 92f && e.Placed && e.Hearing == Hearing.World;
                Voices.Start(e, Bank, _clock, pair ? AudioSettings.dspTime + 0.012 + e.Late : 0.0);
            }
            Voices.Apply(dt, _frozen, mono);
        }

        /// <summary>The score of the first emitter that has to go without a voice.</summary>
        float Bar(int n, int room) { Array.Copy(_score, _sorted, n); Array.Sort(_sorted, 0, n); return _sorted[n - room - 1]; }
        readonly float[] _sorted = new float[Capacity];

        void Headroom(int n, float dt)
        {
            float topL = 0f, topR = 0f, topLRest = 0f, topRRest = 0f, sumL = 0f, sumR = 0f;
            for (int i = 0; i < n; i++)
            {
                var e = _want[i]; if (e == null) continue; float x = e.Side.x * e.Blend, l = e.Sound.Stereo && e.Blend < 0.5f ? 1f : Mathf.Sqrt(0.5f * (1f - x)), r = e.Sound.Stereo && e.Blend < 0.5f ? 1f : Mathf.Sqrt(0.5f * (1f + x)), fade = e.Volume * Db.Amplitude(e.Decay);
                float peak = fade * e.Sound.Peak, rms = fade * e.Sound.Rms; sumL += rms * rms * l * l; sumR += rms * rms * r * r; if (peak * l > topL) { topL = peak * l; topLRest = rms * l; } if (peak * r > topR) { topR = peak * r; topRRest = rms * r; }
            }
            float left = topL + 3.3f * Mathf.Sqrt(Mathf.Max(0f, sumL - topLRest * topLRest)), right = topR + 3.3f * Mathf.Sqrt(Mathf.Max(0f, sumR - topRRest * topRRest));
            if (left > right) Desk.Limit(topL, Mathf.Sqrt(Mathf.Max(0f, sumL - topLRest * topLRest)), dt); else Desk.Limit(topR, Mathf.Sqrt(Mathf.Max(0f, sumR - topRRest * topRRest)), dt);
            float g = Desk.Limiter; if (g < 0.999f) for (int i = 0; i < n; i++) if (_want[i] != null) _want[i].Volume *= g;
        }
    }
}
