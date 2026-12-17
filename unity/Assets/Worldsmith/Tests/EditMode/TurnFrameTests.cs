using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>The turn shots' book: at least 55% of the frame's width and near its middle, or the film fails (TurnFrame).</summary>
    public class TurnFrameTests
    {
        [Test]
        public void Round16sTurnBookFailsAndAPushedInCentredOnePasses()
        {
            // Round 16 (V1): 41% to 93% across, 30% to 70% down (viewport y runs up, so 30% to 70% up too).
            Assert.IsFalse(TurnFrame.Meets(0.41f, 0.93f, 0.30f, 0.70f), "52% wide and well right of the middle");
            Assert.IsFalse(TurnFrame.WideEnough(TurnFrame.Width(0.41f, 0.93f)));
            Assert.IsFalse(TurnFrame.Centred(0.41f, 0.93f, 0.30f, 0.70f));
            Assert.IsTrue(TurnFrame.Meets(0.16f, 0.84f, 0.22f, 0.70f), "68% wide, its middle a little low");
            // Round 16's second film: 55% to 62% wide, 0.18 to 0.20 low with the leaf's room above.
            Assert.IsTrue(TurnFrame.Meets(0.2f, 0.8f, 0.1f, 0.5f), "60% wide, 0.2 low");
        }

        [Test]
        public void TheWidthIsTheBoxsAcrossTheFrame()
        {
            Assert.AreEqual(0.52f, TurnFrame.Width(0.41f, 0.93f), 1e-5f);
            Assert.AreEqual(0.8f, TurnFrame.Width(0.3f, 1.1f), 1e-5f, "a box running past the edge still counts its whole width");
            Assert.AreEqual(0f, TurnFrame.Width(1.2f, 1.6f), "wholly off the frame");
            Assert.AreEqual(0f, TurnFrame.Width(0.6f, 0.4f));
            Assert.AreEqual(0f, TurnFrame.Width(float.NaN, 0.4f));
            Assert.IsTrue(TurnFrame.WideEnough(TurnFrame.LeastWidth));
            Assert.IsFalse(TurnFrame.WideEnough(TurnFrame.LeastWidth - 0.01f));
            Assert.IsFalse(TurnFrame.WideEnough(float.NaN));
        }

        [Test]
        public void CentredAllowsLessAcrossThanUp()
        {
            Assert.AreEqual(0.17f, TurnFrame.OffCentre(0.41f, 0.93f), 1e-5f);
            Assert.IsTrue(TurnFrame.Centred(0.25f, 0.95f, 0.2f, 0.6f), "0.1 right and 0.1 low");
            Assert.IsFalse(TurnFrame.Centred(0.27f, 0.97f, 0.2f, 0.6f), "0.12 right");
            Assert.IsTrue(TurnFrame.Centred(0.15f, 0.85f, 0.05f, 0.55f), "0.2 low: room above for the leaf");
            Assert.IsFalse(TurnFrame.Centred(0.15f, 0.85f, 0.0f, 0.5f), "0.25 low");
            Assert.IsFalse(TurnFrame.Centred(float.NaN, 0.85f, 0.1f, 0.6f));
        }

        [Test]
        public void ThePushInIsAFirstGuessFromDepthAndWidth()
        {
            // Width goes as one over depth: from 1 m at 52%, 68% needs the camera 1 - 0.52 / 0.68 m nearer.
            var push = TurnFrame.PushFor(1f, 0.52f, TurnFrame.AimWidth);
            Assert.AreEqual(1f - 0.52f / 0.68f, push, 1e-5f);
            Assert.AreEqual(TurnFrame.AimWidth, 0.52f * 1f / (1f - push), 1e-4f);
            Assert.AreEqual(0f, TurnFrame.PushFor(1f, 0.7f, TurnFrame.AimWidth), "already wide enough");
            Assert.AreEqual(0f, TurnFrame.PushFor(-1f, 0.5f, TurnFrame.AimWidth), "not ahead");
            Assert.AreEqual(0f, TurnFrame.PushFor(1f, float.NaN, TurnFrame.AimWidth));
            Assert.Less(TurnFrame.PushFor(1f, 0.001f, TurnFrame.AimWidth), 1f, "never the whole depth");
            Assert.Greater(TurnFrame.AimWidth, TurnFrame.LeastWidth);
        }

        [Test]
        public void AFewMissedFramesAreAllowedAndMoreFail()
        {
            Assert.IsFalse(TurnFrame.Fails(0));
            Assert.IsFalse(TurnFrame.Fails(TurnFrame.MissMost));
            Assert.IsTrue(TurnFrame.Fails(TurnFrame.MissMost + 1));
            Assert.IsTrue(TurnFrame.Fails(37), "round 16's whole turn shot");
        }
    }
}
