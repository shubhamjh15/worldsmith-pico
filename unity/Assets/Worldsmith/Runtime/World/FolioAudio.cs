using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Audio;
using Worldsmith.Core.Flow;

namespace Worldsmith.World
{
    /// <summary>
    /// Spatial paper sounds, all made by PaperSynth at start-up (no audio files). The creation timeline
    /// says when each sound happens, so the scratch, the folds, a pop at every building, the villagers
    /// standing and the closing chime land on the same frames in every take. Each pop comes from the
    /// building it belongs to, so in the headset you hear the village unfold around the book.
    /// A few sounds PaperSynth doesn't make are synthesised here the same way: a page turning (PageTurn),
    /// a soft wooden tick for hover and presses (Tick), a breathy whisper (Whisper), and a quiet
    /// paper-and-air ambience that breathes under a living world and falls silent when the page is blank.
    /// With the comfort setting on, the creation moment plays in about a second, so its many building pops
    /// are left out and only the folds and the closing chime sound.
    /// </summary>
    public sealed class FolioAudio : MonoBehaviour
    {
        public WorldDirector director;
        [Range(0f, 1f)] public float volume = 0.7f;
        [Tooltip("Metres at which a sound is at full volume; the island is small, so keep this close.")]
        public float minDistance = 0.15f;
        public int voices = 12;
        [Tooltip("Ambience level while a world is alive (0 turns it off).")]
        [Range(0f, 0.5f)] public float ambience = 0.12f;

        private readonly Dictionary<PaperSound, AudioClip[]> _clips = new Dictionary<PaperSound, AudioClip[]>();
        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private AudioSource _rain;
        private AudioSource _ambience;
        private AudioClip[] _pageTurn;
        private AudioClip[] _tick;
        private AudioClip[] _whisper;
        private float _rainUntil;
        private CreationSequence _seq;
        private float _lastT = -1f;
        private int _next;

        private void Awake()
        {
            // Two or three takes of each one-shot so repeats don't sound mechanical.
            Make(PaperSound.Scratch, 3);
            Make(PaperSound.Fold, 3);
            Make(PaperSound.Pop, 3);
            Make(PaperSound.Chime, 1);
            Make(PaperSound.Rain, 1);

            for (int i = 0; i < voices; i++) _pool.Add(NewSource($"Voice {i}"));
            _rain = NewSource("Rain");
            _rain.clip = _clips[PaperSound.Rain][0];
            _rain.loop = true;
            _rain.volume = 0f;

            _pageTurn = new[] { Clip("Page turn 1", PageTurnSamples(1)), Clip("Page turn 2", PageTurnSamples(2)) };
            _tick = new[] { Clip("Tick 1", TickSamples(1)), Clip("Tick 2", TickSamples(2)) };
            _whisper = new[] { Clip("Whisper 1", WhisperSamples(1)), Clip("Whisper 2", WhisperSamples(2)) };
            _ambience = NewSource("Ambience");
            _ambience.clip = Clip("Ambience", AmbienceSamples());
            _ambience.loop = true;
            _ambience.volume = 0f;
            _ambience.spatialBlend = 0.5f; // around the book, but never a point you can walk away from
        }

        private void OnEnable()
        {
            if (director != null) director.CreationProgress += OnCreation;
        }

        private void OnDisable()
        {
            if (director != null) director.CreationProgress -= OnCreation;
        }

        private void OnCreation(CreationSequence seq, float t)
        {
            if (!ReferenceEquals(seq, _seq)) { _seq = seq; _lastT = -1f; }
            foreach (var cue in seq.CuesBetween(_lastT, t)) Play(cue);
            _lastT = t;
        }

