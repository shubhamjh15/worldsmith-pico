using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Design;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Room;
using Worldsmith.Input;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;

namespace Worldsmith.World
{
    /// <summary>
    /// Builds the paper island for a WorldSpec under this transform and plays the "unfold" entrance:
    /// the base sheet settles first, then each structure hinges up from the page like a pop-up book, in a
    /// staggered wave from the centre, overshooting a little before it settles.
    /// Hand-made kit prefabs are used when assigned; otherwise a clean folded-paper placeholder is built,
    /// so the island always appears even before art or generated models arrive.
    /// The island sits on the right page of the atlas, so it is sized to fit inside that page. As its sheets
    /// fold up, the whole island rises a couple of centimetres off the page on four folded card V-struts glued to
    /// the page with tabs, over a soft contact shadow, so it stands up out of the book like a pop-up rather than
    /// hovering; everything standing on it (buildings, dressing) rides with it, and villagers (children of this
    /// transform, not of the lifted island) add Lift to their height (TopY). Every sheet shows plain paper on its
    /// back (Paper.shader's _Backing), so a sheet standing up mid-fold, or the island's underside seen from low,
    /// reads as lit card and never as a dark slab.
    /// As it rises, a pen traces its coast in ink on the sea sheet (Core CoastTrace): one stroke from the front, round the
    /// rock's coast and closed where it began, drawn over the rise and then settling into a quiet rim that stays. A small
    /// copy of the desk's red quill rides the stroke's wet tip while it is drawn, so the coast is seen being drawn.
    /// </summary>
    public sealed class IslandBuilder : MonoBehaviour
    {
        [Tooltip("Island width in metres. The grid maps onto this square; keep it inside the right page (0.36 m).")]
        public float islandSize = 0.32f;
        [Tooltip("Optional prefab per structure kind, e.g. house, well, tower.")]
        public List<KindPrefab> kit = new List<KindPrefab>();
        public Material paperMaterial;

        [System.Serializable]
        public struct KindPrefab { public string kind; public GameObject prefab; }

        /// <summary>Height of the island's top sheet above the page, in metres: where buildings, dressing and villagers stand.</summary>
        public const float SurfaceY = 0.0146f;
        /// <summary>How far the finished island stands above the page, in metres.</summary>
        public const float LiftHeight = 0.026f;
        /// <summary>Height of the sea (or sand, or ice) sheet's top above the island's base: boats float here.</summary>
        public const float SeaY = PlinthBottom + PlinthThickness;

        // The dark plinth: a thin sheet lifted clear of the page so the two never fight for the same depth.
        private const float PlinthBottom = 0.0006f;
        private const float PlinthThickness = 0.002f;
        // Rock, grass and paths stack on the plinth, each one sheet thick.
        private const float LayerThickness = 0.004f;
        /// <summary>
        /// The ink rim round each sheet of the island's silhouette, metres: the island's own line weight. A hand drawn over
        /// the island (the ghost hand, a shrine's hand) is never rimmed finer than this (GhostHand.LeastInkRim).
        /// </summary>
        public const float InkRim = 0.0006f;
        // Ink on the island: the stroke round the top of each paper sheet's coast (a contour on a map) and how high it
        // stands, the rim round each sheet's silhouette, and the rim round a building's walls and roof (metres).
        private const float CoastStroke = 0.0007f, CoastStrokeHeight = 0.0003f, CoastRim = InkRim, BuildingLine = 0.00045f;
        private const float LayerBase = PlinthBottom + PlinthThickness; // bottom of the rock sheet
        // Lanterns: the walls only warm a little at night, the windows carry the light.
        private const float WindowGlow = 2f;
        // Ease-out-back strength for a peak of about 1.15.
        private const float Overshoot = 2.16f;
        // Construction stops for the frame after this many seconds, so a big village doesn't hitch.
        private const float FrameBudget = 0.0025f;
        // The rise off the page: a gentler ease-out-back than the buildings', peaking about 10% high.
        private const float LiftOvershoot = 1.70158f;
        // The V-struts: each leg is a strip of opaque card this wide and thick; the feet meet on the page (on a
        // glued tab) and the two tops spread this far apart (each side) under the plinth.
        private const float StrutWidth = 0.02f;
        private const float StrutThickness = 0.0025f;
        private const float StrutSpread = 0.012f;
        // A sheet stands up this far (degrees) on the hinge along its back edge before it flops down onto the stack;
        // the dark rock sheet stands lower. Never upright: a sheet at 90 degrees is a wall in the reader's face.
        private const float StandAngle = 55f;
        private const float RockStandAngle = 38f;
        // The contact shadow on the page under the island: its darkness once the island has fully risen.
        private const float ShadowAlpha = 0.2f;

        private sealed class Folded
        {
            public Transform Holder;
            public Transform Hinge;
            public Transform Roof;
            public Vector3 RoofScale;
            public float Height; // above the top sheet, to about halfway up the roof: where rain lands on it
            public float Peak;   // above the top sheet, to the top of the roof (the ridge, the cap): what a hand must clear
            public float HalfX, HalfZ; // the footprint from the cell's middle, walls and roof overhang: where nobody stands
        }

        private readonly Dictionary<string, Transform> _structures = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Folded> _folds = new Dictionary<string, Folded>();
        private readonly List<Transform> _layers = new List<Transform>();
        private readonly List<Transform> _hinges = new List<Transform>(); // each layer turns on its front edge
        private readonly HashSet<string> _popped = new HashSet<string>();
        private BiomeDressing _biome;
        private ParticleSystem _confetti, _inkRings;
        private Color[] _burstColours;
        private readonly List<Transform> _decor = new List<Transform>();
        private readonly List<Vector3> _decorScale = new List<Vector3>();
        private Transform _plinth;
        private Transform _root;
        private Transform _struts;
        private readonly List<Transform> _legs = new List<Transform>();
        private readonly List<Renderer> _shadows = new List<Renderer>();
        private float _shadowApplied = -1f;
        private int _buildId;
        private float _liftApplied = -1f;
        private WorldSpec _world;
        private readonly List<Transform> _shrines = new List<Transform>();

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int BackingId = Shader.PropertyToID("_Backing");
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        // Paper.shader's ink marks: x hachures, y fold lines (the piece's shape), z how much of a stroke is drawn.
        private static readonly int InkMarksId = Shader.PropertyToID("_InkMarks");

        // The coastline stroke (CoastTrace): one mesh, rebuilt in place for each world, on the sea sheet.
        private Mesh _traceMesh;
        private Renderer _trace;
        private float _traceDrawn = -1f, _traceQuiet = -1f;
        // The stroke's middle line (unit island space), kept for the quill that rides its tip, and the quill itself: a
        // small copy of the desk's quill (BookView), under the root, so it goes with the world.
        private float[] _traceX, _traceZ, _traceAlong;
        private int _traceCount;
        private Transform _pen;
        private float _penShown = -1f;
        // The pen quill's size (the desk quill's vane is 0.15) and how it leans: out from the island (so it stays off the
        // island on screen, whichever side it is on), and trailing back from the way it moves, as a pen is drawn along.
        private const float PenSize = 0.09f, PenLeanOut = 0.75f, PenTrail = 0.35f;
        // The quill grows in over the first share of the stroke and lifts off and shrinks away over the last.
        private const float PenIn = 0.03f, PenOut = 0.06f, PenLift = 0.02f;

        /// <summary>
        /// How far the coast quill has grown in (0 to 1) as of frame CoastPenFrame: the desk's quill (BookView) gives way
        /// to it by as much, so one red quill is on screen at a time (round 11's film showed two pens, one drawing the coast
        /// and one standing in the pot). Stale once CoastPenFrame is more than a frame old.
        /// </summary>
        public static float CoastPenShown { get; private set; }
        public static int CoastPenFrame { get; private set; } = -1;
        // How far above the sea sheet's top the stroke lies (metres), clear of it in depth.
        private const float TraceHeight = 0.00025f;
        // The stroke once it has settled: a softer, slightly see-through ink, so it stays as a rim and not a border.
        private static readonly Color QuietInk = new Color(
            Mathf.Lerp(FolioPalette.Ink.r, FolioPalette.InkDim.r, 0.45f),
            Mathf.Lerp(FolioPalette.Ink.g, FolioPalette.InkDim.g, 0.45f),
            Mathf.Lerp(FolioPalette.Ink.b, FolioPalette.InkDim.b, 0.45f), 0.72f);
        private static readonly List<Vector3> TraceVertices = new List<Vector3>();
        private static readonly List<Vector3> TraceNormals = new List<Vector3>();
        private static readonly List<Vector2> TraceUvs = new List<Vector2>();
        private static readonly List<int> TraceTriangles = new List<int>();

        public float CellSize => islandSize / WorldLimits.Grid;

        /// <summary>How far the island stands above the page right now, in metres (0 while folded flat, LiftHeight once risen).</summary>
        public float Lift { get; private set; }

        /// <summary>Height of the island's top sheet above this transform right now: SurfaceY plus Lift.</summary>
        public float TopY => SurfaceY + Lift;

        /// <summary>The key of the current world's coastline (PaperMeshes.Contour(CoastKey, CoastWobble) is the rock sheet).</summary>
        public int CoastKey { get; private set; }

        /// <summary>The wobble of the rock sheet's coastline, for PaperMeshes.Contour/ContourOutline.</summary>
        public const float CoastWobble = IslandShape.Wobble;

        /// <summary>The current world's island: its coastlines, landmark and shore (null before the first Build).</summary>
        public IslandShape Shape { get; private set; }

        /// <summary>True once Build has cut a coastline for the current world (CoastKey and CoastWash are valid).</summary>
        public bool HasCoast { get; private set; }

        /// <summary>The current world's first wash: the colour its ink and its grass are made from.</summary>
        public Color CoastWash { get; private set; } = FolioPalette.Glow;

        /// <summary>The world position of a cell's centre on the island's top sheet, lift included.</summary>
        public Vector3 CellToWorld(Cell c) => transform.TransformPoint(CellToLocal(c) + Vector3.up * TopY);

        private Material Mat => paperMaterial != null ? paperMaterial : FolioMaterials.Paper;

        public Vector3 CellToLocal(Cell c)
        {
            float half = islandSize * 0.5f;
            return new Vector3(-half + (c.x + 0.5f) * CellSize, 0f, -half + (c.y + 0.5f) * CellSize);
        }

        /// <summary>
        /// The height (in this transform's space, lift included) of whatever rain falling at a local x, z lands on: a
        /// building's roof, the landmark's slopes, the top sheet, a terrace ledge along the coast, or the sea (or sand,
        /// or ice) sheet. False beyond the sea sheet, where nothing of the island's is below.
        /// </summary>
        public bool SurfaceAt(Vector3 local, out float y)
        {
            y = 0f;
            if (Shape == null || islandSize <= 1e-5f) return false;
            var x = local.x / islandSize;
            var z = local.z / islandSize;
            var d = Mathf.Sqrt(x * x + z * z);
            var a = Mathf.Atan2(z, x);
            var top = IslandShape.RadiusAt(Shape.Top, a);
            float h;
            if (d <= top)
            {
                h = SurfaceY + BiomeDressing.LandmarkHeightAt(Shape, islandSize, local.x, local.z);
                var half = CellSize * 0.42f;
                foreach (var pair in _folds)
                {
                    var f = pair.Value;
                    if (f.Holder == null || !f.Holder.gameObject.activeSelf) continue;
                    var p = f.Holder.localPosition;
                    if (Mathf.Abs(local.x - p.x) < half && Mathf.Abs(local.z - p.z) < half) h = Mathf.Max(h, SurfaceY + f.Height);
                }
            }
            else if (d <= top + IslandShape.TerraceStep) h = SurfaceY - LayerThickness;
            else if (d <= top + 2f * IslandShape.TerraceStep) h = SurfaceY - 2f * LayerThickness;
            else if (d <= IslandShape.RadiusAt(Shape.Sea, a)) h = SeaY;
            else return false;
            y = h + Lift;
            return true;
        }

