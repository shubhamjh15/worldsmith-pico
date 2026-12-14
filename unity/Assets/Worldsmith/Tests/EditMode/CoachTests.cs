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
            c.Observe(IntentKind.Sun);
            Assert.AreEqual(CoachStep.TimeScrub, c.Step, "rain, sun and look were learned before their turn");
        }

        [Test]
        public void SunIsItsOwnLessonAfterRain()
        {
            var c = new Coach(new[] { CoachStep.PickCard, CoachStep.Whisper });
            Assert.AreEqual(CoachStep.Rain, c.Step);
            c.Observe(IntentKind.Rain);
            Assert.AreEqual(CoachStep.Sun, c.Step);
            Wait(c, 4f);
            Assert.AreEqual("Palm up over the island calls the sun.", c.Showing);
            c.Observe(IntentKind.Sun);
            Assert.AreEqual(CoachStep.Look, c.Step);
        }

        [Test]
        public void CallingTheSunFirstStillLeavesRainToTeach()
        {
            var c = new Coach(new[] { CoachStep.PickCard, CoachStep.Whisper });
            c.Observe(IntentKind.Sun);
            Assert.AreEqual(CoachStep.Rain, c.Step);
            c.Observe(IntentKind.Rain);
            Assert.AreEqual(CoachStep.Look, c.Step, "sun was learned before its turn");
        }

        [Test]
        public void RainAsksForAFlatHandPalmDown()
        {
            Assert.AreEqual("Hold a flat hand, palm down, over the island for rain.", Coach.Text(CoachStep.Rain));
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
            var c = new Coach(AllSteps());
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
            var c = new Coach(AllSteps());
            Assert.AreEqual(CoachStep.Done, c.Step);
            c.SetHandsMissing(true);
            Wait(c, 1f);
            Assert.AreEqual(Coach.HandsHint, c.Showing);
            c.SetHandsMissing(false);
            Wait(c, 1f);
            Assert.IsNull(c.Showing);
        }

        private static CoachStep[] AllSteps()
        {
            var all = new List<CoachStep>();
            for (var s = CoachStep.PickCard; s < CoachStep.Done; s++) all.Add(s);
            return all.ToArray();
        }

        [Test]
        public void ChronicleWaitsForTheFirstBeliefThenGoesFirst()
        {
            var c = new Coach(new[] { CoachStep.PickCard });
            Assert.AreEqual(CoachStep.Whisper, c.Step);
            Assert.IsFalse(c.BeliefSeen);
            Wait(c, 4f);
            Assert.AreEqual(Coach.Text(CoachStep.Whisper), c.Showing);
            c.NoteBelief();
            Assert.AreEqual(CoachStep.Chronicle, c.Step, "what the village just wrote is taught next");
            Assert.IsNull(c.Showing, "the old lesson steps aside");
            Wait(c, 4f);
            Assert.AreEqual("They wrote about you. Pinch the Chronicle ribbon to read it.", c.Showing);
            c.Observe(IntentKind.OpenChronicle);
            Assert.IsNull(c.Showing);
            Assert.AreEqual(CoachStep.Whisper, c.Step, "back to the lesson that was waiting");
        }

        [Test]
        public void ChronicleIsNeverTaughtBeforeThereIsABelief()
        {
            var learned = new List<CoachStep>(AllSteps());
            learned.Remove(CoachStep.Chronicle);
            var c = new Coach(learned);
            Assert.AreEqual(CoachStep.Done, c.Step);
            Wait(c, 10f);
            Assert.IsNull(c.Showing);
            c.NoteBelief();
            Assert.AreEqual(CoachStep.Chronicle, c.Step);
            c.NoteBelief();
            Assert.AreEqual(CoachStep.Chronicle, c.Step, "a second belief changes nothing");
        }

        [Test]
        public void ReadingTheChronicleEarlyMeansItIsNeverTaught()
        {
            var c = new Coach(new[] { CoachStep.PickCard });
            c.Observe(CoachStep.Chronicle);
            c.NoteBelief();
            Assert.AreEqual(CoachStep.Whisper, c.Step);
        }

        [Test]
        public void NewPageIsTheLastLesson()
        {
            var learned = new List<CoachStep>(AllSteps());
            learned.Remove(CoachStep.NewPage);
            var c = new Coach(learned);
            Assert.AreEqual(CoachStep.NewPage, c.Step);
            c.Observe(IntentKind.NewWorld);
            Assert.AreEqual(CoachStep.Done, c.Step);
        }

        [Test]
        public void ControllerPlayersAreTaughtButtons()
        {
            Assert.AreEqual("Pull the trigger on a card.", Coach.Text(CoachStep.PickCard, controllers: true));
            Assert.AreEqual("Hold grip over the island for rain, grip and A or X for sun.", Coach.Text(CoachStep.Rain, true));
            Assert.AreEqual("Pull both triggers and spread your arms to move time.", Coach.Text(CoachStep.TimeScrub, true));
            Assert.AreEqual("Press B or Y twice for a new page.", Coach.Text(CoachStep.NewPage, true));
            Assert.AreEqual(Coach.Text(CoachStep.Look), Coach.Text(CoachStep.Look, true), "looking is the same with controllers");
            for (var s = CoachStep.PickCard; s < CoachStep.Done; s++)
            {
                Assert.IsNotNull(Coach.Text(s, false), s.ToString());
                Assert.IsNotNull(Coach.Text(s, true), s.ToString());
            }
            Assert.IsNull(Coach.Text(CoachStep.Done, true));
        }

        [Test]
        public void PickingUpControllersRewordsTheHintOnShow()
        {
            var c = new Coach();
            Wait(c, 4f);
            Assert.AreEqual(Coach.Text(CoachStep.PickCard), c.Showing);
            c.UsingControllers = true;
            Assert.AreEqual("Pull the trigger on a card.", c.Showing);
            c.UsingControllers = false;
            Assert.AreEqual(Coach.Text(CoachStep.PickCard), c.Showing);
        }

        [Test]
        public void ControllersDoNotReplaceTheHandsHint()
        {
            var c = new Coach();
            c.SetHandsMissing(true);
            c.UsingControllers = true;
            Assert.AreEqual(Coach.HandsHint, c.Showing);
        }

        [Test]
        public void ControllerHintsAppearAfterTheIdlePause()
        {
            var c = new Coach { UsingControllers = true };
            Wait(c, 2f);
            Assert.IsNull(c.Showing);
            Wait(c, 2f);
            Assert.AreEqual("Pull the trigger on a card.", c.Showing);
        }
    }
}
