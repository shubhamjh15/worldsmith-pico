using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class GazeAttentionTests
    {
        private const float Frame = 1f / 60f;

        /// <summary>Feeds the same gaze for a number of seconds and returns every moment raised.</summary>
        private static List<GazeEvent> Look(GazeAttention g, string at, float seconds)
        {
            var events = new List<GazeEvent>();
            for (var t = 0f; t < seconds - 1e-4f; t += Frame)
            {
                var e = g.Update(at, Frame);
                if (e.Moment != GazeMoment.None) events.Add(e);
            }
            return events;
        }

        [Test]
        public void StareProgressFillsFromNoticeToStare()
        {
            var g = new GazeAttention();
            Look(g, "mira", 0.4f);
            Assert.AreEqual(0f, g.StareProgress, "nothing is noticed yet");
            Look(g, "mira", GazeAttention.NoticeAfter - 0.4f + (GazeAttention.StareAfter - GazeAttention.NoticeAfter) * 0.5f);
            Assert.AreEqual(0.5f, g.StareProgress, 0.05f);
            Look(g, "mira", GazeAttention.StareAfter);
            Assert.AreEqual(1f, g.StareProgress);
            Look(g, null, 1f);
            Assert.AreEqual(0f, g.StareProgress, "looking away empties it");
        }

        [Test]
        public void AGlanceIsNotNoticed()
        {
            var g = new GazeAttention();
            Assert.IsEmpty(Look(g, "mira", 0.4f));
            Assert.IsFalse(g.HasNoticed);
        }

        [Test]
        public void HoldingTheGazeIsNoticedOnceThenBecomesAStare()
        {
            var g = new GazeAttention();
            var events = Look(g, "mira", 5f);
            Assert.AreEqual(2, events.Count);
            Assert.AreEqual(GazeMoment.Noticed, events[0].Moment);
            Assert.AreEqual(GazeMoment.Stared, events[1].Moment);
            Assert.AreEqual("mira", events[1].Id);
        }

        [Test]
        public void ABlinkDoesNotBreakAttention()
        {
            var g = new GazeAttention();
            Look(g, "mira", 1f);
            Assert.IsEmpty(Look(g, null, 0.15f), "shorter than the grace period");
            Look(g, "mira", 0.1f);
            Assert.AreEqual("mira", g.Target);
            Assert.IsTrue(g.HasNoticed);
        }

        [Test]
        public void LookingAwayAfterBeingNoticedIsReported()
        {
            var g = new GazeAttention();
            Look(g, "mira", 1f);
            var events = Look(g, null, 0.5f);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(GazeMoment.LookedAway, events[0].Moment);
            Assert.AreEqual("mira", events[0].Id);
            Assert.IsNull(g.Target);
        }

        [Test]
        public void SwitchingVillagersMovesAttentionToTheNewOne()
        {
            var g = new GazeAttention();
            Look(g, "mira", 1f);
            var events = Look(g, "tobi", 1.5f);
            Assert.AreEqual(GazeMoment.LookedAway, events[0].Moment);
            Assert.AreEqual("mira", events[0].Id);
            Assert.AreEqual(GazeMoment.Noticed, events[1].Moment);
            Assert.AreEqual("tobi", events[1].Id);
        }

        [Test]
        public void AFrameHitchDoesNotCountAsALongLook()
        {
            var g = new GazeAttention();
            g.Update("mira", Frame);
            Assert.AreEqual(GazeMoment.None, g.Update("mira", 5f).Moment, "dt is capped at 0.1 s");
        }

        [Test]
        public void StaringIsADeedTheVillageCanBelieveIn()
        {
            var f = new Faith();
            f.Record(IntentKind.Watch, 1);
            f.Record(IntentKind.Watch, 1);
            StringAssert.Contains("the giant's eye", f.Record(IntentKind.Watch, 1));
        }
    }
}
