using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class IslandDetailTests
    {
        [Test]
        public void PageWordsCanLiftAHandClearOfThem()
        {
            // Just under the top edge of a wide block of words: lifting off is the short way, and it may go up.
            Assert.IsTrue(KeepClear.PushOffAnyWay(0.6f, 0.58f, 0.05f, 0.3f, 0.4f, 0.9f, 0.6f, out var dx, out var dy));
            Assert.AreEqual(0f, dx, 1e-6f);
            Assert.AreEqual(0.07f, dy, 1e-5f);
            Assert.IsFalse(KeepClear.PushOffAnyWay(0.6f, 0.58f + dy * 1.001f, 0.05f, 0.3f, 0.4f, 0.9f, 0.6f, out _, out _));
            // Near a side it still steps aside, and it leaves separate shapes alone.
            Assert.IsTrue(KeepClear.PushOffAnyWay(0.32f, 0.5f, 0.05f, 0.3f, 0.4f, 0.9f, 0.6f, out dx, out dy));
            Assert.AreEqual(-0.07f, dx, 1e-5f);
            Assert.AreEqual(0f, dy, 1e-6f);
            Assert.IsFalse(KeepClear.PushOffAnyWay(0f, 0f, 0.1f, 0.2f, -0.1f, 0.5f, 0.1f, out _, out _));
        }

        [Test]
        public void ASlipHangsAwayFromTheIslandsMiddle()
        {
            Assert.AreEqual(-1f, SlipSide.Choose(0f, 0.1f, 0.1f, 0.01f, float.NaN, 0f), "the middle is to the right: hang left");
            Assert.AreEqual(1f, SlipSide.Choose(0f, -0.1f, 0.1f, 0.01f, 0f, 0f), "no sky event: the usual side");
        }

        [Test]
        public void ASlipNeverHidesTheRainbowWhenTheOtherSideIsClear()
        {
            // The island's middle is to the right, so the slip would hang left; but the rainbow is on the left.
            Assert.AreEqual(1f, SlipSide.Choose(0f, 0.1f, 0.1f, 0.01f, -0.1f, 0.08f));
            // The rainbow on the right: left, as usual.
            Assert.AreEqual(-1f, SlipSide.Choose(0f, 0.1f, 0.1f, 0.01f, 0.12f, 0.08f));
            // Covered alike both ways (the speaker right under its crown): the usual side.
            Assert.AreEqual(-1f, SlipSide.Choose(0f, 0.1f, 0.05f, 0.01f, 0f, 0.3f));
            Assert.AreEqual(0.05f, SlipSide.Overlap(0f, 0.1f, 0.05f, 0.2f), 1e-6f);
            Assert.AreEqual(0f, SlipSide.Overlap(0f, 0.1f, 0.2f, 0.3f), 1e-6f);
        }

        [Test]
        public void ASpeakerInFrontOfTheArcNeverCoversMuchOfIt()
        {
            // Round 7's film: the speaker stood in front of the arc's middle, and the slip, hung above the head on either
            // side, covered 85% of it. Now the slip is a rectangle against the half ring, and some spot leaves 75% clear,
            // whatever the slip's size and however high the speaker's head comes up the arc.
            var arc = new SlipSide.Arc(0f, 0f, 1f, 0.7f);
            foreach (var width in new[] { 0.8f, 1.6f, 3f, 4.6f })
                foreach (var height in new[] { 0.4f, 0.8f, 1.4f, 2.2f })
                    foreach (var headY in new[] { -0.6f, -0.2f, 0.1f, 0.3f, 0.6f, 0.9f })
                        foreach (var usual in new[] { -1f, 1f })
                        {
                            var slip = new SlipSide.Slip(width, height, 0.05f, 0.04f, 0.12f, 3f);
                            var spot = SlipSide.Place(usual, 0f, headY, slip, arc, null);
                            var covered = SlipSide.ArcCovered(SlipSide.Rect(spot, 0f, headY, slip, arc), arc);
                            Assert.LessOrEqual(covered, SlipSide.ArcClear, $"{width} x {height}, head at {headY}: {spot} covers {covered:P0}");
                        }
            // Above the head on either side, the film's slip covered most of the arc; the spot taken does not.
            var big = new SlipSide.Slip(4.6f, 2.2f, 0.05f, 0.04f, 0.12f, 3f);
            Assert.Greater(SlipSide.ArcCovered(SlipSide.Rect(new SlipSide.Spot(-1f, SlipSide.Hang.Above), 0f, 0.3f, big), arc), 0.3f);
            Assert.Greater(SlipSide.ArcCovered(SlipSide.Rect(new SlipSide.Spot(1f, SlipSide.Hang.Above), 0f, 0.3f, big), arc), 0.3f);
        }

        [Test]
        public void ASlipKeepsClearOfTheLandmarkItNames()
        {
            var slip = new SlipSide.Slip(0.6f, 0.3f, 0.02f, 0.02f, 0.06f, 0.2f);
            // Nothing in the way: above the head, on the usual side.
            Assert.AreEqual(new SlipSide.Spot(-1f, SlipSide.Hang.Above), SlipSide.Place(-1f, 0f, 0f, slip, null, null));
            // The volcano it names stands up and to the left: the slip goes right.
            var volcano = new[] { new SlipSide.Box(-0.7f, -0.2f, -0.1f, 0.4f) };
            var spot = SlipSide.Place(-1f, 0f, 0f, slip, null, volcano);
            Assert.AreEqual(1f, spot.Side);
            Assert.AreEqual(0f, SlipSide.BoxCovered(SlipSide.Rect(spot, 0f, 0f, slip), volcano[0]), 1e-6f);
            // With a landmark on both sides above, it hangs low beside the shoulders.
            var both = new[] { volcano[0], new SlipSide.Box(0.1f, 0.05f, 0.7f, 0.5f) };
            Assert.AreEqual(SlipSide.Hang.Low, SlipSide.Place(-1f, 0f, 0f, slip, null, both).Hang);
            // No arc: it never climbs over nothing.
            Assert.AreNotEqual(SlipSide.Hang.Over, SlipSide.Place(-1f, 0f, 0f, slip, null, both).Hang);
            Assert.AreEqual(0f, SlipSide.BoxCovered(SlipSide.Rect(new SlipSide.Spot(1f, SlipSide.Hang.Above), 0f, 0f, slip), new SlipSide.Box(float.NaN, 0f, 1f, 1f)));
        }

        [Test]
        public void ASlipShowingStaysPutUnlessAnotherSpotIsClearlyBetter()
        {
            var arc = new SlipSide.Arc(0f, 0f, 1f, 0.7f);
            var slip = new SlipSide.Slip(1f, 0.5f, 0.05f, 0.04f, 0.12f, 1f);
            // Far to the right of the arc: the usual side (left) would cover its right leg, so it hangs right.
            var right = SlipSide.Place(-1f, 1.3f, 0.2f, slip, arc, null);
            Assert.AreEqual(1f, right.Side);
            // Walking a hair, it keeps its spot rather than flicking between two that are nearly as good.
            var current = new SlipSide.Spot(-1f, SlipSide.Hang.Low);
            var a = SlipSide.Cost(current, -1f, 1.3f, -0.4f, slip, arc, null);
            var b = SlipSide.Cost(SlipSide.Place(-1f, 1.3f, -0.4f, slip, arc, null), -1f, 1.3f, -0.4f, slip, arc, null);
            Assert.LessOrEqual(a, b + SlipSide.Hysteresis);
            Assert.AreEqual(current, SlipSide.Place(-1f, 1.3f, -0.4f, slip, arc, null, current));
            // Covering the arc badly, it moves.
            var bad = new SlipSide.Spot(-1f, SlipSide.Hang.Above);
            Assert.AreNotEqual(bad, SlipSide.Place(-1f, 0.2f, 0.2f, new SlipSide.Slip(2f, 1f, 0.05f, 0.04f, 0.12f, 2f), arc, null, bad));
            // Nothing that isn't a number moves it.
            Assert.AreEqual(bad, SlipSide.Place(-1f, float.NaN, 0f, slip, arc, null, bad));
            Assert.AreEqual(0f, SlipSide.ArcCovered(new SlipSide.Box(-5f, -5f, 5f, 5f), new SlipSide.Arc(0f, 0f, float.NaN, 0f)));
            Assert.AreEqual(1f, SlipSide.ArcCovered(new SlipSide.Box(-5f, -5f, 5f, 5f), arc), 1e-6f);
        }

        [Test]
        public void ALanternPoolFadesFromTheMiddleOut()
        {
            const int n = 6;
            var d = new float[n];
            var a = new float[n];
            GlowPool.Layers(n, 0.55f, d, a);
            Assert.AreEqual(1f, d[0], 1e-6f, "the widest layer is the pool's own size");
            for (var i = 1; i < n; i++) Assert.Less(d[i], d[i - 1], "each layer smaller than the one under it");
            foreach (var alpha in a) Assert.That(alpha, Is.InRange(0f, 1f));
            // Brightest at the lantern, nothing past the rim, never brighter further out, and a soft edge.
            var previous = 1f;
            for (var r = 0f; r <= 1.0001f; r += 0.05f)
            {
                var here = GlowPool.StackedAt(r, n, d, a);
                Assert.LessOrEqual(here, previous + 1e-6f, $"at {r}");
                previous = here;
            }
            Assert.AreEqual(0f, GlowPool.StackedAt(1.01f, n, d, a), 1e-6f);
            Assert.Less(GlowPool.StackedAt(0.95f, n, d, a), 0.05f, "the rim is faint, not a hard edge");
            Assert.Greater(GlowPool.StackedAt(0f, n, d, a), 0.4f, "the middle is plainly lit");
            // The stack follows the profile at the middle of each ring.
            for (var i = 0; i < n; i++)
            {
                var r = 1f - (i + 0.5f) / n;
                Assert.AreEqual(GlowPool.Profile(r, 0.55f), GlowPool.StackedAt(r, n, d, a), 1e-4f);
            }
        }

        [Test]
        public void ATenetIsRaisedOnceWithItsDeedAndPlace()
        {
            var f = new Faith();
            var raised = new List<Tenet>();
            f.TenetRaised += t => raised.Add(t);
            f.Note(IntentKind.Rain, "the Ash Terraces");
            f.Record(IntentKind.Rain, 1);
            f.Record(IntentKind.Rain, 1);
            Assert.AreEqual(0, raised.Count);
            f.Record(IntentKind.Rain, 2);
            f.Record(IntentKind.Rain, 3);
            Assert.AreEqual(1, raised.Count, "raised once, the third time");
            var t0 = raised[0];
            Assert.AreEqual(IntentKind.Rain, t0.Deed);
            Assert.AreEqual(2, t0.Day);
            Assert.AreEqual("the Ash Terraces", t0.Note);
            StringAssert.Contains("Ash Terraces", t0.Text);
            Assert.AreEqual(0, t0.Index);
            for (var i = 0; i < Faith.TenetAfter; i++) f.Record(IntentKind.Sun, 4);
            Assert.AreEqual(2, raised.Count);
            Assert.AreEqual(1, raised[1].Index);
            Assert.AreEqual(2, f.Raised.Count);
        }

        [Test]
        public void TheShrinesHandIsPosedAsTheDeedWasDone()
        {
            Assert.AreEqual(ShrinePose.PalmDown, Shrine.PoseFor(IntentKind.Rain));
            Assert.AreEqual(ShrinePose.PalmUp, Shrine.PoseFor(IntentKind.Sun));
            Assert.AreEqual(ShrinePose.Pinch, Shrine.PoseFor(IntentKind.PlaceGift));
            Assert.AreEqual(ShrinePose.Point, Shrine.PoseFor(IntentKind.Watch));
            Assert.AreEqual(ShrinePose.Cupped, Shrine.PoseFor(IntentKind.Whisper));
            Assert.AreEqual(ShrinePose.Spread, Shrine.PoseFor(IntentKind.TimeScrub));
            // About two cells across, and villagers keep a ring further off, so it stands clear of the crowd.
            Assert.GreaterOrEqual(Shrine.RadiusInCells, 0.75f);
            Assert.Greater(Shrine.KeepOffInCells, Shrine.RadiusInCells);
        }

        [Test]
        public void AShrineClearsTheTreesRoundItAndInFrontOfIt()
        {
            // Round 12's film: the shrine stood in a grove, a hand among the pines. Trees round it and in the lane toward
            // the viewer go when it rises; the rest of the grove stays.
            const float cell = 0.03f;
            Assert.IsTrue(Shrine.Clears(0.01f, 0.01f, cell), "right beside it");
            Assert.IsTrue(Shrine.Clears(0f, -0.09f, cell), "in front, between it and the viewer");
            Assert.IsTrue(Shrine.Clears(0.045f, 0.02f, cell, 0.005f), "its boughs reach into the ring");
            Assert.IsFalse(Shrine.Clears(0f, 0.09f, cell), "behind it, it stays");
            Assert.IsFalse(Shrine.Clears(0.09f, -0.03f, cell), "well to the side, it stays");
            Assert.IsFalse(Shrine.Clears(0f, -0.2f, cell), "far in front, it stays");
            Assert.IsFalse(Shrine.Clears(float.NaN, 0f, cell));
            Assert.IsFalse(Shrine.Clears(0f, 0f, 0f));
            // The ring villagers keep off is wider than the plinth by at least half a cell.
            Assert.GreaterOrEqual(Shrine.KeepOffInCells - Shrine.RadiusInCells, 0.5f);
            Assert.Greater(Shrine.TreesClearInCells, Shrine.KeepOffInCells);
        }

        [Test]
        public void AShrineStandsOnClearLandNearestWhereItHappened()
        {
            const float r = 0.008f, step = 0.01f;
            System.Func<float, float, bool> land = (x, z) => x * x + z * z <= 0.12f * 0.12f;
            // A clear spot: right there.
            Assert.IsTrue(Shrine.Place(0.02f, 0.01f, r, step, null, land, out var sx, out var sz));
            Assert.AreEqual(0.02f, sx, 1e-6f);
            Assert.AreEqual(0.01f, sz, 1e-6f);
            // A building on it: just in front of the building (the viewer's side, -z), clear of it.
            var house = new List<Footprint> { new Footprint(0.02f, 0.01f, 0.012f, 0.012f) };
            Assert.IsTrue(Shrine.Place(0.02f, 0.01f, r, step, house, land, out sx, out sz));
            Assert.IsTrue(Shrine.Fits(sx, sz, r, house, land));
            Assert.AreEqual(0.02f, sx, 1e-4f, "straight in front");
            Assert.Less(sz, 0.01f);
            // A second shrine keeps clear of the first.
            house.Add(Footprint.Circle(sx, sz, r));
            Assert.IsTrue(Shrine.Place(0.02f, 0.01f, r, step, house, land, out var tx, out var tz));
            Assert.IsTrue(Shrine.Fits(tx, tz, r, house, land));
            // Off the coast it comes back onto the land; with no land anywhere near, nowhere.
            Assert.IsTrue(Shrine.Place(0.125f, 0f, r, step, null, land, out sx, out sz));
            Assert.IsTrue(land(sx, sz));
            Assert.IsFalse(Shrine.Place(1f, 1f, r, step, null, land, out _, out _));
        }

        [Test]
        public void ASlipTheWorldHidesMovesToASpotTheEyeCanSee()
        {
            // Round 12's film: a slip hung above the head, behind a house's roof. Something nearer than the slip that
            // stands over the usual spot makes another spot cheaper, even one that covers a little of a landmark.
            var slip = new SlipSide.Slip(1f, 0.4f, 0.05f, 0.05f, 0.1f, 0.5f);
            var usual = new SlipSide.Spot(-1f, SlipSide.Hang.Above);
            var roof = new SlipSide.Occluder(SlipSide.Rect(usual, 0f, 0f, slip), 0.5f);
            var world = new List<SlipSide.Occluder> { roof };
            System.Func<SlipSide.Spot, float> hidden = s => SlipSide.Hidden(SlipSide.Rect(s, 0f, 0f, slip), 1f, world);
            Assert.AreEqual(1f, hidden(usual), 1e-6f, "the roof hides the whole usual spot");
            Assert.AreEqual(0f, SlipSide.Hidden(SlipSide.Rect(usual, 0f, 0f, slip), 0.4f, world), 1e-6f, "a slip nearer than the roof is not hidden");
            var spot = SlipSide.Place(-1f, 0f, 0f, slip, null, null, null, hidden);
            Assert.AreNotEqual(usual, spot);
            Assert.AreEqual(0f, hidden(spot), 1e-6f);
            // Nothing in the way: the usual spot, as before.
            Assert.AreEqual(usual, SlipSide.Place(-1f, 0f, 0f, slip, null, null, null, s => 0f));
            // A showing slip that becomes hidden leaves its spot, hysteresis or not.
            Assert.AreNotEqual(usual, SlipSide.Place(-1f, 0f, 0f, slip, null, null, usual, hidden));
            // What isn't a number hides nothing.
            Assert.AreEqual(usual, SlipSide.Place(-1f, 0f, 0f, slip, null, null, null, s => float.NaN));
        }

        [Test]
        public void ASlipHiddenEverywhereIsDrawnInFrontOfWhatHidIt()
        {
            // The grid tests the middles of equal strips, inside the paper.
            Assert.AreEqual(0.5f / SlipSide.GridSteps, SlipSide.GridAt(0), 1e-6f);
            Assert.AreEqual(0.5f, SlipSide.GridAt(SlipSide.GridSteps / 2), 1e-6f);
            Assert.AreEqual(1f - 0.5f / SlipSide.GridSteps, SlipSide.GridAt(SlipSide.GridSteps - 1), 1e-6f);
            Assert.AreEqual(0f, SlipSide.Hidden(0, 0));
            Assert.AreEqual(1f, SlipSide.Hidden(12, 9));
            // A wall over everything at 0.6 m, the slip at 0.8 m: drawn to 0.59 m, the same size as the eye sees it.
            Assert.AreEqual(0.59f / 0.8f, SlipSide.PullToward(0.8f, 0.6f, 0.01f), 1e-5f);
            Assert.AreEqual(1f, SlipSide.PullToward(0.8f, 0.9f), "nothing nearer: where it is");
            Assert.AreEqual(1f, SlipSide.PullToward(0.8f, float.PositiveInfinity));
            Assert.AreEqual(1f, SlipSide.PullToward(float.NaN, 0.2f));
            Assert.AreEqual(SlipSide.PullLeast, SlipSide.PullToward(0.8f, 0.01f), 1e-6f, "never into the face");
            for (var n = 0f; n <= 1f; n += 0.05f)
            {
                var k = SlipSide.PullToward(1f, n);
                Assert.That(k, Is.InRange(SlipSide.PullLeast, 1f));
            }
        }
    }
}
