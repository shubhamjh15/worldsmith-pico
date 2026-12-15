using UnityEngine;
using Worldsmith.World;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;

namespace Worldsmith.Book
{
    /// <summary>The gestures the ghost hand can act out.</summary>
    public enum GhostGesture { None, Pinch, PalmDown, PalmUp, Stretch, Look, Swipe }

    /// <summary>
    /// A pale paper hand that acts out a gesture where it should be done: it reaches in and pinches a card,
    /// a villager or a ribbon; lays a flat hand over the island for rain or turns it palm up for sun; pulls
    /// two pinched hands apart for time; sweeps across the book for a new page. For a look, a paper eye
    /// hovers over the villager and blinks. It loops until hidden, fades in and out, and casts no shadow.
    /// Built once from boxes on the see-through material; nothing is allocated per frame.
    ///
    /// Use it from anywhere: <c>GhostHand.Ensure().Show(GhostGesture.Pinch, target)</c>, then <c>Hide()</c>.
    /// The coach (CoachView.Demonstrate) shows it beside each hint.
    /// </summary>
    public sealed class GhostHand : MonoBehaviour
    {
        /// <summary>Seconds for one loop of a gesture.</summary>
        public const float LoopSeconds = 2f;

        private static GhostHand _instance;

        private Hand _right, _left;
        private Transform _eye, _eyeLid;
        private Renderer[] _renderers;
        private Color[] _colours;
        private float _alphaSet = -1f;
        private float _shown, _shownTarget;
        private float _clock;

        private GhostGesture _gesture;
        private Transform _follow;
        private Vector3 _at, _offset;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // Where index and thumb meet when pinched, in the hand's space (right hand; x mirrors for the left).
        private static readonly Vector3 PinchPoint = new Vector3(-0.026f, -0.066f, 0.061f);
        private static readonly Vector3 ThumbRoot = new Vector3(-0.036f, -0.008f, -0.012f);
        private static readonly Vector3 ThumbRest = new Vector3(-0.62f, -0.12f, 0.78f);

        /// <summary>What is being acted out now (None while hidden).</summary>
        public GhostGesture Gesture => _shownTarget > 0f ? _gesture : GhostGesture.None;

        /// <summary>The ghost hand if one has been made, otherwise null (nothing is made).</summary>
        public static GhostHand Current => _instance;

        /// <summary>The one ghost hand, made on first use.</summary>
        public static GhostHand Ensure(Transform parent = null)
        {
            if (_instance != null) return _instance;
            var go = new GameObject("Ghost hand");
            if (parent != null) go.transform.SetParent(parent, false);
            _instance = go.AddComponent<GhostHand>();
            return _instance;
        }

        /// <summary>Act out a gesture at a fixed world point, looping until Hide or another Show.</summary>
        public void Show(GhostGesture gesture, Vector3 at)
        {
            Begin(gesture);
            _follow = null;
            _at = at;
            _offset = Vector3.zero;
        }

        /// <summary>Act out a gesture on something that may move (a villager), offset in world space from it.</summary>
        public void Show(GhostGesture gesture, Transform follow, Vector3 offset = default)
        {
            if (follow == null) { Hide(); return; }
            Begin(gesture);
            _follow = follow;
            _offset = offset;
            _at = follow.position + offset;
        }

        /// <summary>Fade out.</summary>
        public void Hide() => _shownTarget = 0f;

