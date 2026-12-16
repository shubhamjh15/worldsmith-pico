using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Tests
{
    public class GestureRouterTests
    {
        private static HandTarget Villager => new HandTarget { Kind = TargetKind.Villager, Id = "ada", Name = "Ada" };
        private static HandTarget Farm => new HandTarget { Kind = TargetKind.Structure, Id = "farm", Name = "the farm", Cell = new Cell(3, 4) };
        private static HandTarget Ground => new HandTarget { Kind = TargetKind.Ground, Cell = new Cell(5, 6) };
        private static HandTarget Book => new HandTarget { Kind = TargetKind.Book };

        [Test]
        public void PinchMeansDifferentThingsOnDifferentTargets()
        {
            var r = new GestureRouter();
            Assert.AreEqual(IntentKind.Whisper, r.Route(Gesture.PinchTap, Villager, 0, 0).Kind);
            Assert.AreEqual(IntentKind.Inspect, r.Route(Gesture.PinchTap, Farm, 0, 0).Kind);
            Assert.AreEqual(IntentKind.OpenChronicle, r.Route(Gesture.PinchTap, Book, 0, 0).Kind);
            Assert.AreEqual(IntentKind.StartWriting, r.Route(Gesture.PinchTap, new HandTarget { Kind = TargetKind.Quill }, 0, 0).Kind);
            Assert.IsTrue(r.Route(Gesture.PinchTap, HandTarget.Nothing, 0, 0).IsNone);
        }

        [Test]
        public void RainNeedsAHeldPalmAndHasACooldown()
        {
            var r = new GestureRouter();
            Assert.IsTrue(r.Route(Gesture.PalmOver, Farm, 0.5f, 0f).IsNone, "a passing hand does nothing");
            var rain = r.Route(Gesture.PalmOver, Farm, 1.5f, 1f);
            Assert.AreEqual(IntentKind.Rain, rain.Kind);
            StringAssert.Contains("the farm", rain.WorldDescription);
            Assert.IsTrue(r.Route(Gesture.PalmOver, Farm, 1.5f, 3f).IsNone, "cooldown");
            Assert.AreEqual(IntentKind.Sun, r.Route(Gesture.PalmOver, Farm, 1.5f, 10f, palmUp: true).Kind);
        }

        [Test]
        public void StretchScrubsTimeAndIgnoresJitter()
        {
            var r = new GestureRouter();
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.01f, 0).IsNone);
            Assert.AreEqual(6.24f, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.25f, 0.1f).Amount, 1e-4f,
                "the stretch built before it armed is used, not lost");
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.01f, 0.2f).IsNone, "jitter while stretching");
            Assert.AreEqual(-6f, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, -0.25f, 0.3f).Amount, 1e-4f);
        }

        [Test]
        public void AStretchMustBuildUpBeforeTimeMoves()
        {
            var r = new GestureRouter();
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.03f, 0f).IsNone, "3 cm alone is not yet a stretch");
            var scrub = r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.03f, 0.5f);
            Assert.AreEqual(IntentKind.TimeScrub, scrub.Kind);
            Assert.AreEqual(0.06f * GestureRouter.HoursPerMetre, scrub.Amount, 1e-4f);
            Assert.AreEqual(IntentKind.TimeScrub, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.03f, 1.2f).Kind,
                "once armed, a slow pull keeps moving time");
        }

        [Test]
        public void ANewStretchWaitsOutTheCooldownAndBuildsUpAgain()
        {
            var r = new GestureRouter();
            Assert.AreEqual(IntentKind.TimeScrub, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.1f, 0f).Kind);
            // Hands let go and come back together: a new stretch inside the cooldown does nothing.
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.1f, 1.2f).IsNone, "cooldown");
            // Long after, a lone 3 cm twitch is not enough; a real pull is.
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.03f, 10f).IsNone);
            Assert.AreEqual(IntentKind.TimeScrub, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.03f, 10.3f).Kind);
        }

        [Test]
        public void TheToursScrubLandsInOneFrame()
        {
            // The guided tour's Scrub move injects its arming and its pull in the same frame, so both reach the router
            // at the same Time.time: the pull must scrub on the first try, with the whole 25 cm counted.
            foreach (var now in new[] { 0f, 37.25f, 1000f })
            {
                var r = new GestureRouter();
                Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, GuidedTour.ScrubArm, now).IsNone, "the arming report alone moves nothing");
                var scrub = r.Route(Gesture.TwoHandStretch, Ground, GuidedTour.ScrubPull, now);
                Assert.AreEqual(IntentKind.TimeScrub, scrub.Kind, $"the pull at the same time ({now}) scrubs");
                Assert.AreEqual((GuidedTour.ScrubArm + GuidedTour.ScrubPull) * GestureRouter.HoursPerMetre, scrub.Amount, 1e-4f);
            }

            // A scrub of the player's own long before doesn't get in the way.
            var after = new GestureRouter();
            Assert.AreEqual(IntentKind.TimeScrub, after.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.1f, 5f).Kind);
            Assert.IsTrue(after.Route(Gesture.TwoHandStretch, HandTarget.Nothing, GuidedTour.ScrubArm, 20f).IsNone);
            Assert.AreEqual(IntentKind.TimeScrub, after.Route(Gesture.TwoHandStretch, HandTarget.Nothing, GuidedTour.ScrubPull, 20f).Kind);
        }

        [Test]
        public void StretchIgnoresBadNumbers()
        {
            var r = new GestureRouter();
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, float.NaN, 0f).IsNone);
            Assert.IsTrue(r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, float.PositiveInfinity, 0f).IsNone);
        }

        [Test]
        public void ASwipeTurnsOnePageAtATime()
        {
            var r = new GestureRouter();
            Assert.AreEqual(IntentKind.NewWorld, r.Route(Gesture.PageSwipe, Book, 0, 0f).Kind);
            Assert.IsTrue(r.Route(Gesture.PageSwipe, Book, 0, 0.5f).IsNone, "one flick, one page");
            Assert.AreEqual(IntentKind.NewWorld, r.Route(Gesture.PageSwipe, Book, 0, 1.5f).Kind);
        }

        [Test]
        public void ASteadyHoldOnACardTheAtlasOrTheQuillIsATap()
        {
            var r = new GestureRouter();
            var card = new HandTarget { Kind = TargetKind.Card, Id = "Forgive Bo." };
            var quill = new HandTarget { Kind = TargetKind.Quill };
            Assert.AreEqual(IntentKind.PickCard, r.Route(Gesture.PinchHold, card, 0.8f, 0, moved: 0.01f).Kind);
            Assert.AreEqual("Forgive Bo.", r.Route(Gesture.PinchHold, card, 0.8f, 0).Target.Id);
            Assert.AreEqual(IntentKind.OpenChronicle, r.Route(Gesture.PinchHold, Book, 0.8f, 0).Kind);
            Assert.AreEqual(IntentKind.StartWriting, r.Route(Gesture.PinchHold, quill, 0.8f, 0, moved: GestureRouter.TapSlop).Kind);
            Assert.IsTrue(r.Route(Gesture.PinchHold, card, 0.8f, 0, moved: 0.08f).IsNone, "a hand that wandered off is not a tap");
            Assert.IsTrue(r.Route(Gesture.PinchHold, card, 0.2f, 0).IsNone, "too short to be a hold");
            Assert.AreEqual(IntentKind.PlaceGift, r.Route(Gesture.PinchHold, Ground, 0.8f, 0, moved: 0.08f).Kind,
                "the ground keeps its own hold");
        }

        [Test]
        public void HoldOnGroundLeavesAGiftTheVillagersHearAbout()
        {
            var r = new GestureRouter();
            Assert.IsTrue(r.Route(Gesture.PinchHold, Ground, 0.2f, 0).IsNone);
            var gift = r.Route(Gesture.PinchHold, Ground, 0.8f, 0);
            Assert.AreEqual(IntentKind.PlaceGift, gift.Kind);
            StringAssert.Contains("the village", gift.WorldDescription, "no name falls back to the village");
            StringAssert.DoesNotContain("5,6", gift.WorldDescription, "villagers hear a place, not grid numbers");
            var named = r.Route(Gesture.PinchHold, new HandTarget { Kind = TargetKind.Ground, Name = "the meadow", Cell = new Cell(5, 6) }, 0.8f, 0);
            Assert.AreEqual("A giant hand left a gift in the meadow", named.WorldDescription);
        }

        [Test]
        public void SwipeOnlyTurnsThePageOnTheBook()
        {
            var r = new GestureRouter();
            Assert.AreEqual(IntentKind.NewWorld, r.Route(Gesture.PageSwipe, Book, 0, 0).Kind);
            Assert.IsTrue(r.Route(Gesture.PageSwipe, Farm, 0, 0).IsNone);
        }

        [Test]
        public void WhisperDescriptionIsQuotedAndCapped()
        {
            Assert.IsNull(GestureRouter.DescribeWhisper(Villager, " "));
            Assert.IsNull(GestureRouter.DescribeWhisper(Farm, "hello"));
            var d = GestureRouter.DescribeWhisper(Villager, new string('a', 300));
            StringAssert.StartsWith("A voice from the sky whispered to Ada:", d);
            Assert.Less(d.Length, 200);
        }
    
        [Test]
        public void TappingACardPicksIt()
        {
            var card = new HandTarget { Kind = TargetKind.Card, Id = "Forgive Bo." };
            var intent = new GestureRouter().Route(Gesture.PinchTap, card, 0, 0);
            Assert.AreEqual(IntentKind.PickCard, intent.Kind);
            Assert.AreEqual("Forgive Bo.", intent.Target.Id);
        }

        [Test]
        public void WhisperCardsAreStablePersonalAndThree()
        {
            var ada = new VillagerPlan { id = "a", name = "Ada", goal = "Grow the biggest pumpkin." };
            var bo = new VillagerPlan { id = "b", name = "Bo" };
            var all = new[] { ada, bo };
            var day1 = WhisperCards.For(ada, all, 1);
            Assert.AreEqual(3, day1.Count);
            foreach (var card in day1) Assert.LessOrEqual(card.Length, WhisperCards.MaxLength, card);
            CollectionAssert.AreEqual(day1, WhisperCards.For(ada, all, 1), "same day, same cards");
            CollectionAssert.AllItemsAreUnique(day1);
            Assert.AreEqual(3, WhisperCards.For(new VillagerPlan { id = "solo" }, null, 2).Count);
        }
}
}
