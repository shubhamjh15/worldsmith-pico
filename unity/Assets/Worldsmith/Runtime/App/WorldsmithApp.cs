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
        [Tooltip("With a headset on and no hands or controllers seen: a 2 s look at a seed card picks it, and after 25 s of nothing the first page opens the first Showcase world (Ember Cove) by itself.")]
        public bool noInputFallback = true;
        [Tooltip("Play the guided tour at launch: the book plays itself for about a minute, and any gesture of the player's own stops it. On a headset or emulator the launch asks for it with the intent extra \"tour\"; elsewhere with -tour.")]
        public bool tourOnStart = false;
        [Tooltip("A hand or cursor passing over the Glass Reef's crystal spires rings them: the reef sings out under a glass chime. The film turns it off (its editor mouse points wherever it was left).")]
        public bool ringCrystalsOnHover = true;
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
        private string _shownDay;
        private GazeMarker _gazeMarker;     // the ring under the villager being looked at
        private VillagerView _watched;      // who has noticed the player's eyes
        private VillagerView _listening;    // who is waiting on a whisper card
        private float _hoverSoundAt = -1f;
        private readonly NoInputFallback _fallback = new NoInputFallback();
        private InkRing _lookRing;          // fills on the seed card a hands-free look rests on
        private HandTargetable _lookedAt;
        private const float HoverSoundGap = 0.08f; // a pointer sweeping over the village ticks, it doesn't buzz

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
            gestures.HoverEntered += OnHoverEntered;
            gestures.SwipeReference = book.transform; // a page swipe is a sweep across the book, left to right or back
            // The landmark's sight colliders stop the gaze's sight lines, not a pinch or a palm: those look through the
            // mountain to the ground, a villager or a card, as they always have.
            gestures.layers &= ~(1 << IslandBuilder.LandmarkLayer);
            // The volcano's smoke stops a speech slip's sight lines (BiomeDressing.SmokeLayer), never a pinch, a palm or the
            // gaze: a puff drifting past is no wall between the giant and a villager.
            gestures.layers &= ~(1 << BiomeDressing.SmokeLayer);
            if (gaze != null) gaze.layers &= ~(1 << BiomeDressing.SmokeLayer);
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
            if (WorldsmithTour.Requested(tourOnStart) && !TryGetComponent<WorldsmithTour>(out _))
                gameObject.AddComponent<WorldsmithTour>().app = this;
        }

        /// <summary>The first Showcase world (Ember Cove), the one a hands-free first page opens: the guided tour picks it too.</summary>
        private WorldSpec FirstShowcase() =>
            _showcase.Find(w => w != null && !string.IsNullOrEmpty(w.title) && w.title.IndexOf("Ember", System.StringComparison.OrdinalIgnoreCase) >= 0)
            ?? _showcase.Find(w => w != null && !string.IsNullOrEmpty(w.seed));

        /// <summary>The seed of FirstShowcase, or null.</summary>
        internal string FirstShowcaseSeed => FirstShowcase()?.seed;

        private void OnDestroy()
        {
            // Views can outlive the app on a scene reload; leave none of them holding this object.
            Flow.Changed -= OnFlowChanged;
            if (gestures != null) { gestures.Intent -= OnIntent; gestures.HoverEntered -= OnHoverEntered; }
            if (gaze != null) gaze.Moment -= OnGaze;
            if (_coach != null) _coach.HintChanged -= OnHint;
            if (_lookRing != null) Destroy(_lookRing.gameObject);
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
        private void OnHint(string hint)
        {
            if (coachView == null) return;
            coachView.Show(hint);
            if (string.IsNullOrEmpty(hint) || hint == Coach.HandsHint || _coach == null) { coachView.StopDemonstrating(); return; }
            Demonstrate(_coach.Step);
        }

        /// <summary>The ghost hand acts out the coached gesture where it should be made.</summary>
        private void Demonstrate(CoachStep step)
        {
            var island = director != null ? director.island : null;
            var centre = island != null ? island.transform.TransformPoint(Vector3.up * island.TopY) : book.transform.position;
            Vector3 at;
            VillagerView v;
            switch (step)
            {
                case CoachStep.PickCard:
                    if (book.TryGetCards(out at)) { coachView.Demonstrate(GhostGesture.Pinch, at); return; }
                    break;
                case CoachStep.Whisper:
                    if ((v = DemoVillager(centre)) != null) { coachView.Demonstrate(GhostGesture.Pinch, v.transform, v.transform.up * 0.02f); return; }
                    break;
                case CoachStep.Look:
                    if ((v = DemoVillager(centre)) != null) { coachView.Demonstrate(GhostGesture.Look, v.transform, v.HeadTop - v.transform.position); return; }
                    break;
                case CoachStep.Rain:
                    coachView.Demonstrate(GhostGesture.PalmDown, centre);
                    return;
                case CoachStep.Sun:
                    coachView.Demonstrate(GhostGesture.PalmUp, centre);
                    return;
                case CoachStep.TimeScrub:
                    coachView.Demonstrate(GhostGesture.Stretch, centre);
                    return;
                case CoachStep.Chronicle:
                    if (book.TryGetRibbon(BookView.ChronicleId, out at)) { coachView.Demonstrate(GhostGesture.Pinch, at); return; }
                    break;
                case CoachStep.NewPage:
                    // On controllers the hint is a button press, which a hand can't show.
                    if (!gestures.UsingControllers && book.TryGetRibbon(BookView.NewPageId, out at)) { coachView.Demonstrate(GhostGesture.Pinch, at); return; }
                    break;
            }
            coachView.StopDemonstrating();
        }

        /// <summary>The villager nearest the middle of the island: the easiest one to show a gesture on.</summary>
        private VillagerView DemoVillager(Vector3 centre)
        {
            if (director == null) return null;
            VillagerView best = null;
            var bestAt = float.MaxValue;
            var all = director.Villagers;
            for (int i = 0; i < all.Count; i++)
            {
                var v = all[i];
                if (v == null) continue;
                var d = (v.transform.position - centre).sqrMagnitude;
                if (d < bestAt) { bestAt = d; best = v; }
            }
            return best;
        }

        /// <summary>The pointer arrived on something that answers: the soft hover tick, never more than one a beat.</summary>
        private void OnHoverEntered(HandTargetable target)
        {
            if (sound == null || target == null) return;
            if (_hoverSoundAt >= 0f && Time.unscaledTime - _hoverSoundAt < HoverSoundGap) return;
            _hoverSoundAt = Time.unscaledTime;
            sound.Hover(target.transform.position);
        }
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
            if (from == ExperienceState.Open && to != ExperienceState.Open) _fallback.LeftFirstPage();
            book.SetLiving(to == ExperienceState.Living);
            if (sound != null) sound.BookOpen = to != ExperienceState.Closed;
            if (to != ExperienceState.Living) { ReleaseGaze(); ReleaseListener(); }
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
                    // A rainbow happens only if it is drawn, so no villager ever points at one that isn't there.
                    if (director.Simulation != null) director.Simulation.ShowRainbow = DrawRainbow;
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
            _fallback.Acted();
            // The chronicle and a new page are learned only when they really happen (a pinch on the atlas
            // or a first swipe does neither), and a backwards stretch moves no time.
            if (intent.Kind != IntentKind.OpenChronicle && intent.Kind != IntentKind.NewWorld
                && !(intent.Kind == IntentKind.TimeScrub && intent.Amount < 0f))
                Learn(intent.Kind);
            // A new page needs two presses in a row; anything else in between starts it over.
            if (!WantsNewPage(intent)) _newPage.Disarm();

            // The comfort ribbon works in every state: it turns the setting on or off and says what it does.
            if (intent.Kind == IntentKind.OpenChronicle && intent.Target.Id == BookView.ComfortId)
            {
                Comfort.Enabled = !Comfort.Enabled;
                book.ShowNote(Comfort.Enabled ? AppNotes.ComfortOn : AppNotes.ComfortOff);
                if (sound != null) sound.RibbonTick(book.transform.position);
                return;
            }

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
                if (sound != null) sound.RibbonTick(book.transform.position);
                return;
            }
            var day = director.Simulation != null ? director.Simulation.Day : 1;
            // The old page goes over on the leaf: the world is lifted off it whole, and the book keeps its words, before
            // the page clears. Round 12 (V5): the world blinked off a frame before the leaf lifted, so a blank leaf turned.
            book.LiftOldPage(director.LiftOffPage());
            // The bridge, the far table and the floor fade out as the old world goes over (round 14, V5: they blinked off
            // as the turn began).
            if (director.expansion != null) director.expansion.FadeOff(BookView.OldWorldFadeSeconds);
            director.Clear();
            Chronicle.Add(day, "The page turned.", byPlayer: true);
            // The leaf lifts off the old world's page, carrying it, and folds over, onto the new one, with a soft slide of
            // paper. The slide is the turn's sound: round 13 (A4, 1:28.6, 1:33.0) heard the page's rustle over it, its
            // crackle the highest peak above 4 kHz, so the rustle plays only when no leaf turns.
            if (Flow.NewWorld())
            {
                book.TurnToNewPage();
                if (!book.NewPageTurning) PageSound();
                else if (sound != null) sound.LeafSlide(book.transform.position);
            }
            else
            {
                book.DropOldPage();
                PageSound();
            }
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
                    ReleaseListener();
                    _whisperFor = intent.Target.Id;
                    var cards = PlainAll(WhisperCards.For(view.State.Plan, director.Simulation.World.villagers, day, director.Simulation.World));
                    _whisperCards = cards;
                    // A small fan beside the villager, tied to them by a thread; they stop and listen.
                    book.ShowWhisperFan(cards, director.island.transform, view);
                    view.SetListening(true);
                    _listening = view;
                    if (sound != null) sound.Whisper(view.HeadTop);
                    break;
                }
                case IntentKind.PickCard:
                {
                    var view = _whisperFor != null ? director.FindVillager(_whisperFor) : null;
                    if (view == null) { book.ClearCards(); ReleaseListener(); return; }
                    if (sound != null) sound.Scratch(view.transform.position);
                    var target = new HandTarget { Kind = TargetKind.Villager, Id = view.State.Plan.id, Name = view.State.Plan.name };
                    var description = GestureRouter.DescribeWhisper(target, intent.Target.Id);
                    // The card's place in the fan is its intent (help, mischief, wonder): the villager acts on it.
                    var index = _whisperCards != null ? _whisperCards.IndexOf(intent.Target.Id) : -1;
                    var colour = index >= 0 ? FolioPalette.Whisper(WhisperCards.IntentAt(index)) : FolioPalette.Paper;
                    // The picked card flies into the villager and bursts in a puff of its colour; the rest fold away.
                    if (!book.SendWhisper(intent.Target.Id, view, at => WhisperLanded(view, at, colour))) ReleaseListener();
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
                        ReleaseListener();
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
                {
                    // A folded paper parcel drops onto the spot, with a soft puff and a chime.
                    var giftAt = GiftParcel.Drop(director.island, intent.Target.Cell, FolioPalette.Wonder);
                    PaperPuff.At(giftAt, director.island.transform.up, FolioPalette.Wonder, 0.003f);
                    if (sound != null) sound.Gift(giftAt);
                    gestures.Haptic(0.5f, 0.06f);
                    Tell(intent.WorldDescription, day, intent.Target.Cell);
                    Believe(IntentKind.PlaceGift, day);
                    break;
                }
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

        /// <summary>
        /// Sun after rain: the village asks for a rainbow over where the rain fell (null for the whole village). True
        /// once the paper rainbow is standing, with its shimmer; false if it can't be drawn, and then there is none.
        /// </summary>
        private bool DrawRainbow(StructurePlan over)
        {
            if (weather == null || director == null || director.island == null) return false;
            var island = director.island;
            var place = over != null ? island.FindStructure(over.id) : null;
            if (!weather.ShowRainbow(place != null ? place.position : island.transform.position)) return false;
            var arc = weather.Rainbow;
            if (sound != null) sound.Rainbow(arc != null ? arc.Crown : island.transform.position);
            return true;
        }

        /// <summary>A whisper card reached its villager: a puff of its colour, a hop, a pop and a firm buzz.</summary>
        private void WhisperLanded(VillagerView view, Vector3 at, Color colour)
        {
            if (view == null) return;
            PaperPuff.At(at, view.transform.up, colour);
            view.Heard();
            if (sound != null) sound.Puff(at);
            if (gestures != null) gestures.Haptic(0.45f, 0.05f);
            if (_listening == view) ReleaseListener();
        }

        private void ReleaseListener()
        {
            if (_listening != null) _listening.SetListening(false);
            _listening = null;
        }

        private void ReleaseGaze()
        {
            if (_watched != null) _watched.SetWatched(false);
            _watched = null;
            if (_gazeMarker != null) _gazeMarker.Release();
        }

        private GazeMarker Marker()
        {
            if (_gazeMarker == null) _gazeMarker = new GameObject("Gaze marker").AddComponent<GazeMarker>();
            return _gazeMarker;
        }

        /// <summary>Villagers within a few steps of the one who noticed the giant look up too, briefly.</summary>
        private void GlanceNeighbours(VillagerView noticed)
        {
            var near = director.island.CellSize * 3.5f * director.island.transform.lossyScale.x;
            var near2 = near * near;
            var all = director.Villagers;
            for (int i = 0; i < all.Count; i++)
            {
                var v = all[i];
                if (v == null || v == noticed) continue;
                if ((v.transform.position - noticed.transform.position).sqrMagnitude <= near2) v.Glance();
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
                    // Seen: a hop, an ink "!" and a soft chime; a ring starts filling toward the stare;
                    // neighbours turn to look as well.
                    if (_watched != null && _watched != view) _watched.SetWatched(false);
                    view.SetWatched(true);
                    view.Notice();
                    _watched = view;
                    Marker().Follow(view.transform);
                    if (sound != null) sound.Notice(view.HeadTop);
                    GlanceNeighbours(view);
                    Learn(IntentKind.Watch);
                    break;
                case GazeMoment.Stared:
                    if (_gazeMarker != null) _gazeMarker.Stared();
                    if (sound != null) sound.Stare(view.HeadTop);
                    Tell($"The giant looked at {view.State.Plan.name} for a long time.", day);
                    Believe(IntentKind.Watch, day);
                    break;
                case GazeMoment.LookedAway:
                    view.SetWatched(false);
                    if (_watched == view) ReleaseGaze();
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
            if (sim == null) { _shownDay = null; return; } // the book clears the day between worlds; show it again on the next
            // "Day 2" by day, "Night 2" after dusk: a stretch into the evening shows in the footer too. The hour is the one
            // the light shows (a held or stretched hour included), so the footer turns with the night grade.
            var footer = Worldsmith.Core.Design.Daylight.Footer(sim.Day, DayCycleView.ShownHour(sim.Hour));
            if (footer == _shownDay) return;
            _shownDay = footer;
            if (book != null) book.SetDay(_shownDay);
        }

        /// <summary>The gaze ring fills toward the stare; a listener whose cards are gone goes back to work.</summary>
        private void FollowGaze()
        {
            if (_watched != null && _gazeMarker != null && gaze != null)
                _gazeMarker.SetProgress(gaze.Watched == _watched.State.Plan.id ? gaze.StareProgress : 0f);
            else if (_gazeMarker != null && _gazeMarker.Target != null && (_watched == null)) _gazeMarker.Release();
            if (_listening != null && !book.HasWhisperFan) ReleaseListener();
        }

        /// <summary>
        /// While the whisper cards are up and none is picked yet, no villager's speech slip shows: a slip hanging
        /// among the cards is half-hidden words beside readable ones, and the cards are what the player reads then.
        /// A slip that goes up meanwhile is taken down at once; the villager's answer comes after the pick.
        /// </summary>
        private void HushWhileWhispering()
        {
            if (_whisperFor == null || book == null || !book.HasWhisperFan) return;
            var live = VillagerView.Live;
            for (var i = live.Count - 1; i >= 0; i--)
            {
                var v = live[i];
                if (v != null && v.Speaking) HushVillager(v);
            }
        }

        /// <summary>Takes a villager's speech slip down now, as a newer speaker would (the filmed demo uses it too).</summary>
        public static void HushVillager(VillagerView v)
        {
            if (v != null) v.HideSpeech();
        }

        /// <summary>
        /// The safety net for no hands and no controllers (NoInputFallback): only with a headset on, since the
        /// editor's mouse is input of its own. On a page of seed cards, a look that rests on one card fills a ring
        /// on it and picks it after 2 s; if the first page sees nothing at all for 25 s, the first Showcase world
        /// (Ember Cove) opens by itself and the book says why. The help line says plainly that looking picks.
        /// </summary>
        private void NoInput()
        {
            var active = noInputFallback && UnityEngine.XR.XRSettings.isDeviceActive && gestures != null;
            var onCards = active && Flow.State == ExperienceState.Open && book.TryGetCards(out _);
            var tracked = !active || gestures.AnyHandsTracked;
            HandTargetable card = null;
            if (onCards && !tracked)
            {
                var cam = Camera.main;
                Ray? ray = gaze != null && gaze.Gaze.HasValue ? gaze.Gaze : (cam != null ? new Ray(cam.transform.position, cam.transform.forward) : (Ray?)null);
                if (ray.HasValue) card = GazeInput.CardAlong(ray.Value);
            }
            var step = _fallback.Step(Time.unscaledDeltaTime, tracked, onCards, card != null ? card.id : null);
            if (book != null) book.SetLookHint(step.LookPicks);
            _lookedAt = step.Dwelling != null ? card : null;
            ShowLookRing(_lookedAt, step.Progress);

            if (step.Picked != null && Flow.State == ExperienceState.Open)
            {
                Debug.Log($"[Worldsmith] No hands or controllers: a {NoInputFallback.DwellSeconds:0} s look picked \"{step.Picked}\".");
                if (sound != null) sound.Tick(book.transform.position);
                ShowLookRing(null, 0f);
                Submit(step.Picked);
            }
            else if (step.AutoOpen && Flow.State == ExperienceState.Open)
            {
                var world = FirstShowcase();
                if (world == null || string.IsNullOrEmpty(world.seed))
                {
                    Debug.LogWarning("[Worldsmith] No hands or controllers for 25 s, but no Showcase world to open.");
                    return;
                }
                Debug.Log($"[Worldsmith] No hands or controllers and nothing picked for {NoInputFallback.IdleSeconds:0} s: opening {world.title} by itself.");
                ShowLookRing(null, 0f);
                Submit(world.seed);
                book.ShowNote(ModelText.Safe(AppNotes.NoInputOpened(world.title)));
            }
        }

        /// <summary>A small vermilion ink ring on the lower edge of the card being looked at, filling toward the pick.</summary>
        private void ShowLookRing(HandTargetable card, float progress)
        {
            if (card == null)
            {
                if (_lookRing != null && _lookRing.gameObject.activeSelf) _lookRing.gameObject.SetActive(false);
                return;
            }
            if (_lookRing == null) _lookRing = InkRing.Create(null, "Look ring", OutlineShell.Vermilion); // world-sized, so unparented
            if (!_lookRing.gameObject.activeSelf) _lookRing.gameObject.SetActive(true);
            var t = card.transform;
            // The card's local space is its face in units (z toward the viewer is negative): the middle of its
            // lower edge, just in front of the face, the ring turned to face the viewer.
            _lookRing.transform.SetPositionAndRotation(t.TransformPoint(new Vector3(0f, -0.5f, -0.8f)), t.rotation * Quaternion.Euler(-90f, 0f, 0f));
            _lookRing.transform.localScale = new Vector3(0.018f, 0.0004f, 0.018f);
            _lookRing.SetFill(Mathf.Clamp01(progress));
        }

        private WorldsmithTour _tourComponent;

        /// <summary>True while a guided tour is playing the book (it adds itself to this object at launch).</summary>
        private bool TourPlaying
        {
            get
            {
                if (_tourComponent == null && !TryGetComponent(out _tourComponent)) return false;
                return !_tourComponent.Over;
            }
        }

        private void Update()
        {
            _hands.Update(gestures, _coach, Flow.State, handsHintAfter, TourPlaying);
            NoInput();
            FollowGaze();
            WatchCreation();
            ShowDay();
            RingCrystals();
            _coach?.Update(Time.deltaTime, Coach.Teachable(_coach.Step, Flow.State));
            if (_quill.TryTake(out var text) && Flow.State == ExperienceState.Open) Submit(text);
        }

        /// <summary>
        /// The Glass Reef's spires ring as a hand or cursor passes over them (BiomeDressing.RingUnder): the reef sings out
        /// from its middle spire under the glass chime, with the faintest tick in a controller. Rests a whole swell between
        /// rings (CrystalSing.RingRest). Only while the world is open on the page.
        /// </summary>
        private void RingCrystals()
        {
            var biome = director != null && director.island != null ? director.island.Biome : null;
            if (biome == null || !biome.Sings) return;
            var open = Flow.State == ExperienceState.Living || Flow.State == ExperienceState.Reading;
            if (!biome.RingUnder(ringCrystalsOnHover && open ? gestures.Pointer : null)) return;
            if (sound != null) sound.Glass(biome.SongAt);
            gestures.Haptic(0.12f, 0.03f);
        }

        // After every villager's own Update, so a slip put up this frame is down before it is drawn.
        private void LateUpdate() => HushWhileWhispering();
    }
}
