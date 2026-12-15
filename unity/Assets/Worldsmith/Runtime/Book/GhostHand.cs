using UnityEngine;
using Worldsmith.World;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;

namespace Worldsmith.Book
{
    /// <summary>The gestures the ghost hand can act out.</summary>
    public enum GhostGesture { None, Pinch, PalmDown, PalmUp, Stretch, Look, Swipe }

    /// <summary>
    /// A paper cut-out hand that acts out a gesture where it should be done: it reaches in and pinches a card,
    /// a villager or a ribbon; lays a flat hand over the island for rain or turns it palm up for sun; pulls
    /// two pinched hands apart for time; sweeps across the book for a new page. For a look, a paper eye
    /// hovers over the villager and blinks. It loops until hidden and casts no shadow.
    /// It is opaque cream paper (depth-written, in the Geometry+50 queue) rimmed with an ink outline (a back-face
    /// shell, as OutlineShell draws), so it sorts like any other paper piece: it never turns text or the land
    /// behind it see-through. It pops in and out by scale, not by alpha, so there is nothing to sort.
    /// Built once from rounded paper slabs; nothing is allocated per frame.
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
        private bool _visible = true;
        private float _shown, _shownTarget;
        private float _clock;

        private GhostGesture _gesture;
        private Transform _follow;
        private Vector3 _at, _offset;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static Material _paperMaterial, _inkMaterial;

        /// <summary>The ghost draws just after the world's opaque paper, with depth, so it sorts by depth like the rest.</summary>
        public const int RenderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 50;

        /// <summary>Width of the ink rim round every piece, metres.</summary>
        public const float InkRim = 0.0012f;

        /// <summary>Thickness of the paper cut-out, metres.</summary>
        public const float Thickness = 0.0055f;

        /// <summary>The hand never comes closer to the viewer's eye than this, metres, so it can't fill the view.</summary>
        public const float NearestToEye = 0.22f;

        // Where index and thumb meet when pinched, in the hand's space (right hand; x mirrors for the left).
        private static readonly Vector3 PinchPoint = new Vector3(-0.026f, -0.066f, 0.061f);
        private static readonly Vector3 ThumbRoot = new Vector3(-0.034f, 0f, -0.012f);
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
            var paper = PaperMaterial;
            var ink = InkMaterial;
            var skin = FolioPalette.Paper;
            var tip = FolioPalette.Help; // the touching fingertips, in the help blue
            var list = new System.Collections.Generic.List<Renderer>();
            _right = Hand.Build(transform, "Right", 1f, paper, ink, skin, tip, list);
            _left = Hand.Build(transform, "Left", -1f, paper, ink, skin, tip, list);

            // The eye for a look: a lens of paper with an ink pupil and a lid that blinks, rimmed in ink.
            _eye = new GameObject("Eye").transform;
            _eye.SetParent(transform, false);
            var lensSize = new Vector3(0.036f, 0.02f, 0.002f);
            var lens = Part(_eye, "Lens", Lens, Vector3.zero, Quaternion.identity, lensSize, paper, skin, list);
            // The lens's rim: the same lens grown by the ink rim on each side (it is a unit mesh scaled to size).
            Rim(lens, Lens, new Vector3(1f + 2f * InkRim / lensSize.x, 1f + 2f * InkRim / lensSize.y, 1f + 2f * InkRim / lensSize.z), ink, list);
            Part(_eye, "Pupil", PaperMeshes.Blot, new Vector3(0f, 0f, -0.0015f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.011f, 0.001f, 0.011f),
                 paper, FolioPalette.Ink, list);
            _eyeLid = Part(_eye, "Lid", Lens, new Vector3(0f, 0f, -0.0025f), Quaternion.identity, new Vector3(0.037f, 0f, 0.002f),
                           paper, FolioPalette.PaperShade, list);

