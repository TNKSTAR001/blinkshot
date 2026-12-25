using System;
using System.Collections.Generic;
using UnityEngine;
using PrairieStatic.Sim;

namespace PrairieStatic.Game.Actors
{
    /// <summary>One recorded or keyed movement from the clip pack.</summary>
    public sealed class Clip
    {
        public string Name, Next, Hands, Space; public int Frames; public float Duration, Fps; public bool Loop, Upper;
        /// <summary>Speed over the ground at normal playback, metres per second to the right and forward, for a hip height of ClipPack.HipHeight.</summary>
        public Vector2 Speed;
        /// <summary>When each foot stands still: pairs of start and end in seconds. An end past the duration wraps round.</summary>
        public float[] LeftContacts = Array.Empty<float>(), RightContacts = Array.Empty<float>();
        internal string[] EventNames = Array.Empty<string>(); internal float[] EventTimes = Array.Empty<float>();
        internal Vector3[] HipKeys; internal Vector4[] RootKeys; internal int[] Bone, First, Keys; internal ushort[] KeyFrame, Segment; internal Quaternion[] KeyRotation; internal bool[] Moves;

        /// <summary>Time of the first mark with that name, or the fallback.</summary>
        public float Event(string name, float fallback = -1f) { for (int i = 0; i < EventNames.Length; i++) if (EventNames[i] == name) return EventTimes[i]; return fallback; }
        public int Marks => EventNames.Length;
        public string MarkName(int i) => EventNames[i];
        public float MarkTime(int i) => EventTimes[i];

        float Place(float time, out int frame)
        {
            float f = (Loop ? Mathf.Repeat(time, Duration) : Mathf.Clamp(time, 0f, Duration)) * Fps; frame = Mathf.Clamp((int)f, 0, Mathf.Max(0, Frames - 2)); return Mathf.Clamp01(f - frame);
        }
        public void Sample(float time, Pose pose)
        {
            float u = Place(time, out int f); Quaternion[] q = pose.Q; for (int b = 0; b < q.Length; b++) if (!Moves[b]) q[b] = new Quaternion(0f, 0f, 0f, 1f);
            pose.Hips = Vector3.LerpUnclamped(HipKeys[f], HipKeys[Mathf.Min(f + 1, Frames - 1)], u); float at = f + u;
            for (int k = 0; k < Bone.Length; k++)
            {
                int first = First[k]; if (Keys[k] == 1) { q[Bone[k]] = KeyRotation[first]; continue; }
                int a = first + Segment[k * Frames + f]; float t0 = KeyFrame[a], t1 = KeyFrame[a + 1], t = (at - t0) / (t1 - t0), s = 1f - t; Quaternion x = KeyRotation[a], y = KeyRotation[a + 1];
                q[Bone[k]] = PoseMath.Unit(new Quaternion(x.x * s + y.x * t, x.y * s + y.y * t, x.z * s + y.z * t, x.w * s + y.w * t));
            }
        }
        /// <summary>Movement of the body over the ground since the start: metres and, in w, radians clockwise from above. Zero for clips that stay in place.</summary>
        public Vector4 RootAt(float time) { if (RootKeys == null) return Vector4.zero; float u = Place(time, out int f); return Vector4.LerpUnclamped(RootKeys[f], RootKeys[Mathf.Min(f + 1, Frames - 1)], u); }
        /// <summary>True while a foot stands still at that time.</summary>
        public bool Stands(bool left, float time)
        {
            float[] c = left ? LeftContacts : RightContacts; if (Loop) time = Mathf.Repeat(time, Duration);
            for (int i = 0; i + 1 < c.Length; i += 2) if ((time >= c[i] && time <= c[i + 1]) || (Loop && time + Duration >= c[i] && time + Duration <= c[i + 1])) return true;
            return false;
        }
    }

    /// <summary>The pack written by tools/assetpipe/characters/build_clips.py: Data/Animations/people_clips.json and people_tracks.bytes.</summary>
    public sealed class ClipPack
    {
        /// <summary>The clips were made for legs of this length, hip joint to sole, metres.</summary>
        public const float HipHeight = 0.956f;
        readonly Dictionary<string, Clip> _clips = new Dictionary<string, Clip>(); readonly Clip _still;
        public int Count => _clips.Count;
        public IEnumerable<string> Names => _clips.Keys;

        ClipPack() { _still = new Clip { Name = "still", Frames = 2, Duration = 1f, Fps = 1f, Loop = true, HipKeys = new[] { Vector3.up, Vector3.up }, Bone = Array.Empty<int>(), First = Array.Empty<int>(), Keys = Array.Empty<int>(), KeyFrame = Array.Empty<ushort>(), Segment = Array.Empty<ushort>(), KeyRotation = Array.Empty<Quaternion>(), Moves = new bool[PoseBones.Count] }; }

        /// <summary>The named clip; when it is missing, a figure that stands still, reported once.</summary>
        public Clip Get(string name) { if (_clips.TryGetValue(name, out Clip c)) return c; Debug.LogWarning("People: no clip named " + name); _clips[name] = _still; return _still; }
        public bool Has(string name) => _clips.TryGetValue(name, out Clip c) && c != _still;

