using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using PrairieStatic.Runner.Audio;
using UnityEngine;
using static PrairieStatic.Runner.AudioChecks.Measure;

namespace PrairieStatic.Runner.AudioChecks
{
    static class Program
    {
        static int failed, passed;
        static void Check(string what, double value, string unit, Func<double, bool> ok, string want)
        {
            bool good = ok(value); if (good) passed++; else failed++;
            Console.WriteLine((good ? "  ok   " : "  FAIL ") + what.PadRight(64) + value.ToString("0.000").PadLeft(12) + " " + unit.PadRight(7) + " wanted " + want);
        }
        static void Title(string t) { Console.WriteLine(); Console.WriteLine(t); }

        static int Main(string[] args)
        {
            string outDir = args.Length > 0 ? args[0] : Path.GetTempPath(); Directory.CreateDirectory(outDir);
            RunnerHost.SetLogSink((t, m) => { if (t != LogType.Log) Console.WriteLine("  [" + t + "] " + m); });
            Resampler(); Panning(); Rolloff(); Clicks(); Loops(); Filters(); Limiting(); Doppler(); Stealing(); Timing(); Streams(args.Length > 1 ? args[1] : null); Cost(); Demo(outDir, args.Length > 1 ? args[1] : null);
            Console.WriteLine(); Console.WriteLine(passed + " passed, " + failed + " failed"); return failed == 0 ? 0 : 1;
        }

        // ---------------------------------------------------------------- resampler

