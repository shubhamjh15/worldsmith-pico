using System;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>The rainbow's strips: a rainbow's colour order, told apart by everyone, and its ink-in, hold and fade.</summary>
    public class RainbowTests
    {
        [Test]
        public void StripsRunRedToVioletFromTheOutside()
        {
            Assert.That(RainbowArc.Bands.Length, Is.InRange(5, 6));
            var hues = RainbowArc.Bands.Select(h => Hue(SafeColours.Parse(h))).ToArray();
            for (var i = 1; i < hues.Length; i++)
                Assert.Greater(hues[i], hues[i - 1], $"{RainbowArc.Bands[i]} comes after {RainbowArc.Bands[i - 1]} round the colour wheel");
            Assert.Less(hues[0], 20f, "the outside strip is red");
            Assert.Greater(hues[hues.Length - 1], 250f, "the inside strip is violet");
        }

        [Test]
        public void NeighbouringStripsStayApartForEveryColourVision()
        {
            for (var i = 1; i < RainbowArc.Bands.Length; i++)
                Assert.Greater(SafeColours.WorstDifference(RainbowArc.Bands[i - 1], RainbowArc.Bands[i]), 12f,
                    $"{RainbowArc.Bands[i - 1]} and {RainbowArc.Bands[i]}");
        }

        [Test]
        public void StripsInkInOneAfterAnotherAndAreWholeByTheEnd()
        {
            Assert.Greater(RainbowArc.Drawn(0, 0.3f), RainbowArc.Drawn(1, 0.3f), "the outside strip leads");
            Assert.AreEqual(0f, RainbowArc.Drawn(RainbowArc.Bands.Length - 1, 0.2f), 1e-6, "the inside strip waits its turn");
            for (var b = 0; b < RainbowArc.Bands.Length; b++)
            {
                Assert.AreEqual(1f, RainbowArc.Drawn(b, RainbowArc.InkSeconds), 1e-5, $"strip {b}");
                var last = 0f;
                for (var t = 0f; t <= RainbowArc.InkSeconds; t += 0.05f)
                {
                    var d = RainbowArc.Drawn(b, t);
                    Assert.GreaterOrEqual(d, last);
                    last = d;
                }
            }
        }

        [Test]
        public void ItHoldsThenFadesAway()
        {
            Assert.AreEqual(1f, RainbowArc.Opacity(0f));
            Assert.AreEqual(1f, RainbowArc.Opacity(RainbowArc.InkSeconds + RainbowArc.HoldSeconds));
            Assert.That(RainbowArc.Opacity(RainbowArc.Lifetime - RainbowArc.FadeSeconds * 0.5f), Is.InRange(0.4f, 0.6f));
            Assert.AreEqual(0f, RainbowArc.Opacity(RainbowArc.Lifetime));
            Assert.IsFalse(RainbowArc.Over(RainbowArc.Lifetime - 0.01f));
            Assert.IsTrue(RainbowArc.Over(RainbowArc.Lifetime));
            Assert.GreaterOrEqual(RainbowArc.HoldSeconds, 8f, "up long enough for a villager to point it out");
        }

        private static float Hue((float r, float g, float b) c)
        {
            var max = Math.Max(c.r, Math.Max(c.g, c.b));
            var min = Math.Min(c.r, Math.Min(c.g, c.b));
            var d = max - min;
            if (d <= 0f) return 0f;
            float h;
            if (max == c.r) h = 60f * (((c.g - c.b) / d) % 6f);
            else if (max == c.g) h = 60f * ((c.b - c.r) / d + 2f);
            else h = 60f * ((c.r - c.g) / d + 4f);
            return h < 0f ? h + 360f : h;
        }
    }
}
