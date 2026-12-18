// The film's story beats, set by intent under its loudness ceiling. MixCeiling.Trim holds every tenth of a second under
// +7 dB over the film's median, and on its own that flattens the big moments to one height: round 16 (A2) measured the
// gaze's stare chime, the owl, the reef's rise, the glass and the third rise all at +6.4 to +6.8 dB on the mono fold-down,
// a limiter's wall rather than a mix with an order of importance. Here each kind of one-shot says how far under the
// ceiling it belongs (Under): the glass and the owl, the two moments the film builds to, at the ceiling; the rainbow's
// shimmer a step under them; the chimes, a rise's writing, folds, pops and closing chime, the birds and the settlers' flag
// and cheer ChimeDb under; the bridge's planks SmallDb under, below them. Other small sounds (ticks, whispers, the
// leaf's slide) are held under at their source already (FolioAudio's UnderDb) and name no beat here. Hold lowers each
// tenth of a second that stands over its own line, the line of the most important beat sounding in it (a window with
// the glass in it may stand at the ceiling, pops and all), and leaves a window with no beat in it to the ceiling. It runs on the mastered mix before MixCeiling.Trim, so the
// ceiling is left to catch what no beat accounts for.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Audio
{
    public static class BeatLevel
    {
        /// <summary>The film's top beats (the glass, the owl): at the ceiling, dB under it.</summary>
        public const double TopDb = 0.0;

        /// <summary>
        /// A beat a step under the top (the rainbow's shimmer), dB under the ceiling. Round 19 measured a chime's tenth shared
        /// with the rainbow at +5.8 dB, 1 dB under the glass, with this line at 1 dB: the shimmer stood beside the top beats
        /// rather than under them, so the step is 2.5 dB, between the top and the chimes.
        /// </summary>
        public const double StepDb = 2.5;

        /// <summary>
        /// The chimes, a rise's sounds and the island's small life, dB under the ceiling: round 16 (A2) asked for the notice
        /// chime and the pops 2 to 3 dB under the glass and the owl. Round 17 measured them only 1.2 dB under on the mono
        /// fold-down with a line 2.5 dB down (a chime over a bed of ambience reads louder than its own line), so the line
        /// is set a dB lower, for 2 to 3 dB heard.
        /// </summary>
        public const double ChimeDb = 3.5;

        /// <summary>
        /// The bridge's plank knocks, dB under the ceiling: under the chimes, so a crossing never sounds bigger than a beat.
        /// Round 18 (A1) measured the planks' tenths at +5.5 dB over the median, over the chimes' line, because a knock held
        /// at its source still named no beat and its window was left to the ceiling.
        /// </summary>
        public const double SmallDb = 5.0;

        /// <summary>
        /// How far under the ceiling a one-shot of this name belongs (dB), or null when it names no beat (its window is left
        /// to the ceiling). Names are FolioAudio's, as the film's loudness report prints them.
        /// </summary>
        public static double? Under(string name)
        {
            switch ((name ?? "").Trim())
            {
                case "Glass":
                case "Owl":
                    return TopDb;
                case "Rainbow":
                    return StepDb;
                case "Notice chime":
                case "Stare chime":
                case "Sun chime":
                case "Chime":
                case "Pop":
                case "Fold":
                case "Write":
                case "Bird":
                case "Flag":
                case "Cheer":
                    return ChimeDb;
                case "Plank":
                    return SmallDb;
                default:
                    return null;
            }
        }

        /// <summary>
        /// How far under the ceiling the frames from <paramref name="from"/> up to <paramref name="to"/> are held (dB): the
        /// line of the most important beat sounding in them (the least Under of the shots that overlap them and name a
        /// beat), or 0 when none does. Shots are (first frame, frames, name), in the same frames as the mix.
        /// </summary>
        public static double WindowUnder(IReadOnlyList<(int start, int length, string name)> shots, int from, int to)
        {
            if (shots == null || to <= from) return 0.0;
            double? least = null;
            foreach (var (start, length, name) in shots)
            {
                if (length <= 0 || start >= to || start + length <= from) continue;
                var under = Under(name);
                if (under == null) continue;
                if (least == null || under.Value < least.Value) least = under.Value;
            }
            return least ?? 0.0;
        }

        /// <summary>
        /// Lowers, in place, every tenth of a second of the mix that stands over its beat's line (MixCeiling.OverDb, or
        /// <paramref name="overDb"/>, less WindowUnder) on either meter, on the ceiling's own smooth gain ramps
        /// (MixCeiling.Trim). Returns how many measured windows were over their line at first; 0 leaves the samples exactly
        /// as they were. Never raises anything, so the ceiling after it holds as before.
        /// </summary>
        public static int Hold(float[] interleaved, int channels, int sampleRate,
                               IReadOnlyList<(int start, int length, string name)> shots, double overDb = MixCeiling.OverDb)
        {
            if (interleaved == null || channels < 1 || sampleRate <= 0 || shots == null || shots.Count == 0) return 0;
            var w = Math.Max(1, (int)Math.Round(MixCeiling.WindowSeconds * sampleRate));
            return MixCeiling.Trim(interleaved, channels, sampleRate, s => WindowUnder(shots, s, s + w), overDb);
        }
    }
}