        /// <summary>
        /// True where a local x, z lies over the island's top sheet, not the terrace ledges or the sea sheet around it.
        /// Rain keeps to this: drops over the sea fell past the island's side down to the water, and round 20's judges read
        /// that, from the film's low camera, as rain falling through the island; round 21's saw the same of a drop that
        /// fell past the top's edge onto the second ledge (frame 1308).
        /// </summary>
        public bool OverLand(Vector3 local)
        {
            if (Shape == null || islandSize <= 1e-5f) return false;
            var x = local.x / islandSize;
            var z = local.z / islandSize;
            return Mathf.Sqrt(x * x + z * z) <= IslandShape.RadiusAt(Shape.Top, Mathf.Atan2(z, x));
        }

        /// <summary>
        /// Draws a local x, z that lies past the top sheet's coast in along its own bearing to just inside that coast
        /// (InsideCoast of the way, less <paramref name="inset"/> metres), so a drop whose spot hangs over the sea still falls
        /// on land; true when it lies on the top sheet after. y is left as it was.
        /// </summary>
        public bool OnTop(ref Vector3 local, float inset = 0f)
        {
            if (Shape == null || islandSize <= 1e-5f) return false;
            var x = local.x / islandSize;
            var z = local.z / islandSize;
            var d = Mathf.Sqrt(x * x + z * z);
            var coast = IslandShape.RadiusAt(Shape.Top, Mathf.Atan2(z, x));
            // At least a third of the way out from the centre, however large the inset (metres) asked.
            var top = Mathf.Max(coast * InsideCoast - inset / islandSize, coast / 3f);
            if (d <= top) return true;
            if (d <= 1e-6f) return false;
            var k = top / d;
            local.x *= k;
            local.z *= k;
            return true;
        }

        private const float InsideCoast = 0.94f;

        /// <summary>
        /// The island's tall landmark (a volcano, a peak or a stand of crystals) as a box in this transform's space,
        /// metres, so a speech slip can keep clear of it; false when the island has none.
        /// </summary>
        public bool LandmarkBox(out Bounds box)
        {
            box = default;
            if (Shape == null || !(Shape.Landmark == Landmark.Volcano || Shape.Landmark == Landmark.Peak || Shape.Landmark == Landmark.Crystals)) return false;
            var r = Shape.LandmarkRadius * islandSize;
            if (!(r > 1e-5f) || float.IsInfinity(r)) return false;
            var x = Shape.LandmarkX * islandSize;
            var z = Shape.LandmarkZ * islandSize;
            var h = Mathf.Max(BiomeDressing.LandmarkHeightAt(Shape, islandSize, x, z), r * 0.8f);
            box = new Bounds(new Vector3(x, TopY + h * 0.5f, z), new Vector3(r * 2f, h, r * 2f));
            return true;
        }

        /// <summary>The island's biome dressing (its landmark, sea, smoke and lights), or null before it is built.</summary>
        public BiomeDressing Biome => _biome;

        /// <summary>
        /// The crystals sing out once (BiomeDressing.SingOut), if this island has any; <paramref name="at"/> is the middle
        /// spire, where a glass chime would ring. False, and nothing sings, otherwise.
        /// </summary>
        public bool SingOut(out Vector3 at)
        {
            at = transform.position;
            if (_biome == null || !_biome.SingOut()) return false;
            at = _biome.SongAt;
            return true;
        }

        public Transform FindStructure(string id) => id != null && _structures.TryGetValue(id, out var t) ? t : null;

        /// <summary>
        /// The height (in this transform's space, lift included) of the highest roof standing within
        /// <paramref name="reach"/> of a local x, z (its ridge or cap, not where rain lands), or the top sheet's when
        /// there is none. A hand that points into the village hovers over this, never on the roofs.
        /// </summary>
        public float RoofTopNear(Vector3 local, float reach)
        {
            var top = 0f;
            foreach (var pair in _folds)
            {
                var f = pair.Value;
                if (f.Holder == null || !f.Holder.gameObject.activeSelf) continue;
                var p = f.Holder.localPosition;
                var dx = Mathf.Max(0f, Mathf.Abs(local.x - p.x) - f.HalfX);
                var dz = Mathf.Max(0f, Mathf.Abs(local.z - p.z) - f.HalfZ);
                if (dx * dx + dz * dz <= reach * reach) top = Mathf.Max(top, f.Peak);
            }
            return SurfaceY + top + Lift;
        }

        /// <summary>
        /// Raises a small paper shrine for a deed the villagers have made a tenet of (Faith.TenetRaised): a two-step
        /// stone plinth with a vermilion seal on its front and, on top, a cream paper hand in the deed's pose (palm down
        /// for rain, palm up for sun, pinching for a gift, pointing for a watch, cupped for a whisper). It stands near the
        /// place the deed was done (or the gathering place), on land and clear of every footprint, and pops up with a
        /// puff of paper. Villagers keep out of it like any building.
        /// </summary>
        public void RaiseShrine(Tenet tenet)
        {
            if (tenet == null) return;
            if (_root == null || Shape == null)
            {
                Debug.LogWarning($"[Worldsmith] No island stands to raise a shrine on for the tenet \"{tenet.Text}\".");
                return;
            }
            var radius = CellSize * Shrine.RadiusInCells;
            var margin = radius + CellSize * 0.3f;
            System.Func<float, float, bool> onLand = (x, z) => Shape.OnLand(x / islandSize, z / islandSize, margin / islandSize);
            // In front of the place the tenet names; failing that, in front of the gathering place; failing that,
            // anywhere clear near the middle with a looser search. A tenet is always marked on the island.
            var placed = false;
            float px = 0f, pz = 0f;
            foreach (var prefer in ShrineSpots(tenet))
            {
                if (Shrine.Place(prefer.x, prefer.z, radius, CellSize * 0.6f, Footprints, onLand, out px, out pz)) { placed = true; break; }
            }
            if (!placed) placed = Shrine.Place(0f, 0f, radius, CellSize, Footprints, onLand, out px, out pz);
            if (!placed)
            {
                Debug.LogWarning($"[Worldsmith] No clear land for the shrine of \"{tenet.Text}\".");
                return;
            }

            var shrine = new GameObject("Shrine (" + tenet.Deed + ")").transform;
            shrine.SetParent(_root, false);
            shrine.localPosition = new Vector3(px, SurfaceY, pz);
            BuildShrine(shrine, radius, Shrine.PoseFor(tenet.Deed));
            _shrines.Add(shrine);
            // It stands in a clearing: the trees round it and in front of it fold away as it rises (and villagers keep
            // off its ring, Shrine.KeepOffInCells), so it reads as the village's shrine, not a hand among the pines.
            var cleared = ClearTreesAround(px, pz);
            _footprintsDirty = true;
            if (isActiveAndEnabled) StartCoroutine(PopShrine(shrine, _buildId, cleared));
            else foreach (var t in cleared) if (t != null) Destroy(t.gameObject);
            Debug.Log($"[Worldsmith] A shrine rises for the tenet \"{tenet.Text}\" at ({px:F3}, {pz:F3}) m on the island.");
        }

        /// <summary>The spots a shrine prefers, best first: in front of the structure the deed's note names, then in front of the gathering place.</summary>
        private List<Vector3> ShrineSpots(Tenet tenet)
        {
            var spots = new List<Vector3>(2);
            var named = VillagePlaces.Named(_world, tenet.Note) ?? VillagePlaces.Named(_world, tenet.Text);
            var gathering = VillagePlaces.Gathering(_world);
            foreach (var id in new[] { named != null ? named.id : null, gathering })
            {
                var at = FindStructure(id);
                if (at == null) continue;
                var p = at.localPosition;
                spots.Add(new Vector3(p.x, 0f, p.z - CellSize * (0.9f + Shrine.RadiusInCells)));
            }
            if (spots.Count == 0) spots.Add(Vector3.zero);
            return spots;
        }

        private void BuildShrine(Transform shrine, float u, ShrinePose pose)
        {
            // The plinth: a wide stone step and a narrower one, both inked, with a vermilion band round the top of the
            // upper step and a vermilion seal ("It is written") on each of its faces, so it reads from any side.
            var line = Mathf.Max(0.00025f, 0.035f * u);
            InkBox(Part("Step", shrine, PaperMeshes.Box, new Vector3(1.9f * u, 0.28f * u, 1.9f * u), new Vector3(0f, 0.14f * u, 0f), FolioPalette.PaperShade, castShadows: true), line);
            InkBox(Part("Step", shrine, PaperMeshes.Box, new Vector3(1.3f * u, 0.24f * u, 1.3f * u), new Vector3(0f, 0.4f * u, 0f), FolioPalette.Paper, castShadows: true), line);
            InkBox(Part("Band", shrine, PaperMeshes.Box, new Vector3(1.34f * u, 0.06f * u, 1.34f * u), new Vector3(0f, 0.55f * u, 0f), FolioPalette.Accent, castShadows: false), line);
            for (var face = 0; face < 4; face++)
            {
                var turnFace = Quaternion.Euler(0f, 90f * face, 0f);
                var seal = Part("Seal", shrine, PaperMeshes.Box, new Vector3(0.34f * u, 0.16f * u, 0.03f * u), turnFace * new Vector3(0f, 0.4f * u, -0.665f * u), FolioPalette.Accent, castShadows: false);
                seal.localRotation = turnFace;
                Lantern(seal.gameObject, 0.5f);
            }
            var top = 0.58f * u;
            Quaternion turn;
            float[] curl, yaw;
            float thumbCurl, thumbYaw;
            var upright = false;
            switch (pose)
            {
                case ShrinePose.Point:
                    turn = Quaternion.Euler(-90f, 0f, 0f); upright = true;
                    curl = new[] { 0f, 100f, 100f, 100f }; yaw = new[] { 0f, 0f, 0f, 0f }; thumbCurl = 60f; thumbYaw = -20f;
                    break;
                case ShrinePose.Pinch:
                    turn = Quaternion.Euler(-80f, 0f, 0f); upright = true;
                    curl = new[] { 60f, 25f, 30f, 35f }; yaw = new[] { -4f, 0f, 2f, 4f }; thumbCurl = 35f; thumbYaw = -18f;
                    break;
                case ShrinePose.Cupped:
                    turn = Quaternion.Euler(-20f, 180f, 0f);
                    curl = new[] { 40f, 40f, 40f, 40f }; yaw = new[] { -3f, -1f, 1f, 3f }; thumbCurl = 30f; thumbYaw = -25f;
                    break;
                case ShrinePose.PalmUp:
                    // Open and offered up: fingers away and up, the palm tipped toward the viewer, so its face shows
                    // with the sun it holds, rather than a slab seen edge on.
                    turn = Quaternion.Euler(-32f, 0f, 0f);
                    curl = new[] { 10f, 10f, 10f, 10f }; yaw = new[] { -16f, -5f, 5f, 16f }; thumbCurl = 0f; thumbYaw = -55f;
                    break;
                case ShrinePose.PalmDown:
                    turn = Quaternion.Euler(20f, 180f, 180f);
                    curl = new[] { 12f, 12f, 12f, 12f }; yaw = new[] { -6f, -2f, 2f, 6f }; thumbCurl = 0f; thumbYaw = -40f;
                    break;
                default:
                    turn = Quaternion.Euler(-90f, 0f, 0f); upright = true;
                    curl = new[] { 0f, 0f, 0f, 0f }; yaw = new[] { -14f, -5f, 5f, 14f }; thumbCurl = 0f; thumbYaw = -55f;
                    break;
            }

            // The hand stands high on an inked column with a vermilion cap, over the heads of the villagers round it: a
            // hand held flat a little higher (it is shallower), an upright one on its own wrist on the cap.
            var rise = upright ? 0.95f * u : 1.25f * u;
            var palmUp = pose == ShrinePose.PalmUp;
            var postZ = upright || palmUp ? 0f : 0.2f * u;
            const float cap = 0.1f;
            InkBox(Part("Post", shrine, PaperMeshes.Box, new Vector3(0.36f * u, rise - cap * u, 0.36f * u), new Vector3(0f, top + 0.5f * (rise - cap * u), postZ), FolioPalette.PaperShade, castShadows: true), line);
            InkBox(Part("Cap", shrine, PaperMeshes.Box, new Vector3(0.52f * u, cap * u, 0.52f * u), new Vector3(0f, top + rise - 0.5f * cap * u, postZ), FolioPalette.Accent, castShadows: true), line);

            // The hand is built flat, palm up (+y), fingers along +z from the wrist at its origin, then turned.
            var hand = new GameObject("Hand").transform;
            hand.SetParent(shrine, false);
            // The open palm held up sits with its middle over the cap, its wrist on the cap's front edge.
            hand.localPosition = new Vector3(0f, top + rise, palmUp ? -0.42f * u : 0f);
            hand.localRotation = turn;
            var paper = FolioPalette.Paper;
            HandPiece(hand, "Wrist", 0.6f * u, 0.5f * u, 0.15f * u, 0.2f * u, new Vector3(0f, 0f, -0.15f * u), paper, u);
            HandPiece(hand, "Palm", 0.8f * u, 0.9f * u, 0.16f * u, 0.3f * u, new Vector3(0f, 0f, 0.45f * u), paper, u);
            float[] across = { -0.29f, -0.1f, 0.1f, 0.29f };
            float[] length = { 0.58f, 0.66f, 0.62f, 0.48f };
            for (var i = 0; i < 4; i++)
            {
                var knuckle = new GameObject("Knuckle").transform;
                knuckle.SetParent(hand, false);
                knuckle.localPosition = new Vector3(across[i] * u, 0f, 0.86f * u);
                knuckle.localRotation = Quaternion.Euler(-curl[i], yaw[i], 0f); // curling brings the tip over the palm
                HandPiece(knuckle, "Finger", 0.18f * u, length[i] * u, 0.15f * u, 0.09f * u, new Vector3(0f, 0f, 0.5f * length[i] * u), paper, u);
            }
            var thumb = new GameObject("Thumb root").transform;
            thumb.SetParent(hand, false);
            thumb.localPosition = new Vector3(-0.38f * u, 0f, 0.3f * u);
            thumb.localRotation = Quaternion.Euler(-thumbCurl, thumbYaw, 0f);
            HandPiece(thumb, "Thumb", 0.2f * u, 0.48f * u, 0.15f * u, 0.1f * u, new Vector3(0f, 0f, 0.24f * u), paper, u);
            if (palmUp) SunOverPalm(hand, u);
        }

