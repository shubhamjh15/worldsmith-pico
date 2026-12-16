// How a villager's speech slip opens and closes. The slip is a strip of paper with words on it; it unrolls from its
// thread when a line is said and rolls back to it when the line is done, and its words roll with it: they are squeezed
// across with the paper and fade late, so the paper is never seen bare at any size (round 11 filmed four slips closing
// as empty, shrinking cards, and slips that popped on at full size in one frame).
// One curve does both: Shape(a) for a from 1 (whole) down to 0 (gone). Closing runs it over CloseSeconds; opening runs
// the same curve the other way over OpenSeconds (six frames of the 30 fps film). Engine-free and tested; VillagerView
// uses it.
using System;

namespace Worldsmith.Core.Design
{
    public static class SlipRoll
    {
        /// <summary>Seconds a slip takes to unroll when its line is said: six frames at 30 fps.</summary>
        public const float OpenSeconds = 0.2f;

        /// <summary>Seconds a slip takes to roll up when its line is done.</summary>
        public const float CloseSeconds = 0.6f;

        /// <summary>The words are whole down to this share of the roll ...</summary>
        public const float WordsWholeAt = 0.6f;

        /// <summary>... and gone at this share, when the paper is a sliver about a tenth of its width.</summary>
        public const float WordsGoneAt = 0.2f;

        /// <summary>Over the last of the roll the sliver also shortens, so it ends as nothing rather than a white bar.</summary>
        public const float PinchFrom = 0.2f;

        /// <summary>A hair of time, seconds: a frame clock that lands on the sixth frame a little short still opens whole.</summary>
        private const float Slack = 1e-3f;

        /// <summary>The slip at one moment of its roll: how much of its width and height show, and how strong its words are.</summary>
        public readonly struct Shape
        {
            /// <summary>The share of its width (paper and words alike), 0..1, rolled toward its thread.</summary>
            public readonly float Across;
            /// <summary>The share of its height, 0..1: whole until the very end of the roll.</summary>
            public readonly float Up;
            /// <summary>How strong the words are, 0..1.</summary>
            public readonly float Words;

            public Shape(float across, float up, float words)
            {
                Across = across;
                Up = up;
                Words = words;
            }

            public bool Whole => Across >= 1f && Up >= 1f && Words >= 1f;
        }

        /// <summary>
        /// The slip at <paramref name="a"/> of its roll (1: whole, 0: rolled away). The width eases (slow at both ends, so
        /// the words have room while they are whole and the last sliver is brief), the words fade between WordsWholeAt and
        /// WordsGoneAt, and the height pinches in over the last PinchFrom.
        /// </summary>
        public static Shape At(float a)
        {
            a = Clamp01(a);
            return new Shape(Smooth(0f, 1f, a), Smooth(0f, PinchFrom, a), Smooth(WordsGoneAt, WordsWholeAt, a));
        }

        /// <summary>
        /// Where in its roll a slip is: <paramref name="since"/> seconds after its line was said, with
        /// <paramref name="until"/> seconds left before it is gone. Opening and closing are one curve run either way.
        /// </summary>
        public static float Roll(float since, float until)
        {
            var open = Clamp01((Math.Max(0f, since) + Slack) / OpenSeconds);
            var close = Clamp01((until + Slack) / CloseSeconds);
            return Math.Min(open, close);
        }

        private static float Smooth(float edge0, float edge1, float x)
        {
            var t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    }
}
