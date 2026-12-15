using NUnit.Framework;
using Worldsmith.Core.Design;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class RopeBridgeTests
    {
        [Test]
        public void PlankCountFollowsTheSpanWithinLimits()
        {
            Assert.AreEqual(RopeBridge.MinPlanks, RopeBridge.Planks(0.02f));
            Assert.AreEqual(RopeBridge.MinPlanks, RopeBridge.Planks(0f));
            Assert.AreEqual(13, RopeBridge.Planks(0.31f));
            Assert.AreEqual(RopeBridge.MaxPlanks, RopeBridge.Planks(3f));
            Assert.LessOrEqual(RopeBridge.Planks(0.2f), RopeBridge.Planks(0.4f));
        }

        [Test]
        public void SagGrowsWithTheSpanButStaysModest()
        {
            Assert.AreEqual(RopeBridge.MinSag, RopeBridge.Sag(0.05f), 1e-6f);
            Assert.AreEqual(0.021f, RopeBridge.Sag(0.3f), 1e-6f);
            Assert.AreEqual(RopeBridge.MaxSag, RopeBridge.Sag(2f), 1e-6f);
        }

        [Test]
        public void DropHangsFromBothEndsAndIsDeepestInTheMiddle()
        {
            const float sag = 0.02f;
            Assert.AreEqual(0f, RopeBridge.Drop(0f, sag), 1e-6f);
            Assert.AreEqual(0f, RopeBridge.Drop(1f, sag), 1e-6f);
            Assert.AreEqual(-sag, RopeBridge.Drop(0.5f, sag), 1e-6f);
            Assert.AreEqual(RopeBridge.Drop(0.2f, sag), RopeBridge.Drop(0.8f, sag), 1e-6f, "symmetric");
            Assert.Less(RopeBridge.Drop(0.4f, sag), RopeBridge.Drop(0.2f, sag), "lower nearer the middle");
            Assert.AreEqual(0f, RopeBridge.Drop(-1f, sag), 1e-6f, "clamped to the span");
        }

        [Test]
        public void SlopeMatchesTheCurve()
        {
            const float sag = 0.03f, h = 1e-3f;
            foreach (var t in new[] { 0.1f, 0.3f, 0.5f, 0.75f })
            {
                var numeric = (RopeBridge.Drop(t + h, sag) - RopeBridge.Drop(t - h, sag)) / (2f * h);
                Assert.AreEqual(numeric, RopeBridge.Slope(t, sag), 1e-3f, $"t = {t}");
            }
            Assert.Less(RopeBridge.Slope(0.1f, sag), 0f, "going down from the near end");
            Assert.Greater(RopeBridge.Slope(0.9f, sag), 0f, "coming up to the far end");
            Assert.AreEqual(0f, RopeBridge.Slope(0.5f, sag), 1e-6f);
        }

        [Test]
        public void PlanksSitBetweenTheEndsInOrder()
        {
            const int n = 10;
            Assert.AreEqual(0.05f, RopeBridge.PlankAt(0, n), 1e-6f);
            Assert.AreEqual(0.95f, RopeBridge.PlankAt(n - 1, n), 1e-6f);
            for (var i = 1; i < n; i++) Assert.Greater(RopeBridge.PlankAt(i, n), RopeBridge.PlankAt(i - 1, n));
            Assert.AreEqual(0.5f, RopeBridge.PlankAt(0, 0), 1e-6f);
        }

        [Test]
        public void PlanksComeInOneAfterAnotherFromTheNearEnd()
        {
            const int n = 12;
            for (var i = 0; i < n; i++) Assert.AreEqual(0f, RopeBridge.PlankShown(i, n, 0f), 1e-6f);
            for (var i = 0; i < n; i++) Assert.AreEqual(1f, RopeBridge.PlankShown(i, n, 1f), 1e-6f, $"plank {i} done");
            var half = 0.5f;
            Assert.AreEqual(1f, RopeBridge.PlankShown(0, n, half), 1e-6f);
            Assert.AreEqual(0f, RopeBridge.PlankShown(n - 1, n, half), 1e-6f);
            for (var i = 1; i < n; i++)
                Assert.LessOrEqual(RopeBridge.PlankShown(i, n, half), RopeBridge.PlankShown(i - 1, n, half));
        }

        [Test]
        public void ThePorterWalksOutWithAPlankAndBackForAnother()
        {
            const float legs = 0.5f; // one way every two seconds
            Assert.AreEqual(0f, RopeBridge.PorterAt(0f, 0.6f, legs, out var outbound), 1e-6f, "starts at the near end");
            Assert.IsTrue(outbound);
            var mid = RopeBridge.PorterAt(1f, 0.6f, legs, out outbound);
            Assert.IsTrue(outbound, "walking out first");
            Assert.AreEqual(0.3f * RopeBridge.PorterReach, mid, 1e-4f, "halfway out at half a leg");
            var back = RopeBridge.PorterAt(3f, 0.6f, legs, out outbound);
            Assert.IsFalse(outbound, "then back for another plank");
            Assert.AreEqual(mid, back, 1e-4f);
            for (var t = 0f; t < 20f; t += 0.13f)
            {
                var at = RopeBridge.PorterAt(t, 0.6f, legs, out _);
                Assert.That(at, Is.InRange(0f, 0.6f), $"never past the newest plank at {t} s");
            }
            Assert.AreEqual(0f, RopeBridge.PorterAt(1.3f, 0f, legs, out _), 1e-6f, "waits on the shore until a plank is down");
            // Eased: slow at the ends, where planks are set down and picked up.
            var nearEnd = RopeBridge.PorterAt(0.1f, 1f, legs, out _);
            Assert.Less(nearEnd, 0.05f * RopeBridge.PorterReach);
        }

        [Test]
        public void KeepClearLeavesSeparateShapesAlone()
        {
            Assert.IsFalse(KeepClear.PushOff(0f, 0f, 0.1f, 0.2f, -0.1f, 0.5f, 0.1f, out var dx, out var dy));
            Assert.AreEqual(0f, dx);
            Assert.AreEqual(0f, dy);
        }

        [Test]
        public void KeepClearPushesTheShortWayButNeverUp()
        {
            // Overlapping the left edge of a wide slip: out to the left.
            Assert.IsTrue(KeepClear.PushOff(0.25f, 0.5f, 0.1f, 0.3f, 0.4f, 0.9f, 0.6f, out var dx, out var dy));
            Assert.AreEqual(-0.05f, dx, 1e-5f);
            Assert.AreEqual(0f, dy, 1e-6f);
            // Just under the middle of a wide slip: down.
            Assert.IsTrue(KeepClear.PushOff(0.6f, 0.38f, 0.05f, 0.3f, 0.4f, 0.9f, 0.6f, out dx, out dy));
            Assert.AreEqual(0f, dx, 1e-6f);
            Assert.AreEqual(-0.03f, dy, 1e-5f);
            // Just over the top of it: never pushed up, and clear of it afterwards.
            Assert.IsTrue(KeepClear.PushOff(0.6f, 0.62f, 0.05f, 0.3f, 0.4f, 0.9f, 0.6f, out dx, out dy));
            Assert.LessOrEqual(dy, 0f);
            Assert.IsFalse(KeepClear.PushOff(0.6f + dx * 1.001f, 0.62f + dy * 1.001f, 0.05f, 0.3f, 0.4f, 0.9f, 0.6f, out _, out _));
        }
    }
}