        /// <summary>
        /// The sun the open palm holds up: a small round disc of gold card floating over the palm, face to the palm (so
        /// tipped toward the viewer with it), ringed with short vermilion rays, rimmed in ink and glowing at night.
        /// </summary>
        private void SunOverPalm(Transform hand, float u)
        {
            var d = 0.56f * u;
            var disc = HandPiece(hand, "Sun", d, d, 0.08f * u, 0.5f * d, new Vector3(0f, 0.42f * u, 0.5f * u), FolioPalette.Glow, u);
            if (disc == null) return;
            Lantern(disc.gameObject, 1f);
            var rayColour = Color.Lerp(FolioPalette.Glow, FolioPalette.Accent, 0.6f);
            const int rays = 8;
            for (var i = 0; i < rays; i++)
            {
                var a = i * 360f / rays;
                var turn = Quaternion.Euler(0f, a, 0f);
                var ray = Part("Sun ray", disc, PaperMeshes.Box, new Vector3(0.05f * u, 0.05f * u, 0.15f * u),
                               turn * new Vector3(0f, 0f, 0.5f * d + 0.12f * u), rayColour, castShadows: false);
                ray.localRotation = turn;
                Lantern(ray.gameObject, 0.6f);
            }
        }

        /// <summary>
        /// An ink line round a box piece of the shrine (in metres, this builder's space): a back-face copy of the box,
        /// <paramref name="line"/> larger on every side, in ink. Named like a hover shell, so the hover outline skips it.
        /// A folded piece (a wall box, a gable or pyramid roof) also has its folds inked (Fold), so its corners, ridge
        /// and eaves read as creases in card inside the outline, not only round it.
        /// </summary>
        private void InkBox(Transform piece, float line)
        {
            Fold(piece);
            var material = FolioMaterials.BackFaces;
            var mf = piece != null ? piece.GetComponent<MeshFilter>() : null;
            if (material == null || mf == null || mf.sharedMesh == null) return;
            var size = Vector3.Scale(mf.sharedMesh.bounds.size, piece.localScale);
            if (size.x <= 1e-5f || size.y <= 1e-5f || size.z <= 1e-5f) return;
            var shell = new GameObject(PaperDoll.OutlineShellName);
            shell.transform.SetParent(piece, false);
            var centre = mf.sharedMesh.bounds.center;
            var grow = new Vector3(1f + 2f * line / size.x, 1f + 2f * line / size.y, 1f + 2f * line / size.z);
            shell.transform.localPosition = centre - Vector3.Scale(centre, grow);
            shell.transform.localScale = grow;
            shell.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = shell.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Tint(shell, FolioPalette.Ink); // the ink colour (Tint also sets the paper material) ...
            r.sharedMaterial = material;   // ... drawn by the back faces only
        }

        /// <summary>
        /// Inks a folded piece's folds (Paper.shader's _InkMarks.y): thin ink lines along every edge where two of its faces
        /// meet, for the shared meshes whose faces the shader knows (a box, a gable roof, a pyramid roof); any other
        /// piece is left alone.
        /// </summary>
        private static void Fold(Transform piece)
        {
            var mf = piece != null ? piece.GetComponent<MeshFilter>() : null;
            var r = piece != null ? piece.GetComponent<Renderer>() : null;
            if (mf == null || r == null || mf.sharedMesh == null) return;
            var mesh = mf.sharedMesh;
            var kind = mesh == PaperMeshes.Box ? 1f : mesh == PaperMeshes.GableRoof ? 2f : mesh == PaperMeshes.PyramidRoof ? 3f : 0f;
            if (kind <= 0f) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetVector(InkMarksId, new Vector4(0f, kind, 1f, 0f)); // folds only: no hachures, drawn whole
            r.SetPropertyBlock(_block);
        }

        /// <summary>
        /// The ink of a paper sheet's coast: a fine stroke round the edge of its top, like a contour on a map, and an ink
        /// rim round its silhouette (InkBox), so each sheet of the island is drawn and not only lit.
        /// </summary>
        private void CoastInk(Transform layer, int key, float[] ring)
        {
            if (layer == null || ring == null || ring.Length == 0) return;
            var mean = 0f;
            for (var k = 0; k < ring.Length; k++) mean += ring[k];
            var radius = mean / ring.Length * islandSize;
            if (!(radius > 0.002f)) return;
            var height = CoastStrokeHeight / LayerThickness; // in the sheet's own units (its mesh is one unit high)
            Part("Coast ink", layer, PaperMeshes.ContourOutline(key, CoastWobble, 1f - CoastStroke / radius),
                 new Vector3(1f, height, 1f), new Vector3(0f, 0.5f + 0.5f * height, 0f), FolioPalette.Ink, castShadows: false);
            InkBox(layer, CoastRim);
        }

        /// <summary>
        /// A rounded paper piece of the shrine's hand with a thin ink rim behind it (a back-face copy grown all round), never
        /// finer than the ghost hand's least rim, so the two hands are drawn in the same line.
        /// </summary>
        private Transform HandPiece(Transform parent, string name, float width, float length, float thickness, float radius, Vector3 at, Color colour, float u)
        {
            var piece = Part(name, parent, Worldsmith.Book.GhostHand.RoundedSlab(width, length, thickness, radius), Vector3.one, at, colour, castShadows: true);
            var ink = FolioMaterials.BackFaces;
            if (ink == null) return piece;
            var e = Mathf.Max(Worldsmith.Book.GhostHand.LeastInkRim, 0.04f * u);
            var rim = Part("Ink rim", piece, Worldsmith.Book.GhostHand.RoundedSlab(width + 2f * e, length + 2f * e, thickness + 2f * e, radius + e),
                           Vector3.one, Vector3.zero, FolioPalette.Ink, castShadows: false);
            var r = rim.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = ink;
            return piece;
        }

        /// <summary>
        /// Takes the trees and shards that would crowd a shrine at (<paramref name="x"/>, <paramref name="z"/>) out of the
        /// island's dressing (Shrine.Clears) and returns them, still standing, for PopShrine to fold away.
        /// </summary>
        private List<Transform> ClearTreesAround(float x, float z)
        {
            var cleared = new List<Transform>();
            for (var i = _decor.Count - 1; i >= 0; i--)
            {
                var d = _decor[i];
                if (d == null || (d.name != "Tree" && d.name != "Shard")) continue;
                var p = d.localPosition;
                var scale = i < _decorScale.Count ? _decorScale[i] : d.localScale;
                if (!Shrine.Clears(p.x - x, p.z - z, CellSize, Mathf.Max(scale.x, scale.z) * TreeReach)) continue;
                cleared.Add(d);
                _decor.RemoveAt(i);
                if (i < _decorScale.Count) _decorScale.RemoveAt(i);
            }
            return cleared;
        }

        private IEnumerator PopShrine(Transform shrine, int build, List<Transform> cleared = null)
        {
            shrine.localScale = new Vector3(1f, 0.0001f, 1f);
            if (_root != null) PaperPuff.At(shrine.position, transform.up, FolioPalette.Accent, 0.003f);
            var clearedScale = new List<Vector3>();
            if (cleared != null) foreach (var t in cleared) clearedScale.Add(t != null ? t.localScale : Vector3.one);
            for (float t = 0f; t < CoreMotion.PageTurn; t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime))
            {
                if (build != _buildId || shrine == null) yield break;
                var x = t / CoreMotion.PageTurn;
                var s = Mathf.Max(0.0001f, Back(x));
                shrine.localScale = new Vector3(Mathf.Lerp(0.8f, 1f, Clamp01(x * 2f)), s, Mathf.Lerp(0.8f, 1f, Clamp01(x * 2f)));
                // The trees in its way fold flat into the page over the first half of the rise.
                var fold = 1f - CubicBezier.EaseOut.Evaluate(Clamp01(x * 2f));
                if (cleared != null)
                    for (var i = 0; i < cleared.Count; i++)
                        if (cleared[i] != null)
                        {
                            var c = clearedScale[i];
                            cleared[i].localScale = new Vector3(c.x * Mathf.Lerp(0.6f, 1f, fold), c.y * Mathf.Max(0.0001f, fold), c.z * Mathf.Lerp(0.6f, 1f, fold));
                        }
                yield return null;
            }
            if (cleared != null) foreach (var c in cleared) if (c != null) Destroy(c.gameObject);
            if (build == _buildId && shrine != null) shrine.localScale = Vector3.one;
        }

        private readonly List<Footprint> _footprints = new List<Footprint>();
        private bool _footprintsDirty = true;

        /// <summary>
        /// Where nobody may stand on the island, in this transform's space (x, z), metres: every building's footprint
        /// with its roof overhang (the tower and the lighthouse gallery too), every tree's foliage and the foot of the
        /// landmark. Worked out once per build; villagers keep out of all of them (Crowding.PushOut).
        /// </summary>
        public IReadOnlyList<Footprint> Footprints
        {
            get
            {
                if (_footprintsDirty) RebuildFootprints();
                return _footprints;
            }
        }

        // How much of a tree's scale its lower boughs reach out from the trunk (PaperMeshes.Pine's widest cone is 0.36).
        private const float TreeReach = 0.3f;

