using NUnit.Framework;
using Worldsmith.Core;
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
            Assert.AreEqual(6f, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, 0.25f, 0).Amount, 1e-4f);
            Assert.AreEqual(-6f, r.Route(Gesture.TwoHandStretch, HandTarget.Nothing, -0.25f, 0).Amount, 1e-4f);
        }

        [Test]
        public void HoldOnGroundLeavesAGiftTheVillagersHearAbout()
        {
            var r = new GestureRouter();
            Assert.IsTrue(r.Route(Gesture.PinchHold, Ground, 0.2f, 0).IsNone);
            var gift = r.Route(Gesture.PinchHold, Ground, 0.8f, 0);
            Assert.AreEqual(IntentKind.PlaceGift, gift.Kind);
            StringAssert.Contains("5,6", gift.WorldDescription);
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
