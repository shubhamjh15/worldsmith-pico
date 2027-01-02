using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The edges of the lantern light's tissue stack (GlowPool), beyond the main shape that IslandDetailTests checks:
    /// nothing is written for an empty or missing stack, a short array is filled only as far as it goes, the peak and
    /// the radius are clamped, and one layer alone is a plain disc at the profile's middle value.
    /// </summary>
    public class GlowPoolTests
    {
        [Test]
        public void AnEmptyOrMissingStackIsLeftAlone()
        {
            var d = new[] { 7f, 7f };
            var a = new[] { 7f, 7f };
            GlowPool.Layers(0, 0.5f, d, a);
            GlowPool.Layers(-3, 0.5f, d, a);
            CollectionAssert.AreEqual(new[] { 7f, 7f }, d);
            CollectionAssert.AreEqual(new[] { 7f, 7f }, a);
            Assert.DoesNotThrow(() => GlowPool.Layers(3, 0.5f, null, a));
            Assert.DoesNotThrow(() => GlowPool.Layers(3, 0.5f, d, null));
            CollectionAssert.AreEqual(new[] { 7f, 7f }, a, "a missing diameters array leaves the alphas untouched");
        }

        [Test]
        public void AShortArrayIsFilledOnlyAsFarAsItGoes()
        {
            var d = new float[2];
            var a = new[] { 7f, 7f, 7f };
            Assert.DoesNotThrow(() => GlowPool.Layers(5, 0.5f, d, a));
            Assert.AreEqual(1f, d[0], 1e-6f);
            Assert.AreEqual(7f, a[2], "past the shorter array nothing is written");
            Assert.That(a[0], Is.InRange(0f, 1f));
            Assert.That(a[1], Is.InRange(0f, 1f));
        }

        [Test]
        public void ThePeakIsClampedSoTheStackNeverGoesFullyOpaqueOrNegative()
        {
            const int n = 5;
            var d = new float[n];
            var a = new float[n];
            GlowPool.Layers(n, 3f, d, a);
            var held = GlowPool.StackedAt(0f, n, d, a);
            Assert.Less(held, 1f, "the stack never goes fully opaque");
            var d99 = new float[n];
            var a99 = new float[n];
            GlowPool.Layers(n, 0.99f, d99, a99);
            Assert.AreEqual(GlowPool.StackedAt(0f, n, d99, a99), held, 1e-6f, "a peak over 1 is held to 0.99");
            GlowPool.Layers(n, -1f, d, a);
            foreach (var alpha in a) Assert.AreEqual(0f, alpha, 1e-6f, "a negative peak lights nothing");
        }

        [Test]
        public void TheProfileClampsItsRadius()
        {
            Assert.AreEqual(0.6f, GlowPool.Profile(0f, 0.6f), 1e-6f, "full peak at the lantern");
            Assert.AreEqual(0.6f, GlowPool.Profile(-2f, 0.6f), 1e-6f, "inside the middle is still the middle");
            Assert.AreEqual(0f, GlowPool.Profile(1f, 0.6f), 1e-6f, "nothing at the rim");
            Assert.AreEqual(0f, GlowPool.Profile(4f, 0.6f), 1e-6f, "nothing past it");
            Assert.AreEqual(0.6f * 0.25f, GlowPool.Profile(0.5f, 0.6f), 1e-6f, "halfway out, a quarter of the peak");
        }

        [Test]
        public void OneLayerAloneIsAPlainDiscAtTheMiddleValue()
        {
            var d = new float[1];
            var a = new float[1];
            GlowPool.Layers(1, 0.8f, d, a);
            Assert.AreEqual(1f, d[0], 1e-6f);
            Assert.AreEqual(GlowPool.Profile(0.5f, 0.8f), a[0], 1e-6f);
            Assert.AreEqual(a[0], GlowPool.StackedAt(0.2f, 1, d, a), 1e-6f);
            Assert.AreEqual(0f, GlowPool.StackedAt(1f, 1, d, a), 1e-6f, "the rim itself is outside the disc");
        }
    }
}
