#if WS_XR_HANDS
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Real hands through Unity XR Hands, which the PICO OpenXR provider feeds on device and the
    /// emulator feeds with simulated hands. Detects pinch (with hysteresis so it never chatters),
    /// pinch-hold, an open palm held over the island, a two-hand stretch and a flat swipe.
    /// Pointing uses a ray from the eyes through the index fingertip, which reads naturally on a table.
    /// </summary>
    public sealed class XRHandsSource : MonoBehaviour, IHandSource
    {
        [Tooltip("XR Origin; hand poses are relative to it.")]
        public Transform origin;
        public Transform head;
        public float pinchOn = 0.02f;
        public float pinchOff = 0.035f;
        public float openPalmReach = 0.075f;
        public float swipeSpeed = 1.1f;
        [Tooltip("Fingertips must be at least this far apart (m) before a two-hand stretch starts, so hands brushing together never move time.")]
        public float stretchMinSeparation = 0.08f;

        public event Action<RawGesture> Performed;
        public Ray? Pointer { get; private set; }
        public bool IsTracking { get; private set; }

        private XRHandSubsystem _hands;
        private readonly HandState _left = new HandState();
        private readonly HandState _right = new HandState();
        private float _stretchBase = -1f;
        // Reused while waiting for hand tracking to start, so the search allocates nothing per frame.
        private readonly List<XRHandSubsystem> _found = new List<XRHandSubsystem>();
        private float _nextSearch;

        private sealed class HandState
        {
            public bool Tracked;
            public bool Pinching;
            public float PinchStart;
            public bool HoldSent;
            // Where the pinch began: the tap acts on what was under the finger when it closed, not where
            // the hand has drifted by the time the fingers part.
            public Ray PinchRay;
            public Vector3 PinchTip;
            public Vector3 Tip, Thumb, Palm, PalmUp, LastPalm;
            public bool Open;
            public float OpenFor;
            public bool PalmSent;
            public float SwipeCooldown;
        }

        private void Update()
        {
            if (_hands == null || !_hands.running)
            {
                _hands = null;
                IsTracking = false; Pointer = null;
                // Hands may start late (or never, with controllers); look twice a second, not every frame.
                if (Time.unscaledTime < _nextSearch) return;
                _nextSearch = Time.unscaledTime + 0.5f;
                _found.Clear();
                SubsystemManager.GetSubsystems(_found);
                for (var i = 0; i < _found.Count; i++) if (_found[i].running) { _hands = _found[i]; break; }
                if (_hands == null) return;
            }
            if (head == null && Camera.main != null) head = Camera.main.transform;

            Read(_hands.leftHand, _left);
            Read(_hands.rightHand, _right);
            IsTracking = _left.Tracked || _right.Tracked;

            var main = _right.Tracked ? _right : _left;
            Pointer = main.Tracked && head != null ? new Ray(head.position, (main.Tip - head.position).normalized) : (Ray?)null;

            Step(_left);
            Step(_right);
            StepStretch();
        }

        private void Read(XRHand hand, HandState s)
        {
            s.Tracked = hand.isTracked;
            if (!s.Tracked) return;
            s.LastPalm = s.Palm;
            if (Pose(hand, XRHandJointID.IndexTip, out var tip)) s.Tip = tip.position;
            if (Pose(hand, XRHandJointID.ThumbTip, out var thumb)) s.Thumb = thumb.position;
            if (Pose(hand, XRHandJointID.Palm, out var palm)) { s.Palm = palm.position; s.PalmUp = palm.rotation * Vector3.up; }
            var middleOk = Pose(hand, XRHandJointID.MiddleTip, out var middle);
            s.Open = Vector3.Distance(s.Tip, s.Palm) > openPalmReach && middleOk && Vector3.Distance(middle.position, s.Palm) > openPalmReach;
        }

        private bool Pose(XRHand hand, XRHandJointID id, out Pose pose)
        {
            if (!hand.GetJoint(id).TryGetPose(out pose)) return false;
            if (origin != null) pose = pose.GetTransformedBy(origin);
            return true;
        }

        private void Step(HandState s)
        {
            if (!s.Tracked) { s.Pinching = false; s.OpenFor = 0f; s.PalmSent = false; return; }
            var gap = Vector3.Distance(s.Tip, s.Thumb);
            var ray = head != null ? new Ray(head.position, (s.Tip - head.position).normalized) : new Ray(s.Tip, Vector3.down);

            if (!s.Pinching && gap < pinchOn)
            {
                s.Pinching = true; s.PinchStart = Time.time; s.HoldSent = false;
                s.PinchRay = ray; s.PinchTip = s.Tip;
            }
            else if (s.Pinching && gap > pinchOff)
            {
                s.Pinching = false;
                if (!s.HoldSent && !BothPinching()) Raise(Gesture.PinchTap, s.PinchRay, 0f, false);
            }
            if (s.Pinching && !s.HoldSent && !BothPinching() && Time.time - s.PinchStart >= GestureRouter.HoldSeconds)
            {
                s.HoldSent = true;
                Raise(Gesture.PinchHold, s.PinchRay, Time.time - s.PinchStart, false, Vector3.Distance(s.Tip, s.PinchTip));
            }

            // Palm held flat over the island: back of hand up means palm down (rain), palm up asks for sun.
            var facingDown = Vector3.Dot(s.PalmUp, Vector3.up) > 0.7f;
            var facingUp = Vector3.Dot(s.PalmUp, Vector3.down) > 0.7f;
            if (s.Open && !s.Pinching && (facingDown || facingUp))
            {
                s.OpenFor += Time.deltaTime;
                if (!s.PalmSent && s.OpenFor >= GestureRouter.PalmSeconds)
                {
                    s.PalmSent = true;
                    Raise(Gesture.PalmOver, new Ray(s.Palm, Vector3.down), s.OpenFor, facingUp);
                }
            }
            else { s.OpenFor = 0f; s.PalmSent = false; }

            s.SwipeCooldown -= Time.deltaTime;
            var velocity = Time.deltaTime > 0f ? (s.Palm - s.LastPalm) / Time.deltaTime : Vector3.zero;
            var sideways = new Vector3(velocity.x, 0f, velocity.z).magnitude;
            if (s.Open && !s.Pinching && !BothPinching() && s.SwipeCooldown <= 0f && sideways > swipeSpeed && Mathf.Abs(velocity.y) < sideways * 0.5f)
            {
                s.SwipeCooldown = 1f;
                Raise(Gesture.PageSwipe, new Ray(s.Palm, Vector3.down), 0f, false);
            }
        }

        private bool BothPinching() => _left.Tracked && _right.Tracked && _left.Pinching && _right.Pinching;

        private void StepStretch()
        {
            if (!BothPinching()) { _stretchBase = -1f; return; }
            var d = Vector3.Distance(_left.Tip, _right.Tip);
            if (_stretchBase < 0f)
            {
                // Both hands pinching is a two-hand gesture either way, so neither pinch becomes a tap or a hold.
                _left.HoldSent = _right.HoldSent = true;
                if (d >= stretchMinSeparation) _stretchBase = d;
                return;
            }
            var delta = d - _stretchBase;
            if (Mathf.Abs(delta) >= 0.03f)
            {
                _stretchBase = d;
                Raise(Gesture.TwoHandStretch, new Ray((_left.Tip + _right.Tip) * 0.5f, Vector3.down), delta, false);
            }
        }

        private void Raise(Gesture g, Ray ray, float magnitude, bool palmUp, float moved = 0f) =>
            Performed?.Invoke(new RawGesture { Gesture = g, Ray = ray, Magnitude = magnitude, PalmUp = palmUp, Moved = moved });
    }
}
#endif
