using UnityEngine;
using Worldsmith.Book;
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
        [Tooltip("XR Origin from the PICO setup. Hand poses are relative to it.")]
        public Transform xrOrigin;
        [Tooltip("Optional. Loaded from Resources/RelaySettings when empty.")]
        public RelaySettings relaySettings;
        public Material paperMaterial;
        public Material inkMaterial;
        public Material particleMaterial;
        public Light sun;
        [Tooltip("Move the book in front of the player once head tracking starts, so it is in view at launch.")]
        public bool placeInView = true;
        [Tooltip("Metres in front of the head, along the floor.")]
        public float viewDistance = 0.6f;
        [Tooltip("Metres below eye level: about 30 degrees down, where a book on a table naturally sits.")]
        public float viewDrop = 0.36f;

        public WorldsmithApp App { get; private set; }

        private System.Collections.IEnumerator Start()
        {
            if (!placeInView) yield break;
            // Wait for real head tracking (the camera rises off the floor), at most two seconds.
            var cam = xrOrigin != null ? xrOrigin.GetComponentInChildren<Camera>(true) : Camera.main;
            for (var t = 0f; t < 2f && (cam == null || cam.transform.localPosition.y < 0.3f); t += Time.unscaledDeltaTime)
                yield return null;
            if (cam == null) yield break;

            var head = cam.transform;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up); // looking straight down
            forward.Normalize();
            transform.SetPositionAndRotation(head.position + forward * viewDistance + Vector3.down * viewDrop,
                                             Quaternion.LookRotation(forward, Vector3.up));
        }

        private void Awake()
        {
            if (relaySettings == null) relaySettings = Resources.Load<RelaySettings>("RelaySettings");
            // Everything is paper: one Folio material, tinted per object.
            if (paperMaterial == null) paperMaterial = FolioMaterials.Paper;

            // Hands first, so GestureInput finds them when it is enabled.
            var hands = new GameObject("Hands");
            hands.transform.SetParent(transform, false);
#if WS_XR_HANDS
            var xr = hands.AddComponent<XRHandsSource>();
            xr.origin = xrOrigin;
#endif
            hands.AddComponent<PointerHandSource>();
            var gestures = hands.AddComponent<GestureInput>();
            var gaze = hands.AddComponent<GazeInput>();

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
            roomSense.roomSpace = xrOrigin;
            var xrCamera = xrOrigin != null ? xrOrigin.GetComponentInChildren<Camera>(true) : Camera.main;
            roomSense.trackingSpace = xrCamera != null ? xrCamera.transform.parent : null;
            var expansionView = roomGo.AddComponent<ExpansionView>();
            expansionView.room = roomSense;
            expansionView.paperMaterial = paperMaterial;
            director.room = roomSense;
            director.expansion = expansionView;

            var weatherGo = new GameObject("Weather");
            weatherGo.transform.SetParent(islandGo.transform, false);
            weatherGo.SetActive(false);
            var weather = weatherGo.AddComponent<WeatherView>();
            weather.island = island;
            weather.particleMaterial = particleMaterial;
            weather.sun = sun;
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
