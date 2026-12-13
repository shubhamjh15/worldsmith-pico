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

        public event Action<GazeEvent> Moment;
        /// <summary>True while real eye tracking (not head direction) drives the gaze.</summary>
        public bool UsingEyes { get; private set; }
        public Ray? Gaze { get; private set; }

        private readonly GazeAttention _attention = new GazeAttention();
        private readonly List<InputDevice> _devices = new List<InputDevice>();
        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private float _nextDeviceScan;
        private InputDevice _eyes;

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var ray = EyeRay(cam) ?? new Ray(cam.transform.position, cam.transform.forward);
            Gaze = ray;

            var e = _attention.Update(VillagerUnder(ray), Time.deltaTime);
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

        private string VillagerUnder(Ray ray)
        {
            var n = Physics.SphereCastNonAlloc(ray, gazeRadius, _hits, maxDistance, ~0, QueryTriggerInteraction.Collide);
            string best = null;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < n; i++)
            {
                var t = _hits[i].collider != null ? _hits[i].collider.GetComponentInParent<HandTargetable>() : null;
                if (t == null || t.kind != TargetKind.Villager) continue;
                if (_hits[i].distance < bestDistance) { bestDistance = _hits[i].distance; best = t.id; }
            }
            return best;
        }
    }
}
