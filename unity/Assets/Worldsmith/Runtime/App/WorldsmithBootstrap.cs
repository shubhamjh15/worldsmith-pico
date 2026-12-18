using UnityEngine;
using UnityEngine.XR;
using Worldsmith.Book;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Room;
using Worldsmith.Input;
using Worldsmith.Net;
using Worldsmith.World;

namespace Worldsmith.App
{
    /// <summary>
    /// Builds the whole experience at runtime from one component, so the scene only needs an XR Origin
    /// (from the PICO setup) and an empty object with this on it. Put it where the book should lie,
    /// e.g. on a table anchor about 0.75 m in front of the player.
    /// Optional: a RelaySettings asset in a Resources folder turns on live AI worlds; without it the
    /// Showcase worlds run fully offline.
    /// </summary>
    public sealed class WorldsmithBootstrap : MonoBehaviour
    {
        [Tooltip("XR Origin from the PICO setup. Hand, eye and anchor poses are read relative to its Camera Offset (the camera's parent).")]
        public Transform xrOrigin;
        [Tooltip("Optional. Loaded from Resources/RelaySettings when empty.")]
        public RelaySettings relaySettings;
        public Material paperMaterial;
        public Material inkMaterial;
        public Material particleMaterial;
        public Light sun;
        [Tooltip("Move the book in front of the player once head tracking starts, again when hands first appear (before a world is living) and whenever the headset is recentred.")]
        public bool placeInView = true;
        [Tooltip("Metres in front of the head, along the floor. Clamped to 0.45-0.65 so a seated player can reach it.")]
        public float viewDistance = 0.6f;
        [Tooltip("Metres below eye level: about 30 degrees down, where a book on a table naturally sits. Clamped to 0.30-0.45.")]
        public float viewDrop = 0.36f;
        [Tooltip("Rest the book on the nearest scanned table top within reach, when the room scan has one.")]
        public bool snapToTable = true;

        /// <summary>Seated-friendly reach: the book is never further or lower than a seated player can use.</summary>
        public const float MinDistance = 0.45f, MaxDistance = 0.65f, MinDrop = 0.30f, MaxDrop = 0.45f;
        /// <summary>A scanned table counts as within reach when its top is this far from the head-relative spot.</summary>
        public const float TableReach = 0.35f;

        public WorldsmithApp App { get; private set; }

        private Camera _camera;
        private GestureInput _gestures;
        private RoomSense _room;
        private bool _placed;
        private bool _handsSeen;
        private bool _recentred;
        private readonly System.Collections.Generic.List<XRInputSubsystem> _inputs = new System.Collections.Generic.List<XRInputSubsystem>();
        private Coroutine _glide;

        private System.Collections.IEnumerator Start()
        {
            StartCoroutine(ReportInputs());
            if (!placeInView) yield break;
            // Wait for real head tracking (the camera rises off the floor), at most two seconds.
            _camera = xrOrigin != null ? xrOrigin.GetComponentInChildren<Camera>(true) : Camera.main;
            for (var t = 0f; t < 2f && (_camera == null || _camera.transform.localPosition.y < 0.3f); t += Time.unscaledDeltaTime)
                yield return null;
            if (_camera == null) yield break;
            PlaceInView(glide: false);
            _placed = true;

            // Recentring moves the tracking origin under the book: put the book back in front of the player.
            SubsystemManager.GetSubsystems(_inputs);
            foreach (var input in _inputs) input.trackingOriginUpdated += OnTrackingOriginUpdated;
        }

        /// <summary>
        /// One log line a few seconds after launch saying which inputs are live, so a logcat from a test run
        /// shows whether hands, controllers and eye tracking came up: adb logcat -s Unity | grep Inputs
        /// </summary>
        private System.Collections.IEnumerator ReportInputs()
        {
            yield return new WaitForSecondsRealtime(5f);
            var handsRunning = false;
#if WS_XR_HANDS
            var handSubsystems = new System.Collections.Generic.List<UnityEngine.XR.Hands.XRHandSubsystem>();
            SubsystemManager.GetSubsystems(handSubsystems);
            foreach (var h in handSubsystems) if (h.running) handsRunning = true;
#endif
            var devices = new System.Collections.Generic.List<InputDevice>();
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.TrackedDevice, devices);
            var controllers = devices.Count;
            var gaze = App != null && App.gaze != null && App.gaze.UsingEyes ? "eyes" : "head";
            var tracked = _gestures != null && _gestures.AnyHandsTracked;
            Debug.Log($"[Worldsmith] Inputs: hand subsystem running={handsRunning}, hands or controllers tracked={tracked}, controllers={controllers}, gaze={gaze}, XR device active={XRSettings.isDeviceActive}.");
        }

