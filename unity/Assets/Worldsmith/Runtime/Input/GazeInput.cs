using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Worldsmith.Core.Interaction;
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
using ByteDance.PICO.XR;
#endif

namespace Worldsmith.Input
{
    /// <summary>
    /// Eye input. Each frame it finds the villager under the player's gaze and feeds GazeAttention,
    /// which decides when a look becomes noticed, a stare, or ends. On a PICO headset with eye tracking
    /// (eye tracking on in the PICO project settings and PXR_Manager, and the permission granted) it reads
    /// PICO's combined gaze from the eye-tracking head device (PXR_Usages, as PXR_EyeTracking does);
    /// elsewhere it tries Unity XR's standard eye data. Without either it falls back to where the head
    /// points, so it works on every headset and in the emulator.
    /// </summary>
    public sealed class GazeInput : MonoBehaviour
    {
        [Tooltip("Villagers are tiny, so the gaze ray is a thin cone rather than a line.")]
        public float gazeRadius = 0.025f;
        public float maxDistance = 3f;
        [Tooltip("Layers the gaze can land on. Put villagers on their own layer and pick only it to skip everything else.")]
        public LayerMask layers = ~0;

        public event Action<GazeEvent> Moment;
        /// <summary>True while real eye tracking (not head direction) drives the gaze.</summary>
        public bool UsingEyes { get; private set; }
        public Ray? Gaze { get; private set; }
        /// <summary>The villager under the gaze this frame, or null. GestureInput uses it to help a near-miss pinch land.</summary>
        public HandTargetable RestingOn { get; private set; }
        /// <summary>Where the gaze met <see cref="RestingOn"/>.</summary>
        public Vector3 RestingPoint { get; private set; }

        /// <summary>The villager (id) holding the player's attention, once noticed; otherwise null.</summary>
        public string Watched => _attention.HasNoticed ? _attention.Target : null;
        /// <summary>0 when a villager has just noticed the player, 1 when the look has become a stare.</summary>
        public float StareProgress => _attention.StareProgress;

        private readonly GazeAttention _attention = new GazeAttention();
        private readonly List<InputDevice> _devices = new List<InputDevice>();
        // Big enough that the island, buildings and cards in the way never crowd a villager out of the results.
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        // Collider to villager (null for anything that isn't a villager), so the hierarchy is searched
        // once per collider rather than for every hit on every frame. Cleared when it grows stale.
        private readonly Dictionary<Collider, HandTargetable> _villagerOf = new Dictionary<Collider, HandTargetable>();
        private float _nextDeviceScan;
        private InputDevice _eyes;
        private bool _loggedSource, _loggedEyes;
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
        private InputDevice _picoEyes;
        private bool _picoEyeTrackingOn;
        private float _nextPicoScan;
#endif

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null) { RestingOn = null; return; }
            var eyes = PicoEyeRay(cam) ?? EyeRay(cam);
            UsingEyes = eyes.HasValue;
            LogSource();
            var ray = eyes ?? new Ray(cam.transform.position, cam.transform.forward);
            Gaze = ray;

