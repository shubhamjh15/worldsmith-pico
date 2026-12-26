using System;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    public class PaperSynthTests
    {
        private static readonly PaperSound[] All = (PaperSound[])Enum.GetValues(typeof(PaperSound));

        private static float SteadyPeak(float hz, int rate)
        {
            var s = new float[rate / 2];
            for (var i = 0; i < s.Length; i++) s[i] = (float)Math.Sin(2 * Math.PI * hz * i / rate);
            PaperSynth.Shelve(s, rate, PaperSynth.ShelfHz, PaperSynth.ShelfGain);
            return s.Skip(s.Length / 2).Max(Math.Abs);
        }

        [Test]
        public void TheShelfLowersTheTopAndLeavesTheBodyAlone()
        {
            var rate = PaperSynth.SampleRate;
            Assert.That(SteadyPeak(200f, rate), Is.InRange(0.97f, 1.01f), "a 200 Hz body passes unchanged");
            Assert.That(SteadyPeak(1000f, rate), Is.InRange(0.89f, 1.01f), "1 kHz, the paper's own band, keeps nearly all of itself");
            Assert.That(SteadyPeak(8000f, rate), Is.InRange(0.45f, 0.56f), "8 kHz, where the judges heard the fan, loses about 6 dB");
            Assert.That(SteadyPeak(16000f, rate), Is.InRange(0.45f, 0.62f), "16 kHz loses about 6 dB");
        }

        [Test]
        public void TheShelfIgnoresWhatItCannotUse()
        {
            PaperSynth.Shelve(null, 48000, 6000f, 0.5f);
            var s = new[] { 0.5f, -0.25f };
            PaperSynth.Shelve(s, 0, 6000f, 0.5f);
            PaperSynth.Shelve(s, 48000, float.NaN, 0.5f);
            PaperSynth.Shelve(s, 48000, 6000f, float.NaN);
            Assert.AreEqual(new[] { 0.5f, -0.25f }, s);
        }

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
        [TestCase(PaperSound.Plank)]
        [TestCase(PaperSound.Flag)]
        [TestCase(PaperSound.Cheer)]
        public void OneShotsFadeToSilence(PaperSound sound)
        {
            var s = PaperSynth.Make(sound);
            var tail = s.Skip(s.Length - s.Length / 50).Max(Math.Abs);
            Assert.Less(tail, 0.08f, "ends without a click");
            Assert.Less(Math.Abs(s[0]), 0.05f, "starts without a click");
        }

        [Test]
        public void TheFirstPagesWritingSwellsInOverTwoMillisecondsAsHeardAndSits3DbLower()
        {
            // Round 16 (A1, 0:06.17): the seed written onto the first page was the film's highest peak above 4 kHz.
            Assert.AreEqual(0.5 * Math.Pow(10.0, -6.0 / 20.0), RiseTone.WriteGain, 0.002, "6 dB under the 0.5 it had (round 16 took 3, round 17 3 more)");
            var fastest = RiseTone.WritePitch * RiseTone.Pitch("crystal");
            Assert.GreaterOrEqual(RiseTone.WriteSwellSeconds / fastest, FolioSynth.TickAttackSeconds - 1e-6,
                "the swell lasts a tick's 2 ms as heard, even on the highest-tuned world");
            var swell = (int)(RiseTone.WriteSwellSeconds * PaperSynth.SampleRate);
            for (var seed = 1; seed <= 3; seed++)
            {
                var w = PaperSynth.Writing(seed);
                var s = PaperSynth.Make(PaperSound.Scratch, seed);
                Assert.AreEqual(s.Length, w.Length);
                Assert.AreEqual(0f, w[0], 1e-6f, $"take {seed}");
                for (var i = 0; i < w.Length; i++)
                {
                    Assert.IsFalse(float.IsNaN(w[i]) || float.IsInfinity(w[i]));
                    Assert.LessOrEqual(Math.Abs(w[i]), Math.Abs(s[i]) + 1e-6f, $"take {seed}: only ever softer than the scratch");
                    if (i >= swell) Assert.AreEqual(s[i], w[i], 1e-6f, $"take {seed}: the scratch itself after the swell");
                }
                var quarter = swell / 4;
                Assert.Less(w.Take(quarter).Max(Math.Abs), 0.05f * s.Max(Math.Abs), $"take {seed}: still swelling a quarter of the way in");
            }
        }

        [Test]
        public void ThePickedCardsScratchSwellsInOverTwoMilliseconds()
        {
            // Round 15 (A2, 0:33.0): the scratch as a whisper card was picked was the film's highest peak above 4 kHz.
            for (var seed = 1; seed <= 3; seed++)
            {
                var s = PaperSynth.Make(PaperSound.Scratch, seed);
                var peak = s.Max(Math.Abs);
                Assert.AreEqual(0f, s[0], 1e-6f, $"take {seed}");
                var halfMs = PaperSynth.SampleRate / 2000;
                // A straight 4 ms rise alone left 2.5 to 4% of the peak in the first half millisecond; the swell leaves under 1%.
                Assert.Less(s.Take(halfMs).Max(Math.Abs), 0.015f * peak, $"take {seed}: its first half millisecond is a swell");
                var oneMs = PaperSynth.SampleRate / 1000;
                Assert.Less(s.Take(oneMs).Max(Math.Abs), 0.25f * peak, $"take {seed}: still swelling a millisecond in");
            }
        }

        [Test]
        public void TheCrossingsSoundsSwellInAndOutWithoutAnEdge()
        {
            foreach (var sound in new[] { PaperSound.Plank, PaperSound.Flag, PaperSound.Cheer })
            {
                Assert.IsTrue(PaperSynth.ForCrossing(sound));
                for (var seed = 1; seed <= 3; seed++)
                {
                    var s = PaperSynth.Make(sound, seed);
                    var name = $"{sound} {seed}";
                    Assert.IsTrue(s.All(x => !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= PaperSynth.Peak + 1e-6f), name);
                    Assert.AreEqual(0f, s[0], 1e-6f, name);
                    Assert.AreEqual(0f, s[s.Length - 1], 1e-3f, name);
                    // The first 2 ms rise gently: nothing there jumps by more than a tenth of the peak in one sample.
                    var peak = s.Max(Math.Abs);
                    for (var i = 1; i < PaperSynth.SampleRate / 500; i++)
                        Assert.Less(Math.Abs(s[i] - s[i - 1]), 0.1f * peak, $"{name} at {i}");
                }
                CollectionAssert.AreNotEqual(PaperSynth.Make(sound, 1), PaperSynth.Make(sound, 2), sound.ToString());
            }
            Assert.IsFalse(PaperSynth.ForCrossing(PaperSound.Pop));
        }

        [Test]
        public void ABedSwellsOnNoFixedPeriod()
        {
            var swell = new BedSwell(1);
            var other = new BedSwell(2);
            var periods = new System.Collections.Generic.HashSet<float>();
            var lowest = 1f;
            var apart = 0f;
            const float dt = 1f / 60f;
            float last = swell.Gain;
            for (var i = 0; i < 60 * 120; i++)
            {
                var g = swell.Step(dt);
                Assert.IsFalse(float.IsNaN(g) || float.IsInfinity(g));
                Assert.That(g, Is.InRange(1f - BedSwell.DeepestDip - 1e-5f, 1f + 1e-5f));
                Assert.Less(Math.Abs(g - last), 0.01f, "no step, even where a new breath starts");
                last = g;
                lowest = Math.Min(lowest, g);
                periods.Add(swell.Period);
                Assert.That(swell.Period, Is.InRange(BedSwell.Shortest, BedSwell.Longest));
                apart = Math.Max(apart, Math.Abs(g - other.Step(dt)));
            }
            Assert.GreaterOrEqual(periods.Count, 8, "every breath has its own length");
            Assert.Less(lowest, 1f - BedSwell.ShallowestDip * 0.9f, "it does breathe");
            Assert.Greater(apart, 0.03f, "two beds don't breathe together");
            // Nothing that isn't a time moves it; a long stall moves it on without a fault.
            var held = swell.Gain;
            Assert.AreEqual(held, swell.Step(float.NaN));
            Assert.AreEqual(held, swell.Step(-1f));
            Assert.That(swell.Step(1e9f), Is.InRange(1f - BedSwell.DeepestDip - 1e-5f, 1f + 1e-5f));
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
        public void TheBedsKeepTheirPowerThroughDuskAndDawn()
        {
            // Round 12's film fell about 8 dB at the cut to the bridge's dawn: the crickets went and nothing took their
            // place. Shore and crickets together now keep the shore's own power at every night grade.
            for (var night = 0f; night <= 1.0001f; night += 0.02f)
            {
                var shore = BedMix.Shore(night, 0f);
                var crickets = BedMix.Crickets(night);
                Assert.AreEqual(BedMix.ShoreLevel * BedMix.ShoreLevel, shore * shore + crickets * crickets, 1e-6f, $"night {night}");
            }
            Assert.AreEqual(0f, BedMix.Crickets(0f));
            Assert.AreEqual(BedMix.CricketLevel, BedMix.Crickets(1f), 1e-6f);
            Assert.AreEqual(BedMix.ShoreLevel * 0.6f, BedMix.Shore(0f, 1f), 1e-5f, "a full shower ducks the shore as before");
            foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Assert.IsFalse(float.IsNaN(BedMix.Shore(bad, bad)) || float.IsInfinity(BedMix.Shore(bad, bad)));
                Assert.IsFalse(float.IsNaN(BedMix.Crickets(bad)) || float.IsInfinity(BedMix.Crickets(bad)));
                Assert.IsFalse(float.IsNaN(BedMix.Toward(bad, bad, bad, bad)));
            }

            // A cut from full night to dawn (the film's bridge: the light comes up over 1.4 s): frame by frame, the beds
            // follow the light and their sum never steps.
            float sea = BedMix.Shore(1f, 0f), cr = BedMix.Crickets(1f);
            var before = sea * sea + cr * cr;
            var low = before;
            const float dt = 1f / 60f;
            for (var t = 0f; t < 3f; t += dt)
            {
                var night = 1f - Math.Min(1f, t / 1.4f);
                sea = BedMix.Toward(sea, BedMix.Shore(night, 0f), dt, BedMix.ShoreLevel);
                cr = BedMix.Toward(cr, BedMix.Crickets(night), dt, BedMix.CricketLevel);
                var now = sea * sea + cr * cr;
                Assert.Less(Math.Abs(10 * Math.Log10(now / before)), 0.5, $"at {t:F2} s");
                low = Math.Min(low, now);
                before = now;
            }
            Assert.Greater(10 * Math.Log10(low / (BedMix.ShoreLevel * BedMix.ShoreLevel)), -2.0, "never more than 2 dB down through the dawn");
            Assert.AreEqual(0f, cr, 1e-6f, "the crickets are gone by day");
            Assert.AreEqual(BedMix.ShoreLevel, sea, 1e-6f);
        }

        [Test]
        public void TheCheerIsSoftAndBreathy()
        {
            // Round 12's film: the cheer was a bright two-voice shout. It is now three soft, breathy voices with nothing
            // much above 4 kHz, swelling in over 12 ms.
            for (var seed = 1; seed <= 3; seed++)
            {
                var s = PaperSynth.Make(PaperSound.Cheer, seed);
                Assert.Less(FolioSynthTests.Above(s, 4000f, PaperSynth.SampleRate), 0.01, $"take {seed}");
                var peak = s.Max(Math.Abs);
                for (var i = 1; i < PaperSynth.SampleRate * 12 / 1000; i++)
                    Assert.Less(Math.Abs(s[i] - s[i - 1]), 0.05f * peak, $"take {seed} at {i}");
            }
        }

        [Test]
        public void NoSoundHasANeedleClick()
        {
            // A lone sample far from the line between its neighbours is a click: round 9's fold was made of them, and
            // 256 kbps AAC rang one past full scale (round 10's film, +0.3 dBTP).
            foreach (var sound in All)
            {
                var s = PaperSynth.Make(sound);
                var peak = s.Max(Math.Abs);
                var worst = 0f;
                for (var i = 1; i + 1 < s.Length; i++) worst = Math.Max(worst, Math.Abs(s[i] - 0.5f * (s[i - 1] + s[i + 1])));
                Assert.Less(worst, 0.7f * peak, sound.ToString());
                // And nothing much between the samples either: the true peak stays close to the sample peak.
                Assert.LessOrEqual(FilmMaster.TruePeak(s, 1), 1.1f * peak, sound.ToString());
            }
        }

        [Test]
        public void RainPattersWithoutSharpEdges()
        {
            var s = PaperSynth.Make(PaperSound.Rain);
            Assert.IsTrue(s.All(x => !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= PaperSynth.Peak + 1e-6f));
            var peak = s.Max(Math.Abs);
            var steps = Enumerable.Range(1, s.Length - 1).Select(i => Math.Abs(s[i] - s[i - 1])).OrderBy(x => x).ToArray();
            // Round 9's rain: 0.43 of its peak in one step at worst, 0.31 at the 99.99th percentile (the tanh squared its
            // biggest drops off).
            Assert.Less(steps[steps.Length - 1], 0.42f * peak, "the sharpest step");
            Assert.Less(steps[(int)(steps.Length * 0.9999)], 0.28f * peak, "the sharp steps are rare");
            Assert.LessOrEqual(FilmMaster.TruePeak(s, 1), 1.02f * peak, "no peaks hidden between the samples");
        }

        [Test]
        public void ADropSwellsInAndDiesAway()
        {
            var rate = PaperSynth.SampleRate;
            foreach (var pat in new[] { false, true })
            {
                var d = PaperSynth.Drop(1f, 0.004f, 3000f, pat, 3);
                Assert.IsTrue(d.All(x => !float.IsNaN(x) && !float.IsInfinity(x)));
                var peak = d.Max(Math.Abs);
                Assert.Greater(peak, 0.05f, "a drop is heard");
                Assert.Less(Math.Abs(d[0]), 1e-6f, "starts from silence");
                // Swells in over DropAttack: the first fifth of the attack is a small part of the drop.
                var early = (int)(0.2f * PaperSynth.DropAttack * rate);
                Assert.Less(d.Take(Math.Max(1, early)).Max(Math.Abs), 0.15f * peak, "no edge at the start");
                Assert.GreaterOrEqual(PaperSynth.DropAttack, 0.001f, "at least a millisecond to swell in");
                // No step sharper than a 4 kHz tone of the drop's own size could make.
                var step = Enumerable.Range(1, d.Length - 1).Max(i => Math.Abs(d[i] - d[i - 1]));
                Assert.Less(step, (float)(2 * Math.PI * 4000 / rate) * peak, "no click inside the drop");
                Assert.Less(d.Skip(d.Length - d.Length / 20).Max(Math.Abs), 0.03f * peak, "dies away, not cut off");
            }
            // Bad sizes are clamped, never NaN; the same seed makes the same drop.
            CollectionAssert.AreEqual(PaperSynth.Drop(1f, 0.003f, 2000f, true, 5), PaperSynth.Drop(7f, 0.003f, 2000f, true, 5));
            var odd = PaperSynth.Drop(float.NaN, -1f, float.PositiveInfinity, true);
            Assert.Greater(odd.Length, 0);
            Assert.IsTrue(odd.All(x => !float.IsNaN(x) && !float.IsInfinity(x)));
            Assert.IsTrue(PaperSynth.Drop(0.5f, 0.003f, float.NaN, false).All(x => !float.IsNaN(x)));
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