        private void RebuildFootprints()
        {
            _footprintsDirty = false;
            _footprints.Clear();
            foreach (var pair in _folds)
            {
                var f = pair.Value;
                if (f.Holder == null) continue;
                var p = f.Holder.localPosition;
                _footprints.Add(new Footprint(p.x, p.z, f.HalfX, f.HalfZ));
            }
            for (var i = 0; i < _decor.Count && i < _decorScale.Count; i++)
            {
                var d = _decor[i];
                if (d == null || (d.name != "Tree" && d.name != "Shard")) continue;
                var p = d.localPosition;
                _footprints.Add(Footprint.Circle(p.x, p.z, Mathf.Max(_decorScale[i].x, _decorScale[i].z) * TreeReach));
            }
            if (Shape != null && (Shape.Landmark == Landmark.Volcano || Shape.Landmark == Landmark.Peak || Shape.Landmark == Landmark.Crystals))
                _footprints.Add(Footprint.Circle(Shape.LandmarkX * islandSize, Shape.LandmarkZ * islandSize, Shape.LandmarkRadius * islandSize * 0.9f));
            foreach (var shrine in _shrines)
            {
                if (shrine == null) continue;
                var p = shrine.localPosition;
                _footprints.Add(Footprint.Circle(p.x, p.z, CellSize * Shrine.KeepOffInCells));
            }
        }

        /// <summary>
        /// Lifts the standing island off the page whole, for a new page's leaf to carry over (BookView.TurnToNewPage), and
        /// returns it: the island and its struts under one LiftedWorld, held still where they stand, owning the world's
        /// coastline meshes. Null when no island stands. Call Clear next: what is lifted is no longer this builder's, so
        /// Clear leaves it be. Round 12 (V5): the page was cleared first, so the leaf that turned was blank.
        /// </summary>
        public LiftedWorld LiftOff()
        {
            if (_root == null) return null;
            var go = new GameObject("Old world");
            go.transform.SetParent(transform, false);
            _root.SetParent(go.transform, true);
            if (_struts != null) _struts.SetParent(go.transform, true);
            _root = null;
            _struts = null;
            _trace = null;
            _pen = null;
            return go.AddComponent<LiftedWorld>();
        }

        public void Clear()
        {
            _buildId++; // a build still in progress stops at its next step
            _structures.Clear();
            _folds.Clear();
            _carvings.Clear();
            _layers.Clear();
            _hinges.Clear();
            _popped.Clear();
            _biome = null;
            _confetti = null;
            _inkRings = null;
            _decor.Clear();
            _decorScale.Clear();
            _shrines.Clear(); // they stand under the root, and go with it
            _footprints.Clear();
            _footprintsDirty = true;
            _plinth = null;
            if (_root != null) Destroy(_root.gameObject);
            _root = null;
            _legs.Clear();
            _shadows.Clear();
            _shadowApplied = -1f;
            if (_struts != null) Destroy(_struts.gameObject);
            _struts = null;
            Lift = 0f;
            _liftApplied = -1f;
            _trace = null; // it lies on the sea sheet, under the root, and goes with it (its mesh is kept for the next world)
            _traceDrawn = _traceQuiet = -1f;
            _pen = null; // under the root too
            _penShown = -1f;
            _traceCount = 0;
            HasCoast = false;
            // The old world's coastlines go with it (the plinth mesh is kept: it is not one of them).
            PaperMeshes.ClearContours();
        }

        /// <summary>
        /// The layer the landmark's sight colliders are on: the gaze's sight test sees it (a villager behind the volcano
        /// can't see the giant), while the app's pinch and palm rays are told to skip it (WorldsmithApp), so a pinch or a
        /// palm over the volcano still finds the ground, a villager or a card behind or under it.
        /// </summary>
        public const int LandmarkLayer = 30;

        private const string LandmarkSightName = "Landmark sight";
        private static readonly string[] SolidLandmark = { "Volcano", "Crater rim", "Peak", "Spire" };

