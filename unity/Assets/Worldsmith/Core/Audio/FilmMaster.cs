// The last step of the filmed demo's soundtrack. In order:
// - sanitise: a sample that isn't a number becomes silence, and anything wildly past full scale is clamped;
// - a DC blocker (a gentle second-order high-pass at 20 Hz), so an offset or a sub-sonic drift can't eat headroom
//   or turn into a thump when the video's encoder starts and stops it;
// - one gain change that brings the whole programme to the target loudness (-16 LUFS, a gentle level for an online
//   video);
// - a true-peak limiter for the few moments (a chime, the rain starting) that would then go past the ceiling. Peaks
//   are found between the samples as well as on them (4x oversampled, as BS.1770 measures true peak), because a
//   lossy encoder rebuilds the waveform and a peak that falls between two samples comes back as an over. The
//   limiter looks 5 ms ahead and lowers the gain smoothly before a peak arrives, then lets it back up over about
//   80 ms, so nothing clips and nothing clicks; on a soundtrack this quiet it rarely does anything at all.
// After the DC blocker the programme is faded in over 30 ms from its first sound and out over 30 ms into its last.
// Flaws checks a recording before it is used at all, and lists every flaw it has: a take with a clipped, stuck,
// silent or offset stretch is refused, so the mastering can't quietly hide a broken take under the limiter. The
// mastered result is checked again as the 16-bit file will hold it (Quantise16), where a decaying tail that is not
// quite zero in floats is the silence it really is.
using System;

namespace Worldsmith.Core.Audio
{
    public static class FilmMaster
    {
        public const double TargetLufs = -16.0;
        /// <summary>
        /// The true-peak ceiling in dBTP. Round 10's master held -1.54 dBTP and 256 kbps AAC still rang a needle-sharp
        /// paper click up to +0.3 dBTP (the film's gate is -1 dBTP), so the ceiling leaves 2 dB for the encoder.
        /// </summary>
        public const double CeilingDbtp = -3.0;
        /// <summary>Highest true-peak (and so sample) value after mastering: -3 dBTP.</summary>
        public const float Ceiling = 0.7079f;
        /// <summary>Corner of the DC blocker, Hz: well under anything the soundtrack means to play.</summary>
        public const double DcCorner = 20.0;
        /// <summary>Oversampling used to find peaks between samples.</summary>
        public const int Oversample = 4;

        /// <summary>
        /// A mastered copy of interleaved stereo (or any channel count): sanitised, DC removed, loudness brought to
        /// the target, true peaks held under the ceiling. Silence comes back as silence. loudness is the result's
        /// integrated loudness.
        /// </summary>
        public static float[] Master(float[] interleaved, int channels, int sampleRate, out double loudness,
                                     double target = TargetLufs, float ceiling = Ceiling)
        {
            if (interleaved == null) throw new ArgumentNullException(nameof(interleaved));
            var clean = Sanitise(interleaved);
            BlockDc(clean, channels, sampleRate);
            FadeEnds(clean, channels, sampleRate);
            var before = Loudness.Integrated(clean, channels, sampleRate);
            if (double.IsNegativeInfinity(before))
            {
                loudness = before;
                return clean;
            }

            // The limiter takes a little loudness off the loudest moments, so measure again and make it up once.
            var gainDb = target - before;
            float[] result = null;
            loudness = before;
            for (var pass = 0; pass < 3; pass++)
            {
                result = Scale(clean, Loudness.Gain(gainDb));
                Limit(result, channels, sampleRate, ceiling);
                loudness = Loudness.Integrated(result, channels, sampleRate);
                var off = target - loudness;
                if (Math.Abs(off) < 0.2) break;
                gainDb += off;
            }
            return result;
        }

