using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Tests
{
    public class CoachTests
    {
        private static void Wait(Coach c, float seconds, bool canTeach = true)
        {
            for (var t = 0f; t < seconds; t += 0.05f) c.Update(0.05f, canTeach);
        }

        [Test]
        public void TheFirstHintWaitsForAQuietMoment()
        {
            var c = new Coach();
            Wait(c, 2f);
            Assert.IsNull(c.Showing);
            Wait(c, 2f);
            Assert.AreEqual(Coach.Text(CoachStep.PickCard), c.Showing);
        }

        [Test]
        public void DoingTheThingHidesTheHintAndMovesOn()
        {
            var c = new Coach();
            var seen = new List<string>();
            c.HintChanged += h => seen.Add(h);
            Wait(c, 4f);
            c.Observe(IntentKind.PickCard);
            Assert.IsNull(c.Showing);
            Assert.AreEqual(CoachStep.Whisper, c.Step);
            Wait(c, 4f);
            Assert.AreEqual(Coach.Text(CoachStep.Whisper), c.Showing);
            CollectionAssert.AreEqual(new[] { Coach.Text(CoachStep.PickCard), null, Coach.Text(CoachStep.Whisper) }, seen);
        }

        [Test]
        public void ThingsDiscoveredEarlyAreNeverTaught()
        {
            var c = new Coach();
            c.Observe(IntentKind.Rain);
            c.Observe(IntentKind.Watch);
            c.Observe(IntentKind.PickCard);
            c.Observe(IntentKind.Whisper);
            Assert.AreEqual(CoachStep.TimeScrub, c.Step, "rain and look were learned before their turn");
        }

        [Test]
        public void SunCountsAsLearningTheWeather()
        {
            var c = new Coach(new[] { CoachStep.PickCard, CoachStep.Whisper });
            c.Observe(IntentKind.Sun);
            Assert.AreEqual(CoachStep.Look, c.Step);
        }

        [Test]
        public void NoHintsWhileSomethingElseHasTheStage()
        {
            var c = new Coach();
            Wait(c, 10f, canTeach: false);
            Assert.IsNull(c.Showing);
            Wait(c, 4f);
            Assert.IsNotNull(c.Showing);
            c.Update(0.05f, canTeach: false);
            Assert.IsNull(c.Showing, "the hint steps aside, e.g. while the island rises");
        }

        [Test]
        public void ALearnedPlayerIsNeverCoached()
        {
            var c = new Coach(new[] { CoachStep.PickCard, CoachStep.Whisper, CoachStep.Rain, CoachStep.Look, CoachStep.TimeScrub });
            Assert.AreEqual(CoachStep.Done, c.Step);
            Wait(c, 10f);
            Assert.IsNull(c.Showing);
        }

        [Test]
        public void StepsAreTaughtWhereTheyCanBeDone()
        {
            Assert.IsTrue(Coach.Teachable(CoachStep.PickCard, ExperienceState.Open));
            Assert.IsFalse(Coach.Teachable(CoachStep.PickCard, ExperienceState.Living));
            Assert.IsTrue(Coach.Teachable(CoachStep.Rain, ExperienceState.Living));
            Assert.IsFalse(Coach.Teachable(CoachStep.Rain, ExperienceState.Creating));
        }

        [Test]
        public void MissingHandsTakeTheSlipUntilTheyAppear()
        {
            var c = new Coach();
            Wait(c, 4f);
            Assert.AreEqual(Coach.Text(CoachStep.PickCard), c.Showing);
            c.SetHandsMissing(true);
            Assert.AreEqual(Coach.HandsHint, c.Showing);
            Wait(c, 4f, canTeach: false);
            Assert.AreEqual(Coach.HandsHint, c.Showing, "shown even when no lesson can be taught");
            c.Observe(IntentKind.PickCard);
            Assert.AreEqual(Coach.HandsHint, c.Showing, "a lesson learned does not hide the hands hint");
            c.SetHandsMissing(false);
            Assert.IsNull(c.Showing);
            Wait(c, 4f);
            Assert.AreEqual(Coach.Text(CoachStep.Whisper), c.Showing, "the next lesson returns after the idle pause");
        }

        [Test]
        public void TheHandsHintShowsAfterEveryLessonIsLearned()
        {
            var c = new Coach(new[] { CoachStep.PickCard, CoachStep.Whisper, CoachStep.Rain, CoachStep.Look, CoachStep.TimeScrub });
            Assert.AreEqual(CoachStep.Done, c.Step);
            c.SetHandsMissing(true);
            Wait(c, 1f);
            Assert.AreEqual(Coach.HandsHint, c.Showing);
            c.SetHandsMissing(false);
            Wait(c, 1f);
            Assert.IsNull(c.Showing);
        }
    }
}
