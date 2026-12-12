// Every sound in Worldsmith is made from numbers at start-up, so the app ships no audio files and
// every sound fits the paper world: a quill scratch, paper folding up, a soft pop as a building
// unfolds, rain on a page, and a small chime when the villagers wave. Same seed, same sound.
using System;

namespace Worldsmith.Core.Audio
{
    public enum PaperSound { Scratch, Fold, Pop, Chime, Rain }

    public static class PaperSynth
    {
        public const int SampleRate = 44100;
        public const float Peak = 0.8f;

        public static float Seconds(PaperSound sound)
        {
            switch (sound)
            {
                case PaperSound.Scratch: return 0.12f;
                case PaperSound.Fold: return 0.35f;
                case PaperSound.Pop: return 0.18f;
                case PaperSound.Chime: return 1.4f;
                case PaperSound.Rain: return 3f;
                default: throw new ArgumentOutOfRangeException(nameof(sound));
            }
        }

        /// <summary>Mono samples in [-Peak, Peak]. Rain loops without a click; the rest fade to silence.</summary>
        public static float[] Make(PaperSound sound, int seed = 1, int sampleRate = SampleRate)
        {
            var n = Math.Max(1, (int)(Seconds(sound) * sampleRate));
            var rng = new Random(seed * 7919 + (int)sound);
            float[] s;
            switch (sound)
            {
                case PaperSound.Scratch: s = Scratch(n, sampleRate, rng); break;
                case PaperSound.Fold: s = Fold(n, sampleRate, rng); break;
                case PaperSound.Pop: s = Pop(n, sampleRate, rng); break;
                case PaperSound.Chime: s = Chime(n, sampleRate); break;
                default: s = Rain(n, sampleRate, rng); break;
            }
            Normalize(s);
            return s;
        }

        // Bright, short noise with a fast attack: a nib catching the grain.
        private static float[] Scratch(int n, int rate, Random rng)
        {
            var s = new float[n];
            var hp = new HighPass(2500f, rate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Attack(i, rate, 0.004f) * (float)Math.Pow(1f - t, 2.2f);
                float grain = rng.NextDouble() < 0.3 ? 1f : 0.35f;
                s[i] = hp.Next(Noise(rng)) * env * grain;
            }
            return s;
        }

        // Crinkles: a run of tiny clicks of falling density over band-passed noise, as a sheet lifts and creases.
        private static float[] Fold(int n, int rate, Random rng)
        {
            var s = new float[n];
            var bp = new BandPass(1800f, 1.2f, rate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = Attack(i, rate, 0.01f) * (float)Math.Pow(1f - t, 1.6f);
                float density = 0.02f + 0.08f * (1f - t);
                float click = rng.NextDouble() < density ? (float)(rng.NextDouble() * 2 - 1) * 2.5f : 0f;
                s[i] = (bp.Next(Noise(rng)) * 0.6f + click) * env;
            }
            return s;
        }

        // A soft low thump that bends up a little: card stock springing upright.
        private static float[] Pop(int n, int rate, Random rng)
        {
            var s = new float[n];
            double phase = 0;
            var lp = new LowPass(3000f, rate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float f = 140f + 160f * t;
                phase += 2 * Math.PI * f / rate;
                float env = Attack(i, rate, 0.002f) * (float)Math.Exp(-t * 7f);
                float body = (float)Math.Sin(phase);
                float snap = i < rate * 0.006f ? lp.Next(Noise(rng)) * 0.8f : 0f;
                s[i] = (body + snap) * env;
            }
            return s;
        }

        // Two bell partials a fifth apart, decaying slowly: the village waves hello.
        private static float[] Chime(int n, int rate)
        {
            var s = new float[n];
            double[] freqs = { 880, 1320, 2217 };
            float[] amps = { 1f, 0.5f, 0.18f };
            float[] decays = { 3.2f, 4.5f, 7f };
            for (int i = 0; i < n; i++)
            {
                double time = (double)i / rate;
                float t = (float)i / n;
                float v = 0f;
                for (int k = 0; k < freqs.Length; k++)
                    v += amps[k] * (float)(Math.Sin(2 * Math.PI * freqs[k] * time) * Math.Exp(-t * decays[k]));
                s[i] = v * Attack(i, rate, 0.003f) * (1f - t * t);
            }
            return s;
        }

        // Soft pink-ish noise with scattered drops; the end is crossfaded into the start so it loops cleanly.
        private static float[] Rain(int n, int rate, Random rng)
        {
            int fade = Math.Min(n / 4, rate / 4);
            var raw = new float[n + fade];
            var lp = new LowPass(2200f, rate);
            for (int i = 0; i < raw.Length; i++)
            {
                float drop = rng.NextDouble() < 0.0015 ? (float)(rng.NextDouble() * 2 - 1) * 3f : 0f;
                raw[i] = lp.Next(Noise(rng)) * 0.7f + drop;
            }
            var s = new float[n];
            Array.Copy(raw, s, n);
            for (int i = 0; i < fade; i++)
            {
                float w = (float)i / fade;
                s[i] = raw[n + i] * (1f - w) + raw[i] * w;
            }
            return s;
        }

        private static float Noise(Random rng) => (float)(rng.NextDouble() * 2 - 1);

        private static float Attack(int i, int rate, float seconds)
        {
            float a = seconds * rate;
            return a <= 0 || i >= a ? 1f : i / a;
        }

        private static void Normalize(float[] s)
        {
            float max = 0f;
            foreach (var v in s) max = Math.Max(max, Math.Abs(v));
            if (max <= 0f) return;
            float k = Peak / max;
            for (int i = 0; i < s.Length; i++) s[i] *= k;
        }

        private sealed class LowPass
        {
            private readonly float _a; private float _y;
            public LowPass(float cutoff, int rate) { var rc = 1f / (2f * (float)Math.PI * cutoff); var dt = 1f / rate; _a = dt / (rc + dt); }
            public float Next(float x) { _y += _a * (x - _y); return _y; }
        }

        private sealed class HighPass
        {
            private readonly float _a; private float _y, _x;
            public HighPass(float cutoff, int rate) { var rc = 1f / (2f * (float)Math.PI * cutoff); var dt = 1f / rate; _a = rc / (rc + dt); }
            public float Next(float x) { _y = _a * (_y + x - _x); _x = x; return _y; }
        }

        // RBJ biquad band-pass, constant peak gain.
        private sealed class BandPass
        {
            private readonly float _b0, _b2, _a1, _a2; private float _x1, _x2, _y1, _y2;
            public BandPass(float centre, float q, int rate)
            {
                double w = 2 * Math.PI * centre / rate, alpha = Math.Sin(w) / (2 * q), a0 = 1 + alpha;
                _b0 = (float)(alpha / a0); _b2 = (float)(-alpha / a0);
                _a1 = (float)(-2 * Math.Cos(w) / a0); _a2 = (float)((1 - alpha) / a0);
            }
            public float Next(float x)
            {
                float y = _b0 * x + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y; return y;
            }
        }
    }
}
