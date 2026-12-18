using NUnit.Framework;
using Worldsmith.Core.Flow;

namespace Worldsmith.Tests
{
    public class HandsHintTests
    {
        private const float HintAfter = 4f;

        /// <summary>Steps the hint for <paramref name="seconds"/> at 50 fps and returns its last answer, failing if it ever shows.</summary>
        private static bool? RunNeverShowing(HandsHint h, float seconds, bool handsSeen, bool onHeadset, bool touring,
                                             ExperienceState state = ExperienceState.Living)
        {
            bool? last = null;
            for (var t = 0f; t < seconds; t += 0.02f)
            {
                last = h.Step(0.02f, handsSeen, onHeadset, touring, state, HintAfter);
                Assert.AreNotEqual(true, last, $"the hint showed at {t:0.00} s");
            }
            return last;
        }

        private static bool? Run(HandsHint h, float seconds, bool handsSeen, bool onHeadset, bool touring,
                                 ExperienceState state = ExperienceState.Living)
        {
            bool? last = null;
            for (var t = 0f; t < seconds; t += 0.02f) last = h.Step(0.02f, handsSeen, onHeadset, touring, state, HintAfter);
            return last;
        }

        [Test]
        public void TheGuidedTourNeverShowsTheHandsHintThoughNoHandIsSeen()
        {
            // The PICO Emulator with no webcam hands: a headset, nothing tracked, for the whole tour and more.
            var h = new HandsHint();
            Assert.AreEqual(false, RunNeverShowing(h, 90f, handsSeen: false, onHeadset: true, touring: true));
            Assert.AreEqual(0f, h.MissingFor);
        }

        [Test]
        public void TheTourTakesDownAHintAlreadyShowingAndTheCountStartsAgainAfterIt()
        {
            var h = new HandsHint();
            Assert.AreEqual(true, Run(h, HintAfter + 0.5f, false, true, touring: false));
            Assert.AreEqual(false, h.Step(0.02f, false, true, touring: true, ExperienceState.Living, HintAfter));
            // The tour ends: the hint waits the whole delay again rather than coming straight back.
            Assert.AreEqual(false, RunNeverShowing(h, HintAfter - 0.5f, false, true, touring: false));
            Assert.AreEqual(true, Run(h, 1f, false, true, touring: false));
        }

        [Test]
        public void OnAHeadsetTheHintShowsOnceNoHandHasBeenSeenForTheDelay()
        {
            var h = new HandsHint();
            Assert.AreEqual(false, RunNeverShowing(h, HintAfter - 0.1f, false, true, false));
            Assert.AreEqual(true, Run(h, 0.2f, false, true, false));
        }

        [Test]
        public void AHandSeenTakesTheHintDownAtOnce()
        {
            var h = new HandsHint();
            Run(h, HintAfter + 1f, false, true, false);
            Assert.AreEqual(false, h.Step(0.02f, handsSeen: true, onHeadset: true, touring: false, ExperienceState.Living, HintAfter));
            Assert.AreEqual(0f, h.MissingFor);
        }

        [Test]
        public void TheCreationMomentKeepsTheStage()
        {
            var h = new HandsHint();
            Assert.AreEqual(false, RunNeverShowing(h, HintAfter * 3f, false, true, false, ExperienceState.Creating));
            // Straight after it, the hint has its say.
            Assert.AreEqual(true, h.Step(0.02f, false, true, false, ExperienceState.Living, HintAfter));
        }

        [Test]
        public void WithoutAHeadsetTheHintIsLeftAlone()
        {
            var h = new HandsHint();
            Assert.IsNull(RunNeverShowing(h, HintAfter * 3f, false, onHeadset: false, touring: false));
            Assert.AreEqual(0f, h.MissingFor);
        }

        [Test]
        public void OneLongHitchCannotShowTheHintByItself()
        {
            var h = new HandsHint();
            Assert.AreEqual(false, h.Step(30f, false, true, false, ExperienceState.Living, HintAfter));
            Assert.AreEqual(HandsHint.LongestFrame, h.MissingFor, 1e-6f);
        }
    }
}
