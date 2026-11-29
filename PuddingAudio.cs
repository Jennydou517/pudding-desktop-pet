using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Pudding
{
    public sealed class DesktopSounds : IDisposable
    {
        private const int SampleRate = 22050;
        private const int BufferSamples = 220;
        private const int SamplesPerKey = 1792;
        private const uint CallbackEvent = 0x00050000;
        private readonly object gate = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly PcmMixer mixer = new PcmMixer();
        private readonly short[][] keys = new short[4][];
        private readonly short[][] clicks = new short[3][];
        private Thread worker;
        private DateTime retryAfter;
        private int nextKey;
        private int resetVersion;
        private bool enabled;
        private bool disposed;

        public DesktopSounds(bool enabled, string keyboardRecording)
        {
            this.enabled = enabled;
            if (!LoadKeyboardRecording(keyboardRecording))
                for (int i = 0; i < keys.Length; i++) keys[i] = Render(440 + i * 34, 110 + i * 13, true);
            clicks[0] = Render(730, 217, false);
            clicks[1] = Render(860, 253, false);
            clicks[2] = Render(570, 269, false);
        }

        private bool LoadKeyboardRecording(string path)
        {
            try
            {
                using (var reader = new BinaryReader(File.OpenRead(path)))
                {
                    // The bundled WAV stores four equal-length, independently playable clips.
                    byte[] header = reader.ReadBytes(44);
                    int bytes = keys.Length * SamplesPerKey * sizeof(short);
                    if (header.Length != 44 || reader.BaseStream.Length != 44 + bytes ||
                        Encoding.ASCII.GetString(header, 0, 4) != "RIFF" ||
                        Encoding.ASCII.GetString(header, 8, 8) != "WAVEfmt " ||
                        BitConverter.ToInt32(header, 16) != 16 || BitConverter.ToInt16(header, 20) != 1 ||
                        BitConverter.ToInt16(header, 22) != 1 || BitConverter.ToInt32(header, 24) != SampleRate ||
                        BitConverter.ToInt16(header, 34) != 16 || Encoding.ASCII.GetString(header, 36, 4) != "data" ||
                        BitConverter.ToInt32(header, 40) != bytes)
                        return false;

                    for (int i = 0; i < keys.Length; i++)
                    {
                        var clip = new short[SamplesPerKey];
                        for (int j = 0; j < clip.Length; j++) clip[j] = reader.ReadInt16();
                        keys[i] = clip;
                    }
                    return true;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public bool Enabled
        {
            get { lock (gate) return enabled; }
            set
            {
                lock (gate)
                {
                    if (disposed || enabled == value) return;
                    enabled = value;
                    if (!enabled)
                    {
                        mixer.Clear();
                        resetVersion++;
                    }
                    wake.Set();
                }
            }
        }

        public void PlayKey()
        {
            Play(InputKind.Key);
        }

        public void Play(InputKind kind)
        {
            lock (gate)
            {
                if (!enabled || disposed || DateTime.UtcNow < retryAfter) return;
                short[] sound;
                switch (kind)
                {
                    case InputKind.LeftClick: sound = clicks[0]; break;
                    case InputKind.RightClick: sound = clicks[1]; break;
                    case InputKind.MiddleClick: sound = clicks[2]; break;
                    default:
                        sound = keys[nextKey];
                        nextKey = (nextKey + 1) % keys.Length;
                        break;
                }
                mixer.Add(sound);
                if (worker == null)
                {
                    worker = new Thread(PlayOnWorker) { IsBackground = true, Name = "Pudding audio" };
                    worker.Start();
                }
                wake.Set();
            }
        }

        public void Dispose()
        {
            Thread running;
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                running = worker;
                wake.Set();
            }
            if (running != null) running.Join();
            wake.Dispose();
        }

        private void PlayOnWorker()
        {
            IntPtr output = IntPtr.Zero;
            try
            {
                var format = new WaveFormat
                {
                    Tag = 1, Channels = 1, Rate = SampleRate, BytesPerSecond = SampleRate * 2,
                    BlockAlignment = 2, BitsPerSample = 16
                };
                output = OpenOutput(format);
                using (var first = new PlaybackBuffer(output))
                using (var second = new PlaybackBuffer(output))
                {
                    try { StreamAudio(output, new[] { first, second }); }
                    finally { waveOutReset(output); }
                }
            }
            catch (InvalidOperationException)
            {
                // The endpoint may be missing or disconnected. Try again on a later keystroke.
            }
            finally
            {
                if (output != IntPtr.Zero) waveOutClose(output);
                lock (gate)
                {
                    mixer.Clear();
                    retryAfter = DateTime.UtcNow.AddSeconds(2);
                    worker = null;
                }
            }
        }

        private IntPtr OpenOutput(WaveFormat format)
        {
            IntPtr output;
            if (waveOutOpen(out output, uint.MaxValue, ref format, wake.SafeWaitHandle.DangerousGetHandle(),
                IntPtr.Zero, CallbackEvent) != 0)
                throw new InvalidOperationException("Windows sound output is unavailable.");
            return output;
        }

        private void StreamAudio(IntPtr output, PlaybackBuffer[] buffers)
        {
            int version = 0;
            while (true)
            {
                int currentVersion;
                lock (gate)
                {
                    if (disposed) return;
                    currentVersion = resetVersion;
                }
                if (version != currentVersion)
                {
                    waveOutReset(output);
                    version = currentVersion;
                }
                foreach (PlaybackBuffer buffer in buffers)
                {
                    if (!buffer.IsAvailable) continue;
                    lock (gate)
                    {
                        if (!enabled || resetVersion != version || !mixer.HasSound) break;
                        mixer.Fill(buffer.Samples);
                    }
                    buffer.Submit();
                }
                wake.WaitOne();
            }
        }

        private sealed class PcmMixer
        {
            private const int MinimumAttackSpacing = SampleRate / 85;
            private readonly List<Voice> voices = new List<Voice>();
            private long cursor;
            private long nextAttack;

            public bool HasSound { get { return voices.Count > 0; } }

            public void Add(short[] samples)
            {
                long start = Math.Max(cursor, nextAttack);
                voices.Add(new Voice(start, samples));
                nextAttack = start + MinimumAttackSpacing;
            }

            public void Clear()
            {
                voices.Clear();
                nextAttack = cursor;
            }

            public void Fill(short[] output)
            {
                for (int i = 0; i < output.Length; i++)
                {
                    int combined = 0;
                    long position = cursor + i;
                    foreach (Voice voice in voices)
                    {
                        long offset = position - voice.Start;
                        if (offset >= 0 && offset < voice.Samples.Length)
                            combined += voice.Samples[(int)offset];
                    }
                    output[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, combined));
                }
                cursor += output.Length;
                for (int i = voices.Count - 1; i >= 0; i--)
                    if (voices[i].Start + voices[i].Samples.Length <= cursor) voices.RemoveAt(i);
            }

            private sealed class Voice
            {
                public readonly long Start;
                public readonly short[] Samples;

                public Voice(long start, short[] samples)
                {
                    Start = start;
                    Samples = samples;
                }
            }
        }

        private sealed class PlaybackBuffer : IDisposable
        {
            private const int HeaderDone = 1;
            private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(WaveHeader));
            private static readonly int FlagsOffset = (int)Marshal.OffsetOf(typeof(WaveHeader), "Flags");
            private readonly IntPtr output;
            private readonly IntPtr header;
            private GCHandle pin;
            private bool queued;
            public readonly short[] Samples = new short[BufferSamples];

            public PlaybackBuffer(IntPtr output)
            {
                this.output = output;
                pin = GCHandle.Alloc(Samples, GCHandleType.Pinned);
                header = Marshal.AllocHGlobal((int)HeaderSize);
                Marshal.StructureToPtr(new WaveHeader
                {
                    Data = pin.AddrOfPinnedObject(), Bytes = BufferSamples * 2
                }, header, false);
                if (waveOutPrepareHeader(output, header, HeaderSize) != 0)
                {
                    Marshal.FreeHGlobal(header);
                    pin.Free();
                    throw new InvalidOperationException("Windows could not prepare a sound buffer.");
                }
            }

            public bool IsAvailable { get { return !queued || (Marshal.ReadInt32(header, FlagsOffset) & HeaderDone) != 0; } }

            public void Submit()
            {
                if (waveOutWrite(output, header, HeaderSize) != 0)
                    throw new InvalidOperationException("Windows could not play a sound buffer.");
                queued = true;
            }

            public void Dispose()
            {
                waveOutUnprepareHeader(output, header, HeaderSize);
                Marshal.FreeHGlobal(header);
                pin.Free();
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort Tag, Channels;
            public uint Rate, BytesPerSecond;
            public ushort BlockAlignment, BitsPerSample, ExtraBytes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public uint Bytes, Recorded;
            public UIntPtr User;
            public uint Flags, Loops;
            public IntPtr Next;
            public UIntPtr Reserved;
        }

        [DllImport("winmm.dll")]
        private static extern uint waveOutOpen(out IntPtr output, uint device, ref WaveFormat format,
            IntPtr callback, IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern uint waveOutPrepareHeader(IntPtr output, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveOutUnprepareHeader(IntPtr output, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveOutWrite(IntPtr output, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern uint waveOutReset(IntPtr output);

        [DllImport("winmm.dll")]
        private static extern uint waveOutClose(IntPtr output);

        private static short[] Render(double pitch, int seed, bool keyboard)
        {
            double duration = keyboard ? .075 : .091;
            double releaseDelay = keyboard ? .032 : .047;
            var samples = new short[(int)(SampleRate * duration)];
            var random = new Random(seed);
            double lowNoise = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)SampleRate;
                double noise = random.NextDouble() * 2 - 1;
                lowNoise += .28 * (noise - lowNoise);
                double highNoise = noise - lowNoise;
                double press = Strike(t, pitch, lowNoise, highNoise, keyboard);
                double release = .31 * Strike(t - releaseDelay, pitch * 1.37, lowNoise, highNoise, keyboard);
                double fade = Math.Min(1, (samples.Length - i - 1) / 110.0);
                double signal = Math.Max(-1, Math.Min(1, .68 * (press + release) * fade));
                samples[i] = (short)Math.Round(signal * short.MaxValue);
            }
            return samples;
        }

        private static double Strike(double t, double pitch, double lowNoise, double highNoise, bool keyboard)
        {
            if (t <= 0) return 0;
            double attack = Math.Min(1, t * 3600);
            double bass = Math.Sin(2 * Math.PI * pitch * t) * Math.Exp(-t * (keyboard ? 135 : 250));
            double snap = (.42 * highNoise + .33 * Math.Sin(2 * Math.PI * pitch * 3.1 * t)) * Math.Exp(-t * 420);
            return attack * (bass * (keyboard ? .42 : .23) + snap + lowNoise * .42 * Math.Exp(-t * 215));
        }
    }
}
