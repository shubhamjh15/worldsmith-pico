// A plain 16-bit PCM WAV file, the format every tool reads (the capture workflow hands it to ffmpeg to put under
// the film). Samples are clamped to -1..1 and rounded; nothing else is done to them.
using System;
using System.IO;
using System.Text;

namespace Worldsmith.Core.Audio
{
    public static class Wav
    {
        public const int HeaderBytes = 44;

        /// <summary>A complete WAV file of interleaved float samples as 16-bit PCM.</summary>
        public static byte[] Pcm16(float[] interleaved, int channels, int sampleRate)
        {
            if (interleaved == null) throw new ArgumentNullException(nameof(interleaved));
            if (channels < 1 || sampleRate < 1) throw new ArgumentOutOfRangeException(nameof(channels));
            var frames = interleaved.Length / channels;
            var dataBytes = frames * channels * 2;
            using (var stream = new MemoryStream(HeaderBytes + dataBytes))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataBytes);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);                          // fmt chunk size
                w.Write((short)1);                    // PCM
                w.Write((short)channels);
                w.Write(sampleRate);
                w.Write(sampleRate * channels * 2);   // bytes per second
                w.Write((short)(channels * 2));       // bytes per frame
                w.Write((short)16);                   // bits per sample
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(dataBytes);
                for (var i = 0; i < frames * channels; i++)
                {
                    var s = interleaved[i];
                    if (float.IsNaN(s)) s = 0f;
                    s = s > 1f ? 1f : s < -1f ? -1f : s;
                    w.Write((short)Math.Round(s * 32767f));
                }
                w.Flush();
                return stream.ToArray();
            }
        }
    }
}
