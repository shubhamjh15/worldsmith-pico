// Programme loudness as broadcast and streaming measure it (ITU-R BS.1770-4, the LUFS of EBU R128): the
// signal is K-weighted (a high shelf for the head, a high-pass for the ear), its power is taken in 400 ms blocks
// that overlap by 75%, blocks quieter than -70 LUFS are dropped, then blocks more than 10 LU below the rest,
// and what is left is averaged. The filmed demo's soundtrack is set to about -16 LUFS with it, so it plays at a
// comfortable level next to other videos without anyone turning it up or down.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Audio
{
    public static class Loudness
    {
        public const double AbsoluteGate = -70.0;
        public const double RelativeGate = -10.0;

        /// <summary>
        /// Integrated loudness in LUFS of interleaved samples (channels weighted 1, as for left and right).
        /// Negative infinity for silence or for a signal shorter than one 400 ms block.
        /// </summary>
        public static double Integrated(float[] interleaved, int channels, int sampleRate)
        {
            if (interleaved == null || channels < 1 || sampleRate < 8000) throw new ArgumentException("Need samples, at least one channel and a real sample rate.");
            var frames = interleaved.Length / channels;
            var block = (int)Math.Round(0.4 * sampleRate);
            var step = (int)Math.Round(0.1 * sampleRate);
            if (frames < block) return double.NegativeInfinity;

            // K-weighted power per sample, summed over channels.
            var power = new double[frames];
            for (var c = 0; c < channels; c++)
            {
                var shelf = Shelf(sampleRate);
                var high = HighPass(sampleRate);
                for (var i = 0; i < frames; i++)
                {
                    var y = high.Next(shelf.Next(interleaved[i * channels + c]));
                    power[i] += y * y;
                }
            }

            // Running sum, so each block's mean is two lookups.
            var sum = new double[frames + 1];
            for (var i = 0; i < frames; i++) sum[i + 1] = sum[i] + power[i];
            var blocks = new List<double>();
            for (var start = 0; start + block <= frames; start += step)
                blocks.Add((sum[start + block] - sum[start]) / block);

            var gated = new List<double>();
            foreach (var z in blocks) if (Lufs(z) > AbsoluteGate) gated.Add(z);
            if (gated.Count == 0) return double.NegativeInfinity;
            var relative = Lufs(Mean(gated)) + RelativeGate;
            var kept = new List<double>();
            foreach (var z in gated) if (Lufs(z) > relative) kept.Add(z);
            return kept.Count == 0 ? double.NegativeInfinity : Lufs(Mean(kept));
        }

        /// <summary>The highest absolute sample value (sample peak, not true peak).</summary>
        public static float Peak(float[] samples)
        {
            var peak = 0f;
            if (samples == null) return peak;
            foreach (var s in samples) { var a = Math.Abs(s); if (a > peak) peak = a; }
            return peak;
        }

        /// <summary>Decibels to a linear gain.</summary>
        public static float Gain(double db) => (float)Math.Pow(10.0, db / 20.0);

        private static double Lufs(double meanSquare) => meanSquare <= 0 ? double.NegativeInfinity : -0.691 + 10.0 * Math.Log10(meanSquare);

        private static double Mean(List<double> values)
        {
            var total = 0.0;
            foreach (var v in values) total += v;
            return total / values.Count;
        }

        // The two K-weighting stages for any sample rate (the standard gives them at 48 kHz; these are the
        // analogue prototypes they come from, so 44.1 kHz and others measure the same).
        private static Biquad Shelf(int rate)
        {
            const double gainDb = 3.999843853973347, q = 0.7071752369554196, fc = 1681.974450955533;
            var k = Math.Tan(Math.PI * fc / rate);
            var vh = Math.Pow(10.0, gainDb / 20.0);
            var vb = Math.Pow(vh, 0.4996667741545416);
            var a0 = 1.0 + k / q + k * k;
            return new Biquad((vh + vb * k / q + k * k) / a0, 2.0 * (k * k - vh) / a0, (vh - vb * k / q + k * k) / a0,
                              2.0 * (k * k - 1.0) / a0, (1.0 - k / q + k * k) / a0);
        }

        private static Biquad HighPass(int rate)
        {
            const double q = 0.5003270373238773, fc = 38.13547087602444;
            var k = Math.Tan(Math.PI * fc / rate);
            var a0 = 1.0 + k / q + k * k;
            return new Biquad(1.0, -2.0, 1.0, 2.0 * (k * k - 1.0) / a0, (1.0 - k / q + k * k) / a0);
        }

        private sealed class Biquad
        {
            private readonly double _b0, _b1, _b2, _a1, _a2;
            private double _x1, _x2, _y1, _y2;

            public Biquad(double b0, double b1, double b2, double a1, double a2) { _b0 = b0; _b1 = b1; _b2 = b2; _a1 = a1; _a2 = a2; }

            public double Next(double x)
            {
                var y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
                return y;
            }
        }
    }
}
