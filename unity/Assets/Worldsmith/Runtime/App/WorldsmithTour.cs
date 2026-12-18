using System;
using UnityEngine;
using Worldsmith.Book;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.World;

namespace Worldsmith.App
{
    /// <summary>
    /// The guided tour: the book plays itself for about a minute (GuidedTour), so an emulator, a demo table or a judge
    /// with no hands free still sees a world rise, a whisper, rain and sun, time running and the chronicle. Every move
    /// is a real gesture injected into GestureInput, so it takes the same path a pinch or a palm does. Any gesture of
    /// the player's own stops it and hands them the book, unless the tour is locked.
    ///
    /// Started by WorldsmithApp when the launch asks for it: on Android, the intent extra "tour"
    /// (adb shell am start -S -n com.shubhamjh15.worldsmith/com.unity3d.player.UnityPlayerActivity --ez tour true),
    /// elsewhere the command-line flag -tour, or the app's tourOnStart in the inspector.
    /// Locked (the extra "tourLock", --ez tourLock true, or -tourLock): the player's own gestures still reach the app but
    /// no longer stop the tour, so a stray pinch from the emulator's webcam hand simulation can't end a recording take.
    /// Every stop is logged with its reason ("[Worldsmith] Guided tour stopped: ..."), and every ignored gesture too.
    /// </summary>
    public sealed class WorldsmithTour : MonoBehaviour
    {
        public WorldsmithApp app;

        private readonly GuidedTour _tour = new GuidedTour();
        private bool _injecting;
        private IntentKind _took;      // what the last injected gesture became
        private bool _announced;
        private bool _locked;
        private int _ignored;          // player gestures the locked tour let pass
        private readonly RaycastHit[] _hits = new RaycastHit[32];

        /// <summary>True once the tour made its last move or the player took over.</summary>
        public bool Over => _tour.Over;
        /// <summary>True when a gesture of the player's own stopped the tour.</summary>
        public bool Stopped => _tour.Stopped;
        /// <summary>Moves that never took or never became possible, and were skipped.</summary>
        public int Skipped => _tour.Skipped;

        /// <summary>
        /// Whether the player's own gestures are let pass rather than stopping the tour. Set before Start, or read from
        /// the launch (LockRequested) when the tour starts.
        /// </summary>
        public bool locked;

        /// <summary>True when the tour ignores the player's own gestures (locked).</summary>
        public bool Locked => _locked;
        /// <summary>Gestures of the player's own the locked tour let pass.</summary>
        public int Ignored => _ignored;

        /// <summary>Whether this launch asked for the tour: the inspector, -tour, or the Android extra "tour".</summary>
        public static bool Requested(bool inspector) => inspector || LaunchFlag("-tour", "tour");

        /// <summary>Whether this launch asked for a locked tour: -tourLock, or the Android extra "tourLock".</summary>
        public static bool LockRequested() => LaunchFlag("-tourLock", "tourLock");

        /// <summary>A command-line flag, or on Android a boolean intent extra (--ez name true).</summary>
        private static bool LaunchFlag(string flag, string extra)
        {
            foreach (var arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase)) return true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                    return intent != null && intent.Call<bool>("getBooleanExtra", extra, false);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Worldsmith] Couldn't read the launch's {extra} extra: {e.Message}");
            }
