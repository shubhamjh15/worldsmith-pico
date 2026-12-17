using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    /// <summary>The film's soundtrack at its joins (FilmSplice) and its loudness ceiling on the finished mix (MixCeiling).</summary>
    public class FilmSpliceTests
    {
        private const int Rate = 48000;

        /// <summary>Stereo: a sine on both channels from <paramref name="fromSeconds"/> of its own time, for so many seconds.</summary>
        private static float[] Sine(double hz, float amplitude, double fromSeconds, double seconds)
        {
            var frames = (int)Math.Round(seconds * Rate);
            var first = (int)Math.Round(fromSeconds * Rate);
            var s = new float[frames * 2];
            for (var i = 0; i < frames; i++)
                s[i * 2] = s[i * 2 + 1] = (float)(amplitude * Math.Sin(2 * Math.PI * hz * (first + i) / Rate));
            return s;
        }

        private static float[] Noise(double seconds, float amplitude, int seed)
        {
            var rng = new Random(seed);
            var s = new float[(int)Math.Round(seconds * Rate) * 2];
            for (var i = 0; i < s.Length; i++) s[i] = (float)((rng.NextDouble() * 2 - 1) * amplitude);
            return s;
        }

        private static double Rms(float[] s, int fromFrame, int frames)
        {
            var sum = 0.0;
            for (var i = fromFrame * 2; i < (fromFrame + frames) * 2; i++) sum += s[i] * (double)s[i];
            return Math.Sqrt(sum / (frames * 2));
        }

        /// <summary>
        /// Half a second of a low tone, then a splice: the frames between ran unheard, so the kept sound jumps to the tone
        /// 0.0123 s later, mid-wave (the bed's loop at round 14's 1:32.8 cut). The tail is what would have followed.
        /// </summary>
        private static (float[] kept, float[] tail, int at) Spliced()
        {
            var before = Sine(110, 0.3f, 0.0, 0.5);
            var after = Sine(110, 0.3f, 0.5123, 0.5);
            var tail = Sine(110, 0.3f, 0.5, 1.0 / 30.0);
            var kept = before.Concat(after).ToArray();
            return (kept, tail, before.Length / 2);
        }

        [Test]
        public void ASpliceMidWaveClicksAndTheCrossfadeTakesTheClickAway()
        {
            var (kept, tail, at) = Spliced();
            var raw = FilmSplice.Click(kept, 2, at, Rate);
            Assert.IsNotNull(raw, "a raw splice mid-wave steps hard on its sample");
            var (step, before) = FilmSplice.StepAt(kept, 2, at, Rate);
            Assert.Greater(step, FilmSplice.MostStepRatio * before);

            var joined = FilmSplice.Crossfade(kept, at, tail, 2, Rate);
            Assert.AreEqual((int)Math.Round(FilmSplice.CrossfadeSeconds * Rate), joined, "15 ms joined");
            Assert.IsNull(FilmSplice.Click(kept, 2, at, Rate), "crossfaded, the cut steps no more than the tone does");
            // No step anywhere in the join larger than the tone's own (plus a hair for the turn between the two).
            var (tone, _) = FilmSplice.StepAt(kept, 2, at - 100, Rate);
            for (var i = at; i < at + joined + 2; i++)
                Assert.Less(Math.Abs(kept[i * 2] - kept[(i - 1) * 2]), 0.012 + 1.5 * tone, $"frame {i}");
        }

        [Test]
        public void TheCrossfadeStartsOnTheTailAndEndsOnTheNewSound()
        {
            var kept = new float[2000 * 2];
            for (var i = 1000 * 2; i < kept.Length; i++) kept[i] = 0.5f;   // the new sound: a steady 0.5
            var tail = Enumerable.Repeat(-0.25f, 1600 * 2).ToArray();        // the old: a steady -0.25
            var n = FilmSplice.Crossfade(kept, 1000, tail, 2, Rate);
            Assert.AreEqual(720, n);
            Assert.AreEqual(-0.25, kept[1000 * 2], 0.002, "the first joined sample is all but the tail's");
            Assert.AreEqual(0.5, kept[(1000 + n - 1) * 2], 0.002, "the last is all but the new sound's");
            Assert.AreEqual(0.5f, kept[(1000 + n) * 2], "past the join, untouched");
            Assert.AreEqual(0f, kept[999 * 2], "before it, untouched");
            for (var i = 1001; i < 1000 + n; i++) Assert.Greater(kept[i * 2], kept[(i - 1) * 2], "rising smoothly");
        }

        [Test]
        public void TheCrossfadeIsEqualPowerAndBoundedByWhatItHas()
        {
            // Two unrelated noises at one level: the join keeps their level, never dipping 3 dB in the middle.
            var kept = Noise(0.1, 0.5f, 3);
            var tail = Noise(0.1, 0.5f, 4);
            var level = Rms(kept, 0, 4800);
            FilmSplice.Crossfade(kept, 0, tail, 2, Rate);
            Assert.AreEqual(0.0, 20 * Math.Log10(Rms(kept, 300, 120) / level), 1.0, "the middle of the join");
            // A short tail, a short end: only what both have is joined; nothing for a bad call.
            Assert.AreEqual(100, FilmSplice.Crossfade(Noise(0.1, 0.5f, 5), 0, Noise(100.0 / Rate, 0.5f, 6), 2, Rate));
            Assert.AreEqual(50, FilmSplice.Crossfade(Noise(0.1, 0.5f, 5), 4800 - 50, Noise(0.1, 0.5f, 6), 2, Rate));
            Assert.AreEqual(0, FilmSplice.Crossfade(Noise(0.1, 0.5f, 5), 0, null, 2, Rate));
            Assert.AreEqual(0, FilmSplice.Crossfade(Noise(0.1, 0.5f, 5), 4800, Noise(0.1, 0.5f, 6), 2, Rate));
            // A tail sample that isn't a number joins as silence.
            var bad = new float[1000 * 2];
            var nan = Enumerable.Repeat(float.NaN, 1000 * 2).ToArray();
            FilmSplice.Crossfade(bad, 0, nan, 2, Rate);
            Assert.IsTrue(bad.All(v => !float.IsNaN(v) && v == 0f));
        }

        [Test]
        public void AQuietStepOutOfSilenceIsNoClickButALoudOneIs()
        {
            var s = new float[4800 * 2];
            for (var i = 2400 * 2; i < s.Length; i++) s[i] = 0.01f;
            Assert.IsNull(FilmSplice.Click(s, 2, 2400, Rate), "0.01 out of silence: nothing to hear");
            for (var i = 2400 * 2; i < s.Length; i++) s[i] = 0.3f;
            StringAssert.Contains("0.300", FilmSplice.Click(s, 2, 2400, Rate));
            // Round 14's 1:32.8: a 0.355 step where the largest in the 50 ms before was 0.061.
            var t = new float[4800 * 2];
            for (var i = 0; i < 2400; i++) t[i * 2 + 1] = i % 2 == 0 ? 0.0305f : -0.0305f;
            t[2399 * 2 + 1] = 0.152f;
            t[2400 * 2 + 1] = -0.204f;
            var (step, before) = FilmSplice.StepAt(t, 2, 2400, Rate);
            Assert.AreEqual(0.356, step, 0.001);
            Assert.AreEqual(0.061, before, 0.001);
            Assert.IsNotNull(FilmSplice.Click(t, 2, 2400, Rate));
            // Cuts off the end of the samples measure nothing.
            Assert.AreEqual((0.0, 0.0), FilmSplice.StepAt(t, 2, 0, Rate));
            Assert.AreEqual((0.0, 0.0), FilmSplice.StepAt(t, 2, 4800, Rate));
            Assert.AreEqual(1, FilmSplice.Clicks(t, 2, Rate, new[] { 0, 1200, 2400, 9999 }).Count);
        }

        [Test]
        public void TheMedianIsTheTypicalTenthOfASecondNotCountingSilence()
        {
            var s = Sine(440, 0.2f, 0.0, 3.0).Concat(new float[Rate * 2 * 2]).ToArray();
            Assert.AreEqual(0.2 / Math.Sqrt(2), MixCeiling.Median(s, 2, Rate), 0.002, "two silent seconds aren't counted");
            Assert.AreEqual(0.0, MixCeiling.Median(new float[Rate * 2], 2, Rate));
        }

        /// <summary>Ten seconds of a steady bed with a burst <paramref name="overDb"/> over it at 4 to 4.25 s.</summary>
        private static float[] BedWithBurst(double overDb)
        {
            var s = Noise(10.0, 0.1f, 7);
            var burst = Sine(1900, 1f, 0.0, 0.25);
            var bed = 0.1 / Math.Sqrt(3.0);
            var amplitude = bed * Math.Pow(10.0, overDb / 20.0) * Math.Sqrt(2.0);
            for (var i = 0; i < burst.Length; i++) s[4 * Rate * 2 + i] += (float)(burst[i] * amplitude);
            return s;
        }

        [Test]
        public void TheCeilingTrimsATenthOfASecondOverSevenDbSmoothlyAndNothingElse()
        {
            var s = BedWithBurst(12.0);
            var median = MixCeiling.Median(s, 2, Rate);
            var before = MixCeiling.Loudest(s, 2, Rate, median, 1);
            Assert.Greater(before[0].db, 10.0, "the burst stands about 12 dB over the bed");
            var original = (float[])s.Clone();

            Assert.Greater(MixCeiling.Trim(s, 2, Rate), 0);
            var after = MixCeiling.Loudest(s, 2, Rate, MixCeiling.Median(s, 2, Rate), 3);
            Assert.LessOrEqual(after[0].db, MixCeiling.OverDb + 0.05, "no tenth of a second over +7 dB on stereo power");
            Assert.LessOrEqual(after[0].db, MixCeiling.GateDb);
            // The burst is in the middle (both channels alike) and the bed is wide, so the fold-down holds it.
            var worst = MixCeiling.Worst(s, 2, Rate);
            Assert.AreEqual(MixCeiling.Meter.Mono, worst.meter);
            Assert.LessOrEqual(worst.db, MixCeiling.OverDb + 0.05, "no tenth of a second over +7 dB on the fold-down either");
            Assert.Greater(worst.db, MixCeiling.OverDb - 1.0, "held at the ceiling, not crushed under it");

            // Far from the burst nothing moved: the attack starts 10 ms before a window and the release ends 50 ms after.
            for (var i = 0; i < Rate * 2 * 3; i++) Assert.AreEqual(original[i], s[i]);
            for (var i = (int)(4.5 * Rate) * 2; i < s.Length; i++) Assert.AreEqual(original[i], s[i]);
            // A gain, never a clip: every sample is the original times one smooth gain (from 1 down and back), changing by
            // no more than a ramp's step from one sample to the next.
            var last = 1.0;
            for (var i = (int)(3.5 * Rate); i < (int)(4.5 * Rate); i++)
            {
                if (Math.Abs(original[i * 2]) < 0.02 || Math.Abs(original[i * 2 + 1]) < 0.02) continue;
                var g = s[i * 2] / (double)original[i * 2];
                Assert.LessOrEqual(g, 1.0 + 1e-6);
                Assert.AreEqual(g, s[i * 2 + 1] / (double)original[i * 2 + 1], 1e-4, "both channels together");
                last = g;
            }
            Assert.AreEqual(1.0, last, 1e-6, "back up by the end");
        }

        [Test]
        public void UnderTheCeilingTheMixIsLeftExactlyAsItIs()
        {
            // 2 dB of burst over the bed's power stands about +4 dB on stereo power and +6 dB on the fold-down: under both.
            var s = BedWithBurst(2.0);
            Assert.Less(MixCeiling.Worst(s, 2, Rate).db, MixCeiling.OverDb);
            var original = (float[])s.Clone();
            Assert.AreEqual(0, MixCeiling.Trim(s, 2, Rate));
            CollectionAssert.AreEqual(original, s);
            Assert.AreEqual(0, MixCeiling.Trim(new float[Rate * 2], 2, Rate), "silence");
            Assert.AreEqual(0, MixCeiling.Trim(new float[100], 2, Rate), "shorter than a tenth");
        }

        [Test]
        public void TheFoldDownIsTheMeanOfTheChannels()
        {
            // A sine on the left alone: stereo power counts it over two channels, the fold-down halves its amplitude.
            var s = Sine(440, 0.2f, 0.0, 2.0);
            for (var i = 1; i < s.Length; i += 2) s[i] = 0f;
            Assert.AreEqual(0.2 / Math.Sqrt(2) / Math.Sqrt(2), MixCeiling.Median(s, 2, Rate, MixCeiling.Meter.Stereo), 0.002);
            Assert.AreEqual(0.1 / Math.Sqrt(2), MixCeiling.Median(s, 2, Rate, MixCeiling.Meter.Mono), 0.002);
            // Alike on both channels, the two meters agree; on one channel there is only one.
            var both = Sine(440, 0.2f, 0.0, 2.0);
            Assert.AreEqual(MixCeiling.Median(both, 2, Rate, MixCeiling.Meter.Stereo), MixCeiling.Median(both, 2, Rate, MixCeiling.Meter.Mono), 1e-6);
            var one = new float[Rate];
            for (var i = 0; i < one.Length; i++) one[i] = (float)(0.3 * Math.Sin(2 * Math.PI * 300 * i / Rate));
            Assert.AreEqual(MixCeiling.Median(one, 1, Rate, MixCeiling.Meter.Stereo), MixCeiling.Median(one, 1, Rate, MixCeiling.Meter.Mono), 1e-9);
            // Opposite on the two channels, the fold-down cancels to silence.
            var opposite = Sine(440, 0.2f, 0.0, 2.0);
            for (var i = 1; i < opposite.Length; i += 2) opposite[i] = -opposite[i - 1];
            Assert.AreEqual(0.0, MixCeiling.Median(opposite, 2, Rate, MixCeiling.Meter.Mono));
        }

        [Test]
        public void TheCeilingHoldsTheFoldDownWhereStereoPowerPasses()
        {
            // Round 15 (A1): +6.3 dB at most on stereo power, +8.2 on the fold-down. A burst in the middle 4 dB over a wide
            // bed stands about +5.5 dB on stereo power, under the ceiling, and about +7.8 dB on the fold-down, over it.
            var s = BedWithBurst(4.0);
            var stereo = MixCeiling.Loudest(s, 2, Rate, MixCeiling.Median(s, 2, Rate), 1)[0].db;
            var monoMedian = MixCeiling.Median(s, 2, Rate, MixCeiling.Meter.Mono);
            var mono = MixCeiling.Loudest(s, 2, Rate, monoMedian, MixCeiling.Meter.Mono, 1)[0];
            Assert.Less(stereo, MixCeiling.OverDb, "stereo power alone would pass it");
            Assert.Greater(mono.db, MixCeiling.OverDb + 0.4, "the fold-down stands over the ceiling");
            Assert.AreEqual(4.0, mono.frame / (double)Rate, 0.2);
            var worst = MixCeiling.Worst(s, 2, Rate);
            Assert.AreEqual(MixCeiling.Meter.Mono, worst.meter);
            Assert.AreEqual(mono.db, worst.db, 1e-9);

            Assert.Greater(MixCeiling.Trim(s, 2, Rate), 0, "trimmed for the fold-down");
            var after = MixCeiling.Worst(s, 2, Rate);
            Assert.LessOrEqual(after.db, MixCeiling.OverDb + 0.05);
            Assert.Greater(after.db, MixCeiling.OverDb - 1.0, "held at the ceiling, not crushed under it");
            Assert.LessOrEqual(MixCeiling.Loudest(s, 2, Rate, MixCeiling.Median(s, 2, Rate), 1)[0].db, stereo, "stereo power only comes down");
        }

        [Test]
        public void AFoldDownThatCancelsLeavesTheStereoCeilingToHold()
        {
            // A bed opposite on its two channels folds down to silence: the fold-down has no median to hold against, and a
            // burst over it is held on stereo power alone.
            var s = Noise(6.0, 0.1f, 3);
            for (var i = 1; i < s.Length; i += 2) s[i] = -s[i - 1];
            for (var i = 0; i < Rate / 4; i++)
            {
                var v = (float)(0.5 * Math.Sin(2 * Math.PI * 900 * i / Rate));
                s[(3 * Rate + i) * 2] += v;
                s[(3 * Rate + i) * 2 + 1] -= v;
            }
            Assert.AreEqual(0.0, MixCeiling.Median(s, 2, Rate, MixCeiling.Meter.Mono));
            Assert.Greater(MixCeiling.Trim(s, 2, Rate), 0);
            var after = MixCeiling.Worst(s, 2, Rate);
            Assert.AreEqual(MixCeiling.Meter.Stereo, after.meter);
            Assert.LessOrEqual(after.db, MixCeiling.OverDb + 0.05);
            foreach (var v in s) Assert.IsFalse(float.IsNaN(v));
        }

        [Test]
        public void TheLoudestWindowsAreReportedLoudestFirstAndApart()
        {
            var s = BedWithBurst(9.0);
            for (var i = 0; i < Rate / 5; i++)   // a second burst, 3 dB quieter, at 7 s
            {
                var v = (float)(0.1 / Math.Sqrt(3.0) * Math.Pow(10.0, 6.0 / 20.0) * Math.Sqrt(2.0) * Math.Sin(2 * Math.PI * 700 * i / Rate));
                s[(7 * Rate + i) * 2] += v;
                s[(7 * Rate + i) * 2 + 1] += v;
            }
            var median = MixCeiling.Median(s, 2, Rate);
            var top = MixCeiling.Loudest(s, 2, Rate, median, 2);
            Assert.AreEqual(2, top.Count);
            Assert.AreEqual(4.0, top[0].frame / (double)Rate, 0.2);
            Assert.AreEqual(7.0, top[1].frame / (double)Rate, 0.2);
            Assert.Greater(top[0].db, top[1].db);
            Assert.AreEqual(9.0, top[0].db, 1.0);
            Assert.IsEmpty(MixCeiling.Loudest(s, 2, Rate, 0.0));
        }
    }
}
