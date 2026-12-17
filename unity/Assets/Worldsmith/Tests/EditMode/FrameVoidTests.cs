using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>The void gate: essentially black in the top band or a corner of a frame, over a small share of it, fails the film.</summary>
    public class FrameVoidTests
    {
        [Test]
        public void OnlyEssentiallyBlackIsVoid()
        {
            Assert.IsTrue(FrameVoid.IsVoid(0, 0, 0));
            Assert.IsTrue(FrameVoid.IsVoid(15, 13, 12), "round 21's floor past the desk under the dawn light");
            Assert.IsTrue(FrameVoid.IsVoid(FrameVoid.VoidLevel, FrameVoid.VoidLevel, FrameVoid.VoidLevel));
            Assert.IsFalse(FrameVoid.IsVoid(FrameVoid.VoidLevel + 1, 0, 0), "one bright channel is enough");
        }

        [Test]
        public void TheFilmsDarkestColoursAreNotVoidEvenAtNight()
        {
            // The ink (#1F1B24) dimmed to two thirds, as at night; the navy of the night grade; the camera's clear colour.
            Assert.IsFalse(FrameVoid.IsVoid(21, 18, 24));
            Assert.IsFalse(FrameVoid.IsVoid(18, 22, 34));
            Assert.IsFalse(FrameVoid.IsVoid(61, 47, 42));
        }

        [Test]
        public void TheTopBandAndTheCornersAreWatchedAndTheMiddleIsNot()
        {
            Assert.IsTrue(FrameVoid.Watched(0.5f, 0.95f), "top middle");
            Assert.IsTrue(FrameVoid.Watched(0.5f, 1f - FrameVoid.TopBand), "the band's foot");
            Assert.IsTrue(FrameVoid.Watched(0.02f, 0.02f), "bottom left corner");
            Assert.IsTrue(FrameVoid.Watched(0.98f, 0.05f), "bottom right corner");
            Assert.IsFalse(FrameVoid.Watched(0.5f, 0.5f), "the middle, where the subject is");
            Assert.IsFalse(FrameVoid.Watched(0.5f, 0.02f), "bottom middle");
            Assert.IsFalse(FrameVoid.Watched(float.NaN, 0.9f));
            Assert.IsFalse(FrameVoid.Watched(0.5f, 1.2f));
        }

        [Test]
        public void ASmallShareIsAllowedAndMoreFails()
        {
            Assert.AreEqual(0f, FrameVoid.Share(5, 0));
            Assert.AreEqual(0.25f, FrameVoid.Share(25, 100), 1e-6f);
            Assert.AreEqual(1f, FrameVoid.Share(150, 100), 1e-6f);
            Assert.IsFalse(FrameVoid.Fails(0f));
            Assert.IsFalse(FrameVoid.Fails(FrameVoid.MostShare));
            Assert.IsTrue(FrameVoid.Fails(0.21f), "round 21's bridge shot opened on 21% black");
            Assert.IsTrue(FrameVoid.Fails(0.076f), "and its outpost kept 7.6% in its top corners");
            Assert.IsFalse(FrameVoid.Fails(float.NaN));
        }
    }
}
