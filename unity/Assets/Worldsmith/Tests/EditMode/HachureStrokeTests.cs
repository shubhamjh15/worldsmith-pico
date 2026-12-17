using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>A hachure is a pen stroke, not a slot (round 22, V10): it tapers, it is longer on steeper ground, its ink varies.</summary>
    public class HachureStrokeTests
    {
        [Test]
        public void AStrokeNarrowsFromItsNibToAPoint()
        {
            Assert.AreEqual(0f, HachureStroke.Taper(0f), "it starts on the nib's round edge, not a square end");
            Assert.AreEqual(0f, HachureStroke.Taper(1f), "it ends in a point");
            Assert.AreEqual(0f, HachureStroke.Taper(-0.2f));
            Assert.AreEqual(0f, HachureStroke.Taper(1.3f));
            Assert.AreEqual(0f, HachureStroke.Taper(float.NaN));
            // Widest just past the nib, and narrower all the way down from there.
            var widest = HachureStroke.Taper(HachureStroke.HeadShare);
            Assert.Greater(widest, 0.9f);
            var last = widest;
            for (var t = HachureStroke.HeadShare + 0.01f; t < 1f; t += 0.01f)
            {
                var w = HachureStroke.Taper(t);
                Assert.Less(w, last, $"at {t:F2}");
                last = w;
            }
            Assert.Less(HachureStroke.Taper(0.5f), 0.75f * widest, "narrower by the middle");
            Assert.Less(HachureStroke.Taper(0.9f), 0.3f * widest, "thin near the tip");
            Assert.Less(HachureStroke.Taper(0.98f), 0.15f * widest, "and a point at it");
            // The nib swells in over its head, round rather than a wedge.
            Assert.Greater(HachureStroke.Taper(0.5f * HachureStroke.HeadShare), 0.8f);
        }

        [Test]
        public void TheTaperMeanIsTheStrokesAverageWidth()
        {
            const int n = 100000;
            double sum = 0;
            for (var i = 0; i < n; i++) sum += HachureStroke.Taper((i + 0.5f) / n);
            Assert.AreEqual(HachureStroke.TaperMean, sum / n, 0.003);
        }

        [Test]
        public void StrokesAreLongerOnSteeperGround()
        {
            var last = 0f;
            for (var steep = 0f; steep <= 1f; steep += 0.1f)
            {
                var share = HachureStroke.DrawnShare(steep, 0.5f);
                Assert.Greater(share, last, $"steep {steep:F1}");
                last = share;
            }
            Assert.Greater(HachureStroke.DrawnLength(1f, 0f), 1.6f * HachureStroke.DrawnLength(0f, 0f));
            // About a centimetre and a half on the steepest flank, under half that on the gentlest: strokes, not dots or slots.
            Assert.That(HachureStroke.DrawnLength(1f, 0f), Is.InRange(0.012f, 0.016f));
            Assert.That(HachureStroke.DrawnLength(0f, 1f), Is.InRange(0.005f, 0.008f));
        }

        [Test]
        public void EveryStrokeLeavesAGapAndItsOwnLength()
        {
            foreach (var steep in new[] { -1f, 0f, 0.5f, 1f, 2f })
                foreach (var jitter in new[] { -1f, 0f, 0.5f, 1f, 2f })
                {
                    var share = HachureStroke.DrawnShare(steep, jitter);
                    Assert.That(share, Is.InRange(0.35f, 0.9f), $"steep {steep}, jitter {jitter}");
                }
            Assert.Less(HachureStroke.DrawnShare(0.7f, 1f), HachureStroke.DrawnShare(0.7f, 0f), "jitter shortens a stroke");
            Assert.Greater(HachureStroke.DrawnShare(0.7f, 1f), 0.75f * HachureStroke.DrawnShare(0.7f, 0f), "but only a little");
        }

        [Test]
        public void InkVariesALittleAndPalesTowardTheTip()
        {
            Assert.AreEqual(1f, HachureStroke.Tone(0f, 1f), 1e-6);
            Assert.AreEqual(HachureStroke.InkLow, HachureStroke.Tone(0f, 0f), 1e-6);
            Assert.Less(HachureStroke.Tone(0.9f, 0.5f), HachureStroke.Tone(0.1f, 0.5f), "paler at the tip");
            foreach (var t in new[] { 0f, 0.5f, 1f, 3f })
                foreach (var shade in new[] { -1f, 0f, 0.5f, 1f, 2f })
                    Assert.That(HachureStroke.Tone(t, shade), Is.InRange(0.65f, 1f), $"t {t}, shade {shade}: still ink, never a scratch");
        }

        [Test]
        public void TheNibIsBoldInShadeAndNeverPastHalfTheSpacing()
        {
            Assert.Greater(HachureStroke.NibWidth(1f), 2.5f * HachureStroke.NibWidth(0f));
            Assert.LessOrEqual(HachureStroke.NibWidth(5f), 0.5f);
            // Averaged along the stroke and its gap, a fully shaded steep slope still lays about as much ink as the
            // untapered strokes did (a third of the spacing wide over 70% of the slope).
            var cover = HachureStroke.NibWidth(1f) * HachureStroke.TaperMean * HachureStroke.DrawnShare(1f, 0.5f);
            Assert.Greater(cover, 0.8f * 0.22f * 0.7f);
        }
    }
}
