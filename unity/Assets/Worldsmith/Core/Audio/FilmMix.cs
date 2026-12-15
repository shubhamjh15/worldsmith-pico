// The filmed demo's own soundtrack, mixed without the engine's audio device. The capture runs on a clock locked to
// 30 frames a second while each frame takes far longer than that to render, so a recording of the live audio
// output would drift away from the pictures. Instead every sound the app plays is handed here with its gain and
// its place left or right of the listener, and the mix advances by exactly one frame's worth of samples for every
// frame, so the sound lands on the frame that caused it. One-shots play to their end, ramped in and out over their
// first and last 2 ms so a sound that starts or stops off zero can't click; beds (rain, ambience) loop and have their
// level set every frame, ramped across the frame so a fade has no steps. A sample that isn't a number is heard as
// silence: one broken clip must not turn everything sounding with it into NaN (round 5's chronicle cut lost half a
// second of the whole mix to one NaN page turn).
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Audio
{
    public sealed class FilmMix
    {
        public int SampleRate { get; }

        /// <summary>Seconds over which a one-shot is ramped in at its start and out at its end.</summary>
        public const double EdgeSeconds = 0.002;

        private readonly List<Voice> _voices = new List<Voice>();
        private readonly Dictionary<string, Voice> _beds = new Dictionary<string, Voice>();

        public FilmMix(int sampleRate)
        {
            if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
        }

        /// <summary>One-shots still sounding (beds not counted).</summary>
        public int Playing => _voices.Count;

        /// <summary>
        /// Starts a one-shot: mono samples at their own rate, played back faster for pitch above 1, at the given
        /// gain and pan (-1 left, 0 centre, 1 right, equal-power).
        /// </summary>
        public void Play(float[] samples, int rate, float gain, float pitch, float pan)
        {
            if (samples == null || samples.Length == 0 || rate <= 0 || gain <= 0f || pitch <= 0f) return;
            var (l, r) = Pan(pan, gain);
            var edge = Math.Max(1.0, EdgeSeconds * SampleRate);
            _voices.Add(new Voice { Samples = samples, Step = pitch * rate / (double)SampleRate, L = l, R = r, ToL = l, ToR = r, Edge = edge });
        }

        /// <summary>
        /// Sets a looping bed's level and pan for the frame about to be mixed. A bed keeps its place in its loop
        /// while silent, so it comes back where it left off; level 0 silences it.
        /// </summary>
        public void Bed(string key, float[] samples, int rate, float level, float pan)
        {
            if (key == null || samples == null || samples.Length == 0 || rate <= 0) return;
            if (!_beds.TryGetValue(key, out var bed) || !ReferenceEquals(bed.Samples, samples))
            {
                bed = new Voice { Samples = samples, Loop = true };
                _beds[key] = bed;
            }
            bed.Step = rate / (double)SampleRate;
            var (l, r) = Pan(pan, Math.Max(0f, level));
            bed.ToL = l;
            bed.ToR = r;
        }

        /// <summary>Mixes the next frames (sample frames, not video frames) into a new interleaved stereo buffer.</summary>
        public float[] Render(int frames)
        {
            var output = new float[Math.Max(0, frames) * 2];
            if (frames <= 0) return output;
            foreach (var bed in _beds.Values) Mix(bed, output, frames);
            for (var i = _voices.Count - 1; i >= 0; i--)
                if (!Mix(_voices[i], output, frames)) _voices.RemoveAt(i);
            return output;
        }

        /// <summary>Equal-power pan of a gain: pan -1 is all left, 1 all right, 0 both at 0.707 of it.</summary>
        public static (float left, float right) Pan(float pan, float gain)
        {
            var p = Math.Max(-1f, Math.Min(1f, pan));
            var angle = (p + 1f) * Math.PI / 4.0;
            return ((float)(Math.Cos(angle) * gain), (float)(Math.Sin(angle) * gain));
        }

        /// <summary>
        /// How loud a point source is at a distance, as the engine's logarithmic roll-off makes it (full volume within
        /// minDistance, then minDistance / distance, silent past maxDistance), blended toward 1 for a source that is
        /// only partly spatial (spatialBlend 0 is heard the same everywhere).
        /// </summary>
        public static float Rolloff(float distance, float minDistance, float maxDistance, float spatialBlend)
        {
            float spatial;
            if (distance >= maxDistance) spatial = 0f;
            else if (distance <= minDistance || minDistance <= 0f) spatial = 1f;
            else spatial = minDistance / distance;
            var b = Math.Max(0f, Math.Min(1f, spatialBlend));
            return 1f + (spatial - 1f) * b;
        }

        /// <summary>Adds one voice to the buffer; false once a one-shot has played to its end.</summary>
        private static bool Mix(Voice v, float[] output, int frames)
        {
            var silent = v.L == 0f && v.R == 0f && v.ToL == 0f && v.ToR == 0f;
            var n = v.Samples.Length;
            for (var i = 0; i < frames; i++)
            {
                if (!v.Loop && v.Position >= n - 1) return false;
                if (!silent)
                {
                    var k = (float)(i + 1) / frames;
                    var l = v.L + (v.ToL - v.L) * k;
                    var r = v.R + (v.ToR - v.R) * k;
                    var at = (int)v.Position;
                    var f = (float)(v.Position - at);
                    var next = at + 1 < n ? v.Samples[at + 1] : v.Loop ? v.Samples[0] : 0f;
                    var here = v.Samples[at];
                    if (float.IsNaN(here) || float.IsInfinity(here)) here = 0f;
                    if (float.IsNaN(next) || float.IsInfinity(next)) next = 0f;
                    var s = here + (next - here) * f;
                    if (!v.Loop)
                    {
                        // Ramped in over the first output samples, and out over the last (counted in output samples, so
                        // a pitched-up take ramps over the same time).
                        var left = (n - 1 - v.Position) / v.Step;
                        var edge = Math.Min(1.0, Math.Min((v.Played + 1) / v.Edge, left / v.Edge));
                        s *= (float)Math.Max(0.0, edge);
                    }
                    output[i * 2] += s * l;
                    output[i * 2 + 1] += s * r;
                }
                v.Played++;
                v.Position += v.Step;
                if (v.Loop && v.Position >= n) v.Position -= n * Math.Floor(v.Position / n);
            }
            v.L = v.ToL;
            v.R = v.ToR;
            return v.Loop || v.Position < n - 1;
        }

        private sealed class Voice
        {
            public float[] Samples;
            public double Position;
            public double Step;
            public double Edge = 1.0;  // output samples a one-shot is ramped over at each end
            public long Played;        // output samples rendered so far
            public float L, R, ToL, ToR;
            public bool Loop;
        }
    }
}
