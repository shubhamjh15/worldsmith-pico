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
        public void ThePaperIsNeverSeenBare()
        {
            // Round 11: every slip closed as an empty card for a third of a second. Now, whenever the words are faint the
            // paper is already narrow, and once they are gone only a sliver is left.
            for (var a = 0f; a <= 1.0001f; a += 0.01f)
            {
                var s = SlipRoll.At(a);
                if (s.Words < 0.5f) Assert.LessOrEqual(s.Across, 0.4f, $"at {a:0.00} the words are faint on {s.Across:P0} of the paper");
                if (s.Words <= 0f) Assert.LessOrEqual(s.Across * s.Up, 0.11f, $"at {a:0.00} bare paper is {s.Across * s.Up:P0} of the slip");
            }
        }

        [Test]
        public void TheWordsStayWholeUntilTheCardIsNearlyHalfWidth()
        {
            Assert.AreEqual(1f, SlipRoll.At(SlipRoll.WordsWholeAt).Words, 1e-6);
            var half = SlipRoll.At(0.5f);
            Assert.AreEqual(0.5f, half.Across, 1e-4);
            Assert.Greater(half.Words, 0.8f, "at half width the words still read");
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
