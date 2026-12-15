using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Book;
using Worldsmith.Core;
using Worldsmith.Core.Chronicle;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Text;
using Worldsmith.Input;
using Worldsmith.World;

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

        private Coach _coach;
        private CoachingMemory _memory;
        [Tooltip("Open the book straight away instead of waiting for a pinch on the cover.")]
        public bool openOnStart = true;
        [Tooltip("Remember across launches which interactions the player already knows. Off: every launch (every judge) is coached from the start.")]
        public bool rememberCoaching = false;
        [Tooltip("Seconds with no hands or controllers seen before the book asks the player to hold their hands up (again, whenever they vanish).")]
        public float handsHintAfter = 4f;
        [Tooltip("Seconds the creation moment may take before the app gives up on it and returns to the blank page.")]
        public float creationWatchdogSeconds = 20f;
        [Tooltip("Camera clip planes for a tabletop world: close enough for hands, far enough for the room.")]
        public float nearClip = 0.05f;
        public float farClip = 20f;

        public ExperienceFlow Flow { get; } = new ExperienceFlow();
        public ChronicleBook Chronicle { get; } = new ChronicleBook(charsPerLine: 20, linesPerPage: 9); // fits the 0.29 body text

        private readonly List<WorldSpec> _showcase = new List<WorldSpec>();
        private readonly QuillKeyboard _quill = new QuillKeyboard();
        // Turning to a new page throws the living world away, so it takes two presses within 3 s.
        private readonly ConfirmGate _newPage = new ConfirmGate(3f);
        private string _whisperFor;
        private readonly HandsWatch _hands = new HandsWatch();
        private float _creatingFor = -1f;
        private bool _toldTimeRunsForward;
        private int _shownDay;

        private void Awake()
        {
            HeadsetSetup.ConfigureCamera(nearClip, farClip);
            if (!TryGetComponent(out AppPause pause)) pause = gameObject.AddComponent<AppPause>();
            pause.app = this;
        }

        private IEnumerator Start()
        {
            // PICO's flow: turn see-through on in Start (the XR session is up by now) and again on every resume.
            HeadsetSetup.EnsurePassthrough("launch");
            // Spatial data (the room scan) and eye tracking: asked now, on the blank page, not mid-creation.
            HeadsetPermissions.RequestAtLaunch();
            HeadsetSetup.RequestRefreshRate(90f);
            // The bootstrap wires these three; without them nothing can happen, so say exactly which is
            // missing once instead of throwing on every frame.
            if (director == null || book == null || gestures == null)
            {
                Debug.LogError($"[Worldsmith] Not started: missing {(director == null ? "director " : "")}{(book == null ? "book " : "")}{(gestures == null ? "gestures" : "")}".TrimEnd());
                enabled = false;
                yield break;
            }

            yield return ShowcaseLibrary.LoadAll(worlds => _showcase.AddRange(worlds));
            HeadsetSetup.ConfigureCamera(nearClip, farClip); // again, in case the XR camera came up after Awake

            if (book != null && director != null && director.island != null && book.IslandAnchor != null)
            {
                director.island.transform.SetParent(book.IslandAnchor, false);
                director.island.transform.localPosition = Vector3.zero;
            }

            Flow.Changed += OnFlowChanged;
            gestures.Intent += OnIntent;
            gestures.SwipeReference = book.transform; // a page swipe is a sweep across the book, left to right or back
            if (gaze != null) gaze.Moment += OnGaze;

            _memory = new CoachingMemory(rememberCoaching);
            _coach = new Coach(_memory.Load());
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

        /// <summary>The app came back from a pause (AppPause calls this): passthrough and the camera are set again.</summary>
        public void Resumed()
        {
            HeadsetSetup.EnsurePassthrough("resume");
            HeadsetSetup.ConfigureCamera(nearClip, farClip);
        }

        private List<string> _whisperCards;

        private void OnFlowChanged(ExperienceState from, ExperienceState to)
        {
            book.SetLiving(to == ExperienceState.Living);
            _creatingFor = to == ExperienceState.Creating ? 0f : -1f;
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
            // The chronicle and a new page are learned only when they really happen (a pinch on the atlas
            // or a first swipe does neither), and a backwards stretch moves no time.
            if (intent.Kind != IntentKind.OpenChronicle && intent.Kind != IntentKind.NewWorld
                && !(intent.Kind == IntentKind.TimeScrub && intent.Amount < 0f))
                Learn(intent.Kind);
            // A new page needs two presses in a row; anything else in between starts it over.
            if (!WantsNewPage(intent)) _newPage.Disarm();

            switch (Flow.State)
            {
                case ExperienceState.Closed:
                    if (intent.Kind == IntentKind.OpenChronicle) { Flow.OpenBook(); PageSound(); } // a pinch on the cover opens the book
                    break;

                case ExperienceState.Open:
                    if (intent.Kind == IntentKind.PickCard) { if (sound != null) sound.Tick(book.transform.position); Submit(intent.Target.Id); }
                    else if (intent.Kind == IntentKind.StartWriting) OpenKeyboard();
                    break;

                case ExperienceState.Living:
                    OnLivingIntent(intent);
                    break;

                case ExperienceState.Reading:
                    if (intent.Kind == IntentKind.NewWorld) { book.NextChroniclePage(-1); PageSound(); } // swipe turns back through history
                    else if (intent.Kind == IntentKind.OpenChronicle && intent.Target.Id == BookView.NewPageId) RequestNewPage();
                    else if (intent.Kind == IntentKind.OpenChronicle) { Flow.CloseChronicle(); PageSound(); } // pinch the ribbon or the page to close
                    break;
            }
        }

        /// <summary>Whether this intent asks for a new page in the current state.</summary>
        private bool WantsNewPage(PlayerIntent intent)
        {
            var ribbon = intent.Kind == IntentKind.OpenChronicle && intent.Target.Id == BookView.NewPageId;
            if (Flow.State == ExperienceState.Living) return ribbon || intent.Kind == IntentKind.NewWorld;
            if (Flow.State == ExperienceState.Reading) return ribbon;
            return false;
        }

        /// <summary>
        /// A swipe, a pinch on the "New page" ribbon or B/Y. The first only arms it and says how to go on;
        /// a second within 3 s turns the page and clears the world.
        /// </summary>
        private void RequestNewPage()
        {
            if (!_newPage.Press(Time.unscaledTime))
            {
                book.ShowNote(gestures.UsingControllers ? AppNotes.NewPageControllers : AppNotes.NewPage);
                if (sound != null) sound.Tick(book.transform.position);
                return;
            }
            var day = director.Simulation != null ? director.Simulation.Day : 1;
            PageSound();
            director.Clear();
            Chronicle.Add(day, "The page turned.", byPlayer: true);
            Flow.NewWorld();
            _coach?.Observe(CoachStep.NewPage);
            SaveLearned();
        }

        private const float InspectSeconds = 7f;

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
                    _whisperCards = cards;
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
                    // The card's place in the stack is its intent (help, mischief, wonder): the villager acts on it.
                    var index = _whisperCards != null ? _whisperCards.IndexOf(intent.Target.Id) : -1;
                    if (index >= 0) director.Simulation?.RecordWhisper(view.State.Plan.id, intent.Target.Id, WhisperCards.IntentAt(index));
                    _whisperCards = null;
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
                        // A building's note is a glance, not a question: it folds away by itself so it never hangs over the village.
                        book.ShowCards(new[] { text }, anchor, new Vector3(0f, director.island.CellSize * 3f, 0f), stack: true, linger: InspectSeconds);
                    }
                    break;
                }
                case IntentKind.Rain:
                {
                    var at = director.island.CellToWorld(intent.Target.Cell); // the island stands on struts above the page
                    weather?.Rain(at);
                    if (sound != null) sound.Rain(at, weather != null ? weather.seconds : 6f);
                    Tell(intent.WorldDescription, day, intent.Target.Cell);
                    Believe(IntentKind.Rain, day);
                    break;
                }
                case IntentKind.Sun:
                    weather?.Sun();
                    if (sound != null) sound.Sun(director.island.transform.position);
                    Tell(intent.WorldDescription, day, intent.Target.Cell);
                    Believe(IntentKind.Sun, day);
                    break;
                case IntentKind.PlaceGift:
                    Tell(intent.WorldDescription, day, intent.Target.Cell);
                    Believe(IntentKind.PlaceGift, day);
                    break;
                case IntentKind.TimeScrub:
                    if (intent.Amount < 0f)
                    {
                        // Hands pushed together: nothing happens, so say why, once.
                        if (!_toldTimeRunsForward) { _toldTimeRunsForward = true; book.ShowNote(AppNotes.TimeForward); }
                        break;
                    }
                    director.FastForward(intent.Amount);
                    Believe(IntentKind.TimeScrub, day);
                    break;
                case IntentKind.OpenChronicle when intent.Target.Id == BookView.ChronicleId:
                    // Only the Chronicle ribbon opens it: a pinch on the page around the island is not a request.
                    Flow.OpenChronicle();
                    PageSound();
                    _coach?.Observe(CoachStep.Chronicle);
                    SaveLearned();
                    break;
                case IntentKind.OpenChronicle when intent.Target.Id == BookView.NewPageId:
                case IntentKind.NewWorld:
                    RequestNewPage();
                    break;
                case IntentKind.OpenChronicle:
                    break; // the atlas page itself: nothing to do
            }
        }

        private void PageSound()
        {
            if (sound != null && book != null) sound.PageTurn(book.transform.position);
        }

        /// <summary>Something the player did that the villagers should notice and the chronicle should keep.</summary>
        private void Tell(string description, int day, Cell? at = null)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            if (at.HasValue) director.PlayerAction(description, at.Value);
            else director.PlayerAction(description);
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
            if (tenet == null) return;
            director.VillageDid(tenet);
            _coach?.NoteBelief(); // the village wrote about the player: time to show them the chronicle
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
            if (!QuillKeyboard.Supported)
            {
                book.ShowNote(AppNotes.NoKeyboard);
                return;
            }
            // Without the relay a typed sentence cannot grow its own world; say so before the player writes one.
            if (!director.RelayAvailable) book.ShowNote(AppNotes.OfflineQuill);
            _quill.Open();
        }

        /// <summary>The player did something the coach teaches: stop teaching it (and remember it, if rememberCoaching).</summary>
        private void Learn(IntentKind kind)
        {
            if (_coach == null) return;
            var before = _coach.Learned.Count;
            _coach.Observe(kind);
            if (_coach.Learned.Count != before) SaveLearned();
        }

        private void SaveLearned()
        {
            if (_coach != null && _memory != null) _memory.Save(_coach.Learned);
        }

        /// <summary>
        /// If the creation moment has not finished well after it began (a build that threw, a lost coroutine),
        /// give up on it: back to the blank page with a word, rather than a book that never opens.
        /// </summary>
        private void WatchCreation()
        {
            if (Flow.State != ExperienceState.Creating || _creatingFor < 0f || director.Paused) return;
            _creatingFor += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_creatingFor < creationWatchdogSeconds) return;
            _creatingFor = -1f;
            Debug.LogWarning($"[Worldsmith] The creation moment did not finish within {creationWatchdogSeconds:0} s; returning to the blank page.");
            DropFirstFrameHandler();
            director.Clear();
            Flow.WorldFailed(AppNotes.CreationStuck);
            book.ShowNote(AppNotes.CreationStuck);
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
            _hands.Update(gestures, _coach, Flow.State, handsHintAfter);
            WatchCreation();
            ShowDay();
            _coach?.Update(Time.deltaTime, Coach.Teachable(_coach.Step, Flow.State));
            if (_quill.TryTake(out var text) && Flow.State == ExperienceState.Open) Submit(text);
        }
    }
}
