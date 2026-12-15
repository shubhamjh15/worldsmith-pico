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
        public void OneShotsPlayToTheirEndAndPitchShortensThem()
        {
            var mix = new FilmMix(Rate);
            var click = Enumerable.Repeat(1f, 4800).ToArray(); // 0.1 s at 48 kHz
            mix.Play(click, Rate, 1f, 2f, -1f);               // twice as fast: 0.05 s, all left
            var a = mix.Render(1600);
            Assert.AreEqual(1, mix.Playing);
            Assert.Greater(a[0], 0.99f);
            Assert.AreEqual(0f, a[1], 1e-6, "panned hard left");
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
            Assert.AreEqual(-1.5, 20 * Math.Log10(FilmMaster.Ceiling), 0.01);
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
