using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class ContrastTests
    {
        [Test]
        public void BlackOnWhiteIsTwentyOne()
        {
            Assert.AreEqual(21f, Contrast.Ratio(0f, 0f, 0f, 1f, 1f, 1f), 1e-3);
            Assert.AreEqual(21f, Contrast.Ratio(1f, 1f, 1f, 0f, 0f, 0f), 1e-3, "either way round");
            Assert.AreEqual(1f, Contrast.Ratio(0.4f, 0.5f, 0.6f, 0.4f, 0.5f, 0.6f), 1e-5);
        }

        [Test]
        public void LuminanceFollowsTheSrgbCurve()
        {
            Assert.AreEqual(0f, Contrast.Luminance(0f, 0f, 0f), 1e-6);
            Assert.AreEqual(1f, Contrast.Luminance(1f, 1f, 1f), 1e-5);
            // Mid grey (128) is about a fifth of white's light, not a half.
            Assert.AreEqual(0.2159f, Contrast.Luminance(128 / 255f, 128 / 255f, 128 / 255f), 1e-3);
            // Green carries most of it.
            Assert.Greater(Contrast.Luminance(0f, 1f, 0f), Contrast.Luminance(1f, 0f, 0f));
        }

        [Test]
        public void TheFolioInksOnPaper()
        {
            // The footer's dim ink (#5C5466) and the main ink (#1F1B24) on the paper (#F2EBDD).
            var paper = Contrast.Luminance(0xF2 / 255f, 0xEB / 255f, 0xDD / 255f);
            var dim = Contrast.Ratio(Contrast.Luminance(0x5C / 255f, 0x54 / 255f, 0x66 / 255f), paper);
            var ink = Contrast.Ratio(Contrast.Luminance(0x1F / 255f, 0x1B / 255f, 0x24 / 255f), paper);
            Assert.That(dim, Is.InRange(5.5f, 6.5f));
            Assert.That(ink, Is.GreaterThan(13f));
            // On the night-greyed page (about 0.53 of white's light) the dim ink falls under 4.5:1, the main ink does not.
            Assert.Less(Contrast.Ratio(0.088f, 0.53f), Contrast.Readable);
            Assert.Greater(Contrast.Ratio(0.011f, 0.53f), 2f * Contrast.Readable);
        }

        [Test]
        public void MeasuredWordsTakeTheDarkestPixelsAsInkAndTheBulkAsPaper()
        {
            // A box over a name: 80% paper at 0.53, 15% ink at 0.02, 5% soft glyph edges between.
            var px = new List<float>();
            for (var i = 0; i < 800; i++) px.Add(0.53f);
            for (var i = 0; i < 150; i++) px.Add(0.02f);
            for (var i = 0; i < 50; i++) px.Add(0.25f);
            Assert.IsTrue(Contrast.Measure(px, out var ratio, out var ink, out var paper));
            Assert.AreEqual(0.02f, ink, 1e-6);
            Assert.AreEqual(0.53f, paper, 1e-6);
            Assert.AreEqual((0.53f + 0.05f) / (0.02f + 0.05f), ratio, 1e-4);
        }

        [Test]
        public void TooFewPixelsCannotBeMeasured()
        {
            Assert.IsFalse(Contrast.Measure(new List<float> { 0f, 1f }, out var ratio, out _, out _));
            Assert.AreEqual(1f, ratio);
            Assert.IsFalse(Contrast.Measure(null, out _, out _, out _));
        }
    }
}