        /// <summary>
        /// A copy with every non-finite sample made silent and every sample clamped to +-4 (about +12 dBFS), so one
        /// broken value can't swing the loudness measure or the limiter.
        /// </summary>
        public static float[] Sanitise(float[] samples)
        {
            var result = new float[samples.Length];
            for (var i = 0; i < samples.Length; i++)
            {
                var v = samples[i];
                result[i] = float.IsNaN(v) || float.IsInfinity(v) ? 0f : v > 4f ? 4f : v < -4f ? -4f : v;
            }
            return result;
        }

        /// <summary>Takes DC and sub-sonic drift out of every channel, in place: a 2nd-order Butterworth high-pass.</summary>
        public static void BlockDc(float[] interleaved, int channels, int sampleRate, double corner = DcCorner)
        {
            if (channels < 1 || sampleRate < 1) throw new ArgumentOutOfRangeException(nameof(channels));
            var frames = interleaved.Length / channels;
            var k = Math.Tan(Math.PI * corner / sampleRate);
            const double q = 0.7071067811865476;
            var norm = 1.0 / (1.0 + k / q + k * k);
            var b0 = norm;
            var b1 = -2.0 * norm;
            var b2 = norm;
            var a1 = 2.0 * (k * k - 1.0) * norm;
            var a2 = (1.0 - k / q + k * k) * norm;
            for (var c = 0; c < channels; c++)
            {
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (var i = 0; i < frames; i++)
                {
                    var j = i * channels + c;
                    double x = interleaved[j];
                    var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = x; y2 = y1; y1 = y;
                    interleaved[j] = (float)y;
                }
            }
        }

        /// <summary>
        /// Holds every true peak at or under the ceiling with a smooth, look-ahead gain (in place). Material whose
        /// true peak is already under the ceiling is left exactly as it is.
        /// </summary>
        public static void Limit(float[] interleaved, int channels, int sampleRate, float ceiling = Ceiling)
        {
            var frames = interleaved.Length / channels;
            if (frames == 0) return;
            // Each pass aims a little under the ceiling where the last one left an over (the gain moves between the
            // points it was worked out at), so the result always lands under it.
            var aim = ceiling;
            for (var pass = 0; pass < 4; pass++)
            {
                var envelope = PeakEnvelope(interleaved, channels, ceiling * 0.9f);
                var peak = 0f;
                foreach (var p in envelope) peak = Math.Max(peak, p);
                if (peak <= ceiling) break;
                ApplyGain(interleaved, channels, sampleRate, envelope, aim);
                aim *= 0.995f;
            }
            // Rounding can leave a hair over on a sample; never past the ceiling.
            for (var k = 0; k < interleaved.Length; k++)
            {
                var v = interleaved[k];
                interleaved[k] = v > ceiling ? ceiling : v < -ceiling ? -ceiling : v;
            }
        }

        private static void ApplyGain(float[] interleaved, int channels, int sampleRate, float[] envelope, float ceiling)
        {
            var frames = envelope.Length;
            var look = Math.Max(1, (int)(0.005 * sampleRate));
            var release = 1f / Math.Max(1f, 0.08f * sampleRate);

            // The gain each frame needs on its own.
            var need = new float[frames];
            for (var i = 0; i < frames; i++) need[i] = envelope[i] > ceiling ? ceiling / envelope[i] : 1f;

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

            // Averaged over the look-ahead window: a smooth ramp down that still reaches each peak's own need (every
            // frame in the window before a peak already holds that peak's need or less).
            double sum = 0;
            for (var i = 0; i < frames; i++)
            {
                sum += held[i];
                if (i >= look) sum -= held[i - look];
                var gain = (float)(sum / Math.Min(i + 1, look));
                if (gain >= 1f) continue;
                for (var c = 0; c < channels; c++) interleaved[i * channels + c] *= gain;
            }
        }

        /// <summary>
        /// The true peak of interleaved samples (BS.1770-4 annex 2): the highest absolute value on the samples and
        /// between them, found by 4x oversampling. Linear; 20 log10 of it is dBTP.
        /// </summary>
        public static float TruePeak(float[] interleaved, int channels)
        {
            var peak = 0f;
            foreach (var p in PeakEnvelope(interleaved, channels, 0f)) peak = Math.Max(peak, p);
            return peak;
        }

