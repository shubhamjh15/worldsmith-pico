using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class CrystalSingTests
    {
        [Test]
        public void TheSlowSongStaysBetweenItsLeastAndMostAndIsMostlyDim()
        {
            var dim = 0;
            const int steps = 320;
            for (var i = 0; i < steps; i++)
            {
                var v = CrystalSing.Song(i * CrystalSing.Period / steps, 0.7f);
                Assert.That(v, Is.InRange(CrystalSing.Least - 1e-5f, CrystalSing.Most + 1e-5f));
                if (v < CrystalSing.Least + 0.25f * (CrystalSing.Most - CrystalSing.Least)) dim++;
            }
            Assert.Greater(dim, steps / 2, "eased toward its peak: dim most of the time, like a struck glass");
        }

        [Test]
        public void ASwellComesUpOverAThirdOfASecondHoldsAMomentAndGivesBack()
        {
            // Round 12 (V6, 1:31.0): the reef's song moved the spires' brightness about 4%, invisible on film.
            // Round 13 (V6): the swell then rose and held through the 1.1 s push in; it peaks at 0.3 s and falls by the cut.
            Assert.AreEqual(0f, CrystalSing.Swell(-1f, 0f), "no swell sung");
            Assert.AreEqual(0f, CrystalSing.Swell(0f, 0f));
            Assert.AreEqual(0.5f, CrystalSing.Swell(CrystalSing.SwellRise * 0.5f, 0f), 1e-4f, "halfway up at 0.15 s");
            Assert.AreEqual(1f, CrystalSing.Swell(CrystalSing.SwellRise, 0f), 1e-4f, "up at 0.3 s");
            Assert.AreEqual(1f, CrystalSing.Swell(CrystalSing.SwellRise + CrystalSing.SwellHold * 0.9f, 0f), 1e-4f, "held");
            Assert.AreEqual(0f, CrystalSing.Swell(CrystalSing.SwellSeconds + 0.01f, 0f), "over");
            var last = 0f;
            for (var t = 0f; t <= CrystalSing.SwellRise; t += 0.01f)
            {
                var k = CrystalSing.Swell(t, 0f);
                Assert.GreaterOrEqual(k, last - 1e-6f, "comes up without a dip");
                last = k;
            }
            Assert.AreEqual(0.3f, CrystalSing.SwellRise, 1e-6f);
            Assert.That(CrystalSing.SwellMost, Is.InRange(0.75f, 0.85f), "about 0.8: well over the slow song's 0.3");
        }

        [Test]
        public void ASwellRunsOutFromTheMiddleSpire()
        {
            var t = CrystalSing.SwellRise * 0.4f;
            var middle = CrystalSing.Swell(t, 0f);
            var edge = CrystalSing.Swell(t, 1f);
            Assert.Greater(middle, edge, "the middle spire leads");
            Assert.AreEqual(1f, CrystalSing.Swell(CrystalSing.SwellRise + CrystalSing.SwellSpread, 1f), 1e-4f,
                            "the outermost one is up SwellSpread later");
            Assert.AreEqual(CrystalSing.Swell(0.2f, 1f), CrystalSing.Swell(0.2f, 5f), 1e-6f, "past the bed's edge counts as its edge");
        }

        [Test]
        public void ASpiresLightIsTheSongBroughtUpByTheSwellNeverOverItsHeight()
        {
            for (var i = 0; i < 200; i++)
            {
                var time = i * 0.037f;
                var song = CrystalSing.Song(time, 1.3f);
                Assert.AreEqual(song, CrystalSing.Light(time, 1.3f, -100f, 0.5f), 1e-6f, "no swell: the song alone");
                var sung = CrystalSing.Light(time, 1.3f, time - 0.1f * (i % 30), 0.5f);
                Assert.GreaterOrEqual(sung, song - 1e-6f, "never under the song");
                Assert.LessOrEqual(sung, CrystalSing.SwellMost + 1e-6f, "never over the swell's height");
            }
            Assert.AreEqual(CrystalSing.SwellMost, CrystalSing.Light(5f, 0f, CrystalSing.SwellRise + 0.1f, 0f), 1e-5f);
            Assert.AreEqual(0f, CrystalSing.Swell(float.NaN, 0f));
        }

        [Test]
        public void AHandComingOverASpireRingsTheReefOnceItHasRested()
        {
            Assert.IsTrue(CrystalSing.Rings(false, true, 100f), "a hand arrives over a quiet reef");
            Assert.IsFalse(CrystalSing.Rings(true, true, 100f), "resting over a spire rings once, not every frame");
            Assert.IsFalse(CrystalSing.Rings(false, false, 100f), "nothing under the hand");
            Assert.IsFalse(CrystalSing.Rings(true, false, 100f), "leaving a spire is silent");
            Assert.IsFalse(CrystalSing.Rings(false, true, CrystalSing.RingRest - 0.01f), "the swell is still running");
            Assert.IsTrue(CrystalSing.Rings(false, true, CrystalSing.RingRest), "rested a whole swell");
            Assert.IsFalse(CrystalSing.Rings(false, true, float.NaN));
            Assert.IsFalse(CrystalSing.Rings(false, true, -1f));
        }

        [Test]
        public void TheReefRestsForAWholeSwellOutToItsFurthestSpire()
        {
            // A ring mid-swell would start the swell again and drop the spires' light from its height.
            Assert.GreaterOrEqual(CrystalSing.RingRest, CrystalSing.SwellSeconds + CrystalSing.SwellSpread - 1e-5f);
            Assert.AreEqual(0f, CrystalSing.Swell(CrystalSing.RingRest, 1f), 1e-4f, "the furthest spire's swell is over");
        }

        [Test]
        public void AFilmsPushInSeesTheSwellPeakAndFallBackBeforeItsCut()
        {
            // The Glass Reef's push in is 1.1 s (DemoCapture.MoreWorldLandmarkSeconds), sung out on its first frame.
            const float shot = 1.1f;
            Assert.That(CrystalSing.SwellRise, Is.InRange(0.25f, 0.35f), "peaks at about 0.3 s");
            Assert.AreEqual(0f, CrystalSing.Swell(shot, 0f), "the middle spire is back to the slow song by the cut");
            Assert.Less(CrystalSing.Swell(shot - 0.05f, 1f), 0.1f, "and the outermost nearly so");
            Assert.Less(CrystalSing.Swell(0.8f, 0f), 0.5f, "well down past the shot's middle");
        }
    }
}
