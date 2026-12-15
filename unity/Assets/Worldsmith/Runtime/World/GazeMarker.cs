using UnityEngine;
using CoreMotion = Worldsmith.Core.Design.Motion;

namespace Worldsmith.World
{
    /// <summary>
    /// Where the player's eyes rest: a vermilion ink ring on the ground under the villager being looked at,
    /// filling dash by dash from the moment they notice the giant to the stare the village remembers
    /// (GazeAttention.StareProgress). It grows in on Follow, gives one small pulse on Stared and shrinks away
    /// on Release. One marker serves the whole island; transforms are written only while it is on show.
    /// </summary>
    public sealed class GazeMarker : MonoBehaviour
    {
        [Tooltip("Ring diameter in metres: a little wider than a villager's feet.")]
        public float diameter = 0.034f;
        [Tooltip("How far above the ground the ring lies, so it never fights the paper for depth.")]
        public float lift = 0.0007f;

        private InkRing _ring;
        private Transform _target;
        private float _shown;
        private float _shownTarget;
        private float _pulse;
        private float _scaleSet = -1f;

        public Transform Target => _target;

        private void Awake()
        {
            _ring = InkRing.Create(transform, "Gaze ring", OutlineShell.Vermilion);
            _ring.gameObject.SetActive(false);
        }

        /// <summary>Starts (or moves) the ring under a villager, empty.</summary>
        public void Follow(Transform villager)
        {
            if (villager == null) { Release(); return; }
            if (_target != villager) _ring?.SetFill(0f);
            _target = villager;
            _shownTarget = 1f;
        }

        /// <summary>0 when the villager has just noticed, 1 at the stare.</summary>
        public void SetProgress(float k)
        {
            if (_ring != null && _target != null) _ring.SetFill(k);
        }

        /// <summary>The look became a stare: the full ring gives one small pulse.</summary>
        public void Stared()
        {
            if (_ring != null) _ring.SetFill(1f);
            _pulse = 1f;
        }

        /// <summary>The player looked away: the ring shrinks away.</summary>
        public void Release() => _shownTarget = 0f;

        private void LateUpdate()
        {
            if (_ring == null) return;
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            _shown = CoreMotion.Damp(_shown, _target != null ? _shownTarget : 0f, _shownTarget > _shown ? 14f : 9f, dt);
            _pulse = Mathf.Max(0f, _pulse - dt * 2.5f);
            var visible = _shown > 0.01f && _target != null;
            if (_ring.gameObject.activeSelf != visible) _ring.gameObject.SetActive(visible);
            if (!visible)
            {
                if (_shownTarget <= 0f) _target = null;
                return;
            }
            var up = _target.up;
            _ring.transform.SetPositionAndRotation(_target.position + up * lift, Quaternion.FromToRotation(Vector3.up, up));
            var k = diameter * _shown * (1f + 0.25f * Mathf.Sin(Mathf.PI * _pulse));
            if (Mathf.Abs(k - _scaleSet) > 1e-6f)
            {
                _ring.transform.localScale = new Vector3(k, 0.0004f, k);
                _scaleSet = k;
            }
        }
    }
}
