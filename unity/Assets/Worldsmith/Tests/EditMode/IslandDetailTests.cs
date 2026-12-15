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
    }
}
