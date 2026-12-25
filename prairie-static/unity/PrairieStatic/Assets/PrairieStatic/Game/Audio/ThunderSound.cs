using System.Collections.Generic;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// One flash, one thunder. The near end of the channel is heard first and the far end last; how much of the channel lies at each distance shapes the
    /// roll, and the direction wanders along the channel while it lasts. Flashes are followed from the list, so thunder still on its way when a chase is loaded arrives too.
    /// </summary>
    internal sealed class ThunderSound : SoundPart
    {
        const int Rolls = 20, Bins = 20; const float Reach = 20000f, LongestWait = 75f;
        sealed class Roll
        {
            public bool Used, Started, Snapped; public double Flash, Arrival; public float First, Span, Distance, Base; public Emitter Main, Tail; public SoundDef Clip; public float Pitch, TailAt; public readonly float[] Shape = new float[Bins]; public readonly Vector3[] From = new Vector3[Bins]; public int MainGeneration, TailGeneration; public bool TailDone;
        }
        readonly Roll[] _rolls = new Roll[Rolls]; readonly List<ChannelSegment> _channel = new List<ChannelSegment>(512); int _next;
        // dB(A) of thunder by distance to the nearest part of the channel: what the recordings were made for.
        static readonly LinearCurve Level = new LinearCurve(Mathf.Log(40f), 124f, Mathf.Log(130f), 120f, Mathf.Log(420f), 113f, Mathf.Log(1050f), 107f, Mathf.Log(2100f), 100f, Mathf.Log(4700f), 90f, Mathf.Log(7500f), 82f, Mathf.Log(14000f), 72f, Mathf.Log(20000f), 60f);

        public ThunderSound() { for (int i = 0; i < Rolls; i++) _rolls[i] = new Roll(); }
        public override void Open(SoundScene s)
        {
            foreach (var r in _rolls) { r.Used = false; r.Main = r.Tail = null; } _next = 0; var all = s.Sim.Lightning?.Flashes; if (all == null) return; _next = all.Count; double from = s.Sim.Time - LongestWait; while (_next > 0 && all[_next - 1].Time > from) _next--;
        }

        public override void Frame(SoundScene s)
        {
            var all = s.Sim.Lightning?.Flashes; if (all == null) return; int budget = 2; // working out a channel costs a fraction of a millisecond
            while (_next < all.Count && budget > 0 && all[_next].Time <= s.Time) { var flash = all[_next++]; if (Take(s, flash)) budget--; }
            for (int i = 0; i < Rolls; i++) if (_rolls[i].Used) Play(s, _rolls[i]);
        }

        bool Take(SoundScene s, in LightningFlash flash)
        {
            s.Sim.Lightning.ThunderDelay(flash, Conv.S(s.Ear), out float first, out float last, out float loudness); float distance = first * SimConstants.SpeedOfSound; if (loudness <= 0f || distance > Reach || flash.Time + last < s.Time) return false;
            Roll r = null; for (int i = 0; i < Rolls; i++) { if (!_rolls[i].Used) { r = _rolls[i]; break; } if (!_rolls[i].Started && (r == null || _rolls[i].Base < r.Base)) r = _rolls[i]; } if (r == null) return false;
            float level = Level.Evaluate(Mathf.Log(Mathf.Max(30f, distance))) + 7f * Mathf.Log10(Mathf.Clamp(Mathf.Abs(flash.PeakCurrentKa) / 30f, 0.25f, 6f)) + (flash.Kind == FlashKind.CloudToGround ? 0f : -4f); if (r.Used && r.Base > level) return false;
            r.Used = true; r.Started = r.Snapped = r.TailDone = false; r.Main = r.Tail = null; r.Flash = flash.Time; r.First = first; r.Span = Mathf.Max(0.4f, last - first); r.Distance = distance; r.Arrival = flash.Time + first; r.Base = level; Trace(s, flash, r);
            // The recording made for the nearest distance; its pace is bent a little so that it lasts as long as this channel is deep.
            string family = distance < 230f ? "thunder_close" : distance < 1500f ? "thunder_near" : distance < 6000f ? "thunder_mid" : "thunder_distant"; r.Clip = s.Bank.Nearest(family, Mathf.Max(40f, distance), 0.45f); if (r.Clip == null) { r.Used = false; return true; }
            r.Pitch = Mathf.Clamp(r.Clip.Seconds / (r.Span + 2.5f), 0.88f, 1.10f) * (0.97f + 0.06f * s.Next()); float length = r.Clip.Seconds / r.Pitch; r.TailDone = r.Span < length * 1.1f; r.TailAt = Mathf.Min(r.Span * 0.55f, length * 0.6f); return true;
        }

        /// <summary>Sorts the channel by when each piece is heard: energy and direction in even steps from first to last.</summary>
        void Trace(SoundScene s, in LightningFlash flash, Roll r)
        {
            for (int i = 0; i < Bins; i++) { r.Shape[i] = 0f; r.From[i] = Vector3.zero; } _channel.Clear(); s.Sim.Lightning.BuildChannel(flash, _channel); Vector3 lean = Vector3.zero;
            for (int i = 0; i < _channel.Count; i++)
            {
                Vector3 a = Conv.V(_channel[i].A), b = Conv.V(_channel[i].B), mid = (a + b) * 0.5f - s.Ear, along = b - a; float d = Mathf.Max(20f, mid.magnitude), len = along.magnitude; if (len < 0.01f) continue; int k = Mathf.Clamp((int)((d / SimConstants.SpeedOfSound - r.First) / r.Span * Bins), 0, Bins - 1);
                // A piece of channel radiates broadside: one that points at the listener is heard as a tear, one that lies across as a clap.
                float across = 1f - Mathf.Abs(Vector3.Dot(mid, along)) / (d * len), e = len * _channel[i].Brightness * (0.25f + 0.75f * across) / (d * d); r.Shape[k] += e; r.From[k] += mid / d * e; lean += mid / d * e;
            }
            float sum = 0f; for (int i = 0; i < Bins; i++) sum += r.Shape[i]; if (lean == Vector3.zero) lean = Conv.V(flash.End) - s.Ear; lean = lean.normalized; Vector3 held = lean;
            for (int i = 0; i < Bins; i++)
            {
                if (r.Shape[i] > 0f) held = Vector3.Lerp(held, r.From[i].normalized, 0.6f); r.From[i] = held; // an even share of the energy would be 1/Bins, falling away with time as every clip does
                float even = sum > 0f ? r.Shape[i] / sum * Bins : 1f, expected = 2.2f * Mathf.Exp(-2.2f * i / Bins); r.Shape[i] = Mathf.Clamp(4f * Mathf.Log10(Mathf.Max(0.02f, even) / Mathf.Max(0.05f, expected)), -4f, 4f);
            }
        }

        void Play(SoundScene s, Roll r)
        {
            double due = r.Arrival - r.Clip.Onset / r.Pitch; float since = (float)(s.Time - r.Arrival);
            if (!r.Snapped) { r.Snapped = true; if (r.Distance < 320f && s.Time - r.Flash < 0.3) { var snap = s.Bank.Find("lightning_snap"); if (snap != null) s.Field.Baked(snap, snap.Spl + 8f - 20f * Mathf.Log10(Mathf.Max(20f, r.Distance) / 40f), s.Ear + r.From[0] * 10f, 0.5f); } }
            if (!r.Started)
            {
                if (s.Time < due) return; r.Started = true; float into = Mathf.Max(0f, (float)(s.Time - due)) * r.Pitch; if (into < 0.06f) into = 0f; if (into > r.Clip.Seconds - 0.5f) { r.Used = false; return; } float wide = r.Distance < 300f ? 0.75f : 0.5f;
                r.Main = s.Field.Baked(r.Clip, r.Base, s.Ear + r.From[0] * 50f, wide, r.Pitch, into); if (r.Main == null) { r.Used = false; return; } r.MainGeneration = r.Main.Generation; s.Captions.Thunder(s, r.Distance, s.Bearing(s.Ear + r.From[0] * 50f));
            }
            if (!r.TailDone && since > r.TailAt)
            {
                // A channel deeper than any recording: its far end gets a second, fainter roll of its own.
                r.TailDone = true; var far = s.Bank.Pick("thunder_distant"); if (far != null) { r.Tail = s.Field.Baked(far, r.Base - 9f, s.Ear + r.From[Bins - 1] * 50f, 0.6f, 0.95f + 0.1f * s.Next()); if (r.Tail != null) r.TailGeneration = r.Tail.Generation; }
            }
            bool main = r.Main != null && r.Main.Live && r.Main.Generation == r.MainGeneration, tail = r.Tail != null && r.Tail.Live && r.Tail.Generation == r.TailGeneration; if (!main && !tail) { if (r.TailDone || since > r.TailAt) r.Used = false; return; }
            float x = Mathf.Clamp(since / r.Span * Bins, 0f, Bins - 1.001f); int k = (int)x; Vector3 from = s.Ear + Vector3.Lerp(r.From[k], r.From[Mathf.Min(Bins - 1, k + 1)], x - k) * 50f; float shape = Mathf.Lerp(r.Shape[k], r.Shape[Mathf.Min(Bins - 1, k + 1)], x - k) * Mathf.Clamp01(since / 0.8f);
            if (main) { r.Main.Position = from; r.Main.Trim = shape; if (since > r.Span + 3.5f && !r.Main.Leaving) r.Main.Leave(2.5f); } if (tail) r.Tail.Trim = 0.6f * shape;
        }
        /// <summary>Seconds until the next thunder that will be loud reaches the ears; for tests.</summary>
        public int Rolling { get { int n = 0; foreach (var r in _rolls) if (r.Used) n++; return n; } }
        public override void Close() { foreach (var r in _rolls) r.Used = false; }
    }
}
