using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using Worldsmith.Core.Audio;
using Worldsmith.World;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The filmed demo's soundtrack, kept in step with its frames. The capture's clock is locked at 30 frames a second
    /// while each frame takes far longer than a thirtieth of a second to render, so the live audio output can't simply
    /// be recorded: it would run on real time and drift away from the pictures. This listens two ways at once, once
    /// per frame, keeping a frame's audio only when DemoCapture wrote that frame (Keep):
    /// - AudioRenderer, the engine's offline audio capture, which hands over exactly one capture frame's worth of what
    ///   the AudioListener on this object hears (it needs the audio system running, which it may not be on a CI box
    ///   with no sound card);
    /// - its own mix of every sound FolioAudio plays (FolioAudio.Played and its beds), placed by distance and side
    ///   relative to this listener the way the engine's roll-off and panning place them (FilmMix), which needs no
    ///   audio device at all. It holds every one-shot to FilmMix's ceilings over the beds, and on the first kept frame
    ///   after unkept ones (a moment cut into past its lead-in) ramps whatever is already sounding back in (FilmMix.Cut)
    ///   and crossfades the splice itself over 15 ms from what the last kept frame would have gone on to (FilmSplice;
    ///   round 14, A1: two such splices clicked, a 0.355 step at 1:32.8).
    /// At the end the mix is used if it is free of flaws (a clip, a stuck value, a dropout or an offset: FilmMaster.Flaw),
    /// otherwise the engine's recording if that came out whole, not silent and free of flaws. Round 13's film used the
    /// engine's recording, which has neither the ceilings nor the ramps at a cut: its rises stood +9.2 dB over the median
    /// and the third world's still came in with a 0.31 step (A1, A2). Either way DC is taken out, it is faded in and
    /// out over 30 ms, brought to about -16 LUFS with a gentle true-peak limiter at -3 dBTP (FilmMaster), faded out over
    /// the film's last FilmFade.FadeOutSeconds with the picture, its story beats set by intent (BeatLevel; round 16, A2: the
    /// glass and the owl at the ceiling, the chimes and the rises' pops under them), any tenth of a second still over +7 dB
    /// against the whole film's median trimmed back under it (MixCeiling; round 14, A2), and written as 16-bit WAV beside the frames. Every cut is
    /// then checked for a click (FilmSplice.Click) and the loudest tenths are reported with the sounds in them by name;
    /// a click or a tenth over +7.5 dB fails the film. Bad sound
    /// fails the capture rather than ship: when neither recording is sound, or
    /// the 16-bit file itself has a flaw, the WAV is still written (to listen to) and then the test fails.
    /// </summary>
    public sealed class FilmSound : MonoBehaviour
    {
        /// <summary>Set by the capture right after it writes a frame: that frame's audio is kept.</summary>
        public bool Keep { get; set; }

        private int _fps = 30;
        private int _rate = 48000;
        private int _perFrame;
        private int _channels = 2;
        private bool _rendering;
        private FolioAudio _audio;
        private FilmMix _mix;
        private readonly List<float> _heard = new List<float>();
        private readonly List<float> _mixed = new List<float>();
        private int _kept;
        private int _played;
        private bool _gap;   // frames went unkept since the last kept one: the next kept frame is a cut into sound already playing
        private int _cuts;
        private float[] _tailMix;     // the mix's first unkept frame after a kept one: what the kept sound would have gone on to
        private float[] _tailHeard;   // the same from the engine's recording
        private readonly List<int> _cutFrames = new List<int>();   // every cut in the film, by frame (MarkCut)
        private readonly List<(int start, int length, string name)> _shots = new List<(int, int, string)>(); // one-shots, in kept samples

        /// <summary>
        /// Puts a listener here (switching every other one off, so this is what the scene sounds like) and starts
        /// listening. Call once the scene is loaded and FolioAudio exists.
        /// </summary>
        public void Begin(FolioAudio audio, int fps)
        {
            _audio = audio;
            _fps = Mathf.Max(1, fps);
            foreach (var l in FindObjectsByType<AudioListener>()) if (l.gameObject != gameObject) l.enabled = false;
            if (GetComponent<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            AudioListener.volume = 1f;
            AudioListener.pause = false;

            var config = AudioSettings.GetConfiguration();
            _rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            _channels = Channels(config.speakerMode);
            _perFrame = Mathf.RoundToInt(_rate / (float)_fps);
            _mix = new FilmMix(_rate);
            FolioAudio.Played += OnPlayed;
            _rendering = AudioRenderer.Start();
            Debug.Log($"[DemoCapture] Sound: {_rate} Hz, {config.speakerMode} ({_channels} channels), DSP buffer {config.dspBufferSize}; " +
                      $"engine recording {(_rendering ? "started" : "unavailable, using the frame-locked mix only")}.");
        }

        /// <summary>
        /// Keeps the ear with the film camera but never far from what it films: a wide shot hears the village from
        /// about 40 cm away, as a player leaning over the table would, rather than from the far end of the room.
        /// </summary>
        public void Follow(Transform camera, Vector3 subject)
        {
            var reach = Vector3.Distance(camera.position, subject);
            transform.position = camera.position + camera.forward * Mathf.Max(0f, reach - EarReach);
            transform.rotation = camera.rotation;
        }

        private const float EarReach = 0.4f;

        /// <summary>
        /// The film cuts to a new shot on this frame: its sound is checked there for a click (FilmSplice.Click) once the
        /// soundtrack is mastered. Every cut, whether frames ran unfilmed before it (a splice, crossfaded as it is mixed)
        /// or the sound runs on unbroken.
        /// </summary>
        public void MarkCut(int frame)
        {
            if (frame > 0 && !_cutFrames.Contains(frame)) _cutFrames.Add(frame);
        }

        private void OnDestroy()
        {
            FolioAudio.Played -= OnPlayed;
            if (_rendering) AudioRenderer.Stop();
            _rendering = false;
        }

        private void OnPlayed(FolioAudio.Heard h)
        {
            if (_mix == null) return;
            Place(h.At, h.SpatialBlend, h.MinDistance, h.MaxDistance, h.Gain, out var gain, out var pan);
            _mix.Play(h.Samples, h.Rate, gain, h.Pitch, pan, h.UnderDb, BeatLevel.Under(h.Name) ?? double.NaN);
            _played++;
            // Where it is heard in the soundtrack: from the next kept frame (the one about to be mixed, or the first after
            // the unkept ones it started in), for as long as it plays at its pitch.
            if (h.Samples != null && h.Rate > 0 && h.Pitch > 0f)
                _shots.Add((_kept * _perFrame, Mathf.CeilToInt(h.Samples.Length / (h.Pitch * h.Rate / (float)_rate)), h.Name ?? "sound"));
        }

        private void LateUpdate()
        {
            if (_mix == null) return;
            var keep = Keep;
            Keep = false;
            // The first frame kept after unkept ones (a moment cut into, its lead-in run unfilmed) is a splice: the kept
            // sound jumps from the last kept frame to this one. What is already sounding ramps in over
            // FilmMix.CutFadeSeconds rather than starting mid-sound, and the join itself is crossfaded (FilmSplice) from
            // what the last kept frame would have gone on to (the first unkept frame's sound, kept aside for it).
            var splice = keep && _gap;
            var firstUnkept = !keep && _kept > 0 && !_gap;
            if (splice)
            {
                _mix.Cut();
                _cuts++;
            }
            if (keep) _gap = false;
            else if (_kept > 0) _gap = true;

            // The engine's own recording: whatever it has rendered since the last call (a capture frame's worth).
            if (_rendering)
            {
                var n = AudioRenderer.GetSampleCountForCaptureFrame();
                if (n > 0)
                {
                    var buffer = new NativeArray<float>(n * _channels, Allocator.Temp);
                    if (AudioRenderer.Render(buffer) && (keep || firstUnkept))
                    {
                        var stereo = new float[n * 2];
                        for (var i = 0; i < n; i++)
                        {
                            var l = buffer[i * _channels];
                            stereo[i * 2] = l;
                            stereo[i * 2 + 1] = _channels > 1 ? buffer[i * _channels + 1] : l;
                        }
                        if (firstUnkept) _tailHeard = stereo;
                        else
                        {
                            var at = _heard.Count / 2;
                            _heard.AddRange(stereo);
                            if (splice && _tailHeard != null) FilmSplice.Crossfade(_heard, at, _tailHeard, 2, _rate);
                        }
                    }
                    if (keep) _tailHeard = null;
                    buffer.Dispose();
                }
            }

            // The frame-locked mix: the beds at this frame's levels, then exactly one frame of samples.
            if (_audio != null)
                foreach (var bed in _audio.Beds)
                {
                    if (bed.Samples == null) continue;
                    Place(bed.At, bed.SpatialBlend, bed.MinDistance, bed.MaxDistance, bed.Level, out var gain, out var pan);
                    // An unspatialised bed sits where its own Pan puts it (each bed is a hard left and right pair), as the
                    // engine plays it through panStereo; without this the pair would fold to the centre here.
                    if (bed.SpatialBlend < 0.01f) pan = Mathf.Clamp(bed.Pan, -1f, 1f);
                    _mix.Bed(bed.Name, bed.Samples, PaperSynth.SampleRate, gain, pan);
                }
            var chunk = _mix.Render(_perFrame);
            if (!keep)
            {
                if (firstUnkept) _tailMix = chunk;
                return;
            }
            if (splice && _tailMix != null) FilmSplice.Crossfade(chunk, 0, _tailMix, 2, _rate);
            _tailMix = null;
            _kept++;
            _mixed.AddRange(chunk);
        }

        /// <summary>
        /// Stops listening, picks the better recording, masters it and writes it as a WAV file as long as the given
        /// number of film frames (a frame's sound is kept on the frame after it is written, so the last one is still
        /// pending here and is padded). Returns the path, or null if nothing was kept. Fails the test, after writing the
        /// file, when both recordings are flawed or the written soundtrack is.
        /// </summary>
        public string Finish(string path, int frames)
        {
            FolioAudio.Played -= OnPlayed;
            if (_rendering) AudioRenderer.Stop();
            var engine = _rendering;
            _rendering = false;
            if (_kept == 0) Assert.Fail("[DemoCapture] Sound: no frames were kept, so there is no soundtrack.");

            var kept = _kept * _perFrame * 2;
            var expected = Mathf.Max(frames, _kept) * _perFrame * 2;
            var heard = _heard.ToArray();
            var mixed = _mixed.ToArray();
            var heardPeak = Loudness.Peak(heard);
            // The engine's recording counts only if it is as long as the film (within 2%), not silent, and sound: a take
            // that clips, sticks at one value, drops out or sits off zero anywhere is refused (round 4's film had a
            // half-second block pinned at full scale at the chronicle cut, which the limiter then hid), and the
            // frame-locked mix, which can't do any of those, is used instead.
            var engineFlaw = !engine ? "no engine recording"
                : Mathf.Abs(heard.Length - kept) > kept * 0.02f ? $"{heard.Length / 2} samples where {kept / 2} were kept"
                : heardPeak <= 1e-3f ? "silent"
                : FilmMaster.Flaw(heard, 2, _rate);
            var mixFlaw = FilmMaster.Flaw(mixed, 2, _rate);
            var useEngine = mixFlaw != null && engineFlaw == null;
            Debug.Log($"[DemoCapture] Sound: {_kept} frames kept, {_played} one-shots mixed ({_mix.Held} held to the ceilings of " +
                      $"{FilmMix.CeilingDb:0} dB over the beds and {FilmMix.MedianCeilingDb:0} dB over the film's median so far), {_cutFrames.Count} cuts, " +
                      $"{_cuts} of them past unheard frames: those splices crossfaded over {FilmSplice.CrossfadeSeconds * 1000.0:0} ms, the sound " +
                      $"already playing faded in; at the rest the sound runs on unbroken. Engine recording {heard.Length / 2} samples " +
                      $"(peak {heardPeak:F4}, true peak {FilmMaster.TruePeak(heard, 2):F4}), frame-locked mix {mixed.Length / 2} samples " +
                      $"(peak {Loudness.Peak(mixed):F4}), expected {expected / 2}.");
            if (mixFlaw != null)
                Debug.LogWarning($"[DemoCapture] Sound: the frame-locked mix has a flaw ({mixFlaw}); " +
                                 $"{(useEngine ? "using the engine's recording, which has no ceilings or ramps at a cut" : $"the engine's recording has one too ({engineFlaw})")}.");
            var raw = useEngine ? heard : mixed;
            if (raw.Length != expected)
            {
                // Pad or trim to the film's exact length, so the soundtrack ends with the last frame.
                var exact = new float[expected];
                System.Array.Copy(raw, exact, Mathf.Min(raw.Length, expected));
                raw = exact;
            }
            var before = Loudness.Integrated(raw, 2, _rate);
            var mastered = FilmMaster.Master(raw, 2, _rate, out var after);
            // The film ends on a fade, the sound with the picture (DemoCapture fades its last frames the same way), not on
            // a hard stop mid-orbit.
            FilmFade.FadeOut(mastered, 2, _rate);
            // The ceiling on the finished mix: no tenth of a second more than MixCeiling.OverDb over the whole film's median,
            // on stereo power or on the mono fold-down, each against its own median (round 14, A2: +9.1 dB at 1:34.4; round
            // 15, A1: +6.3 dB on stereo power was still +8.2 dB on the fold-down a phone plays).
            // The story beats first, by intent (BeatLevel; round 16, A2: the stare chime, the owl, the rises and the glass
            // all stood at +6.4 to +6.8 dB, flattened to one height by the ceiling): every tenth of a second over its beat's
            // line comes down to it, the glass and the owl at the ceiling, the chimes and the rises' pops under them. Then
            // the ceiling, which is left to catch what no beat accounts for.
            var beatsFrom = MixCeiling.Worst(mastered, 2, _rate);
            var beats = BeatLevel.Hold(mastered, 2, _rate, _shots);
            var trimmedFrom = beats > 0 ? MixCeiling.Worst(mastered, 2, _rate) : beatsFrom;
            var trimmed = MixCeiling.Trim(mastered, 2, _rate);
            var final = trimmed > 0 || beats > 0 ? Loudness.Integrated(mastered, 2, _rate) : after;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Wav.Pcm16(mastered, 2, _rate));
            Debug.Log($"[DemoCapture] Sound: wrote {path} from the {(useEngine ? "engine's recording" : "frame-locked mix")}, " +
                      $"{expected / 2 / (float)_rate:F2} s, {before:F1} LUFS mastered to {after:F1} LUFS ({final:F1} LUFS once its loudest tenths were trimmed), peak {Loudness.Peak(mastered):F3}, " +
                      $"true peak {20f * Mathf.Log10(Mathf.Max(1e-6f, FilmMaster.TruePeak(mastered, 2))):F2} dBTP.");
            // The last word goes to the file as written: 16-bit steps, where a tail that never quite reaches zero in
            // floats is silence (round 5's half-second hole hid there), and every flaw is listed, not just the first.
            var left = FilmMaster.Flaw(FilmMaster.Quantise16(mastered), 2, _rate);
            if (left != null) Debug.LogWarning($"[DemoCapture] Sound: the written soundtrack has a flaw ({left}).");
            var beatOrder = ReportBeats(mastered, beats, beatsFrom);
            var loudestOver = ReportLoudness(mastered, trimmed, trimmedFrom);
            var clicks = ReportSplices(mastered);
            if (!useEngine && mixFlaw != null)
                Assert.Fail($"[DemoCapture] Sound: no sound recording to use. The engine's: {engineFlaw}. The frame-locked mix: {mixFlaw}. " +
                            $"The flawed soundtrack was written to {path} to listen to.");
            if (left != null) Assert.Fail($"[DemoCapture] Sound: the written soundtrack {path} has a flaw: {left}.");
            if (double.IsNegativeInfinity(after)) Assert.Fail($"[DemoCapture] Sound: the written soundtrack {path} is silent.");
            if (loudestOver.db > MixCeiling.GateDb)
                Assert.Fail($"[DemoCapture] Sound: a tenth of a second of {path} stands {loudestOver.db:+0.0} dB over the film's median " +
                            $"{MeterName(loudestOver.meter)} at {Clock(loudestOver.frame)}, over the gate of +{MixCeiling.GateDb:0.0} dB.");
            if (clicks.Count > 0)
                Assert.Fail($"[DemoCapture] Sound: {clicks.Count} cuts click in {path}: " +
                            string.Join("; ", clicks.ConvertAll(c => $"frame {c.frame / _perFrame} ({Clock(c.frame)}): {c.why}")) + ".");
            if (beatOrder != null) Assert.Fail($"[DemoCapture] Sound: {beatOrder}");
            return path;
        }

        /// <summary>
        /// The film's loudness report, on stereo power and on the mono fold-down: each meter's median tenth of a second, what
        /// the ceiling trimmed, and its loudest tenths left, each with the one-shots sounding in it by name; then the bridge's
        /// plank knocks on their own (round 14, A3). Returns the loudest tenth on either meter, for the gate.
        /// </summary>
        private (double db, int frame, MixCeiling.Meter meter) ReportLoudness(float[] mastered, int trimmed,
                                                                             (double db, int frame, MixCeiling.Meter meter) before)
        {
            var median = MixCeiling.Median(mastered, 2, _rate);
            var was = before.db > 0.0 ? $"{before.db:+0.0} dB {MeterName(before.meter)} at {Clock(before.frame)}" : "nothing";
            Debug.Log($"[DemoCapture] Sound: loudness: the loudest was {was}; {trimmed} windows over +{MixCeiling.OverDb:0} dB " +
                      $"on either meter trimmed back under it on both (gate +{MixCeiling.GateDb:0.0} dB on both).");
            foreach (var meter in new[] { MixCeiling.Meter.Stereo, MixCeiling.Meter.Mono })
            {
                var m = MixCeiling.Median(mastered, 2, _rate, meter);
                var loudest = MixCeiling.Loudest(mastered, 2, _rate, m, meter, 6);
                var parts = loudest.ConvertAll(w => $"{w.db:+0.0} dB at {Clock(w.frame)} ({Sounding(w.frame, w.frame + Tenth)})");
                Debug.Log($"[DemoCapture] Sound: loudness {MeterName(meter)}: the median tenth of a second is " +
                          $"{20.0 * System.Math.Log10(System.Math.Max(m, 1e-9)):F1} dBFS. Loudest now: " +
                          $"{(parts.Count > 0 ? string.Join(", ", parts) : "none")}.");
            }
            ReportNamed(mastered, median, "Plank", $"the bridge's plank knocks (gain {FolioAudio.PlankGain:0.000}, held " +
                                                   $"{FolioAudio.PlankUnderDb:0} dB under the film's ceilings)");
            return MixCeiling.Worst(mastered, 2, _rate);
        }

        /// <summary>
        /// The beats' report (BeatLevel): how many tenths of a second came down to their beat's line, and the loudest tenth
        /// on the mono fold-down (what a phone plays, and what the judges measure) among the top beats (the glass, the owl)
        /// and among those set under them (the chimes, the rises' writing, folds and pops), with the gap between. Returns
        /// why the film fails when the chimes and pops stand within BeatGapDb of the top beats (round 17's judges: the order
        /// only warned, and the glass came in under the sun chime), else null.
        /// </summary>
        private string ReportBeats(float[] mastered, int held, (double db, int frame, MixCeiling.Meter meter) before)
        {
            var median = MixCeiling.Median(mastered, 2, _rate, MixCeiling.Meter.Mono);
            var top = LoudestOf(mastered, median, n => BeatLevel.Under(n) == BeatLevel.TopDb);
            // Round 18 (the film of 7e6ea11): the chimes' loudest tenth was a bird at 0:47.8, ringing out with the rainbow at
            // the rainbow's level. The mix now ducks a lesser beat under a more important one sounding with it (FilmMix.Play's
            // line). Round 19 (the film of 5c5b14a) ducked the sun chime there, and the tenth still measured +5.8 dB: the
            // rainbow's own shimmer, a step under the top by design, not the chime. So the chimes are measured where they are
            // the most important beat sounding (BeatLevel.WindowUnder), and a tenth they share with the rainbow counts as the
            // rainbow's; how loud they are with it is logged beside.
            var under = LoudestOf(mastered, median, n => BeatLevel.Under(n) == BeatLevel.ChimeDb, BeatLevel.ChimeDb);
            var shared = LoudestOf(mastered, median, n => BeatLevel.Under(n) == BeatLevel.ChimeDb);
            var was = before.db > 0.0 ? $"{before.db:+0.0} dB {MeterName(before.meter)} at {Clock(before.frame)}" : "nothing";
            Debug.Log($"[DemoCapture] Sound: beats by intent: the loudest before was {was}; {held} windows over their beat's line " +
                      $"lowered to it (the glass and the owl at +{MixCeiling.OverDb - BeatLevel.TopDb:0} dB, the rainbow " +
                      $"{BeatLevel.StepDb:0.0} dB under, the chimes and the rises' pops {BeatLevel.ChimeDb:0.0} dB under); {_mix.Ducked} sounds ducked under a more important beat sounding with them. On the mono fold-down: " +
                      $"the top beats' loudest tenth {Over(top)}; the chimes' and pops' {Over(under)}" +
                      $"{(top.count > 0 && under.count > 0 ? $"; {top.db - under.db:0.0} dB between" : "")}" +
                      $"{(shared.count > 0 && shared.db > under.db + 0.05 ? $"; with the tenths they share with a bigger beat, {Over(shared)}" : "")}.");
            // Each top beat on its own (round 17, A1: the log said "the glass and the owl at +7 dB" while the glass, measured
            // alone, came in at +3.4, under the sun chime: the loudest of the two was the owl's).
            var glass = LoudestOf(mastered, median, n => n == "Glass");
            var owl = LoudestOf(mastered, median, n => n == "Owl");
            Debug.Log($"[DemoCapture] Sound: beats by intent, each top beat alone on the mono fold-down: the glass {Over(glass)}; the owl {Over(owl)}" +
                      $"{(under.count > 0 ? $"; the chimes and pops at most {under.db:+0.0} dB" : "")}.");
            foreach (var beat in new[] { ("glass", glass), ("owl", owl) })
                if (beat.Item2.count > 0 && under.count > 0 && beat.Item2.db < under.db)
                    Debug.LogWarning($"[DemoCapture] Sound: beats by intent: the {beat.Item1} ({Over(beat.Item2)}) comes in under the chimes and pops " +
                                     $"({Over(under)}), though it is one of the beats the mix sets on top.");
            if (top.count > 0 && under.count > 0 && top.db - under.db < BeatGapDb)
            {
                var why = $"beats by intent: the chimes and pops ({Over(under)}) stand within {BeatGapDb:0.0} dB of the glass and the owl " +
                          $"({Over(top)}); the film's big moments don't stand above them";
                Debug.LogWarning($"[DemoCapture] Sound: {why}.");
                return why;
            }
            return null;
        }

        /// <summary>How far under the top beats the chimes and pops should be heard at least (dB), for ReportBeats' warning.</summary>
        private const double BeatGapDb = 1.5;

        private string Over((double db, int frame, int count, string name) w) =>
            w.count == 0 ? "none played" : $"{w.db:+0.0} dB at {Clock(w.frame)} ({w.name}, of {w.count})";

        /// <summary>
        /// The loudest tenth of a second, on the mono fold-down against <paramref name="median"/>, in which one of the named
        /// one-shots sounds, each measured over its own span: (dB, first frame, how many played, the one it was). With
        /// <paramref name="onTop"/>, only tenths whose most important beat (BeatLevel.WindowUnder) sits on that line count.
        /// </summary>
        private (double db, int frame, int count, string name) LoudestOf(float[] mastered, double median, System.Func<string, bool> which,
                                                                         double? onTop = null)
        {
            var best = (db: double.NegativeInfinity, frame: 0, count: 0, name: "");
            var frames = mastered.Length / 2;
            foreach (var (start, length, name) in _shots)
            {
                if (!which(name)) continue;
                best.count++;
                var from = Mathf.Clamp(start, 0, frames);
                var to = Mathf.Clamp(start + Mathf.Max(length, Tenth), from, frames);
                if (to - from < Tenth) continue;
                var span = new float[(to - from) * 2];
                System.Array.Copy(mastered, from * 2, span, 0, span.Length);
                var loudest = MixCeiling.Loudest(span, 2, _rate, median, MixCeiling.Meter.Mono, onTop.HasValue ? 64 : 1, 0.05);
                foreach (var w in loudest)
                {
                    var at = from + w.frame;
                    if (onTop.HasValue && System.Math.Abs(BeatLevel.WindowUnder(_shots, at, at + Tenth) - onTop.Value) > 1e-6) continue;
                    if (w.db > best.db) best = (w.db, at, best.count, name);
                    break; // sorted loudest first
                }
            }
            if (double.IsNegativeInfinity(best.db)) best.db = 0.0;
            return best;
        }

        private static string MeterName(MixCeiling.Meter meter) =>
            meter == MixCeiling.Meter.Mono ? "on the mono fold-down" : "on stereo power";

        /// <summary>The loudest tenth of a second in which a named one-shot sounds, in its own line of the loudness report.</summary>
        private void ReportNamed(float[] mastered, double median, string name, string what)
        {
            int from = int.MaxValue, to = -1, count = 0;
            foreach (var (start, length, n) in _shots)
            {
                if (n != name) continue;
                count++;
                from = Mathf.Min(from, Mathf.Max(0, start - Tenth + 1));
                to = Mathf.Max(to, start + length);
            }
            if (count == 0)
            {
                Debug.Log($"[DemoCapture] Sound: loudness: {what}: none played.");
                return;
            }
            var frames = mastered.Length / 2;
            from = Mathf.Clamp(from, 0, frames);
            to = Mathf.Clamp(to, from, frames);
            var span = new float[(to - from) * 2];
            System.Array.Copy(mastered, from * 2, span, 0, span.Length);
            var top = MixCeiling.Loudest(span, 2, _rate, median, 1);
            Debug.Log($"[DemoCapture] Sound: loudness: {what}: {count} played from {Clock(from)} to {Clock(to)}; " +
                      $"{(top.Count > 0 ? $"the loudest tenth of a second among them {top[0].db:+0.0} dB over the median at {Clock(from + top[0].frame)}" : "too short to measure")}.");
        }

        /// <summary>The one-shots sounding between two sample frames, by name, most first: "Plank x2, Tick".</summary>
        private string Sounding(int from, int to)
        {
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (var (start, length, name) in _shots)
            {
                if (start >= to || start + length <= from) continue;
                if (!counts.ContainsKey(name)) { counts[name] = 0; order.Add(name); }
                counts[name]++;
            }
            if (order.Count == 0) return "the beds alone";
            order.Sort((a, b) => counts[b].CompareTo(counts[a]));
            return string.Join(", ", order.ConvertAll(n => counts[n] > 1 ? $"{n} x{counts[n]}" : n));
        }

        /// <summary>
        /// The splice check: the step on every cut's sample against the largest in the 50 ms before it (FilmSplice.Click).
        /// Logs each cut that clicks, and the worst cut either way. Returns the clicks, in sample frames.
        /// </summary>
        private List<(int frame, string why)> ReportSplices(float[] mastered)
        {
            var cuts = _cutFrames.ConvertAll(f => f * _perFrame);
            var clicks = FilmSplice.Clicks(mastered, 2, _rate, cuts);
            double worst = 0.0;
            var worstAt = -1;
            foreach (var cut in cuts)
            {
                var (step, before) = FilmSplice.StepAt(mastered, 2, cut, _rate);
                var ratio = step <= FilmSplice.QuietStep ? 0.0 : step / System.Math.Max(before, 1e-6);
                if (ratio > worst) { worst = ratio; worstAt = cut; }
            }
            foreach (var (frame, why) in clicks)
                Debug.LogWarning($"[DemoCapture] Sound: the cut at frame {frame / _perFrame} ({Clock(frame)}) clicks: {why}.");
            Debug.Log($"[DemoCapture] Sound: splices: {cuts.Count} cuts checked, {clicks.Count} click (a step over " +
                      $"{FilmSplice.MostStepRatio:0} times the largest in the {FilmSplice.BeforeSeconds * 1000.0:0} ms before); " +
                      $"{(worstAt >= 0 ? $"the sharpest, at frame {worstAt / _perFrame} ({Clock(worstAt)}), steps {worst:F1} times" : "none steps over " + FilmSplice.QuietStep.ToString("0.00"))}.");
            return clicks;
        }

        private int Tenth => Mathf.Max(1, Mathf.RoundToInt((float)MixCeiling.WindowSeconds * _rate));

        /// <summary>A sample frame as the film's clock, m:ss.s.</summary>
        private string Clock(int frame)
        {
            var seconds = frame / (double)_rate;
            var minutes = (int)(seconds / 60.0);
            return $"{minutes}:{seconds - minutes * 60.0:00.0}";
        }

        /// <summary>How loud and how far left or right a source is from this listener, as the engine would place it.</summary>
        private void Place(Vector3 at, float blend, float minDistance, float maxDistance, float level, out float gain, out float pan)
        {
            var to = at - transform.position;
            var distance = to.magnitude;
            gain = level * FilmMix.Rolloff(distance, minDistance, maxDistance, blend);
            pan = distance > 1e-4f ? Vector3.Dot(to / distance, transform.right) * Mathf.Clamp01(blend) : 0f;
        }

        private static int Channels(AudioSpeakerMode mode)
        {
            switch (mode)
            {
                case AudioSpeakerMode.Mono: return 1;
                case AudioSpeakerMode.Quad: return 4;
                case AudioSpeakerMode.Surround: return 5;
                case AudioSpeakerMode.Mode5point1: return 6;
                case AudioSpeakerMode.Mode7point1: return 8;
                default: return 2; // stereo, and Prologic, which is stereo too
            }
        }
    }
}
