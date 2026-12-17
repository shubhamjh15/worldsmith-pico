using System;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Interaction;
using Worldsmith.World;

namespace Worldsmith.Input
{
    /// <summary>
    /// Listens to every hand source in the scene, finds what each gesture landed on, and asks the
    /// GestureRouter what it means. The app only ever sees PlayerIntents. It also lights up whatever the
    /// active pointer rests on, draws the pointer reticle, and adds a controller fallback that takes over
    /// when no hands are tracked.
    /// Villagers are tiny, so a tap that only finds the ground or the page looks again with a fat ray, and
    /// then trusts the eyes: a pinch close to the villager the player is looking at goes to that villager.
    /// </summary>
    public sealed class GestureInput : MonoBehaviour
    {
        [Tooltip("Objects carrying an IHandSource. Leave empty to find them in the scene.")]
        public List<MonoBehaviour> sources = new List<MonoBehaviour>();
        public float maxDistance = 3f;
        public LayerMask layers = ~0;
        [Tooltip("Add a ControllerHandSource if the scene has none, so PICO controllers work when hands are not tracked.")]
        public bool controllerFallback = true;
        [Tooltip("Highlight what the pointer rests on.")]
        public bool hover = true;
        [Tooltip("Optional: the gaze, so a pinch near the villager being looked at lands on them. Found on this object when empty.")]
        public GazeInput gaze;
        [Tooltip("Radius (m) of the second, fat ray a tap uses when the thin one finds only the ground or the page.")]
        public float assistRadius = 0.015f;
        [Tooltip("Degrees between the tap and the looked-at villager within which the tap goes to that villager.")]
        public float gazeAssistDegrees = 6f;

        public event Action<PlayerIntent> Intent;
        /// <summary>The pointer came to rest on something that answers to it (not the bare ground): play a hover sound here.</summary>
        public event Action<HandTargetable> HoverEntered;
        public GestureRouter Router { get; } = new GestureRouter();

        /// <summary>True while real hands or controllers are tracked (the editor mouse does not count).</summary>
        public bool AnyHandsTracked
        {
            get
            {
                for (var i = 0; i < _sources.Count; i++)
                    if (!(_sources[i] is PointerHandSource) && IsAlive(_sources[i]) && _sources[i].IsTracking) return true;
                return false;
            }
        }

        /// <summary>True while controllers, not hands, are what the player is using.</summary>
        public bool UsingControllers
        {
            get
            {
                if (HandsTracked()) return false;
                for (var i = 0; i < _sources.Count; i++)
                    if (_sources[i] is ControllerHandSource c && IsAlive(c) && c.IsTracking) return true;
                return false;
            }
        }

        /// <summary>
        /// Page swipes are measured along this transform's right axis: set it to the book, so only a sweep
        /// across the book (left to right or back) turns a page.
        /// </summary>
        public Transform SwipeReference
        {
            get => _swipeReference;
            set
            {
                _swipeReference = value;
#if WS_XR_HANDS
                for (var i = 0; i < _sources.Count; i++)
                    if (_sources[i] is XRHandsSource xr && IsAlive(xr)) xr.swipeReference = value;
#endif
            }
        }

        /// <summary>What the pointer rests on now, or null.</summary>
        public HandTargetable Hovered => _hovered;

        /// <summary>
        /// The pointer's ray now (tracked hands first, then controllers, then the editor mouse), or null while hovering is
        /// off or nothing points: what a hand or cursor passing over something touches, without a pinch.
        /// </summary>
        public Ray? Pointer => hover ? ActivePointer() : null;

        private readonly List<IHandSource> _sources = new List<IHandSource>();
        private readonly RaycastHit[] _assistHits = new RaycastHit[16];
        private HandTargetable _hovered;
        private Collider _hoverCollider;
        private HandTargetable _hoverCollidersTarget;
        private Transform _swipeReference;
        private PointerReticle _reticle;
        private ControllerHandSource _controller;
        private static int _syncedFrame = -1;

        /// <summary>
        /// Physics runs in script mode (nothing here is simulated), so moved colliders are only seen by ray
        /// casts after a sync. Every caster calls this first; the sync itself runs once a frame.
        /// </summary>
        public static void SyncPhysicsOnce()
        {
            if (_syncedFrame == Time.frameCount) return;
            _syncedFrame = Time.frameCount;
            Physics.SyncTransforms();
        }

        private void OnEnable()
        {
            _sources.Clear();
            var candidates = sources.Count > 0 ? sources : new List<MonoBehaviour>(FindObjectsByType<MonoBehaviour>());
            ControllerHandSource controller = null;
            foreach (var c in candidates)
            {
                if (c is ControllerHandSource found) controller = found;
                if (c is IHandSource s && !_sources.Contains(s)) Add(s);
            }
            if (controller == null && controllerFallback)
            {
                controller = GetComponent<ControllerHandSource>();
                if (controller == null) controller = gameObject.AddComponent<ControllerHandSource>();
                if (!_sources.Contains(controller)) Add(controller);
            }
            if (controller != null) controller.HandsTracking = HandsTracked;
            _controller = controller;
            if (gaze == null) gaze = GetComponent<GazeInput>();
            if (_swipeReference != null) SwipeReference = _swipeReference;
        }

