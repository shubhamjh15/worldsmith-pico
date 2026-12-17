using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>Things cut by the frame's edges in a move, the nudges that clear them, and the move's end (EdgeCut).</summary>
    public class EdgeCutTests
    {
        [Test]
        public void TheShareOutIsTheLargerPastEitherEdge()
        {
            Assert.AreEqual(0f, EdgeCut.OutAcross(0.2f, 0.4f), "inside");
            Assert.AreEqual(0.25f, EdgeCut.OutAcross(-0.05f, 0.15f), 1e-5f, "a quarter past the left");
            Assert.AreEqual(0.5f, EdgeCut.OutAcross(0.9f, 1.1f), 1e-5f, "half past the right");
            Assert.AreEqual(1f, EdgeCut.OutAcross(1.2f, 1.4f), "wholly out");
            Assert.AreEqual(0.4f, EdgeCut.OutUpDown(-0.04f, 0.06f), 1e-5f, "round 16's villager by the bottom");
            Assert.AreEqual(0f, EdgeCut.OutAcross(0.5f, 0.5f), "no width");
            Assert.AreEqual(0f, EdgeCut.OutUpDown(float.NaN, 0.5f));
        }

        [Test]
        public void ABoxIsCutWhenMoreThanALittleButNotAllOfItIsOut()
        {
            Assert.IsFalse(EdgeCut.IsCut(0f, 0.1f));
            Assert.IsFalse(EdgeCut.IsCut(0.1f, 0.1f), "a sliver past the edge is not a cut");
            Assert.IsTrue(EdgeCut.IsCut(0.3f, 0.1f));
            Assert.IsFalse(EdgeCut.IsCut(1f, 0.1f), "wholly out is out, not cut");
            Assert.IsFalse(EdgeCut.IsCut(float.NaN, 0.1f));
            Assert.IsTrue(EdgeCut.ByBottom(-0.04f, 0.06f));
            Assert.IsFalse(EdgeCut.ByBottom(0.95f, 1.05f));
        }

        [Test]
        public void NudgesComeNearestTheOneHeldFirstAndYawBeforePitchAndDrawingBack()
        {
            var list = EdgeCut.Nudges(default, 1f, 5f, 1f, 3f, 0.01f, 0.04f);
            Assert.AreEqual(11 * 7 * 5, list.Count);
            Assert.AreEqual(0f, list[0].Yaw);
            Assert.AreEqual(0f, list[0].Pitch);
            Assert.AreEqual(0f, list[0].Back, "no nudge first");
            Assert.AreEqual(1f, System.Math.Abs(list[1].Yaw), "then a degree of yaw");
            Assert.AreEqual(0f, list[1].Pitch);
            Assert.AreEqual(1f, System.Math.Abs(list[2].Yaw));
            Assert.AreEqual(0f, list[3].Back);
            Assert.AreEqual(1.5f, EdgeCut.Cost(list[3], default, 1f, 1f, 0.01f), 1e-5f, "a pitch or draw back step, at 1.5 yaw steps");

            var held = new EdgeCut.Nudge(3f, 0f, 0.02f);
            var near = EdgeCut.Nudges(held, 1f, 5f, 1f, 3f, 0.01f, 0.04f);
            Assert.AreEqual(3f, near[0].Yaw);
            Assert.AreEqual(0.02f, near[0].Back, 1e-6f, "the nudge held first, when on the grid");
            for (var k = 1; k < near.Count; k++)
                Assert.LessOrEqual(EdgeCut.Cost(near[k - 1], held, 1f, 1f, 0.01f), EdgeCut.Cost(near[k], held, 1f, 1f, 0.01f) + 1e-5f);
        }

        [Test]
        public void ALimitOfNothingKeepsThatPartAtNothing()
        {
            var yawOnly = EdgeCut.Nudges(default, 1f, 5f, 1f, 0f, 0.01f, 0f);
            Assert.AreEqual(11, yawOnly.Count);
            foreach (var n in yawOnly)
            {
                Assert.AreEqual(0f, n.Pitch);
                Assert.AreEqual(0f, n.Back);
                Assert.LessOrEqual(System.Math.Abs(n.Yaw), 5f);
            }
            Assert.AreEqual(1, EdgeCut.Nudges(default, 0f, 5f, -1f, 3f, float.NaN, 0.04f).Count, "no usable step: only no nudge");
        }

        [Test]
        public void ACutInTheLastFramesFailsTheMove()
        {
            Assert.AreEqual(10, EdgeCut.LastFrames);
            Assert.IsFalse(EdgeCut.FailsAtEnd(0));
            Assert.IsTrue(EdgeCut.FailsAtEnd(1));
            Assert.IsTrue(EdgeCut.FailsAtEnd(9), "round 16: Sela and a white building 2749 to 2757");
        }
    }
}
