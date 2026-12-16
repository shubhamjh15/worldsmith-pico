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

        [Test]
        public void RainIsDropsNotHiss()
        {
            var s = PaperSynth.Make(PaperSound.Rain);
            Assert.IsTrue(s.All(x => !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= 1f));
            var maxStep = Enumerable.Range(1, s.Length - 1).Max(i => Math.Abs(s[i] - s[i - 1]));
            Assert.Less(maxStep, 0.6f, "no clicks");
            // Drops come and go: the loudness of short windows varies a lot, unlike steady hiss.
            var win = PaperSynth.SampleRate / 500;
            var rms = Enumerable.Range(0, s.Length / win).Select(w => Math.Sqrt(Enumerable.Range(w * win, win).Average(i => (double)s[i] * s[i]))).ToArray();
            var mean = rms.Average();
            var sd = Math.Sqrt(rms.Average(r => (r - mean) * (r - mean)));
            Assert.Greater(sd / mean, 0.4, "patter, not a steady wash");
            // Not a short loop: no repeat three seconds on.
            var lag = PaperSynth.SampleRate * 3;
            double xy = 0, xx = 0, yy = 0;
            for (var i = 0; i + lag < s.Length; i++) { xy += s[i] * s[i + lag]; xx += s[i] * s[i]; yy += s[i + lag] * s[i + lag]; }
            Assert.Less(Math.Abs(xy / Math.Sqrt(xx * yy)), 0.2);
        }

        [Test]
        public void RainFadesOutQuicklyWhenTheRainIsCleared()
        {
            const float dt = 1f / 60f, full = 0.6f;
            var level = 0f;
            for (var i = 0; i < 120; i++) level = PaperSynth.RainLevel(level, true, false, dt, full);
            Assert.AreEqual(full, level, 1e-4f, "fades in to full");
            var frames = 0;
            while (level > 0f && frames < 600) { level = PaperSynth.RainLevel(level, true, true, dt, full); frames++; }
            Assert.LessOrEqual(frames * dt, PaperSynth.RainCut + dt + 1e-4f, "cleared rain stops within a short fade, not seconds later");
            // Rain that just runs out fades more gently but still ends.
            level = full; frames = 0;
            while (level > 0f && frames < 600) { level = PaperSynth.RainLevel(level, false, false, dt, full); frames++; }
            Assert.LessOrEqual(frames * dt, PaperSynth.RainFadeOut + dt + 1e-4f);
            // Never NaN, never louder than asked.
            Assert.AreEqual(0f, PaperSynth.RainLevel(float.NaN, false, true, dt, full));
            Assert.LessOrEqual(PaperSynth.RainLevel(5f, true, false, dt, full), 5f);
            Assert.IsFalse(float.IsNaN(PaperSynth.RainLevel(0.3f, true, false, float.NaN, full)));
        }
    }
}
