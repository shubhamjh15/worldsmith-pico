// The filmed demo's own soundtrack, mixed without the engine's audio device. The capture runs on a clock locked to
// 30 frames a second while each frame takes far longer than that to render, so a recording of the live audio
// output would drift away from the pictures. Instead every sound the app plays is handed here with its gain and
// its place left or right of the listener, and the mix advances by exactly one frame's worth of samples for every
// frame, so the sound lands on the frame that caused it. One-shots play to their end, ramped in and out over their
// first and last 2 ms so a sound that starts or stops off zero can't click; beds (rain, ambience) loop and have their
// level set every frame, ramped across the frame so a fade has no steps. A sample that isn't a number is heard as
// silence: one broken clip must not turn everything sounding with it into NaN (round 5's chronicle cut lost half a
// second of the whole mix to one NaN page turn).
// Two things keep the one-shots in proportion with the film. A ceiling: no one-shot is heard more than CeilingDb over
// the beds' level across the last second (its loudest tenth of a second is measured once per clip; one over the line is
// played that much quieter, the whole sound, so nothing pumps), so a close-up chime can't be the loudest moment of the
// film again (round 11: +10.5 and +10.8 dB); nor more than MedianCeilingDb over the mix's median level across the film
// so far, as the beds themselves swell where the rises play (round 13, A2: the rises stood +9.2 and +8.7 dB over the
// film's median). And a cut: the film's unheard frames are mixed too, to keep every sound in
// step, so a sound that started in them would come in mid-way, with a hard onset, on the first heard frame; Cut ramps
// every one-shot already sounding back in over CutFadeSeconds there instead, on an S-curve, slow at its foot (round 12,
// A2, 1:33.3: over 30 ms on a straight ramp the third world's rise still climbed 9 dB in its first 15 ms).
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Audio
{
    public sealed class FilmMix
    {
        public int SampleRate { get; }

        /// <summary>Seconds over which a one-shot is ramped in at its start and out at its end.</summary>
        public const double EdgeSeconds = 0.002;

        /// <summary>The most a one-shot may be heard over the beds' level (dB): its loudest 0.1 s against the last 1 s of beds.</summary>
        public const double CeilingDb = 7.0;

        /// <summary>Seconds of beds the ceiling is measured against.</summary>
        public const double BedWindowSeconds = 1.0;

        /// <summary>
        /// The most a one-shot may be heard over the mix's median level across the film so far (dB, MixMedian): its median
        /// tenth of a second, counting only tenths that aren't silent (QuietBed). Round 13 (A2): held only to the last
        /// second's beds, which are loud at a rise, the rises stood +9.2 and +8.7 dB over the film's median.
        /// </summary>
        public const double MedianCeilingDb = 6.0;

        /// <summary>Tenths of a second mixed before their median is a measure (MedianCeilingDb): a second's worth.</summary>
        public const int MedianLeastWindows = 10;

        /// <summary>Seconds over which a one-shot's loudest moment is measured.</summary>
        public const double LevelWindowSeconds = 0.1;

        /// <summary>Beds quieter than this (RMS, each channel) are no measure: before any bed sounds the one-shots play as set.</summary>
        public const double QuietBed = 1e-4;

        /// <summary>
        /// Seconds over which a one-shot already sounding is ramped back in at a cut (Cut), on a smoothstep: a quarter of the
        /// way in, it is at about a sixth of its level. Round 12 (A2): 30 ms on a straight ramp still let a rise cut into at
        /// 1:33.3 climb 9 dB in 15 ms.
        /// </summary>
        public const double CutFadeSeconds = 0.06;

        private readonly List<Voice> _voices = new List<Voice>();
        private readonly Dictionary<string, Voice> _beds = new Dictionary<string, Voice>();
        private readonly Queue<(double energy, int frames)> _bedChunks = new Queue<(double, int)>();
        private double _bedEnergy;   // sum of the squares of both channels of the beds over _bedChunks
        private int _bedFrames;
        private readonly Dictionary<float[], double> _loudest = new Dictionary<float[], double>();
        private readonly List<double> _mixWindows = new List<double>(); // each tenth of a second mixed: RMS of each channel
        private double _windowEnergy;
        private int _windowFrames;
        private double _median = -1.0;   // the mix's median level, or below zero while it needs working out again

        public FilmMix(int sampleRate)
        {
            if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            SampleRate = sampleRate;
        }

        /// <summary>One-shots still sounding (beds not counted).</summary>
        public int Playing => _voices.Count;

        /// <summary>One-shots the ceiling has held down so far.</summary>
        public int Held { get; private set; }

        /// <summary>The beds' level over the last BedWindowSeconds mixed: RMS of each channel, 0 before any.</summary>
        public double BedLevel => _bedFrames > 0 ? Math.Sqrt(_bedEnergy / (2.0 * _bedFrames)) : 0.0;

        /// <summary>
        /// The mix's median level across everything mixed so far, as a judge measures a film's: the median of its tenths of a
        /// second (LevelWindowSeconds) that weren't silent, RMS of each channel; 0 until there are MedianLeastWindows of them.
        /// </summary>
        public double MixMedian
        {
            get
            {
                if (_mixWindows.Count < MedianLeastWindows) return 0.0;
                if (_median >= 0.0) return _median;
                var sorted = new List<double>(_mixWindows);
                sorted.Sort();
                var mid = sorted.Count / 2;
                _median = sorted.Count % 2 == 1 ? sorted[mid] : 0.5 * (sorted[mid - 1] + sorted[mid]);
                return _median;
            }
        }

        /// <summary>
        /// Starts a one-shot: mono samples at their own rate, played back faster for pitch above 1, at the given
        /// gain and pan (-1 left, 0 centre, 1 right, equal-power). It is held to the ceiling: if its loudest moment would
        /// be heard more than CeilingDb over the beds of the last second, or more than MedianCeilingDb over the mix's
        /// median across the film so far (MixMedian), it plays that much quieter. A sound given <paramref name="underDb"/>
        /// is held that much under both ceilings: lowering the gain of a sound the ceilings hold changes nothing heard (round
        /// 14, A3: the bridge's plank knocks were taken down 3 dB and stood exactly where they were, held to the median's
        /// ceiling either way), so a sound meant to sit lower in the film says so here as well.
        /// A sound given its beat's <paramref name="line"/> (BeatLevel.Under, dB under the ceiling) is ducked while a more
        /// important beat sounds with it: a lesser one by the lines' difference, whichever of the two started first (round
        /// 18's judges: a bird at 0:47.8 rang out with the rainbow at the rainbow's level, and the film measured it as the
        /// loudest chime). A sound with no line is never ducked and ducks nothing.
        /// </summary>
        public void Play(float[] samples, int rate, float gain, float pitch, float pan, double underDb = 0.0, double line = double.NaN)
        {
            if (samples == null || samples.Length == 0 || rate <= 0 || gain <= 0f || pitch <= 0f) return;
            var (l, r) = Pan(pan, gain);
            var bed = BedLevel;
            if (bed > QuietBed)
            {
                var heard = Loudest(samples, rate) * Math.Sqrt((l * (double)l + r * (double)r) / 2.0);
                var ceiling = bed * Math.Pow(10.0, CeilingDb / 20.0);
                var median = MixMedian;
                if (median > QuietBed) ceiling = Math.Min(ceiling, median * Math.Pow(10.0, MedianCeilingDb / 20.0));
                if (underDb > 0.0 && !double.IsInfinity(underDb)) ceiling *= Math.Pow(10.0, -underDb / 20.0);
                if (heard > ceiling)
                {
                    var hold = (float)(ceiling / heard);
                    l *= hold;
                    r *= hold;
                    Held++;
                }
            }
            var edge = Math.Max(1.0, EdgeSeconds * SampleRate);
            var voice = new Voice { Samples = samples, Step = pitch * rate / (double)SampleRate, L = l, R = r, ToL = l, ToR = r, Edge = edge, Line = line };
            if (IsLine(line))
            {
                var under = 0.0;
                foreach (var v in _voices)
                {
                    if (!IsLine(v.Line) || v.Loop) continue;
                    if (v.Line < line) under = Math.Max(under, line - v.Line);
                    else if (v.Line > line && DuckTo(v, v.Line - line, ramp: true)) Ducked++;
                }
                if (under > 0.0 && DuckTo(voice, under, ramp: false)) Ducked++;
            }
            _voices.Add(voice);
        }

        /// <summary>How many sounds a more important beat ducked (Play's line).</summary>
        public int Ducked { get; private set; }

        private static bool IsLine(double line) => !double.IsNaN(line) && !double.IsInfinity(line);

        // Lowers a voice to db under where it was started (never by less than it already is); ramped over the next frame
        // for a voice already sounding, at once for one about to start.
        private static bool DuckTo(Voice v, double db, bool ramp)
        {
            if (!(db > v.DuckedDb)) return false;
            var k = (float)Math.Pow(10.0, -(db - v.DuckedDb) / 20.0);
            v.ToL *= k;
            v.ToR *= k;
            if (!ramp) { v.L *= k; v.R *= k; }
            v.DuckedDb = db;
            return true;
        }

        /// <summary>
        /// The film cuts here: the frames mixed since the last one kept were not heard. Every one-shot already sounding is
        /// ramped back in over CutFadeSeconds from the next sample, so one that started (or rang on) in the unheard frames
        /// enters on a short fade rather than mid-sound with a hard onset. Sounds started after this are not touched.
        /// </summary>
        public void Cut()
        {
            var fade = Math.Max(1.0, CutFadeSeconds * SampleRate);
            foreach (var v in _voices)
            {
                if (v.Played <= 0) continue;
                v.CutAt = v.Played;
                v.CutFade = fade;
            }
        }

        /// <summary>
        /// A clip's loudest moment: the RMS of its loudest LevelWindowSeconds (the whole clip if shorter), worked out once
        /// per clip. Samples that aren't numbers count as silence, as they are heard.
        /// </summary>
        public double Loudest(float[] samples, int rate)
        {
            if (samples == null || samples.Length == 0 || rate <= 0) return 0.0;
            if (_loudest.TryGetValue(samples, out var known)) return known;
            var window = Math.Max(1, Math.Min(samples.Length, (int)Math.Round(LevelWindowSeconds * rate)));
            double sum = 0.0, most = 0.0;
            for (var i = 0; i < samples.Length; i++)
            {
                sum += Square(samples[i]);
                if (i >= window) sum -= Square(samples[i - window]);
                if (i >= window - 1) most = Math.Max(most, sum);
            }
            var level = Math.Sqrt(Math.Max(0.0, most) / window);
            _loudest[samples] = level;
            return level;
        }

        private static double Square(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0.0 : v * (double)v;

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
            NoteBeds(output, frames);
            for (var i = _voices.Count - 1; i >= 0; i--)
                if (!Mix(_voices[i], output, frames)) _voices.RemoveAt(i);
            NoteMix(output, frames);
            return output;
        }

        /// <summary>Adds the beds just mixed (all the buffer holds so far) to the last second the ceiling measures against.</summary>
        private void NoteBeds(float[] output, int frames)
        {
            var energy = 0.0;
            for (var i = 0; i < frames * 2; i++) energy += Square(output[i]);
            _bedChunks.Enqueue((energy, frames));
            _bedEnergy += energy;
            _bedFrames += frames;
            var window = Math.Max(1, (int)Math.Round(BedWindowSeconds * SampleRate));
            while (_bedChunks.Count > 1 && _bedFrames - _bedChunks.Peek().frames >= window)
            {
                var old = _bedChunks.Dequeue();
                _bedEnergy -= old.energy;
                _bedFrames -= old.frames;
            }
            if (_bedEnergy < 0.0) _bedEnergy = 0.0; // rounding
        }

        /// <summary>Adds the whole mix just rendered to the film's tenths of a second, whose median the second ceiling is measured against.</summary>
        private void NoteMix(float[] output, int frames)
        {
            for (var i = 0; i < frames * 2; i++) _windowEnergy += Square(output[i]);
            _windowFrames += frames;
            var tenth = Math.Max(1, (int)Math.Round(LevelWindowSeconds * SampleRate));
            if (_windowFrames < tenth) return;
            var level = Math.Sqrt(_windowEnergy / (2.0 * _windowFrames));
            if (level > QuietBed)
            {
                _mixWindows.Add(level);
                _median = -1.0;
            }
            _windowEnergy = 0.0;
            _windowFrames = 0;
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
                        // Back in over CutFade at a cut (Cut), from where it was then.
                        if (v.CutFade > 0.0)
                        {
                            var since = v.Played - v.CutAt + 1;
                            if (since >= v.CutFade) v.CutFade = 0.0;
                            else
                            {
                                var x = since / v.CutFade;
                                edge = Math.Min(edge, x * x * (3.0 - 2.0 * x));
                            }
                        }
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
            public long CutAt;         // Played when the film last cut while this sounded
            public double CutFade;     // output samples it is ramped back in over from CutAt; 0 once in
            public float L, R, ToL, ToR;
            public bool Loop;
            public double Line = double.NaN; // its beat's line under the ceiling (dB), or NaN for none
            public double DuckedDb;          // how far a more important beat has ducked it
        }
    }
}
