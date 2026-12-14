using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Book;
using Worldsmith.Core;
using Worldsmith.Core.Chronicle;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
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

        private const string LearnedKey = "worldsmith.coach.learned";
        private Coach _coach;
        [Tooltip("Open the book straight away instead of waiting for a pinch on the cover.")]
        public bool openOnStart = true;

        public ExperienceFlow Flow { get; } = new ExperienceFlow();
        public ChronicleBook Chronicle { get; } = new ChronicleBook();

        private readonly List<WorldSpec> _showcase = new List<WorldSpec>();
        private TouchScreenKeyboard _keyboard;
        private string _whisperFor;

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

            if (book != null && director != null && director.island != null && book.IslandAnchor != null)
            {
                director.island.transform.SetParent(book.IslandAnchor, false);
                director.island.transform.localPosition = Vector3.zero;
            }

            Flow.Changed += OnFlowChanged;
            gestures.Intent += OnIntent;
            if (gaze != null) gaze.Moment += OnGaze;

            _coach = new Coach(LoadLearned());
            _coach.HintChanged += hint => { if (coachView != null) coachView.Show(hint); };
            director.CreationProgress += (seq, t) => book.ShowCreation(seq, t);
            director.CreationFinished += () => Flow.CreationFinished();
            director.WorldFailed += message => { DropFirstFrameHandler(); Flow.WorldFailed(message); };
            director.ChronicleLine += line => Chronicle.Add(director.Simulation != null ? director.Simulation.Day : 1, line);
            director.Status += message => Debug.Log($"[Worldsmith] {message}");

            book.ShowClosed();
            if (openOnStart) Flow.OpenBook();
        }

        private void OnDestroy()
        {
            // Views can outlive the app on a scene reload; leave none of them holding this object.
            Flow.Changed -= OnFlowChanged;
            if (gestures != null) gestures.Intent -= OnIntent;
            if (gaze != null) gaze.Moment -= OnGaze;
            if (director != null) DropFirstFrameHandler();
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
                    if (from == ExperienceState.Reading) book.CloseChronicle(Flow.World?.title);
                    else book.ShowLiving(Flow.World?.title);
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
                    if (intent.Kind == IntentKind.OpenChronicle) Flow.OpenBook(); // a pinch on the cover opens the book
                    break;

                case ExperienceState.Open:
                    if (intent.Kind == IntentKind.PickCard) Submit(intent.Target.Id);
                    else if (intent.Kind == IntentKind.StartWriting) OpenKeyboard();
                    break;

                case ExperienceState.Living:
                    OnLivingIntent(intent);
                    break;

                case ExperienceState.Reading:
                    if (intent.Kind == IntentKind.NewWorld) book.NextChroniclePage(-1);       // swipe turns back through history
                    else if (intent.Kind == IntentKind.OpenChronicle) Flow.CloseChronicle(); // pinch the atlas again to close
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
                    var cards = WhisperCards.For(view.State.Plan, director.Simulation.World.villagers, day, director.Simulation.World);
                    book.ShowCards(cards, view.transform, new Vector3(0f, director.island.CellSize * 4f, 0f), stack: true);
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
                        if (!string.IsNullOrWhiteSpace(view.State.Thought)) view.Speak($"<i>{view.State.Thought}</i>");
                        break;
                    }
                    var world = director.CurrentWorld;
                    var plan = world?.structures?.Find(s => s.id == intent.Target.Id);
                    var anchor = plan != null ? director.island.FindStructure(plan.id) : null;
                    var text = StructureCard.For(plan, world?.villagers);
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
                case IntentKind.OpenChronicle:
                    Flow.OpenChronicle();
                    break;
                case IntentKind.NewWorld:
                    director.Clear();
                    Chronicle.Add(day, "The page turned.", byPlayer: true);
                    Flow.NewWorld();
                    break;
            }
        }

        /// <summary>Something the player did that the villagers should notice and the chronicle should keep.</summary>
        private void Tell(string description, int day)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            director.PlayerAction(description);
            Chronicle.Add(day, description, byPlayer: true);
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

        /// <summary>The player did something the coach teaches: stop teaching it, and remember across sessions.</summary>
        private void Learn(IntentKind kind)
        {
            if (_coach == null) return;
            var before = _coach.Learned.Count;
            _coach.Observe(kind);
            if (_coach.Learned.Count == before) return;
            try
            {
                PlayerPrefs.SetString(LearnedKey, string.Join(",", _coach.Learned));
                PlayerPrefs.Save();
            }
            catch (System.Exception e) { Debug.LogWarning($"[Worldsmith] Could not save onboarding progress: {e.Message}"); }
        }

        private static List<CoachStep> LoadLearned()
        {
            var learned = new List<CoachStep>();
            var saved = PlayerPrefs.GetString(LearnedKey, "");
            foreach (var part in saved.Split(','))
                if (System.Enum.TryParse(part, out CoachStep step)) learned.Add(step);
            return learned;
        }

        private void Update()
        {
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
