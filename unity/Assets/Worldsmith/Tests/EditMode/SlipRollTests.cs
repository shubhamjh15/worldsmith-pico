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
    }
}
