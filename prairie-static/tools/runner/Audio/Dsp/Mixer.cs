using System;
using System.Threading;

namespace PrairieStatic.Runner.Audio
{
    /// <summary>What the game wants a voice to sound like right now. Written by the game thread, read by the mixer at every block, always approached smoothly.</summary>
    public struct VoiceTarget
    {
        /// <summary>Source frames per output frame.</summary>
        public float Step;
        /// <summary>Gain matrix, source channel to output side.</summary>
        public float LL, LR, RL, RR;
        public float LowCutoff, LowQ, HighCutoff, HighQ;
        public bool Low, High, Loop, Hold;
        /// <summary>Skips the filters on the listener.</summary>
        public bool Direct;
    }

    /// <summary>
    /// The mixer: a fixed pool of voices summed into a stereo bus, listener filters, master volume and a limiter. Run() is called by exactly one thread and
    /// does not allocate, lock or wait. The game talks to it through a command ring and plain per-voice targets.
    /// </summary>
    public sealed class Mixer
    {
        public const int Rate = 48000, Slots = 96, Block = 256;
        enum State { Idle, Playing }
        enum Op : byte { Start, Stop }

        sealed class Voice
        {
            public VoiceTarget Target;      // game thread
            public SampleSource Source; public State State; public int Generation;
            public double Pos; public long Wait, StopAt, End; public bool FadeIn, Ending, Started;
            public float Step, LL, LR, RL, RR, Env;
            public SvFilter LowL, LowR, HighL, HighR; public bool LowOn, HighOn;
            public long Published;          // position bits for the game thread
            public int Finished;            // generation that has ended
        }
        struct Command { public Op Op; public int Slot, Generation; public SampleSource Source; public double Pos; public long StartAt; public bool FadeIn; public VoiceTarget Target; }

        readonly Voice[] voices = new Voice[Slots];
        readonly Command[] ring = new Command[1024]; int head, tail;
        readonly float[] srcL, srcR, outL = new float[Block], outR = new float[Block], bus = new float[Block * 2], direct = new float[Block * 2];
        readonly Limiter limiter = new Limiter(Rate);
        SvFilter mLowL, mLowR, mHighL, mHighR; bool mLowOn, mHighOn;
        long clock; float master = 1f;
        readonly float[] tap = new float[8192 * 2]; int tapAt;

        /// <summary>Listener settings, written by the game thread.</summary>
        public float MasterVolume = 1f; public VoiceTarget Listener;
        public float LowestLimiterGain { get => limiter.LowestGain; set => limiter.LowestGain = value; }
        public int LimiterLatency => limiter.LatencyFrames;
        /// <summary>Output frames produced so far.</summary>
        public long Clock => Volatile.Read(ref clock);
        public int Active { get; private set; }
        public int Dropped;

        public Mixer()
        {
            for (int i = 0; i < Slots; i++) voices[i] = new Voice();
            int widest = (int)(Block * SincBank.Limit * 1.2f) + SincBank.WidestTaps + 16; srcL = new float[widest]; srcR = new float[widest];
        }

        // ---------------------------------------------------------------- game thread

        /// <summary>Claims a voice. Returns -1 when all slots are busy (fade-out tails included).</summary>
        public int Start(SampleSource source, double pos, long startAt, bool fadeIn, in VoiceTarget target, out int generation)
        {
            generation = 0;
            for (int i = 0; i < Slots; i++)
            {
                var v = voices[i];
                if (Volatile.Read(ref v.Finished) != v.Generation) continue;
                generation = v.Generation + 1; v.Generation = generation; v.Target = target; Volatile.Write(ref v.Published, BitConverter.DoubleToInt64Bits(pos));
                Send(new Command { Op = Op.Start, Slot = i, Generation = generation, Source = source, Pos = pos, StartAt = startAt, FadeIn = fadeIn, Target = target });
                return i;
            }
            return -1;
        }
        public void Set(int slot, in VoiceTarget target) => voices[slot].Target = target;
        /// <summary>Fades the voice out over a few milliseconds, from the given output frame on.</summary>
        public void Stop(int slot, int generation, long at = 0) => Send(new Command { Op = Op.Stop, Slot = slot, Generation = generation, StartAt = at });
        public bool Playing(int slot, int generation) => voices[slot].Generation == generation && Volatile.Read(ref voices[slot].Finished) != generation;
        /// <summary>Unwrapped source position in frames.</summary>
        public double Position(int slot) => BitConverter.Int64BitsToDouble(Volatile.Read(ref voices[slot].Published));

        void Send(in Command c)
        {
            int t = tail, next = (t + 1) & (ring.Length - 1);
            int spins = 0; while (next == Volatile.Read(ref head)) { if (++spins > 200) { Dropped++; return; } Thread.Sleep(1); }
            ring[t] = c; Volatile.Write(ref tail, next);
        }