        private void Begin(GhostGesture gesture)
        {
            if (gesture == GhostGesture.None) { Hide(); return; }
            if (gesture != _gesture || _shown < 0.02f) _clock = 0f; // a new gesture starts from the top of its loop
            _gesture = gesture;
            _shownTarget = 1f;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        private void Awake()
        {
            if (_instance == null) _instance = this;
            var material = FolioMaterials.SeeThrough != null ? FolioMaterials.SeeThrough : FolioMaterials.Paper;
            var skin = new Color(1f, 0.985f, 0.95f, 0.62f);
            var tip = FolioPalette.Help; // the touching fingertips, in the help blue
            tip.a = 0.85f;
            var list = new System.Collections.Generic.List<Renderer>();
            _right = Hand.Build(transform, "Right", 1f, material, skin, tip, list);
            _left = Hand.Build(transform, "Left", -1f, material, skin, tip, list);

            // The eye for a look: a lens of paper with an ink pupil and a lid that blinks.
            _eye = new GameObject("Eye").transform;
            _eye.SetParent(transform, false);
            Part(_eye, "Lens", Lens, Vector3.zero, Quaternion.identity, new Vector3(0.036f, 0.02f, 0.002f), material, new Color(1f, 0.985f, 0.95f, 0.8f), list);
            Part(_eye, "Pupil", PaperMeshes.Blot, new Vector3(0f, 0f, -0.0015f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.011f, 0.001f, 0.011f),
                 material, new Color(FolioPalette.Ink.r, FolioPalette.Ink.g, FolioPalette.Ink.b, 0.9f), list);
            _eyeLid = Part(_eye, "Lid", Lens, new Vector3(0f, 0f, -0.0025f), Quaternion.identity, new Vector3(0.037f, 0f, 0.002f),
                           material, new Color(FolioPalette.PaperShade.r, FolioPalette.PaperShade.g, FolioPalette.PaperShade.b, 0.95f), list);

            _renderers = list.ToArray();
            _colours = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _renderers[i].GetPropertyBlock(Block);
                _colours[i] = Block.GetColor(BaseColorId);
            }
            ApplyAlpha(0f);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            _shown = CoreMotion.Damp(_shown, _shownTarget, _shownTarget > _shown ? 6f : 9f, dt);
            if (_shownTarget <= 0f && _shown < 0.01f)
            {
                ApplyAlpha(0f);
                return;
            }
            _clock += dt;
            if (_follow != null) _at = _follow.position + _offset;
            var p = (_clock % LoopSeconds) / LoopSeconds;
            Pose(p);
        }