        private void Add(IHandSource s)
        {
            s.Performed += OnGesture;
            _sources.Add(s);
        }

        private void OnDisable()
        {
            foreach (var s in _sources) if (IsAlive(s)) s.Performed -= OnGesture;
            _sources.Clear();
            SetHovered(null);
            if (_reticle != null) _reticle.Hide();
        }

        /// <summary>Lets tests and the Showcase autopilot inject gestures directly.</summary>
        public void Inject(RawGesture g) => OnGesture(g);

        private void OnGesture(RawGesture g)
        {
            SyncPhysicsOnce();
            var target = HandTarget.Nothing;
            HandTargetable pressed = null;
            var hitSomething = Physics.Raycast(g.Ray, out var hit, maxDistance, layers, QueryTriggerInteraction.Collide);
            if (hitSomething)
            {
                pressed = hit.collider.GetComponentInParent<HandTargetable>();
                if (pressed != null) target = pressed.ToTarget(hit.point);
            }

            // A swipe across the book often passes over the island, which lies on the page: look through it.
            if (g.Gesture == Gesture.PageSwipe && target.Kind != TargetKind.Book)
            {
                var book = BookUnder(g.Ray, out var bookPoint);
                if (book != null) { pressed = book; target = book.ToTarget(bookPoint); }
            }

            if (g.Gesture == Gesture.PinchTap && NeedsAssist(pressed))
            {
                var assisted = Assist(g.Ray, out var assistPoint);
                if (assisted != null)
                {
                    pressed = assisted;
                    target = assisted.ToTarget(assistPoint);
                }
            }

            var intent = Router.Route(g.Gesture, target, g.Magnitude, Time.time, g.PalmUp, g.Moved);
            if (intent.IsNone)
            {
                // A pinch on bare ground does nothing: say where it landed, so a miss is not a mystery.
                if (g.Gesture == Gesture.PinchTap && hitSomething && Reticle() != null) _reticle.Ping(hit.point);
                return;
            }
            // Feedback first: the card may be dismissed by whatever the intent does next.
            if (pressed != null && IsPress(intent.Kind)) pressed.Pressed();
            if (intent.Kind != IntentKind.TimeScrub) Haptic(0.3f, 0.03f); // the controller confirms: it took

            Intent?.Invoke(intent);
        }

        /// <summary>The nearest part of the book anywhere along a ray, behind whatever else it passes through.</summary>
        private HandTargetable BookUnder(Ray ray, out Vector3 point)
        {
            point = default;
            HandTargetable best = null;
            var bestAt = float.MaxValue;
            var n = Physics.RaycastNonAlloc(ray, _assistHits, maxDistance, layers, QueryTriggerInteraction.Collide);
            for (var i = 0; i < n; i++)
            {
                var c = _assistHits[i].collider;
                if (c == null || _assistHits[i].distance >= bestAt) continue;
                var t = c.GetComponentInParent<HandTargetable>();
                if (t == null || t.kind != TargetKind.Book) continue;
                best = t;
                bestAt = _assistHits[i].distance;
                point = _assistHits[i].point;
            }
            return best;
        }

        private static bool IsPress(IntentKind kind) =>
            kind == IntentKind.PickCard || kind == IntentKind.Whisper || kind == IntentKind.Inspect || kind == IntentKind.StartWriting;

        /// <summary>
        /// A tap that found nothing, the ground or the page of the book may have been meant for a villager or
        /// a building beside it. Cards, the quill, ribbons and anything already aimed at are left alone.
        /// </summary>
        private static bool NeedsAssist(HandTargetable pressed)
        {
            if (pressed == null) return true;
            if (pressed.kind == TargetKind.Ground || pressed.kind == TargetKind.None) return true;
            return pressed.kind == TargetKind.Book && pressed.id == Worldsmith.Book.BookView.AtlasId;
        }