        /// <summary>Copies the most recent master output for meters. channel 0 is left.</summary>
        public void Recent(float[] dst, int channel)
        {
            int n = tap.Length / 2, at = Volatile.Read(ref tapAt);
            for (int i = 0; i < dst.Length; i++) dst[i] = tap[(((at - dst.Length + i) % n + n) % n) * 2 + (channel & 1)];
        }

        // ---------------------------------------------------------------- mixing thread

        /// <summary>Produces interleaved stereo.</summary>
        public unsafe void Run(Span<float> output)
        {
            int frames = output.Length / 2;
            fixed (float* o = output)
                for (int done = 0; done < frames;) { int n = Math.Min(Block, frames - done); RunBlock(o + done * 2, n); done += n; }
        }

        unsafe void RunBlock(float* o, int n)
        {
            TakeCommands();
            fixed (float* b = bus, d = direct)
            {
                new Span<float>(b, n * 2).Clear(); new Span<float>(d, n * 2).Clear(); int active = 0;
                for (int i = 0; i < Slots; i++) if (voices[i].State == State.Playing) { active++; RunVoice(voices[i], b, d, n); }
                Active = active;
                Master(b, d, o, n);
            }
            Volatile.Write(ref clock, clock + n);
        }

        void TakeCommands()
        {
            int h = head, t = Volatile.Read(ref tail);
            while (h != t)
            {
                ref var c = ref ring[h]; var v = voices[c.Slot];
                if (c.Op == Op.Start)
                {
                    v.Source = c.Source; v.Pos = c.Pos; v.Wait = Math.Max(0, c.StartAt - clock); v.StopAt = long.MaxValue; v.FadeIn = c.FadeIn; v.Ending = v.Started = false; v.End = c.Source.Frames;
                    v.Step = c.Target.Step; v.Env = 0; v.LowOn = c.Target.Low; v.HighOn = c.Target.High; v.LowL.Reset(v.LowOn); v.LowR.Reset(v.LowOn); v.HighL.Reset(v.HighOn); v.HighR.Reset(v.HighOn); v.State = State.Playing;
                }
                else if (v.State == State.Playing && c.Generation == v.Generation) { if (c.StartAt <= clock) v.Ending = true; else v.StopAt = c.StartAt; }
                c.Source = null; h = (h + 1) & (ring.Length - 1);
            }
            Volatile.Write(ref head, h);
        }

        void Finish(Voice v) { v.State = State.Idle; v.Source = null; Volatile.Write(ref v.Finished, v.Generation); }

        // Envelope and gain easing. 5 ms fades are inaudible as fades but remove every click.
        const float FadeFrames = Rate * 0.005f;
        static readonly float GainEase = 1f - MathF.Exp(-Block / (Rate * 0.007f));

