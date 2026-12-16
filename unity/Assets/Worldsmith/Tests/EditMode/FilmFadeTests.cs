using System;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    /// <summary>The film's ending: picture and sound fade out together, smoothly, to silence on the last sample.</summary>
    public class FilmFadeTests
    {
        private const int Rate = 48000;

        [Test]
        public void TheLevelEasesFromWholeToNothing()
        {
            Assert.AreEqual(1f, FilmFade.Level(FilmFade.FadeOutSeconds + 1.0), 1e-6f);
            Assert.AreEqual(1f, FilmFade.Level(FilmFade.FadeOutSeconds), 1e-6f);
            Assert.AreEqual(0.5f, FilmFade.Level(FilmFade.FadeOutSeconds * 0.5), 1e-5f);
            Assert.AreEqual(0f, FilmFade.Level(0.0), 1e-6f);
            Assert.AreEqual(0f, FilmFade.Level(-1.0), 1e-6f);
            var prev = 1f;
            for (double left = FilmFade.FadeOutSeconds; left >= 0.0; left -= 0.01)
            {
                var k = FilmFade.Level(left);
                Assert.LessOrEqual(k, prev + 1e-6f, $"the fade never rises again ({left:F2} s left)");
                Assert.Less(prev - k, 0.012f, $"no step in the fade ({left:F2} s left)");
                prev = k;
            }
        }

        [Test]
        public void TheSoundFadesOverItsLastSecondAndAHalfAndEndsSilent()
        {
            const int channels = 2;
            var frames = Rate * 4;
            var s = new float[frames * channels];
            for (var i = 0; i < s.Length; i++) s[i] = 0.5f;
            FilmFade.FadeOut(s, channels, Rate);
            var fadeStart = frames - (int)(FilmFade.FadeOutSeconds * Rate);
            Assert.AreEqual(0.5f, s[(fadeStart - 1) * channels], 1e-6f, "untouched before the fade");
            Assert.AreEqual(0.5f, s[fadeStart * channels], 1e-3f, "the fade starts from the whole level");
            Assert.AreEqual(0.25f, s[(fadeStart + (frames - fadeStart) / 2) * channels], 2e-3f, "half way down half way through");
            Assert.AreEqual(0f, s[(frames - 1) * channels], 1e-9f, "the last sample is silence");
            Assert.AreEqual(0f, s[(frames - 1) * channels + 1], 1e-9f);
            var biggest = 0f;
            for (var i = 1; i < frames; i++) biggest = Math.Max(biggest, Math.Abs(s[i * channels] - s[(i - 1) * channels]));
            Assert.Less(biggest, 1e-4f, "no click anywhere in the fade");
        }

        [Test]
        public void AShortProgrammeFadesOverAllOfItAndNothingBreaksOnEmpty()
        {
            var s = new[] { 1f, 1f, 1f, 1f };
            FilmFade.FadeOut(s, 1, Rate);
            Assert.AreEqual(1f, s[0], 1e-6f);
            Assert.AreEqual(0f, s[3], 1e-6f);
            Assert.Less(s[2], s[1]);
            FilmFade.FadeOut(new float[0], 2, Rate);
            FilmFade.FadeOut(null, 2, Rate);
        }

        [Test]
        public void TheFadedTailMastersWithoutADropout()
        {
            // A quiet bed under the fade, as a 16-bit file holds it: the decaying tail is the take's end, not a dropout.
            const int channels = 2;
            var frames = Rate * 3;
            var s = new float[frames * channels];
            for (var i = 0; i < frames; i++)
            {
                var v = (float)(0.01 * Math.Sin(2 * Math.PI * 220 * i / Rate));
                s[i * channels] = v;
                s[i * channels + 1] = v;
            }
            FilmFade.FadeOut(s, channels, Rate);
            Assert.IsNull(FilmMaster.Flaw(FilmMaster.Quantise16(s), channels, Rate));
        }
    }
}
