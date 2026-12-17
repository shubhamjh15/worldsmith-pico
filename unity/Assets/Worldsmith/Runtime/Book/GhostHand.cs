using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Worldsmith.World;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;
using KeepClear = Worldsmith.Core.Design.KeepClear;

namespace Worldsmith.Book
{
    /// <summary>The gestures the ghost hand can act out.</summary>
    public enum GhostGesture { None, Pinch, PalmDown, PalmUp, Stretch, Look, Swipe }

    /// <summary>
    /// A low-poly paper hand that acts out a gesture where it should be done: it reaches in and pinches a card,
    /// a villager or a ribbon; lays a flat hand over the island for rain or turns it palm up for sun; pulls
    /// two pinched hands apart for time (never further apart than <see cref="StretchHalf"/> each side); sweeps across the
    /// book for a new page; points at a villager for a look, hovering <see cref="LookOverRoofs"/> above the roofs around
    /// them, with a paper eye over them that blinks. It loops until hidden. It casts no shadow from the sun; the rain palm
    /// lays a soft shade of its own straight down on the roofs under it (<see cref="PalmShade"/>), so it reads as a hand
    /// held over the village rather than a drawing on the air.
    /// Its size goes with what it acts on (<see cref="ScaleFor"/>): a hand's size over the book's cards and ribbons, the
    /// size of a house on the island for a villager it pinches or points at (round 8 filmed a hand a third of the frame
    /// high over the village), and between the two for the weather and the stretch over the island.
    /// The hand is a palm, a wrist, four slim tapered fingers of two jointed segments each, fanned apart, and a thumb
    /// of two segments, every piece the same cream card rimmed in ink (no coloured fingertips), so it reads as a paper
    /// hand (not a mitten, a glove or clip art) at arm's length, drawn at four fifths of a real hand's size. Each gesture
    /// has its own pose: a pinch closes index and thumb with the other fingers folded in, a point holds the index
    /// straight with the rest curled and the thumb tucked, an open hand spreads its fingers. The pinch, the point, the
    /// stretch and the swipe stand up to the viewer, the broad of the hand turned to them (see <see cref="Broadside"/>).
    /// The weather palms lie level in the air over the island instead (see <see cref="Flat"/>), so the two read apart:
    /// rain is a flat hand palm down, its back to the viewer and its fingers spread, pressing over the roofs; sun is a
    /// flat hand palm up, its fingers cupped, lifting, a small warm sun with paper rays held a hand's height above the
    /// palm (round 8 filmed both as the same upright hand, a wave; round 11's sun sat on the fingertips and read as a
    /// light bulb). Both are tipped toward the viewer so a low camera still sees the hand's face, and both are cut from a
    /// deeper cream card (<see cref="WeatherSkin"/>), so over the white roofs the hand reads as filled paper, not as an
    /// ink outline (round 11's rain palm).
    /// It is opaque cream paper (depth-written, in the Geometry+50 queue) rimmed with an ink outline (a back-face
    /// shell, as OutlineShell draws), so it sorts like any other paper piece: it never turns text or the land
    /// behind it see-through. It pops in and out by scale, not by alpha, so there is nothing to sort. The rim keeps a
    /// least width in the world for the small hands seen from afar (the stretch and the weather palms, see
    /// <see cref="RimFor"/>): round 8 filmed the stretch's hands as cream outlines on cream paper. Every hand, whatever its
    /// gesture and size, is rimmed at least as boldly as the island's own sheets (<see cref="LeastInkRim"/>), in the same
    /// ink, so a hand over the village belongs to the same drawing as the coast and the houses (a house-sized hand on a
    /// villager used to get a rim finer than any line on the island).
    /// It keeps off words: every frame it is moved aside (sideways or down) until it no longer covers a villager's
    /// speech slip or a card's face as the viewer sees them (a card it pinches, it takes by an outer corner, coming in
    /// from outside the card, and keeps its palm off its face), and aside or up off the words printed on the book's pages and tabs (the seed
    /// sentence, the footer, the ribbon labels; a label it pinches excepted), and it folds away while the villager it acts on is
    /// speaking (their reply), or while a slip it would cover is just going up.
    /// Built once from rounded paper slabs; nothing is allocated per frame.
    ///
    /// Use it from anywhere: <c>GhostHand.Ensure().Show(GhostGesture.Pinch, target)</c> (or <c>ShowPinch(card)</c>), then
    /// <c>Hide()</c>. The coach (CoachView.Demonstrate) shows it beside each hint. It judges what covers what from
    /// <see cref="ViewCamera"/> when one is set (a film camera), else from Camera.main.
    /// </summary>
    public sealed class GhostHand : MonoBehaviour
    {
        /// <summary>How much a hand taking a card by its side edge rises from level (the fingers' downward share): low, so it
        /// lies beside the card it takes rather than over the card behind it.</summary>
        private const float CardPinchRise = 0.25f;
        // How far a hand reaching for a card is already closed into its pinch (Hand.Pose's pinch), so its fingers stay off the card.
        private const float CardReachCurl = 0.65f;

        /// <summary>Seconds for one loop of a gesture.</summary>
        public const float LoopSeconds = 2f;

        /// <summary>
        /// Seconds for one loop of the stretch: longer than the others, so the two hands meet, pinch, and are seen to pull
        /// apart (over <see cref="StretchPullSeconds"/>) and hold before they fold away.
        /// </summary>
        public const float StretchLoopSeconds = 3f;

        /// <summary>How long the stretching hands take to pull from <see cref="StretchStart"/> to <see cref="StretchHalf"/>.</summary>
        public const float StretchPullSeconds = 1.2f;

        /// <summary>Where in the stretch's loop (0..1) the pull starts: once the hands have met and pinched.</summary>
        public const float StretchPullFrom = 0.3f;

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

        // Keeping off words: the offset now applied, how far the hand is folded away for them, and what last frame saw.
        private Vector3 _avoid;
        private float _hush;
        private bool _coveredNewSlip, _pushTooFar;
        private float _begun;          // when the gesture now shown began
        private readonly Vector3[] _corners = new Vector3[4];
        private CardView _pinchCard;   // the card a pinch takes by its corner, or null
        private CardView _heldCard;    // the card ShowPinch named, or null (then the card at the spot, if any)
        private bool _cornerUp;        // the pinch takes the card's upper outer corner (as the viewer sees it), not its lower one
        // The named card's hold, latched every frame it is pinched and kept once it flies off (or folds away): the hand's
        // size for that card, the corner it took and the way it lifts. Round 9's film: on the pick the card started Flying,
        // the hand lost the card's size and corner in one frame, and grew 1.6 times into a fist over the card's face.
        private bool _cardLatched;
        private float _cardScale = 1f;
        private Vector3 _cardPoint, _cardLift;
        private Transform _glow;       // the small sun the palm-up hand lifts
        private Transform _rays;       // its paper rays, turning slowly round it
        private float _glowRise;       // how far above the palm the sun is held this frame, metres (PalmUp)
        private Renderer[] _skinPieces; // both hands' paper pieces (not their ink rims), tinted by gesture (ApplySkin)
        private bool _weatherSkin;
        private Vector4 _shadeSet = new Vector4(0f, 0f, 0f, -1f);
        private float _shadeStrengthSet = -1f;
        private readonly List<(Transform rim, Vector3 size)> _rims = new List<(Transform, Vector3)>();
        private float _rimApplied = -1f, _rimScale = -1f;
        private float _scale = HandScale; // the shown gesture's hand size
        private bool _onVillager;         // the gesture acts on a villager (it follows one), so the hand is island-sized
        private float _pinchSide = 1f;    // +1: a pinch comes in from the viewer's right; -1: from the left
        // Each hand's pieces (paper and ink rim) with their meshes' own boxes, so a card's corners can be tried by where the
        // hand's real pieces would lie on screen (CardCorner), measured as the film's check measures them.
        private (Transform piece, Bounds box)[] _rightPieces, _leftPieces;
        private readonly Vector3[] _cardCorners = new Vector3[4];
        private readonly Vector3[] _wordCorners = new Vector3[4];
        private IslandBuilder _island;    // the island a look points into, for the height of its roofs

        // The words printed on the book (pages, footer, tabs), found once and looked up again now and then.
        private static readonly List<TMP_Text> PageTexts = new List<TMP_Text>();
        private static readonly List<TMP_Text> Found = new List<TMP_Text>();
        private BookView _book;
        private float _pageTextsAt = -10f;
        private const float PageTextsEvery = 1f;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static Material _paperMaterial, _inkMaterial;

        /// <summary>The ghost draws just after the world's opaque paper, with depth, so it sorts by depth like the rest.</summary>
        public const int RenderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 50;

        /// <summary>
        /// The weather palms' card: a deeper, warmer cream than the other hands' (which stand over the book's coloured
        /// cards and pages), so a palm lying over the island's white roofs, lit from above, reads as filled paper.
        /// </summary>
        public static readonly Color WeatherSkin =
            Color.Lerp(Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.22f), FolioPalette.PaperShade, 0.45f);