            GestureInput.SyncPhysicsOnce();
            var villager = VillagerUnder(ray);
            RestingOn = villager;
            var e = _attention.Update(villager != null ? villager.id : null, Time.deltaTime);
            if (e.Moment != GazeMoment.None) Moment?.Invoke(e);
        }

        /// <summary>One log line when gaze first runs, and one the first time eye tracking drives it.</summary>
        private void LogSource()
        {
            if (!_loggedSource && Time.unscaledTime > 5f)
            {
                _loggedSource = true;
                Debug.Log($"[Worldsmith] Gaze: {(UsingEyes ? "eye tracking" : "head direction (no eye tracking data yet)")}.");
                _loggedEyes = UsingEyes;
            }
            else if (_loggedSource && !_loggedEyes && UsingEyes)
            {
                _loggedEyes = true;
                Debug.Log("[Worldsmith] Gaze: eye tracking.");
            }
        }

        /// <summary>
        /// PICO's own eye data: the head device that has the EyeTracking characteristic reports the combined
        /// gaze direction in head space (PXR_Usages.combineEyeVector) and whether it is valid
        /// (combinedEyePoseStatus, 1 = available). Head rotation from the same device turns it into tracking
        /// space, the camera's parent. Checked against PICO-Unity-SDK 6.3.2 (PXR_EyeTracking, PXR_Usages).
        /// Read directly rather than through PXR_EyeTracking, which logs an error every call on a headset
        /// without eye tracking.
        /// </summary>
        private Ray? PicoEyeRay(Camera cam)
        {
#if WS_PICO_XR && UNITY_ANDROID && !UNITY_EDITOR
            if (!_picoEyes.isValid)
            {
                if (Time.unscaledTime < _nextPicoScan) return null;
                _nextPicoScan = Time.unscaledTime + 2f;
                var manager = PXR_Manager.Instance;
                _picoEyeTrackingOn = manager != null && manager.eyeTracking;
                if (!_picoEyeTrackingOn) return null;
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking | InputDeviceCharacteristics.HeadMounted, _devices);
                if (_devices.Count == 0) return null;
                _picoEyes = _devices[0];
            }
            if (!_picoEyes.TryGetFeatureValue(PXR_Usages.combinedEyePoseStatus, out uint status) || status == 0) return null;
            if (!_picoEyes.TryGetFeatureValue(PXR_Usages.combineEyeVector, out Vector3 local) || local.sqrMagnitude < 1e-8f) return null;
            if (!_picoEyes.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion head)) return null;
            var dir = head * local;
            var space = cam.transform.parent;
            if (space != null) dir = space.TransformDirection(dir);
            if (dir.sqrMagnitude < 1e-8f) return null;
            return new Ray(cam.transform.position, dir.normalized);
#else
            return null;
#endif
        }

        private Ray? EyeRay(Camera cam)
        {
            if (!_eyes.isValid && Time.unscaledTime >= _nextDeviceScan)
            {
                _nextDeviceScan = Time.unscaledTime + 2f;
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, _devices);
                if (_devices.Count > 0) _eyes = _devices[0];
            }
            if (!_eyes.isValid) return null;
            if (!_eyes.TryGetFeatureValue(CommonUsages.eyesData, out Eyes eyes)) return null;
            if (!eyes.TryGetFixationPoint(out var fixation)) return null;

            // Eye data is in tracking space: the camera's parent (the XR Origin's Camera Offset).
            var space = cam.transform.parent;
            var point = space != null ? space.TransformPoint(fixation) : fixation;
            var dir = point - cam.transform.position;
            if (dir.sqrMagnitude < 1e-6f) return null;
            return new Ray(cam.transform.position, dir.normalized);
        }

        private static readonly RaycastHit[] CardHits = new RaycastHit[16];

        /// <summary>
        /// The card (a seed or whisper card) nearest along <paramref name="ray"/> within a thin cone, or null:
        /// what a look rests on when the player has no hands or controllers (WorldsmithApp's look-to-pick).
        /// Physics is synced first, so cards that just popped in are found.
        /// </summary>
        public static HandTargetable CardAlong(Ray ray, float radius = 0.008f, float maxDistance = 3f)
        {
            GestureInput.SyncPhysicsOnce();
            var n = Physics.SphereCastNonAlloc(ray, radius, CardHits, maxDistance, ~0, QueryTriggerInteraction.Collide);
            HandTargetable best = null;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < n; i++)
            {
                var c = CardHits[i].collider;
                if (c == null) continue;
                var t = c.GetComponentInParent<HandTargetable>();
                if (t == null || t.kind != TargetKind.Card || string.IsNullOrEmpty(t.id)) continue;
                if (CardHits[i].distance < bestDistance) { bestDistance = CardHits[i].distance; best = t; }
            }
            return best;
        }

        private HandTargetable VillagerUnder(Ray ray)
        {
            var n = Physics.SphereCastNonAlloc(ray, gazeRadius, _hits, maxDistance, layers, QueryTriggerInteraction.Collide);
            if (_villagerOf.Count > 512) _villagerOf.Clear(); // worlds come and go; never let the cache grow without bound
            HandTargetable best = null;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < n; i++)
            {
                var c = _hits[i].collider;
                if (c == null) continue;
                if (!_villagerOf.TryGetValue(c, out var villager))
                {
                    var t = c.GetComponentInParent<HandTargetable>();
                    villager = t != null && t.kind == TargetKind.Villager ? t : null;
                    _villagerOf[c] = villager;
                }
                if (villager == null || villager.id == null) continue; // also skips one destroyed since it was cached
                if (_hits[i].distance < bestDistance) { bestDistance = _hits[i].distance; best = villager; RestingPoint = _hits[i].point; }
            }
            return best;
        }
    }
}
