using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Eye input. Each frame it finds the villager under the player's gaze and feeds GazeAttention,
    /// which decides when a look becomes noticed, a stare, or ends. Uses real eye tracking through
    /// Unity XR's standard eye data when the headset (or emulator eye-hand input) provides it, and
    /// falls back to where the head points, so it works everywhere.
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

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null) { RestingOn = null; return; }
            var ray = EyeRay(cam) ?? new Ray(cam.transform.position, cam.transform.forward);
            Gaze = ray;

            GestureInput.SyncPhysicsOnce();
            var villager = VillagerUnder(ray);
            RestingOn = villager;
            var e = _attention.Update(villager != null ? villager.id : null, Time.deltaTime);
            if (e.Moment != GazeMoment.None) Moment?.Invoke(e);
        }

        private Ray? EyeRay(Camera cam)
        {
            if (!_eyes.isValid && Time.unscaledTime >= _nextDeviceScan)
            {
                _nextDeviceScan = Time.unscaledTime + 2f;
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, _devices);
                if (_devices.Count > 0) _eyes = _devices[0];
            }
            UsingEyes = false;
            if (!_eyes.isValid) return null;
            if (!_eyes.TryGetFeatureValue(CommonUsages.eyesData, out Eyes eyes)) return null;
            if (!eyes.TryGetFixationPoint(out var fixation)) return null;

            // Eye data is in tracking space: the camera's parent (the XR Origin's Camera Offset).
            var space = cam.transform.parent;
            var point = space != null ? space.TransformPoint(fixation) : fixation;
            var dir = point - cam.transform.position;
            if (dir.sqrMagnitude < 1e-6f) return null;
            UsingEyes = true;
            return new Ray(cam.transform.position, dir.normalized);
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
