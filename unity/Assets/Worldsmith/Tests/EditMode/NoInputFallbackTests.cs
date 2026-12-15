using NUnit.Framework;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class NoInputFallbackTests
    {
        private static NoInputStep Run(NoInputFallback f, float seconds, bool tracked, bool onCards, string card, out bool picked, out bool opened)
        {
            picked = false;
            opened = false;
            var last = default(NoInputStep);
            for (var t = 0f; t < seconds; t += 0.05f)
            {
                last = f.Step(0.05f, tracked, onCards, card);
                picked |= last.Picked != null;
                opened |= last.AutoOpen;
            }
            return last;
        }

        [Test]
        public void ATwoSecondLookPicksTheCard()
        {
            var f = new NoInputFallback();
            Run(f, 1.8f, false, true, "ember", out var picked, out _);
            Assert.IsFalse(picked);
            NoInputStep step = default;
            for (var i = 0; i < 10 && step.Picked == null; i++) step = f.Step(0.05f, false, true, "ember");
            Assert.AreEqual("ember", step.Picked);
        }

        [Test]
        public void LookingAwayOrAtAnotherCardStartsOver()
        {
            var f = new NoInputFallback();
            Run(f, 1.5f, false, true, "ember", out _, out _);
            var s = f.Step(0.05f, false, true, "reef");
            Assert.AreEqual("reef", s.Dwelling);
            Assert.Less(s.Progress, 0.05f);
            Run(f, 1.5f, false, true, "reef", out var picked, out _);
            Assert.IsFalse(picked);
            f.Step(0.05f, false, true, null);
            Run(f, 1.5f, false, true, "reef", out picked, out _);
            Assert.IsFalse(picked);
        }

        [Test]
        public void HandsOrControllersTurnBothFallbacksOff()
        {
            var f = new NoInputFallback();
            var last = Run(f, 30f, true, true, "ember", out var picked, out var opened);
            Assert.IsFalse(picked);
            Assert.IsFalse(opened);
            Assert.IsFalse(last.LookPicks);
        }

        [Test]
        public void TheFirstPageOpensAWorldAfter25SecondsOfNothingOnce()
        {
            var f = new NoInputFallback();
            Run(f, 24.5f, false, true, null, out _, out var opened);
            Assert.IsFalse(opened);
            Run(f, 1f, false, true, null, out _, out opened);
            Assert.IsTrue(opened);
            Run(f, 60f, false, true, null, out _, out opened);
            Assert.IsFalse(opened, "it opens a world by itself only once");
        }

        [Test]
        public void AnActionRestartsTheWaitAndLaterPagesNeverOpenByThemselves()
        {
            var f = new NoInputFallback();
            Run(f, 20f, false, true, null, out _, out _);
            f.Acted();
            Run(f, 20f, false, true, null, out _, out var opened);
            Assert.IsFalse(opened);
            f.LeftFirstPage();
            Run(f, 60f, false, true, null, out _, out opened);
            Assert.IsFalse(opened);
            // Looking still picks on later pages.
            Run(f, 2.2f, false, true, "dune", out var picked, out _);
            Assert.IsTrue(picked);
        }
    }
}
