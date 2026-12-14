using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Book;
using Worldsmith.Core;
using Worldsmith.Core.Chronicle;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.Net;
using Worldsmith.World;
#if WS_PICO_XR && WS_PXR_EXTRAS && UNITY_ANDROID && !UNITY_EDITOR
using ByteDance.PICO.XR;
#endif

namespace Worldsmith.App
{
    /// <summary>
    /// The conductor. Owns the app's state (ExperienceFlow), the chronicle, and turns player intents into
    /// world changes. Every view listens; nothing else decides what happens next.
    /// </summary>
    public sealed class WorldsmithApp : MonoBehaviour
    {
        public WorldDirector director;
        public BookView book;
        public GestureInput gestures;
        public WeatherView weather;
        [Tooltip("Optional paper sounds; WorldsmithBootstrap adds one.")]
        public FolioAudio sound;
        [Tooltip("Optional eye input: villagers notice the player's gaze.")]
        public GazeInput gaze;
        [Tooltip("Optional onboarding slip at the front of the book.")]
        public CoachView coachView;

        private const string LearnedKey = "worldsmith.coach.learned";
        private Coach _coach;
        [Tooltip("Open the book straight away instead of waiting for a pinch on the cover.")]
        public bool openOnStart = true;
        [Tooltip("Remember across launches which interactions the player already knows. Off: every launch (every judge) is coached from the start.")]
        public bool rememberCoaching = false;
        [Tooltip("Seconds with no hands or controllers seen before the book asks the player to hold their hands up.")]
        public float handsHintAfter = 4f;
        [Tooltip("Camera clip planes for a tabletop world: close enough for hands, far enough for the room.")]
        public float nearClip = 0.05f;
        public float farClip = 20f;

        public ExperienceFlow Flow { get; } = new ExperienceFlow();
        public ChronicleBook Chronicle { get; } = new ChronicleBook(charsPerLine: 20, linesPerPage: 9); // fits the 0.29 body text

        private readonly List<WorldSpec> _showcase = new List<WorldSpec>();
        private TouchScreenKeyboard _keyboard;
        private string _whisperFor;
        private float _noHandsFor;
        private bool _handsSeen;
        private int _shownDay;

        private void Awake()
        {
            ConfigureCamera();
            EnsurePassthrough();
        }

        private IEnumerator Start()
        {
            // The bootstrap wires these three; without them nothing can happen, so say exactly which is
            // missing once instead of throwing on every frame.
            if (director == null || book == null || gestures == null)
            {
                Debug.LogError($"[Worldsmith] Not started: missing {(director == null ? "director " : "")}{(book == null ? "book " : "")}{(gestures == null ? "gestures" : "")}".TrimEnd());
                enabled = false;
                yield break;
            }

            yield return ShowcaseLibrary.LoadAll(worlds => _showcase.AddRange(worlds));
            ConfigureCamera(); // again, in case the XR camera came up after Awake

            if (book != null && director != null && director.island != null && book.IslandAnchor != null)
            {
                director.island.transform.SetParent(book.IslandAnchor, false);
                director.island.transform.localPosition = Vector3.zero;
            }

            Flow.Changed += OnFlowChanged;
            gestures.Intent += OnIntent;
            if (gaze != null) gaze.Moment += OnGaze;

            if (!rememberCoaching) ForgetLearned();
            _coach = new Coach(rememberCoaching ? LoadLearned() : null);
            _coach.HintChanged += OnHint;
            director.CreationProgress += OnCreationProgress;
            director.CreationFinished += OnCreationFinished;
            director.WorldFailed += OnWorldFailed;
            director.ChronicleLine += OnChronicleLine;
            director.Status += OnStatus;
            director.Notice += OnNotice;

            book.ShowClosed();
            if (openOnStart) Flow.OpenBook();
        }

        private void OnDestroy()
        {
            // Views can outlive the app on a scene reload; leave none of them holding this object.
            Flow.Changed -= OnFlowChanged;
            if (gestures != null) gestures.Intent -= OnIntent;
            if (gaze != null) gaze.Moment -= OnGaze;
            if (_coach != null) _coach.HintChanged -= OnHint;
            if (director != null)
            {
                DropFirstFrameHandler();
                director.CreationProgress -= OnCreationProgress;
                director.CreationFinished -= OnCreationFinished;
                director.WorldFailed -= OnWorldFailed;
                director.ChronicleLine -= OnChronicleLine;
                director.Status -= OnStatus;
                director.Notice -= OnNotice;
            }
        }

