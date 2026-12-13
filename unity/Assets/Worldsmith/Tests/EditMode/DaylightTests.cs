using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class DaylightTests
    {
        [Test]
        public void NoonIsHighBrightAndWhite()
        {
            var d = Daylight.At(12f);
            Assert.AreEqual(Daylight.NoonElevation, d.Elevation, 0.01f);
            Assert.AreEqual(1f, d.Intensity, 1e-4f);
            Assert.AreEqual(0f, d.Warmth, 1e-4f);
            Assert.AreEqual(0f, d.Night, 1e-4f);
            Assert.AreEqual(0f, d.Azimuth, 0.01f, "due south at noon");
        }

        [Test]
        public void MidnightIsMoonlitAndTheLanternsAreLit()
        {
            var d = Daylight.At(0f);
            Assert.Less(d.Elevation, 0f);
            Assert.AreEqual(Daylight.Moonlight, d.Intensity, 1e-4f);
            Assert.AreEqual(1f, d.Night, 1e-4f);
            Assert.AreEqual(0f, d.Warmth, 1e-4f);
        }

        [Test]
        public void SunsetIsWarmAndHalfwayToNight()
        {
            var d = Daylight.At(Daylight.Sunset);
            Assert.AreEqual(0f, d.Elevation, 0.01f);
            Assert.AreEqual(1f, d.Warmth, 1e-4f);
            Assert.AreEqual(0.5f, d.Night, 1e-3f);
            Assert.AreEqual(90f, d.Azimuth, 0.01f, "sets in the west");
        }

        [Test]
        public void HoursWrapAroundTheDay()
        {
            Assert.AreEqual(Daylight.At(3f).Elevation, Daylight.At(27f).Elevation, 1e-3f);
            Assert.AreEqual(Daylight.At(21f).Night, Daylight.At(-3f).Night, 1e-4f);
        }

        [Test]
        public void TheLightNeverJumps()
        {
            var prev = Daylight.At(0f);
            for (var h = 0.05f; h <= 24f; h += 0.05f)
            {
                var d = Daylight.At(h);
                // Three simulated minutes per step: dusk takes under an hour, but never snaps.
                Assert.Less(System.Math.Abs(d.Intensity - prev.Intensity), 0.08f, $"intensity jump at {h:0.00} h");
                Assert.Less(System.Math.Abs(d.Night - prev.Night), 0.08f, $"night jump at {h:0.00} h");
                prev = d;
            }
        }
    }
}
