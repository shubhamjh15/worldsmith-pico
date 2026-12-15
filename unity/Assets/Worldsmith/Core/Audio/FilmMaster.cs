// The last step of the filmed demo's soundtrack: one gain change that brings the whole programme to the target
// loudness (about -16 LUFS, a gentle level for an online video), and a transparent peak limiter for the few
// moments (a chime, the rain starting) that would then go past the ceiling. The limiter looks 5 ms ahead and
// lowers the gain smoothly before a peak arrives, then lets it back up over about 80 ms, so nothing clips and
// nothing clicks; on a soundtrack this quiet it rarely does anything at all.
using System;

namespace Worldsmith.Core.Audio
{
    public static class FilmMaster
    {
        public const double TargetLufs = -16.0;
        /// <summary>Highest sample value after mastering: -1 dBFS.</summary>
        public const float Ceiling = 0.891f;

        /// <summary>
        /// A mastered copy of interleaved stereo (or any channel count): loudness brought to the target, peaks held
        /// under the ceiling. Silence comes back as silence. loudness is the result's integrated loudness.
        /// </summary>
        public static float[] Master(float[] interleaved, int channels, int sampleRate, out double loudness,
                                     double target = TargetLufs, float ceiling = Ceiling)
        {
            if (interleaved == null) throw new ArgumentNullException(nameof(interleaved));
            var before = Loudness.Integrated(interleaved, channels, sampleRate);
            if (double.IsNegativeInfinity(before))
            {
                loudness = before;
                return (float[])interleaved.Clone();
            }

            // The limiter takes a little loudness off the loudest moments, so measure again and make it up once.
            var gainDb = target - before;
            float[] result = null;
            loudness = before;
            for (var pass = 0; pass < 3; pass++)
            {
                result = Scale(interleaved, Loudness.Gain(gainDb));
                Limit(result, channels, sampleRate, ceiling);
                loudness = Loudness.Integrated(result, channels, sampleRate);
                var off = target - loudness;
                if (Math.Abs(off) < 0.2) break;
                gainDb += off;
            }
            return result;
        }

        /// <summary>Holds every sample at or under the ceiling with a smooth, look-ahead gain (in place).</summary>
        public static void Limit(float[] interleaved, int channels, int sampleRate, float ceiling = Ceiling)
        {
            var frames = interleaved.Length / channels;
            if (frames == 0) return;
            var look = Math.Max(1, (int)(0.005 * sampleRate));
            var release = 1f / Math.Max(1f, 0.08f * sampleRate);

            // The gain each frame needs on its own.
            var need = new float[frames];
            for (var i = 0; i < frames; i++)
            {
                var peak = 0f;
                for (var c = 0; c < channels; c++) peak = Math.Max(peak, Math.Abs(interleaved[i * channels + c]));
                need[i] = peak > ceiling ? ceiling / peak : 1f;
            }

            // The lowest need over the next `look` frames (a sliding minimum), so the gain is already down when a peak arrives.
            var ahead = new float[frames];
            var queue = new int[frames];
            int head = 0, tail = 0;
            for (var i = frames - 1; i >= 0; i--)
            {
                while (tail > head && need[queue[tail - 1]] >= need[i]) tail--;
                queue[tail++] = i;
                while (queue[head] > i + look - 1) head++;
                ahead[i] = need[queue[head]];
            }

            // Back up slowly after a peak.
            var held = new float[frames];
            var g = 1f;
            for (var i = 0; i < frames; i++)
            {
                g = Math.Min(ahead[i], g + release);
                held[i] = g;
            }

            // Averaged over the look-ahead window: a smooth ramp down that still reaches each peak's own need.
            double sum = 0;
            for (var i = 0; i < frames; i++)
            {
                sum += held[i];
                if (i >= look) sum -= held[i - look];
                var gain = (float)(sum / Math.Min(i + 1, look));
                for (var c = 0; c < channels; c++)
                {
                    var k = i * channels + c;
                    var v = interleaved[k] * gain;
                    // Rounding can leave a hair over; never past the ceiling.
                    interleaved[k] = v > ceiling ? ceiling : v < -ceiling ? -ceiling : v;
                }
            }
        }

        private static float[] Scale(float[] samples, float gain)
        {
            var result = new float[samples.Length];
            for (var i = 0; i < samples.Length; i++) result[i] = samples[i] * gain;
            return result;
        }
    }
}
