using UnityEngine;
using CoreMotion = Worldsmith.Core.Design.Motion;

namespace Worldsmith.World
{
    /// <summary>
    /// Where the pointer lands: a 5 mm vermilion ink ring lying on whatever surface the ray hits, turned to
    /// its normal and lifted a hair off it. It tightens to 0.6x while a pinch is held, and Ping leaves a
    /// small ink dot that spreads a little and fades over 0.6 s where a pinch landed. Paper material, no
    /// shadows, no colliders, so it never blocks the ray that places it. Builds itself on Awake; whoever
    /// reads the pointer calls Show every frame it hits something and Hide when it doesn't.
    /// </summary>
    public sealed class PointerReticle : MonoBehaviour
    {
        /// <summary>The ring's colour, #D9452B.</summary>
        public static readonly Color Ink = new Color(0xD9 / 255f, 0x45 / 255f, 0x2B / 255f, 1f);

        [Tooltip("Ring diameter in metres.")]
        public float diameter = 0.005f;
        [Tooltip("Ring size while a pinch is held, as a fraction of the diameter.")]
        public float pressedScale = 0.6f;
        [Tooltip("How far above the surface the ring floats, so it never fights the paper for depth.")]
        public float lift = 0.0008f;
        [Tooltip("Seconds a ping's ink dot takes to fade.")]
        public float pingSeconds = 0.6f;

        private const float Thickness = 0.0003f;
        private const float DotDiameter = 0.006f;

        private Transform _ring;
        private Transform _dot;
        private Renderer _dotRenderer;
        private float _press;          // 0 open, 1 pressed, damped
        private bool _pressed;
        private bool _visible;
        private float _pingAge = -1f;  // seconds since the last ping, or < 0 when none is showing
        private float _scaleSet = -1f;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _ring = MakePart("Reticle ring", PaperMeshes.Ring, FolioMaterials.Paper, Ink, out _);
            _ring.gameObject.SetActive(false);
            // The dot fades, so it uses the see-through paper; if that isn't available it just shrinks away.
            var seeThrough = FolioMaterials.SeeThrough;
            _dot = MakePart("Reticle ping", PaperMeshes.Blot, seeThrough != null ? seeThrough : FolioMaterials.Paper, Ink, out _dotRenderer);
            _dot.gameObject.SetActive(false);
        }

        /// <summary>Puts the ring at a hit point, lying on the surface with the given normal; pressed tightens it.</summary>
        public void Show(Vector3 point, Vector3 normal, bool pressed)
        {
            if (_ring == null) return;
            if (normal.sqrMagnitude < 1e-8f) normal = Vector3.up;
            normal.Normalize();
            _ring.SetPositionAndRotation(point + normal * lift, Quaternion.FromToRotation(Vector3.up, normal));
            _pressed = pressed;
            if (!_visible)
            {
                _visible = true;
                _press = pressed ? 1f : 0f; // appear at the right size, no shrink on arrival
                _scaleSet = -1f;
                _ring.gameObject.SetActive(true);
                ApplyRingScale();
            }
            enabled = true;
        }

        /// <summary>Takes the ring away (the pointer hit nothing). A ping still showing finishes fading.</summary>
        public void Hide()
        {
            if (!_visible) return;
            _visible = false;
            if (_ring != null) _ring.gameObject.SetActive(false);
        }

        /// <summary>A brief ink dot at a point, e.g. where a pinch landed; it spreads a little and fades over pingSeconds.</summary>
        public void Ping(Vector3 point)
        {
            if (_dot == null) return;
            // Lie on the surface the ring is on, if it is showing; otherwise on a level surface.
            var rotation = _visible && _ring != null ? _ring.rotation : Quaternion.identity;
            var up = rotation * Vector3.up;
            _dot.SetPositionAndRotation(point + up * (lift * 0.5f), rotation);
            _pingAge = 0f;
            _dot.gameObject.SetActive(true);
            ApplyPing();
            enabled = true;
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            if (_visible)
            {
                _press = CoreMotion.Damp(_press, _pressed ? 1f : 0f, 24f, dt);
                ApplyRingScale();
            }
            if (_pingAge >= 0f)
            {
                _pingAge += dt;
                ApplyPing();
            }
            // Nothing to animate: stop updating until the next Show or Ping.
            if (!_visible && _pingAge < 0f) enabled = false;
        }

        private void ApplyRingScale()
        {
            var d = diameter * Mathf.Lerp(1f, pressedScale, _press);
            if (Mathf.Abs(d - _scaleSet) < 1e-6f) return;
            _scaleSet = d;
            _ring.localScale = new Vector3(d, Thickness, d);
        }

        private void ApplyPing()
        {
            var k = pingSeconds > 0f ? Mathf.Clamp01(_pingAge / pingSeconds) : 1f;
            if (k >= 1f)
            {
                _pingAge = -1f;
                _dot.gameObject.SetActive(false);
                return;
            }
            // Ink lands, spreads a little as it soaks in, and fades.
            var d = DotDiameter * Mathf.Lerp(0.7f, 1.4f, 1f - (1f - k) * (1f - k));
            _dot.localScale = new Vector3(d, Thickness, d);
            var c = Ink;
            c.a = 0.85f * (1f - k) * (1f - k);
            SetColour(_dotRenderer, c);
        }

        private Transform MakePart(string name, Mesh mesh, Material material, Color colour, out Renderer renderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            SetColour(r, colour);
            renderer = r;
            return go.transform;
        }

        private static void SetColour(Renderer r, Color c)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
        }
    }
}