        // Named handlers, so OnDestroy can take every one of them off the director again.
        private void OnHint(string hint) { if (coachView != null) coachView.Show(hint); }
        private void OnCreationProgress(CreationSequence sequence, float t) => book.ShowCreation(sequence, t);
        private void OnCreationFinished() => Flow.CreationFinished();
        private void OnWorldFailed(string message) { DropFirstFrameHandler(); Flow.WorldFailed(message); }
        private void OnStatus(string message) => Debug.Log($"[Worldsmith] {message}");

        /// <summary>Chronicle lines come from the village mind; BookView wraps and colours them, so they are made tag-free.</summary>
        private void OnChronicleLine(string line) =>
            Chronicle.Add(director.Simulation != null ? director.Simulation.Day : 1, ModelText.Plain(line));

        /// <summary>The director has something to tell the player, e.g. that a Showcase world opened instead.</summary>
        private void OnNotice(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Debug.Log($"[Worldsmith] {text}");
            // The note can name a world the model wrote, so it is shown as written, never as markup.
            if (book != null) book.ShowNote(ModelText.Safe(text));
        }

        // ---- headset ------------------------------------------------------------------------------

        /// <summary>
        /// Clip planes for a world on a table, and in a headset a transparent black clear so passthrough
        /// shows behind the paper (the scene builder sets the same; this keeps a hand-made scene right too).
        /// The editor's flat camera keeps its own background.
        /// </summary>
        private void ConfigureCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.nearClipPlane = nearClip;
            cam.farClipPlane = Mathf.Max(nearClip + 0.1f, farClip);
            if (UnityEngine.XR.XRSettings.isDeviceActive)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
        }

        /// <summary>
        /// Video see-through. The project setting turns it on at launch; PICO's guidance is to turn it on
        /// again when the app resumes. PXR_Manager.EnableVideoSeeThrough could not be checked against the SDK
        /// sources here, so the call compiles only when the project defines WS_PXR_EXTRAS.
        /// </summary>
        private static void EnsurePassthrough()
        {
#if WS_PICO_XR && WS_PXR_EXTRAS && UNITY_ANDROID && !UNITY_EDITOR
            try { PXR_Manager.EnableVideoSeeThrough = true; }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not turn on passthrough: {e.Message}"); }
#endif
        }

        private void OnApplicationPause(bool paused)
        {
            // Headset off or the system menu up: the village holds still and asks the relay nothing.
            if (director != null) director.Paused = paused;
            if (!paused)
            {
                EnsurePassthrough();
                ConfigureCamera();
            }
        }

        private void OnFlowChanged(ExperienceState from, ExperienceState to)
        {
            switch (to)
            {
                case ExperienceState.Open:
                    book.ShowBlankPage(SeedCards(), Flow.LastError);
                    break;
                case ExperienceState.Thinking:
                    book.ShowThinking(Flow.Seed);
                    break;
                case ExperienceState.Living:
                    director.Running = true;
                    // The title is the model's words: shown as written, never as markup.
                    if (from == ExperienceState.Reading) book.CloseChronicle(ModelText.Safe(Flow.World?.title));
                    else book.ShowLiving(ModelText.Safe(Flow.World?.title));
                    break;
                case ExperienceState.Reading:
                    director.Running = false;
                    book.ShowChronicle(Chronicle);
                    break;
            }
        }

        private List<string> SeedCards()
        {
            var cards = new List<string>();
            foreach (var w in _showcase) if (!string.IsNullOrEmpty(w.seed)) cards.Add(w.seed);
            return cards;
        }

        private void OnIntent(PlayerIntent intent)
        {
            Learn(intent.Kind);
            switch (Flow.State)
            {
                case ExperienceState.Closed:
                    if (intent.Kind == IntentKind.OpenChronicle)
                    {
                        Flow.OpenBook(); // a pinch on the cover opens the book
                        PageSound();
                    }
                    break;

                case ExperienceState.Open:
                    if (intent.Kind == IntentKind.PickCard)
                    {
                        if (sound != null) sound.Tick(book.transform.position);
                        Submit(intent.Target.Id);
                    }
                    else if (intent.Kind == IntentKind.StartWriting) OpenKeyboard();
                    break;

                case ExperienceState.Living:
                    OnLivingIntent(intent);
                    break;

                case ExperienceState.Reading:
                    if (intent.Kind == IntentKind.NewWorld) { book.NextChroniclePage(-1); PageSound(); } // swipe turns back through history
                    else if (intent.Kind == IntentKind.OpenChronicle) { Flow.CloseChronicle(); PageSound(); } // pinch the atlas again to close
                    break;
            }
        }