        /// <summary>
        /// For each frame, the highest absolute value over all channels on that sample and at the three oversampled
        /// points after it (windowed-sinc interpolation). Where nothing in reach of the filter could make a point
        /// between samples come out above floor, the sample's own value is used (much quicker on quiet material).
        /// </summary>
        private static float[] PeakEnvelope(float[] interleaved, int channels, float floor)
        {
            if (channels < 1) throw new ArgumentOutOfRangeException(nameof(channels));
            var frames = interleaved.Length / channels;
            var envelope = new float[frames];
            var taps = Taps;
            const int half = TapHalf;
            var reach = new float[frames];
            for (var c = 0; c < channels; c++)
            {
                // The loudest sample the filter reaches from each frame (a sliding maximum over i - half + 1 .. i + half).
                SlidingMax(interleaved, channels, c, half, reach);
                for (var i = 0; i < frames; i++)
                {
                    var on = Math.Abs(interleaved[i * channels + c]);
                    var best = on;
                    if (i + 1 < frames && reach[i] * TapGain > floor)
                        for (var p = 1; p < Oversample; p++)
                        {
                            var h = taps[p];
                            double v = 0;
                            // x(i + p/4) = sum over n of x[n] h(i + p/4 - n), n from i - half + 1 to i + half.
                            var from = i - half + 1;
                            for (var t = 0; t < 2 * half; t++)
                            {
                                var n = from + t;
                                if (n < 0 || n >= frames) continue;
                                v += interleaved[n * channels + c] * h[t];
                            }
                            var a = (float)Math.Abs(v);
                            if (a > best) best = a;
                        }
                    if (best > envelope[i]) envelope[i] = best;
                }
            }
            return envelope;
        }

        /// <summary>For one channel, the largest |x[n]| for n from i - half + 1 to i + half, for every frame i.</summary>
        private static void SlidingMax(float[] interleaved, int channels, int c, int half, float[] result)
        {
            var frames = result.Length;
            var queue = new int[frames];
            int head = 0, tail = 0, next = 0;
            for (var i = 0; i < frames; i++)
            {
                var to = Math.Min(frames - 1, i + half);
                for (; next <= to; next++)
                {
                    var a = Math.Abs(interleaved[next * channels + c]);
                    while (tail > head && Math.Abs(interleaved[queue[tail - 1] * channels + c]) <= a) tail--;
                    queue[tail++] = next;
                }
                while (queue[head] < i - half + 1) head++;
                result[i] = Math.Abs(interleaved[queue[head] * channels + c]);
            }
        }

        private const int TapHalf = 12;
        private static readonly double[][] Taps = MakeTaps();
        /// <summary>The most any interpolation filter can amplify: the largest sum of absolute taps.</summary>
        private static readonly float TapGain = MaxTapGain();

        private static float MaxTapGain()
        {
            double most = 1;
            foreach (var h in Taps)
            {
                double sum = 0;
                foreach (var t in h) sum += Math.Abs(t);
                most = Math.Max(most, sum);
            }
            return (float)most;
        }

        /// <summary>Interpolation filters for each fractional position p/4: Hann-windowed sinc, normalised to unity at DC.</summary>
        private static double[][] MakeTaps()
        {
            var taps = new double[Oversample][];
            for (var p = 0; p < Oversample; p++)
            {
                var h = new double[2 * TapHalf];
                var frac = p / (double)Oversample;
                double sum = 0;
                for (var t = 0; t < h.Length; t++)
                {
                    var n = t - TapHalf + 1;            // sample offset from i
                    var x = frac - n;                   // distance from that sample to the point
                    var sinc = Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
                    var w = 0.5 + 0.5 * Math.Cos(Math.PI * x / (TapHalf + 0.5));
                    h[t] = sinc * w;
                    sum += h[t];
                }
                for (var t = 0; t < h.Length; t++) h[t] /= sum;
                taps[p] = h;
            }
            return taps;
        }