        /// <summary>
        /// The villager or building a near-miss tap was meant for: a villager under a fat ray, then the
        /// villager the player is looking at if the tap points within a few degrees of them, then a building
        /// under the fat ray. Null when nothing is close.
        /// </summary>
        private HandTargetable Assist(Ray ray, out Vector3 point)
        {
            point = default;
            HandTargetable villager = null, structure = null;
            float villagerAt = float.MaxValue, structureAt = float.MaxValue;
            Vector3 villagerPoint = default, structurePoint = default;
            var n = Physics.SphereCastNonAlloc(ray, assistRadius, _assistHits, maxDistance, layers, QueryTriggerInteraction.Collide);
            for (var i = 0; i < n; i++)
            {
                var c = _assistHits[i].collider;
                if (c == null) continue;
                var t = c.GetComponentInParent<HandTargetable>();
                if (t == null) continue;
                // A cast that starts inside a collider reports distance 0 and no point; aim at the collider then.
                var at = _assistHits[i].distance;
                var p = at > 0f ? _assistHits[i].point : c.bounds.center;
                if (t.kind == TargetKind.Villager && at < villagerAt) { villager = t; villagerAt = at; villagerPoint = p; }
                else if (t.kind == TargetKind.Structure && at < structureAt) { structure = t; structureAt = at; structurePoint = p; }
            }
            if (villager != null) { point = villagerPoint; return villager; }

            if (gaze != null && gaze.RestingOn != null)
            {
                var toLooked = gaze.RestingPoint - ray.origin;
                if (toLooked.sqrMagnitude > 1e-6f && Vector3.Angle(ray.direction, toLooked) < gazeAssistDegrees)
                {
                    point = gaze.RestingPoint;
                    return gaze.RestingOn;
                }
            }

            if (structure != null) { point = structurePoint; return structure; }
            return null;
        }

        private void Update()
        {
            SyncPhysicsOnce();
            var ray = hover ? ActivePointer() : null;
            HandTargetable next = null;
            if (ray.HasValue && Physics.Raycast(ray.Value, out var hit, maxDistance, layers, QueryTriggerInteraction.Collide))
            {
                // The lookup up the hierarchy only runs when the pointer moves onto a different collider.
                if (hit.collider != _hoverCollider)
                {
                    _hoverCollider = hit.collider;
                    _hoverCollidersTarget = hit.collider.GetComponentInParent<HandTargetable>();
                }
                next = _hoverCollidersTarget;
                if (Reticle() != null) _reticle.Show(hit.point, hit.normal, ActivePressing());
            }
            else
            {
                _hoverCollider = null;
                _hoverCollidersTarget = null;
                if (_reticle != null) _reticle.Hide();
            }
            SetHovered(next);
        }

        /// <summary>The pointer reticle, found in the scene or made on first use.</summary>
        private PointerReticle Reticle()
        {
            if (_reticle != null) return _reticle;
            _reticle = FindAnyObjectByType<PointerReticle>();
            if (_reticle == null) _reticle = new GameObject("Pointer Reticle").AddComponent<PointerReticle>();
            return _reticle;
        }

        private void SetHovered(HandTargetable next)
        {
            if (next == _hovered) return;
            if (_hovered != null) _hovered.SetHovered(false);
            _hovered = next;
            if (_hovered != null) _hovered.SetHovered(true);
            if (_hovered != null && _hovered.ShowsHover)
            {
                Haptic(0.05f, 0.01f); // the faintest tick as the pointer arrives
                HoverEntered?.Invoke(_hovered);
            }
        }

        /// <summary>
        /// A short buzz in the controller in use, when the player is on controllers (hands feel nothing, and
        /// the editor mouse has nothing to buzz). Amplitude 0..1, duration in seconds.
        /// </summary>
        public void Haptic(float amplitude, float seconds)
        {
            if (_controller != null && UsingControllers) _controller.Pulse(amplitude, seconds);
        }

        /// <summary>Tracked hands first, then controllers, then the editor mouse.</summary>
        private Ray? ActivePointer() => ActiveSource()?.Pointer;

        private bool ActivePressing()
        {
            var s = ActiveSource();
            return s != null && s.Pressing;
        }

        /// <summary>The source whose pointer is shown: tracked hands first, then controllers, then the editor mouse.</summary>
        private IHandSource ActiveSource()
        {
            IHandSource controller = null, mouse = null;
            for (var i = 0; i < _sources.Count; i++)
            {
                var s = _sources[i];
                if (!IsAlive(s) || !s.IsTracking || !s.Pointer.HasValue) continue;
                if (s is PointerHandSource) mouse = mouse ?? s;
                else if (s is ControllerHandSource) controller = controller ?? s;
                else return s;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            // On the headset there is no mouse; its stale position would point from a screen corner at stray things.
            return controller;
#else
            return controller ?? mouse;
#endif
        }

        /// <summary>Whether a source other than controllers and the mouse (real hands) is tracking.</summary>
        private bool HandsTracked()
        {
            for (var i = 0; i < _sources.Count; i++)
            {
                var s = _sources[i];
                if (s is PointerHandSource || s is ControllerHandSource) continue;
                if (IsAlive(s) && s.IsTracking) return true;
            }
            return false;
        }

        /// <summary>A destroyed component still compares unequal to null as an interface; ask Unity.</summary>
        private static bool IsAlive(IHandSource s) => s is UnityEngine.Object o ? o != null : s != null;
    }
}
