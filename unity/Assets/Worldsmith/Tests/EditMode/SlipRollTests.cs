using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class SlipRollTests
    {
        private const float Frame = 1f / 30f;

        [Test]
        public void AWholeSlipShowsAllOfItsPaperAndWords()
        {
            Assert.IsTrue(SlipRoll.At(1f).Whole);
            var gone = SlipRoll.At(0f);
            Assert.AreEqual(0f, gone.Across, 1e-6);
            Assert.AreEqual(0f, gone.Up, 1e-6);
            Assert.AreEqual(0f, gone.Words, 1e-6);
        }

        [Test]
        public void TheWordsAreGoneBeforeThePaperIsHalfRolled()
        {
            // Round 21: the words faded only once the paper was a fifth of its width, so they were squeezed to a smear first
            // and a bare sliver followed. Now they are whole on most of the paper and gone by WordsGoneAcross.
            for (var a = 0f; a <= 1.0001f; a += 0.005f)
            {
                var s = SlipRoll.At(a);
                if (s.Across <= SlipRoll.WordsGoneAcross) Assert.AreEqual(0f, s.Words, 1e-6, $"at {a:0.000} words on {s.Across:P0} of the paper");
                if (s.Across >= SlipRoll.WordsWholeAcross) Assert.AreEqual(1f, s.Words, 1e-6, $"at {a:0.000} the words fade on {s.Across:P0} of the paper");
            }
            Assert.AreEqual(0.45f, SlipRoll.WordsGoneAcross, 0.03f, "gone at about 0.45 across");
            var half = SlipRoll.At(0.5f);
            Assert.AreEqual(0.5f, half.Across, 1e-4);
            Assert.Greater(half.Words, 0f, "half way, the last of the words is still fading");
            Assert.Less(half.Words, 0.2f);
        }

        [Test]
        public void TheWordsAreNeverSqueezedPastReading()
        {
            for (var a = 0f; a <= 1.0001f; a += 0.005f)
            {
                var s = SlipRoll.At(a);
                Assert.GreaterOrEqual(s.Glyphs, SlipRoll.GlyphsLeast - 1e-6f, $"at {a:0.000} the glyphs are at {s.Glyphs:P0} width");
                Assert.LessOrEqual(s.Glyphs, 1f);
                Assert.GreaterOrEqual(s.Glyphs, s.Across - 1e-6f, "never narrower than the paper");
                // Whole words are squeezed with the paper exactly, so they never hang past it.
                if (s.Words >= 1f) Assert.AreEqual(s.Across, s.Glyphs, 1e-6, $"at {a:0.000} whole words overhang the paper");
                // Fading words hang a little past the narrowing paper only while they are faint.
                if (s.Words >= 0.5f) Assert.LessOrEqual(s.Glyphs - s.Across, 0.2f, $"at {a:0.000} half-strong words overhang the paper");
            }
            Assert.GreaterOrEqual(SlipRoll.GlyphsLeast, 0.75f, "squeezed no further than a condensed face");
        }

        [Test]
        public void TheBareRollIsBrief()
        {
            // From the words going to the paper gone: under half the close (about eight frames of the 30 fps film).
            var frames = 0;
            for (var f = 0; f <= 18; f++)
            {
                var s = SlipRoll.At(SlipRoll.Roll(4f, SlipRoll.CloseSeconds - f * Frame));
                if (s.Words <= 0f && s.Across * s.Up > 0.01f) frames++;
            }
            Assert.LessOrEqual(frames, 9, $"{frames} frames of bare paper");
        }

        [Test]
        public void TheRollNeverGrowsAsItCloses()
        {
            var last = SlipRoll.At(1f);
            for (var a = 1f; a >= 0f; a -= 0.005f)
            {
                var s = SlipRoll.At(a);
                Assert.LessOrEqual(s.Across, last.Across + 1e-6);
                Assert.LessOrEqual(s.Up, last.Up + 1e-6);
                Assert.LessOrEqual(s.Words, last.Words + 1e-6);
                last = s;
            }
        }

        [Test]
        public void ItUnrollsInSixFramesFromNothing()
        {
            Assert.Less(SlipRoll.At(SlipRoll.Roll(0f, 4.5f)).Across, 0.01f, "the frame the line is said shows no paper yet");
            for (var f = 1; f < 6; f++)
                Assert.IsFalse(SlipRoll.At(SlipRoll.Roll(f * Frame, 4.5f)).Whole, $"frame {f} is still opening");
            // Frame time adds up a frame at a time, so the sixth lands a hair either side of 0.2 s.
            Assert.IsTrue(SlipRoll.At(SlipRoll.Roll(6 * Frame - 1e-5f, 4.5f)).Whole, "whole on the sixth frame");
            Assert.IsTrue(SlipRoll.At(SlipRoll.Roll(2f, 4.5f - 2f)).Whole, "and whole while it is read");
        }

        [Test]
        public void ItClosesOverItsLastSixTenthsOfASecond()
        {
            Assert.IsTrue(SlipRoll.At(SlipRoll.Roll(4f, SlipRoll.CloseSeconds + 0.01f)).Whole);
            Assert.IsFalse(SlipRoll.At(SlipRoll.Roll(4f, SlipRoll.CloseSeconds * 0.9f)).Whole);
            Assert.AreEqual(0f, SlipRoll.Roll(4.5f, 0f), 0.01f);
            Assert.AreEqual(0f, SlipRoll.Roll(4.5f, -1f), 1e-6);
        }

        [Test]
        public void OpeningIsClosingRunTheOtherWay()
        {
            // The same curve both ways: the open at a share of its time looks like the close at the same share left.
            for (var k = 0.1f; k < 1f; k += 0.1f)
            {
                var opening = SlipRoll.At(SlipRoll.Roll(k * SlipRoll.OpenSeconds, 4f));
                var closing = SlipRoll.At(SlipRoll.Roll(4f, k * SlipRoll.CloseSeconds));
                Assert.AreEqual(closing.Across, opening.Across, 0.02f);
                Assert.AreEqual(closing.Words, opening.Words, 0.02f);
            }
        }

        [Test]
        public void ThePaperFadesWithTheWordsSoNoBlankCardLingers()
        {
            // Round 14 (V9): four slips stayed as blank opaque cards after their words had gone. The paper is whole until
            // the roll's last PaperFadeFrom, fades steadily from there, and is all but gone by the time the bare strip shows.
            for (var a = 0f; a <= 1.0001f; a += 0.005f)
            {
                var s = SlipRoll.At(a);
                if (a >= SlipRoll.PaperFadeFrom + 1e-4f) Assert.AreEqual(1f, s.Paper, 1e-6, $"at {a:0.000} the paper fades while the slip is mostly whole");
                if (s.Words <= 0f) Assert.Less(s.Paper, 0.95f, $"at {a:0.000} a bare card shows at {s.Paper:P0}");
                var less = SlipRoll.At(NotBelowZero(a - 0.005f));
                Assert.LessOrEqual(less.Paper, s.Paper + 1e-6f, $"the paper's fade turns back at {a:0.000}");
            }
            // Closing at 30 fps, the bare strip never shows at over half strength.
            var bare = 0;
            for (var f = 0; f <= 18; f++)
            {
                var s = SlipRoll.At(SlipRoll.Roll(4f, f * Frame));
                if (s.Words <= 0f && s.Paper > 0.5f) bare++;
            }
            Assert.AreEqual(0, bare, "frames of a bare strip");
            Assert.AreEqual(0f, SlipRoll.At(0f).Paper, 1e-6);
            Assert.IsTrue(SlipRoll.At(1f).Whole);
            Assert.IsFalse(SlipRoll.At(0.95f * SlipRoll.PaperFadeFrom).Whole, "a fading slip is not whole");
        }

        [Test]
        public void ThePaperIsGoneWithinFourFramesOfTheWords()
        {
            // Round 25's film (the rain close, 1370): the words went with the paper still 87% opaque, and a blank card rolled
            // on for six or seven frames. Closing at 30 fps, frame by frame: from the first frame the words are under a tenth
            // of their strength to the first with no paper left is at most four frames, and the paper is under half when the
            // words are gone.
            int wordsGone = -1, paperGone = -1;
            for (var f = 0; f <= 18; f++)
            {
                var s = SlipRoll.At(SlipRoll.Roll(4f, SlipRoll.CloseSeconds - f * Frame));
                if (wordsGone < 0 && s.Words < 0.1f) wordsGone = f;
                if (paperGone < 0 && s.Paper <= 0f) paperGone = f;
                if (s.Words <= 0f) Assert.Less(s.Paper, 0.5f, $"frame {f}: the words are gone and the paper is at {s.Paper:P0}");
            }
            Assert.GreaterOrEqual(wordsGone, 0);
            Assert.GreaterOrEqual(paperGone, wordsGone, "the paper goes after its words, not before");
            Assert.LessOrEqual(paperGone - wordsGone, 4, $"the paper outlived its words by {paperGone - wordsGone} frames");
            // While the words are whole the paper is too: no see-through slip behind a line being read.
            for (var a = 0f; a <= 1.0001f; a += 0.005f)
            {
                var s = SlipRoll.At(a);
                if (s.Words >= 1f) Assert.AreEqual(1f, s.Paper, 1e-6, $"at {a:0.000} whole words on a thinning paper");
            }
        }

        [Test]
        public void ThePaperFadesOnTheWordsOwnCurveAheadOfThemAndGoesOnTheirFrame()
        {
            // Round 16 (V5, 0:45.6): with the paper on a curve of its own, three frames of an empty, fading card followed
            // "I'd never. Not about you.". The paper is now on the words' curve at every moment of the roll, squared, so it is
            // never stronger than they are (round 21, 1608: a grey card at the words' own strength once they no longer read).
            for (var a = 0f; a <= 1.0001f; a += 0.0025f)
            {
                var s = SlipRoll.At(a);
                Assert.AreEqual(s.Words * s.Words, s.Paper, 1e-6f, $"at {a:0.0000}");
                Assert.LessOrEqual(s.Paper, s.Words + 1e-6f, $"at {a:0.0000} the card outlasts its words");
            }
            Assert.AreEqual(SlipRoll.WordsWholeAcross, SlipRoll.At(SlipRoll.PaperFadeFrom).Across, 1e-3f);
            Assert.AreEqual(SlipRoll.WordsGoneAcross, SlipRoll.At(SlipRoll.PaperGoneAt).Across, 1e-3f);
            Assert.Less(SlipRoll.PaperGoneAt, SlipRoll.PaperFadeFrom);
            Assert.AreEqual(0f, SlipRoll.RollAt(0f), 1e-5f);
            Assert.AreEqual(1f, SlipRoll.RollAt(1f), 1e-5f);
            // Closing and opening at 30 fps, frame by frame: no frame shows paper without words.
            for (var f = 0; f <= 18; f++)
            {
                var close = SlipRoll.At(SlipRoll.Roll(4f, SlipRoll.CloseSeconds - f * Frame));
                Assert.IsFalse(close.Paper > 0f && close.Words <= 0f, $"closing frame {f}: an empty card");
            }
            for (var f = 0; f <= 6; f++)
            {
                var open = SlipRoll.At(SlipRoll.Roll(f * Frame, 4f));
                Assert.IsFalse(open.Paper > 0f && open.Words <= 0f, $"opening frame {f}: an empty card");
            }
        }

        [Test]
        public void ASlipIsRollingOnlyBetweenWholeAndGone()
        {
            Assert.IsFalse(SlipRoll.At(1f).Rolling, "whole");
            Assert.IsFalse(SlipRoll.At(0f).Rolling, "gone");
            // Rolling while any of its paper shows; once the paper has faded (PaperGoneAt) nothing of it is drawn.
            for (var a = 0.05f; a < 0.999f; a += 0.05f)
                Assert.AreEqual(a > SlipRoll.PaperGoneAt, SlipRoll.At(a).Rolling, $"at {a:0.00}");
            // Its rolling frames are at most the open's six and the close's 18: a still waits through them, never longer.
            var rolling = 0;
            for (var f = 0; f < 150; f++) if (SlipRoll.At(SlipRoll.Roll(f * Frame, 5f - f * Frame)).Rolling) rolling++;
            Assert.LessOrEqual(rolling, 6 + 18);
            // With the paper gone on its words' frame (round 16, V5), about the open's last three and the close's first ten.
            Assert.GreaterOrEqual(rolling, 3 + 9 - 2);
        }

        private static float NotBelowZero(float x) => x < 0f ? 0f : x;
    }
}
