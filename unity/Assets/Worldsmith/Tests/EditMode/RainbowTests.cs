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
            Assert.LessOrEqual(RainbowArc.HoldSeconds, 12f, "and gone again in a believable while");
        }

        [Test]
        public void ItNeverStandsFromDuskOn()
        {
            Assert.IsTrue(RainbowArc.SkyAllows(Daylight.At(11f).Night), "late morning");
            Assert.IsTrue(RainbowArc.SkyAllows(Daylight.At(16.5f).Night), "late afternoon");
            Assert.IsFalse(RainbowArc.SkyAllows(Daylight.At(18f).Night), "sunset");
            Assert.IsFalse(RainbowArc.SkyAllows(Daylight.At(20f).Night), "evening, lanterns lit");
            Assert.IsFalse(RainbowArc.SkyAllows(Daylight.At(2f).Night), "the middle of the night");
            Assert.IsFalse(RainbowArc.SkyAllows(Daylight.At(5.5f).Night), "before sunrise");
            Assert.IsTrue(RainbowArc.ShouldCut(Daylight.At(19f).Night, 0f, 0.5f), "dusk cuts a standing rainbow");
            Assert.IsFalse(RainbowArc.ShouldCut(Daylight.At(12f).Night, 1f, 0.5f), "midday keeps it");
        }

        [Test]
        public void TimePulledForwardPastItCutsIt()
        {
            const float pace = 0.5f; // the app's half an hour a second
            Assert.IsFalse(RainbowArc.Outlived(pace * 5f, pace), "five seconds of the village's time");
            Assert.IsFalse(RainbowArc.Outlived(pace * RainbowArc.Lifetime * 0.99f, pace), "its own life at the usual pace");
            Assert.IsTrue(RainbowArc.Outlived(12f, pace), "twelve hours at once");
            Assert.IsTrue(RainbowArc.Outlived(pace * RainbowArc.Lifetime + 0.1f, pace), "just past its life");
            Assert.IsTrue(RainbowArc.Outlived(-3f, pace), "a clock that ran backwards: a new village");
            Assert.IsFalse(RainbowArc.Outlived(100f, 0f), "no pace known: only real time ages it");
            Assert.IsTrue(RainbowArc.ShouldCut(0f, 9f, pace), "nine hours forward at midday");
        }

        [Test]
        public void ACutRainbowGoesAtOnce()
        {
            var cutAt = RainbowArc.InkSeconds + 2f;
            Assert.AreEqual(RainbowArc.Opacity(1f), RainbowArc.Opacity(1f, -1f), 1e-6f, "never cut: the usual curve");
            Assert.AreEqual(1f, RainbowArc.Opacity(cutAt, cutAt), 1e-6f, "whole the moment it is cut");
            Assert.That(RainbowArc.Opacity(cutAt + RainbowArc.CutSeconds * 0.5f, cutAt), Is.InRange(0.4f, 0.6f));
            Assert.AreEqual(0f, RainbowArc.Opacity(cutAt + RainbowArc.CutSeconds, cutAt), 1e-6f);
            Assert.IsFalse(RainbowArc.Over(cutAt + RainbowArc.CutSeconds * 0.9f, cutAt));
            Assert.IsTrue(RainbowArc.Over(cutAt + RainbowArc.CutSeconds, cutAt));
            Assert.Less(RainbowArc.CutSeconds, RainbowArc.FadeSeconds, "quicker than its own fade");
            // Cut while already fading: never brighter than the fade had it.
            var late = RainbowArc.InkSeconds + RainbowArc.HoldSeconds + 1f;
            Assert.LessOrEqual(RainbowArc.Opacity(late + 0.1f, late), RainbowArc.Opacity(late + 0.1f));
            Assert.IsFalse(RainbowArc.Over(RainbowArc.Lifetime - 0.01f, -1f));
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