        static void Resampler()
        {
            Title("Resampler");
            foreach (var (rate, hz) in new[] { (44100, 1000.0), (44100, 10000.0), (44100, 15000.0), (44100, 18000.0), (22050, 8000.0) })
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(hz, rate * 2, rate), 1, rate)); src.panStereo = -1; src.Play(); s.Run(1.2); var l = s.Take(0); double a = Tone(l, 12000, 24000, hz, out double rest);
                Check(rate + " Hz clip, " + hz + " Hz tone: level", Db(a / 0.5), "dB", v => Math.Abs(v) < (hz > 16000 ? 1.0 : 0.1), hz > 16000 ? "within 1.0" : "within 0.1");
                Check(rate + " Hz clip, " + hz + " Hz tone: everything else", Db(rest * Math.Sqrt(2) / 0.5), "dB", v => v < -70, "< -70"); s.End();
            }
            // Pitched up two octaves almost: the part above the output's reach must vanish instead of folding back.
            foreach (var (pitch, hz) in new[] { (1.5f, 18000.0), (2f, 15000.0), (2f, 18000.0), (3f, 11000.0), (3f, 20000.0) })
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(hz, Rate * 4, Rate), 1, Rate)); src.pitch = pitch; src.panStereo = -1; src.Play(); s.Run(1.0); double a = StrongestIn(s.Take(0), 16000, 20, 23900, out double at);
                Check(hz + " Hz tone at pitch " + pitch + " folds back at", Db(a / 0.5), "dB", v => v < -60, "< -60"); s.End();
            }
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(1000, Rate * 4, Rate), 1, Rate)); src.pitch = 1.37f; src.panStereo = -1; src.Play(); s.Run(1.0); double a = Tone(s.Take(0), 12000, 24000, 1370, out double rest);
                Check("1 kHz at pitch 1.37: level", Db(a / 0.5), "dB", v => Math.Abs(v) < 0.05, "within 0.05"); Check("1 kHz at pitch 1.37: everything else", Db(rest * Math.Sqrt(2) / 0.5), "dB", v => v < -75, "< -75"); s.End();
            }
        }

        // ---------------------------------------------------------------- place

        static void Panning()
        {
            Title("Panning"); double worst = 0, centre = 0;
            foreach (float pan in new[] { -1f, -0.7f, -0.35f, 0f, 0.2f, 0.6f, 1f })
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(440, Rate, Rate), 1, Rate), true); src.panStereo = pan; src.Play(); s.Run(0.4); double l = Tone(s.Take(0), 6000, 9600, 440, out _) / 0.5, r = Tone(s.Take(1), 6000, 9600, 440, out _) / 0.5;
                worst = Math.Max(worst, Math.Abs(10 * Math.Log10(l * l + r * r))); if (pan == 0f) centre = Db(l); if (Math.Abs(pan) == 1f) worst = Math.Max(worst, Math.Min(l, r) * 10); s.End();
            }
            Check("mono pan sweep: deviation from constant power", worst, "dB", v => v < 0.02, "< 0.02"); Check("mono at the centre, each side", centre, "dB", v => Math.Abs(v + 3.0103) < 0.02, "-3.01");
            worst = 0; double hardLeft = 0;
            for (int deg = -180; deg <= 180; deg += 15)
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(440, Rate, Rate), 1, Rate), true, 1f); src.minDistance = 10; src.transform.position = new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0, Mathf.Cos(deg * Mathf.Deg2Rad)) * 5f; src.Play(); s.Run(0.3);
                double l = Tone(s.Take(0), 6000, 7200, 440, out _) / 0.5, r = Tone(s.Take(1), 6000, 7200, 440, out _) / 0.5; worst = Math.Max(worst, Math.Abs(10 * Math.Log10(l * l + r * r))); if (deg == -90) hardLeft = Db(r / l); s.End();
            }
            Check("walking a circle: deviation from constant power", worst, "dB", v => v < 0.02, "< 0.02"); Check("sound at the left: right side below left by", hardLeft, "dB", v => v < -60, "< -60");
            {
                var stereo = new float[Rate * 2]; var a = Sine(440, Rate, Rate); var b = Sine(1100, Rate, Rate); for (int i = 0; i < Rate; i++) { stereo[i * 2] = a[i]; stereo[i * 2 + 1] = b[i]; }
                var s = new Stage(); var src = s.Source(Clip(stereo, 2, Rate), true); src.Play(); s.Run(0.4); double l = Tone(s.Take(0), 6000, 9600, 440, out _), cross = Tone(s.Take(0), 6000, 9600, 1100, out _);
                Check("flat stereo clip: left level", Db(l / 0.5), "dB", v => Math.Abs(v) < 0.02, "0"); Check("flat stereo clip: right leaking into left", Db(cross / 0.5), "dB", v => v < -90, "< -90"); s.End();
                s = new Stage(); src = s.Source(Clip(stereo, 2, Rate), true, 1f); src.minDistance = 20; src.spread = 180; src.transform.position = new Vector3(0, 0, 10); src.Play(); s.Run(0.4); l = Tone(s.Take(0), 6000, 9600, 440, out _); cross = Tone(s.Take(0), 6000, 9600, 1100, out _);
                Check("spread 180 straight ahead: channels stay apart", Db(cross / l), "dB", v => v < -60, "< -60"); s.End();
            }
        }

        static double LevelAt(float dist, AudioRolloffMode mode, float min, float max)
        {
            var s = new Stage(); var src = s.Source(Clip(Sine(440, Rate, Rate), 1, Rate), true, 1f); src.rolloffMode = mode; src.minDistance = min; src.maxDistance = max; src.transform.position = new Vector3(0, 0, dist); src.Play(); s.Run(0.3);
            double l = Tone(s.Take(0), 6000, 7200, 440, out _) / 0.5, r = Tone(s.Take(1), 6000, 7200, 440, out _) / 0.5; s.End(); return 10 * Math.Log10(Math.Max(1e-14, l * l + r * r));
        }
        static void Rolloff()
        {
            Title("Distance"); Check("logarithmic, min 10 m, at 5 m", LevelAt(5, AudioRolloffMode.Logarithmic, 10, 500), "dB", v => Math.Abs(v) < 0.02, "0"); Check("logarithmic, min 10 m, at 40 m", LevelAt(40, AudioRolloffMode.Logarithmic, 10, 500), "dB", v => Math.Abs(v + 12.041) < 0.03, "-12.04");
            Check("logarithmic holds beyond max 100 m, at 400 m", LevelAt(400, AudioRolloffMode.Logarithmic, 10, 100), "dB", v => Math.Abs(v + 20) < 0.03, "-20"); Check("linear 10..110 m, at 60 m", LevelAt(60, AudioRolloffMode.Linear, 10, 110), "dB", v => Math.Abs(v + 6.0206) < 0.03, "-6.02");
            Check("linear 10..110 m, at 120 m", LevelAt(120, AudioRolloffMode.Linear, 10, 110), "dB", v => v < -120, "silent");
        }

        // ---------------------------------------------------------------- clicks

        static void Clicks()
        {
            Title("Clicks: loudest leftover above 7 kHz while something happens to a loud 220 Hz tone (a hard cut would leave about -14 dB)");
            void One(string what, Action<AudioSource> act, Action<AudioSource> then = null)
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(220, Rate * 2, Rate, 0.7f), 1, Rate), true); src.Play(); s.Run(0.2125); int from = s.Out.Count / 2; act(src); s.Run(0.2); if (then != null) { then(src); s.Run(0.2); }
                var l = s.Take(0); Check(what, Db(Click(l, from, l.Length)), "dB", v => v < -62, "< -62"); s.End();
            }
            One("stop", s => s.Stop()); One("volume 1 to 0", s => s.volume = 0f, s => s.volume = 1f); One("volume 1 to 0.2 and back", s => s.volume = 0.2f, s => s.volume = 1f); One("mute", s => s.mute = true); One("pan hard left to hard right", s => s.panStereo = -1f, s => s.panStereo = 1f);
            One("pause and resume", s => s.Pause(), s => s.UnPause()); One("jump to another place in the clip", s => s.timeSamples = 12345); One("pitch 1 to 1.6", s => s.pitch = 1.6f); One("switch flat to placed behind and far", s => { s.spatialBlend = 1f; s.transform.position = new Vector3(20, 0, -30); });
            {
                // Starting must not soften the clip's own attack, so a restart may leave exactly what a first start leaves and nothing more.
                var s = new Stage(); s.Run(0.1); int from = s.Out.Count / 2; var src = s.Source(Clip(Sine(220, Rate * 2, Rate, 0.7f), 1, Rate), true); src.Play(); s.Run(0.2125); double first = Db(Click(s.Take(0), from, s.Out.Count / 2)); from = s.Out.Count / 2; src.Play(); s.Run(0.2); var l = s.Take(0);
                Check("start again while playing, beyond the clip's own onset", Db(Click(l, from, l.Length)) - first, "dB", v => v < 1, "< 1"); s.End();
            }
            One("low-pass sweep 8 kHz to 300 Hz in one step", s => { var f = s.gameObject.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = 8000; }, s => s.GetComponent<AudioLowPassFilter>().cutoffFrequency = 300); One("disable the object", s => s.gameObject.SetActive(false)); One("destroy the object", s => UnityEngine.Object.Destroy(s.gameObject));
            One("listener pause", s => AudioListener.pause = true, s => AudioListener.pause = false); One("master volume to 0 and back", s => AudioListener.volume = 0f, s => AudioListener.volume = 1f);
            One("low-pass switched in at 400 Hz, then out", s => { var f = s.gameObject.AddComponent<AudioLowPassFilter>(); f.cutoffFrequency = 400; }, s => s.GetComponent<AudioLowPassFilter>().enabled = false); One("high-pass switched in at 900 Hz, then out", s => { var f = s.gameObject.AddComponent<AudioHighPassFilter>(); f.cutoffFrequency = 900; }, s => s.GetComponent<AudioHighPassFilter>().enabled = false);
        }

        static void Loops()
        {
            Title("Loops");
            {
                // 100 periods exactly; at 44.1 kHz and an odd pitch the seam falls between samples every time.
                var s = new Stage(); var src = s.Source(Clip(Sine(441, 10000, 44100, 0.7f), 1, 44100), true); src.pitch = 1.07f; src.Play(); s.Run(2); var l = s.Take(0); double a = Tone(l, 24000, 48000, 441 * 1.07, out double rest);
                Check("seamless loop at pitch 1.07: everything but the tone", Db(rest * Math.Sqrt(2) / a), "dB", v => v < -70, "< -70"); s.End();
            }
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(441, 44100, 44100, 0.7f), 1, 44100), true); src.Play(); s.Run(1.5); Check("still playing after 1.5 s of a 1 s loop", src.isPlaying ? 1 : 0, "", v => v == 1, "1"); src.loop = false; s.Run(0.2); Check("loop off: still finishing the pass", src.isPlaying ? 1 : 0, "", v => v == 1, "1"); s.Run(0.5); Check("loop off: ended with the pass", src.isPlaying ? 1 : 0, "", v => v == 0, "0"); s.End();
            }
        }

        static void Filters()
        {
            Title("Filters");
            double Through(double hz, float low, float high)
            {
                var s = new Stage(); var src = s.Source(Clip(Sine(hz, Rate, Rate), 1, Rate), true); src.panStereo = -1; if (low > 0) src.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = low; if (high > 0) src.gameObject.AddComponent<AudioHighPassFilter>().cutoffFrequency = high; src.Play(); s.Run(0.5);
                double a = Tone(s.Take(0), 9600, 12000, hz, out _); s.End(); return Db(a / 0.5);
            }
            Check("low-pass 1 kHz at 100 Hz", Through(100, 1000, 0), "dB", v => Math.Abs(v) < 0.1, "0"); Check("low-pass 1 kHz at 1 kHz", Through(1000, 1000, 0), "dB", v => Math.Abs(v + 3.01) < 0.15, "-3"); Check("low-pass 1 kHz at 4 kHz", Through(4000, 1000, 0), "dB", v => v < -23.5 && v > -26, "about -24"); Check("high-pass 1 kHz at 1 kHz", Through(1000, 0, 1000), "dB", v => Math.Abs(v + 3.01) < 0.15, "-3"); Check("high-pass 1 kHz at 250 Hz", Through(250, 0, 1000), "dB", v => v < -23 && v > -25, "about -24");
            {
                var s = new Stage(); s.Ears.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 500; var a = s.Source(Clip(Sine(4000, Rate, Rate, 0.4f), 1, Rate), true); a.panStereo = -1; var b = s.Source(Clip(Sine(3000, Rate, Rate, 0.4f), 1, Rate), true); b.panStereo = -1; b.bypassListenerEffects = true; a.Play(); b.Play(); s.Run(0.5); var l = s.Take(0);
                Check("filter on the listener muffles a source", Db(Tone(l, 9600, 12000, 4000, out _) / 0.4), "dB", v => v < -35, "< -35"); Check("but not one that bypasses it", Db(Tone(l, 9600, 12000, 3000, out _) / 0.4), "dB", v => Math.Abs(v) < 0.05, "0"); s.End();
            }
        }

        static void Limiting()
        {
            Title("Limiter"); var s = new Stage(); var rng = new System.Random(5);
            for (int i = 0; i < 40; i++) { var src = s.Source(Clip(Sine(60 + i * 37.3, Rate, Rate, 0.9f, rng.NextDouble() * 6), 1, Rate), true); src.Play(); }
            // Hard-edged bursts on top, the worst case for a limiter.
            var burst = new float[4800]; for (int i = 0; i < burst.Length; i++) burst[i] = (i / 24 & 1) == 0 ? 1f : -1f; var shot = Clip(burst, 1, Rate); var hits = s.Source(null);
            AudioSystem.Mixer.LowestLimiterGain = 1f; s.Run(2, t => { if (rng.NextDouble() < 0.2) for (int k = 0; k < 4; k++) hits.PlayOneShot(shot); }); var l = s.Take(0); var r = s.Take(1);
            Check("40 loud tones and bursts: output peak", Db(Math.Max(Peak(l), Peak(r))), "dBFS", v => v <= -0.99, "<= -1"); Check("lowest gain used", Db(AudioSystem.Mixer.LowestLimiterGain), "dB", v => v < -12, "< -12"); bool nan = false; foreach (float x in l) nan |= float.IsNaN(x); Check("not-a-number samples", nan ? 1 : 0, "", v => v == 0, "0"); s.End();
            s = new Stage(); var q = s.Source(Clip(Sine(1000, Rate, Rate, 0.6f), 1, Rate), true); q.panStereo = -1; AudioSystem.Mixer.LowestLimiterGain = 1f; q.Play(); s.Run(3); Tone(s.Take(0), 120000, 12000, 1000, out double rest); Check("below the ceiling it does nothing: distortion", Db(rest * Math.Sqrt(2) / 0.6), "dB", v => v < -100, "< -100"); s.End();
        }

        static void Doppler()
        {
            Title("Doppler"); var s = new Stage(); var src = s.Source(Clip(Sine(1000, Rate, Rate), 1, Rate), true, 1f); src.dopplerLevel = 1f; src.minDistance = 1000; src.maxDistance = 2000; src.transform.position = new Vector3(0, 0, 200); src.Play();
            s.Run(2, t => src.transform.position = new Vector3(0, 0, 200 - 40 * (float)t)); StrongestIn(s.Take(0), 48000, 200, 5000, out double at); double want = 1000 * 343.0 / (343 - 40); Check("approaching at 40 m/s, 1 kHz is heard at", at, "Hz", v => Math.Abs(v - want) < 4, want.ToString("0"));
            s.Clear(); s.Run(0.5, t => { }); s.Clear(); s.Run(0.1, t => src.transform.position = new Vector3(0, 0, 900)); s.Run(0.5); StrongestIn(s.Take(0), 6000, 200, 5000, out at); Check("after a teleport the pitch is", at, "Hz", v => Math.Abs(v - 1000) < 4, "1000"); s.End();
        }

        static void Stealing()
        {
            Title("Voices"); var s = new Stage(); var clip = Clip(Sine(300, Rate * 3, Rate, 0.02f), 1, Rate); var all = new List<AudioSource>();
            for (int i = 0; i < 200; i++) { var src = s.Source(clip, true); src.priority = i < 20 ? 10 : 200; src.volume = i < 20 ? 0.1f : 0.2f + 0.004f * i; src.Play(); all.Add(src); }
            s.Run(0.3); int important = 0, loud = 0; for (int i = 0; i < 20; i++) if (!all[i].isVirtual) important++; for (int i = 156; i < 200; i++) if (!all[i].isVirtual) loud++;
            Check("200 sources: real voices", AudioSystem.RealVoices, "", v => v == 64, "64"); Check("important quiet ones kept, of 20", important, "", v => v == 20, "20"); Check("loudest others kept, of 44", loud, "", v => v == 44, "44"); int before = all[100].timeSamples; s.Run(0.5); Check("a virtual voice keeps time, frames passed in 0.5 s", all[100].timeSamples - before, "frames", v => Math.Abs(v - 24000) < 900, "24000");
            foreach (var a in all) a.isPlaying.ToString(); int playing = 0; foreach (var a in all) if (a.isPlaying) playing++; Check("all report playing", playing, "", v => v == 200, "200"); s.End();
            // A burst of 300 one-shots in one frame must neither throw nor lose the slot pool.
            s = new Stage(); var gun = s.Source(null); for (int i = 0; i < 300; i++) gun.PlayOneShot(clip, 0.1f); s.Run(0.2); Check("300 one-shots at once: real voices", AudioSystem.RealVoices, "", v => v == 64, "64"); gun.Stop(); s.Run(0.2); Check("after Stop: voices", AudioSystem.RealVoices + AudioSystem.Mixer.Active, "", v => v == 0, "0"); s.End();
        }

        static void Timing()
        {
            Title("Timing"); var s = new Stage(); var c = new float[4800]; c[0] = 0.9f; var tick = Clip(c, 1, Rate); var src = s.Source(tick); long now = AudioSystem.Mixer.Clock; src.PlayScheduled((now + 10007) / (double)Rate); s.Run(0.4); var l = s.Take(0); int at = 0; for (int i = 1; i < l.Length; i++) if (Math.Abs(l[i]) > Math.Abs(l[at])) at = i;
            Check("PlayScheduled lands on frame", at - AudioSystem.Mixer.LimiterLatency, "", v => v == 10007, "10007"); s.End();
            s = new Stage(); src = s.Source(Clip(Sine(200, 24000, Rate), 1, Rate)); src.Play(); s.Run(0.25); Check("time after 0.25 s", src.time, "s", v => Math.Abs(v - 0.25) < 0.018, "0.25"); src.time = 0.4f; s.Run(0.05); Check("time after jumping to 0.4 s and 0.05 s more", src.time, "s", v => Math.Abs(v - 0.45) < 0.02, "0.45"); s.Run(0.1); Check("ends by itself", src.isPlaying ? 1 : 0, "", v => v == 0, "0"); s.End();
        }

        // ---------------------------------------------------------------- files

        static void Streams(string folder)
        {
            Title("Ogg Vorbis"); if (folder == null || !Directory.Exists(folder)) { Console.WriteLine("  no folder with .ogg files given, skipped"); return; }
            foreach (string path in Directory.GetFiles(folder, "*.ogg"))
            {
                var bytes = File.ReadAllBytes(path); string name = Path.GetFileNameWithoutExtension(path); if (!OggInfo.Read(bytes, out int ch, out int hz, out long frames)) { Check(name + " header", 0, "", v => false, "readable"); continue; }
                var sound = new VorbisSound(bytes); var clock = Stopwatch.StartNew(); var pcm = sound.Decode(); double ms = clock.Elapsed.TotalMilliseconds; Check(name + ": quick header agrees with the decoder", (ch == sound.Channels && hz == sound.Rate && frames == sound.Frames) ? 1 : 0, "", v => v == 1, "1"); Console.WriteLine("       " + name + ": " + ch + " ch, " + hz + " Hz, " + (frames / (double)hz).ToString("0.00") + " s, decoded in " + ms.ToString("0") + " ms");
                string reference = Path.ChangeExtension(path, ".f32"); if (File.Exists(reference))
                {
                    var raw = File.ReadAllBytes(reference); var f = new float[raw.Length / 4]; Buffer.BlockCopy(raw, 0, f, 0, raw.Length); int n = Math.Min(f.Length, pcm.Pcm16.Length); double e = 0, p = 0; for (int i = 0; i < n; i++) { double d = pcm.Pcm16[i] / 32768.0 - f[i]; e += d * d; p += f[i] * (double)f[i]; }
                    Check(name + ": difference from ffmpeg's decoder", 10 * Math.Log10(e / n), "dBFS", v => v < -88, "< -88 (dither)"); Check(name + ": length against ffmpeg", pcm.Pcm16.Length - f.Length, "samples", v => v == 0, "0");
                }
                // The same clip streamed and preloaded must sound the same, across the loop point too.
                var stage = new Stage(); var a = stage.Source(AudioClip.FromOgg(name, bytes), true); a.clip.LoadAudioData(); a.Play(); double len = Math.Min(3.0, frames / (double)hz * 1.5); stage.Run(len); var whole = stage.Take(0); stage.End();
                stage = new Stage(); a = stage.Source(null, true); a.clip = AudioClip.FromOgg(name, bytes); a.clip.pcm = null; a.Play(); stage.Run(len); var streamed = stage.Take(0); stage.End(); double diff = 0; for (int i = 0; i < whole.Length; i++) diff = Math.Max(diff, Math.Abs(whole[i] - streamed[i])); Check(name + ": streamed against preloaded, largest difference", Db(diff), "dBFS", v => v < -80, "< -80"); Check(name + ": stream underruns", StreamSource.Underruns, "", v => v == 0, "0");
            }
        }

        static void Cost()
        {
            Title("Cost"); var s = new Stage(); var rng = new System.Random(9); var noise = new float[Rate]; for (int i = 0; i < noise.Length; i++) noise[i] = (float)rng.NextDouble() * 0.1f - 0.05f; var clip = Clip(noise, 1, 44100);
            for (int i = 0; i < 64; i++) { var src = s.Source(clip, true, 1f); src.pitch = 0.8f + 0.01f * i; src.transform.position = new Vector3(i - 32, 0, 5); src.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 3000; src.Play(); }
            s.Run(0.5); var block = new float[512]; AudioSystem.Render(block); long before = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew(); for (int i = 0; i < 1875; i++) AudioSystem.Mixer.Run(block); double ms = clock.Elapsed.TotalMilliseconds; long after = GC.GetAllocatedBytesForCurrentThread();
            Check("64 pitched, placed and filtered voices, cost of 10 s of sound", ms, "ms", v => v < 2500, "< 2500 here"); Check("bytes allocated by the mixer meanwhile", after - before, "B", v => v == 0, "0"); AudioSystem.Update(1f / 60f); before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 100; i++) AudioSystem.Update(1f / 60f); after = GC.GetAllocatedBytesForCurrentThread(); Check("bytes allocated by 100 game-side updates", after - before, "B", v => v == 0, "0"); s.End();
        }

        // ---------------------------------------------------------------- something to listen to

        /// <summary>Synthesised test mix, no assets: wind, an engine that revs, a car passing, thunder, a door closing on it all.</summary>
        static void Demo(string outDir, string oggFolder)
        {
            Title("Test mix"); string path = Path.Combine(outDir, "mix.wav"); var full = Mix(true); using (var w = new WavWriter(path)) w.Write(full); var l = Channel(full, 0);
            Console.WriteLine("  wrote " + path + ", peak " + Db(Peak(l)).ToString("0.0") + " dBFS, rms " + Db(Rms(l)).ToString("0.0") + " dBFS");
            // Wind and thunder are noise, which a click meter cannot tell from clicks; the engines have nothing above 3 kHz.
            var bare = Channel(Mix(false), 0); Check("same scene without the noise sounds: loudest leftover above 7 kHz", Db(Click(bare, 2000, bare.Length)), "dB", v => v < -56, "< -56");
        }

        static float[] Mix(bool noise)
        {
            var s = new Stage(); var rng = new System.Random(3); int n = Rate * 6; var wind = new float[n * 2]; double[] st = new double[4];
            for (int i = 0; i < n; i++)
                for (int c = 0; c < 2; c++)
                {
                    double w = rng.NextDouble() * 2 - 1; st[c * 2] += (w - st[c * 2]) * 0.03; st[c * 2 + 1] += (st[c * 2] - st[c * 2 + 1]) * 0.05; wind[i * 2 + c] = (float)(st[c * 2 + 1] * 2.2 * (1 + 0.5 * Math.Sin(2 * Math.PI * i / n * 3 + c)));
                }
            var engine = new float[Rate]; for (int i = 0; i < Rate; i++) { double t = i / (double)Rate, x = 0; for (int h = 1; h < 24; h++) x += Math.Sin(2 * Math.PI * 45 * h * t + h * h) / Math.Pow(h, 1.1) * (h % 4 == 0 ? 1.5 : 0.6); engine[i] = (float)(x * 0.16); }
            var boom = new float[Rate * 4]; double lp = 0, lp2 = 0; for (int i = 0; i < boom.Length; i++) { double t = i / (double)Rate, e = Math.Exp(-t * 1.1) * (1 + 0.8 * Math.Sin(t * 17) * Math.Exp(-t)) * Math.Min(1, t * 200); lp += ((rng.NextDouble() * 2 - 1) - lp) * 0.05; lp2 += (lp - lp2) * 0.04; boom[i] = (float)(lp2 * 9 * e); }
            var bed = s.Source(Clip(wind, 2, Rate, "wind"), true); bed.volume = noise ? 0.5f : 0f; bed.Play(); var car = s.Source(Clip(engine, 1, Rate, "engine"), true); car.volume = 0.45f; car.Play();
            var pass = s.Source(Clip(engine, 1, Rate, "passing"), true, 1f); pass.dopplerLevel = 1f; pass.minDistance = 4; pass.pitch = 1.4f; pass.transform.position = new Vector3(3, 0, 90);
            var thunder = s.Source(Clip(boom, 1, Rate, "thunder"), false, 1f); thunder.minDistance = 300; thunder.transform.position = new Vector3(-200, 80, 100); bool struck = !noise, started = false, shut = false; var door = s.Ears.gameObject.AddComponent<AudioLowPassFilter>(); door.enabled = false;
            s.Run(12, t =>
            {
                car.pitch = 0.8f + 0.9f * Mathf.Clamp01((float)t / 4) - 0.6f * Mathf.Clamp01((float)(t - 5));
                if (t > 3) { if (!started) { started = true; pass.Play(); } pass.transform.position = new Vector3(3, 0, 90 - 32 * (float)(t - 3)); }
                if (t > 6.5 && !struck) { struck = true; thunder.Play(); }
                if (t > 8.5 && !shut) { shut = true; door.enabled = true; door.cutoffFrequency = 700; }
            });
            var all = s.Out.ToArray(); s.End(); return all;
        }
    }
}
