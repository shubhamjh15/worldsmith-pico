// The loudness ceiling on the finished soundtrack: the level of every tenth of a second against the median tenth of
// the whole film, on two meters, each against its own median. Stereo power (Meter.Stereo: the RMS of each channel) is
// what a pair of speakers or headphones plays; the mono fold-down (Meter.Mono: the RMS of (L+R)/2) is what a phone's
// one speaker plays, and what round 14's judges measured. The two differ: a one-shot placed in the middle over a wide,
// decorrelated bed stands about 3 dB higher on the fold-down than on stereo power, so round 15 (A1) measured +6.3 dB at
// most on stereo power and +8.2 dB on the fold-down (0:24.0, 1:33.5). FilmMix holds each one-shot as it starts against
// the film's median so far, which is no ceiling on the mix: a one-shot over a bed that swells, two sounds at once, or
// the median of the film's first minute let round 14's mix stand +9.1 dB over its median at 1:34.4 (A2). Trim takes the
// finished mix and lowers every window over OverDb on either meter back under it on both: the gain each window needs
// is found on windows a HopSeconds apart, comes down over AttackSeconds before the loud moment and goes back up over
// ReleaseSeconds after it, so it never clips, pumps or clicks. Loudest reports the loudest windows left on one meter,
// and Worst the loudest on either, for the film's loudness report and its gate (GateDb, on both).
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Audio
{
    public static class MixCeiling
    {
        /// <summary>How a tenth of a second's level is measured: stereo power (the RMS of every channel's samples), or the
        /// mono fold-down (the RMS of the channels' mean, (L+R)/2 for stereo). One channel measures the same either way.</summary>
        public enum Meter { Stereo, Mono }

        /// <summary>Seconds of sound each level is measured over: a tenth, as the judges measure.</summary>
        public const double WindowSeconds = 0.1;

        /// <summary>The most a tenth of a second may stand over the film's median (dB) once trimmed.</summary>
        public const double OverDb = 7.0;

        /// <summary>The gate: the film fails if a tenth of a second still stands more than this over its median (dB).</summary>
        public const double GateDb = 7.5;

        /// <summary>Trim aims this far under OverDb (dB), so a window measured a little off the hop still lands under it.</summary>
        public const double AimUnderDb = 0.2;

        /// <summary>Seconds between the windows Trim measures (sliding windows of WindowSeconds).</summary>
        public const double HopSeconds = 0.005;

        /// <summary>Seconds between the windows Loudest reports on: twice the hop, so every one is a window Trim held.</summary>
        public const double ReportHopSeconds = 0.01;

        /// <summary>Seconds the trim's gain comes down over before a loud window.</summary>
        public const double AttackSeconds = 0.01;

        /// <summary>Seconds the trim's gain goes back up over after a loud window.</summary>
        public const double ReleaseSeconds = 0.05;

        /// <summary>A window quieter than this (RMS) is silence: no part of the median.</summary>
        public const double Silent = 1e-5;

        /// <summary>
        /// The film's median level: the median RMS (each channel) of its tenths of a second end to end, counting only those
        /// that aren't silent. 0 when there is no such tenth.
        /// </summary>
        public static double Median(float[] interleaved, int channels, int sampleRate) =>
            Median(interleaved, channels, sampleRate, Meter.Stereo);

        /// <summary>The film's median level on <paramref name="meter"/>, as Median measures it on stereo power.</summary>
        public static double Median(float[] interleaved, int channels, int sampleRate, Meter meter)
        {
            if (interleaved == null || channels < 1 || sampleRate <= 0) return 0.0;
            var sums = Sums(interleaved, channels, meter);
            var frames = sums.Length - 1;
            var w = Window(sampleRate);
            var levels = new List<double>();
            for (var s = 0; s + w <= frames; s += w)
            {
                var level = Level(sums, s, w, channels, meter);
                if (level > Silent) levels.Add(level);
            }
            if (levels.Count == 0) return 0.0;
            levels.Sort();
            var mid = levels.Count / 2;
            return levels.Count % 2 == 1 ? levels[mid] : 0.5 * (levels[mid - 1] + levels[mid]);
        }

        /// <summary>
        /// Lowers, in place, every tenth of a second that stands more than <paramref name="overDb"/> over the film's median
        /// on either meter (stereo power and the mono fold-down, each against its own median, measured before anything is
        /// lowered) to just under it on both, on smooth gain ramps. A meter whose median is silence (a fold-down that
        /// cancels) is not held. Returns how many measured windows were over at first (0 leaves the samples exactly as
        /// they were).
        /// </summary>
        public static int Trim(float[] interleaved, int channels, int sampleRate, double overDb = OverDb) =>
            Trim(interleaved, channels, sampleRate, null, overDb);

        /// <summary>
        /// Trim with a line of each window's own: <paramref name="underDb"/>, given a window's first frame (windows of
        /// WindowSeconds), says how far under <paramref name="overDb"/> that window is held (0 or less, or no function,
        /// holds it at overDb as Trim does). The medians are measured once, before anything is lowered, so lowering one
        /// window never moves another's line. BeatLevel.Hold uses it to set the film's beats by intent under the ceiling.
        /// </summary>
        public static int Trim(float[] interleaved, int channels, int sampleRate, Func<int, double> underDb, double overDb = OverDb)
        {
            if (interleaved == null || channels < 1 || sampleRate <= 0) return 0;
            var frames = interleaved.Length / channels;
            var w = Window(sampleRate);
            if (frames < w) return 0;
            var meters = channels > 1 ? new[] { Meter.Stereo, Meter.Mono } : new[] { Meter.Stereo };
            var limits = new double[meters.Length];
            var lines = new double[meters.Length];
            var held = false;
            for (var m = 0; m < meters.Length; m++)
            {
                var median = Median(interleaved, channels, sampleRate, meters[m]);
                if (median <= Silent) { lines[m] = double.PositiveInfinity; continue; }
                held = true;
                limits[m] = median * Math.Pow(10.0, (overDb - AimUnderDb) / 20.0);
                lines[m] = median * Math.Pow(10.0, overDb / 20.0);
            }
            if (!held) return 0;
            var hop = Math.Max(1, (int)Math.Round(HopSeconds * sampleRate));
            var first = 0;
            var sums = new double[meters.Length][];
            for (var pass = 0; pass < 4; pass++)
            {
                for (var m = 0; m < meters.Length; m++) sums[m] = Sums(interleaved, channels, meters[m]);
                var need = new float[frames];
                for (var i = 0; i < frames; i++) need[i] = 1f;
                var over = 0;
                foreach (var s in Starts(frames, w, hop))
                {
                    // Only a window over the line on a meter is trimmed, to the aim just under it on that meter (and, as one
                    // gain lowers both, the lower of the two meters' gains); one just over the aim is left be. Every frame
                    // of a trimmed window gets its need or less, so one pass lands every measured window under both lines;
                    // the next pass only confirms it.
                    var g = 1.0;
                    var under = underDb != null ? underDb(s) : 0.0;
                    var lower = under > 0.0 && !double.IsNaN(under) && !double.IsInfinity(under) ? Math.Pow(10.0, -under / 20.0) : 1.0;
                    for (var m = 0; m < meters.Length; m++)
                    {
                        var level = Level(sums[m], s, w, channels, meters[m]);
                        if (level > lines[m] * lower) g = Math.Min(g, limits[m] * lower / level);
                    }
                    if (g >= 1.0) continue;
                    over++;
                    var gf = (float)g;
                    for (var i = s; i < s + w; i++) if (gf < need[i]) need[i] = gf;
                }
                if (pass == 0) first = over;
                if (over == 0) break;
                ApplyGain(interleaved, channels, sampleRate, need);
            }
            return first;
        }

        /// <summary>
        /// The loudest tenths of a second, in dB over <paramref name="median"/>, loudest first: windows ReportHopSeconds
        /// apart, at most <paramref name="count"/> of them and each at least <paramref name="apartSeconds"/> from a louder
        /// one, as (dB, first frame). Empty when the median is silence.
        /// </summary>
        public static List<(double db, int frame)> Loudest(float[] interleaved, int channels, int sampleRate, double median,
                                                            int count = 5, double apartSeconds = 0.3) =>
            Loudest(interleaved, channels, sampleRate, median, Meter.Stereo, count, apartSeconds);

        /// <summary>The loudest tenths of a second on <paramref name="meter"/>, against <paramref name="median"/> (that meter's
        /// own: Median with the same meter), as Loudest reports them on stereo power.</summary>
        public static List<(double db, int frame)> Loudest(float[] interleaved, int channels, int sampleRate, double median,
                                                            Meter meter, int count = 5, double apartSeconds = 0.3)
        {
            var result = new List<(double, int)>();
            if (interleaved == null || channels < 1 || sampleRate <= 0 || median <= Silent || count <= 0) return result;
            var sums = Sums(interleaved, channels, meter);
            var frames = sums.Length - 1;
            var w = Window(sampleRate);
            if (frames < w) return result;
            var hop = Math.Max(1, (int)Math.Round(ReportHopSeconds * sampleRate));
            var all = new List<(double level, int frame)>();
            foreach (var s in Starts(frames, w, hop)) all.Add((Level(sums, s, w, channels, meter), s));
            all.Sort((a, b) => b.level.CompareTo(a.level));
            var apart = (int)Math.Round(Math.Max(0.0, apartSeconds) * sampleRate);
            foreach (var (level, frame) in all)
            {
                if (result.Count >= count) break;
                var near = false;
                foreach (var (_, f) in result) if (Math.Abs(f - frame) < apart) { near = true; break; }
                if (near) continue;
                result.Add((20.0 * Math.Log10(Math.Max(level, 1e-12) / median), frame));
            }
            return result;
        }

        /// <summary>
        /// The loudest tenth of a second on either meter, each against its own median: (dB over that median, its first
        /// frame, the meter). (0, 0, Stereo) when both medians are silence. What the film's gate (GateDb) holds.
        /// </summary>
        public static (double db, int frame, Meter meter) Worst(float[] interleaved, int channels, int sampleRate)
        {
            var worst = (db: 0.0, frame: 0, meter: Meter.Stereo);
            var found = false;
            var meters = channels > 1 ? new[] { Meter.Stereo, Meter.Mono } : new[] { Meter.Stereo };
            foreach (var meter in meters)
            {
                var median = Median(interleaved, channels, sampleRate, meter);
                var top = Loudest(interleaved, channels, sampleRate, median, meter, 1);
                if (top.Count == 0 || (found && top[0].db <= worst.db)) continue;
                worst = (top[0].db, top[0].frame, meter);
                found = true;
            }
            return worst;
        }

        private static int Window(int sampleRate) => Math.Max(1, (int)Math.Round(WindowSeconds * sampleRate));

        /// <summary>Window starts a hop apart, and one more ending on the last frame so the end is measured too.</summary>
        private static IEnumerable<int> Starts(int frames, int w, int hop)
        {
            var s = 0;
            for (; s + w <= frames; s += hop) yield return s;
            if (s - hop + w < frames && frames >= w) yield return frames - w;
        }

        /// <summary>Running sums of each frame's energy, from 0: on stereo power the squares of all its channels, on the
        /// mono fold-down the square of their mean. Non-numbers count as silence.</summary>
        private static double[] Sums(float[] interleaved, int channels, Meter meter)
        {
            var frames = interleaved.Length / channels;
            var sums = new double[frames + 1];
            for (var i = 0; i < frames; i++)
            {
                var e = 0.0;
                var mean = 0.0;
                for (var c = 0; c < channels; c++)
                {
                    var v = interleaved[i * channels + c];
                    if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                    e += v * (double)v;
                    mean += v;
                }
                if (meter == Meter.Mono)
                {
                    mean /= channels;
                    e = mean * mean;
                }
                sums[i + 1] = sums[i] + e;
            }
            return sums;
        }

        private static double Level(double[] sums, int start, int w, int channels, Meter meter) =>
            Math.Sqrt(Math.Max(0.0, sums[start + w] - sums[start]) / ((double)w * (meter == Meter.Mono ? 1 : channels)));

        /// <summary>
        /// Applies, in place, a smooth gain that is at or under each frame's need: it starts down AttackSeconds early
        /// (a sliding minimum over the frames ahead), climbs back over ReleaseSeconds, and is averaged over the attack, so
        /// each frame still gets its own need or less (every frame averaged into it already held that need or less).
        /// </summary>
        private static void ApplyGain(float[] interleaved, int channels, int sampleRate, float[] need)
        {
            var frames = need.Length;
            var look = Math.Max(1, (int)Math.Round(AttackSeconds * sampleRate));
            var rise = 1f / Math.Max(1f, (float)(ReleaseSeconds * sampleRate));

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

            var held = new float[frames];
            var g = 1f;
            for (var i = 0; i < frames; i++)
            {
                g = Math.Min(ahead[i], g + rise);
                held[i] = g;
            }

            double sum = 0.0;
            for (var i = 0; i < frames; i++)
            {
                sum += held[i];
                if (i >= look) sum -= held[i - look];
                var gain = (float)(sum / Math.Min(i + 1, look));
                if (gain >= 1f) continue;
                for (var c = 0; c < channels; c++) interleaved[i * channels + c] *= gain;
            }
        }
    }
}