        private void OnLivingIntent(PlayerIntent intent)
        {
            var day = director.Simulation != null ? director.Simulation.Day : 1;
            switch (intent.Kind)
            {
                case IntentKind.Whisper:
                {
                    var view = director.FindVillager(intent.Target.Id);
                    if (view == null) return;
                    _whisperFor = intent.Target.Id;
                    var cards = PlainAll(WhisperCards.For(view.State.Plan, director.Simulation.World.villagers, day, director.Simulation.World));
                    // Hung on the island above where the villager stands now, not on the villager: a card that
                    // walks off with them is hard to pinch.
                    var island = director.island.transform;
                    var above = island.InverseTransformPoint(view.transform.position) + new Vector3(0f, director.island.CellSize * 4f, 0f);
                    book.ShowCards(cards, island, above, stack: true);
                    break;
                }
                case IntentKind.PickCard:
                {
                    var view = _whisperFor != null ? director.FindVillager(_whisperFor) : null;
                    book.ClearCards();
                    if (view == null) return;
                    if (sound != null) sound.Scratch(view.transform.position);
                    var target = new HandTarget { Kind = TargetKind.Villager, Id = view.State.Plan.id, Name = view.State.Plan.name };
                    var description = GestureRouter.DescribeWhisper(target, intent.Target.Id);
                    Tell(description, day);
                    Believe(IntentKind.Whisper, day);
                    _whisperFor = null;
                    break;
                }
                case IntentKind.Inspect:
                {
                    var view = director.FindVillager(intent.Target.Id);
                    if (view != null)
                    {
                        if (!string.IsNullOrWhiteSpace(view.State.Thought)) view.Speak($"<i>{ModelText.Safe(view.State.Thought)}</i>");
                        break;
                    }
                    var world = director.CurrentWorld;
                    var plan = world?.structures?.Find(s => s.id == intent.Target.Id);
                    var anchor = plan != null ? director.island.FindStructure(plan.id) : null;
                    var text = ModelText.Plain(StructureCard.For(plan, world?.villagers));
                    if (anchor != null && text != null)
                    {
                        _whisperFor = null;
                        book.ShowCards(new[] { text }, anchor, new Vector3(0f, director.island.CellSize * 3f, 0f), stack: true);
                    }
                    break;
                }
                case IntentKind.Rain:
                {
                    var at = director.island.transform.TransformPoint(director.island.CellToLocal(intent.Target.Cell));
                    weather?.Rain(at);
                    if (sound != null) sound.Rain(at, weather != null ? weather.seconds : 6f);
                    Tell(intent.WorldDescription, day);
                    Believe(IntentKind.Rain, day);
                    break;
                }
                case IntentKind.Sun:
                    weather?.Sun();
                    if (sound != null) sound.Sun(director.island.transform.position);
                    Tell(intent.WorldDescription, day);
                    Believe(IntentKind.Sun, day);
                    break;
                case IntentKind.PlaceGift:
                    Tell(intent.WorldDescription, day);
                    Believe(IntentKind.PlaceGift, day);
                    break;
                case IntentKind.TimeScrub:
                    director.FastForward(intent.Amount);
                    Believe(IntentKind.TimeScrub, day);
                    break;
                case IntentKind.OpenChronicle when intent.Target.Id != BookView.NewPageId:
                    Flow.OpenChronicle();
                    PageSound();
                    break;
                case IntentKind.OpenChronicle: // a pinch on the "New page" ribbon
                case IntentKind.NewWorld:
                    PageSound();
                    director.Clear();
                    Chronicle.Add(day, "The page turned.", byPlayer: true);
                    Flow.NewWorld();
                    break;
            }
        }

        private void PageSound()
        {
            if (sound != null && book != null) sound.PageTurn(book.transform.position);
        }