        private void OnDestroy()
        {
            foreach (var input in _inputs) if (input != null) input.trackingOriginUpdated -= OnTrackingOriginUpdated;
            _inputs.Clear();
        }

        // Raised by the XR input subsystem, possibly off the frame's usual order: just note it for Update.
        private void OnTrackingOriginUpdated(XRInputSubsystem subsystem) => _recentred = true;

        private void Update()
        {
            if (!placeInView || !_placed || _camera == null) return;
            if (_recentred)
            {
                _recentred = false;
                PlaceInView(glide: false);
            }
            // The first time hands appear the player has usually settled into how they sit: place the book for
            // that, but never under a living world, which would be pulled out from under the villagers.
            if (!_handsSeen && _gestures != null && _gestures.AnyHandsTracked)
            {
                _handsSeen = true;
                var state = App != null ? App.Flow.State : ExperienceState.Open;
                if (state == ExperienceState.Closed || state == ExperienceState.Open || state == ExperienceState.Thinking)
                    PlaceInView(glide: true);
            }
        }

        /// <summary>
        /// The book goes in front of the head, at a seated-friendly distance and drop, or onto the nearest
        /// scanned table top within reach of that spot when the room scan has one.
        /// </summary>
        private void PlaceInView(bool glide)
        {
            var head = _camera.transform;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up); // looking straight down
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            forward.Normalize();
            var distance = Mathf.Clamp(viewDistance, MinDistance, MaxDistance);
            var drop = Mathf.Clamp(viewDrop, MinDrop, MaxDrop);
            var spot = head.position + forward * distance + Vector3.down * drop;
            if (snapToTable && TryTableTop(spot, head.position, out var onTable)) spot = onTable;
            var rotation = Quaternion.LookRotation(forward, Vector3.up);