        private void Play(CreationCue cue)
        {
            var island = director != null ? director.island : null;
            var centre = island != null ? island.transform.position : transform.position;
            switch (cue.Kind)
            {
                case CueKind.Write: PlayAt(PaperSound.Scratch, centre, 0.5f, 1.1f); break;
                case CueKind.Bleed: PlayAt(PaperSound.Scratch, centre, 0.35f, 0.7f); break;
                case CueKind.Fold: PlayAt(PaperSound.Fold, centre, 0.8f, 0.9f + 0.1f * cue.Index); break;
                case CueKind.Pop:
                {
                    if (Comfort.Enabled) break; // a second of creation would be a burst of pops
                    var at = island != null ? island.FindStructure(cue.StructureId) : null;
                    PlayAt(PaperSound.Pop, at != null ? at.position : centre, 0.9f, 0.9f + 0.04f * (cue.Index % 6));
                    break;
                }
                case CueKind.Stand:
                {
                    if (Comfort.Enabled) break;
                    var views = director != null ? director.Villagers : null;
                    var view = views != null && cue.Index < views.Count ? views[cue.Index] : null;
                    PlayAt(PaperSound.Pop, view != null ? view.transform.position : centre, 0.45f, 1.6f + 0.05f * (cue.Index % 4));
                    break;
                }
                case CueKind.Wave: PlayAt(PaperSound.Chime, centre, 0.6f, 1f); break;
            }
        }

        /// <summary>A soft quill scratch, e.g. when a card is picked.</summary>
        public void Scratch(Vector3 at) => PlayAt(PaperSound.Scratch, at, 0.45f, Random.Range(0.95f, 1.15f));

        /// <summary>Rain on paper for as long as the weather lasts, fading in and out.</summary>
        public void Rain(Vector3 at, float seconds)
        {
            _rain.transform.position = at;
            _rainUntil = Time.time + seconds;
            if (!_rain.isPlaying) _rain.Play();
        }

        /// <summary>The chime, quieter and higher, for sunlight.</summary>
        public void Sun(Vector3 at) => PlayAt(PaperSound.Chime, at, 0.35f, 1.5f);

        /// <summary>A page turning: a paper rustle that rises and settles with a soft flap. For new worlds and chronicle pages.</summary>
        public void PageTurn(Vector3 at) => PlayClip(_pageTurn, at, 0.7f, Random.Range(0.94f, 1.06f));

        /// <summary>A soft wooden tick, for a hover arriving on something (quiet) or a pinch landing (gain about 0.6).</summary>
        public void Tick(Vector3 at, float gain = 0.35f) => PlayClip(_tick, at, gain, Random.Range(0.96f, 1.08f));

        /// <summary>A villager noticed the giant: a small, high, soft chime from where they stand.</summary>
        public void Notice(Vector3 at) => PlayAt(PaperSound.Chime, at, 0.28f, Random.Range(1.85f, 2f));

        /// <summary>A long look became a stare the village will remember: the chime, a little lower and fuller.</summary>
        public void Stare(Vector3 at) => PlayAt(PaperSound.Chime, at, 0.4f, 1.5f);

        /// <summary>A breathy whisper, for a pinch on a villager as the whisper cards open.</summary>
        public void Whisper(Vector3 at) => PlayClip(_whisper, at, 0.55f, Random.Range(0.95f, 1.08f));

        /// <summary>A picked whisper card reaching the villager: a soft, high paper puff.</summary>
        public void Puff(Vector3 at) => PlayAt(PaperSound.Pop, at, 0.5f, Random.Range(1.45f, 1.6f));

        /// <summary>A gift set down: a paper fold, then a quiet chime as it lands.</summary>
        public void Gift(Vector3 at)
        {
            PlayAt(PaperSound.Fold, at, 0.55f, 1.25f);
            PlayAt(PaperSound.Chime, at, 0.22f, 1.26f);
        }

        /// <summary>The pointer arriving on something it can act on: the tick, very quiet.</summary>
        public void Hover(Vector3 at) => PlayClip(_tick, at, 0.16f, Random.Range(1.1f, 1.2f));