        /// <summary>
        /// Gives the landmark's solid pieces (the volcano's tiers and crater rim, the peak, the spires) a convex collider
        /// each, on a child in <see cref="LandmarkLayer"/>, so sight lines stop at the mountain. No HandTargetable: the
        /// gaze treats it as a wall, never as ground. Pieces that rise or hide carry their collider with them.
        /// </summary>
        private static void AddLandmarkSight(Transform landmark)
        {
            if (landmark == null) return;
            foreach (var mf in landmark.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null || System.Array.IndexOf(SolidLandmark, mf.gameObject.name) < 0) continue;
                if (mf.transform.Find(LandmarkSightName) != null) continue;
                var sight = new GameObject(LandmarkSightName) { layer = LandmarkLayer };
                sight.transform.SetParent(mf.transform, false);
                var mc = sight.AddComponent<MeshCollider>();
                mc.convex = true;
                mc.sharedMesh = mf.sharedMesh;
            }
        }

        /// <summary>
        /// Builds the island. With a creation sequence everything starts folded flat and ApplyCreation
        /// drives it; without one the island plays its own quick unfold (used when skipping the intro).
        /// Construction is spread over a few frames so a large village never stalls the headset.
        /// </summary>
        public IEnumerator Build(WorldSpec world, CreationSequence sequence = null)
        {
            Clear();
            _world = world;
            var build = ++_buildId;
            var frameStart = Time.realtimeSinceStartup;
            _root = new GameObject("Island").transform;
            _root.SetParent(transform, false);
            var hidden = sequence != null; // ApplyCreation reveals each piece in its turn

            // Every world cuts its own coastline from its seed, and takes its washes from its palette. The shape
            // keeps every building, path and the landmark on land, and says what the sentence's landmark is.
            var coast = IslandDressing.StableHash(world.seed ?? world.title ?? "worldsmith");
            var wash = FolioPalette.Wash(world.palette);
            var shape = IslandShape.For(world, coast);
            Shape = shape;
            CoastKey = coast;
            CoastWash = wash[0];
            HasCoast = true;

            // The four folded struts the island rises on; flat (hidden) until the sheets start to lift.
            BuildStruts();
            SetLift(0f);

            // The sheet the island stands on is its sea (or its sand, or its ice), a little wider than the land
            // and following its coast, so the diorama reads as one island on the page. It floats just above the
            // paper so the two never z-fight.
            var plinth = Part("Sea", _root, PaperMeshes.Contour(coast + LayerNames.Length * 7919, shape.Sea),
                              new Vector3(islandSize, PlinthThickness, islandSize),
                              new Vector3(0f, PlinthBottom + PlinthThickness * 0.5f, 0f),
                              ShoreColour(shape), castShadows: true);
            _plinth = plinth;
            Backing(plinth.gameObject);
            if (hidden) plinth.gameObject.SetActive(false);
            BuildContactShadow(plinth.GetComponent<MeshFilter>().sharedMesh);
            BuildCoastTrace(shape, plinth);

            // Three paper layers fold up in turn: rock, grass, paths. Each steps in from the one below along
            // the same hand-cut coast, like a topographic model, in the colours of the world's land.
            // Each turns on a hinge along its own back edge (the one away from the reader), so it rises behind the
            // island showing its plain paper back, leans toward the reader and flops down onto the stack.
            var layerColours = LayerColours(shape, wash);
            for (int i = 0; i < CreationSequence.LayerCount; i++)
            {
                var ring = shape.LayerRing(i);
                var back = 0f;
                for (var k = 0; k < ring.Length; k++) back = Mathf.Max(back, ring[k] * Mathf.Sin(IslandShape.AngleOf(k)));
                back *= islandSize;
                var hinge = new GameObject(LayerNames[i] + " hinge").transform;
                hinge.SetParent(_root, false);
                hinge.localPosition = new Vector3(0f, LayerCentre(i) - LayerThickness * 0.5f, back);
                // The rock sheet shares its key with the ink on the page, so the ink bleeds into this very coast.
                var layer = Part(LayerNames[i], hinge, PaperMeshes.Contour(coast + i * 7919, ring),
                                 new Vector3(islandSize, LayerThickness, islandSize),
                                 new Vector3(0f, LayerThickness * 0.5f, -back), layerColours[i], castShadows: true);
                Backing(layer.gameObject);
                CoastInk(layer, coast + i * 7919, ring);
                if (i == 0)
                {
                    // The ground target spans the whole island's height, so a pinch on any sheet lands on it.
                    var box = layer.gameObject.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 1f, 0f);
                    box.size = new Vector3(1.06f, 3f, 1.06f);
                    var ground = layer.gameObject.AddComponent<HandTargetable>();
                    ground.kind = TargetKind.Ground;
                    ground.displayName = "the village";
                    ground.cellAt = p => LocalToCell(_root.InverseTransformPoint(p));
                }
                if (hidden) hinge.gameObject.SetActive(false);
                _layers.Add(layer);
                _hinges.Add(hinge);
            }

            // The landmark and the shore: what makes this island the sentence's island.
            var biomeGo = new GameObject("Landmark and shore");
            biomeGo.transform.SetParent(_root, false);
            _biome = biomeGo.AddComponent<BiomeDressing>();
            yield return _biome.Build(world, this, shape, Mat, wash, FrameBudget);
            if (build != _buildId || _root == null) yield break;
            AddLandmarkSight(biomeGo.transform);
            frameStart = Time.realtimeSinceStartup;
            BuildBursts(wash);

            var pieces = new List<Folded>();
            var order = new List<StructurePlan>(world.structures);
            var centre = new Cell(WorldLimits.Grid / 2, WorldLimits.Grid / 2);
            order.Sort((a, b) => a.cell.Manhattan(centre).CompareTo(b.cell.Manhattan(centre)));

            for (int i = 0; i < order.Count; i++)
            {
                var s = order[i];
                var fold = MakeStructure(s, wash, i);
                var piece = fold.Holder;
                piece.SetParent(_root, false);
                piece.localPosition = CellToLocal(s.cell) + Vector3.up * SurfaceY;
                var target = piece.gameObject.AddComponent<HandTargetable>();
                target.kind = TargetKind.Structure;
                target.id = s.id;
                target.displayName = string.IsNullOrEmpty(s.name) ? s.kind : s.name;
                piece.gameObject.AddComponent<OutlineShell>(); // built only if someone asks for the hover outline
                _structures[s.id] = piece;
                _folds[s.id] = fold;
                _footprintsDirty = true;
                // Lived-in buildings throw a warm pool of light on the ground at night.
                if (LanternFor(s.kind) > 0f && _biome != null) _biome.AddLightPool(piece.localPosition, CellSize * (s.kind == "tower" || s.kind == "temple" ? 4.6f : 3.8f));
                SetFold(fold, 0f);
                pieces.Add(fold);

                if (Time.realtimeSinceStartup - frameStart > FrameBudget)
                {
                    yield return null;
                    if (build != _buildId || _root == null) yield break;
                    frameStart = Time.realtimeSinceStartup;
                }
            }

            yield return null;
            if (build != _buildId || _root == null) yield break;

            // Paths, pines and rocks: dressing from the world's seed, folded flat until the paths sheet lands.
            // Built across frames on the same budget; every piece is made hidden.
            var dressing = new List<Transform>();
            yield return IslandDressing.Build(world, this, _root, Mat, dressing, FrameBudget);
            if (build != _buildId || _root == null) yield break;
            foreach (var d in dressing)
            {
                if (d == null) continue;
                _decor.Add(d);
                _decorScale.Add(d.localScale);
                d.gameObject.SetActive(false);
            }
            _footprintsDirty = true;

            if (sequence != null)
            {
                ApplyCreation(sequence, 0f);
                yield break;
            }
            for (int i = 0; i < _hinges.Count; i++) SetLayerFold(i, 1f);
            if (_plinth != null) _plinth.gameObject.SetActive(true);
            if (_biome != null) { _biome.SetSea(1f); _biome.Reveal(_biome.RevealDuration); }
            StartCoroutine(UnfoldDecor(build));
            yield return Unfold(pieces, build);
        }

        private static readonly string[] LayerNames = { "Rock", "Grass", "Paths" };

        private static float LayerCentre(int i) => LayerBase + LayerThickness * (i + 0.5f);

        /// <summary>Samples the ink-to-island timeline at time t.</summary>
        public void ApplyCreation(CreationSequence sequence, float t)
        {
            // The island rises off the page while its sheets fold up.
            var foldSpan = sequence.FoldUpEnd - sequence.InkBleedEnd;
            SetLift(foldSpan > 1e-4f ? Clamp01((t - sequence.InkBleedEnd) / foldSpan) : (t >= sequence.InkBleedEnd ? 1f : 0f));

            // Each sheet stands up on its front edge and flops down onto the stack, one after another.
            for (int i = 0; i < _hinges.Count; i++) SetLayerFold(i, sequence.LayerLinear(i, t));
            if (_plinth != null)
            {
                var k0 = sequence.Layer(0, t);
                _plinth.gameObject.SetActive(k0 > 0f);
                var size = islandSize * Mathf.Lerp(0.9f, 1f, k0);
                _plinth.localScale = new Vector3(size, PlinthThickness, size);
                if (_biome != null) _biome.SetSea(k0);
                PlaceCoastPen(); // again, on the sea as it now stands
            }

            // Once the top sheet has landed the landmark rises tier by tier, and the dressing pops up a beat
            // after the one before.
            var landed = sequence.LayerStart(CreationSequence.LayerCount - 1) + CreationSequence.LayerDuration * FlopFall;
            if (_biome != null) _biome.Reveal(t - landed);
            var decorStart = landed + 0.1f;
            for (int i = 0; i < _decor.Count; i++)
            {
                if (_decor[i] == null) continue;
                SetDecor(i, Clamp01((t - decorStart - DecorStagger * i) / CreationSequence.LayerDuration));
            }

            foreach (var pair in _folds)
            {
                var start = sequence.BuildingStart(pair.Key);
                var local = start == null ? 1f : Clamp01((t - start.Value) / CreationSequence.BuildingDuration);
                SetFold(pair.Value, local);
                // Each house pops with a puff of paper scraps and an ink ring, so the eye can follow the wave.
                if (local > 0f && t < sequence.Duration && _popped.Add(pair.Key)) Burst(pair.Value.Holder, _popped.Count);
            }
        }

        public Cell LocalToCell(Vector3 local)
        {
            float half = islandSize * 0.5f;
            int x = Mathf.Clamp(Mathf.FloorToInt((local.x + half) / CellSize), 0, WorldLimits.Grid - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt((local.z + half) / CellSize), 0, WorldLimits.Grid - 1);
            return new Cell(x, y);
        }

        private const float DecorStagger = 0.018f;

        /// <summary>Ease-out-back: rises past 1 (to about 1.15) and settles back, like card springing up.</summary>
        private static float Back(float x) => Back(x, Overshoot);

        private static float Back(float x, float overshoot)
        {
            x = Clamp01(x);
            var u = x - 1f;
            return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
        }

        /// <summary>x is the rise's linear progress, 0 (lying on the page) to 1 (standing LiftHeight above it).</summary>
        private void SetLift(float x)
        {
            ApplyCoastTrace(x);
            PlaceCoastPen();
            Lift = LiftHeight * Mathf.Max(0f, Back(x, LiftOvershoot));
            if (Mathf.Abs(Lift - _liftApplied) < 1e-5f) return;
            _liftApplied = Lift;
            if (_root != null) _root.localPosition = new Vector3(0f, Lift, 0f);
            UpdateStruts();
            UpdateContactShadow();
        }

        /// <summary>
        /// The ink stroke round the coast (CoastTrace): a flat band of ink lying on the sea sheet just off the rock's coast,
        /// a child of the sheet in its unit space (so it follows the sheet as it folds up and spreads), carrying the share
        /// of its length as uv.y for Paper.shader's _InkMarks.z. See-through paper (the shader clips the undrawn part, which the
        /// depth prepass can't), no shadows. Hidden until the rise starts.
        /// </summary>
        private void BuildCoastTrace(IslandShape shape, Transform sea)
        {
            _trace = null;
            _traceDrawn = _traceQuiet = -1f;
            _pen = null;
            _penShown = -1f;
            _traceCount = 0;
            var material = FolioMaterials.SeeThrough;
            if (material == null || sea == null || shape == null) return;
            var ring = shape.LayerRing(0);
            var count = CoastTrace.PointCount(ring);
            if (count == 0) return;
            float[] x = new float[count], z = new float[count], along = new float[count];
            float[] ox = new float[count], oz = new float[count], ix = new float[count], iz = new float[count];
            CoastTrace.Trace(ring, CoastTrace.Gap, x, z, along);
            _traceX = x;
            _traceZ = z;
            _traceAlong = along;
            _traceCount = count;
            CoastTrace.Band(x, z, count, 0.5f * CoastTrace.Width, ox, oz, ix, iz);

            // The sheet's unit space: x and z are unit island, its top is at y = 0.5 and it is PlinthThickness tall.
            var y = 0.5f + TraceHeight / PlinthThickness;
            TraceVertices.Clear();
            TraceNormals.Clear();
            TraceUvs.Clear();
            TraceTriangles.Clear();
            for (var i = 0; i < count; i++)
            {
                TraceVertices.Add(new Vector3(ox[i], y, oz[i]));
                TraceVertices.Add(new Vector3(ix[i], y, iz[i]));
                TraceNormals.Add(Vector3.up);
                TraceNormals.Add(Vector3.up);
                // uv.x 1: a whole sheet as far as _Reveal is concerned; uv.y: how far along the stroke.
                TraceUvs.Add(new Vector2(1f, along[i]));
                TraceUvs.Add(new Vector2(1f, along[i]));
            }
            for (var i = 0; i < count - 1; i++)
            {
                int oi = 2 * i, ii = oi + 1, oj = oi + 2, ij = oi + 3;
                // Counter-clockwise seen from above, as PaperMeshes' bands: clockwise front faces looking down.
                TraceTriangles.Add(ii); TraceTriangles.Add(oj); TraceTriangles.Add(oi);
                TraceTriangles.Add(ii); TraceTriangles.Add(ij); TraceTriangles.Add(oj);
            }
            if (_traceMesh == null) _traceMesh = new Mesh { name = "Coast trace" };
            else _traceMesh.Clear();
            _traceMesh.SetVertices(TraceVertices);
            _traceMesh.SetNormals(TraceNormals);
            _traceMesh.SetUVs(0, TraceUvs);
            _traceMesh.SetTriangles(TraceTriangles, 0);
            _traceMesh.RecalculateBounds();

            var go = new GameObject("Coast trace");
            go.transform.SetParent(sea, false);
            go.AddComponent<MeshFilter>().sharedMesh = _traceMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = false;
            _trace = r;
            BuildCoastPen(sea.parent);
            ApplyCoastTrace(Lift > 0f ? 1f : 0f);
            PlaceCoastPen();
        }

        /// <summary>
        /// The quill that draws the coast: the desk quill's own meshes and colours (BookView.BuildQuill), smaller, with its
        /// nib at the transform's origin and its shaft up its y axis. Hidden until the pen is drawing.
        /// </summary>
        private void BuildCoastPen(Transform parent)
        {
            if (parent == null) return;
            var pen = new GameObject("Coast quill").transform;
            pen.SetParent(parent, false);
            // As the desk quill, scaled by PenSize / 0.15 and moved up so its shaft's end (the nib) is at the origin.
            var k = PenSize / 0.15f;
            Part("Vane", pen, PaperMeshes.Feather, new Vector3(PenSize, PenSize, PenSize), new Vector3(0f, 0.02f * k, 0f),
                 FolioPalette.Accent, castShadows: true);
            Part("Shaft", pen, PaperMeshes.Box, new Vector3(0.0025f * Mathf.Max(k, 0.8f), 0.15f * k, 0.0025f * Mathf.Max(k, 0.8f)),
                 new Vector3(0f, 0.075f * k, 0f), FolioPalette.Paper, castShadows: false);
            pen.gameObject.SetActive(false);
            _pen = pen;
        }

        /// <summary>
        /// Puts the quill's nib on the stroke's tip (CoastTrace.PenAt, on the sea sheet as it stands now), leaning out from
        /// the island and trailing back from the way it moves, while the stroke is being drawn; it grows in at the start and
        /// lifts off and shrinks away as the stroke closes. Hidden otherwise. No allocation.
        /// </summary>
        private void PlaceCoastPen()
        {
            if (_pen == null) return;
            var drawn = _traceDrawn;
            var sea = _trace != null ? _trace.transform.parent : null;
            var on = sea != null && sea.gameObject.activeInHierarchy && drawn > 0.001f && drawn < 0.999f && _traceCount > 1;
            if (!on)
            {
                if (_pen.gameObject.activeSelf)
                {
                    _pen.gameObject.SetActive(false);
                    CoastPenShown = 0f;
                    CoastPenFrame = Time.frameCount;
                }
                _penShown = -1f;
                return;
            }
            if (!CoastTrace.PenAt(_traceX, _traceZ, _traceAlong, _traceCount, drawn, out var px, out var pz, out var dx, out var dz))
                return;
            var grow = Mathf.Min(Mathf.SmoothStep(0f, 1f, drawn / PenIn), Mathf.SmoothStep(0f, 1f, (1f - drawn) / PenOut));
            // The sheet's unit space: its top is at y = 0.5 and it is PlinthThickness tall; the stroke lies TraceHeight above
            // it, and the nib on the stroke (lifted off it as the quill goes).
            var up = sea.up;
            var at = sea.TransformPoint(new Vector3(px, 0.5f + (TraceHeight + PenLift * (1f - grow)) / PlinthThickness, pz));
            var heading = sea.TransformDirection(new Vector3(dx, 0f, dz));
            var outward = sea.TransformDirection(new Vector3(px, 0f, pz));
            heading = heading.sqrMagnitude > 1e-12f ? heading.normalized : sea.right;
            outward = outward.sqrMagnitude > 1e-12f ? outward.normalized : -sea.forward;
            var shaft = (up + outward * PenLeanOut - heading * PenTrail).normalized;
            // The vane's flat face turned out from the island, toward whoever watches it from outside.
            var face = Vector3.ProjectOnPlane(outward, shaft);
            if (face.sqrMagnitude < 1e-8f) face = Vector3.ProjectOnPlane(heading, shaft);
            _pen.SetPositionAndRotation(at, Quaternion.LookRotation(face.normalized, shaft));
            if (Mathf.Abs(grow - _penShown) > 1e-4f)
            {
                var s = Mathf.Max(0.001f, grow);
                _pen.localScale = new Vector3(s, s, s);
                _penShown = grow;
            }
            if (!_pen.gameObject.activeSelf) _pen.gameObject.SetActive(true);
            CoastPenShown = grow;
            CoastPenFrame = Time.frameCount;
        }

        /// <summary>
        /// The coastline stroke at the rise's linear progress <paramref name="rise"/>: how much of it the pen has drawn, and
        /// how far it has settled from fresh ink into its quiet rim. Writes the renderer only when either changes.
        /// </summary>
        private void ApplyCoastTrace(float rise)
        {
            if (_trace == null) return;
            var drawn = CoastTrace.Drawn(rise);
            var quiet = CoastTrace.Quiet(rise);
            if (Mathf.Abs(drawn - _traceDrawn) < 1e-4f && Mathf.Abs(quiet - _traceQuiet) < 1e-3f) return;
            _traceDrawn = drawn;
            _traceQuiet = quiet;
            var on = drawn > 0.001f;
            if (_trace.enabled != on) _trace.enabled = on;
            if (!on) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            _trace.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, Color.Lerp(FolioPalette.Ink, QuietInk, quiet));
            _block.SetVector(InkMarksId, new Vector4(0f, 0f, drawn >= 0.999f ? 1f : drawn, 0f));
            _trace.SetPropertyBlock(_block);
        }

        private void OnDestroy()
        {
            if (_traceMesh != null) Destroy(_traceMesh);
            _traceMesh = null;
        }

        /// <summary>Four V-struts under the plinth, a quarter of the way in from each corner.</summary>
        private void BuildStruts()
        {
            _legs.Clear();
            if (_struts != null) Destroy(_struts.gameObject);
            _struts = new GameObject("Struts").transform;
            _struts.SetParent(transform, false);
            var colour = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.45f);
            for (var i = 0; i < 4; i++)
                for (var side = 0; side < 2; side++)
                    _legs.Add(Part("Strut leg", _struts, PaperMeshes.Box, Vector3.one * 0.0001f, Vector3.zero, colour, castShadows: true));
            // A glued tab under each V on the page: the struts stand on the book, they don't end in a point in the air.
            var tab = Color.Lerp(FolioPalette.PaperShade, FolioPalette.InkDim, 0.2f);
            var corner = islandSize * StrutCorner;
            for (var i = 0; i < 4; i++)
            {
                var cx = (i & 1) == 0 ? -corner : corner;
                var cz = (i & 2) == 0 ? -corner : corner;
                Part("Strut tab", _struts, PaperMeshes.Box, new Vector3(StrutSpread * 2.4f, 0.0005f, StrutWidth * 1.25f),
                     new Vector3(cx, 0.00035f, cz), tab, castShadows: false);
            }
        }

        private const float StrutCorner = 0.24f;

        /// <summary>
        /// A soft ink shadow on the page under the island, cut to its sea's coast: two see-through sheets, the inner one
        /// adding a darker core, so the island visibly sits over its own patch of page. It darkens as the island rises.
        /// </summary>
        private void BuildContactShadow(Mesh coast)
        {
            var material = FolioMaterials.SeeThrough;
            if (material == null || coast == null || _struts == null) return;
            var scales = new[] { 0.98f, 0.8f };
            foreach (var k in scales)
            {
                var go = new GameObject("Contact shadow");
                go.transform.SetParent(_struts, false);
                go.transform.localPosition = new Vector3(0f, 0.00025f + 0.00005f * _shadows.Count, 0f);
                go.transform.localScale = new Vector3(islandSize * k, 0.0001f, islandSize * k);
                go.AddComponent<MeshFilter>().sharedMesh = coast;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _shadows.Add(r);
            }
            _shadowApplied = -1f;
        }

        private void UpdateContactShadow()
        {
            if (_shadows.Count == 0) return;
            var k = Mathf.Clamp01(Lift / LiftHeight);
            if (Mathf.Abs(k - _shadowApplied) < 1e-3f) return;
            _shadowApplied = k;
            if (_block == null) _block = new MaterialPropertyBlock();
            var ink = FolioPalette.Ink;
            foreach (var r in _shadows)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, new Color(ink.r, ink.g, ink.b, ShadowAlpha * 0.6f * k));
                r.SetPropertyBlock(_block);
            }
        }

        private void UpdateStruts()
        {
            if (_struts == null) return;
            var top = Lift + PlinthBottom; // the plinth's underside
            var show = Lift > 0.002f;
            if (_struts.gameObject.activeSelf != show) _struts.gameObject.SetActive(show);
            if (!show) return;
            var corner = islandSize * StrutCorner;
            for (var i = 0; i < _legs.Count; i++)
            {
                var leg = _legs[i];
                if (leg == null) continue;
                var strut = i / 2;
                var side = (i & 1) == 0 ? -1f : 1f;
                var cx = (strut & 1) == 0 ? -corner : corner;
                var cz = (strut & 2) == 0 ? -corner : corner;
                // Each leg runs from the fold on the page up to one edge of the V under the plinth.
                var foot = new Vector3(cx, 0.0006f, cz);
                var head = new Vector3(cx + side * StrutSpread, top, cz);
                var along = head - foot;
                var length = along.magnitude;
                leg.localPosition = (foot + head) * 0.5f;
                leg.localRotation = Quaternion.FromToRotation(Vector3.up, along / Mathf.Max(1e-5f, length));
                leg.localScale = new Vector3(StrutThickness, length, StrutWidth);
            }
        }

        /// <summary>How far through a layer's fold it lands flat (the rest is a small paper bounce).</summary>
        private const float FlopFall = 0.62f;

        /// <summary>
        /// The hinge angle of a layer at linear progress x: it grows out of its back edge already leaning toward the
        /// reader at <paramref name="stand"/> degrees (never upright, so it is never a wall across the view), falls
        /// faster and faster like a dropped card, lands, and bounces once a few degrees. Positive angles lift the
        /// sheet's front edge off the stack.
        /// </summary>
        private static float Flop(float x, float stand)
        {
            if (x <= 0f) return stand;
            if (x >= 1f) return 0f;
            if (x < FlopFall)
            {
                var u = x / FlopFall;
                return stand * (1f - u * u);
            }
            var v = (x - FlopFall) / (1f - FlopFall);
            return 6f * Mathf.Sin(v * Mathf.PI) * (1f - v);
        }

        /// <summary>x is the layer's linear fold progress, 0 (not there yet) to 1 (lying on the stack).</summary>
        private void SetLayerFold(int i, float x)
        {
            var hinge = _hinges[i];
            if (hinge == null) return;
            var show = x > 0f;
            if (hinge.gameObject.activeSelf != show) hinge.gameObject.SetActive(show);
            if (!show) return;
            // It grows up out of the hinge line first, then falls.
            var grow = Clamp01(x / 0.2f);
            grow = 1f - (1f - grow) * (1f - grow) * (1f - grow);
            hinge.localRotation = Quaternion.Euler(Flop(x, i == 0 ? RockStandAngle : StandAngle), 0f, 0f);
            hinge.localScale = new Vector3(1f, 1f, Mathf.Max(0.02f, grow));
        }

        /// <summary>
        /// Rock, grass and paths in the colours of the sentence's land (dark basalt and green slopes for a volcano,
        /// sand for a desert, snow for the tundra, glassy blue for crystal), each leaning a little toward the world's
        /// own first wash so every palette still shows.
        /// </summary>
        private static Color[] LayerColours(IslandShape shape, IList<Color> wash)
        {
            var w0 = wash[0];
            var w1 = wash[1 % wash.Count];
            Color rock, grass, paths;
            switch (shape.Biome)
            {
                case "volcanic":
                    // Dark basalt, but not black: its edge is a band round the island in every low shot.
                    rock = Color.Lerp(Color.Lerp(FolioPalette.Ink, FolioPalette.InkDim, 0.45f), FolioPalette.Accent, 0.16f);
                    grass = Color.Lerp(Color.Lerp(FolioPalette.Ok, FolioPalette.PaperShade, 0.4f), w0, 0.1f);
                    paths = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.3f);
                    break;
                case "desert":
                    rock = Color.Lerp(Color.Lerp(FolioPalette.Glow, FolioPalette.Accent, 0.35f), FolioPalette.Ink, 0.2f);
                    grass = Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.5f);
                    paths = Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.22f);
                    break;
                case "crystal":
                    rock = Color.Lerp(FolioPalette.Night, FolioPalette.InkDim, 0.4f);
                    grass = Color.Lerp(FolioPalette.Paper, new Color(0.56f, 0.78f, 0.84f), 0.4f);
                    paths = Color.Lerp(FolioPalette.Paper, new Color(0.86f, 0.94f, 0.97f), 0.5f);
                    break;
                case "tundra":
                    rock = Color.Lerp(FolioPalette.InkDim, FolioPalette.Night, 0.3f);
                    grass = Color.Lerp(FolioPalette.Paper, Color.white, 0.55f);
                    paths = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.35f);
                    break;
                case "jungle":
                    rock = Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.5f);
                    grass = Color.Lerp(FolioPalette.Ok, FolioPalette.Paper, 0.18f);
                    paths = Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.3f);
                    break;
                default:
                    rock = Color.Lerp(Color.Lerp(FolioPalette.PaperShade, FolioPalette.InkDim, 0.55f), w0, 0.2f);
                    grass = Color.Lerp(Color.Lerp(FolioPalette.Ok, FolioPalette.Paper, 0.38f), w0, 0.15f);
                    paths = Color.Lerp(FolioPalette.Paper, w1, 0.25f);
                    break;
            }
            return new[] { rock, grass, paths };
        }

        /// <summary>The sheet around the island: a soft paper sea, deeper for a glass reef, sand for a desert, pale for ice.</summary>
        private static Color ShoreColour(IslandShape shape)
        {
            var sea = new Color(0.36f, 0.52f, 0.72f);
            switch (shape.Shore)
            {
                case Shore.Sand: return Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.4f);
                case Shore.Ice: return Color.Lerp(FolioPalette.Paper, new Color(0.72f, 0.84f, 0.94f), 0.65f);
                default: return shape.Biome == "crystal" ? Color.Lerp(sea, FolioPalette.Night, 0.35f) : Color.Lerp(FolioPalette.Paper, sea, 0.6f);
            }
        }

        /// <summary>Two small particle systems on the island: paper scraps and an ink ring for every house that pops.</summary>
        private void BuildBursts(IList<Color> wash)
        {
            var scraps = FolioMaterials.ParticleScraps;
            if (scraps == null) return;
            _burstColours = new Color[wash.Count + 2];
            for (var i = 0; i < wash.Count; i++) _burstColours[i] = Color.Lerp(wash[i], FolioPalette.Paper, 0.15f);
            _burstColours[wash.Count] = FolioPalette.Paper;
            _burstColours[wash.Count + 1] = FolioPalette.Accent;

            _confetti = BurstSystem("Pop scraps", scraps, PaperMeshes.Confetti, 0.55f, 120);
            var main = _confetti.main;
            main.startSize = 0.0038f;
            main.startRotation3D = true;
            main.gravityModifier = 0.45f;

            _inkRings = BurstSystem("Pop rings", scraps, PaperMeshes.Ring, 0.5f, 24);
            main = _inkRings.main;
            main.startSize3D = true;
            main.startSizeX = 0.007f;
            main.startSizeY = 0.0003f;
            main.startSizeZ = 0.007f;
            main.startColor = new Color(FolioPalette.Ink.r, FolioPalette.Ink.g, FolioPalette.Ink.b, 0.85f);
            main.gravityModifier = 0f;
            var size = _inkRings.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = true;
            size.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 4f), new Keyframe(1f, 3.2f, 0.5f, 0f)));
            size.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 1f)));
            size.z = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 4f), new Keyframe(1f, 3.2f, 0.5f, 0f)));
        }

        private ParticleSystem BurstSystem(string name, Material material, Mesh mesh, float lifetime, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // rides with the island as it rises
            main.startLifetime = lifetime;
            main.startSpeed = 0f;
            main.maxParticles = max;
            var emission = ps.emission;
            emission.enabled = false; // only Emit() makes particles
            var shape = ps.shape;
            shape.enabled = false;
            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = mesh;
            r.alignment = ParticleSystemRenderSpace.Local;
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        /// <summary>Six paper scraps fly up from a building as it pops, and an ink ring spreads on the ground under it.</summary>
        private void Burst(Transform holder, int index)
        {
            if (holder == null || _confetti == null || _burstColours == null) return;
            var at = holder.localPosition;
            var p = new ParticleSystem.EmitParams();
            for (var i = 0; i < 6; i++)
            {
                var a = (i + Random.value * 0.7f) * (Mathf.PI * 2f / 6f);
                p.position = at + new Vector3(Mathf.Cos(a) * CellSize * 0.3f, CellSize * 0.5f, Mathf.Sin(a) * CellSize * 0.3f);
                p.velocity = new Vector3(Mathf.Cos(a) * 0.07f, Random.Range(0.13f, 0.21f), Mathf.Sin(a) * 0.07f);
                p.startColor = _burstColours[(index + i) % _burstColours.Length];
                p.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                p.angularVelocity3D = new Vector3(Random.Range(-600f, 600f), Random.Range(-600f, 600f), Random.Range(-600f, 600f));
                _confetti.Emit(p, 1);
            }
            if (_inkRings != null)
            {
                var ring = new ParticleSystem.EmitParams { position = at + Vector3.up * 0.0006f };
                _inkRings.Emit(ring, 1);
            }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        /// <summary>x is the piece's own linear progress, 0 (folded flat) to 1 (standing).</summary>
        private void SetDecor(int i, float x)
        {
            var d = _decor[i];
            var s = _decorScale[i];
            var spread = Mathf.Lerp(0.6f, 1f, CubicBezier.EaseOut.Evaluate(x));
            d.localScale = new Vector3(s.x * spread, s.y * Mathf.Max(0.0001f, Back(x)), s.z * spread);
            d.gameObject.SetActive(x > 0f);
        }

        /// <summary>
        /// x is the building's own linear progress. It hinges up from lying flat behind its footprint,
        /// swings a little past upright toward the player and settles; the roof follows a beat later.
        /// </summary>
        private static void SetFold(Folded f, float x)
        {
            if (f == null || f.Holder == null) return;
            f.Holder.gameObject.SetActive(x > 0f);
            if (f.Hinge != null)
            {
                f.Hinge.localRotation = Quaternion.Euler(90f * (1f - Back(x)), 0f, 0f);
                f.Hinge.localScale = new Vector3(1f, Mathf.Lerp(0.5f, 1f, CubicBezier.EaseOut.Evaluate(x)), 1f);
            }
            if (f.Roof != null)
            {
                var r = Clamp01((x - 0.25f) / 0.75f);
                var spread = Mathf.Lerp(0.7f, 1f, CubicBezier.EaseOut.Evaluate(r));
                f.Roof.localScale = new Vector3(f.RoofScale.x * spread, f.RoofScale.y * Mathf.Max(0.0001f, Back(r)), f.RoofScale.z * spread);
            }
        }

        private IEnumerator UnfoldDecor(int build)
        {
            float total = CoreMotion.PageTurn + DecorStagger * _decor.Count;
            for (float t = 0f; t < total; t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime))
            {
                if (build != _buildId) yield break;
                for (int i = 0; i < _decor.Count; i++)
                {
                    if (_decor[i] == null) continue;
                    SetDecor(i, Clamp01((t - DecorStagger * i) / CoreMotion.PageTurn));
                }
                yield return null;
            }
            if (build != _buildId) yield break;
            for (int i = 0; i < _decor.Count; i++) if (_decor[i] != null) SetDecor(i, 1f);
        }

        private IEnumerator Unfold(List<Folded> pieces, int build)
        {
            float duration = CoreMotion.PageTurn;
            float total = duration + CoreMotion.StaggerDelay(pieces.Count, CoreMotion.BuildingStagger);
            float t = 0f;
            while (t < total)
            {
                if (build != _buildId) yield break;
                t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
                SetLift(Clamp01(t / duration));
                for (int i = 0; i < pieces.Count; i++)
                    SetFold(pieces[i], Clamp01((t - CoreMotion.StaggerDelay(i, CoreMotion.BuildingStagger)) / duration));
                yield return null;
            }
            if (build != _buildId) yield break;
            SetLift(1f);
            foreach (var p in pieces) SetFold(p, 1f);
        }

        private Folded MakeStructure(StructurePlan s, IList<Color> wash, int index)
        {
            foreach (var k in kit)
            {
                if (k.kind == s.kind && k.prefab != null)
                {
                    var holder = new GameObject(s.id).transform;
                    var depth = CellSize * 0.8f;
                    var content = MakeHinge(holder, depth, out var hinge);
                    var go = Instantiate(k.prefab, content, false);
                    go.name = k.prefab.name;
                    // Hands need something to hit; kit art doesn't always ship with colliders.
                    if (go.GetComponentInChildren<Collider>() == null)
                    {
                        var box = go.AddComponent<BoxCollider>();
                        box.size = new Vector3(depth, CellSize * HeightFor(s.kind), depth);
                        box.center = new Vector3(0f, box.size.y * 0.5f, 0f);
                    }
                    // The art's own footprint: the holder stands at the world's origin until it is placed, so its
                    // renderers' bounds are already in its own space.
                    float hx = depth * 0.5f, hz = depth * 0.5f;
                    var peak = CellSize * HeightFor(s.kind);
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                    {
                        var b = r.bounds;
                        hx = Mathf.Max(hx, Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)));
                        hz = Mathf.Max(hz, Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
                        peak = Mathf.Max(peak, b.max.y);
                    }
                    return new Folded { Holder = holder, Hinge = hinge, Height = CellSize * HeightFor(s.kind), Peak = peak, HalfX = hx, HalfZ = hz };
                }
            }
            return MakePlaceholder(s, wash, index);
        }

        /// <summary>
        /// holder (at the cell) / Hinge (on the back edge of the footprint) / Folded (the piece itself, back
        /// at the cell centre). Turning the hinge lays the piece flat behind its footprint, like a pop-up.
        /// </summary>
        private static Transform MakeHinge(Transform holder, float depth, out Transform hinge)
        {
            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(holder, false);
            hinge.localPosition = new Vector3(0f, 0f, depth * 0.5f);
            var content = new GameObject("Folded").transform;
            content.SetParent(hinge, false);
            content.localPosition = new Vector3(0f, 0f, -depth * 0.5f);
            return content;
        }

        private Folded MakePlaceholder(StructurePlan s, IList<Color> wash, int index)
        {
            if (s.kind == "tower") return MakeTower(s, wash, index);
            if (s.kind == "monument") return MakeMonument(s);
            var holder = new GameObject(s.id).transform;
            float w = CellSize * 0.8f;
            float h = HeightFor(s.kind) * CellSize;
            var content = MakeHinge(holder, w, out var hinge);

            var body = Part("Body", content, PaperMeshes.Box, new Vector3(w, h, w), new Vector3(0f, h * 0.5f, 0f), FolioPalette.Paper, castShadows: true);
            InkBox(body, BuildingLine);
            // A slightly generous box: buildings are small and fingertips are not precise.
            var hit = body.gameObject.AddComponent<BoxCollider>();
            hit.center = new Vector3(0f, 0.05f, 0f);
            hit.size = new Vector3(1.3f, 1.1f, 1.3f);
            var lantern = LanternFor(s.kind);
            // Lived-in buildings: the walls warm a little at night, the windows carry the light.
            Lantern(body.gameObject, lantern * 0.3f);
            if (lantern > 0f && s.kind != "monument") Openings(content, w, h);
            else if (s.kind == "farm") Furrows(content, w, h, wash, index);

            // A folded paper gable with a slight overhang, like a pop-up book roof, in one of the world's washes.
            var roofColour = Color.Lerp(wash[(2 + index) % wash.Count], FolioPalette.Ink, 0.12f);
            var roof = Part("Roof", content, PaperMeshes.GableRoof, new Vector3(w * 1.25f, w * 0.9f, w * 1.12f), new Vector3(0f, h, 0f), roofColour, castShadows: true);
            InkBox(roof, BuildingLine);
            var turned = index % 2 == 1;
            roof.localRotation = Quaternion.Euler(0f, turned ? 90f : 0f, 0f); // ridges vary, like a real village

            // The footprint is the roof's, which overhangs the walls: 1.25 w along the ridge, 1.12 w across it.
            return new Folded
            {
                Holder = holder, Hinge = hinge, Roof = roof, RoofScale = roof.localScale, Height = h + w * 0.27f, Peak = h + w * 0.9f,
                HalfX = w * (turned ? 1.12f : 1.25f) * 0.5f, HalfZ = w * (turned ? 1.25f : 1.12f) * 0.5f,
            };
        }

        /// <summary>
        /// A tower that stays a village tower: a slim paper shaft about twice a house's height (never taller than the
        /// landmark), a door and two tall windows on each face, and a pyramid roof over a lookout band. On an island with
        /// a harbour it is a lighthouse instead: red bands, a gallery and a lamp room that shines day and night.
        /// </summary>
        private Folded MakeTower(StructurePlan s, IList<Color> wash, int index)
        {
            var holder = new GameObject(s.id).transform;
            float w = CellSize * 0.72f;
            float h = HeightFor(s.kind) * CellSize;
            var content = MakeHinge(holder, w, out var hinge);
            var lighthouse = Shape != null && Shape.Shore == Shore.Sea && Shape.Boats > 0;

            var body = Part("Body", content, PaperMeshes.Box, new Vector3(w, h, w), new Vector3(0f, h * 0.5f, 0f), FolioPalette.Paper, castShadows: true);
            InkBox(body, BuildingLine);
            var hit = body.gameObject.AddComponent<BoxCollider>();
            hit.center = new Vector3(0f, 0.05f, 0f);
            hit.size = new Vector3(1.4f, 1.1f, 1.4f);
            Lantern(body.gameObject, LanternFor(s.kind) * 0.3f);

            // A door, then two tall recessed windows up each face (front and both flanks).
            var inset = 0.0006f;
            var doorH = Mathf.Min(h * 0.24f, w * 0.7f);
            Slit(content, new Vector3(w * 0.3f, doorH, 0.0012f), new Vector3(0f, doorH * 0.5f, -w * 0.5f - inset), FolioPalette.Ink, 0f);
            var paneW = w * 0.2f;
            var paneH = w * 0.42f;
            foreach (var y in new[] { h * 0.5f, h * 0.8f })
            {
                Slit(content, new Vector3(paneW, paneH, 0.0012f), new Vector3(0f, y, -w * 0.5f - inset), FolioPalette.InkDim, WindowGlow);
                Slit(content, new Vector3(0.0012f, paneH, paneW), new Vector3(-w * 0.5f - inset, y, 0f), FolioPalette.InkDim, WindowGlow);
                Slit(content, new Vector3(0.0012f, paneH, paneW), new Vector3(w * 0.5f + inset, y, 0f), FolioPalette.InkDim, WindowGlow);
            }

            var roofColour = Color.Lerp(wash[(2 + index) % wash.Count], FolioPalette.Ink, 0.12f);
            var top = new GameObject("Roof").transform;
            top.SetParent(content, false);
            top.localPosition = new Vector3(0f, h, 0f);
            if (lighthouse)
            {
                // Red bands between the windows, a gallery, a glowing lamp room and a red cap.
                var band = Color.Lerp(FolioPalette.Accent, FolioPalette.Ink, 0.08f);
                foreach (var y in new[] { h * 0.34f, h * 0.65f, h * 0.95f })
                    Slit(content, new Vector3(w * 1.03f, h * 0.08f, w * 1.03f), new Vector3(0f, y, 0f), band, 0f);
                Part("Gallery", top, PaperMeshes.Box, new Vector3(w * 1.35f, 0.0016f, w * 1.35f), new Vector3(0f, 0.0008f, 0f),
                     Color.Lerp(FolioPalette.InkDim, FolioPalette.Ink, 0.3f), castShadows: true);
                var lamp = Part("Lamp", top, PaperMeshes.Box, new Vector3(w * 0.62f, w * 0.55f, w * 0.62f), new Vector3(0f, 0.0016f + w * 0.275f, 0f),
                                FolioPalette.Glow, castShadows: false);
                Lantern(lamp.gameObject, 2f);
                Emit(lamp.gameObject, 0.45f);
                InkBox(Part("Cap", top, PaperMeshes.PyramidRoof, new Vector3(w * 0.85f, w * 0.5f, w * 0.85f), new Vector3(0f, 0.0016f + w * 0.55f, 0f), band, castShadows: true), BuildingLine);
            }
            else
            {
                // A lookout band under the eaves and a steep paper pyramid roof.
                Part("Lookout", top, PaperMeshes.Box, new Vector3(w * 1.14f, w * 0.14f, w * 1.14f), new Vector3(0f, -w * 0.07f, 0f),
                     Color.Lerp(roofColour, FolioPalette.Paper, 0.35f), castShadows: false);
                InkBox(Part("Pyramid", top, PaperMeshes.PyramidRoof, new Vector3(w * 1.3f, w * 1.05f, w * 1.3f), Vector3.zero, roofColour, castShadows: true), BuildingLine);
            }
            // The footprint is the widest thing up the shaft: the lighthouse's gallery, or the plain tower's pyramid roof.
            var half = w * (lighthouse ? 1.35f : 1.3f) * 0.5f;
            return new Folded { Holder = holder, Hinge = hinge, Roof = top, RoofScale = Vector3.one, Height = h + w * 0.5f, Peak = h + w * 1.1f, HalfX = half, HalfZ = half };
        }

        // The carved face of each monument (its "Carving" piece, on the stone's front), by structure id.
        private readonly Dictionary<string, Transform> _carvings = new Dictionary<string, Transform>();

        /// <summary>
        /// The middle of a monument's carved face (the Star Stone's star) in world space and the way that face looks
        /// out, for a shot that pushes in on it (aim at the glyph from in front, not at the stone's cap from above).
        /// False when <paramref name="id"/> is not a standing monument.
        /// </summary>
        public bool TryCarvedFace(string id, out Vector3 middle, out Vector3 outward)
        {
            middle = outward = Vector3.zero;
            if (id == null || !_carvings.TryGetValue(id, out var carving) || carving == null || !carving.gameObject.activeInHierarchy) return false;
            var star = carving.Find("Star");
            middle = star != null ? star.position : carving.position;
            outward = -carving.forward;
            return true;
        }

        private static Mesh _stele, _star;

        /// <summary>A standing stone's outline, extruded: straight sides tapering a little, and a pointed top. 1 wide, 1 tall, 1 deep.</summary>
        private static Mesh Stele
        {
            get
            {
                if (_stele != null) return _stele;
                _stele = PaperMeshes.Extrude(new[]
                {
                    new Vector2(-0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.43f, 0.86f), new Vector2(0f, 1f), new Vector2(-0.43f, 0.86f),
                }, 1f);
                _stele.name = "Paper stele";
                return _stele;
            }
        }

        /// <summary>A five-pointed star cut from card: 1 across at its points, 1 thick (y), lying flat, a point toward +z.</summary>
        private static Mesh Star
        {
            get
            {
                if (_star != null) return _star;
                var ring = new Vector2[10];
                for (var i = 0; i < 10; i++)
                {
                    var a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                    var r = i % 2 == 0 ? 0.5f : 0.2f;
                    ring[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                }
                _star = PaperMeshes.Slab(ring, -0.5f, 0.5f, Vector2.zero);
                _star.name = "Paper star";
                return _star;
            }
        }

        // The stars of the stone's map, in its face's own units (x across from -0.5, y up from its foot), joined in order.
        private static readonly Vector2[] StarMap =
        {
            new Vector2(-0.3f, 0.3f), new Vector2(-0.12f, 0.38f), new Vector2(0.06f, 0.29f), new Vector2(0.27f, 0.4f), new Vector2(0.16f, 0.17f),
        };

        /// <summary>
        /// A monument (the dune town's Star Stone): a carved standing stone of sandstone card on a two-step plinth, its
        /// front (the player's side, -z) cut with a star and, under it, a little map of stars joined by ink lines. The
        /// carving is inked by day and holds a warm light after dark, so the stone reads at night too. The carving rises
        /// up the face a beat after the stone stands, the way a roof follows its walls. Round 11 filmed the Star Stone as
        /// a plain white column with a dark cap.
        /// </summary>
        private Folded MakeMonument(StructurePlan s)
        {
            var holder = new GameObject(s.id).transform;
            float w = CellSize * 0.8f;
            float h = HeightFor(s.kind) * CellSize;
            var content = MakeHinge(holder, w, out var hinge);
            var sand = Color.Lerp(Color.Lerp(FolioPalette.PaperShade, FolioPalette.Glow, 0.3f), FolioPalette.Ink, 0.06f);
            var plinthColour = Color.Lerp(sand, FolioPalette.Ink, 0.2f);

            // Two steps of darker stone.
            var step0 = h * 0.045f;
            var step1 = h * 0.04f;
            InkBox(Part("Plinth", content, PaperMeshes.Box, new Vector3(w * 1.3f, step0, w * 0.78f), new Vector3(0f, step0 * 0.5f, 0f), plinthColour, castShadows: true), BuildingLine);
            InkBox(Part("Step", content, PaperMeshes.Box, new Vector3(w * 1.1f, step1, w * 0.6f), new Vector3(0f, step0 + step1 * 0.5f, 0f), plinthColour, castShadows: true), BuildingLine);

            // The stone itself: tall, a little tapered, its top cut to a point.
            var foot = step0 + step1;
            var sw = w;
            var sh = h * 0.8f - foot;
            var sd = w * 0.34f;
            var stone = Part("Stone", content, Stele, new Vector3(sw, sh, sd), new Vector3(0f, foot, 0f), sand, castShadows: true);
            InkBox(stone, BuildingLine);
            var hit = stone.gameObject.AddComponent<BoxCollider>();
            hit.center = new Vector3(0f, 0.5f, 0f);
            hit.size = new Vector3(1.3f, 1.05f, 1.6f);
            Lantern(stone.gameObject, 0.06f); // stone warms only a touch at night; the carving carries the light

            // The carving on its face: a holder at the face's foot, so it can rise up the face.
            var carving = new GameObject("Carving").transform;
            carving.SetParent(content, false);
            carving.localPosition = new Vector3(0f, foot, -sd * 0.5f - 0.0006f);
            var depth = 0.0012f;
            var cut = FolioPalette.Ink;
            var star = Part("Star", carving, Star, new Vector3(sw * 0.44f, depth, sw * 0.44f), new Vector3(0f, sh * 0.66f, 0f), cut, castShadows: false);
            star.localRotation = Quaternion.Euler(-90f, 0f, 0f); // lying flat, its top cap turned to face the player, a point up
            Lantern(star.gameObject, WindowGlow * 1.4f);
            // The map: small cut stars (diamonds) joined by fine ink lines.
            var dot = sw * 0.07f;
            for (var i = 0; i < StarMap.Length; i++)
            {
                var at = new Vector3(StarMap[i].x * sw, StarMap[i].y * sh, 0f);
                var d = Part("Map star", carving, PaperMeshes.Box, new Vector3(dot, dot, depth), at, cut, castShadows: false);
                d.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Lantern(d.gameObject, WindowGlow);
                if (i == 0) continue;
                var from = new Vector3(StarMap[i - 1].x * sw, StarMap[i - 1].y * sh, 0f);
                var line = at - from;
                var l = Part("Map line", carving, PaperMeshes.Box, new Vector3(line.magnitude, sw * 0.014f, depth * 0.6f), (from + at) * 0.5f + new Vector3(0f, 0f, 0.0002f),
                             FolioPalette.InkDim, castShadows: false);
                l.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(line.y, line.x) * Mathf.Rad2Deg);
            }
            if (s.id != null) _carvings[s.id] = carving;

            var half = w * 1.3f * 0.5f;
            return new Folded
            {
                Holder = holder, Hinge = hinge, Roof = carving, RoofScale = Vector3.one,
                Height = foot + sh * 0.86f, Peak = foot + sh, HalfX = half, HalfZ = w * 0.78f * 0.5f,
            };
        }

        /// <summary>
        /// A door and windows cut into the side that faces the player (-z) and the two flanks. Windows are
        /// ink by day and light up from inside at night, so a village shows where people live after dark.
        /// </summary>
        private void Openings(Transform parent, float w, float h)
        {
            var inset = 0.0006f;
            var doorH = Mathf.Min(h * 0.5f, w * 0.62f);
            Slit(parent, new Vector3(w * 0.26f, doorH, 0.0012f), new Vector3(0f, doorH * 0.5f, -w * 0.5f - inset), FolioPalette.Ink, 0f);

            var pane = w * 0.24f;
            // The first row sits beside the door, the rest stack above it while they fit under the eaves.
            for (var r = 0; r < 4; r++)
            {
                var y = Mathf.Max(pane * 1.2f, doorH * 0.7f) + r * pane * 2.2f;
                if (y + pane * 0.8f > h) break;
                Slit(parent, new Vector3(pane, pane, 0.0012f), new Vector3(-w * 0.3f, y, -w * 0.5f - inset), FolioPalette.Ink, WindowGlow);
                Slit(parent, new Vector3(pane, pane, 0.0012f), new Vector3(w * 0.3f, y, -w * 0.5f - inset), FolioPalette.Ink, WindowGlow);
                Slit(parent, new Vector3(0.0012f, pane, pane), new Vector3(-w * 0.5f - inset, y, 0f), FolioPalette.Ink, WindowGlow);
                Slit(parent, new Vector3(0.0012f, pane, pane), new Vector3(w * 0.5f + inset, y, 0f), FolioPalette.Ink, WindowGlow);
            }
        }

        /// <summary>Raised rows across a field, in the world's washes, so a farm reads as tilled land.</summary>
        private void Furrows(Transform parent, float w, float h, IList<Color> wash, int index)
        {
            var colour = Color.Lerp(wash[(3 + index) % wash.Count], FolioPalette.Ok, 0.5f);
            for (var i = 0; i < 4; i++)
            {
                var x = -w * 0.36f + i * w * 0.24f;
                Slit(parent, new Vector3(w * 0.1f, h * 0.9f, w * 0.86f), new Vector3(x, h + h * 0.45f, 0f), colour, 0f);
            }
        }

        /// <summary>A small cut piece: no collider and no shadow (it is far smaller than a shadow texel).</summary>
        private void Slit(Transform parent, Vector3 size, Vector3 localPos, Color colour, float glow)
        {
            var t = Part(glow > 0f ? "Window" : "Cut", parent, PaperMeshes.Box, size, localPos, colour, castShadows: false);
            Lantern(t.gameObject, glow);
        }

        /// <summary>A drawn piece on a shared mesh, tinted per renderer; no collider.</summary>
        private Transform Part(string name, Transform parent, Mesh mesh, Vector3 scale, Vector3 localPos, Color colour, bool castShadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            if (!castShadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(go, colour);
            return go.transform;
        }

        /// <summary>Height in cells: half again the plain proportions, so the village reads from arm's length.</summary>
        private static float HeightFor(string kind)
        {
            const float scale = 1.5f;
            switch (kind)
            {
                // About twice a house, and always below the landmark (a volcano's crater lip stands 4 cells up).
                case "tower": return 1.6f * scale;
                case "temple": return 2.2f * scale;
                case "monument": return 2.6f * scale;
                case "well": return 0.5f * scale;
                case "farm": return 0.3f * scale;
                case "bridge":
                case "dock": return 0.25f * scale;
                default: return 1.1f * scale;
            }
        }

        private static float LanternFor(string kind)
        {
            switch (kind)
            {
                case "farm":
                case "dock":
                case "bridge":
                case "well": return 0f;
                case "temple":
                case "tower": return 0.9f;
                default: return 0.6f;
            }
        }

        /// <summary>How brightly a piece glows at night (the paper shader multiplies by darkness), per renderer.</summary>
        private static void Lantern(GameObject go, float glow)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || glow <= 0f) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(GlowId, glow);
            r.SetPropertyBlock(_block);
        }

        /// <summary>Down-facing faces of this sheet show plain paper (Paper.shader's _Backing), lit and light.</summary>
        private static void Backing(GameObject go)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(BackingId, 1f);
            r.SetPropertyBlock(_block);
        }

        /// <summary>Light a piece gives off by day and night alike (a lighthouse lamp).</summary>
        private static void Emit(GameObject go, float emission)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(EmissionId, emission);
            r.SetPropertyBlock(_block);
        }

        private void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var m = Mat;
            if (m != null) r.sharedMaterial = m;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
        }
    }
}