#endif
            return false;
        }

        private void Start()
        {
            if (app == null || app.gestures == null || app.book == null || app.director == null)
            {
                Debug.LogWarning("[Worldsmith] Guided tour stopped: the app isn't set up (no gestures, book or director).");
                enabled = false;
                return;
            }
            _locked = locked || LockRequested();
            app.gestures.Intent += OnIntent;
            Debug.Log(_locked
                ? "[Worldsmith] Guided tour: the book plays itself, locked; the player's own gestures don't stop it."
                : "[Worldsmith] Guided tour: the book plays itself; any gesture of the player's own stops it.");
        }

        private void OnDestroy()
        {
            if (app != null && app.gestures != null) app.gestures.Intent -= OnIntent;
            if (enabled && !_tour.Over) Debug.Log($"[Worldsmith] Guided tour stopped: the app closed during {_tour.Current}.");
        }

        private void OnIntent(PlayerIntent intent)
        {
            if (_injecting) { _took = intent.Kind; return; }
            if (_tour.Over) return;
            if (_locked)
            {
                // Logged each time, so a take's log shows every stray gesture the lock let pass.
                _ignored++;
                Debug.Log($"[Worldsmith] Guided tour: ignored a {intent.Kind} of the player's own during {_tour.Current} (locked; {_ignored} so far).");
                return;
            }
            var during = _tour.Current;
            _tour.PlayerActed();
            Debug.Log($"[Worldsmith] Guided tour stopped: the player took over with a {intent.Kind} during {during}.");
            app.book.ShowNote(AppNotes.TourStopped);
        }

        private void Update()
        {
            if (_tour.Over) { enabled = false; return; }
            if (!_announced && app.Flow.State == ExperienceState.Open)
            {
                _announced = true;
                app.book.ShowNote(_locked ? AppNotes.TourLocked : AppNotes.TourStarted);
            }
            var waiting = _tour.Current;
            var before = _tour.Skipped;
            var move = _tour.Step(Time.unscaledDeltaTime, Ready);
            if (_tour.Skipped > before)
                Debug.LogWarning($"[Worldsmith] Guided tour: {waiting} skipped; the app wasn't ready for it in {GuidedTour.StuckSeconds:0} s (state {app.Flow.State}).");
            if (_tour.Over && !_tour.Stopped && move == TourMove.None)
            {
                Debug.Log($"[Worldsmith] Guided tour finished ({_tour.Skipped} moves skipped).");
                return;
            }
            if (move == TourMove.None) return;
            var took = Make(move);
            Debug.Log($"[Worldsmith] Guided tour: {move} {(took ? "took" : "missed")}.");
            var skipped = _tour.Skipped;
            _tour.Report(took);
            if (_tour.Skipped > skipped) Debug.LogWarning($"[Worldsmith] Guided tour: {move} skipped after {GuidedTour.MaxTries} misses.");
            if (_tour.Over && !_tour.Stopped) Debug.Log($"[Worldsmith] Guided tour finished ({_tour.Skipped} moves skipped).");
        }

        private bool Ready(TourMove move)
        {
            var state = app.Flow.State;
            var living = state == ExperienceState.Living && app.director.island != null;
            switch (move)
            {
                // A look may already have opened a world (NoInputFallback): then there is nothing to pick.
                case TourMove.PickWorld: return state == ExperienceState.Living || (state == ExperienceState.Open && SeedCard() != null);
                case TourMove.Whisper: return living && app.director.Villagers.Count > 0;
                case TourMove.PickWhisper: return living && WhisperCard() != null;
                case TourMove.Rain:
                case TourMove.Sun:
                case TourMove.Scrub: return living;
                case TourMove.OpenChronicle: return living && Ribbon(BookView.ChronicleId) != null;
                case TourMove.CloseChronicle: return state == ExperienceState.Reading && Ribbon(BookView.ChronicleId) != null;
                case TourMove.NewPage:
                case TourMove.TurnPage: return living && Ribbon(BookView.NewPageId) != null;
                // A look may have opened a world here too; otherwise the leaf has landed and the new page shows its cards.
                case TourMove.PickAnotherWorld:
                    return state == ExperienceState.Living || (state == ExperienceState.Open && !app.book.NewPageTurning && AnotherSeedCard() != null);
                default: return true;
            }
        }

        private bool Make(TourMove move)
        {
            var island = app.director.island != null ? app.director.island.transform : null;
            switch (move)
            {
                case TourMove.PickWorld:
                    if (app.Flow.State != ExperienceState.Open) return true;
                    return Pinch(SeedCard(), IntentKind.PickCard);
                case TourMove.Whisper:
                    return Pinch(Villager(island), IntentKind.Whisper);
                case TourMove.PickWhisper:
                    return Pinch(WhisperCard(), IntentKind.PickCard);
                case TourMove.Rain:
                    return Palm(island, palmUp: false, IntentKind.Rain);
                case TourMove.Sun:
                    return Palm(island, palmUp: true, IntentKind.Sun);
                case TourMove.Scrub:
                    // Hands pulled apart 25 cm: past the 5 cm arming, about six hours of village time. Both reports in one
                    // frame: the router keeps what a stretch built before arming (GestureRouterTests.TheToursScrubLandsInOneFrame).
                    Inject(new RawGesture { Gesture = Gesture.TwoHandStretch, Magnitude = GuidedTour.ScrubArm, Ray = Down(island) });
                    return Inject(new RawGesture { Gesture = Gesture.TwoHandStretch, Magnitude = GuidedTour.ScrubPull, Ray = Down(island) }) == IntentKind.TimeScrub;
                case TourMove.OpenChronicle:
                    return Pinch(Ribbon(BookView.ChronicleId), IntentKind.OpenChronicle) && app.Flow.State == ExperienceState.Reading;
                case TourMove.CloseChronicle:
                    return Pinch(Ribbon(BookView.ChronicleId), IntentKind.OpenChronicle) && app.Flow.State != ExperienceState.Reading;
                case TourMove.NewPage:
                    // The first pinch only arms the ribbon (the book asks for a second): the world stays.
                    return Pinch(Ribbon(BookView.NewPageId), IntentKind.OpenChronicle) && app.Flow.State == ExperienceState.Living;
                case TourMove.TurnPage:
                    // The second, inside the window, turns the page; a miss (the window ran out) armed it again for the retry.
                    return Pinch(Ribbon(BookView.NewPageId), IntentKind.OpenChronicle) && app.Flow.State != ExperienceState.Living;
                case TourMove.PickAnotherWorld:
                    if (app.Flow.State != ExperienceState.Open) return true;
                    return Pinch(AnotherSeedCard(), IntentKind.PickCard);
                case TourMove.Finish:
                    app.book.ShowNote(AppNotes.TourDone);
                    return true;
                default:
                    return true;
            }
        }

        private IntentKind Inject(RawGesture g)
        {
            _took = IntentKind.None;
            _injecting = true;
            try { app.gestures.Inject(g); }
            finally { _injecting = false; }
            return _took;
        }

        private bool Pinch(HandTargetable target, IntentKind expect)
        {
            if (target == null) return false;
            return Inject(new RawGesture { Gesture = Gesture.PinchTap, Ray = Toward(target) }) == expect;
        }

        private bool Palm(Transform island, bool palmUp, IntentKind expect)
        {
            if (island == null) return false;
            return Inject(new RawGesture
            {
                Gesture = Gesture.PalmOver, Ray = Down(island), PalmUp = palmUp, Magnitude = GestureRouter.PalmSeconds + 0.1f,
            }) == expect;
        }

        private static Ray Down(Transform island)
        {
            if (island == null) return new Ray(Vector3.up, Vector3.down);
            return new Ray(island.position + island.up * 0.4f, -island.up);
        }

        /// <summary>
        /// A ray a hand could pinch along: from the viewer's side, a short reach from the target; if something else is
        /// nearer along it (a roof, another card), straight down from above instead.
        /// </summary>
        private Ray Toward(HandTargetable target)
        {
            var aim = Centre(target);
            var cam = Camera.main;
            var from = cam != null ? cam.transform.position : aim + Vector3.back;
            var dir = (aim - from).sqrMagnitude > 1e-6f ? (aim - from).normalized : Vector3.forward;
            var ray = new Ray(aim - dir * 0.35f, dir);
            if (FirstAlong(ray) == target) return ray;
            var up = app.director.island != null ? app.director.island.transform.up : Vector3.up;
            var above = new Ray(aim + up * 0.3f, -up);
            return FirstAlong(above) == target ? above : ray; // the app's near-miss help may still find it
        }

        private static Vector3 Centre(HandTargetable target)
        {
            var c = target.GetComponentInChildren<Collider>();
            return c != null ? c.bounds.center : target.transform.position;
        }

        /// <summary>The first target a pinch along the ray would press; bare ground doesn't block a villager or a card.</summary>
        private HandTargetable FirstAlong(Ray ray)
        {
            Physics.SyncTransforms();
            var n = Physics.RaycastNonAlloc(ray, _hits, app.gestures.maxDistance, app.gestures.layers, QueryTriggerInteraction.Collide);
            Array.Sort(_hits, 0, n, HitOrder);
            for (var i = 0; i < n; i++)
            {
                var t = _hits[i].collider != null ? _hits[i].collider.GetComponentInParent<HandTargetable>() : null;
                if (t == null || t.kind == TargetKind.Ground) continue;
                return t;
            }
            return null;
        }

        private static readonly System.Collections.Generic.IComparer<RaycastHit> HitOrder =
            System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        /// <summary>The first Showcase world's card on the blank page (Ember Cove), or any seed card.</summary>
        private HandTargetable SeedCard()
        {
            var seed = app.FirstShowcaseSeed;
            HandTargetable any = null;
            foreach (var t in FindObjectsByType<HandTargetable>())
            {
                if (t == null || t.kind != TargetKind.Card || !t.isActiveAndEnabled) continue;
                if (seed != null && t.id == seed) return t;
                if (any == null) any = t;
            }
            return any;
        }

        /// <summary>A seed card for a world other than the first Showcase one (the tour's second world), or null.</summary>
        private HandTargetable AnotherSeedCard()
        {
            var first = app.FirstShowcaseSeed;
            foreach (var t in FindObjectsByType<HandTargetable>())
            {
                if (t == null || t.kind != TargetKind.Card || !t.isActiveAndEnabled) continue;
                if (t.id != first) return t;
            }
            return null;
        }

        /// <summary>The villager nearest the middle of the island: the one most likely in view.</summary>
        private HandTargetable Villager(Transform island)
        {
            VillagerView best = null;
            var bestAt = float.MaxValue;
            foreach (var v in app.director.Villagers)
            {
                if (v == null || !v.isActiveAndEnabled) continue;
                var at = island != null ? (v.transform.position - island.position).sqrMagnitude : 0f;
                if (at < bestAt) { best = v; bestAt = at; }
            }
            return best != null ? best.GetComponentInChildren<HandTargetable>() : null;
        }

        /// <summary>The lowest of the whisper cards hung on the island (the first of the three), or null.</summary>
        private HandTargetable WhisperCard()
        {
            var island = app.director.island != null ? app.director.island.transform : null;
            if (island == null) return null;
            CardView best = null;
            foreach (var c in FindObjectsByType<CardView>())
            {
                if (c == null || !c.isActiveAndEnabled || string.IsNullOrEmpty(c.Text) || c.transform.parent != island) continue;
                if (best == null || c.transform.localPosition.y < best.transform.localPosition.y) best = c;
            }
            return best != null ? best.GetComponentInChildren<HandTargetable>() : null;
        }

        private static HandTargetable Ribbon(string id)
        {
            foreach (var t in FindObjectsByType<HandTargetable>())
                if (t != null && t.isActiveAndEnabled && t.kind == TargetKind.Book && t.id == id) return t;
            return null;
        }
    }
}