        static ClipPack _shared;
        /// <summary>The pack from Resources, read once and kept. Empty when the files are missing.</summary>
        public static ClipPack Shared()
        {
            if (_shared != null) return _shared; var json = Resources.Load<TextAsset>("Data/Animations/people_clips"); var tracks = Resources.Load<TextAsset>("Data/Animations/people_tracks");
            if (json == null || tracks == null) { Debug.LogWarning("People: the clip pack is missing"); return _shared = new ClipPack(); }
            return _shared = Read(json.text, tracks.bytes);
        }

        public static ClipPack Read(string json, byte[] data)
        {
            var pack = new ClipPack(); SaveNode root = SaveNode.Parse(json); if (data.Length < 8 || data[0] != 'P' || data[1] != 'S' || data[2] != 'A' || data[3] != 'N' || U16(data, 4) != 2 || U16(data, 6) != PoseBones.Count) { Debug.LogError("People: the clip pack has another layout than this build reads"); return pack; }
            SaveNode list = root["clips"]; float fps = root.GetFloat("fps", 30f); for (int i = 0; i < list.Count; i++) { Clip c = One(list[i], data, fps); pack._clips[c.Name] = c; }
            return pack;
        }

        static Clip One(SaveNode n, byte[] d, float fps)
        {
            var c = new Clip { Name = n.GetString("name"), Next = n.GetString("next"), Hands = n.GetString("hands"), Space = n.GetString("frame"), Duration = n.GetFloat("duration"), Loop = n.GetBool("loop"), Upper = n.GetBool("upper"), Fps = fps };
            if (n.Has("speed")) c.Speed = new Vector2(n["speed"][0].AsFloat, n["speed"][1].AsFloat);
            if (n.Has("contacts")) { c.LeftContacts = Pairs(n["contacts"]["left"]); c.RightContacts = Pairs(n["contacts"]["right"]); }
            if (n.Has("events")) { SaveNode e = n["events"]; c.EventNames = new string[e.Count]; c.EventTimes = new float[e.Count]; for (int i = 0; i < e.Count; i++) { c.EventNames[i] = e[i][0].AsString; c.EventTimes[i] = e[i][1].AsFloat; } }
            int p = n.GetInt("offset"), frames = U16(d, p), tracks = U16(d, p + 2), flags = U16(d, p + 4); p += 8; c.Frames = frames; c.HipKeys = new Vector3[frames]; c.Duration = (frames - 1) / fps;
            for (int i = 0; i < frames; i++, p += 6) c.HipKeys[i] = new Vector3(S16(d, p), S16(d, p + 2), S16(d, p + 4)) / 8192f;
            if ((flags & 1) != 0) { c.RootKeys = new Vector4[frames]; for (int i = 0; i < frames; i++, p += 8) c.RootKeys[i] = new Vector4(S16(d, p) / 4096f, S16(d, p + 2) / 4096f, S16(d, p + 4) / 4096f, S16(d, p + 6) / 64f * PoseMath.Deg); }
            c.Bone = new int[tracks]; c.First = new int[tracks]; c.Keys = new int[tracks]; c.Moves = new bool[PoseBones.Count]; c.Segment = new ushort[tracks * frames]; var at = new List<ushort>(); var rot = new List<Quaternion>();
            for (int k = 0; k < tracks; k++)
            {
                int bone = U16(d, p), keys = U16(d, p + 2); p += 4; c.Bone[k] = bone; c.First[k] = rot.Count; c.Keys[k] = keys; c.Moves[bone] = true; int first = rot.Count;
                for (int i = 0; i < keys; i++, p += 2) at.Add((ushort)U16(d, p));
                for (int i = 0; i < keys; i++, p += 8)
                {
                    Quaternion q = PoseMath.Unit(new Quaternion(S16(d, p), S16(d, p + 2), S16(d, p + 4), S16(d, p + 6))); // neighbours on the same side, so playing back needs no test
                    if (i > 0 && Quaternion.Dot(rot[rot.Count - 1], q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w); rot.Add(q);
                }
                for (int f = 0, s = 0; f < frames; f++) { while (s < keys - 2 && at[first + s + 1] <= f) s++; c.Segment[k * frames + f] = (ushort)Mathf.Max(0, s); }
            }
            c.KeyFrame = at.ToArray(); c.KeyRotation = rot.ToArray(); return c;
        }
        static float[] Pairs(SaveNode n) { if (n == null) return Array.Empty<float>(); var r = new float[n.Count * 2]; for (int i = 0; i < n.Count; i++) { r[i * 2] = n[i][0].AsFloat; r[i * 2 + 1] = n[i][1].AsFloat; } return r; }
        static int U16(byte[] d, int p) => d[p] | (d[p + 1] << 8);
        static int S16(byte[] d, int p) => (short)(d[p] | (d[p + 1] << 8));
    }
}
