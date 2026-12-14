using System;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Listens to every hand source in the scene, finds what each gesture landed on, and asks the
    /// GestureRouter what it means. The app only ever sees PlayerIntents. It also lights up whatever the
    /// active pointer rests on, and adds a controller fallback that takes over when no hands are tracked.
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

        public event Action<PlayerIntent> Intent;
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

        /// <summary>What the pointer rests on now, or null.</summary>
        public HandTargetable Hovered => _hovered;

        private readonly List<IHandSource> _sources = new List<IHandSource>();
        private HandTargetable _hovered;
        private Collider _hoverCollider;
        private HandTargetable _hoverCollidersTarget;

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
        }

        /// <summary>Lets tests and the Showcase autopilot inject gestures directly.</summary>
        public void Inject(RawGesture g) => OnGesture(g);

        private void OnGesture(RawGesture g)
        {
            var target = HandTarget.Nothing;
            HandTargetable pressed = null;
            if (Physics.Raycast(g.Ray, out var hit, maxDistance, layers, QueryTriggerInteraction.Collide))
            {
                pressed = hit.collider.GetComponentInParent<HandTargetable>();
                if (pressed != null) target = pressed.ToTarget(hit.point);
            }

            var intent = Router.Route(g.Gesture, target, g.Magnitude, Time.time, g.PalmUp, g.Moved);
            if (intent.IsNone) return;
            // Feedback first: the card may be dismissed by whatever the intent does next.
            if (intent.Kind == IntentKind.PickCard && pressed != null) pressed.Pressed();
            Intent?.Invoke(intent);
        }

        private void Update()
        {
            if (!hover) { SetHovered(null); return; }
            var ray = ActivePointer();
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
            }
            else
            {
                _hoverCollider = null;
                _hoverCollidersTarget = null;
            }
            SetHovered(next);
        }

        private void SetHovered(HandTargetable next)
        {
            if (next == _hovered) return;
            if (_hovered != null) _hovered.SetHovered(false);
            _hovered = next;
            if (_hovered != null) _hovered.SetHovered(true);
        }

        /// <summary>Tracked hands first, then controllers, then the editor mouse.</summary>
        private Ray? ActivePointer()
        {
            Ray? controller = null, mouse = null;
            for (var i = 0; i < _sources.Count; i++)
            {
                var s = _sources[i];
                if (!IsAlive(s) || !s.IsTracking) continue;
                var p = s.Pointer;
                if (!p.HasValue) continue;
                if (s is PointerHandSource) mouse = mouse ?? p;
                else if (s is ControllerHandSource) controller = controller ?? p;
                else return p;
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
