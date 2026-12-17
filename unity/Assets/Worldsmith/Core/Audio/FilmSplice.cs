// Where the film's soundtrack is joined. The capture mixes every frame, filmed or not, so its sounds keep in step,
// and keeps only the filmed frames' sound: where frames ran unfilmed between two shots (a room being built, a world's
// ink blot, villagers walking home), the kept sound jumps from the last kept frame straight to the next, and whatever
// was sounding (a bed's loop, a rise ringing on) is spliced mid-wave. Round 14 (A1) heard two of those splices click:
// a 0.355 step on the cut's own sample at 1:32.8 where the largest step in the 50 ms before was 0.061, and 0.15
// against 0.019 at 1:29.7. Crossfade joins them as an editor would, with an equal-power crossfade over
// CrossfadeSeconds from what would have followed the last kept frame (the first unkept frame's sound, which the mix
// made anyway) into the next kept one, so the join starts exactly where the old sound was and the new one swells in
// under it. Click is the film's gate on every cut: the step on the cut's sample against the largest step in the
// BeforeSeconds before it.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Audio
{
    public static class FilmSplice
    {
        /// <summary>Seconds a splice is crossfaded over: 15 ms, inside the 10 to 20 ms an editor would use.</summary>
        public const double CrossfadeSeconds = 0.015;

        /// <summary>Seconds before a cut whose largest sample step the cut's own step is measured against.</summary>
        public const double BeforeSeconds = 0.05;

        /// <summary>A cut's step more than this many times the largest step before it is a click.</summary>
        public const double MostStepRatio = 3.0;

        /// <summary>
        /// A step this small is no click whatever came before it (about -34 dBFS): a cut out of near silence into a quiet
        /// sound steps more than three times nothing without anything to hear. Round 14's clicks stepped 0.09 to 0.355.
        /// </summary>
        public const float QuietStep = 0.02f;

        /// <summary>
        /// Joins a splice in place: the frames of <paramref name="interleaved"/> from frame <paramref name="at"/> on swell
        /// in over <paramref name="seconds"/> on an equal-power curve (sine), while <paramref name="tail"/>, the sound that
        /// would have followed frame at - 1 had nothing been cut, fades out under them (cosine). The first joined sample is
        /// all but the tail's own, so the join starts where the old sound was. Samples that aren't numbers count as
        /// silence. Returns the frames joined: as many as the time, the tail and the frames left all allow.
        /// </summary>
        public static int Crossfade(IList<float> interleaved, int at, IReadOnlyList<float> tail, int channels, int sampleRate,
                                    double seconds = CrossfadeSeconds)
        {
            if (interleaved == null || tail == null || channels < 1 || sampleRate <= 0 || at < 0) return 0;
            var frames = interleaved.Count / channels;
            var n = Math.Min((int)Math.Round(Math.Max(0.0, seconds) * sampleRate), Math.Min(tail.Count / channels, frames - at));
            if (n <= 0) return 0;
            for (var i = 0; i < n; i++)
            {
                var angle = (i + 1.0) / (n + 1.0) * Math.PI / 2.0;
                var fadeIn = Math.Sin(angle);
                var fadeOut = Math.Cos(angle);
                for (var c = 0; c < channels; c++)
                {
                    var k = (at + i) * channels + c;
                    var now = Finite(interleaved[k]);
                    var was = Finite(tail[i * channels + c]);
                    interleaved[k] = (float)(was * fadeOut + now * fadeIn);
                }
            }
            return n;
        }

        /// <summary>
        /// The step on a cut and the largest step before it, over all channels: step is the larger of the jumps into the
        /// cut's sample (frame - 1 to frame) and out of it (frame to frame + 1); before is the largest jump between any two
        /// samples in the <paramref name="beforeSeconds"/> before frame - 1. Both 0 where the frame isn't in the samples.
        /// </summary>
        public static (double step, double before) StepAt(float[] interleaved, int channels, int frame, int sampleRate,
                                                           double beforeSeconds = BeforeSeconds)
        {
            if (interleaved == null || channels < 1 || sampleRate <= 0) return (0.0, 0.0);
            var frames = interleaved.Length / channels;
            if (frame < 1 || frame >= frames) return (0.0, 0.0);
            double step = 0.0, before = 0.0;
            var from = Math.Max(1, frame - 1 - (int)Math.Round(beforeSeconds * sampleRate));
            for (var c = 0; c < channels; c++)
            {
                step = Math.Max(step, Jump(interleaved, channels, c, frame));
                if (frame + 1 < frames) step = Math.Max(step, Jump(interleaved, channels, c, frame + 1));
                for (var i = from; i < frame - 1; i++) before = Math.Max(before, Jump(interleaved, channels, c, i));
            }
            return (step, before);
        }

        /// <summary>
        /// Why the cut at a frame clicks, or null: its step is over QuietStep and more than MostStepRatio times the largest
        /// step in the BeforeSeconds before it.
        /// </summary>
        public static string Click(float[] interleaved, int channels, int frame, int sampleRate)
        {
            var (step, before) = StepAt(interleaved, channels, frame, sampleRate);
            if (step <= QuietStep || step <= MostStepRatio * before) return null;
            return $"a step of {step:F3} on its sample, {(before > 0.0 ? $"{step / before:F1} times" : "far over")} the largest step " +
                   $"in the {BeforeSeconds * 1000.0:0} ms before it ({before:F3})";
        }

        /// <summary>The cuts (frames of samples) that click (Click), each with why, in the order given.</summary>
        public static List<(int frame, string why)> Clicks(float[] interleaved, int channels, int sampleRate, IEnumerable<int> cuts)
        {
            var clicks = new List<(int, string)>();
            if (cuts == null) return clicks;
            foreach (var cut in cuts)
            {
                var why = Click(interleaved, channels, cut, sampleRate);
                if (why != null) clicks.Add((cut, why));
            }
            return clicks;
        }

        private static double Jump(float[] interleaved, int channels, int c, int i) =>
            Math.Abs(Finite(interleaved[i * channels + c]) - Finite(interleaved[(i - 1) * channels + c]));

        private static double Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0.0 : v;
    }
}