            _renderers = list.ToArray();
            SetScale(0f);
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
                SetScale(0f);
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
            // Each loop the cut-out pops up at its start and folds away at its end, so the repeat never jumps.
            // It grows and shrinks about the point it acts on (the pinch, the palm), never fading, so nothing sorts.
            var loop = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / 0.08f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - p) / 0.1f));
            var k = Mathf.SmoothStep(0f, 1f, _shown) * loop;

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
                    Place(_right.Root, meet, rot, PinchPoint, k, viewer);
                    break;
                }
                case GhostGesture.PalmDown:
                {
                    // A flat hand settles over the spot and holds there.
                    var settle = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.45f));
                    var height = Mathf.Lerp(0.14f, 0.09f, settle) + 0.004f * Mathf.Sin(_clock * 4f);
                    _right.Pose(0f, 0.05f);
                    Place(_right.Root, _at + up * height - toward * 0.03f, facing, Vector3.zero, k, viewer);
                    break;
                }
                case GhostGesture.PalmUp:
                {
                    // Palm up, rising a little, as if lifting the sky.
                    var rise = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.6f));
                    _right.Pose(0f, 0.15f);
                    Place(_right.Root, _at + up * Mathf.Lerp(0.07f, 0.11f, rise) - toward * 0.03f, facing * Quaternion.Euler(0f, 0f, 180f), Vector3.zero, k, viewer);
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
                    Place(_right.Root, centre + right * half, rotR, PinchPoint, k, viewer);
                    Place(_left.Root, centre - right * half, rotL, mirrored, k, viewer);
                    break;
                }
                case GhostGesture.Swipe:
                {
                    // A hand on its edge sweeps across the book, left to right.
                    var sweep = CubicBezier.EaseInOut.Evaluate(Mathf.InverseLerp(0.1f, 0.8f, p));
                    var rot = facing * Quaternion.Euler(0f, 0f, 80f);
                    _right.Pose(0f, 0.1f);
                    Place(_right.Root, _at + up * 0.06f + right * Mathf.Lerp(-0.14f, 0.14f, sweep) - toward * 0.04f, rot, Vector3.zero, k, viewer);
                    break;
                }
                case GhostGesture.Look:
                {
                    // An eye hovers over the villager, turned to the player, and blinks once a loop.
                    var bob = 0.003f * Mathf.Sin(_clock * 3f);
                    var eyeAt = _at + up * (0.035f + bob);
                    var away = eyeAt - viewer;
                    Place(_eye, eyeAt, away.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(away, up) : facing, Vector3.zero, k, viewer);
                    var blink = Mathf.Clamp01(1f - Mathf.Abs(p - 0.6f) / 0.05f);
                    _eyeLid.localScale = new Vector3(0.037f, 0.021f * blink, 0.002f);
                    break;
                }
            }
            SetScale(k);
        }

        /// <summary>
        /// Puts a hand (or the eye) so that its local point <paramref name="anchor"/> lands on <paramref name="at"/>, scaled
        /// by <paramref name="k"/> about that point. Kept at least <see cref="NearestToEye"/> from the viewer, pushed
        /// straight away from the eye, so a close camera never looks through a giant hand at the slip behind it.
        /// </summary>
        private static void Place(Transform root, Vector3 at, Quaternion rot, Vector3 anchor, float k, Vector3 viewer)
        {
            var fromEye = at - viewer;
            var d = fromEye.magnitude;
            if (d < NearestToEye && d > 1e-4f) at = viewer + fromEye * (NearestToEye / d);
            var s = Mathf.Max(k, 0.0001f);
            root.localScale = new Vector3(s, s, s);
            root.SetPositionAndRotation(at - rot * (anchor * s), rot);
        }

        private static void SetActive(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        /// <summary>Renderers are switched off while the cut-out is folded away; nothing else is written per frame.</summary>
        private void SetScale(float k)
        {
            var visible = k > 0.01f;
            if (visible == _visible) return;
            _visible = visible;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r != null && r.enabled != visible) r.enabled = visible;
            }
        }

        /// <summary>Opaque cream paper, depth-written, drawn just after the world's paper.</summary>
        private static Material PaperMaterial
        {
            get
            {
                if (_paperMaterial != null) return _paperMaterial;
                var source = FolioMaterials.Paper;
                if (source == null) return null;
                var m = new Material(source) { name = "Ghost hand paper", enableInstancing = true };
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.Zero);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1f);
                // The ink rim does the edge work; a little fold shading keeps the fingers apart.
                if (m.HasProperty("_EdgeDarken")) m.SetFloat("_EdgeDarken", 0.15f);
                m.SetOverrideTag("RenderType", "Opaque");
                m.renderQueue = RenderQueue;
                _paperMaterial = m;
                return m;
            }
        }

        /// <summary>The ink rim: an opaque back-face shell a little larger than each piece (OutlineShell's trick), in ink.</summary>
        private static Material InkMaterial
        {
            get
            {
                if (_inkMaterial != null) return _inkMaterial;
                var source = FolioMaterials.BackFaces;
                if (source == null) return null;
                var m = new Material(source) { name = "Ghost hand ink", enableInstancing = true };
                m.renderQueue = RenderQueue;
                _inkMaterial = m;
                return m;
            }
        }

        private static MaterialPropertyBlock Block => _block ?? (_block = new MaterialPropertyBlock());

        /// <summary>The ink rim behind a piece: a back-face-only copy of <paramref name="mesh"/> (already grown by the rim).</summary>
        private static void Rim(Transform part, Mesh mesh, Vector3 scale, Material ink, System.Collections.Generic.List<Renderer> list)
        {
            if (ink == null) return;
            Part(part, "Ink rim", mesh, Vector3.zero, Quaternion.identity, scale, ink, FolioPalette.Ink, list);
        }

        private static readonly System.Collections.Generic.Dictionary<Vector4, Mesh> Rounded = new System.Collections.Generic.Dictionary<Vector4, Mesh>();

        /// <summary>
        /// A flat paper piece with rounded corners, centred on its origin: <paramref name="width"/> along x,
        /// <paramref name="length"/> along z, <paramref name="thickness"/> along y, corners of <paramref name="radius"/>
        /// (half the width makes a finger's round end). Cached by size; a handful are made once.
        /// </summary>
        internal static Mesh RoundedSlab(float width, float length, float thickness, float radius)
        {
            var key = new Vector4(width, length, thickness, radius);
            if (Rounded.TryGetValue(key, out var cached) && cached != null) return cached;
            radius = Mathf.Clamp(radius, 0f, 0.5f * Mathf.Min(width, length));
            const int arc = 4; // segments per quarter round
            var hx = 0.5f * width - radius;
            var hz = 0.5f * length - radius;
            var ring = new Vector2[4 * (arc + 1)];
            var n = 0;
            // Counter-clockwise seen from above, corner by corner: +x+z, -x+z, -x-z, +x-z.
            for (var c = 0; c < 4; c++)
            {
                var cx = c == 0 || c == 3 ? hx : -hx;
                var cz = c < 2 ? hz : -hz;
                for (var i = 0; i <= arc; i++)
                {
                    var a = (c * 90f + 90f * i / arc) * Mathf.Deg2Rad;
                    ring[n++] = new Vector2(cx + radius * Mathf.Cos(a), cz + radius * Mathf.Sin(a));
                }
            }
            var mesh = PaperMeshes.Slab(ring, -0.5f * thickness, 0.5f * thickness, Vector2.zero);
            mesh.name = "Ghost paper " + width.ToString("F4") + "x" + length.ToString("F4");
            Rounded[key] = mesh;
            return mesh;
        }

        /// <summary>A rounded paper piece and, behind it, its ink rim (the same shape grown by <see cref="InkRim"/> all round).</summary>
        private static Transform Piece(Transform parent, string name, Vector3 pos, float width, float length, float thickness, float radius,
                                       Material paper, Material ink, Color colour, System.Collections.Generic.List<Renderer> list, bool rim = true)
        {
            var t = Part(parent, name, RoundedSlab(width, length, thickness, radius), pos, Quaternion.identity, Vector3.one, paper, colour, list);
            if (rim) Rim(t, RoundedSlab(width + 2f * InkRim, length + 2f * InkRim, thickness + 2f * InkRim, radius + InkRim), Vector3.one, ink, list);
            return t;
        }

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
            colour.a = 1f; // opaque paper: every tint is whole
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

        /// <summary>
        /// One paper cut-out hand: a rounded palm, four round-ended fingers that curl at the knuckle and a thumb that
        /// swings in to pinch, every piece rimmed in ink. The rims fill the slits between fingers, so they read apart.
        /// </summary>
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
            private const float FingerWidth = 0.0155f;
            private const float PalmWidth = 0.072f, PalmLength = 0.078f, PalmCorner = 0.009f;
            // Each finger reaches a little back into the palm, so a rounded palm corner leaves no notch at its root.
            private const float FingerRoot = 0.004f;
            // Fingers and thumb are a hair thinner than the palm, so where they overlap it the palm's faces win cleanly.
            private const float DigitThickness = Thickness - 0.0006f;

            public static Hand Build(Transform parent, string name, float side, Material paper, Material ink, Color skin, Color tip,
                                     System.Collections.Generic.List<Renderer> list)
            {
                var h = new Hand { _side = side };
                h.Root = new GameObject(name + " hand").transform;
                h.Root.SetParent(parent, false);
                Piece(h.Root, "Palm", Vector3.zero, PalmWidth, PalmLength, Thickness, PalmCorner, paper, ink, skin, list);
                h._fingers = new Transform[4];
                for (int i = 0; i < 4; i++)
                {
                    var knuckle = new GameObject("Finger " + i).transform;
                    knuckle.SetParent(h.Root, false);
                    knuckle.localPosition = new Vector3(FingerX[i] * side, 0f, 0.5f * PalmLength);
                    var length = FingerLength[i] + FingerRoot;
                    var bone = Piece(knuckle, "Bone", new Vector3(0f, 0f, 0.5f * length - FingerRoot), FingerWidth, length,
                                     DigitThickness, 0.5f * FingerWidth, paper, ink, skin, list);
                    if (i == 0) Tip(bone, 0.5f * length, FingerWidth, paper, tip, list);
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
                const float thumbWidth = 0.017f;
                var thumb = Piece(h._thumb, "Bone", new Vector3(0f, 0f, thumbLength * 0.5f), thumbWidth, thumbLength,
                                  DigitThickness, 0.5f * thumbWidth, paper, ink, skin, list);
                Tip(thumb, 0.5f * thumbLength, thumbWidth, paper, tip, list);
                return h;
            }

            /// <summary>A help-blue cap over the last 14 mm of a finger, just proud of it so the two never fight for depth.</summary>
            private static void Tip(Transform bone, float halfLength, float width, Material paper, Color tip, System.Collections.Generic.List<Renderer> list)
            {
                const float cap = 0.014f, proud = 0.0004f;
                var w = width + 2f * proud;
                Piece(bone, "Tip", new Vector3(0f, 0f, halfLength - 0.5f * cap + proud), w, cap + 2f * proud, DigitThickness + 2f * proud,
                      0.5f * w, paper, null, tip, list, rim: false);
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
