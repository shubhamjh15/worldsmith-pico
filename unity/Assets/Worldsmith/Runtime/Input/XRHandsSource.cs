#if WS_XR_HANDS
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Real hands through Unity XR Hands. Under PICO's own loader (PXR_Loader, not OpenXR) the SDK registers
    /// and starts a "PICO Hands" XRHandSubsystem; the emulator feeds it with simulated hands. Detects pinch (with hysteresis so it never chatters),
    /// pinch-hold, an open palm held over the island, a two-hand stretch and a flat swipe across the book.
    /// Pointing uses a ray from the eyes through the index fingertip of the hand that pinched or moved
    /// last (either hand, so left-handed players point with their left), which reads naturally on a table.
    /// </summary>
    public sealed class XRHandsSource : MonoBehaviour, IHandSource
    {
        [Tooltip("Tracking space the joint poses are reported in: the XR Origin's Camera Offset (the camera's parent), not the XR Origin root. Uses the main camera's parent when empty.")]
        public Transform origin;
        public Transform head;
        public float pinchOn = 0.02f;
        public float pinchOff = 0.035f;
        public float openPalmReach = 0.075f;
        [Tooltip("Peak speed (m/s) along the book's left-right axis a swipe must reach.")]
        public float swipeSpeed = 1.1f;
        [Tooltip("Metres a swipe must travel across the book, in one direction, within one movement.")]
        public float swipeTravel = 0.15f;
        [Tooltip("Speed (m/s) along the book's axis below which a hand is not swiping; travel is only collected above it.")]
        public float swipeTrackSpeed = 0.35f;
        [Tooltip("Fingertips must be at least this far apart (m) before a two-hand stretch starts, so hands brushing together never move time.")]
        public float stretchMinSeparation = 0.08f;
        [Tooltip("Swipes are measured along this transform's right axis (the book's left-right). Uses the head's right when empty.")]
        public Transform swipeReference;

        public event Action<RawGesture> Performed;
        public Ray? Pointer { get; private set; }
        public bool IsTracking { get; private set; }
        public bool Pressing => _main != null && _main.Tracked && _main.Pinching;

        private XRHandSubsystem _hands;
        private readonly HandState _left = new HandState();
        private readonly HandState _right = new HandState();
        private HandState _main;
        private float _stretchBase = -1f;
        // Reused while waiting for hand tracking to start, so the search allocates nothing per frame.
        private readonly List<XRHandSubsystem> _found = new List<XRHandSubsystem>();
        private float _nextSearch;

        /// <summary>A hand that moves faster than this (m/s) while the other is still takes over the pointer.</summary>
        private const float LeadSpeed = 0.3f;
        private const float StillSpeed = 0.1f;
        /// <summary>Seconds a swipe may dip below the tracking speed before its travel is forgotten.</summary>
        private const float SwipeGrace = 0.12f;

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
            public Vector3 Tip, Thumb, Palm, PalmUp, LastPalm, LastTip;
            // The palm (tip) was read this frame, and also the frame before: only then is a velocity real.
            // The first tracked frame after a loss would otherwise compare against a stale position and
            // report a huge speed (a phantom swipe that turned the page).
            public bool HasPalm, HadPalm, HasTip, HadTip;
            public Vector3 PalmVelocity, TipVelocity;
            public bool Open;
            public float OpenFor;
            public bool PalmSent;
            public float SwipeCooldown;
            public float SwipeTravelled; // signed metres along the book's axis in the current movement
            public float SwipePeak;      // fastest speed along the axis in the current movement
            public float SwipeQuiet;     // seconds below the tracking speed
            public Vector3 SwipeStart;
        }

        private void Awake() => _main = _right;

        private void Update()
        {
            if (_hands == null || !_hands.running)
            {
                _hands = null;
                IsTracking = false; Pointer = null;
                Lose(_left); Lose(_right);
                // Hands may start late (or never, with controllers); look twice a second, not every frame.
                if (Time.unscaledTime < _nextSearch) return;
                _nextSearch = Time.unscaledTime + 0.5f;
                _found.Clear();
                SubsystemManager.GetSubsystems(_found);
                for (var i = 0; i < _found.Count; i++) if (_found[i].running) { _hands = _found[i]; break; }
                if (_hands == null) return;
            }
            if (head == null && Camera.main != null) head = Camera.main.transform;
            // Joint poses are in tracking space, like the head's: the Camera Offset, which carries the floor
            // offset when the runtime falls back from floor to device tracking.
            if (origin == null && head != null) origin = head.parent;

            Read(_hands.leftHand, _left);
            Read(_hands.rightHand, _right);
            IsTracking = _left.Tracked || _right.Tracked;

            Step(_left);
            Step(_right);
            StepStretch();

            ChooseMain();
            Pointer = _main.Tracked && head != null ? new Ray(head.position, (_main.Tip - head.position).normalized) : (Ray?)null;
        }

        /// <summary>
        /// The pointing hand: the one that pinched last, or the one moving while the other rests. If it is
        /// lost, the other hand takes over.
        /// </summary>
        private void ChooseMain()
        {
            if (_main == null) _main = _right;
            var other = _main == _right ? _left : _right;
            if (!_main.Tracked) { if (other.Tracked) _main = other; return; }
            if (!other.Tracked || !other.HadTip || !_main.HadTip || _main.Pinching) return;
            if (other.TipVelocity.magnitude > LeadSpeed && _main.TipVelocity.magnitude < StillSpeed) _main = other;
        }

        private static void Lose(HandState s)
        {
            s.Tracked = false;
            s.HasPalm = s.HadPalm = s.HasTip = s.HadTip = false;
            s.PalmVelocity = s.TipVelocity = Vector3.zero;
            s.SwipeTravelled = 0f; s.SwipePeak = 0f; s.SwipeQuiet = 0f;
        }

        private void Read(XRHand hand, HandState s)
        {
            if (!hand.isTracked) { Lose(s); return; }
            s.Tracked = true;
            var dt = Time.deltaTime;

            var hadTip = s.HasTip;
            s.LastTip = s.Tip;
            s.HasTip = Pose(hand, XRHandJointID.IndexTip, out var tip);
            if (s.HasTip) s.Tip = tip.position;
            s.HadTip = hadTip && s.HasTip;
            s.TipVelocity = s.HadTip && dt > 0f ? (s.Tip - s.LastTip) / dt : Vector3.zero;

            if (Pose(hand, XRHandJointID.ThumbTip, out var thumb)) s.Thumb = thumb.position;

            var hadPalm = s.HasPalm;
            s.LastPalm = s.Palm;
            s.HasPalm = Pose(hand, XRHandJointID.Palm, out var palm);
            if (s.HasPalm) { s.Palm = palm.position; s.PalmUp = palm.rotation * Vector3.up; }
            s.HadPalm = hadPalm && s.HasPalm;
            s.PalmVelocity = s.HadPalm && dt > 0f ? (s.Palm - s.LastPalm) / dt : Vector3.zero;

            var middleOk = Pose(hand, XRHandJointID.MiddleTip, out var middle);
            s.Open = s.HasPalm && Vector3.Distance(s.Tip, s.Palm) > openPalmReach && middleOk && Vector3.Distance(middle.position, s.Palm) > openPalmReach;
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
                _main = s; // the hand that pinches is the hand that points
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

            StepSwipe(s);
        }

        /// <summary>
        /// A swipe is a flat hand sweeping across the book: measured only along the book's left-right axis,
        /// it must travel swipeTravel in one direction within one movement and reach swipeSpeed. Velocity is
        /// zero until the palm has been read on two frames in a row, so a hand reappearing never swipes.
        /// </summary>
        private void StepSwipe(HandState s)
        {
            s.SwipeCooldown -= Time.deltaTime;
            var axis = SwipeAxis();
            var along = s.HadPalm ? Vector3.Dot(s.PalmVelocity, axis) : 0f;
            var moving = s.HadPalm && s.Open && !s.Pinching && !BothPinching()
                         && Mathf.Abs(along) > swipeTrackSpeed && Mathf.Abs(s.PalmVelocity.y) < Mathf.Abs(along) * 0.5f;
            if (moving)
            {
                // A change of direction starts a new movement: waving back and forth never adds up.
                if (s.SwipeTravelled != 0f && Mathf.Sign(along) != Mathf.Sign(s.SwipeTravelled)) { s.SwipeTravelled = 0f; s.SwipePeak = 0f; }
                if (s.SwipeTravelled == 0f) s.SwipeStart = s.LastPalm;
                s.SwipeTravelled += along * Time.deltaTime;
                s.SwipePeak = Mathf.Max(s.SwipePeak, Mathf.Abs(along));
                s.SwipeQuiet = 0f;
            }
            else
            {
                s.SwipeQuiet += Time.deltaTime;
                if (s.SwipeQuiet > SwipeGrace || !s.HadPalm || !s.Open) { s.SwipeTravelled = 0f; s.SwipePeak = 0f; }
            }

            if (s.SwipeCooldown <= 0f && Mathf.Abs(s.SwipeTravelled) >= swipeTravel && s.SwipePeak >= swipeSpeed)
            {
                s.SwipeCooldown = 1f;
                // Aim at the middle of the sweep, which lies over the book even if the hand has left its edge.
                var middle = (s.SwipeStart + s.Palm) * 0.5f;
                s.SwipeTravelled = 0f; s.SwipePeak = 0f;
                Raise(Gesture.PageSwipe, new Ray(middle, Vector3.down), 0f, false);
            }
        }

        /// <summary>The book's left-right axis, flattened onto the floor.</summary>
        private Vector3 SwipeAxis()
        {
            var right = swipeReference != null ? swipeReference.right : head != null ? head.right : Vector3.right;
            right.y = 0f;
            return right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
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
