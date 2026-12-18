// How a villager's speech slip opens and closes. The slip is a strip of paper with words on it; it unrolls from its
// thread when a line is said and rolls back to it when the line is done, and its words roll with it: they are squeezed
// across with the paper only as far as letters still read (GlyphsLeast), and are gone by the time the paper is under
// half its width, so the last of the roll is a short strip of paper closing on its thread (round 11 filmed four slips
// closing as empty full-size cards; round 21's roll squeezed the words to 30% of their width before they faded, then
// showed a bare sliver). The paper itself fades on the words' own curve (squared, a step ahead) and is gone with them (PaperFadeFrom to
// PaperGoneAt; round 14, V9: four slips still lingered as blank cards once their words had gone; round 16, V5: three frames
// of an empty card while the paper had a curve of its own).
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

        /// <summary>The words are whole while the paper shows at least this share of its width ...</summary>
        public const float WordsWholeAcross = 0.8f;

        /// <summary>... and gone once it is down to this share (and come in from it as it unrolls).</summary>
        public const float WordsGoneAcross = 0.45f;

        /// <summary>The words are squeezed across with the paper no further than this share of their width.</summary>
        public const float GlyphsLeast = 0.8f;

        /// <summary>Over the last of the roll the sliver also shortens, so it ends as nothing rather than a white bar.</summary>
        public const float PinchFrom = 0.2f;

        /// <summary>
        /// The paper fades out from this share of the roll (and in to it as it unrolls): where the words begin to fade, as
        /// the paper is on the words' own curve. Round 14 asked for about the last 30%; round 25 faded it over the last 60%,
        /// which still left it near opaque when the words went (87%), and a blank card showed for six or seven frames after
        /// them (the rain close, 1370); round 16 (V5, 0:45.6) still saw three frames of an empty, fading card with the paper
        /// on a curve of its own.
        /// </summary>
        public static readonly float PaperFadeFrom = RollAt(WordsWholeAcross);

        /// <summary>
        /// ... and is gone by this share of the roll, the moment its words are (WordsGoneAcross of its width), so a slip never
        /// outlives its words as a card.
        /// </summary>
        public static readonly float PaperGoneAt = RollAt(WordsGoneAcross);

        /// <summary>A hair of time, seconds: a frame clock that lands on the sixth frame a little short still opens whole.</summary>
        private const float Slack = 1e-3f;

        /// <summary>The slip at one moment of its roll: how much of its width and height show, and how strong its words are.</summary>
        public readonly struct Shape
        {
            /// <summary>The share of the paper's width, 0..1, rolled toward its thread.</summary>
            public readonly float Across;
            /// <summary>The share of its height, 0..1: whole until the very end of the roll.</summary>
            public readonly float Up;
            /// <summary>How strong the words are, 0..1.</summary>
            public readonly float Words;
            /// <summary>The share of their width the words are drawn at: Across, but never under GlyphsLeast.</summary>
            public readonly float Glyphs;
            /// <summary>How opaque the paper is, 0..1: whole down to PaperFadeFrom of the roll, gone at PaperGoneAt.</summary>
            public readonly float Paper;

            public Shape(float across, float up, float words, float glyphs, float paper = 1f)
            {
                Across = across;
                Up = up;
                Words = words;
                Glyphs = glyphs;
                Paper = paper;
            }

            public bool Whole => Across >= 1f && Up >= 1f && Words >= 1f && Paper >= 1f;

            /// <summary>Whether any of it is still rolling: neither whole nor gone.</summary>
            public bool Rolling => !Whole && Across * Up * Paper > 0f;
        }

        /// <summary>
        /// The slip at <paramref name="a"/> of its roll (1: whole, 0: rolled away). The width eases (slow at both ends, so
        /// the words have room while they are whole and the last sliver is brief), the words fade as the paper narrows from
        /// WordsWholeAcross to WordsGoneAcross of its width, squeezed with it no further than GlyphsLeast, the height
        /// pinches in over the last PinchFrom, and the paper fades from PaperFadeFrom to PaperGoneAt.
        /// </summary>
        public static Shape At(float a)
        {
            a = Clamp01(a);
            var across = Smooth(0f, 1f, a);
            // The paper on the words' own curve, squared: it fades with them and is gone on the same frame (round 16, V5:
            // three frames of an empty card after "I'd never. Not about you."), and a step ahead of them, since thin dark
            // letters at a given strength vanish into the scene sooner than a pale card does (round 21, frame 1608: at the
            // same strength, "A rainbow! Over the Ash Terraces." had gone and its card still showed as a grey box).
            var words = Smooth(WordsGoneAcross, WordsWholeAcross, across);
            return new Shape(across, Smooth(0f, PinchFrom, a), words, Math.Max(across, GlyphsLeast), words * words);
        }

        /// <summary>The share of the roll at which the paper shows <paramref name="across"/> of its width (the width's
        /// ease, inverted): 0 for 0, 1 for 1.</summary>
        public static float RollAt(float across)
        {
            if (!(across > 0f)) return 0f;
            if (across >= 1f) return 1f;
            float lo = 0f, hi = 1f;
            for (var i = 0; i < 40; i++)
            {
                var mid = 0.5f * (lo + hi);
                if (Smooth(0f, 1f, mid) < across) lo = mid; else hi = mid;
            }
            return 0.5f * (lo + hi);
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
