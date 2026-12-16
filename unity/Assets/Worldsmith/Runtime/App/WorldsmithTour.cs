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
    /// the player's own stops it and hands them the book.
    ///
    /// Started by WorldsmithApp when the launch asks for it: on Android, the intent extra "tour"
    /// (adb shell am start -S -n com.shubhamjh15.worldsmith/com.unity3d.player.UnityPlayerActivity --ez tour true),
    /// elsewhere the command-line flag -tour, or the app's tourOnStart in the inspector.
    /// </summary>
    public sealed class WorldsmithTour : MonoBehaviour
    {
        public WorldsmithApp app;

        private readonly GuidedTour _tour = new GuidedTour();
        private bool _injecting;
        private IntentKind _took;      // what the last injected gesture became
        private bool _announced;
        private readonly RaycastHit[] _hits = new RaycastHit[32];

        /// <summary>True once the tour made its last move or the player took over.</summary>
        public bool Over => _tour.Over;
        /// <summary>True when a gesture of the player's own stopped the tour.</summary>
        public bool Stopped => _tour.Stopped;
        /// <summary>Moves that never took or never became possible, and were skipped.</summary>
        public int Skipped => _tour.Skipped;

        /// <summary>Whether this launch asked for the tour.</summary>
        public static bool Requested(bool inspector)
        {
            if (inspector) return true;
            foreach (var arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, "-tour", StringComparison.OrdinalIgnoreCase)) return true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                    return intent != null && intent.Call<bool>("getBooleanExtra", "tour", false);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Worldsmith] Couldn't read the launch's tour extra: {e.Message}");
            }
#endif
            return false;
        }

        private void Start()
        {
            if (app == null || app.gestures == null || app.book == null || app.director == null) { enabled = false; return; }
            app.gestures.Intent += OnIntent;
            Debug.Log("[Worldsmith] Guided tour: the book plays itself; any gesture of the player's own stops it.");
        }

        private void OnDestroy()
        {
            if (app != null && app.gestures != null) app.gestures.Intent -= OnIntent;
        }

        private void OnIntent(PlayerIntent intent)
        {
            if (_injecting) { _took = intent.Kind; return; }
            if (_tour.Over) return;
            _tour.PlayerActed();
            Debug.Log("[Worldsmith] Guided tour stopped: the player took over.");
            app.book.ShowNote(AppNotes.TourStopped);
        }

        private void Update()
        {
            if (_tour.Over) { enabled = false; return; }
            if (!_announced && app.Flow.State == ExperienceState.Open)
            {
                _announced = true;
                app.book.ShowNote(AppNotes.TourStarted);
            }
            var move = _tour.Step(Time.unscaledDeltaTime, Ready);
            if (move == TourMove.None) return;
            var took = Make(move);
            Debug.Log($"[Worldsmith] Guided tour: {move} {(took ? "took" : "missed")}.");
            _tour.Report(took);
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
                    // Hands pulled apart 25 cm: past the 5 cm arming, about six hours of village time.
                    Inject(new RawGesture { Gesture = Gesture.TwoHandStretch, Magnitude = 0.04f, Ray = Down(island) });
                    return Inject(new RawGesture { Gesture = Gesture.TwoHandStretch, Magnitude = 0.21f, Ray = Down(island) }) == IntentKind.TimeScrub;
                case TourMove.OpenChronicle:
                    return Pinch(Ribbon(BookView.ChronicleId), IntentKind.OpenChronicle) && app.Flow.State == ExperienceState.Reading;
                case TourMove.CloseChronicle:
                    return Pinch(Ribbon(BookView.ChronicleId), IntentKind.OpenChronicle) && app.Flow.State != ExperienceState.Reading;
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
