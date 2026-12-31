using System;
using System.Text;
using NUnit.Framework;
using Worldsmith.Core.Audio;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The film's soundtrack file (Wav.Pcm16): the capture workflow hands it straight to ffmpeg, so its header has to
    /// agree with its samples exactly, odd input has to come out as sound and not noise, and bad arguments fail loudly.
    /// </summary>
    public class WavTests
    {
        private static string Tag(byte[] b, int at) => Encoding.ASCII.GetString(b, at, 4);
        private static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);
        private static short I16(byte[] b, int at) => BitConverter.ToInt16(b, at);

        [Test]
        public void TheHeaderAgreesWithTheSamples()
        {
            var b = Wav.Pcm16(new float[6], 2, 48000);
            Assert.AreEqual(Wav.HeaderBytes + 12, b.Length);
            Assert.AreEqual("RIFF", Tag(b, 0));
            Assert.AreEqual(b.Length - 8, I32(b, 4), "the RIFF size is everything after its first 8 bytes");
            Assert.AreEqual("WAVE", Tag(b, 8));
            Assert.AreEqual("fmt ", Tag(b, 12));
            Assert.AreEqual(16, I32(b, 16));
            Assert.AreEqual(1, I16(b, 20), "PCM");
            Assert.AreEqual(2, I16(b, 22), "channels");
            Assert.AreEqual(48000, I32(b, 24), "sample rate");
            Assert.AreEqual(48000 * 2 * 2, I32(b, 28), "bytes per second");
            Assert.AreEqual(4, I16(b, 32), "bytes per frame");
            Assert.AreEqual(16, I16(b, 34), "bits per sample");
            Assert.AreEqual("data", Tag(b, 36));
            Assert.AreEqual(12, I32(b, 40), "data size");
        }

        [Test]
        public void ALoneSampleAtTheEndOfAStereoStreamIsDropped()
        {
            var b = Wav.Pcm16(new[] { 0.1f, 0.2f, 0.3f }, 2, 44100);
            Assert.AreEqual(4, I32(b, 40), "one whole frame, the half frame left out");
            Assert.AreEqual(Wav.HeaderBytes + 4, b.Length);
        }

        [Test]
        public void MonoIsOneChannelOfTwoBytesAFrame()
        {
            var b = Wav.Pcm16(new[] { 0f, 0.5f, -0.5f }, 1, 22050);
            Assert.AreEqual(1, I16(b, 22));
            Assert.AreEqual(22050 * 2, I32(b, 28));
            Assert.AreEqual(2, I16(b, 32));
            Assert.AreEqual(6, I32(b, 40));
            Assert.AreEqual((short)Math.Round(0.5f * 32767f), I16(b, Wav.HeaderBytes + 2));
            Assert.AreEqual((short)Math.Round(-0.5f * 32767f), I16(b, Wav.HeaderBytes + 4));
        }

        [Test]
        public void AnEmptyStreamIsStillAValidFile()
        {
            var b = Wav.Pcm16(new float[0], 2, 48000);
            Assert.AreEqual(Wav.HeaderBytes, b.Length);
            Assert.AreEqual(36, I32(b, 4));
            Assert.AreEqual(0, I32(b, 40));
        }

        [Test]
        public void NaNIsSilenceAndInfinitiesClampToFullScale()
        {
            var b = Wav.Pcm16(new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 3f }, 1, 48000);
            Assert.AreEqual(0, I16(b, Wav.HeaderBytes));
            Assert.AreEqual(32767, I16(b, Wav.HeaderBytes + 2));
            Assert.AreEqual(-32767, I16(b, Wav.HeaderBytes + 4));
            Assert.AreEqual(32767, I16(b, Wav.HeaderBytes + 6));
        }

        [Test]
        public void BadArgumentsThrow()
        {
            Assert.Throws<ArgumentNullException>(() => Wav.Pcm16(null, 2, 48000));
            Assert.Throws<ArgumentOutOfRangeException>(() => Wav.Pcm16(new float[2], 0, 48000));
            Assert.Throws<ArgumentOutOfRangeException>(() => Wav.Pcm16(new float[2], 2, 0));
        }
    }
}
