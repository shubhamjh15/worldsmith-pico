using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Audio;
using Worldsmith.Core.Design;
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
    /// A living island also has its own quiet life, all synthesised too: the sea washing round a coast (or wind
    /// over sand and ice), a few small birds by day, crickets once it is dark, and a rising shimmer when a rainbow
    /// inks in. Every sound is also announced (Played, Beds) with its samples, so the filmed demo can mix its
    /// soundtrack frame by frame without the audio device.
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

        /// <summary>
        /// One-shots (chimes, pops, folds, whispers) sit this far under where they were first set, and the beds a
        /// little over (BedLift): 8 dB closer together, so a chime lifts out of the sea and the paper hush instead of
        /// jumping 20 LU over it.
        /// </summary>
        public const float OneShotTrim = 0.5f;   // -6 dB
        public const float BedLift = 1.26f;      // +2 dB
        /// <summary>Beds lose everything under this (Hz): brown noise's sub-bass is rumble on headphones, not air.</summary>
        public const float BedHighPass = 80f;

        /// <summary>A one-shot as it was played: its samples, where, how loud and how fast, and how it rolls off.</summary>
        public struct Heard
        {
            public float[] Samples;
            public int Rate;
            public Vector3 At;
            public float Gain;
            public float Pitch;
            public float SpatialBlend;
            public float MinDistance;
            public float MaxDistance;
        }

        /// <summary>
        /// A looping bed (rain, ambience, shore, crickets): its samples and the level this script set this frame,
        /// read from here rather than the AudioSource, so it is known even where the audio device is not.
        /// </summary>
        public sealed class Bed
        {
            public string Name;
            public float[] Samples;
            public AudioSource Source;
            public float Level;
            public Vector3 At => Source != null ? Source.transform.position : Vector3.zero;
            public float SpatialBlend => Source != null ? Source.spatialBlend : 0f;
            public float MinDistance => Source != null ? Source.minDistance : 1f;
            public float MaxDistance => Source != null ? Source.maxDistance : 500f;
        }

        /// <summary>Every one-shot any FolioAudio plays, as it starts. The filmed demo mixes its soundtrack from these.</summary>
        public static event System.Action<Heard> Played;

        /// <summary>The looping beds, with their current levels.</summary>
        public IReadOnlyList<Bed> Beds => _beds;

        /// <summary>
        /// The atlas is open (any page but the closed cover): a faint paper hush plays under it even before a world
        /// lives, so the first moments are not dead silent.
        /// </summary>
        public bool BookOpen { get; set; }

        private readonly Dictionary<PaperSound, AudioClip[]> _clips = new Dictionary<PaperSound, AudioClip[]>();
        private readonly Dictionary<AudioClip, float[]> _samples = new Dictionary<AudioClip, float[]>();
        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private readonly List<Bed> _beds = new List<Bed>();
        private AudioSource _rain;
        private Bed _rainBed, _ambienceBed, _seaBed, _windBed, _cricketBed;
        private AudioClip[] _pageTurn;
        private AudioClip[] _tick;
        private AudioClip[] _whisper;
        private AudioClip[] _bird;
        private AudioClip[] _shimmer;
        private float _rainUntil;
        private float _nextBird = -1f;
        private static readonly int NightId = Shader.PropertyToID("_WorldsmithNight");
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
            // The rain is a bed: no rumble under it either.
            var rainClip = _clips[PaperSound.Rain][0];
            if (_samples.TryGetValue(rainClip, out var rainSamples))
            {
                HighPassLoop(rainSamples, PaperSynth.SampleRate, BedHighPass);
                rainClip.SetData(rainSamples, 0);
            }

            for (int i = 0; i < voices; i++) _pool.Add(NewSource($"Voice {i}"));
            _rainBed = NewBed("Rain", _clips[PaperSound.Rain][0], 1f);
            _rain = _rainBed.Source;

            _pageTurn = new[] { Clip("Page turn 1", PageTurnSamples(1)), Clip("Page turn 2", PageTurnSamples(2)) };
            _tick = new[] { Clip("Tick 1", TickSamples(1)), Clip("Tick 2", TickSamples(2)) };
            _whisper = new[] { Clip("Whisper 1", WhisperSamples(1)), Clip("Whisper 2", WhisperSamples(2)) };
            _bird = new[] { Clip("Bird 1", BirdSamples(1)), Clip("Bird 2", BirdSamples(2)), Clip("Bird 3", BirdSamples(3)) };
            _shimmer = new[] { Clip("Rainbow", ShimmerSamples()) };
            // Around the book, but never a point you can walk away from.
            _ambienceBed = NewBed("Ambience", Clip("Ambience", AmbienceSamples()), 0.5f);
            _seaBed = NewBed("Sea", Clip("Sea", ShoreSamples(sea: true)), 0.6f);
            _windBed = NewBed("Wind", Clip("Wind", ShoreSamples(sea: false)), 0.5f);
            _cricketBed = NewBed("Crickets", Clip("Crickets", CricketSamples()), 0.7f);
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

        /// <summary>A rainbow inking in over the island: a soft, rising shimmer of four bell notes.</summary>
        public void Rainbow(Vector3 at) => PlayClip(_shimmer, at, 0.34f, 1f);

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
            var dt = Time.deltaTime;
            var alive = director != null && director.Simulation != null;
            var raining = Time.time < _rainUntil;
            var night = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));

            // The ambience breathes while a world is alive, fading slowly in and out; under the open atlas it is a
            // fainter paper hush, and it falls silent when the book is shut.
            var level = alive ? volume * ambience : BookOpen ? volume * ambience * 0.8f : 0f;
            FadeBed(_ambienceBed, level, dt * 0.08f);

            // The island's own life, only while it lives: the sea round a coast (wind over sand or ice), birds by day
            // and crickets after dark. All of it stays well under the player's own sounds.
            var island = director != null ? director.island : null;
            if (island != null)
            {
                var centre = island.transform.position + island.transform.up * island.TopY;
                Place(_seaBed, centre);
                Place(_windBed, centre);
                Place(_cricketBed, centre);
            }
            var sea = island != null && island.Shape != null && island.Shape.Shore == Shore.Sea;
            var shore = alive ? volume * 0.09f * (raining ? 0.6f : 1f) : 0f;
            FadeBed(_seaBed, sea ? shore : 0f, dt * 0.05f);
            FadeBed(_windBed, sea ? 0f : shore * 0.8f, dt * 0.05f);
            FadeBed(_cricketBed, alive ? volume * 0.07f * Mathf.Clamp01((night - 0.3f) / 0.5f) : 0f, dt * 0.04f);
            Birds(alive && !raining && night < 0.25f);

            if (_rainBed == null) return;
            var target = raining ? volume * 0.6f : 0f;
            FadeBed(_rainBed, target, dt * 0.6f);
        }

        /// <summary>Now and then, while it is light and dry, a small bird calls from somewhere on the island.</summary>
        private void Birds(bool on)
        {
            if (!on) { _nextBird = -1f; return; }
            if (_nextBird < 0f) { _nextBird = Time.time + Random.Range(1.2f, 3f); return; }
            if (Time.time < _nextBird) return;
            _nextBird = Time.time + Random.Range(2.8f, 6.5f);
            var island = director.island;
            if (island == null) return;
            var views = director.Villagers;
            Vector3 at;
            if (views != null && views.Count > 0 && views[Random.Range(0, views.Count)] is VillagerView v && v != null)
                at = v.transform.position + island.transform.up * 0.05f;
            else
            {
                var r = Random.insideUnitCircle * island.islandSize * 0.35f;
                at = island.transform.TransformPoint(new Vector3(r.x, island.TopY + 0.06f, r.y));
            }
            PlayClip(_bird, at, 0.16f, Random.Range(0.92f, 1.1f));
        }

        private static void Place(Bed bed, Vector3 at)
        {
            if (bed != null && bed.Source != null) bed.Source.transform.position = at;
        }

        /// <summary>Moves a bed toward a level, starting and stopping its source at the edges of silence.</summary>
        private static void FadeBed(Bed bed, float target, float step)
        {
            if (bed == null || bed.Source == null) return;
            target *= BedLift;
            bed.Level = Mathf.MoveTowards(bed.Level, target, step * BedLift);
            bed.Source.volume = bed.Level;
            if (bed.Level > 0f && !bed.Source.isPlaying) bed.Source.Play();
            else if (bed.Level <= 0f && target <= 0f && bed.Source.isPlaying) bed.Source.Stop();
        }

        private void PlayAt(PaperSound sound, Vector3 at, float gain, float pitch)
        {
            if (!_clips.TryGetValue(sound, out var takes) || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            var clip = takes[Random.Range(0, takes.Length)];
            source.PlayOneShot(clip, gain * volume * OneShotTrim);
            Announce(source, clip, gain * volume * OneShotTrim, pitch);
        }

        private void PlayClip(AudioClip[] takes, Vector3 at, float gain, float pitch)
        {
            if (takes == null || takes.Length == 0 || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            var clip = takes[Random.Range(0, takes.Length)];
            source.PlayOneShot(clip, gain * volume * OneShotTrim);
            Announce(source, clip, gain * volume * OneShotTrim, pitch);
        }

        private void Announce(AudioSource source, AudioClip clip, float gain, float pitch)
        {
            if (Played == null || clip == null || !_samples.TryGetValue(clip, out var samples)) return;
            Played(new Heard
            {
                Samples = samples, Rate = PaperSynth.SampleRate, At = source.transform.position, Gain = gain, Pitch = pitch,
                SpatialBlend = source.spatialBlend, MinDistance = source.minDistance, MaxDistance = source.maxDistance,
            });
        }

        private AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, PaperSynth.SampleRate, false);
            clip.SetData(samples, 0);
            _samples[clip] = samples;
            return clip;
        }

        private Bed NewBed(string name, AudioClip clip, float spatialBlend)
        {
            var source = NewSource(name);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.spatialBlend = spatialBlend;
            var bed = new Bed { Name = name, Source = source, Samples = clip != null && _samples.TryGetValue(clip, out var s) ? s : null };
            _beds.Add(bed);
            return bed;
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
        /// Eight seconds of quiet room air with a paper hush: brown noise kept between 80 and 900 Hz (no sub-bass
        /// rumble) under a slow swell. The end is crossfaded into the start, and the swell has whole cycles, so the
        /// loop has no seam.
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
            HighPassLoop(s, rate, BedHighPass);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// A small bird, about 0.45 s: two or three quick whistled notes, each a sine that sweeps up (a chirp) under a
        /// short swell, with a breath of noise. Different takes have different note counts and pitches.
        /// </summary>
        private static float[] BirdSamples(int seed)
        {
            var rate = PaperSynth.SampleRate;
            var rng = new System.Random(seed * 6151 + 29);
            var notes = 2 + seed % 2;
            var note = 0.075f;
            var gap = 0.05f + 0.01f * seed;
            var n = (int)((notes * (note + gap) + 0.05f) * rate);
            var s = new float[n];
            var phase = 0.0;
            var baseHz = 3100f + 260f * seed;
            for (var k = 0; k < notes; k++)
            {
                var start = (int)(k * (note + gap) * rate);
                var len = (int)(note * (k == notes - 1 ? 1.4f : 1f) * rate);
                var from = baseHz * (k == notes - 1 ? 0.92f : 1f);
                var to = from * (k == notes - 1 ? 1.12f : 1.32f);
                for (var i = 0; i < len && start + i < n; i++)
                {
                    var t = (float)i / len;
                    var hz = Mathf.Lerp(from, to, Mathf.Sqrt(t));
                    phase += 2.0 * Mathf.PI * hz / rate;
                    var env = Mathf.Sin(Mathf.PI * t);
                    env *= env;
                    var breath = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.04f;
                    s[start + i] += ((float)System.Math.Sin(phase) + breath) * env;
                }
            }
            Fade(s, rate, 0.002f, 0.02f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// The rainbow's shimmer, 2.4 s: four soft bell notes rising a major arpeggio (C, E, G, C), each starting
        /// 0.14 s after the last and ringing on, over a faint high sparkle of noise that fades with them.
        /// </summary>
        private static float[] ShimmerSamples()
        {
            var rate = PaperSynth.SampleRate;
            var n = (int)(2.4f * rate);
            var s = new float[n];
            var rng = new System.Random(5113);
            float[] notes = { 1046.5f, 1318.5f, 1568f, 2093f };
            for (var k = 0; k < notes.Length; k++)
            {
                var start = (int)(k * 0.14f * rate);
                var amp = 1f - 0.12f * k;
                for (var i = start; i < n; i++)
                {
                    var t = (float)(i - start) / rate;
                    var attack = Mathf.Clamp01(t / 0.006f);
                    var ring = Mathf.Exp(-t / 0.55f);
                    var v = Mathf.Sin(2f * Mathf.PI * notes[k] * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * notes[k] * 2.01f * t) * Mathf.Exp(-t / 0.2f);
                    s[i] += v * amp * attack * ring;
                }
            }
            float hp = 0f, prev = 0f;
            var a = Mathf.Exp(-2f * Mathf.PI * 6000f / rate);
            for (var i = 0; i < n; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hp = a * (hp + white - prev);
                prev = white;
                var t = (float)i / n;
                s[i] += hp * 0.12f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 3f)) * (1f - t);
            }
            Fade(s, rate, 0.004f, 0.3f);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// Sixteen seconds of shore: low-passed noise under slow swells, three waves washing in and drawing back
        /// (each with a brighter hiss as it breaks); or, without a sea, wind over sand or snow, a band of noise that
        /// gusts more slowly. Nothing under 80 Hz. Whole cycles and a crossfaded end, so the loop has no seam.
        /// </summary>
        private static float[] ShoreSamples(bool sea)
        {
            var rate = PaperSynth.SampleRate;
            var n = 16 * rate;
            var overlap = rate;
            var raw = new float[n + overlap];
            var rng = new System.Random(sea ? 7307 : 7309);
            float low = 0f, hiss = 0f, hpState = 0f, hpPrev = 0f;
            var lowA = 1f - Mathf.Exp(-2f * Mathf.PI * (sea ? 420f : 700f) / rate);
            var hissA = 1f - Mathf.Exp(-2f * Mathf.PI * 4200f / rate);
            var hpA = Mathf.Exp(-2f * Mathf.PI * (sea ? 60f : 240f) / rate);
            for (var i = 0; i < raw.Length; i++)
            {
                var white = (float)(rng.NextDouble() * 2.0 - 1.0);
                hpState = hpA * (hpState + white - hpPrev);
                hpPrev = white;
                low += lowA * (hpState - low);
                hiss += hissA * (white - hiss);
                var phase = 2f * Mathf.PI * (i % n) / n;
                float v;
                if (sea)
                {
                    // Three waves: a swell that rises, breaks (a brighter hiss) and draws back.
                    var wave = 0.5f - 0.5f * Mathf.Cos(phase * 3f);
                    var swell = 0.25f + 0.75f * wave * wave;
                    var breakHiss = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(phase * 3f - 0.6f)), 6f);
                    v = low * swell + hiss * 0.18f * breakHiss;
                }
                else
                {
                    var gust = 0.45f + 0.3f * Mathf.Sin(phase * 2f + 0.4f) + 0.2f * Mathf.Sin(phase * 5f + 1.9f);
                    v = (low * 0.8f + hiss * 0.08f) * gust;
                }
                raw[i] = v;
            }
            var s = new float[n];
            for (var i = 0; i < n; i++)
            {
                var v = raw[i];
                if (i < overlap)
                {
                    var k = (float)i / overlap;
                    v = v * k + raw[n + i] * (1f - k);
                }
                s[i] = v;
            }
            HighPassLoop(s, rate, BedHighPass);
            Normalize(s, 0.5f);
            return s;
        }

        /// <summary>
        /// Four seconds of crickets: a few insects, each a high tone (4.2 to 5 kHz) trilled about 30 times a second in
        /// short bursts, at their own pace, so the chorus never lines up. No burst crosses the loop point, so it has no seam.
        /// </summary>
        private static float[] CricketSamples()
        {
            var rate = PaperSynth.SampleRate;
            var n = 4 * rate;
            var s = new float[n];
            var rng = new System.Random(9029);
            for (var c = 0; c < 3; c++)
            {
                var hz = 4200f + 380f * c + (float)rng.NextDouble() * 120f;
                var trill = 28f + 4f * c;
                var period = 0.62f + 0.17f * c;          // a burst every this many seconds
                var burst = 0.22f + 0.05f * c;           // of this length
                var offset = (float)rng.NextDouble() * period;
                var amp = 1f - 0.25f * c;
                for (var i = 0; i < n; i++)
                {
                    var t = (float)i / rate;
                    var inBurst = Mathf.Repeat(t + offset, period);
                    if (inBurst > burst || t < inBurst || t + (burst - inBurst) > 4f) continue; // no burst crosses the loop point
                    var shape = Mathf.Sin(Mathf.PI * inBurst / burst);
                    var pulse = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * trill * t));
                    s[i] += Mathf.Sin(2f * Mathf.PI * hz * t) * pulse * pulse * shape * amp;
                }
            }
            Normalize(s, 0.4f);
            return s;
        }

        private static void Fade(float[] s, int rate, float attackSeconds, float releaseSeconds)
        {
            var a = Mathf.Max(1, (int)(attackSeconds * rate));
            var r = Mathf.Max(1, (int)(releaseSeconds * rate));
            for (var i = 0; i < s.Length && i < a; i++) s[i] *= (float)i / a;
            for (var i = 0; i < r && i < s.Length; i++) s[s.Length - 1 - i] *= (float)i / r;
        }

        /// <summary>
        /// A looping bed's low end taken away, in place: two one-pole high-passes at the corner (12 dB an octave). Each
        /// is run once round the loop to settle before the pass that is kept, so the filter's state at the loop point
        /// is the one it would have coming round again, and the loop stays seamless.
        /// </summary>
        private static void HighPassLoop(float[] s, int rate, float corner)
        {
            if (s == null || s.Length < 2) return;
            var a = Mathf.Exp(-2f * Mathf.PI * corner / rate);
            for (var stage = 0; stage < 2; stage++)
            {
                float y = 0f, prev = s[s.Length - 1];
                for (var i = 0; i < s.Length; i++) { y = a * (y + s[i] - prev); prev = s[i]; }
                prev = s[s.Length - 1];
                for (var i = 0; i < s.Length; i++)
                {
                    var x = s[i];
                    y = a * (y + x - prev);
                    prev = x;
                    s[i] = y;
                }
            }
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
                clips[i] = Clip($"{sound} {i + 1}", PaperSynth.Make(sound, i + 1));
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
