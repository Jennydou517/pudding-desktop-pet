using System;
using System.IO;
using System.Media;

namespace Pudding
{
    public sealed class DesktopSounds : IDisposable
    {
        private const int SampleRate = 22050;
        private readonly SoundPlayer[] keys = new SoundPlayer[4];
        private readonly SoundPlayer[] clicks = new SoundPlayer[3];
        private SoundPlayer active;
        private int nextKey;
        private bool enabled;

        public DesktopSounds(bool enabled)
        {
            this.enabled = enabled;
            for (int i = 0; i < keys.Length; i++)
                keys[i] = CreateSound(440 + i * 34, 110 + i * 13, true);
            clicks[0] = CreateSound(730, 217, false);
            clicks[1] = CreateSound(860, 253, false);
            clicks[2] = CreateSound(570, 269, false);
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                if (enabled == value) return;
                enabled = value;
                if (!enabled && active != null) active.Stop();
            }
        }

        public void Play(InputKind kind)
        {
            if (!enabled) return;
            SoundPlayer sound;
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
            try
            {
                sound.Play();
                active = sound;
            }
            catch (InvalidOperationException)
            {
                // Keep the pet responsive when Windows audio playback is unavailable.
            }
        }

        public void Dispose()
        {
            if (active != null) active.Stop();
            foreach (SoundPlayer key in keys) Release(key);
            foreach (SoundPlayer click in clicks) Release(click);
        }

        private static void Release(SoundPlayer sound)
        {
            sound.Stream.Dispose();
            sound.Dispose();
        }

        private static SoundPlayer CreateSound(double pitch, int seed, bool keyboard)
        {
            short[] samples = Render(pitch, seed, keyboard);
            var wave = new MemoryStream(44 + samples.Length * 2);
            using (var writer = new BinaryWriter(wave, System.Text.Encoding.ASCII, true))
            {
                writer.Write(new[] { 'R', 'I', 'F', 'F' });
                writer.Write(36 + samples.Length * 2);
                writer.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { 'd', 'a', 't', 'a' });
                writer.Write(samples.Length * 2);
                foreach (short sample in samples) writer.Write(sample);
            }
            wave.Position = 0;
            var player = new SoundPlayer(wave);
            player.Load();
            return player;
        }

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
