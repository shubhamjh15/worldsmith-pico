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
    /// the engine to be finite and inside full scale): a page turning (PageTurn) and a new page's leaf sliding over
    /// (LeafSlide), a soft wooden tick for hover and presses (Tick), a breathy whisper (Whisper), and a quiet
    /// paper-and-air ambience that breathes under a living world and falls silent when the page is blank.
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
    /// Each world's rise is tuned to its land, and every world after the first in a sitting rises 4 dB quieter (RiseTone),
    /// so the more worlds never repeat the first one's cue. Deep in the night, now and then, a soft owl calls from the
    /// island's edge (NightCall, which the film can also call itself, under a line it wants to land).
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
        /// <summary>A plank's knock is pitched anywhere between these (two semitones either way).</summary>
        public const float PlankPitchLow = 0.891f, PlankPitchHigh = 1.122f;
        /// <summary>
        /// A plank's knock: 7 dB under round 13's 0.5, whose burst as the bridge laid itself out stood +8.3 dB over the
        /// film's median (A3, 1:14.1), louder than the payoff's owl. Round 14 took it down 3 dB (0.354) and the meter didn't
        /// move: the knocks start the moment the far table has risen (1:14.1) and go down 0.35 to 0.4 s apart, and the
        /// film's mix held each to its ceiling over the median at 0.5 and at 0.354 alike. So it is 4 dB lower again here and
        /// held PlankUnderDb under the film's ceilings as well.
        /// </summary>
        public const float PlankGain = 0.224f;
        /// <summary>How far under the film's ceilings a plank's knock is held, dB (Heard.UnderDb).</summary>
        public const float PlankUnderDb = 4f;
        /// <summary>How far under the film's ceilings a card's or ribbon's tick is held, dB (A4: 3 dB lower, as FolioSynth.TickPeak);
        /// the card fan's whisper and the picked card's scratch too (round 15, A2: FolioSynth.WhisperPeak, ScratchGain).</summary>
        public const float TickUnderDb = 3f;
        /// <summary>The settlers' cheer: soft, from across the table (4 dB under where it was).</summary>
        public const float CheerGain = 0.27f;
        /// <summary>Beds lose everything under this (Hz): brown noise's sub-bass is rumble on headphones, not air.</summary>
        public const float BedHighPass = FolioSynth.BedHighPass;
        /// <summary>
        /// A ribbon's tick (arming the New page ribbon, the comfort ribbon): 6 dB under the card's tick. Round 11's film
        /// had it as the brightest moment of the film, on a page that swaps.
        /// </summary>
        public const float RibbonTickGain = 0.175f;
        /// <summary>
        /// The owl: soft and low, about 6 dB under the notice chime as heard (its hoot is low, where the ear and the
        /// loudness meter weigh it less, so its gain sits a little closer to the chime's).
        /// </summary>
        public const float OwlGain = 0.14f;
        /// <summary>How dark it must be (the night grade, 0 to 1) for the owl to call.</summary>
        public const float OwlNight = 0.6f;
        /// <summary>Seconds between the owl's calls, and before its first once night has come.</summary>
        public const float OwlLeast = 12f, OwlMost = 24f, OwlFirstLeast = 2.5f, OwlFirstMost = 5f;
        /// <summary>Two calls never start closer together than this (seconds): a call on cue doesn't double one just made.</summary>
        public const float OwlGap = 3f;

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
            /// <summary>What it is, for the film's loudness report: the clip's name without its take ("Plank", "Tick").</summary>
            public string Name;
            /// <summary>
            /// How far under the film's ceilings it is held (dB, FilmMix.Play): a sound the ceilings hold is heard at the
            /// ceiling whatever its gain, so a sound lowered for the film is lowered there too (PlankUnderDb, TickUnderDb).
            /// </summary>
            public float UnderDb;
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
            /// <summary>
            /// Where the bed sits across the stereo field when it has no spatial blend: -1 all left, 1 all right. Every
            /// bed is a pair, one hard left and one hard right from other noise (FolioSynth.BedSides), so it is wide; Level
            /// is each side's share (√½ of what the pair is heard at), so a mix that leaves Pan at the centre hears the pair
            /// as loud as the one mono bed it was, and one that honours Pan hears the same loudness, wide.
            /// </summary>
            public float Pan;
            /// <summary>The other side of the pair, or null.</summary>
            public Bed Twin;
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
        private Bed[] _rainBed, _ambienceBed, _seaBed, _windBed, _cricketBed;
        private AudioClip[] _pageTurn;
        private AudioClip[] _leafSlide;
        private AudioClip[] _tick;
        private AudioClip[] _whisper;
        private AudioClip[] _bird;
        private AudioClip[] _shimmer;
        private AudioClip[] _owl;
        private AudioClip[] _write;
        private float _nextOwl = -1f;
        private float _lastOwl = -100f;
        private int _risen;              // worlds that began to rise before the one rising now
        private float _riseGain = 1f, _risePitch = 1f;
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
            Make(PaperSound.Rain, 2); // the left and the right of the rain bed
            Make(PaperSound.Plank, 5); // a bridge lays up to 26 planks: more takes, so the knocks don't repeat
            Make(PaperSound.Flag, 2);
            Make(PaperSound.Cheer, 2);
            // The rain is a bed: no rumble under it either.
            foreach (var rainClip in _clips[PaperSound.Rain])
                if (_samples.TryGetValue(rainClip, out var rainSamples))
                {
                    FolioSynth.HighPassLoop(rainSamples, PaperSynth.SampleRate, BedHighPass);
                    rainClip.SetData(rainSamples, 0);
                }

            for (int i = 0; i < voices; i++) _pool.Add(NewSource($"Voice {i}"));
            _rainBed = NewBedPair("Rain", _clips[PaperSound.Rain][0], _clips[PaperSound.Rain][1], RainTrim, 11);

            _pageTurn = Takes(FolioSound.PageTurn, "Page turn");
            _leafSlide = Takes(FolioSound.LeafSlide, "Leaf slide");
            _tick = Takes(FolioSound.Tick, "Tick");
            _whisper = Takes(FolioSound.Whisper, "Whisper");
            _bird = Takes(FolioSound.Bird, "Bird");
            _shimmer = new[] { Clip("Rainbow", FolioSynth.Shimmer()) };
            _owl = Takes(FolioSound.Owl, "Owl");
            // The seed's sentence written onto the page: the scratch, swelled in so it comes in round at any world's pitch.
            _write = new AudioClip[3];
            for (var i = 0; i < _write.Length; i++) _write[i] = Clip($"Write {i + 1}", PaperSynth.Writing(i + 1));
            // Around the book, but never a point you can walk away from.
            // Each bed twice, from other noise, hard left and hard right: wide, not a point between the ears.
            _ambienceBed = NewBedPair("Ambience", Clip("Ambience L", FolioSynth.Ambience(0)), Clip("Ambience R", FolioSynth.Ambience(1)), BedTrim, 1);
            _seaBed = NewBedPair("Sea", Clip("Sea L", FolioSynth.Shore(sea: true, 0)), Clip("Sea R", FolioSynth.Shore(sea: true, 1)), BedTrim, 2);
            _windBed = NewBedPair("Wind", Clip("Wind L", FolioSynth.Shore(sea: false, 0)), Clip("Wind R", FolioSynth.Shore(sea: false, 1)), BedTrim, 3);
            _cricketBed = NewBedPair("Crickets", Clip("Crickets L", FolioSynth.Crickets(0)), Clip("Crickets R", FolioSynth.Crickets(1)), BedTrim, 4);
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

        /// <summary>A plank of the bridge going down: a soft wooden knock from where it lands, at PlankGain.</summary>
        public void Plank(Vector3 at)
        {
            if (_lastPlank >= 0f && Time.time - _lastPlank < PlankGap) return;
            _lastPlank = Time.time;
            // Up to two semitones either way, so the knocks along a bridge are each their own.
            PlayAt(PaperSound.Plank, at, PlankGain, Random.Range(PlankPitchLow, PlankPitchHigh), PlankUnderDb);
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
            if (!ReferenceEquals(seq, _seq))
            {
                _seq = seq;
                _lastT = -1f;
                // A new world rising: tuned to its land, and quieter after the first (RiseTone).
                var world = director != null ? director.CurrentWorld : null;
                _riseGain = RiseTone.Gain(_risen);
                _risePitch = RiseTone.Pitch(world != null ? world.biome : null);
                if (_risen > 0 || _risePitch != 1f)
                    Debug.Log($"[FolioAudio] {(world != null ? world.title : "A world")} rises {20f * Mathf.Log10(_riseGain):0} dB, " +
                              $"{RiseTone.Semitones(world != null ? world.biome : null):+0;-0;0} semitones ({(world != null ? world.biome : "no biome")}).");
                _risen++;
            }
            foreach (var cue in seq.CuesBetween(_lastT, t)) Play(cue);
            _lastT = t;
        }

        private void Play(CreationCue cue)
        {
            var island = director != null ? director.island : null;
            var centre = island != null ? island.transform.position : transform.position;
            // The whole rise at this world's level and pitch (RiseTone).
            float g = _riseGain, p = _risePitch;
            switch (cue.Kind)
            {
                // The first sound of a rise, 3 dB under where it was and held TickUnderDb under the film's ceilings, which
                // would otherwise put the 3 dB back (round 16, A1: at 0:06.17 the film's highest peak above 4 kHz).
                case CueKind.Write: PlayClip(_write, centre, RiseTone.WriteGain * g, RiseTone.WritePitch * p, TickUnderDb, "Write"); break;
                case CueKind.Bleed: PlayAt(PaperSound.Scratch, centre, 0.35f * g, 0.7f * p); break;
                case CueKind.Fold: PlayAt(PaperSound.Fold, centre, 0.8f * g, (0.9f + 0.1f * cue.Index) * p); break;
                case CueKind.Pop:
                {
                    if (Comfort.Enabled) break; // a second of creation would be a burst of pops
                    var at = island != null ? island.FindStructure(cue.StructureId) : null;
                    PlayAt(PaperSound.Pop, at != null ? at.position : centre, 0.9f * g, (0.9f + 0.04f * (cue.Index % 6)) * p);
                    break;
                }
                case CueKind.Stand:
                {
                    if (Comfort.Enabled) break;
                    var views = director != null ? director.Villagers : null;
                    var view = views != null && cue.Index < views.Count ? views[cue.Index] : null;
                    PlayAt(PaperSound.Pop, view != null ? view.transform.position : centre, 0.45f * g, (1.6f + 0.05f * (cue.Index % 4)) * p);
                    break;
                }
                case CueKind.Wave: PlayAt(PaperSound.Chime, centre, 0.6f * g, p); break;
            }
        }

        /// <summary>A soft quill scratch, e.g. when a card is picked: ScratchGain, held TickUnderDb under the film's ceilings.</summary>
        public void Scratch(Vector3 at) => PlayAt(PaperSound.Scratch, at, ScratchGain, Random.Range(0.95f, 1.15f), TickUnderDb, "Scratch");

        /// <summary>
        /// The picked card's scratch: 3 dB under the 0.45 it had. Round 15 (A2, 0:33.0): as the whisper card was picked it was
        /// the film's highest peak above 4 kHz (-6.5 dBFS), over the card and ribbon ticks that 6ca5dca had softened.
        /// </summary>
        public const float ScratchGain = 0.318f;

        /// <summary>Rain on paper for as long as the weather lasts, fading in and out.</summary>
        public void Rain(Vector3 at, float seconds)
        {
            _rainUntil = Time.time + seconds;
            _rainCleared = false;
            if (_rainBed == null) return;
            foreach (var bed in _rainBed)
            {
                if (bed == null || bed.Source == null) continue;
                bed.Source.transform.position = at;
                if (!bed.Source.isPlaying) bed.Source.Play();
            }
        }

        /// <summary>The chime, quieter and higher, for sunlight.</summary>
        public void Sun(Vector3 at) => PlayAt(PaperSound.Chime, at, 0.35f, 1.5f, 0f, "Sun chime");

        /// <summary>A page turning: a paper rustle that rises and settles with a soft flap. For new worlds and chronicle pages.</summary>
        public void PageTurn(Vector3 at) => PlayClip(_pageTurn, at, 0.7f, Random.Range(0.94f, 1.06f));

        /// <summary>
        /// A new page's leaf sliding over the spine (BookView.TurnToNewPage): a soft hush of paper on paper that swells and
        /// ebbs with the leaf, at LeafSlideGain. It is the turn's sound: the page's rustle doesn't play with it.
        /// </summary>
        public void LeafSlide(Vector3 at) => PlayClip(_leafSlide, at, LeafSlideGain, Random.Range(0.97f, 1.03f));

        /// <summary>
        /// The leaf slide's gain: about 9 dB under a page turn (0.7, and a louder clip), a hush rather than a rustle; the
        /// film's mix still holds it to FilmMix's ceilings.
        /// </summary>
        public const float LeafSlideGain = 0.3f;

        /// <summary>A rainbow inking in over the island: a soft, rising shimmer of four bell notes.</summary>
        public void Rainbow(Vector3 at) => PlayClip(_shimmer, at, 0.34f, 1f);

        /// <summary>A soft wooden tick, for a hover arriving on something (quiet) or a pinch landing (gain about 0.6).</summary>
        public void Tick(Vector3 at, float gain = 0.35f) => PlayClip(_tick, at, gain, Random.Range(0.96f, 1.08f), TickUnderDb);

        /// <summary>The tick for a pinch on one of the book's ribbons: 6 dB under a card's (RibbonTickGain).</summary>
        public void RibbonTick(Vector3 at) => Tick(at, RibbonTickGain);

        /// <summary>
        /// A villager noticed the giant: a small, high, soft chime from where they stand. At gain 0.16 (NoticeGain): at
        /// 0.28 round 11's film had it 10.5 dB over the median, one of the two loudest moments of the film.
        /// </summary>
        public void Notice(Vector3 at) => PlayAt(PaperSound.Chime, at, NoticeGain, Random.Range(1.85f, 2f), 0f, "Notice chime");

        /// <summary>The notice chime's gain.</summary>
        public const float NoticeGain = 0.16f;

        /// <summary>
        /// A long look became a stare the village will remember: the chime, a little lower and fuller. At gain 0.12: round
        /// 9's film had it at 0.4 and round 11's at 0.2, and filmed close on the stared-at villager it was still the
        /// loudest moment of the film, 10.8 dB over the median.
        /// </summary>
        public void Stare(Vector3 at) => PlayAt(PaperSound.Chime, at, StareGain, 1.5f, 0f, "Stare chime");

        /// <summary>The stare chime's gain, under the notice chime's: a stare is filmed close, so it needs less.</summary>
        public const float StareGain = 0.12f;

        /// <summary>
        /// A soft owl from <paramref name="at"/>, the night's own small event, under the chimes. False (and nothing
        /// played) if a call started less than OwlGap ago. The village calls it by itself after dark (Update); call it
        /// to put one under a moment, such as a villager's answer in the night.
        /// </summary>
        public bool NightCall(Vector3 at) => NightCall(at, OwlGain);

        /// <summary>
        /// The owl from <paramref name="at"/> at a gain of its own (OwlCueGain for a call put under a moment). False (and
        /// nothing played) if a call started less than OwlGap ago.
        /// </summary>
        public bool NightCall(Vector3 at, float gain)
        {
            if (_owl == null || Time.time - _lastOwl < OwlGap) return false;
            _lastOwl = Time.time;
            _nextOwl = Time.time + Random.Range(OwlLeast, OwlMost); // the village's own calls wait their turn after it
            PlayClip(_owl, at, gain, Random.Range(0.97f, 1.03f));
            return true;
        }

        /// <summary>
        /// The owl's gain when it is called under a moment (the faith answer in the night): about 5 dB over OwlGain. Round
        /// 12's film (A1, 1:10.3) had the owl 1.5 dB over the night's median, heard only in a 250 to 700 Hz band, so the
        /// payoff landed on bed and crickets alone; the film mix's ceiling (FilmMix.CeilingDb) still holds it under 7 dB
        /// over the beds.
        /// </summary>
        public const float OwlCueGain = 0.25f;

        /// <summary>
        /// While true, the village's own owl calls (Update) wait: a moment that puts its own call under it (NightCall) has
        /// the night to itself, so the owl is heard once there, not as one of two.
        /// </summary>
        public bool OwlsHeld { get; set; }

        /// <summary>
        /// The Glass Reef sings out (BiomeDressing.SingOut): a soft glass chime from the middle spire, the chime high and
        /// light with a quieter one a fifth over it, like a struck glass and its ring. Well under the notice chime, and held
        /// under the film mix's ceiling (FilmMix.CeilingDb) as every one-shot is. Round 12 (V6, 1:31.0): the reef's song
        /// was neither seen nor heard. Round 17 (A1): at 0.12 it came in at +3.4 dB over the film's median, under the sun
        /// chime and the bridge's planks, though the glass is one of the two beats the mix sets on top; 0.2 (+4.4 dB).
        /// </summary>
        public void Glass(Vector3 at)
        {
            PlayAt(PaperSound.Chime, at, GlassGain, GlassPitch, 0f, "Glass");
            PlayAt(PaperSound.Chime, at, GlassGain * 0.45f, GlassPitch * 1.5f, 0f, "Glass");
        }

        /// <summary>The glass chime's gain (its fifth plays at under half of it), and its pitch against the village's chime.</summary>
        public const float GlassGain = 0.2f, GlassPitch = 1.7f;

        /// <summary>A soft owl from the edge of the island (NightCall), or false if there is no island or one just called.</summary>
        public bool NightCall() => OwlPerch(out var at) && NightCall(at);

        /// <summary>A breathy whisper, for a pinch on a villager as the whisper cards open.</summary>
        public void Whisper(Vector3 at) => PlayClip(_whisper, at, 0.55f, Random.Range(0.95f, 1.08f), TickUnderDb, "Whisper");

        /// <summary>A picked whisper card reaching the villager: a soft, high paper puff.</summary>
        public void Puff(Vector3 at) => PlayAt(PaperSound.Pop, at, 0.5f, Random.Range(1.45f, 1.6f));

        /// <summary>A gift set down: a paper fold, then a quiet chime as it lands.</summary>
        public void Gift(Vector3 at)
        {
            PlayAt(PaperSound.Fold, at, 0.55f, 1.25f);
            PlayAt(PaperSound.Chime, at, 0.22f, 1.26f);
        }

        /// <summary>The pointer arriving on something it can act on: the tick, very quiet.</summary>
        public void Hover(Vector3 at) => PlayClip(_tick, at, 0.16f, Random.Range(1.1f, 1.2f), 0f, "Hover tick");

        private void Update()
        {
            var dt = Time.deltaTime;
            if (_cheerAt >= 0f && Time.time >= _cheerAt)
            {
                _cheerAt = -1f;
                PlayAt(PaperSound.Cheer, _cheerFrom, CheerGain, Random.Range(0.97f, 1.03f));
            }
            foreach (var bed in _beds) bed.Swell?.Step(dt);
            var alive = director != null && director.Simulation != null;
            var raining = Time.time < _rainUntil;
            var night = Mathf.Clamp01(Shader.GetGlobalFloat(NightId));

            // The ambience breathes while a world is alive, fading slowly in and out; under the open atlas it is a
            // fainter paper hush, and it falls silent when the book is shut.
            var level = alive ? volume * ambience : BookOpen ? volume * ambience * 0.8f : 0f;
            FadeBed(_ambienceBed, level, dt * 0.08f);
            var rainFull = volume * 0.6f * BedLift;
            var rain = _rainBed != null && _rainBed[0] != null && rainFull > 0f ? Mathf.Clamp01(_rainBed[0].Base / rainFull) : 0f;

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
            // The shore and the crickets share the air (BedMix): as the night grade comes up the crickets rise and the
            // shore gives way by as much, and the other way at dawn, both following the light over BedMix's crossfade,
            // so a cut from night to dawn never drops the beds a step. A shower ducks the shore by its own level.
            var shore = alive ? volume * BedMix.Shore(night, rain) : 0f;
            var crickets = alive ? volume * BedMix.Crickets(night) : 0f;
            MixBed(_seaBed, sea ? shore : 0f, dt, volume * BedMix.ShoreLevel);
            MixBed(_windBed, sea ? 0f : shore * 0.8f, dt, volume * BedMix.ShoreLevel);
            MixBed(_cricketBed, crickets, dt, volume * BedMix.CricketLevel);
            Birds(alive && !raining && night < 0.25f);
            Owls(alive && !raining && night >= OwlNight && !OwlsHeld);

            if (_rainBed == null) return;
            // Swells in with the shower; fades with its cloud when it ends, and quickly (never a click) when cleared.
            foreach (var bed in _rainBed)
            {
                if (bed == null || bed.Source == null) continue;
                bed.Base = PaperSynth.RainLevel(bed.Base, raining, _rainCleared, dt, rainFull);
                SetHeardLevel(bed);
                if (bed.Source.volume > 0f && !bed.Source.isPlaying) bed.Source.Play();
                else if (bed.Base <= 0f && !raining && bed.Source.isPlaying) bed.Source.Stop();
            }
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

        /// <summary>Deep in the night, every OwlLeast to OwlMost seconds, the owl calls from the island's edge.</summary>
        private void Owls(bool on)
        {
            if (!on) { _nextOwl = -1f; return; }
            if (_nextOwl < 0f) { _nextOwl = Time.time + Random.Range(OwlFirstLeast, OwlFirstMost); return; }
            if (Time.time < _nextOwl) return;
            if (!NightCall()) _nextOwl = Time.time + Random.Range(OwlLeast, OwlMost);
        }

        /// <summary>Somewhere round the island's edge, a little over the ground: where an owl would sit in the trees.</summary>
        private bool OwlPerch(out Vector3 at)
        {
            at = default;
            var island = director != null ? director.island : null;
            if (island == null) return false;
            var angle = Random.Range(0f, 2f * Mathf.PI);
            var r = island.islandSize * 0.42f;
            at = island.transform.TransformPoint(new Vector3(Mathf.Cos(angle) * r, island.TopY + 0.08f, Mathf.Sin(angle) * r));
            return true;
        }

        private static void Place(Bed[] pair, Vector3 at)
        {
            if (pair == null) return;
            foreach (var bed in pair)
                if (bed != null && bed.Source != null) bed.Source.transform.position = at;
        }

        /// <summary>Moves both sides of a bed toward a level, starting and stopping their sources at the edges of silence.</summary>
        private static void FadeBed(Bed[] pair, float target, float step)
        {
            if (pair == null) return;
            foreach (var bed in pair)
            {
                if (bed == null || bed.Source == null) continue;
                bed.Base = Mathf.MoveTowards(bed.Base, target * BedLift, step * BedLift);
                Sound(bed, target);
            }
        }

        /// <summary>As FadeBed, over BedMix's crossfade: a full swing of <paramref name="full"/> takes BedMix.CrossfadeSeconds.</summary>
        private static void MixBed(Bed[] pair, float target, float dt, float full)
        {
            if (pair == null) return;
            foreach (var bed in pair)
            {
                if (bed == null || bed.Source == null) continue;
                bed.Base = BedMix.Toward(bed.Base, target * BedLift, dt, full * BedLift);
                Sound(bed, target);
            }
        }

        private static void Sound(Bed bed, float target)
        {
            SetHeardLevel(bed);
            if (bed.Source.volume > 0f && !bed.Source.isPlaying) bed.Source.Play();
            else if (bed.Base <= 0f && target <= 0f && bed.Source.isPlaying) bed.Source.Stop();
        }

        /// <summary>
        /// Sets the bed's source to the level it is heard at, and its Level to its side's share of that (√½ for a side
        /// of a pair, which a mix at the centre adds back up to the whole).
        /// </summary>
        private static void SetHeardLevel(Bed bed)
        {
            var heard = HeardLevel(bed);
            bed.Source.volume = heard;
            bed.Level = bed.Twin != null ? heard * PairShare : heard;
        }

        /// <summary>Each side of a pair, as a share of what the pair is heard at (equal power).</summary>
        private const float PairShare = 0.70710678f;

        /// <summary>A bed's level as heard: its base level, trimmed, on its swell; always a finite number, 0 or more.</summary>
        private static float HeardLevel(Bed bed)
        {
            var gain = bed.Swell != null ? bed.Swell.Gain : 1f;
            var level = bed.Base * bed.Trim * gain;
            return float.IsNaN(level) || float.IsInfinity(level) ? 0f : Mathf.Max(0f, level);
        }

        private void PlayAt(PaperSound sound, Vector3 at, float gain, float pitch, float underDb = 0f, string name = null)
        {
            if (!_clips.TryGetValue(sound, out var takes) || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            var clip = takes[Random.Range(0, takes.Length)];
            source.PlayOneShot(clip, gain * volume * OneShotTrim);
            Announce(source, clip, gain * volume * OneShotTrim, pitch, underDb, name ?? sound.ToString());
        }

        private void PlayClip(AudioClip[] takes, Vector3 at, float gain, float pitch, float underDb = 0f, string name = null)
        {
            if (takes == null || takes.Length == 0 || _pool.Count == 0) return;
            var source = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            source.transform.position = at;
            source.pitch = pitch;
            var clip = takes[Random.Range(0, takes.Length)];
            source.PlayOneShot(clip, gain * volume * OneShotTrim);
            Announce(source, clip, gain * volume * OneShotTrim, pitch, underDb, name);
        }

        private void Announce(AudioSource source, AudioClip clip, float gain, float pitch, float underDb, string name)
        {
            if (Played == null || clip == null || !_samples.TryGetValue(clip, out var samples)) return;
            Played(new Heard
            {
                Samples = samples, Rate = PaperSynth.SampleRate, At = source.transform.position, Gain = gain, Pitch = pitch,
                SpatialBlend = source.spatialBlend, MinDistance = source.minDistance, MaxDistance = source.maxDistance,
                Name = name ?? TakeName(clip.name), UnderDb = underDb,
            });
        }

        /// <summary>A clip's name without its take number: "Tick 2" is a "Tick".</summary>
        private static string TakeName(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return "sound";
            var end = clip.Length;
            while (end > 0 && char.IsDigit(clip[end - 1])) end--;
            var name = clip.Substring(0, end).TrimEnd();
            return name.Length > 0 ? name : clip;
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
        private Bed NewBed(string name, AudioClip clip, float trim, int swellSeed, float pan = 0f)
        {
            var source = NewSource(name);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.spatialBlend = 0f;
            source.panStereo = Mathf.Clamp(pan, -1f, 1f);
            var bed = new Bed
            {
                Name = name, Source = source, Samples = clip != null && _samples.TryGetValue(clip, out var s) ? s : null,
                Trim = trim, Swell = new BedSwell(swellSeed), Pan = Mathf.Clamp(pan, -1f, 1f),
            };
            _beds.Add(bed);
            return bed;
        }

        /// <summary>
        /// A bed as a pair: <paramref name="left"/> hard left and <paramref name="right"/> (the same sound from other
        /// noise) hard right, breathing on one swell, started together so they stay in step.
        /// </summary>
        private Bed[] NewBedPair(string name, AudioClip left, AudioClip right, float trim, int swellSeed)
        {
            var l = NewBed(name + " L", left, trim, swellSeed, -1f);
            var r = NewBed(name + " R", right != null ? right : left, trim, swellSeed, 1f);
            l.Twin = r;
            r.Twin = l;
            return new[] { l, r };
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