        /// <summary>Below this a sample is silence: it rounds to zero in a 16-bit file.</summary>
        public const float Silent = 1f / 32768f;
        /// <summary>A gap of silence longer than this (seconds) between the first and last sound is a dropout.</summary>
        public const double DropoutSeconds = 0.15;
        /// <summary>A repeated value has to be at least this loud to count as stuck (quieter, a 16-bit file holds still on its own).</summary>
        public const float StuckFloor = 0.002f;
        /// <summary>At most this many flaws are listed; the rest are counted.</summary>
        public const int MaxListed = 24;

        /// <summary>
        /// Why a recording shouldn't be used, or null if it looks sound: every flaw Flaws finds, joined with "; ".
        /// </summary>
        public static string Flaw(float[] interleaved, int channels, int sampleRate)
        {
            var flaws = Flaws(interleaved, channels, sampleRate);
            return flaws.Count == 0 ? null : string.Join("; ", flaws);
        }

        /// <summary>
        /// Every reason a recording shouldn't be used (empty if it looks sound), each once per stretch it lasts: a sample
        /// that isn't a number; a clip (a sample at full scale, or a run longer than 1 ms at 98% of it); a stuck stretch
        /// (the same audible value repeated for more than 2 ms); a dropout (silence, under one 16-bit step, for more than
        /// 150 ms between the take's first and last sound); or an offset (any 20 ms stretch whose mean is more than 0.05
        /// away from zero and makes up most of its level, which no sound above 25 Hz does). Real paper and air never do
        /// any of these. Past MaxListed flaws the rest are counted in one last line.
        /// </summary>
        public static System.Collections.Generic.List<string> Flaws(float[] interleaved, int channels, int sampleRate)
        {
            var flaws = new System.Collections.Generic.List<string>();
            if (interleaved == null) { flaws.Add("no samples"); return flaws; }
            if (channels < 1 || sampleRate < 1) throw new ArgumentOutOfRangeException(nameof(channels));
            var frames = interleaved.Length / channels;
            var clipRun = Math.Max(1, sampleRate / 1000);
            var stuckRun = Math.Max(2, sampleRate / 500);
            var silentRun = Math.Max(2, (int)(DropoutSeconds * sampleRate));
            var window = Math.Max(1, sampleRate / 50);
            var more = 0;
            void Add(string flaw)
            {
                if (flaws.Count < MaxListed) flaws.Add(flaw);
                else more++;
            }
            for (var c = 0; c < channels; c++)
            {
                // Where the take starts and stops sounding, so leading and trailing silence aren't called dropouts.
                int first = -1, last = -1;
                for (var i = 0; i < frames; i++)
                {
                    var v = interleaved[i * channels + c];
                    if (!(Math.Abs(v) < Silent)) { if (first < 0) first = i; last = i; } // NaN counts as sounding
                }

                int hot = 0, same = 1, zero = 0;
                bool broken = false, full = false, offset = false;
                double mean = 0, power = 0;
                var prev = float.NaN;
                for (var i = 0; i < frames; i++)
                {
                    var raw = interleaved[i * channels + c];
                    var finite = !float.IsNaN(raw) && !float.IsInfinity(raw);
                    if (!finite)
                    {
                        if (!broken) Add($"a non-finite sample in channel {c + 1} at {Seconds(i, sampleRate)}");
                        broken = true;
                    }
                    else broken = false;
                    var v = finite ? raw : 0f;
                    var a = Math.Abs(v);
                    if (a >= 0.999f)
                    {
                        if (!full) Add($"a full-scale sample ({v:F3}) in channel {c + 1} at {Seconds(i, sampleRate)}");
                        full = true;
                    }
                    else full = false;
                    hot = a >= 0.98f ? hot + 1 : 0;
                    if (hot == clipRun + 1) Add($"clipping in channel {c + 1} from {Seconds(i - hot + 1, sampleRate)}");
                    same = finite && v == prev ? same + 1 : 1;
                    prev = finite ? v : float.NaN;
                    if (a >= StuckFloor && same == stuckRun + 1) Add($"a stuck value ({v:F4}) in channel {c + 1} from {Seconds(i - same + 1, sampleRate)}");
                    zero = finite && a < Silent && i > first && i < last ? zero + 1 : 0;
                    if (zero == silentRun + 1) Add($"a dropout to digital silence in channel {c + 1} from {Seconds(i - zero + 1, sampleRate)}");
                    mean += v;
                    power += (double)v * v;
                    if (i >= window)
                    {
                        var gone = interleaved[(i - window) * channels + c];
                        if (float.IsNaN(gone) || float.IsInfinity(gone)) gone = 0f;
                        mean -= gone;
                        power -= (double)gone * gone;
                    }
                    if (i < window - 1) continue;
                    var m = mean / window;
                    var rms = Math.Sqrt(Math.Max(0.0, power / window));
                    var off = Math.Abs(m) > 0.05 && Math.Abs(m) > 0.7 * rms;
                    if (off && !offset) Add($"a DC offset ({m:F3}) in channel {c + 1} at {Seconds(i - window + 1, sampleRate)}");
                    offset = off;
                }
            }
            if (more > 0) flaws.Add($"and {more} more");
            return flaws;
        }

