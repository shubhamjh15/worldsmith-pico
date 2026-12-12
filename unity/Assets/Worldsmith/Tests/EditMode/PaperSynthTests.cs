using System;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    public class PaperSynthTests
    {
        private static readonly PaperSound[] All = (PaperSound[])Enum.GetValues(typeof(PaperSound));

        [Test]
        public void EverySoundHasTheRightLengthAndLoudness()
        {
            foreach (var sound in All)
            {
                var s = PaperSynth.Make(sound);
                Assert.AreEqual((int)(PaperSynth.Seconds(sound) * PaperSynth.SampleRate), s.Length, sound.ToString());
                var peak = s.Max(Math.Abs);
                Assert.That(peak, Is.InRange(0.1f, 0.9f), sound.ToString());
                Assert.IsFalse(s.Any(float.IsNaN), sound.ToString());
            }
        }

        [Test]
        public void SameSeedSameSoundOtherSeedOtherSound()
        {
            CollectionAssert.AreEqual(PaperSynth.Make(PaperSound.Fold, 4), PaperSynth.Make(PaperSound.Fold, 4));
            CollectionAssert.AreNotEqual(PaperSynth.Make(PaperSound.Fold, 4), PaperSynth.Make(PaperSound.Fold, 5));
        }

        [TestCase(PaperSound.Scratch)]
        [TestCase(PaperSound.Fold)]
        [TestCase(PaperSound.Pop)]
        [TestCase(PaperSound.Chime)]
        public void OneShotsFadeToSilence(PaperSound sound)
        {
            var s = PaperSynth.Make(sound);
            var tail = s.Skip(s.Length - s.Length / 50).Max(Math.Abs);
            Assert.Less(tail, 0.08f, "ends without a click");
            Assert.Less(Math.Abs(s[0]), 0.05f, "starts without a click");
        }

        [Test]
        public void RainLoopsWithoutAClick()
        {
            var s = PaperSynth.Make(PaperSound.Rain);
            var meanStep = Enumerable.Range(1, s.Length - 1).Average(i => Math.Abs(s[i] - s[i - 1]));
            var seam = Math.Abs(s[0] - s[s.Length - 1]);
            Assert.Less(seam, meanStep * 6 + 0.02f);
        }
    }
}
