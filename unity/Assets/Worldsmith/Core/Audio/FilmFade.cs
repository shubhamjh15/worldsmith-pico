// The end of the filmed demo: the picture and the sound fade out together over the last FadeOutSeconds, so the film
// ends on a close rather than a hard stop mid-orbit (round 7's ended at -20 dB and dropped to nothing in 28 ms). The
// sound's curve is a raised cosine, which leaves the level almost whole at the start of the fade (no audible step in)
// and lands on exactly zero at the last sample (no click out); the picture uses the same curve, so the two go
// together. Engine-free, so the curve is tested without Unity.
using System;

namespace Worldsmith.Core.Audio
{
    public static class FilmFade
    {
        /// <summary>Seconds the film's picture and sound take to fade out at its end.</summary>
        public const float FadeOutSeconds = 1.5f;

        /// <summary>
        /// How much of the picture or sound is left <paramref name="left"/> seconds before the end of a fade lasting
        /// <paramref name="seconds"/>: 1 before the fade starts, easing down along a raised cosine to 0 at the end.
        /// </summary>
        public static float Level(double left, double seconds = FadeOutSeconds)
        {
            if (!(seconds > 0.0)) return left > 0.0 ? 1f : 0f;
            if (left >= seconds) return 1f;
            if (!(left > 0.0)) return 0f;
            return (float)(0.5 - 0.5 * Math.Cos(Math.PI * left / seconds));
        }

        /// <summary>
        /// Fades the last <paramref name="seconds"/> of interleaved samples out (in place) along <see cref="Level"/>, the
        /// last frame landing on silence. A programme shorter than the fade fades over all of it.
        /// </summary>
        public static void FadeOut(float[] interleaved, int channels, int sampleRate, double seconds = FadeOutSeconds)
        {
            if (interleaved == null || channels < 1 || sampleRate < 1 || !(seconds > 0.0)) return;
            var frames = interleaved.Length / channels;
            if (frames == 0) return;
            var span = Math.Min(frames, (int)Math.Round(seconds * sampleRate));
            for (var i = frames - span; i < frames; i++)
            {
                // Frames still to come after this one, as a time: the last frame is at 0 and so silent.
                var k = Level((frames - 1 - i) / (double)sampleRate, Math.Max(1, span - 1) / (double)sampleRate);
                for (var c = 0; c < channels; c++) interleaved[i * channels + c] *= k;
            }
        }
    }
}