        private void Update()
        {
            if (_ambience != null)
            {
                // The ambience breathes only while a world is alive, fading slowly in and out.
                var alive = director != null && director.Simulation != null;
                var level = alive ? volume * ambience : 0f;
                _ambience.volume = Mathf.MoveTowards(_ambience.volume, level, Time.deltaTime * 0.08f);
                if (_ambience.volume > 0f && !_ambience.isPlaying) _ambience.Play();
                else if (_ambience.volume <= 0f && _ambience.isPlaying) _ambience.Stop();
            }
            if (_rain == null) return;
            var target = Time.time < _rainUntil ? volume * 0.6f : 0f;
            _rain.volume = Mathf.MoveTowards(_rain.volume, target, Time.deltaTime * 0.6f);
            if (_rain.volume <= 0f && _rain.isPlaying && target <= 0f) _rain.Stop();
        }

        private void PlayAt(PaperSound sound, Vector3 at, float gain, float pitch)
        {
            if (!_clips.TryGetValue(sound, out var takes) || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            source.PlayOneShot(takes[Random.Range(0, takes.Length)], gain * volume);
        }

        private void PlayClip(AudioClip[] takes, Vector3 at, float gain, float pitch)
        {
            if (takes == null || takes.Length == 0 || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            source.PlayOneShot(takes[Random.Range(0, takes.Length)], gain * volume);
        }

        private static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, PaperSynth.SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // ---- sounds made here --------------------------------------------------------------------

        /// <summary>
        /// A page turning, 0.5 s: band-limited noise (paper) that swells and fades, with grainy crackle
        /// as the sheet bends, and a low soft flap as it lands.
        /// </summary>
        private static float[] PageTurnSamples(int seed)
        {
            var rate = PaperSynth.SampleRate;
            var n = (int)(0.5f * rate);
            var s = new float[n];
            var rng = new System.Random(seed * 104729 + 17);
            float hpState = 0f, hpPrev = 0f, lp = 0f;
            var hpA = Mathf.Exp(-2f * Mathf.PI * 600f / rate);   // high-pass around 600 Hz
            var lpA = 1f - Mathf.Exp(-2f * Mathf.PI * 5200f / rate); // low-pass around 5 kHz
            var landAt = 0.78f;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // One-pole high-pass then low-pass: a soft band of noise, no hiss, no rumble.
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                lp += lpA * (hpState - lp);
                var swell = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.9f)), 1.6f);
                var crackle = rng.NextDouble() < 0.04 ? 1.8f : 1f;
                var rustle = lp * swell * crackle;
                // The flap: a short low thump where the page lands.
                var since = (t - landAt) * 0.5f;
                var flap = since > 0f ? Mathf.Sin(2f * Mathf.PI * 110f * since) * Mathf.Exp(-since / 0.03f) * 0.5f : 0f;
                s[i] = rustle + flap;
            }
            Fade(s, rate, 0.004f, 0.03f);
            Normalize(s, 0.6f);
            return s;
        }

        /// <summary>A soft wooden tick, 70 ms: two quickly damped resonances and a tiny click of noise at the start.</summary>
        private static float[] TickSamples(int seed)
        {
            var rate = PaperSynth.SampleRate;
            var n = (int)(0.07f * rate);
            var s = new float[n];
            var rng = new System.Random(seed * 7907 + 3);
            var f1 = 1750f + 60f * seed;
            var f2 = 2900f + 90f * seed;
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / rate;
                var body = Mathf.Sin(2f * Mathf.PI * f1 * t) * Mathf.Exp(-t / 0.009f)
                         + 0.45f * Mathf.Sin(2f * Mathf.PI * f2 * t) * Mathf.Exp(-t / 0.005f);
                var click = t < 0.0015f ? (float)(rng.NextDouble() * 2.0 - 1.0) * (1f - t / 0.0015f) * 0.6f : 0f;
                s[i] = body + click;
            }
            Fade(s, rate, 0.0005f, 0.01f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// A whisper, 0.4 s: noise band-passed around 2 to 5 kHz (breath, no voice) under two soft swells,
        /// like a short word said under the breath.
        /// </summary>
        private static float[] WhisperSamples(int seed)
        {
            var rate = PaperSynth.SampleRate;
            var n = (int)(0.4f * rate);
            var s = new float[n];
            var rng = new System.Random(seed * 3571 + 11);
            float hpState = 0f, hpPrev = 0f, lp = 0f;
            var hpA = Mathf.Exp(-2f * Mathf.PI * 1900f / rate);
            var lpA = 1f - Mathf.Exp(-2f * Mathf.PI * (4600f + 300f * seed) / rate);
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / n;
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                lp += lpA * (hpState - lp);
                // Two syllables: a longer one, then a shorter, quieter one.
                var a = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.55f));
                var b = t > 0.5f ? 0.6f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.5f) / 0.45f)) : 0f;
                s[i] = lp * (a * a + b * b);
            }
            Fade(s, rate, 0.01f, 0.04f);
            Normalize(s, 0.45f);
            return s;
        }

        /// <summary>
        /// Eight seconds of quiet room air with a paper hush: low-passed brown noise under a slow swell.
        /// The end is crossfaded into the start, and the swell has whole cycles, so the loop has no seam.
        /// </summary>
        private static float[] AmbienceSamples()
        {
            var rate = PaperSynth.SampleRate;
            var n = 8 * rate;
            var overlap = rate / 2;
            var raw = new float[n + overlap];
            var rng = new System.Random(4241);
            float brown = 0f, lp = 0f, air = 0f;
            var lpA = 1f - Mathf.Exp(-2f * Mathf.PI * 900f / rate);
            var airA = 1f - Mathf.Exp(-2f * Mathf.PI * 3000f / rate);
            for (var i = 0; i < raw.Length; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = brown * 0.996f + white * 0.06f; // leaky integrator: brown noise that never drifts off
                lp += lpA * (brown - lp);
                air += airA * (white - air);
                raw[i] = lp + air * 0.04f;
            }
            var s = new float[n];
            for (var i = 0; i < n; i++)
            {
                var v = raw[i];
                if (i < overlap)
                {
                    // The tail past the loop point fades in over the head, so the end meets the start.
                    var k = (float)i / overlap;
                    v = v * k + raw[n + i] * (1f - k);
                }
                var phase = 2f * Mathf.PI * i / n;
                var swell = 0.8f + 0.12f * Mathf.Sin(phase * 2f) + 0.08f * Mathf.Sin(phase * 3f + 1.3f);
                s[i] = v * swell;
            }
            Normalize(s, 0.5f);
            return s;
        }

        private static void Fade(float[] s, int rate, float attackSeconds, float releaseSeconds)
        {
            var a = Mathf.Max(1, (int)(attackSeconds * rate));
            var r = Mathf.Max(1, (int)(releaseSeconds * rate));
            for (var i = 0; i < s.Length && i < a; i++) s[i] *= (float)i / a;
            for (var i = 0; i < r && i < s.Length; i++) s[s.Length - 1 - i] *= (float)i / r;
        }

        private static void Normalize(float[] s, float peak)
        {
            var max = 0f;
            for (var i = 0; i < s.Length; i++) max = Mathf.Max(max, Mathf.Abs(s[i]));
            if (max < 1e-6f) return;
            var k = peak / max;
            for (var i = 0; i < s.Length; i++) s[i] *= k;
        }

        private void Make(PaperSound sound, int takes)
        {
            var clips = new AudioClip[takes];
            for (int i = 0; i < takes; i++)
            {
                var samples = PaperSynth.Make(sound, i + 1);
                var clip = AudioClip.Create($"{sound} {i + 1}", samples.Length, 1, PaperSynth.SampleRate, false);
                clip.SetData(samples, 0);
                clips[i] = clip;
            }
            _clips[sound] = clips;
        }

        private AudioSource NewSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDistance;
            s.maxDistance = 6f;
            s.dopplerLevel = 0f;
            return s;
        }
    }
}