        /// <summary>The rain palm's shade on the roofs: its radius for each metre of the hand's size, and its darkness.</summary>
        public const float ShadeRadius = 0.11f, ShadeStrength = 0.6f;

        private static readonly int PalmShadeId = Shader.PropertyToID("_WorldsmithPalmShade");
        private static readonly int PalmShadeStrengthId = Shader.PropertyToID("_WorldsmithPalmShadeStrength");

        /// <summary>Width of the ink rim round every piece, metres (in the hand's own size: it shrinks with a smaller hand).</summary>
        public const float InkRim = 0.0012f;

        /// <summary>
        /// The least width of the ink rim in the world, metres, for the stretch's two hands, filmed from a metre off over
        /// cream paper: a line that still reads at that distance (at the book's size the rim is about a millimetre).
        /// </summary>
        public const float StretchInkRim = 0.0022f;

        /// <summary>The least width of the ink rim in the world, metres, for the weather palms over the island.</summary>
        public const float WeatherInkRim = 0.0018f;

        /// <summary>
        /// The least width of the ink rim in the world, metres, for every hand drawn anywhere (the ghost hand in each
        /// gesture, a shrine's paper hand): the island's own rim, so no hand is drawn in a finer line than the island.
        /// </summary>
        public const float LeastInkRim = IslandBuilder.InkRim;

        /// <summary>
        /// Degrees the flat weather palms are tipped toward the viewer from level. The rain hand lies nearly flat, its back
        /// up, over the roofs: round 9's film tipped it 30 degrees, and from a low camera it stood face-on, fingers up, and
        /// read as a raised hand (a wave, a "stop") rather than a palm held down over the village; 8 degrees only keeps it
        /// off its edge. The sun hand stays tipped up to the viewer, its palm open toward them, lifting the light, so the
        /// two gestures stay distinct.
        /// </summary>
        public const float PalmDownTilt = 8f, PalmUpTilt = 26f;

        /// <summary>
        /// The camera that sees the hand, when it is not Camera.main (a film camera that renders by hand): what covers a
        /// word, which corner of a card to take, and which way is up on screen are judged from it.
        /// </summary>
        public static Camera ViewCamera;

        /// <summary>Thickness of the paper cut-out, metres (the palm's; a slim card, not a padded glove).</summary>
        public const float Thickness = 0.0039f;

        /// <summary>The hands' size over the book (cards, ribbons, a page), as a share of the hand they are cut as (a real hand reads as a giant's over the book).</summary>
        public const float HandScale = 0.8f;

        /// <summary>
        /// A hand acting on a villager (a pinch, a look's point) is about as tall as a house on the island: at the book's
        /// size it outweighs the village it reaches into and lies across the villager's words.
        /// </summary>
        public const float VillagerScale = 0.3f;

        /// <summary>The pointing hand of a look: the size of a hand on a villager.</summary>
        public const float LookScale = VillagerScale;

        /// <summary>A palm held over the island for rain or sun: about the size of a cloud over a house.</summary>
        public const float WeatherScale = 0.5f;

        /// <summary>
        /// The two hands of the stretch: the size of the rain palm, so the pair reads as hands at the same framing (round 6
        /// filmed them as two specks), and smaller than a hand over the book, so they fit on the open paper between words.
        /// </summary>
        public const float StretchScale = WeatherScale;

        /// <summary>
        /// How far above the point it acts on the stretch's pinch is held, metres: low over the paper, so the hands are
        /// seen against the page they stand over, not floating past its far edge (round 6 held them 11 cm up).
        /// </summary>
        public const float StretchLift = 0.045f;

        /// <summary>A look's fingertip hovers at least this far above the tallest roof near the villager, metres.</summary>
        public const float LookOverRoofs = 0.04f;

        /// <summary>The furthest each stretching hand pulls from the middle, metres: wide enough to read, not across the book.</summary>
        public const float StretchHalf = 0.072f;

        /// <summary>
        /// Where the stretching hands start, pinched and all but touching: this far each side of the middle, metres. They
        /// pull 2 * (StretchHalf - StretchStart), 12 cm, apart.
        /// </summary>
        public const float StretchStart = 0.012f;

        /// <summary>How far the stretching hands' fingers point down to the pinch, for each unit they point in to it.</summary>
        public const float StretchFingerDrop = 0.7f;

        /// <summary>
        /// How far the stretching hands' fingers turn toward the viewer, for each unit they point in to the pinch: with the
        /// palm to the viewer, so each hand reads as a hand taking hold of the paper's time, not the back of a fist.
        /// </summary>
        public const float StretchFingerToViewer = 0.35f;

        /// <summary>
        /// The way a stretching hand's fingers point (unit length): in to the pinch, down to it and a little toward the
        /// viewer. <paramref name="side"/> is +1 for the hand on the viewer's right (fingers pointing left), -1 for the left;
        /// <paramref name="toward"/> runs level from the viewer to the stretch. The hand itself lies the other way from its
        /// pinch, which is how the filmed demo keeps the whole hand over open paper.
        /// </summary>
        public static Vector3 StretchFingers(Vector3 right, Vector3 up, Vector3 toward, float side) =>
            (-right * side - up * StretchFingerDrop - toward * StretchFingerToViewer).normalized;

        /// <summary>The hand never comes closer to the viewer's eye than this, metres, so it can't fill the view.</summary>
        public const float NearestToEye = 0.22f;

        /// <summary>A villager's slip is "just going up" for this long: the hand stays folded away if it would cover it.</summary>
        private const float FreshSlipSeconds = 0.7f;
        /// <summary>Clear space kept round a slip or card, as a fraction of the view.</summary>
        private const float WordsMargin = 0.015f;
        /// <summary>Past this push (a fraction of the view), the hand folds away instead of flying across the view.</summary>
        private const float MaxPush = 0.3f;

        /// <summary>What is being acted out now (None while hidden).</summary>
        public GhostGesture Gesture => _shownTarget > 0f ? _gesture : GhostGesture.None;

        /// <summary>How much of the hand shows, 0..1: it fades in and out, so it can still be seen just after Hide.</summary>
        public float Shown => _shown;

