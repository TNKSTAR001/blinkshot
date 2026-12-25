using System;
using PrairieStatic.Runner.Audio;

namespace UnityEngine
{
    /// <summary>
    /// A sound. Files stay compressed until needed: short ones are decoded once into memory, long ones are streamed by each voice that plays them.
    /// </summary>
    public sealed class AudioClip : Object
    {
        public delegate void PCMReaderCallback(float[] data);
        public delegate void PCMSetPositionCallback(int position);

        /// <summary>Decoded sounds larger than this are streamed (about 11 s of 48 kHz stereo).</summary>
        internal const int StreamAboveBytes = 2 * 1024 * 1024;

        internal PcmSource pcm; internal VorbisSound file; byte[] compressed; float[] editable;
        PCMReaderCallback reader; PCMSetPositionCallback seeker;
        volatile int state; internal readonly object gate = new object();

        public float length => frequency > 0 ? samples / (float)frequency : 0f;
        /// <summary>Length in frames, whatever the channel count.</summary>
        public int samples { get; private set; }
        public int channels { get; private set; }
        public int frequency { get; private set; }
        public AudioClipLoadType loadType { get; private set; }
        public AudioDataLoadState loadState => (AudioDataLoadState)state;
        public bool preloadAudioData => true;
        public bool ambisonic => false;
        public bool loadInBackground => true;

        AudioClip() { }

        /// <summary>Wraps an .ogg file. Returns null if the bytes are not Ogg Vorbis.</summary>
        public static AudioClip FromOgg(string name, byte[] data)
        {
            if (!OggInfo.Read(data, out int ch, out int hz, out long frames)) { Debug.LogError("Not an Ogg Vorbis file: " + name); return null; }
            var c = new AudioClip { name = name, compressed = data, channels = ch, frequency = hz, samples = (int)Math.Min(int.MaxValue, frames) };
            c.loadType = frames * ch * 2 > StreamAboveBytes ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            c.LoadAudioData(); return c;
        }

        public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream) => Create(name, lengthSamples, channels, frequency, stream, null, null);
        public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream, PCMReaderCallback pcmreadercallback) => Create(name, lengthSamples, channels, frequency, stream, pcmreadercallback, null);
        public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream, PCMReaderCallback pcmreadercallback, PCMSetPositionCallback pcmsetpositioncallback)
        {
            if (name == null) throw new NullReferenceException(); if (lengthSamples <= 0) throw new ArgumentException("Length of created clip must be larger than 0");
            if (channels <= 0) throw new ArgumentException("Number of channels in created clip must be greater than 0"); if (frequency <= 0) throw new ArgumentException("Frequency in created clip must be greater than 0");
            var c = new AudioClip { name = name, samples = lengthSamples, channels = channels, frequency = frequency, state = (int)AudioDataLoadState.Loaded, loadType = stream ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad };
            if (stream && pcmreadercallback != null) { c.reader = pcmreadercallback; c.seeker = pcmsetpositioncallback; return c; }
            c.editable = new float[lengthSamples * channels]; c.pcm = new PcmSource(c.editable, channels, frequency);
            if (pcmreadercallback != null) { pcmsetpositioncallback?.Invoke(0); pcmreadercallback(c.editable); }
            return c;
        }

        public bool LoadAudioData()
        {
            if (state == (int)AudioDataLoadState.Loaded || state == (int)AudioDataLoadState.Loading) return true;
            state = (int)AudioDataLoadState.Loading; AudioFeed.Load(this); return true;
        }
        public bool UnloadAudioData() { if (compressed == null) return false; lock (gate) { pcm = null; file = null; state = (int)AudioDataLoadState.Unloaded; } return true; }

        /// <summary>Feed thread, or the caller when rendering offline.</summary>
        internal void LoadNow()
        {
            try
            {
                VorbisSound f; lock (gate) f = file ??= new VorbisSound(compressed);
                if (loadType != AudioClipLoadType.Streaming) { var p = f.Decode(); lock (gate) pcm = p; }
                state = (int)AudioDataLoadState.Loaded;
            }
            catch (Exception e) { state = (int)AudioDataLoadState.Failed; Debug.LogError("Could not decode " + name + ": " + e.Message); }
        }

        /// <summary>A source for one voice. Streams get their own cursor; decoded sounds are shared.</summary>
        internal SampleSource Open(long startFrame, bool loop)
        {
            if (reader != null) return AudioFeed.Track(new StreamSource(new Generated(this), startFrame, loop));
            lock (gate)
            {
                if (pcm != null) return pcm; if (compressed == null || state == (int)AudioDataLoadState.Failed) return null;
                // Asked to play before the decode finished: stream it, the voice starts within a few milliseconds.
                try { file ??= new VorbisSound(compressed); } catch (Exception e) { state = (int)AudioDataLoadState.Failed; Debug.LogError("Could not open " + name + ": " + e.Message); return null; }
            }
            return AudioFeed.Track(new StreamSource(file.OpenStream(), startFrame, loop));
        }

        public bool GetData(float[] data, int offsetSamples) => GetData(new Span<float>(data), offsetSamples);
        public bool GetData(Span<float> data, int offsetSamples)
        {
            if (loadType == AudioClipLoadType.Streaming && editable == null) { Debug.LogError("Cannot get data on streamed samples for audio clip \"" + name + "\"."); return false; }
            if (pcm == null) { if (compressed == null) return false; LoadNow(); if (pcm == null) return false; }
            int n = samples * channels, at = offsetSamples * channels;
            for (int i = 0; i < data.Length; i++) { int j = (at + i) % n; data[i] = pcm.PcmFloat != null ? pcm.PcmFloat[j] : pcm.Pcm16[j] * (1f / 32768f); }
            return true;
        }
        public bool SetData(float[] data, int offsetSamples) => SetData(new ReadOnlySpan<float>(data), offsetSamples);
        public bool SetData(ReadOnlySpan<float> data, int offsetSamples)
        {
            if (editable == null) { Debug.LogError("AudioClip.SetData failed; the clip was not created with AudioClip.Create"); return false; }
            if (offsetSamples < 0 || offsetSamples >= samples) throw new ArgumentException("AudioClip.SetData failed; invalid offsetSamples");
            int at = offsetSamples * channels; for (int i = 0; i < data.Length; i++) editable[(at + i) % editable.Length] = data[i];
            return true;
        }

        /// <summary>Clips whose samples come from a callback.</summary>
        sealed class Generated : StreamSource.IDecoder
        {
            readonly AudioClip c; long at; float[] block = new float[0];
            public Generated(AudioClip clip) { c = clip; c.seeker?.Invoke(0); }
            public int Channels => c.channels; public int Rate => c.frequency; public long Frames => c.samples;
            public int Read(float[] dst, int frames)
            {
                int n = (int)Math.Min(frames, c.samples - at); if (n <= 0) return 0;
                if (block.Length != n * c.channels) block = new float[n * c.channels];
                c.reader(block); Array.Copy(block, dst, block.Length); at += n; return n;
            }
            public void Seek(long frame) { at = frame; c.seeker?.Invoke((int)frame); }
            public void Dispose() { }
        }
    }
}