        /// <summary>
        /// A copy as a 16-bit file will hold it (each sample clamped to -1..1 and rounded to a 16-bit step, as Wav
        /// writes it), so the last check can look at the soundtrack that ships rather than at the floats before it.
        /// </summary>
        public static float[] Quantise16(float[] samples)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            var result = new float[samples.Length];
            for (var i = 0; i < samples.Length; i++)
            {
                var v = samples[i];
                if (float.IsNaN(v)) v = 0f;
                v = v > 1f ? 1f : v < -1f ? -1f : v;
                result[i] = (float)Math.Round(v * 32767f) / 32767f;
            }
            return result;
        }

        /// <summary>Ramp in and out of a whole programme, in seconds: no click on the film's first or last sound.</summary>
        public const double EdgeSeconds = 0.03;

        /// <summary>
        /// Fades the programme in over EdgeSeconds from its first sound and out over EdgeSeconds into its last (in
        /// place), so it neither starts nor stops with a step, whatever lead-in or padding surrounds it.
        /// </summary>
        public static void FadeEnds(float[] interleaved, int channels, int sampleRate, double seconds = EdgeSeconds)
        {
            if (interleaved == null || channels < 1 || sampleRate < 1) return;
            var frames = interleaved.Length / channels;
            int first = -1, last = -1;
            for (var i = 0; i < frames; i++)
                for (var c = 0; c < channels; c++)
                    if (Math.Abs(interleaved[i * channels + c]) >= Silent) { if (first < 0) first = i; last = i; break; }
            if (first < 0) return;
            var ramp = Math.Max(1, (int)(seconds * sampleRate));
            for (var i = 0; i < ramp && first + i <= last; i++)
            {
                var k = (float)i / ramp;
                for (var c = 0; c < channels; c++) interleaved[(first + i) * channels + c] *= k;
            }
            for (var i = 0; i < ramp && last - i >= first; i++)
            {
                var k = (float)i / ramp;
                for (var c = 0; c < channels; c++) interleaved[(last - i) * channels + c] *= k;
            }
        }

        private static string Seconds(int frame, int rate) => $"{frame / (double)rate:F2} s";

        private static float[] Scale(float[] samples, float gain)
        {
            var result = new float[samples.Length];
            for (var i = 0; i < samples.Length; i++) result[i] = samples[i] * gain;
            return result;
        }
    }
}
