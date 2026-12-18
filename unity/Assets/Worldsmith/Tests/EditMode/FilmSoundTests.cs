using System;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    /// <summary>The filmed demo's soundtrack: loudness metering, the frame-locked mix, mastering and the WAV file.</summary>
    public class FilmSoundTests
    {
        private const int Rate = 48000;

        private static float[] Sine(double hz, float amplitude, double seconds, int channels, bool leftOnly = false, int rate = Rate)
        {
            var frames = (int)(seconds * rate);
            var s = new float[frames * channels];
            for (var i = 0; i < frames; i++)
            {
                var v = (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / rate));
                for (var c = 0; c < channels; c++) s[i * channels + c] = leftOnly && c > 0 ? 0f : v;
            }
            return s;
        }

        [Test]
        public void FullScaleSineInOneChannelMeasuresMinusThreeLufs()
        {
            // BS.1770-4: a 0 dBFS 997 Hz sine in one front channel reads -3.01 LKFS.
            Assert.AreEqual(-3.01, Loudness.Integrated(Sine(997, 1f, 5, 2, leftOnly: true), 2, Rate), 0.1);
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void StereoSineAtMinus23DbfsMeasuresMinus23Lufs(int rate)
        {
            // EBU Tech 3341 case 1, at both common sample rates.
            var a = (float)Math.Pow(10, -23 / 20.0);
            Assert.AreEqual(-23.0, Loudness.Integrated(Sine(1000, a, 20, 2, rate: rate), 2, rate), 0.1);
        }

        [Test]
        public void SilenceAndQuietGapsDoNotDragTheMeasureDown()
        {
            Assert.IsTrue(double.IsNegativeInfinity(Loudness.Integrated(new float[Rate * 4], 2, Rate)));
            // Ten seconds of tone, then ten of near-silence: the gate drops the silence.
            var a = (float)Math.Pow(10, -23 / 20.0);
            var tone = Sine(1000, a, 10, 2);
            var both = tone.Concat(new float[tone.Length]).ToArray();
            Assert.AreEqual(-23.0, Loudness.Integrated(both, 2, Rate), 0.2);
        }

        [Test]
        public void MixAdvancesExactlyOneFrameOfSamplesPerCall()
        {
            var mix = new FilmMix(Rate);
            var bed = Enumerable.Repeat(0.5f, 1000).ToArray();
            mix.Bed("air", bed, Rate, 1f, 0f);
            Assert.AreEqual(1600 * 2, mix.Render(Rate / 30).Length);
            var chunk = mix.Render(1600);
            // Centred at equal power: both sides at 0.5 * 0.707, after the first frame's fade in.
            Assert.AreEqual(0.5 * Math.Sqrt(0.5), chunk[0], 1e-3);
            Assert.AreEqual(chunk[0], chunk[1], 1e-6);
        }

        [Test]
        public void ALesserBeatIsDuckedUnderAMoreImportantOneWhicheverStartsFirst()
        {
            var tone = Enumerable.Repeat(0.5f, 9600).ToArray(); // 0.2 s; read at sample 120, past each one's 2 ms ramp in
            var down = Math.Pow(10.0, -2.5 / 20.0);             // a chime (3.5 under) with the rainbow (1.0 under)

            // The chime starts while the rainbow sounds: it is ducked from its first sample.
            var a = new FilmMix(Rate);
            a.Play(tone, Rate, 1f, 1f, 0f, line: 1.0);
            a.Render(160);
            var alone = a.Render(160)[240];
            a.Play(tone, Rate, 1f, 1f, 0f, line: 3.5);
            var both = a.Render(160)[240];
            Assert.AreEqual(1, a.Ducked);
            Assert.AreEqual(alone * (1.0 + down), both, 1e-3);

            // The chime first, then the rainbow: the chime is ramped down over the next frame and stays there.
            var b = new FilmMix(Rate);
            b.Play(tone, Rate, 1f, 1f, 0f, line: 3.5);
            b.Render(160);
            var chime = b.Render(160)[240];
            b.Play(tone, Rate, 1f, 1f, 0f, line: 1.0);
            b.Render(160);
            var after = b.Render(160)[240];
            Assert.AreEqual(1, b.Ducked);
            Assert.AreEqual(chime * (down + 1.0), after, 1e-3);

            // Equal lines, or a sound with no line, duck nothing; ducked twice by the same beat is ducked once.
            var c = new FilmMix(Rate);
            c.Play(tone, Rate, 1f, 1f, 0f, line: 3.5);
            c.Play(tone, Rate, 1f, 1f, 0f, line: 3.5);
            c.Play(tone, Rate, 1f, 1f, 0f);
            c.Play(tone, Rate, 1f, 1f, 0f, line: 1.0);
            c.Play(tone, Rate, 1f, 1f, 0f, line: 1.0);
            Assert.AreEqual(2, c.Ducked);
        }

        [Test]
        public void OneShotsPlayToTheirEndAndPitchShortensThem()
        {
            var mix = new FilmMix(Rate);
            var click = Enumerable.Repeat(1f, 4800).ToArray(); // 0.1 s at 48 kHz
            mix.Play(click, Rate, 1f, 2f, -1f);               // twice as fast: 0.05 s, all left
            var a = mix.Render(1600);
            Assert.AreEqual(1, mix.Playing);
            Assert.Greater(a[2 * 400], 0.99f);
            Assert.AreEqual(0f, a[2 * 400 + 1], 1e-6, "panned hard left");
            var b = mix.Render(1600);
            Assert.AreEqual(0, mix.Playing, "a 0.05 s sound is over after 0.067 s");
            Assert.AreEqual(0f, b[2 * 1000], 1e-6);
        }

        [Test]
        public void ABedFadesWithoutAStepAndKeepsItsPlace()
        {
            var mix = new FilmMix(Rate);
            var bed = Enumerable.Range(0, 3000).Select(i => 1f).ToArray();
            mix.Bed("rain", bed, Rate, 0f, 0f);
            mix.Render(100);
            mix.Bed("rain", bed, Rate, 1f, 0f);
            var up = mix.Render(100);
            for (var i = 1; i < 100; i++) Assert.GreaterOrEqual(up[i * 2], up[(i - 1) * 2], "rises smoothly");
            Assert.AreEqual(Math.Sqrt(0.5), up[198], 1e-3);
        }

        [Test]
        public void RolloffMatchesTheEnginesLogarithmicCurve()
        {
            Assert.AreEqual(1f, FilmMix.Rolloff(0.1f, 0.15f, 6f, 1f), 1e-6);
            Assert.AreEqual(0.25f, FilmMix.Rolloff(0.6f, 0.15f, 6f, 1f), 1e-6);
            Assert.AreEqual(0f, FilmMix.Rolloff(7f, 0.15f, 6f, 1f), 1e-6);
            Assert.AreEqual(0.625f, FilmMix.Rolloff(0.6f, 0.15f, 6f, 0.5f), 1e-6, "half spatial: halfway to 1");
        }

        [Test]
        public void MasteringReachesTheTargetAndNeverPassesTheCeiling()
        {
            // A quiet bed with loud, short chimes on top: the hard case for a loudness target.
            var rng = new Random(7);
            var frames = Rate * 20;
            var s = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                var bed = (float)(rng.NextDouble() * 2 - 1) * 0.01f;
                var t = i % (Rate * 3);
                var chime = t < Rate / 2 ? (float)(0.4 * Math.Sin(2 * Math.PI * 880 * t / Rate) * Math.Exp(-6.0 * t / Rate)) : 0f;
                s[i * 2] = bed + chime;
                s[i * 2 + 1] = bed + chime * 0.8f;
            }
            var mastered = FilmMaster.Master(s, 2, Rate, out var lufs);
            Assert.AreEqual(FilmMaster.TargetLufs, lufs, 0.5);
            Assert.AreEqual(lufs, Loudness.Integrated(mastered, 2, Rate), 1e-6);
            Assert.LessOrEqual(Loudness.Peak(mastered), FilmMaster.Ceiling + 1e-6f);
            Assert.IsFalse(mastered.Any(float.IsNaN));
        }

        [Test]
        public void TheLimiterLeavesQuietMaterialAlone()
        {
            var s = Sine(440, 0.5f, 1, 2);
            var copy = (float[])s.Clone();
            FilmMaster.Limit(copy, 2, Rate);
            CollectionAssert.AreEqual(s, copy);
        }

        [Test]
        public void SilenceStaysSilent()
        {
            var mastered = FilmMaster.Master(new float[Rate * 2], 2, Rate, out var lufs);
            Assert.IsTrue(double.IsNegativeInfinity(lufs));
            Assert.AreEqual(0f, Loudness.Peak(mastered));
        }

        [Test]
        public void TruePeakFindsPeaksBetweenSamples()
        {
            // A quarter-rate sine an eighth of a cycle off: every sample is at 0.707 of the wave's real peak.
            var frames = Rate;
            var s = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                // Faded in and out over 10 ms, so the edges don't ring (a wave that starts at full tilt really does overshoot).
                var fade = Math.Min(1.0, Math.Min(i, frames - 1 - i) / (0.01 * Rate));
                s[i * 2] = s[i * 2 + 1] = (float)(0.9 * fade * Math.Sin(Math.PI * i / 2 + Math.PI / 4));
            }
            Assert.AreEqual(0.9 * Math.Sqrt(0.5), Loudness.Peak(s), 1e-3, "the samples miss the crests");
            Assert.AreEqual(0.9, FilmMaster.TruePeak(s, 2), 0.01, "the true peak finds them");
            Assert.AreEqual(0.5, FilmMaster.TruePeak(Sine(440, 0.5f, 1, 2), 2), 0.005, "a slow sine's peak is on its samples");
        }

        [Test]
        public void MasteringHoldsTheTruePeakUnderTheCeiling()
        {
            // Loud, bright bursts (near the top of the band, where peaks fall between samples) over a quiet bed.
            var rng = new Random(11);
            var frames = Rate * 12;
            var s = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                var bed = (float)(rng.NextDouble() * 2 - 1) * 0.02f;
                var t = i % (Rate * 2);
                var burst = t < Rate / 4 ? (float)(0.7 * Math.Sin(2 * Math.PI * 11025 * t / Rate + 0.7)) : 0f;
                s[i * 2] = bed + burst;
                s[i * 2 + 1] = bed - burst;
            }
            var mastered = FilmMaster.Master(s, 2, Rate, out _, target: -10.0);
            Assert.LessOrEqual(FilmMaster.TruePeak(mastered, 2), FilmMaster.Ceiling + 2e-3f);
            Assert.AreEqual(FilmMaster.CeilingDbtp, 20 * Math.Log10(FilmMaster.Ceiling), 0.01);
        }

        [Test]
        public void TheCeilingLeavesHeadroomForTheEncoder()
        {
            // Round 10: mastered to -1.54 dBTP, the film's AAC came out at +0.3 dBTP against a -1 dBTP gate. The ceiling
            // leaves at least 1.5 dB under the gate for the encoder to ring into, and the target loudness still fits.
            Assert.LessOrEqual(FilmMaster.CeilingDbtp, -2.5);
            Assert.GreaterOrEqual(FilmMaster.CeilingDbtp, -4.0, "not so low that the limiter squashes a -16 LUFS mix");
            Assert.AreEqual(Math.Pow(10, FilmMaster.CeilingDbtp / 20), FilmMaster.Ceiling, 1e-4);
            // A loud mix with the rain's own drops on top still masters to the target, under the new ceiling.
            var rain = PaperSynth.Make(PaperSound.Rain);
            var frames = Rate * 6;
            var s = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                var v = rain[i % rain.Length];
                s[i * 2] = v * 0.6f;
                s[i * 2 + 1] = v * 0.45f;
            }
            var mastered = FilmMaster.Master(s, 2, Rate, out var lufs);
            Assert.AreEqual(FilmMaster.TargetLufs, lufs, 0.5);
            Assert.LessOrEqual(FilmMaster.TruePeak(mastered, 2), FilmMaster.Ceiling + 2e-3f);
        }

        [Test]
        public void MasteringRemovesDcAndBrokenSamples()
        {
            var s = Sine(220, 0.1f, 4, 2);
            for (var i = 0; i < s.Length; i++) s[i] += 0.2f;
            s[1000] = float.NaN;
            s[2001] = float.PositiveInfinity;
            var mastered = FilmMaster.Master(s, 2, Rate, out var lufs);
            Assert.IsFalse(mastered.Any(v => float.IsNaN(v) || float.IsInfinity(v)));
            Assert.AreEqual(FilmMaster.TargetLufs, lufs, 0.5);
            // After the blocker settles, the offset is gone.
            double mean = 0;
            var from = mastered.Length / 2;
            for (var i = from; i < mastered.Length; i++) mean += mastered[i];
            mean /= mastered.Length - from;
            Assert.AreEqual(0.0, mean, 0.002);
        }

        private static float[] Noise(double seconds, float amplitude, int seed)
        {
            var rng = new Random(seed);
            var s = new float[(int)(seconds * Rate) * 2];
            for (var i = 0; i < s.Length; i++) s[i] = (float)(rng.NextDouble() * 2 - 1) * amplitude;
            return s;
        }

        [Test]
        public void ASoundTakeHasNoFlaw()
        {
            Assert.IsNull(FilmMaster.Flaw(Noise(3, 0.3f, 1), 2, Rate));
            Assert.IsNull(FilmMaster.Flaw(Sine(440, 0.9f, 2, 2), 2, Rate), "a loud clean tone is fine");
            var lead = Noise(3, 0.2f, 2);
            Array.Clear(lead, 0, Rate); // half a second of silence before the take starts sounding
            Assert.IsNull(FilmMaster.Flaw(lead, 2, Rate));
        }

        [Test]
        public void APinnedTakeIsRefused()
        {
            // What the engine handed over at the chronicle cut: half a second stuck at one value in both channels.
            var s = Noise(3, 0.05f, 3);
            for (var i = Rate * 2; i < Rate * 2 + Rate / 2; i++) s[i] = -0.6f;
            var flaw = FilmMaster.Flaw(s, 2, Rate);
            Assert.IsNotNull(flaw);
            Assert.IsTrue(flaw.Contains("stuck") || flaw.Contains("DC"), flaw);
        }

        [Test]
        public void ClippingDropoutsOffsetsAndNonNumbersAreRefused()
        {
            var clip = Noise(2, 0.1f, 4);
            clip[Rate] = 1f;
            StringAssert.Contains("full-scale", FilmMaster.Flaw(clip, 2, Rate));

            var hot = Noise(2, 0.1f, 5);
            for (var i = 0; i < 200; i++) hot[Rate + i * 2] = (i % 2 == 0 ? 0.985f : -0.99f);
            StringAssert.Contains("clipping", FilmMaster.Flaw(hot, 2, Rate));

            var gap = Noise(2, 0.1f, 6);
            Array.Clear(gap, Rate / 2, Rate / 2); // a quarter of a second of nothing, mid-take
            StringAssert.Contains("dropout", FilmMaster.Flaw(gap, 2, Rate));

            var offset = Noise(2, 0.02f, 7);
            for (var i = Rate; i < Rate + 4000; i++) offset[i] += 0.3f;
            StringAssert.Contains("DC", FilmMaster.Flaw(offset, 2, Rate));

            var nan = Noise(1, 0.1f, 8);
            nan[77] = float.NaN;
            StringAssert.Contains("non-finite", FilmMaster.Flaw(nan, 2, Rate));
        }

        [Test]
        public void OneShotsRampInAndOutSoTheyNeverClick()
        {
            // A clip that starts and stops at full level, the worst case: the mix still starts and ends it on zero.
            var mix = new FilmMix(Rate);
            mix.Play(Enumerable.Repeat(1f, 4800).ToArray(), Rate, 1f, 1f, -1f);
            var a = mix.Render(4800);
            var edge = (int)(FilmMix.EdgeSeconds * Rate);
            Assert.Less(a[0], 0.02f, "starts from silence");
            for (var i = 1; i < edge; i++) Assert.GreaterOrEqual(a[i * 2], a[(i - 1) * 2], "ramps up smoothly");
            Assert.AreEqual(1f, a[2 * 2400], 1e-4, "full level in the middle");
            var last = 0;
            for (var i = 0; i < 4800; i++) if (a[i * 2] != 0f) last = i;
            Assert.Less(a[last * 2], 0.02f, "ends on silence");
        }

        /// <summary>The RMS of each channel of a stereo buffer's loudest window of <paramref name="seconds"/>.</summary>
        private static double LoudestWindow(float[] stereo, double seconds)
        {
            var window = (int)(seconds * Rate);
            var frames = stereo.Length / 2;
            double sum = 0, most = 0;
            for (var i = 0; i < frames; i++)
            {
                sum += stereo[i * 2] * (double)stereo[i * 2] + stereo[i * 2 + 1] * (double)stereo[i * 2 + 1];
                if (i >= window) sum -= stereo[(i - window) * 2] * (double)stereo[(i - window) * 2] + stereo[(i - window) * 2 + 1] * (double)stereo[(i - window) * 2 + 1];
                if (i >= window - 1) most = Math.Max(most, sum);
            }
            return Math.Sqrt(most / (2.0 * window));
        }

        /// <summary>
        /// One second of a steady bed, then a one-shot (or none) over a second more: what the one-shot added, and the bed's
        /// level, each channel's RMS. Mixed twice, with and without the one-shot, so the difference is the one-shot alone.
        /// </summary>
        private static (float[] added, double bed, int held) OverABed(float[] shot, float gain, float bedLevel, double underDb = 0.0)
        {
            var bed = Noise(2, 0.3f, 31).Where((v, i) => i % 2 == 0).ToArray();
            var with = new FilmMix(Rate);
            var without = new FilmMix(Rate);
            for (var frame = 0; frame < 30; frame++)
                foreach (var m in new[] { with, without })
                {
                    m.Bed("air", bed, Rate, bedLevel, 0f);
                    m.Render(Rate / 30);
                }
            var level = with.BedLevel;
            if (shot != null) with.Play(shot, Rate, gain, 1f, 0.3f, underDb);
            var added = new float[Rate * 2];
            for (var frame = 0; frame < 30; frame++)
            {
                with.Bed("air", bed, Rate, bedLevel, 0f);
                without.Bed("air", bed, Rate, bedLevel, 0f);
                var a = with.Render(Rate / 30);
                var b = without.Render(Rate / 30);
                for (var i = 0; i < a.Length; i++) added[frame * a.Length + i] = a[i] - b[i];
            }
            return (added, level, with.Held);
        }

        [Test]
        public void NoOneShotRisesMoreThanSixDbOverASteadyBed()
        {
            // Round 11: the notice and stare chimes stood 10.5 and 10.8 dB over the film's median. A loud chime over a
            // quiet bed is held to the ceiling, the whole sound and no more: over a steady bed, the lower of the two
            // (MedianCeilingDb over the mix's median, which is the bed's own level here).
            var chime = Sine(1800, 0.9f, 0.5, 1);
            var (added, bed, held) = OverABed(chime, 1f, 0.2f);
            Assert.Greater(bed, 0.01, "the bed is measured");
            Assert.AreEqual(1, held);
            var over = 20.0 * Math.Log10(LoudestWindow(added, FilmMix.LevelWindowSeconds) / bed);
            Assert.AreEqual(Math.Min(FilmMix.CeilingDb, FilmMix.MedianCeilingDb), over, 0.3, "held to the ceiling, not under it");

            // A soft one under the ceiling plays as set.
            var (soft, bed2, heldSoft) = OverABed(chime, 0.02f, 0.2f);
            Assert.AreEqual(0, heldSoft);
            // The sine's RMS at its gain, each channel's share of an equal-power pan (√½ on average).
            var expected = 0.9 / Math.Sqrt(2) * 0.02 * Math.Sqrt(0.5);
            Assert.AreEqual(expected, LoudestWindow(soft, FilmMix.LevelWindowSeconds), expected * 0.03);
            Assert.Less(20.0 * Math.Log10(LoudestWindow(soft, 0.1) / bed2), FilmMix.CeilingDb);

            // With no bed sounding there is nothing to measure against: the one-shot plays as set.
            var (alone, none, heldAlone) = OverABed(chime, 1f, 0f);
            Assert.AreEqual(0.0, none, 1e-9);
            Assert.AreEqual(0, heldAlone);
            Assert.Greater(LoudestWindow(alone, 0.1), 0.4);
        }

        [Test]
        public void ASoundHeldByTheCeilingIsLoweredOnlyByHoldingItUnder()
        {
            // Round 14 (A3): the bridge's plank knocks were taken down 3 dB and stood exactly where they were, because the
            // ceiling held them at both gains. Lowering a held sound's gain changes nothing heard; holding it under the
            // ceiling does, by just that much.
            var knock = Sine(900, 0.9f, 0.3, 1);
            var (loud, bed, heldLoud) = OverABed(knock, 1f, 0.2f);
            var (lower, _, heldLower) = OverABed(knock, 0.708f, 0.2f);
            Assert.AreEqual(1, heldLoud);
            Assert.AreEqual(1, heldLower);
            var a = LoudestWindow(loud, FilmMix.LevelWindowSeconds);
            var b = LoudestWindow(lower, FilmMix.LevelWindowSeconds);
            Assert.AreEqual(0.0, 20.0 * Math.Log10(b / a), 0.05, "3 dB less gain, held at the same ceiling");

            var (under, _, heldUnder) = OverABed(knock, 0.708f, 0.2f, 4.0);
            Assert.AreEqual(1, heldUnder);
            Assert.AreEqual(-4.0, 20.0 * Math.Log10(LoudestWindow(under, FilmMix.LevelWindowSeconds) / a), 0.1, "held 4 dB under");

            // A soft sound under the ceiling plays as set, held under or not.
            var (soft, _, _) = OverABed(knock, 0.02f, 0.2f);
            var (softUnder, _, heldSoft) = OverABed(knock, 0.02f, 0.2f, 4.0);
            Assert.AreEqual(0, heldSoft);
            Assert.AreEqual(LoudestWindow(soft, 0.1), LoudestWindow(softUnder, 0.1), 1e-9);
            Assert.Greater(bed, 0.01);
        }

        [Test]
        public void WhereTheBedsSwellAOneShotIsStillHeldToSixDbOverTheFilmsMedian()
        {
            // Round 13 (A2): held only to the last second's beds, which swell under a rise, the rises stood +9.2 and
            // +8.7 dB over the film's median. Ten seconds of a quiet bed, a second of it 12 dB up, then a loud chime.
            var bed = Noise(2, 0.3f, 31).Where((v, i) => i % 2 == 0).ToArray();
            var mix = new FilmMix(Rate);
            var plain = new FilmMix(Rate);
            foreach (var (level, seconds) in new[] { (0.05f, 10), (0.2f, 1) })
                for (var frame = 0; frame < 30 * seconds; frame++)
                    foreach (var m in new[] { mix, plain })
                    {
                        m.Bed("air", bed, Rate, level, 0f);
                        m.Render(Rate / 30);
                    }
            var median = mix.MixMedian;
            Assert.Greater(median, 0.0, "the median is measured");
            Assert.Less(median, mix.BedLevel * 0.4, "the median is the quiet bed's, well under the swell");
            var chime = Sine(1800, 0.9f, 0.5, 1);
            mix.Play(chime, Rate, 1f, 1f, 0.3f);
            Assert.AreEqual(1, mix.Held);
            var added = new float[Rate * 2];
            for (var frame = 0; frame < 30; frame++)
            {
                mix.Bed("air", bed, Rate, 0.2f, 0f);
                plain.Bed("air", bed, Rate, 0.2f, 0f);
                var a = mix.Render(Rate / 30);
                var b = plain.Render(Rate / 30);
                for (var i = 0; i < a.Length; i++) added[frame * a.Length + i] = a[i] - b[i];
            }
            var over = 20.0 * Math.Log10(LoudestWindow(added, FilmMix.LevelWindowSeconds) / median);
            Assert.AreEqual(FilmMix.MedianCeilingDb, over, 0.3, "six dB over the median, not seven over the swell");
            Assert.AreEqual(6.0, FilmMix.MedianCeilingDb, 1e-9);
        }

        [Test]
        public void TheFilmsMedianIsNoMeasureUntilASecondHasSounded()
        {
            var bed = Noise(2, 0.3f, 31).Where((v, i) => i % 2 == 0).ToArray();
            var mix = new FilmMix(Rate);
            for (var frame = 0; frame < 60; frame++) mix.Render(Rate / 30);   // two seconds with no bed: not counted
            Assert.AreEqual(0.0, mix.MixMedian);
            for (var frame = 0; frame < 27; frame++) { mix.Bed("air", bed, Rate, 0.2f, 0f); mix.Render(Rate / 30); }
            Assert.AreEqual(0.0, mix.MixMedian, "nine tenths of a second of bed");
            for (var frame = 0; frame < 3; frame++) { mix.Bed("air", bed, Rate, 0.2f, 0f); mix.Render(Rate / 30); }
            Assert.AreEqual(mix.BedLevel, mix.MixMedian, mix.BedLevel * 0.05, "a second of a steady bed: its own level");
            // A one-shot counts toward it, as it does toward a judge's median of the film.
            mix.Play(Sine(1800, 0.9f, 2.0, 1), Rate, 1f, 1f, 0f);
            for (var frame = 0; frame < 60; frame++) { mix.Bed("air", bed, Rate, 0.2f, 0f); mix.Render(Rate / 30); }
            Assert.Greater(mix.MixMedian, mix.BedLevel * 1.5, "two seconds of a chime over a second of bed");
        }

        [Test]
        public void ASoundCutIntoMidWayRampsInOverSixtyMs()
        {
            // Round 11, 1:29.67 and 1:33.8: a rise skipped unheard with the unfilmed frames came in mid-sound at the cut,
            // a 0.41 step. At a cut what is already sounding ramps back in. Round 12 (A2, 1:33.3): a straight 30 ms ramp
            // still climbed 9 dB in 15 ms, so it is 60 ms now, on an S-curve that is slow at its foot.
            var mix = new FilmMix(Rate);
            mix.Play(Enumerable.Repeat(1f, Rate).ToArray(), Rate, 1f, 1f, -1f);
            mix.Render(Rate / 5);   // unheard frames: the sound is well under way
            mix.Cut();
            var fresh = Enumerable.Repeat(1f, Rate).ToArray();
            mix.Play(fresh, Rate, 1f, 1f, 1f); // started on the cut's own frame, all right: not touched by the cut
            var a = mix.Render(Rate / 10);
            var fade = (int)(FilmMix.CutFadeSeconds * Rate);
            Assert.Less(a[0], 0.01f, "no hard onset at the cut");
            for (var i = 1; i < fade; i++) Assert.GreaterOrEqual(a[i * 2], a[(i - 1) * 2], "ramps in smoothly");
            Assert.AreEqual(0.06, FilmMix.CutFadeSeconds, 1e-9);
            Assert.AreEqual(0.5f, a[(fade / 2) * 2], 0.01f, "halfway in at 30 ms");
            Assert.Less(a[(fade / 4) * 2], 0.2f, "a gentle foot: under a fifth of the way in at 15 ms");
            Assert.Less(a[(fade / 8) * 2], 0.05f, "and under a twentieth at 7.5 ms");
            Assert.AreEqual(1f, a[(fade + 10) * 2], 1e-4f, "fully in after 60 ms");
            var edge = (int)(FilmMix.EdgeSeconds * Rate);
            Assert.AreEqual(1f, a[(edge + 2) * 2 + 1], 1e-4f, "a sound starting at the cut keeps its own 2 ms edge only");
        }

        [Test]
        public void ANonNumberInAClipIsSilenceAndTheRestOfTheMixPlaysOn()
        {
            // Round 5: one NaN page turn turned half a second of the whole mix (bed and all) into NaN, then into a hole.
            var mix = new FilmMix(Rate);
            var bed = Noise(2, 0.2f, 21).Where((v, i) => i % 2 == 0).ToArray();
            var broken = Enumerable.Repeat(float.NaN, Rate / 2).ToArray();
            broken[100] = float.PositiveInfinity;
            mix.Bed("air", bed, Rate, 1f, 0f);
            mix.Render(Rate / 30);
            mix.Play(broken, Rate, 1f, 1f, 0f);
            var chunk = mix.Render(Rate / 2);
            Assert.IsFalse(chunk.Any(v => float.IsNaN(v) || float.IsInfinity(v)));
            Assert.Greater(Loudness.Peak(chunk), 0.05f, "the bed is still there");
        }

        [Test]
        public void EveryFlawIsListedNotJustTheFirst()
        {
            var s = Noise(4, 0.1f, 9);
            s[Rate / 2 * 2] = 1f;                                   // full scale at 0.5 s
            Array.Clear(s, Rate * 2, Rate / 2);                      // a quarter second of nothing at 1 s
            s[3 * Rate * 2 + 1] = float.NaN;                         // not a number at 3 s, right channel
            var flaws = FilmMaster.Flaws(s, 2, Rate);
            Assert.IsTrue(flaws.Any(f => f.Contains("full-scale")), string.Join("; ", flaws));
            Assert.IsTrue(flaws.Any(f => f.Contains("dropout")), string.Join("; ", flaws));
            Assert.IsTrue(flaws.Any(f => f.Contains("non-finite")), string.Join("; ", flaws));
            var flaw = FilmMaster.Flaw(s, 2, Rate);
            StringAssert.Contains("full-scale", flaw);
            StringAssert.Contains("non-finite", flaw);
            // One long dropout is one flaw per channel, not one per sample.
            Assert.AreEqual(2, flaws.Count(f => f.Contains("dropout")));
        }

        [Test]
        public void ATailThatNeverQuiteReachesZeroIsStillADropout()
        {
            // What hid round 5's hole from the check: the DC blocker's tail, a little above zero in floats, nothing in 16 bits.
            var s = Noise(3, 0.1f, 12);
            for (var i = Rate; i < Rate * 2; i++) s[i * 2] = s[i * 2 + 1] = 1e-5f * (float)Math.Exp(-(i - Rate) / 400.0);
            StringAssert.Contains("dropout", FilmMaster.Flaw(s, 2, Rate));
            StringAssert.Contains("dropout", FilmMaster.Flaw(FilmMaster.Quantise16(s), 2, Rate));
        }

        [Test]
        public void QuietPassagesAreNotStuckAndShortGapsAreNotDropouts()
        {
            // A quiet tail in a 16-bit file holds still on one step for a while: that is not a stuck value.
            var s = Noise(2, 0.1f, 13);
            for (var i = Rate / 2; i < Rate; i++) s[i * 2] = s[i * 2 + 1] = 2f / 32767f;
            Array.Clear(s, Rate * 2 + Rate / 2, Rate / 5); // a tenth of a second of nothing: a pause, not a dropout
            Assert.IsNull(FilmMaster.Flaw(FilmMaster.Quantise16(s), 2, Rate));
        }

        [Test]
        public void Quantise16IsWhatTheWavFileHolds()
        {
            var s = new[] { 0f, 0.5f, -0.25f, 1e-6f, -1e-4f, 0.84f, 1.5f, -2f, float.NaN, 0.123456f };
            var q = FilmMaster.Quantise16(s);
            var bytes = Wav.Pcm16(s, 2, Rate);
            for (var i = 0; i < s.Length; i++)
                Assert.AreEqual(BitConverter.ToInt16(bytes, Wav.HeaderBytes + 2 * i), (short)Math.Round(q[i] * 32767f), $"sample {i}");
            Assert.AreEqual(0f, q[3], "a hair above zero is zero in 16 bits");
        }

        [Test]
        public void TheMasterFadesInAndOutWithoutAStep()
        {
            // Noise that starts and stops at full level, with a frame of padding after it (as the capture pads its last frame).
            var s = Noise(3, 0.3f, 14);
            Array.Clear(s, s.Length - 2 * 1600, 2 * 1600);
            var mastered = FilmMaster.Master(s, 2, Rate, out _);
            var ramp = (int)(FilmMaster.EdgeSeconds * Rate);
            Assert.Less(Math.Abs(mastered[0]), 1e-3f);
            double head = 0, middle = 0;
            for (var i = 0; i < ramp / 6; i++) head = Math.Max(head, Math.Abs(mastered[i * 2]));
            for (var i = Rate; i < Rate + ramp / 6; i++) middle = Math.Max(middle, Math.Abs(mastered[i * 2]));
            Assert.Less(head, middle * 0.3, "the first few ms are faded");
            var last = -1;
            for (var i = mastered.Length / 2 - 1; i >= 0 && last < 0; i--) if (Math.Abs(mastered[i * 2]) >= FilmMaster.Silent) last = i;
            double tail = 0;
            for (var i = last - ramp / 6; i <= last; i++) tail = Math.Max(tail, Math.Abs(mastered[i * 2]));
            Assert.Less(tail, middle * 0.3, "the last sound fades out before the padding");
        }

        [Test]
        public void APageTurnOverTheBedMastersToASoundFile()
        {
            // The chronicle cut, end to end: the bed, a page turn on top, mixed frame by frame, mastered, as 16-bit.
            var mix = new FilmMix(Rate);
            var bed = FolioSynth.Ambience();
            var turn = FolioSynth.PageTurn(1);
            var film = new System.Collections.Generic.List<float>();
            for (var frame = 0; frame < 30 * 4; frame++)
            {
                mix.Bed("Ambience", bed, FolioSynth.SampleRate, 0.1f, 0f);
                if (frame == 1 || frame == 60) mix.Play(turn, FolioSynth.SampleRate, 0.25f, 1.03f, 0.2f);
                film.AddRange(mix.Render(Rate / 30));
            }
            var raw = film.ToArray();
            Assert.IsNull(FilmMaster.Flaw(raw, 2, Rate));
            var mastered = FilmMaster.Master(raw, 2, Rate, out var lufs);
            Assert.AreEqual(FilmMaster.TargetLufs, lufs, 0.5);
            Assert.IsNull(FilmMaster.Flaw(FilmMaster.Quantise16(mastered), 2, Rate));
            // Sound from the first frame on: no dead opening.
            var first = 0;
            while (first < mastered.Length / 2 && Math.Abs(mastered[first * 2]) < FilmMaster.Silent) first++;
            Assert.Less(first, Rate / 20, "sounding within 50 ms");
        }

        [Test]
        public void WavHeaderDescribes16BitPcm()
        {
            var bytes = Wav.Pcm16(new[] { 0f, 1f, -1f, 2f }, 2, 44100);
            Assert.AreEqual(Wav.HeaderBytes + 8, bytes.Length);
            Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.AreEqual("WAVE", System.Text.Encoding.ASCII.GetString(bytes, 8, 4));
            Assert.AreEqual(1, BitConverter.ToInt16(bytes, 20), "PCM");
            Assert.AreEqual(2, BitConverter.ToInt16(bytes, 22), "channels");
            Assert.AreEqual(44100, BitConverter.ToInt32(bytes, 24));
            Assert.AreEqual(16, BitConverter.ToInt16(bytes, 34));
            Assert.AreEqual(8, BitConverter.ToInt32(bytes, 40), "data bytes");
            Assert.AreEqual(32767, BitConverter.ToInt16(bytes, 46));
            Assert.AreEqual(-32767, BitConverter.ToInt16(bytes, 48));
            Assert.AreEqual(32767, BitConverter.ToInt16(bytes, 50), "clamped");
        }
    }
}