        unsafe void RunVoice(Voice v, float* bus, float* direct, int n)
        {
            var t = v.Target; int from = 0;
            if (clock + n > v.StopAt) v.Ending = true;
            if (v.Wait > 0)
            {
                if (v.Ending) { Finish(v); return; }
                if (v.Wait >= n) { v.Wait -= n; return; }
                from = (int)v.Wait; v.Wait = 0;
            }
            if (!v.Started)
            {
                if (!v.Source.Ready && !v.Ending) return;
                v.Started = true; v.LL = t.LL; v.LR = t.LR; v.RL = t.RL; v.RR = t.RR; v.Step = t.Step; v.Env = v.FadeIn ? 0f : 1f;
            }
            // Fade in, out, or hold. A held voice keeps its place.
            float envGoal = v.Ending || t.Hold ? 0f : 1f;
            if (envGoal == 0f && v.Env <= 0f)
            {
                if (v.Ending) Finish(v);
                return;
            }
            int count = n - from; float ease = n == Block ? GainEase : 1f - MathF.Exp(-count / (Rate * 0.007f));
            float env0 = v.Env, env1 = envGoal > env0 ? MathF.Min(envGoal, env0 + count / FadeFrames) : MathF.Max(envGoal, env0 - count / FadeFrames);

            float step0 = v.Step, step1 = step0 + (Math.Clamp(t.Step, 0.0001f, SincBank.Limit) - step0) * ease, slope = (step1 - step0) / count;
            var bank = SincBank.For(MathF.Max(step0, step1)); int half = bank.Taps / 2;
            long ip = (long)Math.Floor(v.Pos); double frac = v.Pos - ip, travel = step0 * (double)count + slope * 0.5 * count * (count - 1.0);
            int need = (int)Math.Ceiling(frac + travel) + bank.Taps + 2; if (need > srcL.Length) need = srcL.Length;
            bool stereo = v.Source.Channels > 1; long len = Math.Max(1, v.Source.Frames);
            // Switching a loop off lets the current pass play out.
            if (t.Loop) v.End = long.MaxValue; else if (v.End == long.MaxValue) v.End = (ip / len + 1) * len;
            fixed (float* sl = srcL, sr = srcR, ol = outL, or = outR)
            {
                v.Source.Read(ip - (half - 1), need, sl, sr, v.End);
                bool plain = step0 == 1f && step1 == 1f && frac == 0;
                if (plain) { Copy(sl + half - 1, ol, count); if (stereo) Copy(sr + half - 1, or, count); }
                else { bank.Run(sl, frac, step0, slope, ol, count); if (stereo) bank.Run(sr, frac, step0, slope, or, count); }
                if (v.LowOn |= t.Low) { bool a = v.LowL.Run(ol, count, false, t.Low, t.LowCutoff, t.LowQ, Rate); if (stereo) a |= v.LowR.Run(or, count, false, t.Low, t.LowCutoff, t.LowQ, Rate); v.LowOn = a; }
                if (v.HighOn |= t.High) { bool a = v.HighL.Run(ol, count, true, t.High, t.HighCutoff, t.HighQ, Rate); if (stereo) a |= v.HighR.Run(or, count, true, t.High, t.HighCutoff, t.HighQ, Rate); v.HighOn = a; }

                float ll = v.LL, lr = v.LR, rl = v.RL, rr = v.RR;
                v.LL += (t.LL - ll) * ease; v.LR += (t.LR - lr) * ease; v.RL += (t.RL - rl) * ease; v.RR += (t.RR - rr) * ease;
                float* d = (t.Direct ? direct : bus) + from * 2; float inv = 1f / count;
                float a0 = ll * env0, a1 = lr * env0, b0 = rl * env0, b1 = rr * env0;
                float da0 = (v.LL * env1 - a0) * inv, da1 = (v.LR * env1 - a1) * inv, db0 = (v.RL * env1 - b0) * inv, db1 = (v.RR * env1 - b1) * inv;
                if (stereo) for (int i = 0; i < count; i++) { a0 += da0; a1 += da1; b0 += db0; b1 += db1; float x = ol[i], y = or[i]; d[i * 2] += x * a0 + y * b0; d[i * 2 + 1] += x * a1 + y * b1; }
                else for (int i = 0; i < count; i++) { a0 += da0; a1 += da1; float x = ol[i]; d[i * 2] += x * a0; d[i * 2 + 1] += x * a1; }
            }
            v.Env = env1; v.Step = step1; v.Pos += step0 * (double)count + slope * 0.5 * count * (double)count;
            if (step0 == 1f && step1 == 1f && frac == 0) v.Pos = ip + count;
            v.Source.Advance((long)v.Pos - SincBank.WidestTaps);
            Volatile.Write(ref v.Published, BitConverter.DoubleToInt64Bits(v.Pos));
            if (v.Pos - half > v.End || (v.Ending && env1 <= 0f)) Finish(v);
        }

        static unsafe void Copy(float* s, float* d, int n) => Buffer.MemoryCopy(s, d, n * 4L, n * 4L);

        unsafe void Master(float* b, float* d, float* o, int n)
        {
            var t = Listener; float goal = Math.Clamp(MasterVolume, 0f, 4f), g = master, next = g + (goal - g) * (1f - MathF.Exp(-n / (Rate * 0.02f))); master = next;
            if ((mLowOn |= t.Low) | (mHighOn |= t.High))
                fixed (float* l = outL, r = outR)
                {
                    for (int i = 0; i < n; i++) { l[i] = b[i * 2]; r[i] = b[i * 2 + 1]; }
                    if (mLowOn) mLowOn = mLowL.Run(l, n, false, t.Low, t.LowCutoff, t.LowQ, Rate) | mLowR.Run(r, n, false, t.Low, t.LowCutoff, t.LowQ, Rate);
                    if (mHighOn) mHighOn = mHighL.Run(l, n, true, t.High, t.HighCutoff, t.HighQ, Rate) | mHighR.Run(r, n, true, t.High, t.HighCutoff, t.HighQ, Rate);
                    for (int i = 0; i < n; i++) { b[i * 2] = l[i]; b[i * 2 + 1] = r[i]; }
                }
            float dg = (next - g) / n;
            for (int i = 0; i < n; i++) { g += dg; o[i * 2] = (b[i * 2] + d[i * 2]) * g; o[i * 2 + 1] = (b[i * 2 + 1] + d[i * 2 + 1]) * g; }
            limiter.Run(o, n);
            int cap = tap.Length / 2, at = tapAt;
            for (int i = 0; i < n; i++) { tap[at * 2] = o[i * 2]; tap[at * 2 + 1] = o[i * 2 + 1]; if (++at == cap) at = 0; }
            Volatile.Write(ref tapAt, at);
        }
    }
}
