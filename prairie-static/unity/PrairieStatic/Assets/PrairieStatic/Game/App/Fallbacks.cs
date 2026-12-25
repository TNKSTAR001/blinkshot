using System;
using System.Collections.Generic;
using PrairieStatic.Game.Platform;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.App
{
    /// <summary>Nobody at the controls: automated runs and hosts without devices.</summary>
    public sealed class NoInput : IPlatformInput
    {
        public static readonly NoInput Instance = new NoInput();
        public IReadOnlyList<TouchPoint> Touches => Array.Empty<TouchPoint>(); public Vector2 MoveStick => Vector2.zero; public Vector2 LookStick => Vector2.zero; public float SteerAxis => 0f; public float ThrottleAxis => 0f; public float BrakeAxis => 0f;
        public PadButtons Held => PadButtons.None; public PadButtons Pressed => PadButtons.None; public bool UsingPad => false; public float TiltRoll => 0f; public bool HasTilt => false; public void Update() { }
    }

    public sealed class NoHaptics : IHaptics
    {
        public static readonly NoHaptics Instance = new NoHaptics(); public bool Available => false; public void Play(HapticKind kind, float strength01, float seconds) { } public void Stop() { }
    }

    /// <summary>What the engine itself knows about the device, for a host that has not said more.</summary>
    public sealed class PlainInfo : IPlatformInfo
    {
        public string DataPath => Application.persistentDataPath; public string DeviceName => SystemInfo.deviceModel; public string HostName => "Unknown host"; public string Version => Application.version; public Rect SafeArea => Screen.safeArea;
        public float BatteryLevel => -1f; public float ThermalLoad => -1f; public void SetFrameRate(int fps) => Application.targetFrameRate = fps; public void KeepScreenOn(bool on) { } public byte[] EncodeJpeg(RenderTexture source, int quality) => null;
    }

    /// <summary>Keeps everything in memory: automated runs and tests must not touch a player's files. What is written is turned into text first, as on disk, so nothing is shared with the running world.</summary>
    public sealed class MemorySaves : ISaves
    {
        readonly Dictionary<string, string> _notes = new Dictionary<string, string>(StringComparer.Ordinal); readonly HashSet<string> _settled = new HashSet<string>(StringComparer.Ordinal);
        string _world, _before; SavedChase _about;
        public readonly List<ChaseResult> Books = new List<ChaseResult>(); public int Writes;

        public SaveNode ReadNote(string name) { lock (_notes) return _notes.TryGetValue(name, out string s) ? SaveNode.Parse(s) : null; }
        public void WriteNote(string name, SaveNode note) { string s = note.ToJson(); lock (_notes) _notes[name] = s; }
        public SavedChase Unfinished { get { lock (_notes) return _about; } }
        public SaveNode ReadUnfinished(out bool repaired)
        {
            lock (_notes)
            {
                repaired = false; if (_world == null) return null; try { return SaveNode.Parse(_world); } catch (FormatException) { repaired = true; }
                try { return _before != null ? SaveNode.Parse(_before) : null; } catch (FormatException) { return null; }
            }
        }
        public void WriteUnfinished(SaveNode world, SavedChase about) { string s = world.ToJson(); lock (_notes) { _before = _world; _world = s; _about = about; Writes++; } }
        public void DropUnfinished() { lock (_notes) { _world = _before = null; _about = null; } }
        public bool Settle(ChaseResult result) { bool first = _settled.Add(result.Id ?? result.ScenarioId + "/" + result.Seed); if (first) Books.Add(result); DropUnfinished(); return first; }

        /// <summary>For tests: the newest save as text, and a way to damage it.</summary>
        public string Newest { get { lock (_notes) return _world; } set { lock (_notes) _world = value; } }
    }
}
