using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// Recordings of one thing at rising strength, heard as one: the two nearest cross over with steady power while the level follows the real thing
    /// between them. The rungs are the clips' own numbers: wind speed, rain rate, revolutions, road speed.
    /// </summary>
    internal sealed class Ladder
    {
        readonly Emitter[] _rungs; readonly float[] _at, _spl; readonly float _bend;
        public bool Ready => _rungs.Length > 0;
        /// <summary>Level of the whole at the clip's radius after the last Set, dB(A).</summary>
        public float Level { get; private set; } = Db.Silent;

        /// <summary>bend: how the pitch follows the number between rungs: 1 in proportion, as for an engine, 0 not at all.</summary>
        public Ladder(SoundField field, Hearing hearing, SoundGroup group, float bend, params string[] names) : this(field, hearing, group, bend, null, names) { }
        /// <summary>tags: the numbers of the rungs where the clips carry none.</summary>
        public Ladder(SoundField field, Hearing hearing, SoundGroup group, float bend, float[] tags, string[] names)
        {
            _bend = bend; int n = 0; var found = new Emitter[names.Length]; var at = new float[names.Length];
            for (int i = 0; i < names.Length; i++) { var e = field.Loop(names[i], hearing, group); if (e == null) continue; at[n] = Mathf.Log(Mathf.Max(0.001f, tags != null ? tags[i] : e.Sound.Tag)); found[n++] = e; }
            _rungs = new Emitter[n]; _at = new float[n]; _spl = new float[n]; for (int i = 0; i < n; i++) { _rungs[i] = found[i]; _at[i] = at[i]; _spl[i] = found[i].Sound.Spl; }
        }

        public void Set(float x, float db, float pitch = 1f, float lowpass = 22000f) => Play(x, db, pitch, lowpass, false, default, 0f, 0f);
        public void Set(float x, float db, in Vector3 position, float height, float width = 0f, float pitch = 1f, float lowpass = 22000f) => Play(x, db, pitch, lowpass, true, position, height, width);

        void Play(float x, float db, float pitch, float lowpass, bool placed, Vector3 position, float height, float width)
        {
            int n = _rungs.Length; if (n == 0) return; if (x <= 0.02f || db <= Db.Silent) { Silence(); return; }
            float u = Mathf.Log(x), t = 0f; int i = 0;
            if (n == 1) Level = _spl[0] + 18f * (u - _at[0]);
            else
            {
                while (i < n - 2 && u > _at[i + 1]) i++; float slope = (_spl[i + 1] - _spl[i]) / (_at[i + 1] - _at[i]); t = Mathf.Clamp01((u - _at[i]) / (_at[i + 1] - _at[i]));
                // Outside the recorded range the level goes on along the last slope, a little way up and all the way down.
                Level = _spl[i] + slope * (Mathf.Min(u, _at[n - 1] + 0.35f) - _at[i]);
            }
            for (int k = 0; k < n; k++)
            {
                float w = k == i ? Mathf.Cos(t * 1.5707963f) : k == i + 1 ? Mathf.Sin(t * 1.5707963f) : 0f; var e = _rungs[k]; if (w < 0.003f) { e.Silence(); continue; }
                float level = Level + db + Db.FromAmplitude(w), p = _bend <= 0f ? pitch : pitch * (_bend >= 1f ? x / e.Sound.Tag : Mathf.Pow(x / e.Sound.Tag, _bend)); e.Width = width; if (placed) e.Set(level, position, height, p, lowpass); else e.Set(level, p, lowpass);
            }
            Level += db;
        }
        /// <summary>The same recordings serve in the cab and beside the road.</summary>
        public void Move(Hearing hearing, float radius) { for (int i = 0; i < _rungs.Length; i++) { _rungs[i].Hearing = hearing; _rungs[i].Radius = radius > 0f ? radius : Mathf.Max(0.5f, _rungs[i].Sound.Radius); } }
        public void Silence() { for (int i = 0; i < _rungs.Length; i++) _rungs[i].Silence(); Level = Db.Silent; }
        public void Trim(float db) { for (int i = 0; i < _rungs.Length; i++) _rungs[i].Trim = db; }
    }
}
