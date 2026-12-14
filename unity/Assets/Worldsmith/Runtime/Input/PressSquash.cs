using UnityEngine;

namespace Worldsmith.Input
{
    /// <summary>
    /// A pinch landed on a villager, a building or the quill: it squashes to 92% for a moment, so the
    /// player sees that the press registered. Added by HandTargetable on first press.
    /// The squash is laid over whatever scale the object's own views animate: it is applied last in the
    /// frame (LateUpdate) and taken off first thing the next frame, before any other script runs.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class PressSquash : MonoBehaviour
    {
        public const float Squash = 0.92f;
        public const float Seconds = 0.12f;

        private float _until;
        private bool _applied;
        private Vector3 _before;
        private Vector3 _set;

        /// <summary>Squash now (again, if already squashed).</summary>
        public void Play()
        {
            _until = Time.unscaledTime + Seconds;
            enabled = true;
        }

        private void Update()
        {
            Undo();
            if (Time.unscaledTime >= _until) enabled = false;
        }

        private void LateUpdate()
        {
            Undo();
            if (Time.unscaledTime >= _until) return;
            _before = transform.localScale;
            _set = _before * Squash;
            transform.localScale = _set;
            _applied = true;
        }

        private void OnDisable() => Undo();

        /// <summary>Puts the scale back, unless something else has set a new one meanwhile (that one wins).</summary>
        private void Undo()
        {
            if (!_applied) return;
            _applied = false;
            if (transform.localScale == _set) transform.localScale = _before;
        }
    }
}