            if (_glide != null) StopCoroutine(_glide);
            _glide = null;
            if (glide && isActiveAndEnabled) _glide = StartCoroutine(Glide(spot, rotation));
            else transform.SetPositionAndRotation(spot, rotation);
        }

        /// <summary>
        /// The nearest point on a scanned table top (room scan surfaces of kind Table, not the book's own patch)
        /// to the head-relative spot, if one lies within TableReach of it and below the eyes.
        /// </summary>
        private bool TryTableTop(Vector3 spot, Vector3 eyes, out Vector3 onTable)
        {
            onTable = spot;
            var map = _room != null ? _room.Map : null;
            if (map == null || !map.IsRealRoom) return false;
            var best = float.MaxValue;
            // Table tops are axis-aligned rectangles in room space: find the closest point there, then back to world.
            var space = _room.roomSpace;
            var local = space != null ? space.InverseTransformPoint(spot) : spot;
            foreach (var s in map.Surfaces)
            {
                if (s.Kind != SurfaceKind.Table || s.Id == "table") continue; // "table" is the book's own patch
                var x = Mathf.Clamp(local.x, s.Center.x - s.HalfX, s.Center.x + s.HalfX);
                var z = Mathf.Clamp(local.z, s.Center.z - s.HalfZ, s.Center.z + s.HalfZ);
                var point = _room.ToWorld(new Vec3(x, s.Top, z));
                var d = Vector3.Distance(point, spot);
                if (d > TableReach || point.y > eyes.y - 0.15f || d >= best) continue;
                best = d;
                onTable = point;
            }
            return best < float.MaxValue;
        }

        private System.Collections.IEnumerator Glide(Vector3 to, Quaternion rotation)
        {
            var fromPos = transform.position;
            var fromRot = transform.rotation;
            for (var t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.5f)
            {
                var k = Mathf.SmoothStep(0f, 1f, t);
                transform.SetPositionAndRotation(Vector3.Lerp(fromPos, to, k), Quaternion.Slerp(fromRot, rotation, k));
                yield return null;
            }
            transform.SetPositionAndRotation(to, rotation);
            _glide = null;
        }

        private void Awake()
        {
            // Nothing in Worldsmith is simulated by physics (no rigidbodies): colliders exist only for the hands'
            // ray casts, so the physics step is skipped and casts sync moved colliders themselves.
            Physics.simulationMode = SimulationMode.Script;
            // Release builds: plain log lines without a stack trace each (collecting one costs time on every Debug.Log).
            if (!Debug.isDebugBuild) Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            // Which build this is, first in the log (WorldsmithBuild writes the stamp into the APK).
            var stamp = Resources.Load<TextAsset>("BuildStamp");
            Debug.Log($"[Worldsmith] Build {Application.version}, {(stamp != null ? stamp.text.Trim() : "an editor run (no build stamp)")}.");

            if (relaySettings == null) relaySettings = Resources.Load<RelaySettings>("RelaySettings");
            // Everything is paper: one Folio material, tinted per object.
            if (paperMaterial == null) paperMaterial = FolioMaterials.Paper;

            // Tracking space: hand joints, eye gaze and scene anchors are all reported relative to the camera's
            // parent (the XR Origin's Camera Offset, which carries the floor offset), not the XR Origin root.
            var xrCamera = xrOrigin != null ? xrOrigin.GetComponentInChildren<Camera>(true) : Camera.main;
            var trackingSpace = xrCamera != null && xrCamera.transform.parent != null ? xrCamera.transform.parent : xrOrigin;

            // Hands first, so GestureInput finds them when it is enabled.
            var hands = new GameObject("Hands");
            hands.transform.SetParent(transform, false);
#if WS_XR_HANDS
            var xr = hands.AddComponent<XRHandsSource>();
            xr.origin = trackingSpace;
#endif
#if !UNITY_ANDROID || UNITY_EDITOR
            // The mouse stands in for hands only off the headset; on the headset hands or controllers do.
            hands.AddComponent<PointerHandSource>();
#endif
            var gaze = hands.AddComponent<GazeInput>();
            var gestures = hands.AddComponent<GestureInput>();
            gestures.gaze = gaze;
            _gestures = gestures;

            var bookGo = new GameObject("Atlas");
            bookGo.transform.SetParent(transform, false);
            bookGo.SetActive(false); // let materials be assigned before BookView builds itself
            var book = bookGo.AddComponent<BookView>();
            book.paperMaterial = paperMaterial;
            book.inkMaterial = inkMaterial;
            bookGo.SetActive(true);

            var islandGo = new GameObject("Island");
            islandGo.transform.SetParent(transform, false);
            var island = islandGo.AddComponent<IslandBuilder>();
            island.paperMaterial = paperMaterial;

            var director = islandGo.AddComponent<WorldDirector>();
            director.island = island;
            director.relaySettings = relaySettings;

            // The room the village grows into. Room space is the XR Origin (floor at y = 0); scene
            // anchors arrive in tracking space, which is the camera's parent (the Camera Offset).
            var roomGo = new GameObject("Room");
            roomGo.transform.SetParent(transform, false);
            var roomSense = roomGo.AddComponent<RoomSense>();
            _room = roomSense;
            roomSense.roomSpace = xrOrigin;
            roomSense.trackingSpace = xrCamera != null ? xrCamera.transform.parent : null;
            var expansionView = roomGo.AddComponent<ExpansionView>();
            expansionView.room = roomSense;
            expansionView.paperMaterial = paperMaterial;
            expansionView.island = island;
            director.room = roomSense;
            director.expansion = expansionView;

            var weatherGo = new GameObject("Weather");
            weatherGo.transform.SetParent(islandGo.transform, false);
            weatherGo.SetActive(false);
            var weather = weatherGo.AddComponent<WeatherView>();
            weather.island = island;
            weather.particleMaterial = particleMaterial;
            weather.sun = sun;
            if (sun != null) sun.shadows = LightShadows.Soft; // the mobile pipeline asset now allows soft shadows
            weatherGo.SetActive(true);

            var day = weatherGo.AddComponent<DayCycleView>();
            day.director = director;
            day.sun = sun;
            day.weather = weather;

            var soundGo = new GameObject("Sound");
            soundGo.transform.SetParent(islandGo.transform, false);
            soundGo.SetActive(false); // director set before OnEnable subscribes
            var sound = soundGo.AddComponent<FolioAudio>();
            sound.director = director;
            soundGo.SetActive(true);

            var appGo = new GameObject("App");
            appGo.transform.SetParent(transform, false);
            App = appGo.AddComponent<WorldsmithApp>();
            App.director = director;
            App.book = book;
            App.gestures = gestures;
            App.gaze = gaze;

            var coachGo = new GameObject("Coach");
            coachGo.transform.SetParent(transform, false);
            coachGo.SetActive(false); // material set before Awake builds the slip
            var coach = coachGo.AddComponent<CoachView>();
            coach.paperMaterial = paperMaterial;
            coachGo.SetActive(true);
            App.coachView = coach;
            App.weather = weather;
            App.sound = sound;
        }
    }
}