        private void Pose(float p)
        {
            var cam = Camera.main;
            var viewer = cam != null ? cam.transform.position : _at - Vector3.forward * 0.5f;
            var up = Vector3.up;
            var toward = Vector3.ProjectOnPlane(_at - viewer, up);
            if (toward.sqrMagnitude < 1e-6f) toward = Vector3.forward;
            toward.Normalize();
            var right = Vector3.Cross(up, toward);
            var facing = Quaternion.LookRotation(toward, up);
            // Each loop fades in at its start and out at its end, so the repeat never jumps.
            var loopFade = Mathf.Clamp01(p / 0.1f) * Mathf.Clamp01((1f - p) / 0.12f);
            var alpha = _shown * loopFade;

            var hands = _gesture != GhostGesture.Look;
            SetActive(_right.Root, hands);
            SetActive(_left.Root, _gesture == GhostGesture.Stretch);
            SetActive(_eye, _gesture == GhostGesture.Look);

            switch (_gesture)
            {
                case GhostGesture.Pinch:
                {
                    // Reach in from the player's side, pinch, hold a beat, let go.
                    var reach = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.35f));
                    var pinch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.5f, p)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 0.9f, p)));
                    var rot = facing * Quaternion.Euler(25f, 0f, -20f);
                    var meet = _at - toward * Mathf.Lerp(0.07f, 0.012f, reach);
                    _right.Pose(pinch, 0.25f);
                    _right.Root.SetPositionAndRotation(meet - rot * PinchPoint, rot);
                    break;
                }
                case GhostGesture.PalmDown:
                {
                    // A flat hand settles over the spot and holds there.
                    var settle = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.45f));
                    var height = Mathf.Lerp(0.14f, 0.09f, settle) + 0.004f * Mathf.Sin(_clock * 4f);
                    _right.Pose(0f, 0.05f);
                    _right.Root.SetPositionAndRotation(_at + up * height - toward * 0.03f, facing);
                    break;
                }
                case GhostGesture.PalmUp:
                {
                    // Palm up, rising a little, as if lifting the sky.
                    var rise = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.6f));
                    _right.Pose(0f, 0.15f);
                    _right.Root.SetPositionAndRotation(_at + up * Mathf.Lerp(0.07f, 0.11f, rise) - toward * 0.03f, facing * Quaternion.Euler(0f, 0f, 180f));
                    break;
                }
                case GhostGesture.Stretch:
                {
                    // Both hands pinch close together, then pull apart.
                    var pinch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.25f, p));
                    var apart = CubicBezier.EaseInOut.Evaluate(Mathf.InverseLerp(0.3f, 0.85f, p));
                    var half = Mathf.Lerp(0.035f, 0.16f, apart);
                    var centre = _at + up * 0.11f;
                    var rotR = facing * Quaternion.Euler(10f, 0f, -55f);
                    var rotL = facing * Quaternion.Euler(10f, 0f, 55f);
                    _right.Pose(pinch, 0.25f);
                    _left.Pose(pinch, 0.25f);
                    var mirrored = new Vector3(-PinchPoint.x, PinchPoint.y, PinchPoint.z);
                    _right.Root.SetPositionAndRotation(centre + right * half - rotR * PinchPoint, rotR);
                    _left.Root.SetPositionAndRotation(centre - right * half - rotL * mirrored, rotL);
                    break;
                }
                case GhostGesture.Swipe:
                {
                    // A hand on its edge sweeps across the book, left to right.
                    var sweep = CubicBezier.EaseInOut.Evaluate(Mathf.InverseLerp(0.1f, 0.8f, p));
                    var rot = facing * Quaternion.Euler(0f, 0f, 80f);
                    _right.Pose(0f, 0.1f);
                    _right.Root.SetPositionAndRotation(_at + up * 0.06f + right * Mathf.Lerp(-0.14f, 0.14f, sweep) - toward * 0.04f, rot);
                    break;
                }
                case GhostGesture.Look:
                {
                    // An eye hovers over the villager, turned to the player, and blinks once a loop.
                    var bob = 0.003f * Mathf.Sin(_clock * 3f);
                    var eyeAt = _at + up * (0.035f + bob);
                    var away = eyeAt - viewer;
                    _eye.SetPositionAndRotation(eyeAt, away.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(away, up) : facing);
                    var blink = Mathf.Clamp01(1f - Mathf.Abs(p - 0.6f) / 0.05f);
                    _eyeLid.localScale = new Vector3(0.037f, 0.021f * blink, 0.002f);
                    break;
                }
            }
            ApplyAlpha(alpha);
        }

        private static void SetActive(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        /// <summary>Alpha is written only when it changes, so a resting ghost costs no property-block writes.</summary>
        private void ApplyAlpha(float alpha)
        {
            var a = alpha < 0.005f ? 0f : alpha;
            if (Mathf.Abs(a - _alphaSet) < 0.004f && !(a == 0f && _alphaSet != 0f)) return;
            _alphaSet = a;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                var visible = a > 0f;
                if (r.enabled != visible) r.enabled = visible;
                if (!visible) continue;
                var c = _colours[i];
                c.a *= a;
                Block.Clear();
                Block.SetColor(BaseColorId, c);
                r.SetPropertyBlock(Block);
            }
        }

        private static MaterialPropertyBlock Block => _block ?? (_block = new MaterialPropertyBlock());

        private static Transform Part(Transform parent, string name, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale,
                                      Material material, Color colour, System.Collections.Generic.List<Renderer> list)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Block.Clear();
            Block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(Block);
            list.Add(r);
            return go.transform;
        }

        private static Mesh _lens;

        /// <summary>A lens (an eye's outline): two shallow arcs meeting at points, one unit wide and tall.</summary>
        private static Mesh Lens
        {
            get
            {
                if (_lens != null) return _lens;
                const int steps = 8;
                var pts = new Vector2[steps * 2];
                for (int i = 0; i < steps; i++)
                {
                    var t = (float)i / steps;            // lower arc, left to right
                    var x = -0.5f + t;
                    pts[i] = new Vector2(x, -0.5f * Mathf.Sin(Mathf.PI * t));
                    pts[steps + i] = new Vector2(-x, 0.5f * Mathf.Sin(Mathf.PI * t)); // upper arc, right to left
                }
                _lens = PaperMeshes.Extrude(pts, 1f);
                _lens.name = "Ghost lens";
                return _lens;
            }
        }

        /// <summary>One paper hand: a palm, four fingers that curl at the knuckle and a thumb that swings in to pinch.</summary>
        private sealed class Hand
        {
            public Transform Root;
            private Transform[] _fingers;
            private Transform _thumb;
            private float _side;
            private Quaternion _thumbRest, _thumbPinch;

            // Index, middle, ring, little: knuckle x (right hand) and length.
            private static readonly float[] FingerX = { -0.026f, -0.009f, 0.009f, 0.026f };
            private static readonly float[] FingerLength = { 0.07f, 0.078f, 0.072f, 0.056f };

            public static Hand Build(Transform parent, string name, float side, Material material, Color skin, Color tip,
                                     System.Collections.Generic.List<Renderer> list)
            {
                var h = new Hand { _side = side };
                h.Root = new GameObject(name + " hand").transform;
                h.Root.SetParent(parent, false);
                Part(h.Root, "Palm", PaperMeshes.Box, Vector3.zero, Quaternion.identity, new Vector3(0.072f, 0.018f, 0.078f), material, skin, list);
                h._fingers = new Transform[4];
                for (int i = 0; i < 4; i++)
                {
                    var knuckle = new GameObject("Finger " + i).transform;
                    knuckle.SetParent(h.Root, false);
                    knuckle.localPosition = new Vector3(FingerX[i] * side, 0f, 0.039f);
                    var length = FingerLength[i];
                    Part(knuckle, "Bone", PaperMeshes.Box, new Vector3(0f, 0f, length * 0.5f), Quaternion.identity,
                         new Vector3(0.0155f, 0.015f, length), material, skin, list);
                    if (i == 0)
                        Part(knuckle, "Tip", PaperMeshes.Box, new Vector3(0f, -0.0005f, length - 0.006f), Quaternion.identity,
                             new Vector3(0.0165f, 0.0158f, 0.012f), material, tip, list);
                    h._fingers[i] = knuckle;
                }

                var root = new Vector3(ThumbRoot.x * side, ThumbRoot.y, ThumbRoot.z);
                var pinch = new Vector3(PinchPoint.x * side, PinchPoint.y, PinchPoint.z);
                var rest = new Vector3(ThumbRest.x * side, ThumbRest.y, ThumbRest.z);
                h._thumb = new GameObject("Thumb").transform;
                h._thumb.SetParent(h.Root, false);
                h._thumb.localPosition = root;
                h._thumbRest = Quaternion.LookRotation(rest.normalized, Vector3.up);
                h._thumbPinch = Quaternion.LookRotation((pinch - root).normalized, Vector3.up);
                var thumbLength = (pinch - root).magnitude;
                Part(h._thumb, "Bone", PaperMeshes.Box, new Vector3(0f, 0f, thumbLength * 0.5f), Quaternion.identity,
                     new Vector3(0.017f, 0.016f, thumbLength), material, skin, list);
                Part(h._thumb, "Tip", PaperMeshes.Box, new Vector3(0f, -0.0005f, thumbLength - 0.006f), Quaternion.identity,
                     new Vector3(0.018f, 0.0168f, 0.012f), material, tip, list);
                return h;
            }

            /// <param name="pinch">0 open, 1 index and thumb touching.</param>
            /// <param name="relax">How far the other fingers curl at rest, 0..1.</param>
            public void Pose(float pinch, float relax)
            {
                for (int i = 0; i < _fingers.Length; i++)
                {
                    // Index curls 70 degrees into the pinch; the others fold in a little, as a real pinch does.
                    var curl = i == 0 ? Mathf.Lerp(12f * relax, 70f, pinch) : Mathf.Lerp(45f * relax, 55f, pinch);
                    _fingers[i].localRotation = Quaternion.Euler(curl, 0f, 0f);
                }
                _thumb.localRotation = Quaternion.Slerp(_thumbRest, _thumbPinch, pinch);
            }
        }
    }
}
