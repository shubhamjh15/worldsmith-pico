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
    /// A few sounds PaperSynth doesn't make come from FolioSynth, made from numbers the same way (and checked outside
    /// the engine to be finite and inside full scale): a page turning (PageTurn), a soft wooden tick for hover and
    /// presses (Tick), a breathy whisper (Whisper), and a quiet paper-and-air ambience that breathes under a living
    /// world and falls silent when the page is blank.
    /// With the comfort setting on, the creation moment plays in about a second, so its many building pops
    /// are left out and only the folds and the closing chime sound.
    /// A living island also has its own quiet life, all synthesised too: the sea washing round a coast (or wind
    /// over sand and ice), a few small birds by day, crickets once it is dark, and a rising shimmer when a rainbow
    /// inks in. Every sound is also announced (Played, Beds) with its samples, so the filmed demo can mix its
    /// soundtrack frame by frame without the audio device.
    /// The beds are not placed: they play unpanned (no spatial blend), each trimmed to where its distance used to put it,
    /// so a cut or a turn of the head never swings them from one ear to the other; and each breathes on a swell of its
    /// own whose length changes every breath (PaperSynth.BedSwell), so no bed pulses on a fixed period.
    /// A crossing has its own sounds (ExpansionView's PlankLaid and FlagRaised): a wooden knock for each plank of a
    /// bridge as it goes down, a cloth snap as the settlers' flag goes up, and a moment later their small cheer.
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
        /// <summary>
        /// The beds play unpanned and without distance roll-off, so each is trimmed to about the level its distance gave
        /// it before (the island's beds were half spatial at about 0.6 m; the rain fully spatial).
        /// </summary>
        public const float BedTrim = 0.62f, RainTrim = 0.35f;
        /// <summary>The settlers cheer this long after their flag snaps up, seconds.</summary>
        public const float CheerAfterFlag = 0.35f;
        /// <summary>Plank knocks closer together than this are let go (a laid-out bridge would otherwise rattle).</summary>
        public const float PlankGap = 0.07f;
        /// <summary>Beds lose everything under this (Hz): brown noise's sub-bass is rumble on headphones, not air.</summary>
        public const float BedHighPass = FolioSynth.BedHighPass;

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
            /// <summary>The level before the bed's swell (Level is this times Swell's gain).</summary>
            public float Base;
            /// <summary>The bed's own slow breath.</summary>
            public BedSwell Swell;
            /// <summary>What the bed's level is multiplied by, for being unpanned and as near as the listener (see BedTrim).</summary>
            public float Trim = 1f;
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
        private bool _rainCleared; // the weather cleared the shower at once: the rain fades out over PaperSynth.RainCut
        private float _nextBird = -1f;
        private float _lastPlank = -1f;
        private float _cheerAt = -1f;
        private Vector3 _cheerFrom;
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
            Make(PaperSound.Plank, 3);
            Make(PaperSound.Flag, 2);
            Make(PaperSound.Cheer, 2);
            // The rain is a bed: no rumble under it either.
            var rainClip = _clips[PaperSound.Rain][0];
            if (_samples.TryGetValue(rainClip, out var rainSamples))
            {
                FolioSynth.HighPassLoop(rainSamples, PaperSynth.SampleRate, BedHighPass);
                rainClip.SetData(rainSamples, 0);
            }

            for (int i = 0; i < voices; i++) _pool.Add(NewSource($"Voice {i}"));
            _rainBed = NewBed("Rain", _clips[PaperSound.Rain][0], RainTrim, 11);
            _rain = _rainBed.Source;

            _pageTurn = Takes(FolioSound.PageTurn, "Page turn");
            _tick = Takes(FolioSound.Tick, "Tick");
            _whisper = Takes(FolioSound.Whisper, "Whisper");
            _bird = Takes(FolioSound.Bird, "Bird");
            _shimmer = new[] { Clip("Rainbow", FolioSynth.Shimmer()) };
            // Around the book, but never a point you can walk away from.
            _ambienceBed = NewBed("Ambience", Clip("Ambience", FolioSynth.Ambience()), BedTrim, 1);
            _seaBed = NewBed("Sea", Clip("Sea", FolioSynth.Shore(sea: true)), BedTrim, 2);
            _windBed = NewBed("Wind", Clip("Wind", FolioSynth.Shore(sea: false)), BedTrim, 3);
            _cricketBed = NewBed("Crickets", Clip("Crickets", FolioSynth.Crickets()), BedTrim, 4);
        }

        private void OnEnable()
        {
            if (director != null) director.CreationProgress += OnCreation;
            WeatherView.RainCleared += StopRain;
            ExpansionView.PlankLaid += Plank;
            ExpansionView.FlagRaised += Flag;
        }

        private void OnDisable()
        {
            if (director != null) director.CreationProgress -= OnCreation;
            WeatherView.RainCleared -= StopRain;
            ExpansionView.PlankLaid -= Plank;
            ExpansionView.FlagRaised -= Flag;
        }

        /// <summary>A plank of the bridge going down: a soft wooden knock from where it lands.</summary>
        public void Plank(Vector3 at)
        {
            if (_lastPlank >= 0f && Time.time - _lastPlank < PlankGap) return;
            _lastPlank = Time.time;
            PlayAt(PaperSound.Plank, at, 0.5f, Random.Range(0.92f, 1.08f));
        }

        /// <summary>The settlers' flag going up: a cloth snap, and a moment later their small cheer.</summary>
        public void Flag(Vector3 at)
        {
            PlayAt(PaperSound.Flag, at, 0.45f, Random.Range(0.96f, 1.04f));
            _cheerAt = Time.time + CheerAfterFlag;
            _cheerFrom = at;
        }

        /// <summary>The shower was cleared: the rain fades out over PaperSynth.RainCut rather than ringing on.</summary>
        public void StopRain()
        {
            _rainUntil = -1f;
            _rainCleared = true;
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
            _rainCleared = false;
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
            if (_cheerAt >= 0f && Time.time >= _cheerAt)
            {
                _cheerAt = -1f;
                PlayAt(PaperSound.Cheer, _cheerFrom, 0.42f, Random.Range(0.97f, 1.03f));
            }
            foreach (var bed in _beds) bed.Swell?.Step(dt);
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

            if (_rainBed == null || _rainBed.Source == null) return;
            // Swells in with the shower; fades with its cloud when it ends, and quickly (never a click) when cleared.
            var full = volume * 0.6f * BedLift;
            _rainBed.Base = PaperSynth.RainLevel(_rainBed.Base, raining, _rainCleared, dt, full);
            _rainBed.Level = HeardLevel(_rainBed);
            _rainBed.Source.volume = _rainBed.Level;
            if (_rainBed.Level > 0f && !_rainBed.Source.isPlaying) _rainBed.Source.Play();
            else if (_rainBed.Base <= 0f && !raining && _rainBed.Source.isPlaying) _rainBed.Source.Stop();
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
            bed.Base = Mathf.MoveTowards(bed.Base, target, step * BedLift);
            bed.Level = HeardLevel(bed);
            bed.Source.volume = bed.Level;
            if (bed.Level > 0f && !bed.Source.isPlaying) bed.Source.Play();
            else if (bed.Base <= 0f && target <= 0f && bed.Source.isPlaying) bed.Source.Stop();
        }

        /// <summary>A bed's level as heard: its base level, trimmed, on its swell; always a finite number, 0 or more.</summary>
        private static float HeardLevel(Bed bed)
        {
            var gain = bed.Swell != null ? bed.Swell.Gain : 1f;
            var level = bed.Base * bed.Trim * gain;
            return float.IsNaN(level) || float.IsInfinity(level) ? 0f : Mathf.Max(0f, level);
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

        /// <summary>Every take of one of FolioSynth's sounds, as clips named "Name 1", "Name 2" and so on.</summary>
        private AudioClip[] Takes(FolioSound sound, string name)
        {
            var clips = new AudioClip[FolioSynth.Takes(sound)];
            for (var i = 0; i < clips.Length; i++) clips[i] = Clip($"{name} {i + 1}", FolioSynth.Make(sound, i + 1));
            return clips;
        }

        /// <summary>
        /// A clip of made-up samples. Anything in them that isn't a number is made silent first (and said), so a broken
        /// sound plays as a gap rather than as NaN that the mixer pins at full scale or the film's mix spreads.
        /// </summary>
        private AudioClip Clip(string name, float[] samples)
        {
            var bad = FolioSynth.Repair(samples);
            if (bad > 0) Debug.LogWarning($"[FolioAudio] {name}: {bad} samples were not numbers and were made silent.");
            var clip = AudioClip.Create(name, samples.Length, 1, PaperSynth.SampleRate, false);
            clip.SetData(samples, 0);
            _samples[clip] = samples;
            return clip;
        }

        /// <summary>A looping bed: unpanned (no spatial blend), at <paramref name="trim"/> of its level, on a swell of its own.</summary>
        private Bed NewBed(string name, AudioClip clip, float trim, int swellSeed)
        {
            var source = NewSource(name);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.spatialBlend = 0f;
            var bed = new Bed
            {
                Name = name, Source = source, Samples = clip != null && _samples.TryGetValue(clip, out var s) ? s : null,
                Trim = trim, Swell = new BedSwell(swellSeed),
            };
            _beds.Add(bed);
            return bed;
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
