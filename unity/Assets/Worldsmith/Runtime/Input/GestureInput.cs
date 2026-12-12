using System;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Listens to every hand source in the scene, finds what each gesture landed on, and asks the
    /// GestureRouter what it means. The app only ever sees PlayerIntents.
    /// </summary>
    public sealed class GestureInput : MonoBehaviour
    {
        [Tooltip("Objects carrying an IHandSource. Leave empty to find them in the scene.")]
        public List<MonoBehaviour> sources = new List<MonoBehaviour>();
        public float maxDistance = 3f;
        public LayerMask layers = ~0;

        public event Action<PlayerIntent> Intent;
        public GestureRouter Router { get; } = new GestureRouter();

        private readonly List<IHandSource> _sources = new List<IHandSource>();

        private void OnEnable()
        {
            _sources.Clear();
            var candidates = sources.Count > 0 ? sources : new List<MonoBehaviour>(FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None));
            foreach (var c in candidates)
            {
                if (c is IHandSource s && !_sources.Contains(s))
                {
                    s.Performed += OnGesture;
                    _sources.Add(s);
                }
            }
        }

        private void OnDisable()
        {
            foreach (var s in _sources) s.Performed -= OnGesture;
            _sources.Clear();
        }

        /// <summary>Lets tests and the Showcase autopilot inject gestures directly.</summary>
        public void Inject(RawGesture g) => OnGesture(g);

        private void OnGesture(RawGesture g)
        {
            var target = HandTarget.Nothing;
            if (Physics.Raycast(g.Ray, out var hit, maxDistance, layers, QueryTriggerInteraction.Collide))
                HandTargetable.TryResolve(hit.collider, hit.point, out target);

            var intent = Router.Route(g.Gesture, target, g.Magnitude, Time.time, g.PalmUp);
            if (!intent.IsNone) Intent?.Invoke(intent);
        }
    }
}
