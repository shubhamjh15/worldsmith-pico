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
    ///   after unkept ones (a moment cut into past its lead-in) ramps whatever is already sounding back in (FilmMix.Cut).
    /// At the end the mix is used if it is free of flaws (a clip, a stuck value, a dropout or an offset: FilmMaster.Flaw),
    /// otherwise the engine's recording if that came out whole, not silent and free of flaws. Round 13's film used the
    /// engine's recording, which has neither the ceilings nor the ramps at a cut: its rises stood +9.2 dB over the median
    /// and the third world's still came in with a 0.31 step (A1, A2). Either way DC is taken out, it is faded in and
    /// out over 30 ms, brought to about -16 LUFS with a gentle true-peak limiter at -3 dBTP (FilmMaster), faded out over
    /// the film's last FilmFade.FadeOutSeconds with the picture, and written as 16-bit WAV beside the frames. Bad sound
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
            _mix.Play(h.Samples, h.Rate, gain, h.Pitch, pan);
            _played++;
        }

        private void LateUpdate()
        {
            if (_mix == null) return;
            var keep = Keep;
            Keep = false;
            // The first frame kept after unkept ones (a moment cut into, its lead-in run unfilmed): what is already
            // sounding ramps in over FilmMix.CutFadeSeconds rather than starting mid-sound.
            if (keep && _gap)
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
                    if (AudioRenderer.Render(buffer) && keep)
                        for (var i = 0; i < n; i++)
                        {
                            var l = buffer[i * _channels];
                            _heard.Add(l);
                            _heard.Add(_channels > 1 ? buffer[i * _channels + 1] : l);
                        }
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
            if (!keep) return;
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
                      $"{FilmMix.CeilingDb:0} dB over the beds and {FilmMix.MedianCeilingDb:0} dB over the film's median so far), {_cuts} cuts past unheard frames " +
                      $"faded in. Engine recording {heard.Length / 2} samples " +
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
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Wav.Pcm16(mastered, 2, _rate));
            Debug.Log($"[DemoCapture] Sound: wrote {path} from the {(useEngine ? "engine's recording" : "frame-locked mix")}, " +
                      $"{expected / 2 / (float)_rate:F2} s, {before:F1} LUFS mastered to {after:F1} LUFS, peak {Loudness.Peak(mastered):F3}, " +
                      $"true peak {20f * Mathf.Log10(Mathf.Max(1e-6f, FilmMaster.TruePeak(mastered, 2))):F2} dBTP.");
            // The last word goes to the file as written: 16-bit steps, where a tail that never quite reaches zero in
            // floats is silence (round 5's half-second hole hid there), and every flaw is listed, not just the first.
            var left = FilmMaster.Flaw(FilmMaster.Quantise16(mastered), 2, _rate);
            if (left != null) Debug.LogWarning($"[DemoCapture] Sound: the written soundtrack has a flaw ({left}).");
            if (!useEngine && mixFlaw != null)
                Assert.Fail($"[DemoCapture] Sound: no sound recording to use. The engine's: {engineFlaw}. The frame-locked mix: {mixFlaw}. " +
                            $"The flawed soundtrack was written to {path} to listen to.");
            if (left != null) Assert.Fail($"[DemoCapture] Sound: the written soundtrack {path} has a flaw: {left}.");
            if (double.IsNegativeInfinity(after)) Assert.Fail($"[DemoCapture] Sound: the written soundtrack {path} is silent.");
            return path;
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
