using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Worldsmith.Core.Interaction;
using Worldsmith.World;
using Vec3 = Worldsmith.Core.Room.Vec3;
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
        [Tooltip("Villagers are tiny, so the gaze is a thin cone rather than a line: degrees off the line of sight, to the nearest " +
                 "point of a villager's body, that still count as looking at them. An angle, so it means the same near and far.")]
        public float gazeDegrees = GazePick.RadiusDegrees;
        [Tooltip("Degrees of lead the villager already looked at keeps over a neighbour, so the pick doesn't flicker as the eye trembles.")]
        public float holdDegrees = GazePick.HoldDegrees;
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
        // Every villager near the line of sight this frame, and its target, in step.
        private readonly List<GazePick.Candidate> _candidates = new List<GazePick.Candidate>();
        private readonly List<HandTargetable> _candidateTargets = new List<HandTargetable>();
        // Each candidate's head, in step with the two lists above: a second point to try before calling them hidden.
        private readonly List<Vector3> _candidateHeads = new List<Vector3>();
        private Vector3 _sightFrom;               // the eye, for the sight test
        private Func<int, bool> _hiddenTest;      // Hidden, made once rather than every frame
        private static readonly RaycastHit[] SightHits = new RaycastHit[16];
        // The sight line stops this short of the villager, so their own feet on the ground never count against them.
        private const float SightSlack = 0.006f;
        // Villager to its target, so it is looked up once rather than every frame. Cleared when it grows stale.
        private readonly Dictionary<VillagerView, HandTargetable> _targetOf = new Dictionary<VillagerView, HandTargetable>();
        private string _picked; // the villager the gaze rested on last frame, held against a slightly nearer neighbour
        // A paper doll is slim; the least body radius counted, metres, so a look at its edge still lands on it.
        private const float MinBodyRadius = 0.004f;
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

        /// <summary>
        /// The villager the gaze rests on: of every villager on show within <see cref="gazeDegrees"/> of the line of sight
        /// (measured to the nearest point of their body, feet to head), the one nearest the line by angle, with the one
        /// looked at last frame held by <see cref="holdDegrees"/> (GazePick). Not the nearest along the line: at close range
        /// a villager crossing just in front of the eye, a little off the line, would win over the one looked at.
        /// </summary>
        private HandTargetable VillagerUnder(Ray ray)
        {
            _candidates.Clear();
            _candidateTargets.Clear();
            _candidateHeads.Clear();
            if (_targetOf.Count > 512) _targetOf.Clear(); // worlds come and go; never let the cache grow without bound
            var eye = ToVec(ray.origin);
            var dir = ToVec(ray.direction);
            var reach = maxDistance * maxDistance;
            var live = VillagerView.Live;
            for (var i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || !v.isActiveAndEnabled) continue;
                if ((layers.value & (1 << v.gameObject.layer)) == 0) continue;
                if (!_targetOf.TryGetValue(v, out var target) || target == null)
                {
                    target = v.GetComponent<HandTargetable>();
                    _targetOf[v] = target;
                }
                if (target == null || target.kind != TargetKind.Villager || string.IsNullOrEmpty(target.id) || !target.isActiveAndEnabled) continue;
                var feet = v.transform.position;
                if ((feet - ray.origin).sqrMagnitude > reach) continue;
                var radius = Mathf.Max(v.FootRadius, MinBodyRadius);
                if (!GazePick.Measure(target.id, eye, dir, ToVec(feet), ToVec(v.HeadTop), radius, out var c)) continue;
                _candidates.Add(c);
                _candidateTargets.Add(target);
                _candidateHeads.Add(Vector3.Lerp(feet, v.HeadTop, 0.85f));
            }
            // Only a villager the eye can see: one behind a house, a roof or a hill on the line of sight is passed over
            // for the next nearest the line (GazePick.ChooseVisible), so a look never lands through a wall.
            _sightFrom = ray.origin;
            if (_hiddenTest == null) _hiddenTest = Hidden;
            var pick = GazePick.ChooseVisible(_candidates, _picked, _hiddenTest, gazeDegrees, holdDegrees);
            if (pick < 0) { _picked = null; return null; }
            _picked = _candidates[pick].Id;
            var p = _candidates[pick].Point;
            RestingPoint = new Vector3(p.x, p.y, p.z);
            return _candidateTargets[pick];
        }

        /// <summary>
        /// Whether candidate <paramref name="index"/> is out of sight: something solid that isn't a villager or the bare
        /// ground they stand on (a house, a landmark, the book) lies on the line from the eye to where the look lands on
        /// them, and on the line to their head too. A head showing over a roof is still a villager the player can see.
        /// </summary>
        private bool Hidden(int index)
        {
            var p = _candidates[index].Point;
            return Blocked(_sightFrom, new Vector3(p.x, p.y, p.z)) && Blocked(_sightFrom, _candidateHeads[index]);
        }

        private bool Blocked(Vector3 from, Vector3 to)
        {
            var d = to - from;
            var length = d.magnitude;
            if (length <= SightSlack) return false;
            var n = Physics.RaycastNonAlloc(from, d / length, SightHits, length - SightSlack, layers, QueryTriggerInteraction.Collide);
            for (var i = 0; i < n; i++)
            {
                var c = SightHits[i].collider;
                if (c == null || c.GetComponentInParent<VillagerView>() != null) continue;
                var t = c.GetComponentInParent<HandTargetable>();
                // Villagers never hide each other (the angle already ranks them), the ground box spans the island's whole
                // height and so isn't a wall, and a card is paper held up to be read, not something to look round.
                if (t != null && (t.kind == TargetKind.Villager || t.kind == TargetKind.Ground || t.kind == TargetKind.Card)) continue;
                return true;
            }
            return false;
        }

        private static Vec3 ToVec(Vector3 v) => new Vec3(v.x, v.y, v.z);
    }
}