        /// <summary>
        /// The hand's size (a share of the hand it is cut as) for a gesture: VillagerScale for a pinch or a look on a
        /// villager, WeatherScale for a palm over the island, StretchScale for the stretch, HandScale for the book.
        /// </summary>
        public static float ScaleFor(GhostGesture gesture, bool onVillager)
        {
            switch (gesture)
            {
                case GhostGesture.Look: return LookScale;
                case GhostGesture.Pinch: return onVillager ? VillagerScale : HandScale;
                case GhostGesture.PalmDown:
                case GhostGesture.PalmUp: return WeatherScale;
                case GhostGesture.Stretch: return StretchScale;
                default: return HandScale;
            }
        }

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
            _heldCard = null;
            _follow = null;
            _onVillager = false;
            _at = at;
            _offset = Vector3.zero;
        }

        /// <summary>Act out a gesture on something that may move (a villager), offset in world space from it.</summary>
        public void Show(GhostGesture gesture, Transform follow, Vector3 offset = default)
        {
            if (follow == null) { Hide(); return; }
            Begin(gesture);
            _heldCard = null;
            _follow = follow;
            _onVillager = follow.GetComponentInParent<VillagerView>() != null;
            _offset = offset;
            _at = follow.position + offset;
        }

        /// <summary>
        /// Pinch a card, following it as it lifts and presses: the hand takes it by the outer corner whose hand would lie
        /// over nothing else that reads (another card's face, a speech slip), coming in from outside the card, so its
        /// words stay in sight while it is chosen (round 8 laid the hand across the middle of the card it picked).
        /// </summary>
        public void ShowPinch(CardView card)
        {
            if (card == null) { Hide(); return; }
            Begin(GhostGesture.Pinch);
            _heldCard = card;
            _follow = card.transform;
            _onVillager = false;
            _offset = Vector3.zero;
            _at = card.transform.position;
        }

        /// <summary>Fade out.</summary>
        public void Hide() => _shownTarget = 0f;

        private void Begin(GhostGesture gesture)
        {
            if (gesture == GhostGesture.None) { Hide(); return; }
            if (gesture != _gesture || _shown < 0.02f) { _clock = 0f; _begun = Time.time; } // a new gesture starts from the top of its loop
            _gesture = gesture;
            _shownTarget = 1f;
            _island = null;
            _pinchCard = null; // picked afresh by a pinch's own pose
            _cardLatched = false;
            _cardScale = 1f;
            _pageTextsAt = -10f; // the book's words are looked up afresh for each gesture
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        private void Awake()
        {
            if (_instance == null) _instance = this;
            var paper = PaperMaterial;
            var ink = InkMaterial;
            var skin = Skin; // warm card, not a white glove
            var list = new System.Collections.Generic.List<Renderer>();
            _right = Hand.Build(transform, "Right", 1f, paper, ink, skin, list);
            _left = Hand.Build(transform, "Left", -1f, paper, ink, skin, list);
            var skinPieces = new System.Collections.Generic.List<Renderer>();
            foreach (var r in list)
                if (r != null && r.name != "Ink rim") skinPieces.Add(r);
            _skinPieces = skinPieces.ToArray();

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

            // The sun the palm-up hand lifts: a warm disc in a soft halo, lit from within (by day and night alike), no ink.
            _glow = new GameObject("Sun glow").transform;
            _glow.SetParent(transform, false);
            var halo = Part(_glow, "Halo", PaperMeshes.Blot, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.05f, 0.0008f, 0.05f),
                            paper, Color.Lerp(FolioPalette.Glow, FolioPalette.Paper, 0.35f), list);
            Emit(halo, 0.55f);
            var sun = Part(_glow, "Sun", PaperMeshes.Blot, new Vector3(0f, 0f, -0.0012f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.03f, 0.0008f, 0.03f),
                           paper, FolioPalette.Glow, list);
            Emit(sun, 1.3f);
            // Short paper rays round it, so it reads as a sun held up, not a lamp on the fingers.
            _rays = new GameObject("Rays").transform;
            _rays.SetParent(_glow, false);
            const int rayCount = 10;
            for (var i = 0; i < rayCount; i++)
            {
                var a = 360f * i / rayCount;
                var r = a * Mathf.Deg2Rad;
                var ray = Part(_rays, "Ray", PaperMeshes.Box, new Vector3(Mathf.Cos(r), Mathf.Sin(r), 0f) * 0.035f + new Vector3(0f, 0f, -0.0006f),
                               Quaternion.Euler(0f, 0f, a - 90f), new Vector3(0.0045f, i % 2 == 0 ? 0.013f : 0.009f, 0.0008f),
                               paper, FolioPalette.Glow, list);
                Emit(ray, 1.0f);
            }
            _glow.gameObject.SetActive(false);

            // The hands' ink rims, to widen for a small hand seen from afar (RimFor); the eye keeps its own.
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                if (mf != null && mf.name == "Ink rim" && mf.sharedMesh != null && !mf.transform.IsChildOf(_eye))
                    _rims.Add((mf.transform, mf.sharedMesh.bounds.size));

            _rightPieces = Pieces(_right.Root);
            _leftPieces = Pieces(_left.Root);
            _renderers = list.ToArray();
            SetScale(0f);
        }

        /// <summary>Every piece under a hand that has a mesh, with that mesh's own box (made once).</summary>
        private static (Transform piece, Bounds box)[] Pieces(Transform root)
        {
            var found = new System.Collections.Generic.List<(Transform, Bounds)>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf != null && mf.sharedMesh != null) found.Add((mf.transform, mf.sharedMesh.bounds));
            return found.ToArray();
        }

        /// <summary>Light a piece gives off by day and night alike (the paper shader's _Emission), on its own block.</summary>
        private static void Emit(Transform piece, float amount)
        {
            var r = piece != null ? piece.GetComponent<Renderer>() : null;
            if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(EmissionId)) return;
            Block.Clear();
            r.GetPropertyBlock(Block);
            Block.SetFloat(EmissionId, amount);
            r.SetPropertyBlock(Block);
        }

        /// <summary>
        /// The ink rim's width in the world for a gesture, metres: the stretch's and the weather palms' small hands keep a
        /// rim that reads from where they are filmed (StretchInkRim, WeatherInkRim); every other hand keeps InkRim at its
        /// size. None is ever finer than the island's own rim (LeastInkRim).
        /// </summary>
        public static float RimFor(GhostGesture gesture, float scale)
        {
            var own = Mathf.Max(LeastInkRim, InkRim * scale);
            switch (gesture)
            {
                case GhostGesture.Stretch: return Mathf.Max(StretchInkRim, own);
                case GhostGesture.PalmDown:
                case GhostGesture.PalmUp: return Mathf.Max(WeatherInkRim, own);
                default: return own;
            }
        }

        /// <summary>
        /// Widens every hand piece's ink rim so it is <paramref name="world"/> metres wide at the hand's full size
        /// (_scale); never narrower than it was built (InkRim). The thickness grows by half as much, so a hand seen edge-on
        /// keeps a slim edge. Only when the gesture or its size changes, never per frame.
        /// </summary>
        private void ApplyRim(float world)
        {
            _rimApplied = world;
            _rimScale = _scale;
            var extra = Mathf.Max(0f, world / Mathf.Max(0.05f, _scale) - InkRim);
            for (var i = 0; i < _rims.Count; i++)
            {
                var (rim, size) = _rims[i];
                if (rim == null) continue;
                rim.localScale = new Vector3(1f + 2f * extra / Mathf.Max(1e-5f, size.x),
                                             1f + extra / Mathf.Max(1e-5f, size.y),
                                             1f + 2f * extra / Mathf.Max(1e-5f, size.z));
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            SetShade(Vector3.zero, 0f, 0f);
        }

        private void OnDisable() => SetShade(Vector3.zero, 0f, 0f);

        /// <summary>The other hands' card: warm, not a white glove.</summary>
        private static Color Skin => Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.12f);

        /// <summary>Tints both hands' paper for the gesture: the weather palms' deeper cream (WeatherSkin), else the usual card.</summary>
        private void ApplySkin(bool weather)
        {
            if (weather == _weatherSkin || _skinPieces == null) return;
            _weatherSkin = weather;
            var colour = weather ? WeatherSkin : Skin;
            colour.a = 1f;
            for (var i = 0; i < _skinPieces.Length; i++)
            {
                var r = _skinPieces[i];
                if (r == null) continue;
                Block.Clear();
                r.GetPropertyBlock(Block);
                Block.SetColor(BaseColorId, colour);
                r.SetPropertyBlock(Block);
            }
        }

        /// <summary>
        /// The rain palm's shade (Paper.shader): every piece of paper under <paramref name="centre"/> within
        /// <paramref name="radius"/> metres across, roofs and ground alike, takes a soft shade straight down, as under a hand
        /// held over it, whichever way the sun stands. A radius of 0 takes it away. Written only when it changes.
        /// </summary>
        public void PalmShade(Vector3 centre, float radius, float strength) => SetShade(centre, radius, strength);

        private void SetShade(Vector3 centre, float radius, float strength)
        {
            var v = radius > 0f && strength > 0f ? new Vector4(centre.x, centre.y, centre.z, radius) : Vector4.zero;
            if (v == _shadeSet && Mathf.Abs(strength - _shadeStrengthSet) < 1e-4f) return;
            _shadeSet = v;
            _shadeStrengthSet = strength;
            Shader.SetGlobalVector(PalmShadeId, v);
            Shader.SetGlobalFloat(PalmShadeStrengthId, v.w > 0f ? strength : 0f);
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            _shown = CoreMotion.Damp(_shown, _shownTarget, _shownTarget > _shown ? 6f : 9f, dt);
            if (_shownTarget <= 0f && _shown < 0.01f)
            {
                SetScale(0f);
                SetShade(Vector3.zero, 0f, 0f);
                return;
            }
            _clock += dt;
            if (_follow != null) _at = _follow.position + _offset;
            var loop = _gesture == GhostGesture.Stretch ? StretchLoopSeconds : LoopSeconds;
            var p = (_clock % loop) / loop;
            Pose(p);
        }

        private void Pose(float p)
        {
            var cam = ViewCamera != null ? ViewCamera : Camera.main;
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
            // Folded away while it would cover words (see KeepOffWords).
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            _hush = CoreMotion.Damp(_hush, HushTarget() ? 1f : 0f, 10f, dt);
            var full = Mathf.SmoothStep(0f, 1f, _shown) * loop;
            var k = full * (1f - Mathf.SmoothStep(0f, 1f, _hush));
            _scale = ScaleFor(_gesture, _onVillager);
            // A card smaller than a seed card (a whisper card) is taken by a hand smaller in step with it, so the hand isn't
            // the size of the card and its fingers past the pinch stay in the card's margin (round 15 held a whisper card,
            // 0.46 of a seed card's width, with a hand 0.55 of the size).
            var card = _gesture == GhostGesture.Pinch && !_onVillager ? CardToPinch() : null;
            // Once the named card has gone (flying into its villager), the hand keeps the hold it had on it: no growing,
            // no jump from its corner to its middle, while it lets go.
            var latched = card == null && _cardLatched && _gesture == GhostGesture.Pinch && !ReferenceEquals(_heldCard, null);
            if (card != null) _cardScale = Mathf.Clamp(CardWidth(card) / CardView.Size.x, 0.45f, 1f);
            if (card != null || latched) _scale *= _cardScale;
            var rimWidth = RimFor(_gesture, _scale);
            if (Mathf.Abs(rimWidth - _rimApplied) > 1e-6f || Mathf.Abs(_scale - _rimScale) > 1e-4f) ApplyRim(rimWidth);
            // A hand's reaches and lifts shrink with it, so a small hand doesn't come in from a giant's distance.
            var reachScale = _scale / HandScale;
            // Up as the viewer sees it, for a card's corners.
            var screenUp = cam != null ? cam.transform.up : up;
            // The side a pinch comes in from (and on a card, its corner) is picked while the hand is folded (each loop's
            // start), so it never swaps mid-reach.
            if (_gesture != GhostGesture.Pinch) _pinchSide = 1f;
            else if (!latched && (p < 0.06f || k < 0.02f)) _pinchSide = card != null ? CardCorner(card, cam, viewer, right, up, screenUp) : PinchSide(right);
            var fromLeft = _gesture == GhostGesture.Pinch && _pinchSide < 0f;

            SetActive(_right.Root, !fromLeft);
            SetActive(_left.Root, _gesture == GhostGesture.Stretch || fromLeft);
            SetActive(_eye, _gesture == GhostGesture.Look);
            SetActive(_glow, _gesture == GhostGesture.PalmUp);
            ApplySkin(_gesture == GhostGesture.PalmDown || _gesture == GhostGesture.PalmUp);
            if (_gesture != GhostGesture.PalmDown) SetShade(Vector3.zero, 0f, 0f);

            switch (_gesture)
            {
                case GhostGesture.Pinch:
                {
                    // Reach in from the player's side, pinch, hold a beat, let go. The other fingers fold in as the
                    // index and thumb close, so the pinch reads from any side.
                    // It comes in from the viewer's right and above, the back of the hand to them, fingers pointing down
                    // and to the left; a card it takes by its edge on that side, so the hand stays off its words. On a
                    // villager whose slip hangs on that side it comes in from the left instead, with the left hand.
                    var reach = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.35f));
                    var pinch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.5f, p)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 0.9f, p)));
                    Vector3 target, lift;
                    bool onCard;
                    if (latched)
                    {
                        target = _cardPoint;
                        lift = _cardLift;
                        onCard = true;
                    }
                    else
                    {
                        target = PinchPoint(right, up, screenUp);
                        onCard = _pinchCard != null;
                        lift = onCard ? (_cornerUp ? screenUp : -screenUp) : up;
                        if (onCard && ReferenceEquals(_pinchCard, _heldCard))
                        {
                            _cardPoint = target;
                            _cardLift = lift;
                            _cardLatched = true;
                        }
                    }
                    var side = fromLeft ? -1f : 1f;
                    var hand = fromLeft ? _left : _right;
                    // A card is taken by its outer corner, the hand lying nearly level outside it and coming in from below
                    // it (or from above, for the upper corner), as the viewer sees it, so the hand never lies over the card's
                    // words; anything else from above and the side.
                    var rise = onCard ? CardPinchRise : 0.7f;
                    var rot = Broadside(target, viewer, -right * side - lift * rise, true, 0.25f);
                    var meet = target + up * 0.003f + (right * (0.75f * side) + lift * (rise * 0.93f)) * Mathf.Lerp(0.06f * reachScale, 0f, reach);
                    // A card is reached for with the hand already shaped to pinch (the other fingers folded, little spread):
                    // an open hand reaching to the corner lays its fingers past the pinch point and over the words (round 13,
                    // 0:28, "Ilsa talks about you when you leave." under four open fingers).
                    var shape = onCard ? Mathf.Max(pinch, CardReachCurl * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 1f, p)))) : pinch;
                    hand.Pose(shape, 0f, 0.35f, onCard ? 0.25f : 1f);
                    Place(hand.Root, meet, rot, hand.PinchTip, k * _scale, viewer);
                    break;
                }
                case GhostGesture.PalmDown:
                {
                    // Rain: a flat open hand, palm down, fingers spread and pointing away, settles over the spot high over
                    // the roofs and holds there, pressing down a little: lying nearly flat, the back of the hand up (PalmDownTilt).
                    var settle = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.45f));
                    var height = Mathf.Lerp(0.14f, 0.09f, settle) + 0.004f * Mathf.Sin(_clock * 4f);
                    var at = _at + up * height - toward * 0.03f;
                    _right.Pose(0f, 0f, 0.05f, 1f);
                    Place(_right.Root, at, Flat(toward, up, PalmDownTilt, false), Vector3.zero, k * _scale, viewer);
                    // Its soft shade on the roofs straight under it, under the middle of the hand (the palm and the spread
                    // fingers), a little darker and tighter as it settles lower, and growing and going with the hand.
                    var middle = _right.Root.position + _right.Root.forward * (0.035f * k * _scale);
                    PalmShade(middle, ShadeRadius * _scale * Mathf.Lerp(1.15f, 1f, settle) * k, ShadeStrength * Mathf.Lerp(0.7f, 1f, settle) * k);
                    break;
                }
                case GhostGesture.PalmUp:
                {
                    // Sun: a flat hand palm up, fingers cupped and pointing away, rising as if lifting the sky, the palm's
                    // face to the viewer (PalmUpTilt), a small sun glowing up off it (placed below, once the hand has moved).
                    var rise = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01(p / 0.6f));
                    var at = _at + up * Mathf.Lerp(0.07f, 0.11f, rise) - toward * 0.03f;
                    _right.Pose(0f, 0f, 0.45f, 0.75f);
                    Place(_right.Root, at, Flat(toward, up, PalmUpTilt, true), Vector3.zero, k * _scale, viewer);
                    break;
                }
                case GhostGesture.Stretch:
                {
                    // Both hands come in all but touching and pinch, then pull apart (StretchPullSeconds, 12 cm) and hold
                    // before they fold away: far enough to read as a stretch, never so far that one ends up across the
                    // other page or over the words beside the island.
                    var pinch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.22f, p));
                    var pullTo = StretchPullFrom + StretchPullSeconds / StretchLoopSeconds;
                    var apart = CubicBezier.EaseInOut.Evaluate(Mathf.InverseLerp(StretchPullFrom, pullTo, p));
                    var half = Mathf.Lerp(StretchStart, StretchHalf, apart);
                    // Each hand stands up to the viewer, its palm to them, fingers pointing down and in to the pinch and a
                    // little toward them (StretchFingers): the back of the hand read as a fist in round 7.
                    var centre = _at + up * StretchLift;
                    var rotR = Broadside(centre + right * half, viewer, StretchFingers(right, up, toward, 1f), false, 0.25f);
                    var rotL = Broadside(centre - right * half, viewer, StretchFingers(right, up, toward, -1f), false, 0.25f);
                    _right.Pose(pinch, 0f, 0.35f, 1f);
                    _left.Pose(pinch, 0f, 0.35f, 1f);
                    Place(_right.Root, centre + right * half, rotR, _right.PinchTip, k * _scale, viewer);
                    Place(_left.Root, centre - right * half, rotL, _left.PinchTip, k * _scale, viewer);
                    break;
                }
                case GhostGesture.Swipe:
                {
                    // An open hand, fingers together and up, its back to the viewer and leaning into the sweep, sweeps
                    // across the book, left to right, like turning a page.
                    var sweep = CubicBezier.EaseInOut.Evaluate(Mathf.InverseLerp(0.1f, 0.8f, p));
                    var at = _at + up * 0.06f + right * Mathf.Lerp(-0.14f, 0.14f, sweep) - toward * 0.04f;
                    _right.Pose(0f, 0f, 0.1f, 0.2f);
                    Place(_right.Root, at, Broadside(at, viewer, up + right * 0.35f + toward * 0.3f, true, 0.25f), Vector3.zero, k * HandScale, viewer);
                    break;
                }
                case GhostGesture.Look:
                {
                    // An eye hovers over the villager, clear of the roofs round them, turned to the player, and blinks
                    // once a loop; below it, from the player's side, a small hand points down at the villager: look here.
                    var roofs = RoofsAbove(_at, up);
                    var bob = 0.003f * Mathf.Sin(_clock * 3f);
                    // A little to the left, as the player sees it, so the hand coming in from the right never covers it.
                    var eyeAt = _at + up * (Mathf.Max(0.035f, roofs + 0.014f) + bob) - right * 0.012f;
                    var away = eyeAt - viewer;
                    // Turned to the viewer upright on their screen (the camera's up, not the world's), so a steep camera
                    // doesn't see it rolled.
                    var eyeUp = Vector3.ProjectOnPlane(screenUp, away);
                    if (eyeUp.sqrMagnitude < 1e-8f) eyeUp = up;
                    Place(_eye, eyeAt, away.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(away, eyeUp) : facing, Vector3.zero, k, viewer);
                    var blink = Mathf.Clamp01(1f - Mathf.Abs(p - 0.6f) / 0.05f);
                    _eyeLid.localScale = new Vector3(0.037f, 0.021f * blink, 0.002f);
                    // The pointing hand is house-sized (LookScale), held up from the player's side and a little to the right: the
                    // index aims steeply down at the villager's head, its tip hovering LookOverRoofs above the tallest
                    // roof near them, so the hand floats over the village and never lies on it, and the palm, further
                    // up the finger, is nearer the player than the tip.
                    var point = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / 0.25f));
                    var aim = _at + up * 0.02f;
                    var dir = (toward * 0.42f - right * 0.18f - up * 0.89f).normalized;
                    var drop = -Vector3.Dot(dir, up);
                    var over = Mathf.Max(0.035f, roofs + LookOverRoofs - 0.02f) + 0.002f * Mathf.Sin(_clock * 3f + 1f);
                    var tip = aim - dir * (over / Mathf.Max(0.2f, drop));
                    _right.Pose(0f, point, 0.2f, 0.3f);
                    Place(_right.Root, tip, Broadside(aim, viewer, dir, true, 0.3f), _right.PointTip, k * _scale, viewer);
                    break;
                }
            }
            if (_gesture == GhostGesture.PalmUp) _glowRise = GlowRise(p);
            KeepOffWords(cam, dt, full);
            if (_gesture == GhostGesture.PalmUp) PlaceGlow(p, k, viewer, screenUp);
            SetScale(k);
        }

        /// <summary>
        /// The sun-palm's small sun: a warm disc that rises off the palm as the hand lifts and breathes a little, turned to
        /// the viewer, as big as the hand is (made at the weather palm's size).
        /// </summary>
        private void PlaceGlow(float p, float k, Vector3 viewer, Vector3 screenUp)
        {
            var palm = _right.Root;
            var size = _scale / WeatherScale;
            var lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.6f, p));
            var at = palm.position + Vector3.up * GlowRise(p);
            var away = at - viewer;
            var face = Vector3.ProjectOnPlane(screenUp, away);
            if (face.sqrMagnitude < 1e-8f) face = Vector3.up;
            var rot = away.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(away, face) : _glow.rotation;
            var breathe = 1f + 0.06f * Mathf.Sin(_clock * 3.2f);
            var s = Mathf.Max(0.0001f, k * size * (0.4f + 0.6f * lift) * breathe);
            _glow.SetPositionAndRotation(at, rot);
            _glow.localScale = new Vector3(s, s, s);
            if (_rays != null) _rays.localRotation = Quaternion.Euler(0f, 0f, -_clock * 14f);
        }

        /// <summary>
        /// How far above the sun palm its sun is held at <paramref name="p"/> of the loop, metres: rising as the hand lifts
        /// to about a hand's height (the hand is about 0.15 of its scale long, fingers included), so a clear gap of air
        /// lies between the cupped fingertips and the sun: held up, not screwed onto the fingers like a bulb.
        /// </summary>
        private float GlowRise(float p)
        {
            var lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.6f, p));
            return (0.045f + 0.06f * lift) * (_scale / WeatherScale);
        }

        /// <summary>
        /// A flat hand held level in the air, fingers pointing along <paramref name="toward"/> (away from the viewer),
        /// tipped up by <paramref name="tilt"/> degrees so the face of it turns toward the viewer: palm down (the back up and
        /// to the viewer) for rain, or palm up (the palm up and to the viewer) for sun.
        /// </summary>
        public static Quaternion Flat(Vector3 toward, Vector3 up, float tilt, bool palmUp)
        {
            var a = tilt * Mathf.Deg2Rad;
            var fingers = toward * Mathf.Cos(a) + up * Mathf.Sin(a);
            var back = up * Mathf.Cos(a) - toward * Mathf.Sin(a); // the back of the hand (+y): up, tipped to the viewer
            if (fingers.sqrMagnitude < 1e-8f) fingers = Vector3.forward;
            return Quaternion.LookRotation(fingers.normalized, palmUp ? -back : back);
        }

        /// <summary>The card a pinch acts on: the one ShowPinch named, else the card at the spot (as PinchPoint finds it), or null.</summary>
        private CardView CardToPinch()
        {
            if (_heldCard != null && _heldCard.isActiveAndEnabled && !_heldCard.Flying) return _heldCard;
            if (_heldCard != null) return null; // the named card is flying off: the hand just lets go where it is
            CardView found = null;
            var best = float.MaxValue;
            var cards = CardView.Live;
            for (var i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                if (c == null || c.Flying) continue;
                var half = Mathf.Max(c.FaceSize.x, c.FaceSize.y) * 0.5f + 0.01f;
                var d = (c.transform.position - _at).sqrMagnitude;
                if (d < half * half && d < best) { best = d; found = c; }
            }
            return found;
        }

        /// <summary>A card's width in the world, as it is drawn now.</summary>
        private float CardWidth(CardView card)
        {
            card.FaceCorners(_corners);
            return Vector3.Distance(_corners[0], _corners[1]);
        }

        private readonly Vector3[] _otherCorners = new Vector3[4];

        /// <summary>
        /// Picks the corner of a card a pinch takes (_cornerUp) and returns the side the hand comes in from (+1 the viewer's
        /// right). Each corner is tried with the hand itself: posed as it reaches (CardReachCurl) and as it closes, and put
        /// where it would take hold, each of its pieces is measured on screen as the film's check measures it (its own turned
        /// box) against the card's own words, against anything else that reads (another card's face, a speech slip), and
        /// against the frame's edge; the corner whose hand lies least over any of them wins, a lower corner before an upper
        /// and the right before the left among equals, and never one whose hand would dip under a card lying flat (a seed
        /// card on the page). Round 15 judged a corner by a square beside it, priced in the frame's area, so a whisper hand
        /// that lay between two cards cost less than the left side's small preference: it came in from the right between the
        /// taken card and the next, was pushed off the next card's face, and lay over the taken card's words.
        /// </summary>
        private float CardCorner(CardView card, Camera cam, Vector3 viewer, Vector3 right, Vector3 up, Vector3 screenUp)
        {
            _cornerUp = false;
            if (cam == null) return 1f;
            card.FaceCorners(_cardCorners);
            var centre = (_cardCorners[0] + _cardCorners[1] + _cardCorners[2] + _cardCorners[3]) * 0.25f;
            var lowest = float.MaxValue;
            for (var i = 0; i < 4; i++) lowest = Mathf.Min(lowest, _cardCorners[i].y);
            var lying = Mathf.Abs(Vector3.Dot(card.transform.forward, Vector3.up)) > 0.6f;
            var words = default(Rect);
            var hasWords = card.WordCorners(_wordCorners) && ViewportBox(cam, _wordCorners, out words) && words.width * words.height > 1e-8f;
            var bestCost = float.MaxValue;
            var bestSide = 1f;
            var length = 0.09f * _scale;
            for (var i = 0; i < 4; i++)
            {
                var d = _cardCorners[i] - centre;
                var side = Vector3.Dot(d, right) >= 0f ? 1f : -1f;
                var upper = Vector3.Dot(d, screenUp) > 0f;
                var cost = (upper ? 0.15f : 0f) + (side < 0f ? 0.1f : 0f);
                // Where the hand lies, roughly: out to the side of the corner and a little past it, below or above as the corner is.
                var rough = _cardCorners[i] + right * (side * 0.75f * length) + (upper ? screenUp : -screenUp) * (CardPinchRise * 0.93f * length);
                if (lying && rough.y < lowest - 0.004f) cost += 10f;
                if (cam.WorldToViewportPoint(rough).z <= 0.01f) cost += 10f;
                // The hand itself, where PinchPoint would put it for this corner and posed as Pose's pinch case poses it.
                var target = HoldPoint(_cardCorners, centre, side, upper, right, screenUp);
                var lift = upper ? screenUp : -screenUp;
                var rot = Broadside(target, viewer, -right * side - lift * CardPinchRise, true, 0.25f);
                var hand = side < 0f ? _left : _right;
                var pieces = side < 0f ? _leftPieces : _rightPieces;
                float ownWords = 0f, others = 0f, outside = 0f, area = 0f;
                for (var pose = 0; pose < 2 && pieces != null; pose++)
                {
                    hand.Pose(pose == 0 ? CardReachCurl : 1f, 0f, 0.35f, 0.25f);
                    Place(hand.Root, target + up * 0.003f, rot, hand.PinchTip, _scale, viewer);
                    for (var j = 0; j < pieces.Length; j++)
                    {
                        if (pieces[j].piece == null) continue;
                        if (!PieceBox(cam, pieces[j].piece, pieces[j].box, out var box)) { outside += 1f; area += 1f; continue; }
                        var a = box.width * box.height;
                        area += a;
                        if (hasWords) ownWords = Mathf.Max(ownWords, SharedArea(words, box) / (words.width * words.height));
                        others += Covered(cam, box, card);
                        outside += a - SharedArea(new Rect(0f, 0f, 1f, 1f), box);
                    }
                }
                // Any of the card's own words under a piece (past a sliver) outweighs every preference; then what else reads,
                // and the frame's edge, by the share of the hand over them.
                cost += 10f * Mathf.Max(0f, ownWords - 0.01f);
                if (area > 1e-8f) cost += 2f * Mathf.Min(1f, others / area) + 2f * Mathf.Min(1f, outside / area);
                if (cost < bestCost) { bestCost = cost; bestSide = side; _cornerUp = upper; }
            }
            return bestSide;
        }

        /// <summary>
        /// The corner of a card (its four <paramref name="corners"/> about <paramref name="centre"/>) a hand coming in from
        /// <paramref name="side"/> takes, the upper or lower one as the viewer sees it: the one furthest out on that side and
        /// toward that edge, a hair in from it, so the fingers close on the card, not on the air beside it.
        /// </summary>
        private static Vector3 HoldPoint(Vector3[] corners, Vector3 centre, float side, bool upper, Vector3 right, Vector3 screenUp)
        {
            var corner = centre;
            var most = float.MinValue;
            var vertical = upper ? 1f : -1f;
            for (var i = 0; i < 4; i++)
            {
                var d = corners[i] - centre;
                var score = Vector3.Dot(d, right) * side + Vector3.Dot(d, screenUp) * vertical;
                if (score > most) { most = score; corner = corners[i]; }
            }
            return Vector3.MoveTowards(corner, centre, 0.003f);
        }

        /// <summary>A hand piece's own box (its mesh's bounds, turned with it) on screen, in viewport units; false if any of it is behind the eye.</summary>
        private static bool PieceBox(Camera cam, Transform piece, Bounds local, out Rect rect)
        {
            rect = default;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            var c = local.center;
            var e = local.extents;
            for (var k = 0; k < 8; k++)
            {
                var w = piece.TransformPoint(c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z));
                var v = cam.WorldToViewportPoint(w);
                if (v.z <= cam.nearClipPlane) return false;
                x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
                y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
            }
            rect = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        /// <summary>The screen box (viewport units) round four world points; false if any is behind the eye.</summary>
        private static bool ViewportBox(Camera cam, Vector3[] corners, out Rect rect)
        {
            rect = default;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (var i = 0; i < 4; i++)
            {
                var v = cam.WorldToViewportPoint(corners[i]);
                if (v.z <= 0.01f) return false;
                x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
                y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
            }
            rect = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        /// <summary>The area two screen rectangles share (0 when apart).</summary>
        private static float SharedArea(Rect a, Rect b)
        {
            var dx = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            var dy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return dx > 0f && dy > 0f ? dx * dy : 0f;
        }

        /// <summary>The viewport area of <paramref name="rect"/> over other cards' faces and speech slips, as the camera sees them.</summary>
        private float Covered(Camera cam, Rect rect, CardView except)
        {
            var area = 0f;
            var cards = CardView.Live;
            for (var i = 0; i < cards.Count; i++)
            {
                var other = cards[i];
                if (other == null || other == except || other.Flying || !other.isActiveAndEnabled) continue;
                other.FaceCorners(_otherCorners);
                area += OverlapOnScreen(cam, rect, _otherCorners);
            }
            var live = VillagerView.Live;
            for (var i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || !v.TrySlipCorners(_otherCorners)) continue;
                area += OverlapOnScreen(cam, rect, _otherCorners);
            }
            return area;
        }

        private static float OverlapOnScreen(Camera cam, Rect rect, Vector3[] corners)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (var i = 0; i < 4; i++)
            {
                var c = cam.WorldToViewportPoint(corners[i]);
                if (c.z <= 0.01f) return 0f;
                x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x);
                y0 = Mathf.Min(y0, c.y); y1 = Mathf.Max(y1, c.y);
            }
            var dx = Mathf.Min(rect.xMax, x1) - Mathf.Max(rect.xMin, x0);
            var dy = Mathf.Min(rect.yMax, y1) - Mathf.Max(rect.yMin, y0);
            return dx > 0f && dy > 0f ? dx * dy : 0f;
        }

        /// <summary>
        /// The side a pinch comes in from: +1 (the viewer's right) unless a villager speaking at the spot it pinches has
        /// their slip on that side, as the viewer sees it; then -1, so the hand reaches in from the side away from the words.
        /// </summary>
        private float PinchSide(Vector3 right)
        {
            if (!_onVillager) return 1f;
            var lean = 0f;
            var live = VillagerView.Live;
            for (var i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || !v.Speaking) continue;
                var mine = _follow != null && (v.transform == _follow || _follow.IsChildOf(v.transform));
                if (!mine && (v.transform.position - _at).sqrMagnitude > 0.08f * 0.08f) continue;
                lean += Vector3.Dot(v.SpeechCentre - _at, right);
            }
            return lean > 0f ? -1f : 1f;
        }

        /// <summary>
        /// Whether the hand should fold away for words: the villager it acts on is speaking (their reply), or last
        /// frame it covered a slip that is just going up, or the push needed to clear the words was too far.
        /// </summary>
        private bool HushTarget()
        {
            if (_coveredNewSlip || _pushTooFar) return true;
            var live = VillagerView.Live;
            for (var i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || !v.Speaking) continue;
                // Only words said since the gesture began: the reply to it. Earlier words are stepped round instead.
                if (v.SpeakingFor > Time.time - _begun) continue;
                if (_follow != null && (v.transform == _follow || _follow.IsChildOf(v.transform))) return true;
                if ((v.transform.position - _at).sqrMagnitude < 0.06f * 0.06f) return true;
            }
            return false;
        }

        /// <summary>
        /// Moves the shown parts aside (sideways or down, eased) until, as the viewer sees them, none covers a speech
        /// slip or a card's face (the card being pinched aside), and notes when that can't be done cheaply.
        /// </summary>
        /// <param name="full">The scale the hand would have if it were not folded away, so a hand hidden for words
        /// keeps checking where it would be, and doesn't pop back over them.</param>
        private void KeepOffWords(Camera cam, float dt, float full)
        {
            var goal = Vector3.zero;
            _coveredNewSlip = false;
            _pushTooFar = false;
            if (cam != null)
            {
                RefreshPageTexts();
                var push = Vector2.zero;
                var depth = 0f;
                for (var part = 0; part < 4; part++)
                {
                    // The sun held over the sun palm counts as part of the hand: it moves with it, so it is kept off the
                    // words too.
                    var sun = part == 3;
                    if (sun && _gesture != GhostGesture.PalmUp) continue;
                    var t = part == 0 || sun ? _right.Root : part == 1 ? _left.Root : _eye;
                    if (t == null || !t.gameObject.activeSelf) continue;
                    var s = Mathf.Max(t.localScale.x, full * (part == 2 ? 1f : _scale));
                    if (s < 0.02f) continue;
                    // A part as a circle on screen: the hand's middle (a little up its fingers) and its reach.
                    var centre = sun ? t.position + Vector3.up * _glowRise : part == 2 ? t.position : t.TransformPoint(new Vector3(0f, 0f, 0.025f));
                    var radius = sun ? 0.045f * s / WeatherScale : (part == 2 ? 0.026f : 0.07f) * s;
                    var c = cam.WorldToViewportPoint(centre);
                    if (c.z <= 0.01f) continue;
                    var edge = cam.WorldToViewportPoint(centre + cam.transform.right * radius);
                    var rv = Mathf.Abs(edge.x - c.x);
                    // The palm alone, for the card being pinched: the fingertips must touch its edge, the palm keeps off it.
                    var palm = cam.WorldToViewportPoint(t.position);
                    var palmEdge = cam.WorldToViewportPoint(t.position + cam.transform.right * (0.036f * s));
                    var palmR = palm.z > 0.01f ? Mathf.Abs(palmEdge.x - palm.x) : 0f;
                    // Two passes: a push off one slip can land on another.
                    for (var pass = 0; pass < 2; pass++)
                        if (!Clear(cam, new Vector2(c.x, c.y), rv, new Vector2(palm.x, palm.y), part == 0 ? palmR : 0f, ref push)) break;
                    depth = Mathf.Max(depth, c.z);
                }
                if (push.magnitude > MaxPush) _pushTooFar = true;
                else if (push.sqrMagnitude > 0f && depth > 0f)
                {
                    // Viewport units to metres at the hand's depth.
                    var h = 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    goal = cam.transform.right * (push.x * h * cam.aspect) + cam.transform.up * (push.y * h);
                }
            }
            _avoid = Vector3.Lerp(_avoid, goal, 1f - Mathf.Exp(-12f * dt));
            if (_avoid.sqrMagnitude < 1e-10f) return;
            if (_right.Root.gameObject.activeSelf) _right.Root.position += _avoid;
            if (_left.Root.gameObject.activeSelf) _left.Root.position += _avoid;
            if (_eye.gameObject.activeSelf) _eye.position += _avoid;
        }

        /// <summary>
        /// Pushes a circle on screen (viewport units, centred at <paramref name="p"/> plus the push so far) off every
        /// speech slip and card face it overlaps, adding to <paramref name="push"/>. Returns whether it moved. Never
        /// upward, where a slip's words usually continue. The card being pinched is kept clear of the palm's circle
        /// (<paramref name="palm"/>, <paramref name="palmR"/>; none when 0) instead, since the fingertips take its edge.
        /// </summary>
        private bool Clear(Camera cam, Vector2 p, float rv, Vector2 palm, float palmR, ref Vector2 push)
        {
            var moved = false;
            var live = VillagerView.Live;
            for (var i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || !v.TrySlipCorners(_corners)) continue;
                if (PushOff(cam, p, rv, ref push))
                {
                    moved = true;
                    if (v.SpeakingFor < FreshSlipSeconds) _coveredNewSlip = true;
                }
            }
            var cards = CardView.Live;
            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card == null || card.Flying) continue;
                card.FaceCorners(_corners);
                // The card being pinched is the one the hand must touch: only its palm keeps off that one's face.
                if (card == _pinchCard)
                {
                    if (palmR > 0f && PushOff(cam, palm, palmR, ref push)) moved = true;
                    continue;
                }
                // With no card picked, the one at the spot is the one acted on.
                var half = Mathf.Max(card.FaceSize.x, card.FaceSize.y) * 0.5f + 0.01f;
                if (_pinchCard == null && (card.transform.position - _at).sqrMagnitude < half * half) continue;
                // Once one is pinched, its corner was chosen with the hand's own pieces kept off its neighbours (CardCorner),
                // so they push it no further: the hand's wide circle reached across the narrow gap of a whisper fan, and the
                // push off the next card drove the hand sideways over the pinched card's own words (round 15's film, 0:33).
                if (_pinchCard != null) continue;
                if (PushOff(cam, p, rv, ref push)) moved = true;
            }
            // The words printed on the book: the hand lifts or steps off them (any way: they lie flat under it).
            for (var i = 0; i < PageTexts.Count; i++)
            {
                var text = PageTexts[i];
                if (!TextCorners(text)) continue;
                if (PushOff(cam, p, rv, ref push, anyWay: true)) moved = true;
            }
            return moved;
        }

        /// <summary>
        /// Looks up the words printed on the book (its pages, footer and ribbon tabs, not the cards, which are kept
        /// clear of on their own) when the gesture starts and about once a second after, never per frame.
        /// </summary>
        private void RefreshPageTexts()
        {
            if (Time.time - _pageTextsAt < PageTextsEvery && Time.time >= _pageTextsAt) return;
            _pageTextsAt = Time.time;
            PageTexts.Clear();
            if (_book == null) _book = FindAnyObjectByType<BookView>();
            if (_book == null) return;
            _book.GetComponentsInChildren(true, Found);
            for (var i = 0; i < Found.Count; i++)
            {
                var t = Found[i];
                if (t != null && t.GetComponentInParent<CardView>(true) == null) PageTexts.Add(t);
            }
            Found.Clear();
        }

        /// <summary>
        /// The four corners of what a page text shows (its laid-out words, not its box) in _corners, world space;
        /// false while it shows nothing, or when it is the label the hand is pinching.
        /// </summary>
        private bool TextCorners(TMP_Text text)
        {
            if (text == null || !text.isActiveAndEnabled || string.IsNullOrEmpty(text.text) || text.color.a < 0.05f || text.alpha < 0.05f) return false;
            var b = text.textBounds;
            if (!(b.size.x > 1e-5f) || !(b.size.y > 1e-5f)) return false;
            var t = text.transform;
            if (_gesture == GhostGesture.Pinch)
            {
                // The ribbon label a pinch takes hold of is its target, not words to keep off.
                var local = t.InverseTransformPoint(_at);
                var margin = 0.02f / Mathf.Max(1e-4f, t.lossyScale.x);
                if (local.x > b.min.x - margin && local.x < b.max.x + margin && local.y > b.min.y - margin && local.y < b.max.y + margin) return false;
            }
            _corners[0] = t.TransformPoint(new Vector3(b.min.x, b.min.y, 0f));
            _corners[1] = t.TransformPoint(new Vector3(b.max.x, b.min.y, 0f));
            _corners[2] = t.TransformPoint(new Vector3(b.max.x, b.max.y, 0f));
            _corners[3] = t.TransformPoint(new Vector3(b.min.x, b.max.y, 0f));
            return true;
        }

        /// <summary>
        /// How far above <paramref name="at"/> (along <paramref name="up"/>, metres) the tallest roof within a few
        /// cells of it stands, or 0 when there is no island or no roof near it.
        /// </summary>
        private float RoofsAbove(Vector3 at, Vector3 up)
        {
            if (_island == null)
            {
                if (_follow != null) _island = _follow.GetComponentInParent<IslandBuilder>();
                if (_island == null) _island = FindAnyObjectByType<IslandBuilder>();
                if (_island == null) return 0f;
            }
            var t = _island.transform;
            var local = t.InverseTransformPoint(at);
            var top = _island.RoofTopNear(local, _island.CellSize * 2.5f);
            var roof = t.TransformPoint(new Vector3(local.x, top, local.z));
            return Mathf.Max(0f, Vector3.Dot(roof - at, up));
        }

        /// <summary>
        /// The push (added to <paramref name="push"/>) that takes the circle off the rectangle in _corners, if they overlap:
        /// sideways or down, or with <paramref name="anyWay"/> up too.
        /// </summary>
        private bool PushOff(Camera cam, Vector2 p, float rv, ref Vector2 push, bool anyWay = false)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            for (var i = 0; i < 4; i++)
            {
                var c = cam.WorldToViewportPoint(_corners[i]);
                if (c.z <= 0.01f) return false; // behind the eye: it can't be covered
                xMin = Mathf.Min(xMin, c.x); xMax = Mathf.Max(xMax, c.x);
                yMin = Mathf.Min(yMin, c.y); yMax = Mathf.Max(yMax, c.y);
            }
            xMin -= WordsMargin; xMax += WordsMargin; yMin -= WordsMargin; yMax += WordsMargin;
            var at = p + push;
            float dx, dy;
            var hit = anyWay
                ? KeepClear.PushOffAnyWay(at.x, at.y, rv, xMin, yMin, xMax, yMax, out dx, out dy)
                : KeepClear.PushOff(at.x, at.y, rv, xMin, yMin, xMax, yMax, out dx, out dy);
            if (!hit) return false;
            push += new Vector2(dx, dy);
            return true;
        }

        /// <summary>
        /// Where a pinch takes hold. A card (the one ShowPinch named, or the one at the spot) it takes by the outer corner
        /// CardCorner chose (on the side the hand comes from, lower or upper as the viewer sees it), a hair in from it, so
        /// the hand stays outside the card and off its words; anything else, where it is.
        /// </summary>
        private Vector3 PinchPoint(Vector3 right, Vector3 up, Vector3 screenUp)
        {
            _pinchCard = CardToPinch();
            if (_pinchCard == null) return _at;
            _pinchCard.FaceCorners(_corners);
            var centre = (_corners[0] + _corners[1] + _corners[2] + _corners[3]) * 0.25f;
            return HoldPoint(_corners, centre, _pinchSide, _cornerUp, right, screenUp);
        }

        /// <summary>
        /// A hand's rotation that stands it up to the viewer: its fingers (+z) point along <paramref name="fingers"/> as
        /// the viewer sees it, turned across the line of sight so the broad of the hand faces them, with
        /// <paramref name="depth"/> (0..1) of the hint's own way into the scene kept, so it is a hand in the room and not
        /// a sticker on the lens. Its back (+y) is to the viewer, or its palm when <paramref name="backToViewer"/> is false.
        /// </summary>
        private static Quaternion Broadside(Vector3 at, Vector3 viewer, Vector3 fingers, bool backToViewer, float depth)
        {
            var v = at - viewer;
            if (v.sqrMagnitude < 1e-8f) v = Vector3.forward;
            v.Normalize();
            if (fingers.sqrMagnitude < 1e-8f) fingers = Vector3.up;
            var f = Vector3.ProjectOnPlane(fingers, v);
            if (f.sqrMagnitude < 1e-8f) f = Vector3.ProjectOnPlane(Vector3.up, v);
            if (f.sqrMagnitude < 1e-8f) f = Vector3.up;
            f = Vector3.Slerp(f.normalized, fingers.normalized, Mathf.Clamp01(depth)).normalized;
            var y = Vector3.ProjectOnPlane(backToViewer ? -v : v, f);
            if (y.sqrMagnitude < 1e-8f) y = Vector3.ProjectOnPlane(Vector3.up, f);
            if (y.sqrMagnitude < 1e-8f) y = Vector3.forward;
            return Quaternion.LookRotation(f, y.normalized);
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
        /// One low-poly paper hand: a rounded palm and a wrist; four tapered fingers of two segments each, jointed at
        /// the knuckle and the middle joint and fanned apart; a thumb of two segments that bends to meet the index.
        /// Every piece is rimmed in ink, so the joints show as creases and the fingers read apart. The palm faces -y,
        /// the fingers run along +z; x mirrors for the left hand (side -1).
        /// </summary>
        private sealed class Hand
        {
            public Transform Root;
            /// <summary>Where index and thumb meet in a full pinch, in the hand's space.</summary>
            public Vector3 PinchTip { get; private set; }
            /// <summary>The tip of the pointing index, in the hand's space.</summary>
            public Vector3 PointTip { get; private set; }

            private Transform[] _knuckles, _joints;
            private Transform _thumb, _thumbJoint;
            private float _side;
            private Vector3 _thumbRoot, _thumbRestTip, _thumbTuck;

            // Index, middle, ring, little: knuckle x (right hand), segment lengths, width, and fan angle (degrees).
            private static readonly float[] FingerX = { -0.0255f, -0.0085f, 0.0085f, 0.0245f };
            private static readonly float[] Proximal = { 0.040f, 0.044f, 0.041f, 0.032f };
            private static readonly float[] Distal = { 0.032f, 0.035f, 0.032f, 0.026f };
            // Slim card fingers, not a glove's: about four fifths of a padded finger's width, tapering to the tips.
            private static readonly float[] Width = { 0.0118f, 0.0122f, 0.0115f, 0.0102f };
            private static readonly float[] Fan = { -9f, -3f, 4f, 11f };
            private const float Taper = 0.7f;    // a distal segment's width, as a share of its proximal one
            private const float PalmWidth = 0.066f, PalmLength = 0.07f, PalmCorner = 0.012f;
            private const float KnuckleZ = 0.5f * PalmLength - 0.003f;
            // Each segment reaches a little back into the one before, so a joint leaves no notch as it bends.
            private const float Overlap = 0.004f;
            // Fingers and thumb are a hair thinner than the palm, so where they overlap it the palm's faces win cleanly.
            private const float DigitThickness = Thickness - 0.0006f;
            private const float ThumbProximal = 0.038f, ThumbDistal = 0.032f, ThumbWidth = 0.0138f;
            private static readonly Vector3 ThumbRoot = new Vector3(-0.034f, -0.004f, -0.004f);
            private static readonly Vector3 ThumbRest = new Vector3(-0.62f, -0.12f, 0.78f);
            // The pinch: index curl at the knuckle and the middle joint, and how far the fan closes.
            private const float PinchKnuckle = 55f, PinchJoint = 70f, PinchFan = 0.25f;

            public static Hand Build(Transform parent, string name, float side, Material paper, Material ink, Color skin,
                                     System.Collections.Generic.List<Renderer> list)
            {
                var h = new Hand { _side = side };
                h.Root = new GameObject(name + " hand").transform;
                h.Root.SetParent(parent, false);
                Piece(h.Root, "Palm", Vector3.zero, PalmWidth, PalmLength, Thickness, PalmCorner, paper, ink, skin, list);
                Piece(h.Root, "Wrist", new Vector3(0.004f * side, 0f, -0.5f * PalmLength - 0.012f), 0.05f, 0.03f, DigitThickness,
                      0.008f, paper, ink, skin, list);
                h._knuckles = new Transform[4];
                h._joints = new Transform[4];
                for (int i = 0; i < 4; i++)
                {
                    var knuckle = new GameObject("Finger " + i).transform;
                    knuckle.SetParent(h.Root, false);
                    knuckle.localPosition = new Vector3(FingerX[i] * side, 0f, KnuckleZ);
                    var pl = Proximal[i] + Overlap;
                    Piece(knuckle, "Proximal", new Vector3(0f, 0f, 0.5f * pl - Overlap), Width[i], pl, DigitThickness, 0.45f * Width[i],
                          paper, ink, skin, list);
                    var joint = new GameObject("Joint").transform;
                    joint.SetParent(knuckle, false);
                    joint.localPosition = new Vector3(0f, 0f, Proximal[i]);
                    var dl = Distal[i] + Overlap;
                    var dw = Width[i] * Taper;
                    Piece(joint, "Distal", new Vector3(0f, 0f, 0.5f * dl - Overlap), dw, dl, DigitThickness - 0.0002f,
                          0.5f * dw, paper, ink, skin, list);
                    h._knuckles[i] = knuckle;
                    h._joints[i] = joint;
                }

                h._thumbRoot = new Vector3(ThumbRoot.x * side, ThumbRoot.y, ThumbRoot.z);
                var rest = new Vector3(ThumbRest.x * side, ThumbRest.y, ThumbRest.z).normalized;
                h._thumbRestTip = h._thumbRoot + rest * (ThumbProximal + ThumbDistal) * 0.97f;
                // Tucked under the index for a point.
                h._thumbTuck = new Vector3(-0.012f * side, -0.016f, 0.034f);
                h._thumb = new GameObject("Thumb").transform;
                h._thumb.SetParent(h.Root, false);
                h._thumb.localPosition = h._thumbRoot;
                var tp = ThumbProximal + Overlap;
                Piece(h._thumb, "Proximal", new Vector3(0f, 0f, 0.5f * tp - Overlap), ThumbWidth, tp, DigitThickness, 0.45f * ThumbWidth,
                      paper, ink, skin, list);
                h._thumbJoint = new GameObject("Joint").transform;
                h._thumbJoint.SetParent(h._thumb, false);
                h._thumbJoint.localPosition = new Vector3(0f, 0f, ThumbProximal);
                var td = ThumbDistal + Overlap;
                var tw = ThumbWidth * Taper;
                Piece(h._thumbJoint, "Distal", new Vector3(0f, 0f, 0.5f * td - Overlap), tw, td, DigitThickness - 0.0002f,
                      0.5f * tw, paper, ink, skin, list);

                h.PinchTip = h.FingerTip(0, PinchKnuckle, PinchJoint, PinchFan);
                h.PointTip = h.FingerTip(0, 0f, 0f, 0f);
                h.Pose(0f, 0f, 0.3f, 1f);
                return h;
            }

            /// <summary>A finger's tip, in the hand's space, for a curl at its knuckle and middle joint and a share of its fan.</summary>
            private Vector3 FingerTip(int i, float knuckleCurl, float jointCurl, float fan)
            {
                var k = new Vector3(FingerX[i] * _side, 0f, KnuckleZ);
                var q1 = Quaternion.Euler(0f, Fan[i] * fan * _side, 0f) * Quaternion.Euler(knuckleCurl, 0f, 0f);
                var q2 = q1 * Quaternion.Euler(jointCurl, 0f, 0f);
                return k + q1 * new Vector3(0f, 0f, Proximal[i]) + q2 * new Vector3(0f, 0f, Distal[i]);
            }

            /// <param name="pinch">0 open, 1 index and thumb touching, the other fingers folded in.</param>
            /// <param name="point">0 open, 1 index straight out, the other fingers curled and the thumb tucked.</param>
            /// <param name="relax">How far the fingers curl when open, 0 (flat) to 1 (loosely cupped).</param>
            /// <param name="spread">How far the fingers fan apart when open, 0..1.</param>
            public void Pose(float pinch, float point, float relax, float spread)
            {
                pinch = Mathf.Clamp01(pinch);
                point = Mathf.Clamp01(point);
                var fan = Mathf.Lerp(Mathf.Lerp(spread, PinchFan, pinch), 0.15f, point);
                for (int i = 0; i < 4; i++)
                {
                    var openKnuckle = 6f + 30f * relax + 3f * i;
                    var openJoint = 8f + 30f * relax + 4f * i;
                    // A pinch: the index closes on the thumb; the others fold in more than it, so its line stays clear.
                    var pinchKnuckle = i == 0 ? PinchKnuckle : 58f + 6f * i;
                    var pinchJoint = i == 0 ? PinchJoint : 80f;
                    // A point: the index straight, the others curled into the palm.
                    var pointKnuckle = i == 0 ? 0f : 82f;
                    var pointJoint = i == 0 ? 0f : 95f;
                    var kc = Mathf.Lerp(Mathf.Lerp(openKnuckle, pinchKnuckle, pinch), pointKnuckle, point);
                    var jc = Mathf.Lerp(Mathf.Lerp(openJoint, pinchJoint, pinch), pointJoint, point);
                    _knuckles[i].localRotation = Quaternion.Euler(0f, Fan[i] * fan * _side, 0f) * Quaternion.Euler(kc, 0f, 0f);
                    _joints[i].localRotation = Quaternion.Euler(jc, 0f, 0f);
                }
                var target = Vector3.Lerp(Vector3.Lerp(_thumbRestTip, PinchTip, pinch), _thumbTuck, point);
                ReachThumb(target);
            }

            /// <summary>
            /// Bends the two-segment thumb so its tip lands on <paramref name="target"/> (hand space): the joint bends just
            /// enough for the segments to span the distance, and the base turns back by the triangle's angle at the root.
            /// </summary>
            private void ReachThumb(Vector3 target)
            {
                var d = target - _thumbRoot;
                var reach = ThumbProximal + ThumbDistal;
                var dist = Mathf.Clamp(d.magnitude, reach * 0.35f, reach * 0.999f);
                var cosBend = (dist * dist - ThumbProximal * ThumbProximal - ThumbDistal * ThumbDistal) / (2f * ThumbProximal * ThumbDistal);
                var bend = Mathf.Acos(Mathf.Clamp(cosBend, -1f, 1f));
                var atRoot = Mathf.Asin(Mathf.Clamp(ThumbDistal * Mathf.Sin(bend) / dist, -1f, 1f));
                var aim = d.sqrMagnitude > 1e-10f ? Quaternion.LookRotation(d.normalized, Vector3.up) : Quaternion.identity;
                // The joint bends toward the palm (-y); the base leans the other way so the tip lands on the line.
                _thumb.localRotation = aim * Quaternion.Euler(-atRoot * Mathf.Rad2Deg, 0f, 0f);
                _thumbJoint.localRotation = Quaternion.Euler(bend * Mathf.Rad2Deg, 0f, 0f);
            }
        }
    }
}
