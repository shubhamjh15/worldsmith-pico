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
        public void EachBedIsTwoSidesThatDontMoveTogether()
        {
            // Round 12's film: every bed was one mono loop, the same in both ears. Each is now made twice from other
            // noise, one for each side, and the two are near unrelated.
            foreach (var sound in All.Where(FolioSynth.IsBed))
            {
                Assert.AreEqual(2, FolioSynth.Takes(sound), sound.ToString());
                var left = FolioSynth.Make(sound, 1);
                var right = FolioSynth.Make(sound, 2);
                Assert.IsNull(FolioSynth.Fault(right), sound.ToString());
                Assert.AreEqual(left.Length, right.Length, "the two sides loop together");
                CollectionAssert.AreEqual(left, FolioSynth.Make(sound), "the left is the bed as it always was");
                double xy = 0, xx = 0, yy = 0;
                for (var i = 0; i < left.Length; i++) { xy += left[i] * right[i]; xx += left[i] * left[i]; yy += right[i] * right[i]; }
                Assert.Less(Math.Abs(xy / Math.Sqrt(xx * yy)), 0.3, sound.ToString());
                var biggest = 0f;
                for (var i = 1; i < right.Length; i++) biggest = Math.Max(biggest, Math.Abs(right[i] - right[i - 1]));
                Assert.LessOrEqual(Math.Abs(right[0] - right[right.Length - 1]), biggest, $"{sound}: the right side loops without a seam too");
            }
        }

        [Test]
        public void TheOwlIsLowAndSwellsIn()
        {
            // The night close's event (round 11, A5): soft and low, under the chimes, never a struck onset.
            for (var seed = 1; seed <= FolioSynth.Takes(FolioSound.Owl); seed++)
            {
                var s = FolioSynth.Owl(seed);
                Assert.Less(Above(s, 1500f), 0.05, $"take {seed}: share of its energy above 1.5 kHz");
                var peak = s.Max(Math.Abs);
                var head = s.Take(FolioSynth.SampleRate / 50).Max(Math.Abs);
                Assert.Less(head, 0.3f * peak, $"take {seed}: its first 20 ms swell in");
                Assert.That(s.Length / (double)FolioSynth.SampleRate, Is.InRange(1.2, 2.2), $"take {seed}: a short call");
            }
            CollectionAssert.AreNotEqual(FolioSynth.Owl(1), FolioSynth.Owl(2));
        }

        [Test]
        public void TheLeafSlideIsASoftHushThatFollowsTheLeaf()
        {
            // Round 22: the new page's leaf turned in silence under the page turn's rustle. Its slide is soft and low (no
            // hiss, no crackle, no flap), swells in with the leaf and is loudest mid-turn, and is quieter than the rustle.
            var rate = FolioSynth.SampleRate;
            for (var seed = 1; seed <= FolioSynth.Takes(FolioSound.LeafSlide); seed++)
            {
                var s = FolioSynth.LeafSlide(seed);
                var name = $"take {seed}";
                Assert.AreEqual(FolioSynth.LeafSlideSeconds, s.Length / (double)rate, 0.01, name);
                Assert.Less(Above(s, 5000f), 0.02, $"{name}: share of its energy above 5 kHz");
                var peak = s.Max(Math.Abs);
                Assert.Less(s.Take(rate / 50).Max(Math.Abs), 0.3f * peak, $"{name}: its first 20 ms swell in");
                // Loudest while the leaf moves fastest, in the middle of the turn, not at its ends.
                var turn = (int)(FolioSynth.LeafSlideTurnSeconds * rate);
                var middle = Rms(s, turn * 3 / 10, turn * 7 / 10);
                Assert.Greater(middle, 2.0 * Rms(s, 0, turn / 10), $"{name}: louder mid-turn than as it lifts");
                Assert.Greater(middle, 4.0 * Rms(s, turn, s.Length), $"{name}: a hush after the leaf, not a flap");
                // No needle: no sample far from the line between its neighbours, as a crackle would be.
                for (var i = 1; i + 1 < s.Length; i++)
                    Assert.Less(Math.Abs(s[i] - 0.5f * (s[i - 1] + s[i + 1])), 0.2f * peak, $"{name} at {i}");
                Assert.Less(Rms(s, 0, s.Length), Rms(FolioSynth.PageTurn(seed), 0, FolioSynth.PageTurn(seed).Length),
                            $"{name}: under the page turn's rustle");
            }
            CollectionAssert.AreNotEqual(FolioSynth.LeafSlide(1), FolioSynth.LeafSlide(2));
        }

        private static double Rms(float[] s, int from, int to)
        {
            double sum = 0;
            var n = 0;
            for (var i = Math.Max(0, from); i < Math.Min(s.Length, to); i++, n++) sum += (double)s[i] * s[i];
            return n > 0 ? Math.Sqrt(sum / n) : 0;
        }

        [Test]
        public void TheTickSwellsInOverTwoMillisecondsThreeDbUnderWhereItWas()
        {
            // Round 14 (A4): the card fan's and the ribbon pinches' ticks were the film's highest peaks above 4 kHz, the
            // tick's body struck at full level on its first sample.
            for (var seed = 1; seed <= FolioSynth.Takes(FolioSound.Tick); seed++)
            {
                var s = FolioSynth.Tick(seed);
                var peak = s.Max(Math.Abs);
                Assert.AreEqual(0.354, peak, 0.002, $"take {seed}: 3 dB under round 14's 0.5");
                var halfMs = FolioSynth.SampleRate / 2000;
                Assert.Less(s.Take(halfMs).Max(Math.Abs), 0.25f * peak, $"take {seed}: its first half millisecond is a swell");
                var swell = (int)(FolioSynth.TickAttackSeconds * FolioSynth.SampleRate);
                Assert.Less(s.Take(swell / 2).Max(Math.Abs), 0.6f * peak, $"take {seed}: still swelling a millisecond in");
            }
            Assert.AreEqual(0.002f, FolioSynth.TickAttackSeconds, 1e-6f);
        }

        [Test]
        public void TheCardFansWhisperSwellsInThreeDbUnderWhereItWas()
        {
            // Round 15 (A2, 0:30.8): the card fan's whisper was among the film's highest peaks above 4 kHz.
            for (var seed = 1; seed <= FolioSynth.Takes(FolioSound.Whisper); seed++)
            {
                var s = FolioSynth.Whisper(seed);
                var peak = s.Max(Math.Abs);
                Assert.AreEqual(0.45 / Math.Sqrt(2.0), peak, 0.002, $"take {seed}: 3 dB under the 0.45 it had");
                Assert.AreEqual(FolioSynth.WhisperPeak, peak, 1e-4, $"take {seed}");
                Assert.AreEqual(0f, s[0], 1e-6f, $"take {seed}: silent on its first sample");
                var twoMs = FolioSynth.SampleRate / 500;
                Assert.Less(s.Take(twoMs).Max(Math.Abs), 0.1f * peak, $"take {seed}: its first 2 ms are a swell");
                for (var i = 1; i < twoMs; i++) Assert.Less(Math.Abs(s[i] - s[i - 1]), 0.05f * peak, $"take {seed} at {i}");
            }
            Assert.GreaterOrEqual(FolioSynth.WhisperSwellSeconds, FolioSynth.TickAttackSeconds);
        }

        [Test]
        public void ASwellRisesOnARaisedCosine()
        {
            var s = Enumerable.Repeat(1f, 200).ToArray();
            FolioSynth.Swell(s, 48000, 100f / 48000f);
            Assert.AreEqual(0f, s[0], 1e-6f);
            Assert.AreEqual(0.5f, s[50], 1e-3f);
            Assert.AreEqual(1f, s[100], 1e-6f);
            Assert.AreEqual(1f, s[199], 1e-6f);
            for (var i = 1; i < 100; i++) Assert.Greater(s[i], s[i - 1]);
            FolioSynth.Swell(null, 48000, 0.01f); // nothing to swell: no harm
            var one = new[] { 1f };
            FolioSynth.Swell(one, 48000, 0.01f);
            Assert.AreEqual(0f, one[0], 1e-6f);
        }

        [Test]
        public void TheTickIsRolledOffAboveSixKilohertz()
        {
            // Round 12's film: the card press snapped (its click was bare noise, bright to 20 kHz). Now hardly anything is
            // left above 8 kHz, and no sample stands out from its neighbours like a click.
            for (var seed = 1; seed <= FolioSynth.Takes(FolioSound.Tick); seed++)
            {
                var s = FolioSynth.Tick(seed);
                Assert.Less(Above(s, 8000f), 0.005, $"take {seed}: share of its energy above 8 kHz");
                // No needle: no sample far from the line between its neighbours (a 3 kHz tone is 0.08 of its peak off it).
                var peak = s.Max(Math.Abs);
                for (var i = 1; i + 1 < s.Length; i++)
                    Assert.Less(Math.Abs(s[i] - 0.5f * (s[i - 1] + s[i + 1])), 0.15f * peak, $"take {seed} at {i}");
            }
            var white = new float[FolioSynth.SampleRate / 10];
            var rng = new Random(5);
            for (var i = 0; i < white.Length; i++) white[i] = (float)(rng.NextDouble() * 2 - 1);
            Assert.Greater(Above(white, 8000f), 0.4, "the measure itself hears the top of white noise");
            FolioSynth.LowPass(white, FolioSynth.SampleRate, FolioSynth.TickTop);
            Assert.Less(Above(white, 8000f), 0.1);
        }

        /// <summary>The share of a sound's energy above <paramref name="hz"/>: what passes two cascaded two-pole high-passes there.</summary>
        internal static double Above(float[] s, float hz, int rate = FolioSynth.SampleRate)
        {
            double w = 2 * Math.PI * hz / rate, alpha = Math.Sin(w) / (2 * 0.70710678), cos = Math.Cos(w), a0 = 1 + alpha;
            double b0 = (1 + cos) / 2 / a0, b1 = -(1 + cos) / a0, b2 = b0, a1 = -2 * cos / a0, a2 = (1 - alpha) / a0;
            var y = s.Select(v => (double)v).ToArray();
            for (var stage = 0; stage < 2; stage++)
            {
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (var i = 0; i < y.Length; i++)
                {
                    var x = y[i];
                    var o = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = x; y2 = y1; y1 = o;
                    y[i] = o;
                }
            }
            double all = 0, high = 0;
            for (var i = 0; i < s.Length; i++) { all += (double)s[i] * s[i]; high += y[i] * y[i]; }
            return all > 0 ? high / all : 0;
        }

        [Test]
        public void SameSeedSameSound()
        {
            CollectionAssert.AreEqual(FolioSynth.Make(FolioSound.Bird, 2), FolioSynth.Make(FolioSound.Bird, 2));
            CollectionAssert.AreNotEqual(FolioSynth.Make(FolioSound.Tick, 1), FolioSynth.Make(FolioSound.Tick, 2));
        }
    }
}