        /// <summary>Something the player did that the villagers should notice and the chronicle should keep.</summary>
        private void Tell(string description, int day)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            director.PlayerAction(description);
            Chronicle.Add(day, ModelText.Plain(description), byPlayer: true); // may carry villager names the model wrote
        }

        /// <summary>Card texts double as the card's id, so they are made tag-free rather than wrapped.</summary>
        private static List<string> PlainAll(IList<string> texts)
        {
            var plain = new List<string>(texts != null ? texts.Count : 0);
            if (texts != null) foreach (var t in texts) plain.Add(ModelText.Plain(t));
            return plain;
        }

        /// <summary>The player's gaze: a villager notices, is stared at, or is let go.</summary>
        private void OnGaze(GazeEvent e)
        {
            if (Flow.State != ExperienceState.Living || director.Simulation == null) return;
            var view = director.FindVillager(e.Id);
            if (view == null) return;
            var day = director.Simulation.Day;
            switch (e.Moment)
            {
                case GazeMoment.Noticed:
                    view.SetWatched(true);
                    Learn(IntentKind.Watch);
                    break;
                case GazeMoment.Stared:
                    Tell($"The giant looked at {view.State.Plan.name} for a long time.", day);
                    Believe(IntentKind.Watch, day);
                    break;
                case GazeMoment.LookedAway:
                    view.SetWatched(false);
                    break;
            }
        }

        /// <summary>Count a deed toward the village's faith; a new tenet goes into the chronicle and the village mind.</summary>
        private void Believe(IntentKind deed, int day)
        {
            var tenet = director.Faith.Record(deed, day);
            if (tenet != null) director.VillageDid(tenet);
        }

        private void Submit(string seed)
        {
            if (!Flow.SubmitSeed(seed))
            {
                book.ShowBlankPage(SeedCards(), Flow.LastError);
                return;
            }
            var showcase = _showcase.Find(w => w.seed == Flow.Seed);
            if (showcase != null)
            {
                // Showcase seeds open instantly and offline: the judge path never depends on the network.
                Flow.WorldArrived(showcase);
                director.StartFromShowcase(showcase);
            }
            else
            {
                StartFromRelay(Flow.Seed);
            }
        }

        private System.Action<CreationSequence, float> _firstFrame;

        private void StartFromRelay(string seed)
        {
            // The director only raises WorldReady after the creation moment, so the flow moves to Creating
            // on the first creation frame instead.
            DropFirstFrameHandler();
            _firstFrame = (s, t) =>
            {
                DropFirstFrameHandler();
                if (Flow.State == ExperienceState.Thinking) Flow.WorldArrived(director.CurrentWorld);
            };
            director.CreationProgress += _firstFrame;
            director.StartFromSeed(seed, _showcase.Count > 0 ? _showcase[0] : null);
        }

        private void DropFirstFrameHandler()
        {
            if (_firstFrame != null) director.CreationProgress -= _firstFrame;
            _firstFrame = null;
        }

        private void OpenKeyboard()
        {
            if (!TouchScreenKeyboard.isSupported) return;
            _keyboard = TouchScreenKeyboard.Open("", TouchScreenKeyboardType.Default, false, false, false, false, "One sentence: what world should rise?", SeedText.MaxLength);
        }

        /// <summary>The player did something the coach teaches: stop teaching it (and remember it, if rememberCoaching).</summary>
        private void Learn(IntentKind kind)
        {
            if (_coach == null) return;
            var before = _coach.Learned.Count;
            _coach.Observe(kind);
            if (_coach.Learned.Count == before || !rememberCoaching) return;
            try
            {
                PlayerPrefs.SetString(LearnedKey, string.Join(",", _coach.Learned));
                PlayerPrefs.Save();
            }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not save onboarding progress: {e.Message}"); }
        }

        /// <summary>Drops progress an earlier build saved, so a fresh launch really starts fresh.</summary>
        private static void ForgetLearned()
        {
            try { if (PlayerPrefs.HasKey(LearnedKey)) { PlayerPrefs.DeleteKey(LearnedKey); PlayerPrefs.Save(); } }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not reset onboarding progress: {e.Message}"); }
        }

        private static List<CoachStep> LoadLearned()
        {
            var learned = new List<CoachStep>();
            var saved = PlayerPrefs.GetString(LearnedKey, "");
            foreach (var part in saved.Split(','))
                if (System.Enum.TryParse(part, out CoachStep step)) learned.Add(step);
            return learned;
        }

        /// <summary>Until the first hand or controller is seen, ask for hands after a few seconds of nothing.</summary>
        private void WatchForHands()
        {
            if (_handsSeen || gestures == null) return;
            if (gestures.AnyHandsTracked)
            {
                _handsSeen = true;
                _coach?.SetHandsMissing(false);
                return;
            }
            if (!UnityEngine.XR.XRSettings.isDeviceActive) return; // the editor's mouse needs no hands
            _noHandsFor += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_noHandsFor >= handsHintAfter) _coach?.SetHandsMissing(true);
        }

        /// <summary>Tells the book the village's day when it changes.</summary>
        private void ShowDay()
        {
            var sim = director != null ? director.Simulation : null;
            if (sim == null) { _shownDay = 0; return; } // the book clears the day between worlds; show it again on the next
            if (sim.Day == _shownDay) return;
            _shownDay = sim.Day;
            if (book != null) book.SetDay(_shownDay);
        }

        private void Update()
        {
            WatchForHands();
            ShowDay();
            _coach?.Update(Time.deltaTime, Coach.Teachable(_coach.Step, Flow.State));
            if (_keyboard == null) return;
            if (_keyboard.status == TouchScreenKeyboard.Status.Done)
            {
                var text = _keyboard.text;
                _keyboard = null;
                if (Flow.State == ExperienceState.Open) Submit(text);
            }
            else if (_keyboard.status == TouchScreenKeyboard.Status.Canceled || _keyboard.status == TouchScreenKeyboard.Status.LostFocus)
            {
                _keyboard = null;
            }
        }
    }
}
