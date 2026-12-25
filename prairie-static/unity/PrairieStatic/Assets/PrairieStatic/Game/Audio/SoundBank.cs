using System;
using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// The catalogue of clips, read from the manifest beside them. Clips are fetched on first use and dropped again when the decoded ones grow past
    /// the budget. A name that does not exist is reported once and stays silent.
    /// </summary>
    internal sealed class SoundBank
    {
        /// <summary>Decoded sound kept at most, bytes. Long beds are streamed or stay compressed and do not count.</summary>
        public const int Budget = 24 * 1024 * 1024;
        const string Folder = "Audio/";

        readonly Dictionary<string, SoundDef> _byName = new Dictionary<string, SoundDef>(512);
        readonly Dictionary<string, SoundDef[]> _families = new Dictionary<string, SoundDef[]>(160);
        readonly Dictionary<SoundDef[], int> _lastPick = new Dictionary<SoundDef[], int>(160);
        readonly HashSet<string> _missing = new HashSet<string>(); readonly List<SoundDef> _decoded = new List<SoundDef>(256);
        uint _random = 0x9E3779B9; int _bytes;

        public int Count => _byName.Count; public int DecodedBytes => _bytes; public IEnumerable<string> Missing => _missing;
        /// <summary>Tests and the lab may hand over clips of their own.</summary>
        public Func<string, AudioClip> Fetch = name => Resources.Load<AudioClip>(Folder + name);

        public void Load()
        {
            var text = Resources.Load<TextAsset>(Folder + "audio_manifest");
            if (text == null) { Debug.LogWarning("There is no sound manifest; the game stays silent."); return; }
            Read(text.text); Resources.UnloadAsset(text);
        }

        /// <summary>Accepts a list of entries, or an object that holds them by name or under "sounds".</summary>
        public void Read(string json)
        {
            SaveNode root; try { root = SaveNode.Parse(json); } catch (FormatException e) { Debug.LogError("The sound manifest is damaged: " + e.Message); return; }
            if (root.Has("sounds")) root = root["sounds"];
            var families = new Dictionary<string, List<SoundDef>>();
            if (root.Kind == SaveNodeKind.Array) for (int i = 0; i < root.Count; i++) Add(root[i], root[i].GetString("name"), families);
            else foreach (string key in root.Keys) if (root[key].Kind == SaveNodeKind.Object) Add(root[key], root[key].GetString("name", key), families);
            foreach (var f in families) { f.Value.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name)); _families[f.Key] = f.Value.ToArray(); }
        }

        void Add(SaveNode n, string name, Dictionary<string, List<SoundDef>> families)
        {
            if (string.IsNullOrEmpty(name)) return;
            var d = new SoundDef
            {
                Name = name, Caption = n.GetString("caption"), Loop = n.GetBool("loop"), Stereo = n.GetInt("channels", 1) > 1, Priority = n.GetInt("priority", 1), Seconds = n.GetFloat("seconds", 1f),
                Radius = n.GetFloat("radius"), Spl = n.GetFloat("splAt1m", 70f), Lufs = n.GetFloat("lufs", -18f), PeakDb = n.GetFloat("peakDb", -1f)
            };
            d.Group = Enum.TryParse(n.GetString("group", "Effects"), out SoundGroup g) ? g : SoundGroup.Effects;
            d.Peak = Db.Amplitude(d.PeakDb); d.Rms = Mathf.Max(Db.Amplitude(d.Lufs), d.Peak * 0.16f);
            var p = n["params"]; d.Onset = p.GetFloat("onset"); foreach (string key in Tags) if (p.Has(key)) { d.Tag = p.GetFloat(key); break; }
            _byName[name] = d; string family = n.GetString("family"); if (family == null || family == name) return;
            if (!families.TryGetValue(family, out var list)) families[family] = list = new List<SoundDef>(); list.Add(d);
        }
        static readonly string[] Tags = { "speed", "rateMmPerHour", "rpm", "kmh", "energyJ", "diameterMm", "distanceMetres", "severity", "demand", "force", "referenceKmh", "powerKW", "strokeSeconds" };

        /// <summary>The clip's entry, or null after saying so once.</summary>
        public SoundDef Find(string name)
        {
            if (name == null) return null; if (_byName.TryGetValue(name, out var d)) return d;
            if (_missing.Add(name) && _byName.Count > 0) Debug.LogWarning("There is no sound called '" + name + "'."); return null;
        }
        public bool Has(string name) => name != null && (_byName.ContainsKey(name) || _families.ContainsKey(name));

        /// <summary>All variants of a family in order of name; a single clip counts as a family of one.</summary>
        public SoundDef[] Family(string name)
        {
            if (_families.TryGetValue(name, out var f)) return f; if (_byName.TryGetValue(name, out var one)) return _families[name] = new[] { one };
            Find(name); return _families[name] = Array.Empty<SoundDef>();
        }
        /// <summary>A variant by chance, never the same twice in a row.</summary>
        public SoundDef Pick(string family)
        {
            var f = Family(family); if (f.Length < 2) return f.Length == 0 ? null : f[0];
            _lastPick.TryGetValue(f, out int last); int i = (int)(Next() * (f.Length - 1)); if (i >= last) i++; _lastPick[f] = i; return f[Mathf.Clamp(i, 0, f.Length - 1)];
        }
        /// <summary>The variant whose number is nearest on a ratio scale, with a little chance so that equal causes do not sound copied.</summary>
        public SoundDef Nearest(string family, float tag, float spread = 0.25f)
        {
            var f = Family(family); SoundDef best = null; float least = float.MaxValue; _lastPick.TryGetValue(f, out int last);
            for (int i = 0; i < f.Length; i++)
            {
                float off = Mathf.Abs(Mathf.Log(Mathf.Max(1e-4f, f[i].Tag) / Mathf.Max(1e-4f, tag))) + spread * Next() + (i == last && f.Length > 2 ? spread : 0f); if (off < least) { least = off; best = f[i]; }
            }
            if (best != null) _lastPick[f] = Array.IndexOf(f, best); return best;
        }
        /// <summary>0..1, for choices that only the ear notices; the simulation has its own streams.</summary>
        public float Next() { _random ^= _random << 13; _random ^= _random >> 17; _random ^= _random << 5; return (_random & 0xFFFFFF) / 16777216f; }

        /// <summary>The clip, fetched now if it has not been used yet.</summary>
        public AudioClip Clip(SoundDef d, float now)
        {
            d.LastUsed = now;
            if (!d.Asked)
            {
                d.Asked = true; d.Clip = Fetch(d.Name); if (d.Clip == null) { if (_missing.Add(d.Name)) Debug.LogWarning("The sound '" + d.Name + "' is in the manifest but its file is not here."); return null; }
                if (d.Clip.loadType == AudioClipLoadType.DecompressOnLoad) { d.DecodedBytes = d.Clip.samples * d.Clip.channels * 2; _decoded.Add(d); _bytes += d.DecodedBytes; }
                d.Clip.LoadAudioData();
            }
            else if (d.Unloaded) { d.Clip.LoadAudioData(); d.Unloaded = false; _bytes += d.DecodedBytes; }
            return d.Clip;
        }

        /// <summary>Lets go of the decoded clip that has rested longest while there is too much. One per call: unloading takes time.</summary>
        public void Trim(float now)
        {
            if (_bytes <= Budget) return; SoundDef oldest = null;
            for (int i = 0; i < _decoded.Count; i++) { var d = _decoded[i]; if (!d.Unloaded && now - d.LastUsed > d.Seconds + 5f && (oldest == null || d.LastUsed < oldest.LastUsed)) oldest = d; }
            if (oldest != null && oldest.Clip.UnloadAudioData()) { oldest.Unloaded = true; _bytes -= oldest.DecodedBytes; }
        }
    }

    /// <summary>Decibels and back.</summary>
    internal static class Db
    {
        public const float Silent = -120f;
        public static float Amplitude(float db) => db <= Silent ? 0f : Mathf.Exp(db * 0.11512925f);
        public static float Power(float db) => db <= Silent ? 0f : Mathf.Exp(db * 0.23025851f);
        public static float FromAmplitude(float a) => a <= 1e-6f ? Silent : 8.6858896f * Mathf.Log(a);
        public static float FromPower(float p) => p <= 1e-12f ? Silent : 4.3429448f * Mathf.Log(p);
    }
}
