using System;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    /// <summary>Every sound the app makes up: finite, inside full scale, and shaped the way it is meant to be.</summary>
    public class FolioSynthTests
    {
        private static readonly FolioSound[] All = (FolioSound[])Enum.GetValues(typeof(FolioSound));

        [Test]
        public void EveryMadeUpSoundIsFiniteAndInsideFullScale()
        {
            foreach (var sound in All)
                for (var seed = 1; seed <= FolioSynth.Takes(sound); seed++)
                {
                    var s = FolioSynth.Make(sound, seed);
                    var name = $"{sound} {seed}";
                    Assert.IsNull(FolioSynth.Fault(s), name);
                    Assert.That(s.Max(Math.Abs), Is.InRange(0.05f, 1f), name);
                }
            foreach (PaperSound sound in Enum.GetValues(typeof(PaperSound)))
                for (var seed = 1; seed <= 3; seed++)
                {
                    var s = PaperSynth.Make(sound, seed);
                    Assert.IsNull(FolioSynth.Fault(s), $"{sound} {seed}");
                    Assert.That(s.Max(Math.Abs), Is.InRange(0.05f, 1f), $"{sound} {seed}");
                }
        }

        [Test]
        public void ThePageTurnSoundsToItsEnd()
        {
            // Rounds 1 to 5: past 90% of the clip the swell was sin(pi) in floats, a hair under zero, to the power 1.6: NaN,
            // which Normalize then spread over every sample. It must be a real sound, loudest in its middle.
            foreach (var seed in new[] { 1, 2, 3, 7 })
            {
                var s = FolioSynth.PageTurn(seed);
                Assert.IsNull(FolioSynth.Fault(s));
                Assert.AreEqual(0.6f, s.Max(Math.Abs), 1e-4);
                var middle = s.Skip(s.Length / 3).Take(s.Length / 3).Max(Math.Abs);
                Assert.Greater(middle, 0.2f, "it rustles");
                // Its last tenth still carries the flap's ring (a NaN made silent would leave a hole there instead).
                var tail = s.Skip(s.Length * 90 / 100).Take(s.Length * 3 / 100).Max(Math.Abs);
                Assert.Greater(tail, 0.01f, "its last tenth still sounds");
            }
        }

        [Test]
        public void NormalizeLeavesOutWhatIsNotANumber()
        {
            var s = new[] { 0.1f, float.NaN, -0.4f, float.PositiveInfinity, 0.2f, float.NegativeInfinity };
            Assert.AreEqual(3, FolioSynth.Normalize(s, 0.8f));
            CollectionAssert.AreEqual(new[] { 0.2f, 0f, -0.8f, 0f, 0.4f, 0f }, s);
            var silent = new float[10];
            Assert.AreEqual(0, FolioSynth.Normalize(silent, 0.5f));
            Assert.IsTrue(silent.All(v => v == 0f), "silence stays silent");
            var broken = Enumerable.Repeat(float.NaN, 10).ToArray();
            Assert.AreEqual(10, FolioSynth.Normalize(broken, 0.5f));
            Assert.IsTrue(broken.All(v => v == 0f), "a clip of nothing but NaN becomes silence, not NaN");
        }

        [Test]
        public void TheFaultCheckCatchesNonNumbersAndOvers()
        {
            Assert.IsNull(FolioSynth.Fault(new[] { 0f, 1f, -1f }));
            StringAssert.Contains("non-finite", FolioSynth.Fault(new[] { 0f, float.NaN }));
            StringAssert.Contains("full scale", FolioSynth.Fault(new[] { 0f, 1.01f }));
            Assert.IsNotNull(FolioSynth.Fault(new float[0]));
        }

        [Test]
        public void OneShotsStartAndEndOnSilence()
        {
            foreach (var sound in All.Where(x => !FolioSynth.IsBed(x)))
                for (var seed = 1; seed <= FolioSynth.Takes(sound); seed++)
                {
                    var s = FolioSynth.Make(sound, seed);
                    Assert.AreEqual(0f, s[0], 1e-6, $"{sound} {seed} starts on silence");
                    Assert.AreEqual(0f, s[s.Length - 1], 1e-6, $"{sound} {seed} ends on silence");
                }
        }

        [Test]
        public void BedsLoopWithoutASeam()
        {
            foreach (var sound in All.Where(FolioSynth.IsBed))
            {
                var s = FolioSynth.Make(sound);
                var biggest = 0f;
                for (var i = 1; i < s.Length; i++) biggest = Math.Max(biggest, Math.Abs(s[i] - s[i - 1]));
                Assert.LessOrEqual(Math.Abs(s[0] - s[s.Length - 1]), biggest, $"{sound}: the loop point is no bigger a step than any other");
            }
        }

        [Test]
        public void SameSeedSameSound()
        {
            CollectionAssert.AreEqual(FolioSynth.Make(FolioSound.Bird, 2), FolioSynth.Make(FolioSound.Bird, 2));
            CollectionAssert.AreNotEqual(FolioSynth.Make(FolioSound.Tick, 1), FolioSynth.Make(FolioSound.Tick, 2));
        }
    }
}
