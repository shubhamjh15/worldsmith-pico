using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// PICO controllers as a stand-in for hands, through Unity XR's standard input devices, so the
    /// experience still works when hand tracking is off or the player picks up the controllers.
    /// Trigger = pinch (tap, or hold on the ground for a gift), both triggers pulled apart = stretch time,
    /// grip held over the island = rain (grip + A/X = sun), B/Y = turn the page. The pointing ray comes
    /// from the controller's pose tilted down by aimPitchDown (see there). It stands down whenever real
    /// hands are tracked, so the two never double up; GestureInput tells it when that is.
    /// </summary>
    public sealed class ControllerHandSource : MonoBehaviour, IHandSource
    {
        [Tooltip("Tracking space the controller poses are reported in: the XR Origin's Camera Offset. Uses the main camera's parent when empty.")]
        public Transform trackingSpace;
        [Tooltip("Controllers must be at least this far apart (m) before a two-trigger stretch starts.")]
        public float stretchMinSeparation = 0.08f;
        [Tooltip("Degrees the pointing ray is tilted down from the controller's grip pose, about its local right axis.")]
        public float aimPitchDown = 35f;

        public event Action<RawGesture> Performed;
        public Ray? Pointer { get; private set; }
        public bool IsTracking { get; private set; }
        public bool Pressing { get; private set; }

        /// <summary>Returns true while real hands are tracked; the controllers then stay silent.</summary>
        public Func<bool> HandsTracking { get; set; }

        private sealed class Pad
        {
            public readonly InputDeviceCharacteristics Side;
            public InputDevice Device;
            public bool Live;
            public Vector3 Position;
            public Ray Ray;
            public bool Trigger, Grip, Primary, Secondary;
            public bool WasTrigger, WasSecondary;
            public float PressedAt;
            public Ray PressRay;
            public bool HoldSent;
            public float GripFor;
            public bool GripSent;
            public bool? CanBuzz; // asked once per device
            public Pad(InputDeviceCharacteristics side) { Side = side; }
        }

        private readonly Pad _left = new Pad(InputDeviceCharacteristics.Left);
        private readonly Pad _right = new Pad(InputDeviceCharacteristics.Right);
        private readonly List<InputDevice> _found = new List<InputDevice>();
        private float _nextScan;
        private float _stretchBase = -1f;
        private Pad _lastUsed;

        /// <summary>
        /// A short buzz in the controller the player last used (or the pointing one), if it can buzz.
        /// Silent while hands are tracked. Amplitude 0..1, duration in seconds.
        /// </summary>
        public void Pulse(float amplitude, float seconds)
        {
            var pad = _lastUsed != null && _lastUsed.Live ? _lastUsed : _right.Live ? _right : _left;
            Buzz(pad, amplitude, seconds);
        }

        /// <summary>The same buzz in both controllers, for gestures made with both (a time stretch).</summary>
        public void PulseBoth(float amplitude, float seconds)
        {
            Buzz(_left, amplitude, seconds);
            Buzz(_right, amplitude, seconds);
        }

        private static void Buzz(Pad pad, float amplitude, float seconds)
        {
            if (pad == null || !pad.Live || !pad.Device.isValid) return;
            if (!pad.CanBuzz.HasValue)
                pad.CanBuzz = pad.Device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse;
            if (pad.CanBuzz.Value) pad.Device.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), Mathf.Max(0.005f, seconds));
        }

        private void Update()
        {
            if (HandsTracking != null && HandsTracking())
            {
                // Hands win: forget any half-finished press so nothing fires when the controllers return.
                StandDown();
                return;
            }

            if ((!_left.Device.isValid || !_right.Device.isValid) && Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 1f; // controllers connect rarely; look once a second, not every frame
                Find(_left);
                Find(_right);
            }

            var space = trackingSpace;
            if (space == null && Camera.main != null) space = Camera.main.transform.parent;
            Read(_left, space);
            Read(_right, space);
            IsTracking = _left.Live || _right.Live;
            var main = _right.Live ? _right : _left;
            Pointer = main.Live ? main.Ray : (Ray?)null;
            Pressing = main.Live && main.Trigger;
            if (!IsTracking) { _stretchBase = -1f; return; }

            var both = BothTriggers();
            Step(_left, both);
            Step(_right, both);
            StepStretch(both);
        }

        private void Find(Pad pad)
        {
            if (pad.Device.isValid) return;
            _found.Clear();
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller | pad.Side, _found);
            if (_found.Count > 0) { pad.Device = _found[0]; pad.CanBuzz = null; }
        }

        private void Read(Pad pad, Transform space)
        {
            pad.WasTrigger = pad.Trigger;
            pad.WasSecondary = pad.Secondary;
            pad.Live = false;
            var d = pad.Device;
            if (!d.isValid) { Forget(pad); return; }
            if (d.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked) { Forget(pad); return; }
            // A pose that cannot be read is a lost controller: drop the buttons too, or a press held across
            // the gap would be released against a stale ray when it comes back.
            if (!d.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position)) { Forget(pad); return; }
            if (!d.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation)) { Forget(pad); return; }

            var worldPos = space != null ? space.TransformPoint(position) : position;
            var worldRot = space != null ? space.rotation * rotation : rotation;
            pad.Position = worldPos;
            // UnityEngine.XR's CommonUsages has no aim (pointer) pose, only the device (grip) pose, whose forward
            // runs up along the handle. The OpenXR aim pose points about 35 degrees lower, out of the controller's
            // nose, so the grip rotation is pitched down about the controller's own right axis to match.
            // (Unity's +X Euler rotation tilts forward downward: this is a -35 degree pitch in right-handed terms.)
            var aim = worldRot * Quaternion.Euler(aimPitchDown, 0f, 0f);
            pad.Ray = new Ray(worldPos, aim * Vector3.forward);
            pad.Live = true;

            pad.Trigger = d.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigger) && trigger;
            pad.Grip = d.TryGetFeatureValue(CommonUsages.gripButton, out bool grip) && grip;
            pad.Primary = d.TryGetFeatureValue(CommonUsages.primaryButton, out bool primary) && primary;
            pad.Secondary = d.TryGetFeatureValue(CommonUsages.secondaryButton, out bool secondary) && secondary;
        }

        private bool BothTriggers() => _left.Live && _right.Live && _left.Trigger && _right.Trigger;

        private void Step(Pad p, bool both)
        {
            if (!p.Live) { p.GripFor = 0f; p.GripSent = false; return; }

            // Trigger: a pinch. The tap acts on what was pointed at when the trigger went down.
            if (p.Trigger && !p.WasTrigger)
            {
                p.PressedAt = Time.time;
                p.PressRay = p.Ray;
                p.HoldSent = both;
                _lastUsed = p;
                Buzz(p, 0.12f, 0.015f); // the trigger's own small click, like fingertips meeting
            }
            if (p.Trigger && !p.HoldSent && !both && Time.time - p.PressedAt >= GestureRouter.HoldSeconds)
            {
                p.HoldSent = true;
                _lastUsed = p;
                // How far the pointed spot wandered half a metre out, comparable to a fingertip's drift.
                var moved = Vector3.Distance(p.PressRay.GetPoint(0.5f), p.Ray.GetPoint(0.5f));
                Raise(Gesture.PinchHold, p.PressRay, Time.time - p.PressedAt, false, moved);
            }
            if (!p.Trigger && p.WasTrigger && !p.HoldSent && !both) Raise(Gesture.PinchTap, p.PressRay, 0f, false, 0f);
            if (both) p.HoldSent = true; // a two-trigger stretch is never also a tap or a hold

            // Grip held: weather over what the controller points at; A/X held with it asks for sun.
            if (p.Grip && !p.Trigger)
            {
                p.GripFor += Time.deltaTime;
                if (!p.GripSent && p.GripFor >= GestureRouter.PalmSeconds)
                {
                    p.GripSent = true;
                    _lastUsed = p;
                    Raise(Gesture.PalmOver, p.Ray, p.GripFor, p.Primary, 0f);
                }
            }
            else { p.GripFor = 0f; p.GripSent = false; }

            // B/Y: turn the page the controller points at.
            if (p.Secondary && !p.WasSecondary && !p.Trigger) _lastUsed = p;
            if (p.Secondary && !p.WasSecondary && !p.Trigger) Raise(Gesture.PageSwipe, p.Ray, 0f, false, 0f);
        }

        private void StepStretch(bool both)
        {
            if (!both) { _stretchBase = -1f; return; }
            var d = Vector3.Distance(_left.Position, _right.Position);
            if (_stretchBase < 0f)
            {
                if (d >= stretchMinSeparation) _stretchBase = d;
                return;
            }
            var delta = d - _stretchBase;
            if (Mathf.Abs(delta) >= 0.03f)
            {
                _stretchBase = d;
                PulseBoth(0.1f, 0.012f); // a notch for each step of time, felt in both hands
                var mid = (_left.Position + _right.Position) * 0.5f;
                Raise(Gesture.TwoHandStretch, new Ray(mid, Vector3.down), delta, false, 0f);
            }
        }

        private void StandDown()
        {
            IsTracking = false;
            Pointer = null;
            Pressing = false;
            _stretchBase = -1f;
            Forget(_left);
            Forget(_right);
        }

        private static void Forget(Pad p)
        {
            p.Live = false;
            p.Trigger = p.WasTrigger = p.Grip = p.Primary = p.Secondary = p.WasSecondary = false;
            p.HoldSent = true; // nothing half-finished fires once the controllers are back
            p.GripFor = 0f;
            p.GripSent = false;
        }

        private void Raise(Gesture g, Ray ray, float magnitude, bool palmUp, float moved) =>
            Performed?.Invoke(new RawGesture { Gesture = g, Ray = ray, Magnitude = magnitude, PalmUp = palmUp, Moved = moved });
    }
}
