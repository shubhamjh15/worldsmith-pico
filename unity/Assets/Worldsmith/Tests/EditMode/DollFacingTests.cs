using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class DollFacingTests
    {
        [Test]
        public void AWalkingDollNeverShowsTheViewerItsEdge()
        {
            foreach (var start in new[] { false, true })
                for (var walk = -180f; walk <= 180f; walk += 2.5f)
                {
                    var back = start;
                    var facing = DollFacing.Toward(walk, ref back);
                    Assert.LessOrEqual(DollFacing.OffAxis(facing), 45f, $"walking at {walk} (back first: {start}) it faces {facing}");
                }
        }

        [Test]
        public void ItFacesTheViewerWalkingTowardThemAndShowsItsBackWalkingAway()
        {
            var back = false;
            Assert.AreEqual(0f, DollFacing.Toward(0f, ref back), 1e-4);
            Assert.IsFalse(back);
            Assert.AreEqual(180f, System.Math.Abs(DollFacing.Toward(180f, ref back)), 1e-4);
            Assert.IsTrue(back);
        }

        [Test]
        public void AcrossTheViewItIsThreeQuarterOnTowardWhereItGoes()
        {
            var back = false;
            var right = DollFacing.Toward(90f, ref back);
            Assert.That(right, Is.InRange(25f, DollFacing.MaxOff), "walking to one side it turns that way, three-quarter on");
            back = false;
            var left = DollFacing.Toward(-90f, ref back);
            Assert.AreEqual(-right, left, 1e-4, "and the same the other way");
        }

        [Test]
        public void WalkingAcrossTheViewItKeepsTheSideItShowed()
        {
            // A doll walking just past side-on doesn't flip to and fro with every wobble of its path.
            var back = false;
            foreach (var walk in new[] { 88f, 95f, 101f, 92f, 105f, 97f })
            {
                DollFacing.Toward(walk, ref back);
                Assert.IsFalse(back, $"at {walk}");
            }
            DollFacing.Toward(130f, ref back);
            Assert.IsTrue(back, "well past side-on it turns its back");
            foreach (var walk in new[] { 85f, 78f, 92f })
            {
                DollFacing.Toward(walk, ref back);
                Assert.IsTrue(back, $"and keeps it at {walk}");
            }
            DollFacing.Toward(40f, ref back);
            Assert.IsFalse(back);
        }

        [Test]
        public void TurningRoundItFlipsInsteadOfSweepingThroughTheEdge()
        {
            // A doll walks a full circle, step by step; it turns a little at a time toward where it should face, and
            // flips whenever that would pass its edge. However it turns, it is never seen more than 45 degrees off.
            var back = false;
            var facing = 0f;
            var flips = 0;
            for (var walk = 0f; walk <= 720f; walk += 3f)
            {
                var goal = DollFacing.Toward(walk, ref back);
                if (DollFacing.NeedsFlip(facing, goal)) { facing = goal; flips++; }
                else
                {
                    var d = DollFacing.Wrap(goal - facing);
                    facing = DollFacing.Wrap(facing + System.Math.Max(-8f, System.Math.Min(8f, d)));
                }
                Assert.LessOrEqual(DollFacing.OffAxis(facing), 45f, $"walking at {walk} it faces {facing}");
            }
            Assert.That(flips, Is.InRange(2, 6), "two turns round, two flips each");
        }

        [Test]
        public void AStandingDollTurnsBackFromSideOnAsTheViewerWalksRound()
        {
            var back = false;
            Assert.AreEqual(DollFacing.MaxOff, DollFacing.Settle(90f, ref back), 1e-4);
            Assert.AreEqual(20f, DollFacing.Settle(20f, ref back), 1e-4, "already facing the viewer, it stays put");
            Assert.AreEqual(150f, DollFacing.Settle(150f, ref back), 1e-4, "its back three-quarter on, it stays put");
            Assert.IsTrue(back);
            Assert.AreEqual(-140f, DollFacing.Settle(-100f, ref back), 1e-4);
        }

        [Test]
        public void AFlipFoldsToNothingHalfWayAndOpensAgain()
        {
            Assert.AreEqual(1f, DollFacing.FlipWidth(0f), 1e-5);
            Assert.AreEqual(0f, DollFacing.FlipWidth(DollFacing.FlipSeconds * 0.5f), 1e-4);
            Assert.AreEqual(1f, DollFacing.FlipWidth(DollFacing.FlipSeconds), 1e-5);
            Assert.IsFalse(DollFacing.FlipTurned(DollFacing.FlipSeconds * 0.3f));
            Assert.IsTrue(DollFacing.FlipTurned(DollFacing.FlipSeconds * 0.6f));
            Assert.LessOrEqual(DollFacing.FlipSeconds, 0.15f, "quick, so the edge is never held");
            Assert.IsTrue(DollFacing.NeedsFlip(30f, 150f));
            Assert.IsTrue(DollFacing.NeedsFlip(-35f, -160f));
            Assert.IsFalse(DollFacing.NeedsFlip(35f, -35f), "from one three-quarter to the other it turns through the front");
            Assert.IsFalse(DollFacing.NeedsFlip(150f, -150f), "and through the back");
        }
    }
}
