using TMPro;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Design;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CoreSpring = Worldsmith.Core.Design.Spring;

namespace Worldsmith.World
{
    /// <summary>
    /// One villager on the island. Follows the simulation's cell with damped motion so steps read as a walk,
    /// bobs a little while moving, stands up like a paper cut-out during creation, and shows what it says
    /// in a small ink caption on a paper slip that always faces the player. The slip hangs above the villager
    /// and to one side (the side away from the middle of the island, as the player sees it, so the paper
    /// hangs out over the shore rather than over the village), tied to the head by a thin ink thread, so
    /// the words never cover the one saying them or the houses around them. Only the newest speaker's caption shows, so a chatty village
    /// never stacks slips over the island.
    /// The figure is a paper doll (PaperDoll) of folded card with real thickness, and it never shows the viewer its
    /// edge (DollFacing): walking across the view it turns three-quarter on toward where it goes, walking away it shows
    /// its back three-quarter on, and when its way swings from one to the other it flips like a paper figure rather
    /// than turning through the edge.
    /// Each role is dressed in its own paper silhouette (VillagerCostume): a hat, an apron, a basket, a tool.
    /// When the giant's look is noticed (Notice), the villager hops, an ink "!" slip pops up over its head;
    /// while watched it stops where it stands and looks up (SetWatched), and neighbours glance up too (Glance).
    /// Villagers are children of the IslandBuilder's transform (not of the lifted island), so they stand on
    /// IslandBuilder.TopY, which follows the island as it rises off the page.
    /// A villager never stands inside a building: the simulation sends walks to a building's door cell, and every
    /// frame the figure (and where it is heading) is also pushed out of every footprint on the island (each
    /// building's walls and roof overhang, the tower's gallery, tree boughs, the landmark's foot), with the
    /// figure's own reach (its hat brim and tools), so a slip in the simulation can never show as a body inside a
    /// house. Villagers never stand inside each other either: several sharing a cell (a door, a meeting place)
    /// each take their own slot in it, and any two that come too close step apart (a watched one holds still and
    /// the other steps aside).
    /// Transforms are written only when they change, so a village standing still costs almost nothing.
    /// </summary>
    public sealed class VillagerView : MonoBehaviour
    {
        public const float SpeechSeconds = 4.5f;

        /// <summary>How much larger than a cell-sized pin the figure is: big enough to read at arm's length.</summary>
        public const float FigureScale = 1.6f;

        // The caption: a 13 mm em on a 12 cm slip, at most two lines; a longer line shrinks (to 9 mm) to fit
        // rather than being cut, and three lines are allowed at the smallest size.
        private const float CaptionSize = 0.13f;
        private const float CaptionMinSize = 0.09f;
        private const float CaptionWidth = 0.12f;
        private const int CaptionLines = 3;
        // Paper round the words on the slip: across, and above and below.
        private const float SlipPadX = 0.006f, SlipPadY = 0.0055f;
        // How far the slip may climb to clear the roofs around the speaker, so a tower doesn't hide the words;
        // no higher, so a slip never stands up like a billboard over the whole village.
        private const float SlipClimb = 0.04f;
        // The slip's lower edge sits this far above the top of the head (hat included) ...
        private const float SlipLift = 0.012f;
        // ... and its near edge this far to the side of the villager's middle, so it never covers the head.
        private const float SlipAside = 0.008f;
        // Hung low beside the shoulders, its near edge clears the body by this much more.
        private const float SlipLowAside = 0.006f;
        // Over the rainbow's arc it may climb this much above its usual place, no more (a long thread looks lost).
        private const float SlipOverClimb = 0.08f;
        // How often a slip that shows checks again where it should hang, seconds.
        private const float SpotEvery = 0.25f;
        // A slip unrolls from its thread over SlipRoll.OpenSeconds (six frames) when a line is said, and rolls back to it
        // over SlipRoll.CloseSeconds when the line is done. Its words roll with the paper (squeezed across with it only as
        // far as letters still read, and gone before it is half rolled), so a slip is never seen as an empty card (SlipRoll).
        // A target a fingertip (or an eye) can find: 4 x 5 x 4 cm, whatever the figure's own size.
        private static readonly Vector3 HitSize = new Vector3(0.04f, 0.05f, 0.04f);
        // The hop when the giant is noticed: in the air, then a short squash on landing.
        private const float HopAir = 0.3f, HopLand = 0.12f;
        // The "!" slip: a short paper tab with an ink mark, held up for a moment.
        private const float ExclaimSeconds = 1.2f;
        // The body's half width in figure units (PaperMeshes.Figure is 0.9 wide at the feet).
        private const float BodyHalfWidth = 0.45f;
        // How far the dressed figure reaches from its middle in figure units: a straw brim is 1.4 wide, tools stick out.
        private const float BodyReach = 0.56f;
        // Two villagers' middles stay at least this far apart, in figure units: wider than a straw brim (1.4), so
        // hats never pass through each other and every head shows, even five at the well.
        private const float Apart = 1.7f;
        // KeepApart's passes per frame: one pass can't untangle a heap of several in one cell, three settle it.
        private const int ApartPasses = 3;
        // How far a figure leans back to look up at the giant, and how far with a wall right behind it.
        private const float LookUpLean = 22f, LookUpLeanByWall = 8f;

        /// <summary>Every villager on show, in the order they were made (the order that ranks them in a shared cell).</summary>
        private static readonly System.Collections.Generic.List<VillagerView> All = new System.Collections.Generic.List<VillagerView>();

        /// <summary>The villager whose words are showing; a new speaker hides the one before.</summary>
        private static VillagerView _speaker;

        public VillagerState State { get; private set; }
        /// <summary>The paper silhouette this villager wears for its role.</summary>
        public Costume Costume { get; private set; }
        private IslandBuilder _island;
        private System.Collections.Generic.IList<StructurePlan> _structures; // the world's buildings, whose roofs a speech slip clears
        private Transform _body;
        private TextMeshPro _caption;
        private Transform _slip;
        private Renderer _slipRenderer;      // the slip's paper: solid while whole, its see-through twin while it fades (SlipRoll.Paper)
        private Material _slipSolid, _slipFading;
        private float _paperSet = 1f;
        private MaterialPropertyBlock _paperBlock;
        private Transform _thread;
        private Vector3 _slipSize;
        private float _slipBottom;     // the slip's lower edge, in the caption's space
        private float _slipCentreX;    // the middle of the slip across, in the caption's space
        // Where the slip hangs (SlipSide.Place): the side (+1: to the player's right of the villager, -1: to the left),
        // and above the head, low beside the shoulders, or climbed over the rainbow's arc. Checked again every
        // SpotEvery seconds while it shows, so a rainbow that rises (or a speaker who walks) never ends up behind it.
        private SlipSide.Spot _spot = new SlipSide.Spot(1f, SlipSide.Hang.Above);
        private float _spotCheckAt;
        private float _slipRise = SlipLift;   // the slip's lower edge above the top of the head, metres (below it when low)
        private float _slipNearEdge = SlipAside; // the slip's near edge from the villager's middle, metres
        // When the world hides every spot (SlipSide.PullToward), the slip is drawn in toward the eye by this share of its
        // distance, scaled alike so it looks the same: what it is drawn to now (eased) and what it is heading for.
        private float _pull = 1f, _pullTarget = 1f;
        private bool _pullSnap = true;
        private bool _captionShown = true;
        private float _bob;
        private float _stand; // flat in the ink until the creation stands them up (SetStandUp)
        private float _speechUntil;
        private float _waveUntil;
        private float _glanceUntil;
        private float _figure;         // the figure's half height (its scale), metres
        private float _top;            // the dressed figure's top above the feet, metres (hat included)
        private Transform _umbrella;   // a folded paper umbrella, opened over the head in a shower (BuildUmbrella)
        /// <summary>How far this villager's umbrella is open, 0 folded away to 1 open.</summary>
        public float UmbrellaOpen => _umbrellaOpen;
        private float _umbrellaOpen;   // 0 folded away, 1 open
        private float _umbrellaSet = -1f;
        // A suggestion in the PICO Discord (Dec 19): when it rains, villagers put up little paper umbrellas.
        private const float UmbrellaSeconds = 0.35f;   // to open or fold
        private const float UmbrellaRadius = 1.05f;    // the canopy's half width, in figure units
        private const float UmbrellaLift = 0.18f;      // the canopy's rim over the dressed top, in figure units
        private const float UmbrellaAside = 0.42f;     // the handle's side offset toward the free hand, in figure units
        private OutlineShell _outline;
        private float _hop = -1f;      // seconds into a hop, or < 0 when not hopping
        private Transform _exclaim;
        private TextMeshPro _exclaimText;
        private CoreSpring _exclaimPop;
        private float _exclaimUntil;
        private float _exclaimSet = -1f;

        // Last values written, so unchanged transforms are left alone.
        private Vector3 _bodyPosSet = new Vector3(float.NaN, 0f, 0f);
        private float _bodyLeanSet = float.NaN;
        private float _bodySquashSet = float.NaN;
        private float _standSet = float.NaN;
        private float _alphaSet = -1f;
        private SlipRoll.Shape _roll = SlipRoll.At(1f); // how far the slip is unrolled (SlipRoll), applied in PlaceSpeech
        private float _slipClear;      // extra lift that takes the slip over the roofs beside the speaker, metres

        /// <param name="structures">The world's buildings (the list itself, so ones added later count too); a speech
        /// slip climbs over their roofs. The figure itself keeps out of IslandBuilder.Footprints.</param>
        public static VillagerView Create(VillagerState state, IslandBuilder island, Color colour,
                                          System.Collections.Generic.IList<StructurePlan> structures = null)
        {
            var root = new GameObject($"Villager {state.Plan.name}");
            root.transform.SetParent(island.transform, false);
            var view = root.AddComponent<VillagerView>();
            view.State = state;
            view._island = island;
            view._structures = structures;

            var target = root.AddComponent<HandTargetable>();
            target.kind = TargetKind.Villager;
            target.id = state.Plan.id;
            target.displayName = state.Plan.name;

            // A stand-up paper doll (2 units tall, centred), not a capsule or a pin: a tunic in the villager's own
            // colour, a separate round head, two arms that swing as they walk and two legs, every piece rimmed in ink.
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            float s = island.CellSize * 0.45f * FigureScale;
            view._figure = s;
            body.transform.localScale = new Vector3(s, s, s * PaperDoll.Depth);
            body.transform.localPosition = new Vector3(0f, s, 0f);
            var paper = island.paperMaterial != null ? island.paperMaterial : FolioMaterials.Paper;
            view._body = body.transform;

            // The role's silhouette: a hat, an apron, a basket or a tool, in the figure's own units.
            view.Costume = Costumes.For(state.Plan.role);
            view.BuildDoll(paper, colour, PaperDoll.SkinFor(state.Plan.id ?? state.Plan.name));
            var dressedTop = VillagerCostume.Dress(body.transform, view.Costume, paper, colour);
            view._top = s * (1f + dressedTop);
            PaperDoll.InkCostume(body.transform);
            view.BuildUmbrella(root.transform, paper, colour);

            // Generous: fingertips and eyes are not precise. The box is on the root, so it never squashes
            // with a hop; it stands from the feet up.
            var hit = root.AddComponent<BoxCollider>();
            hit.size = HitSize;
            hit.center = new Vector3(0f, HitSize.y * 0.5f, 0f);

            var caption = new GameObject("Caption").AddComponent<TextMeshPro>();
            caption.transform.SetParent(root.transform, false);
            caption.transform.localPosition = new Vector3(0f, view._top + SlipLift, 0f);
            caption.fontSize = CaptionSize;
            caption.alignment = TextAlignmentOptions.Bottom;
            caption.color = FolioPalette.Ink;
            // Up to three lines; the box is tall enough for them at the smallest size, so nothing is cut.
            caption.rectTransform.sizeDelta = new Vector2(CaptionWidth, CaptionSize * 0.135f * CaptionLines);
            // Pivot on the lower edge: the slip turns to the player about where its thread is tied.
            caption.rectTransform.pivot = new Vector2(0.5f, 0f);
            caption.textWrappingMode = TextWrappingModes.Normal;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.maxVisibleLines = CaptionLines;
            caption.text = "";
            caption.Voice();
            caption.FitInside(CaptionMinSize / CaptionSize);
            view._caption = caption;

            // Words sit on paper, never on nothing: a thin paper slip behind the caption, sized to the text.
            var slip = new GameObject("Slip");
            slip.transform.SetParent(caption.transform, false);
            slip.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var slipRenderer = slip.AddComponent<MeshRenderer>();
            slipRenderer.sharedMaterial = paper;
            slipRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var slipBlock = new MaterialPropertyBlock();
            slipBlock.SetColor("_BaseColor", FolioPalette.Paper);
            slipRenderer.SetPropertyBlock(slipBlock);
            view._slip = slip.transform;
            // Drawn after the rain and every other see-through thing, so no drop, ash or wash is ever drawn over the paper
            // or its words (round 12's film striped two slips with rain for 4 s); solid paper in front still hides it.
            FolioMaterials.AboveWeather(slipRenderer, caption);
            view._slipRenderer = slipRenderer;
            view._slipSolid = slipRenderer.sharedMaterial;
            view._slipFading = FolioMaterials.FadingWordsPaper(slipRenderer.sharedMaterial);

            // The slip is tied to the top of the head by a 1 mm ink thread.
            var thread = new GameObject("Thread");
            thread.transform.SetParent(root.transform, false);
            thread.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var threadRenderer = thread.AddComponent<MeshRenderer>();
            threadRenderer.sharedMaterial = paper;
            threadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var threadBlock = new MaterialPropertyBlock();
            threadBlock.SetColor("_BaseColor", FolioPalette.InkDim);
            threadRenderer.SetPropertyBlock(threadBlock);
            view._thread = thread.transform;
            view.ShowCaption(false);

            // Built only if someone asks for the hover outline (see SetOutline).
            view._outline = root.AddComponent<OutlineShell>();

            root.transform.localPosition = island.CellToLocal(state.Cell) + Vector3.up * island.TopY;
            // Born lying flat and hidden: a doll made while the island is still ink must not stand on the blank page
            // for the frame before its first Update (the creation stands it up with the timeline, SetStandUp).
            view.ApplyStand();
            return view;
        }

        // ---- the paper doll ----------------------------------------------------------------------
        // The doll itself (tunic, head, arms and legs, all folded card with an ink line) is PaperDoll's, shared with the
        // porter and the settlers at an outpost.

        private Transform _armL, _armR, _legL, _legR;
        private int _holding;            // which arm holds the role's tool still: +1 right, -1 left, 0 neither
        private Quaternion _holdPose;    // the holding arm's fixed pose
        private float _limbSet = float.NaN;
        private bool _bodyShown = true;

        /// <summary>
        /// Builds the doll under the body (PaperDoll) and puts the arm that holds the role's tool on it, where it stays
        /// and never swings. Costume pieces go on afterwards.
        /// </summary>
        private void BuildDoll(Material paper, Color colour, Color skin)
        {
            var parts = PaperDoll.Build(_body, paper, colour, skin);
            _armL = parts.ArmL;
            _armR = parts.ArmR;
            _legL = parts.LegL;
            _legR = parts.LegR;

            // An arm with a tool in its hand reaches for the grip and stays there.
            if (Grip(Costume, out var grip))
            {
                _holding = grip.x >= 0f ? 1 : -1;
                var arm = _holding > 0 ? _armR : _armL;
                var d = (Vector2)(grip - arm.localPosition);
                var angle = Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg; // 0: hanging straight down
                _holdPose = Quaternion.Euler(0f, 0f, angle);
                arm.localRotation = _holdPose;
                // The arm is as long as the reach to the grip, within reason, so the hand lands on the tool.
                var reach = Mathf.Clamp(d.magnitude, PaperDoll.ArmLength * 0.6f, PaperDoll.ArmLength * 1.35f);
                var k = reach / PaperDoll.ArmLength;
                if (arm.childCount > 0) arm.GetChild(0).localScale = new Vector3(1f, k, 1f);
            }
        }

        /// <summary>
        /// Where the hand holding the role's tool goes (figure units), from VillagerCostume's pieces. False when the
        /// role carries nothing in hand, and both arms swing.
        /// </summary>
        private static bool Grip(Costume costume, out Vector3 grip)
        {
            switch (costume)
            {
                case Costume.Fisher: grip = new Vector3(0.6f, -0.08f, 0f); return true;   // the rod
                case Costume.Smith: grip = new Vector3(-0.53f, -0.32f, 0f); return true;  // the hammer's handle
                case Costume.Farmer: grip = new Vector3(0.56f, -0.24f, 0f); return true;  // the basket's handle
                case Costume.Lookout: grip = new Vector3(0.36f, 0.6f, 0f); return true;   // the spyglass, at the eye
                case Costume.Lantern: grip = new Vector3(0.5f, 0.1f, 0f); return true;    // the pole
                case Costume.Bell: grip = new Vector3(0.6f, 0.12f, 0f); return true;      // the bell's handle
                case Costume.Crook: grip = new Vector3(-0.5f, 0f, 0f); return true;       // the crook
                case Costume.Builder: grip = new Vector3(0.52f, 0.36f, 0f); return true;  // the plank on the shoulder
                default: grip = Vector3.zero; return false;
            }
        }

        /// <summary>
        /// Swings the arms and legs with the walk (phase is the walk's bob), opposite to each other; the holding arm
        /// stays on its tool. A wave lifts the free right arm over the head. Written only when it changes.
        /// </summary>
        private void PoseLimbs(float phase, float stride, float wave)
        {
            var key = phase * 1000f + stride * 10f + wave;
            if (key == _limbSet) return;
            _limbSet = key;
            PaperDoll.Walk(_holding != -1 ? _armL : null, _holding != 1 ? _armR : null, _legL, _legR, phase, stride);
            // A wave: the free right arm swings up beside the head and back and forth there.
            if (_armR != null && _holding != 1 && wave > 0f)
                _armR.localRotation = Quaternion.Slerp(_armR.localRotation, Quaternion.Euler(0f, 0f, 150f + 15f * Mathf.Sin(Time.time * 14f)), wave);
        }

        /// <summary>
        /// A small paper umbrella, folded away until a shower falls over this villager (WeatherView.Shelters): an
        /// eight-panel canopy in the villager's own colour, faded toward the page, on a thin handle beside the head,
        /// on the side of the free hand. It opens and folds over UmbrellaSeconds.
        /// </summary>
        private void BuildUmbrella(Transform root, Material paper, Color colour)
        {
            var s = _figure;
            // Held in the figure's own units, as the costume is: the ink line (PaperDoll.InkLine) is measured in them.
            // Round 22's film built it in metres, so its ink rim grew to twenty times the canopy, a black paper cone
            // taller than the lighthouse over the villagers and the slip.
            var holder = new GameObject("Umbrella").transform;
            holder.SetParent(root, false);
            var side = _holding > 0 ? -1f : 1f;
            holder.localPosition = new Vector3(side * UmbrellaAside * s, _top + UmbrellaLift * s, 0f);
            holder.localRotation = Quaternion.Euler(0f, 0f, -side * 8f);
            holder.localScale = Vector3.one * s;
            var opener = new GameObject("Opener").transform;
            opener.SetParent(holder, false);
            var canopy = Color.Lerp(colour, FolioPalette.Paper, 0.3f);
            var top = PaperDoll.Piece(opener, "Canopy", PaperMeshes.Umbrella, Vector3.zero, new Vector3(UmbrellaRadius, 0.32f, UmbrellaRadius), canopy, paper);
            PaperDoll.InkRim(top);
            const float handle = 1.05f;
            PaperDoll.Piece(opener, "Handle", PaperMeshes.Box, new Vector3(0f, -handle * 0.5f + 0.06f, 0f),
                            new Vector3(0.05f, handle, 0.05f), FolioPalette.InkDim, paper);
            opener.gameObject.SetActive(false);
            _umbrella = opener;
        }

        /// <summary>Opens the umbrella while a shower falls here and the figure stands, folds it after; written only when it changes.</summary>
        private void UpdateUmbrella(float dt)
        {
            if (_umbrella == null) return;
            var weather = WeatherView.Current;
            var want = _bodyShown && weather != null && weather.Shelters(transform.position) ? 1f : 0f;
            _umbrellaOpen = Mathf.MoveTowards(_umbrellaOpen, want, dt / UmbrellaSeconds);
            if (Mathf.Abs(_umbrellaOpen - _umbrellaSet) < 1e-4f) return;
            _umbrellaSet = _umbrellaOpen;
            var shown = _umbrellaOpen > 0.001f;
            if (_umbrella.gameObject.activeSelf != shown) _umbrella.gameObject.SetActive(shown);
            if (!shown) return;
            // Opens like a paper parasol: the canopy spreads out from a closed bud, with a little overshoot.
            var k = _umbrellaOpen;
            var u = k - 1f;
            var spread = Mathf.Max(0.12f, 1f + 2.2f * u * u * u + 1.2f * u * u);
            _umbrella.localScale = new Vector3(spread, Mathf.Lerp(0.6f, 1f, k), spread);
        }

        /// <summary>
        /// Which side of a point the island's middle lies, as the viewer sees it: +1 for the viewer's right, -1 for
        /// the left. A speech slip hangs on the other side (SpeechSideFor), out over the shore.
        /// </summary>
        public static float SideToward(Vector3 from, Vector3 islandCentre, Transform viewer)
        {
            if (viewer == null) return 1f;
            return Vector3.Dot(islandCentre - from, viewer.right) >= 0f ? 1f : -1f;
        }

        /// <summary>The side a speech slip hangs on: away from the island's middle, so it covers shore, not village.</summary>
        public static float SpeechSideFor(Vector3 from, Vector3 islandCentre, Transform viewer) => -SideToward(from, islandCentre, viewer);

        /// <summary>
        /// Where this villager's slip hangs now: away from the island's middle, above the head, unless that covers the
        /// rainbow's arc while it shows, the island's landmark (while the rainbow shows, or when the line names it) or a
        /// building the line names, when it takes the spot of the six that covers least (SlipSide.Place). Measured as
        /// angles across and up the viewer's view, so a near slip and a far rainbow compare as the viewer sees them.
        /// Also works out how high and how far aside that spot puts the slip, in metres, for PlaceSpeech.
        /// </summary>
        /// <param name="hold">Keep the slip at <paramref name="current"/> (where it hangs now, how high and how far aside),
        /// only working out how far it must be drawn in toward the eye there: for a slip whose words are whole, which never
        /// moves (see UpdateSlip).</param>
        private SlipSide.Spot SpotFor(Camera cam, SlipSide.Spot? current, bool hold = false)
        {
            hold = hold && current.HasValue;
            var heldRise = _slipRise;
            var heldEdge = _slipNearEdge;
            var usual = SpeechSideFor(transform.position, _island != null ? _island.transform.position : transform.position, cam != null ? cam.transform : null);
            var above = new SlipSide.Spot(usual, SlipSide.Hang.Above);
            _slipRise = SlipLift + _slipClear;
            _slipNearEdge = SlipAside;
            _pullTarget = 1f;
            if (cam == null)
            {
                if (!hold) return above;
                _slipRise = heldRise;
                _slipNearEdge = heldEdge;
                return current.Value;
            }
            var eye = cam.transform.position;
            var forward = cam.transform.forward;
            var right = cam.transform.right;
            var viewUp = cam.transform.up;
            var head = HeadTop;
            var near = Mathf.Max(0.05f, Vector3.Dot(head - eye, forward));
            // A metre up the villager's up is this much of a metre up the view (the camera looks down on the table).
            var upScale = Mathf.Max(0.3f, Vector3.Dot(transform.up, viewUp));
            // Hung low, the slip's near edge clears the speaker's whole figure as the eye sees it (a hat brim, a tool),
            // not just its feet.
            var lowAside = Mathf.Max(FootRadius, BodyAcross(right)) + SlipLowAside;
            // The slip stands up the view (it turns to the camera's up), so its height in the view is its own.
            var slip = new SlipSide.Slip(_slipSize.x / near, _slipSize.y / near, (SlipLift + _slipClear) * upScale / near,
                                         SlipAside / near, lowAside / near, SlipOverClimb * upScale / near);

            SlipSide.Arc? arc = null;
            var rainbow = RainbowView.Latest;
            var showing = rainbow != null && rainbow.Showing;
            if (showing)
            {
                var far = Vector3.Dot(rainbow.Foot - eye, forward);
                if (far > 0.05f)
                {
                    var outer = rainbow.OuterRadius / far;
                    arc = new SlipSide.Arc(Across(rainbow.Foot, eye, forward, right), Rise(rainbow.Foot, eye, forward, viewUp),
                                           outer, outer * (1f - RainbowFeet.BandsShare));
                }
            }
            KeepClear.Clear();
            var words = _caption != null ? _caption.text : null;
            if (_island != null && (showing || NamesLandmark(words)) && _island.LandmarkBox(out var landmark))
                AddKeepClear(landmark, _island.transform, eye, forward, right, viewUp);
            if (_island != null && _structures != null && !string.IsNullOrEmpty(words))
                for (var i = 0; i < _structures.Count; i++)
                {
                    var plan = _structures[i];
                    if (plan == null || string.IsNullOrEmpty(plan.name) || words.IndexOf(plan.name, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var t = _island.FindStructure(plan.id);
                    if (t == null) continue;
                    t.GetComponentsInChildren(false, RoofRenderers);
                    var has = false;
                    var b = default(Bounds);
                    for (var k = 0; k < RoofRenderers.Count; k++)
                    {
                        var r = RoofRenderers[k];
                        if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                        if (has) b.Encapsulate(r.bounds); else { b = r.bounds; has = true; }
                    }
                    RoofRenderers.Clear();
                    if (has) AddKeepClear(b, null, eye, forward, right, viewUp);
                }

            var headX = Across(head, eye, forward, right);
            var headY = Rise(head, eye, forward, viewUp);
            // The volcano's smoke as it will be over the line's life (BiomeDressing.PlumeBox), not only the puffs up now:
            // round 12's faith answer went up where no puff was yet, and leapt 40% of the frame when one rose into it.
            var biome = _island != null ? _island.Biome : null;
            _plumeOn = biome != null && biome.PlumeBox(out _plume);
            _plumeSpace = _plumeOn ? biome.transform : null;
            // What the world hides of each spot's slip: sight lines from the eye to a grid over the slip.
            MeasureHidden(headX, headY, slip, arc, near, eye, forward, right, viewUp);
            _plumeOn = false;
            _plumeSpace = null;
            if (hold)
            {
                // A whole slip keeps its place; only how far it is drawn in toward the eye (which never moves it in the
                // view) follows what now stands in front of it.
                _slipRise = heldRise;
                _slipNearEdge = heldEdge;
                var kept = SpotIndex(current.Value);
                _pullTarget = Hidden[kept] > SlipSide.PullFrom ? SlipSide.PullToward(1f, Nearest[kept], SlipPullMargin / near) : 1f;
                return current.Value;
            }
            var spot = SlipSide.Place(usual, headX, headY, slip, arc, KeepClear, current, _hiddenOf);
            var rect = SlipSide.Rect(spot, headX, headY, slip, arc);
            var rise = (rect.Y0 - headY) * near / upScale;
            if (!float.IsNaN(rise) && !float.IsInfinity(rise))
            {
                _slipRise = Mathf.Clamp(rise, -_slipSize.y / upScale - 0.01f, SlipLift + SlipClimb + SlipOverClimb);
                _slipNearEdge = spot.Low ? lowAside : SlipAside;
            }
            else spot = current ?? above;
            // Hidden wherever it hangs: drawn in along the eye's line until it stands in front of what hid it.
            var at = SpotIndex(spot);
            _pullTarget = Hidden[at] > SlipSide.PullFrom ? SlipSide.PullToward(1f, Nearest[at], SlipPullMargin / near) : 1f;
            return spot;
        }

        // A slip drawn toward the eye stands this far in front of what hid it, metres.
        private const float SlipPullMargin = 0.012f;

        // What the world hides of each of the six spots (0 to 1), and the nearest thing that hid it, as a share of the
        // distance to the slip; filled by MeasureHidden, read by SlipSide.Place through _hiddenOf.
        private static readonly float[] Hidden = new float[8];
        private static readonly float[] Nearest = new float[8];
        private static readonly System.Func<SlipSide.Spot, float> _hiddenOf = s => Hidden[SpotIndex(s)];
        private static readonly RaycastHit[] SightHits = new RaycastHit[16];
        private static readonly SlipSide.Hang[] AllHangs = { SlipSide.Hang.Above, SlipSide.Hang.Low, SlipSide.Hang.Over };

        private static int SpotIndex(SlipSide.Spot s) => Mathf.Clamp(s.GetHashCode(), 0, Hidden.Length - 1);

        /// <summary>
        /// For each spot a slip may take, the share of a grid of sight lines from the eye to the slip's rectangle (at the
        /// head's depth) that something stands across: a building, the landmark, anything with a collider, but never the
        /// speaker itself, a villager (their hit boxes are larger than they are), the ground's hit box (it spans the
        /// island's height), the book or a card. Also the nearest such thing, as a share of the way to the slip.
        /// </summary>
        private void MeasureHidden(float headX, float headY, SlipSide.Slip slip, SlipSide.Arc? arc, float near,
                                   Vector3 eye, Vector3 forward, Vector3 right, Vector3 viewUp)
        {
            for (var i = 0; i < Hidden.Length; i++) { Hidden[i] = 0f; Nearest[i] = 1f; }
            GestureInput.SyncPhysicsOnce();
            foreach (var hang in AllHangs)
                for (var sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    var spot = new SlipSide.Spot(sideIndex == 0 ? 1f : -1f, hang);
                    if (hang == SlipSide.Hang.Over && !(arc.HasValue && arc.Value.Valid)) continue;
                    var rect = SlipSide.Rect(spot, headX, headY, slip, arc);
                    if (!rect.Valid) continue;
                    var blocked = 0;
                    var nearest = 1f;
                    // Round 19: seven sight lines across (SlipSide.GridAcross), not three, and any of them blocked counts
                    // for at least SlipSide.HiddenLeast, so the slip moves (or is drawn in) off a narrow peak in its words.
                    for (var gi = 0; gi < SlipSide.GridAcross; gi++)
                        for (var gj = 0; gj < SlipSide.GridSteps; gj++)
                        {
                            SlipSide.GridPoint(rect, gi, gj, SlipSide.GridAcross, SlipSide.GridSteps, out var x, out var y);
                            var p = eye + forward * near + right * (near * Mathf.Tan(x)) + viewUp * (near * Mathf.Tan(y));
                            var hit = SightBlocked(eye, p);
                            if (hit < 1f) { blocked++; nearest = Mathf.Min(nearest, hit); }
                        }
                    var at = SpotIndex(spot);
                    Hidden[at] = SlipSide.HiddenWeight(blocked, SlipSide.GridAcross * SlipSide.GridSteps);
                    Nearest[at] = nearest;
                }
        }

        /// <summary>The share of the way from the eye to <paramref name="to"/> at which the first thing that hides it stands, or 1 when nothing does.</summary>
        private float SightBlocked(Vector3 eye, Vector3 to)
        {
            var d = to - eye;
            var length = d.magnitude;
            if (!(length > 0.01f)) return 1f;
            var n = Physics.RaycastNonAlloc(eye, d / length, SightHits, length - 0.003f, ~0, QueryTriggerInteraction.Ignore);
            var best = 1f;
            for (var i = 0; i < n; i++)
            {
                var c = SightHits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<VillagerView>() != null) continue;
                var t = c.GetComponentInParent<HandTargetable>();
                if (t != null && t.kind != TargetKind.Structure) continue;
                best = Mathf.Min(best, Mathf.Clamp01(SightHits[i].distance / length));
            }
            // The room the volcano's smoke can take while the line is up stands in the way like a puff already there.
            if (_plumeOn && _plumeSpace != null)
            {
                var from = _plumeSpace.InverseTransformPoint(eye);
                var along = _plumeSpace.InverseTransformPoint(to) - from;
                var reach = along.magnitude;
                if (reach > 1e-6f && !_plume.Contains(from) && _plume.IntersectRay(new Ray(from, along / reach), out var enter) && enter < reach - 0.003f)
                    best = Mathf.Min(best, Mathf.Clamp01(enter / reach));
            }
            return best;
        }

        // The smoke's room (BiomeDressing.PlumeBox), in _plumeSpace's space, while SpotFor measures what hides a slip.
        private static bool _plumeOn;
        private static Bounds _plume;
        private static Transform _plumeSpace;

        private static readonly System.Collections.Generic.List<Renderer> BodyRenderers = new System.Collections.Generic.List<Renderer>();

        /// <summary>How far the dressed figure reaches across the view (along <paramref name="right"/>) from its middle, metres.</summary>
        private float BodyAcross(Vector3 right)
        {
            if (_body == null) return 0f;
            _body.GetComponentsInChildren(false, BodyRenderers);
            var reach = 0f;
            var me = transform.position;
            for (var i = 0; i < BodyRenderers.Count; i++)
            {
                var r = BodyRenderers[i];
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                var b = r.bounds;
                var e = Mathf.Abs(b.extents.x * right.x) + Mathf.Abs(b.extents.y * right.y) + Mathf.Abs(b.extents.z * right.z);
                reach = Mathf.Max(reach, Mathf.Abs(Vector3.Dot(b.center - me, right)) + e);
            }
            BodyRenderers.Clear();
            return float.IsNaN(reach) || float.IsInfinity(reach) ? 0f : Mathf.Min(reach, _figure * 2f);
        }

        /// <summary>
        /// A camera that stands in for the eyes the speech slips are read with, when that is not the player's head
        /// (Camera.main): a recording made from the head's position but framed its own way. Null in the app. The slips'
        /// spots are measured as angles across and up this view (SpotFor), so a stand-in that looks elsewhere than the
        /// frame would place them against a rainbow and a landmark nobody sees.
        /// </summary>
        public static Camera SlipCamera;

        private static Camera SlipView => SlipCamera != null ? SlipCamera : Camera.main;

        /// <summary>
        /// The view the slips are read in has jumped (a cut, in a recording): every slip on show picks its spot afresh on
        /// its next frame, as if it had just gone up, rather than holding the spot it had for the old view a while longer.
        /// </summary>
        public static void PlaceSlipsAgain()
        {
            for (var i = 0; i < All.Count; i++)
            {
                var v = All[i];
                if (v == null) continue;
                v._spotCheckAt = 0f;
                v._spotAfresh = true;
                v._pullSnap = true;
            }
        }

        private bool _spotAfresh;

        /// <summary>
        /// Places this villager's slip for the view it is read in (SlipView) at once, as a cut would on its next frame: its
        /// spot picked afresh and drawn in toward the eye at once. For a recording that frames a shot round the slip
        /// before the frame runs, so it measures the slip where it will hang, not where it hung for the last shot's view.
        /// </summary>
        public void PlaceSlipNow()
        {
            var cam = SlipView;
            if (!Speaking || cam == null) return;
            _spot = SpotFor(cam, null);
            _pull = _pullTarget;
            PlaceSpeech(cam);
        }

        private static readonly System.Collections.Generic.List<SlipSide.Box> KeepClear = new System.Collections.Generic.List<SlipSide.Box>();
        private static readonly Vector3[] Corners = new Vector3[8];

        /// <summary>
        /// Adds a box (in <paramref name="space"/>'s space, or world space when null) to KeepClear as the rectangle it
        /// takes in the view; left out when any corner is behind the viewer.
        /// </summary>
        private static void AddKeepClear(Bounds b, Transform space, Vector3 eye, Vector3 forward, Vector3 right, Vector3 viewUp)
        {
            var min = b.min;
            var max = b.max;
            for (var i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                Corners[i] = space != null ? space.TransformPoint(p) : p;
            }
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            for (var i = 0; i < 8; i++)
            {
                if (Vector3.Dot(Corners[i] - eye, forward) < 0.02f) return;
                var x = Across(Corners[i], eye, forward, right);
                var y = Rise(Corners[i], eye, forward, viewUp);
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x);
                y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
            }
            var box = new SlipSide.Box(x0, y0, x1, y1);
            if (box.Valid && box.Area > 0f) KeepClear.Add(box);
        }

        private static readonly string[] LandmarkWords = { "volcano", "peak", "mountain", "crystal", "summit", "crater" };

        /// <summary>True when the words name the island's landmark.</summary>
        private static bool NamesLandmark(string words)
        {
            if (string.IsNullOrEmpty(words)) return false;
            for (var i = 0; i < LandmarkWords.Length; i++)
                if (words.IndexOf(LandmarkWords[i], System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>How far up the view a point lies, in radians above the view's middle.</summary>
        private static float Rise(Vector3 p, Vector3 eye, Vector3 forward, Vector3 up)
        {
            var d = p - eye;
            return Mathf.Atan2(Vector3.Dot(d, up), Mathf.Max(1e-4f, Vector3.Dot(d, forward)));
        }

        /// <summary>How far across the view a point lies, in radians right of the view's middle.</summary>
        private static float Across(Vector3 p, Vector3 eye, Vector3 forward, Vector3 right)
        {
            var d = p - eye;
            return Mathf.Atan2(Vector3.Dot(d, right), Mathf.Max(1e-4f, Vector3.Dot(d, forward)));
        }

        /// <summary>The top of the head (hat included) in world space: where threads are tied.</summary>
        public Vector3 HeadTop => transform.position + transform.up * (_top * Mathf.Max(0.001f, _stand));

        /// <summary>Half the figure's width at its feet, metres: what a ring on the ground around it should clear.</summary>
        public float FootRadius => _figure * BodyHalfWidth;

        /// <summary>True while a caption is on show.</summary>
        public bool Speaking => _captionShown && _caption != null;

        /// <summary>Whether its slip is mid-roll, opening or closing: neither whole nor gone (SlipRoll.Shape.Rolling).</summary>
        public bool SlipRolling => Speaking && _roll.Rolling;

        /// <summary>Every villager on show (the ghost hand keeps off their speech slips).</summary>
        public static System.Collections.Generic.IReadOnlyList<VillagerView> Live => All;

        /// <summary>Seconds since this villager's words went up (large when nothing is being said).</summary>
        public float SpeakingFor => Speaking ? Time.time - _speechStarted : float.MaxValue;

        /// <summary>
        /// The four corners of the speech slip's paper in world space, while words are showing: where the paper stands
        /// whole, also while it unrolls or rolls up (SlipRoll), so a shot framed round it holds still through its roll.
        /// </summary>
        public bool TrySlipCorners(Vector3[] corners)
        {
            if (!Speaking || _slip == null || corners == null || corners.Length < 4) return false;
            WholeCorners(corners);
            return true;
        }

        /// <summary>How far the slip is unrolled: 1 once its words are whole (six frames after they are said), 0 when gone.</summary>
        public float SlipOpen => Speaking ? Mathf.Min(_roll.Across, _roll.Words) : 0f;

        // The slip's pose when whole (PlaceSpeech): the caption's place, turn and scale before the roll squeezes it.
        private Vector3 _wholeAt;
        private Quaternion _wholeRot = Quaternion.identity;
        private float _wholeK = 1f;

        private void WholeCorners(Vector3[] corners)
        {
            var c = _slip.localPosition;
            for (var i = 0; i < 4; i++)
            {
                var x = i == 1 || i == 2 ? 0.5f : -0.5f;
                var y = i >= 2 ? 0.5f : -0.5f;
                var local = new Vector3(c.x + x * _slipSize.x, c.y + y * _slipSize.y, c.z);
                corners[i] = _wholeAt + _wholeRot * (local * _wholeK);
            }
        }

        private float _speechStarted;

        /// <summary>The middle of the speech slip in world space (or the head, when nothing is being said).</summary>
        public Vector3 SpeechCentre => Speaking && _slip != null ? _wholeAt + _wholeRot * (_slip.localPosition * _wholeK) : HeadTop;

        /// <summary>0 = flat on the page, 1 = standing. Driven by the creation sequence.</summary>
        public void SetStandUp(float k)
        {
            _stand = Mathf.Clamp01(k);
            ApplyStand();
        }

        /// <summary>
        /// Writes the stand-up height and shows or hides the doll at once, not at the next Update, so a villager made
        /// or laid flat this frame is never drawn standing. Still lying flat in the ink, nothing shows (a flattened hat
        /// or rod reads as a stray speck on the page), and nobody shows before the island itself has begun to rise.
        /// </summary>
        private void ApplyStand()
        {
            var stand = Mathf.Max(0.001f, _stand);
            if (stand != _standSet) { transform.localScale = new Vector3(1f, stand, 1f); _standSet = stand; }
            var bodyShown = _stand > 0.03f && (_island == null || _island.Lift > 0f);
            if (_body != null && bodyShown != _bodyShown) { _body.gameObject.SetActive(bodyShown); _bodyShown = bodyShown; }
            if (!bodyShown && _caption != null) ShowCaption(false);
        }

        /// <summary>A vermilion outline around the figure while true (e.g. while the pointer rests on it).</summary>
        public void SetOutline(bool on)
        {
            if (_outline != null) _outline.SetOutline(on);
        }

        public void Speak(string words)
        {
            if (string.IsNullOrWhiteSpace(words) || _caption == null) return;
            // One voice at a time: the newest speaker's slip replaces the last one's.
            if (_speaker != null && _speaker != this) _speaker.HideSpeech();
            _speaker = this;

            // The slip starts rolled away and unrolls with its words (SlipRoll): whatever runs before the frame is drawn,
            // a new line never shows as a full-size card, nor with the last line's faded words.
            _roll = SlipRoll.At(0f);
            _caption.alpha = 0f;
            _alphaSet = 0f;
            SetPaper(0f);
            ShowCaption(true);
            var cam = SlipView;
            LayOutSlip(words, cam, false);
            _pullSnap = false;
            _spotCheckAt = Time.time + SpotEvery;
            _speechUntil = Time.time + SpeechSeconds;
            _speechStarted = Time.time;
        }

        /// <summary>
        /// Sets the words on the caption, fits the slip to them, picks its spot for <paramref name="cam"/> and hangs it
        /// there (Speak's layout, without showing anything). <paramref name="hidden"/>: the caption is not on show, so
        /// its words are laid out regardless (TextMeshPro skips an inactive object otherwise).
        /// </summary>
        private void LayOutSlip(string words, Camera cam, bool hidden)
        {
            _caption.text = words.Trim();
            _caption.ForceMeshUpdate(hidden);
            // Fit the slip to the words as laid out (after auto-size): the glyphs' bounds, never less than the
            // rendered lines' height, plus a paper margin all round, just behind the text.
            var b = _caption.textBounds;
            var height = Mathf.Max(b.size.y, _caption.renderedHeight);
            var width = Mathf.Max(b.size.x, Mathf.Min(_caption.renderedWidth, CaptionWidth));
            _slipSize = new Vector3(Mathf.Max(0.02f, width + SlipPadX * 2f), Mathf.Max(0.014f, height + SlipPadY * 2f), 0.0008f);
            if (_slip != null)
            {
                // The paper at its full size behind the words; the roll narrows it (PlaceSpeech).
                _slip.localPosition = new Vector3(b.center.x, b.center.y, 0.0015f);
                _slip.localScale = _slipSize;
            }
            _slipBottom = b.center.y - _slipSize.y * 0.5f;
            _slipCentreX = b.center.x;
            _slipClear = RoofsAround();
            // The slip hangs away from the middle of the island, above the head, unless that covers the rainbow or a
            // landmark the line names (SpotFor); it checks again while it shows.
            _spot = SpotFor(cam, null);
            _pull = _pullTarget;
            if (cam != null) PlaceSpeech(cam);
        }

        /// <summary>
        /// For a recording that frames a shot round a line before it is said: the four corners (as TrySlipCorners) of the
        /// slip these words would hang on if this villager said them now, read in SlipView, with nothing shown. Only while
        /// they say nothing (false otherwise): the next Speak lays the slip out afresh. Round 17's film held the gaze hero's
        /// line by the corners it first had in the close frame, drew back for those, and said it from the drawn-back frame,
        /// where the volcano stood on that side: the slip went up on the other side, cut by the frame's edge.
        /// </summary>
        public bool TryPreviewSlip(string words, Vector3[] corners)
        {
            var cam = SlipView;
            if (Speaking || _caption == null || _slip == null || cam == null || string.IsNullOrWhiteSpace(words)) return false;
            if (corners == null || corners.Length < 4) return false;
            LayOutSlip(words, cam, true);
            WholeCorners(corners);
            return true;
        }

        /// <summary>A small hop and turn toward the player, used once when the world finishes rising.</summary>
        public void Wave() => _waveUntil = Time.time + 1.2f;

        /// <summary>The player is looking at this villager: they stop, turn and look up at the giant.</summary>
        public void SetWatched(bool watched) => _watched = watched;
        public bool IsWatched => _watched;

        /// <summary>
        /// The villager has just noticed the giant's look: a small hop (none with comfort on) and an ink "!"
        /// popping up above the head for a moment.
        /// </summary>
        public void Notice()
        {
            if (!Comfort.Enabled) _hop = 0f;
            if (_exclaim == null) BuildExclaim();
            _exclaimPop = new CoreSpring(_exclaimPop.Value, 1f, Comfort.Enabled ? CoreSpring.Ui : CoreSpring.Paper);
            _exclaimUntil = Time.time + ExclaimSeconds;
        }

        /// <summary>A neighbour noticed the giant: this villager turns and glances up too, for a moment.</summary>
        public void Glance(float seconds = 1.6f) => _glanceUntil = Mathf.Max(_glanceUntil, Time.time + seconds);

        /// <summary>A whisper is being chosen for this villager: they wait where they stand, facing the player.</summary>
        public void SetListening(bool listening) => _listening = listening;

        /// <summary>A whisper landed: the same small hop as a notice, without the "!".</summary>
        public void Heard()
        {
            if (!Comfort.Enabled) _hop = 0f;
        }

        private bool _watched;
        private bool _listening;
        private float _lookUp;

        /// <summary>
        /// Lets the line up now close within <paramref name="seconds"/> (never sooner than its own roll back up,
        /// SlipRoll.CloseSeconds), rolling away as a line does when it is done; nothing when no line is up or it closes
        /// sooner anyway. A film shot that has held a short line long enough to read lets it go this way, not by a snap.
        /// </summary>
        public void CloseSpeechWithin(float seconds)
        {
            if (!Speaking) return;
            _speechUntil = Mathf.Min(_speechUntil, Time.time + Mathf.Max(seconds, SlipRoll.CloseSeconds));
        }

        public void HideSpeech()
        {
            _speechUntil = 0f;
            ShowCaption(false);
        }

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable() => All.Remove(this);

        private void OnDestroy()
        {
            All.Remove(this);
            if (_speaker == this) _speaker = null;
        }

        /// <summary>The caption, its slip and its thread only exist on screen while there are words to show.</summary>
        private void ShowCaption(bool on)
        {
            if (_caption == null || on == _captionShown) return;
            _captionShown = on;
            _caption.gameObject.SetActive(on);
            if (_thread != null) _thread.gameObject.SetActive(on);
        }

        /// <summary>
        /// Hangs the slip at its spot (above the head and to the side, low beside the shoulders, or over the rainbow), facing the player, and runs the thread from the top
        /// of the head to the slip's near lower corner. World space, so it follows the villager's walk but not
        /// its turning.
        /// </summary>
        private void PlaceSpeech(Camera cam)
        {
            if (_caption == null) return;
            var up = transform.up;
            var right = Vector3.ProjectOnPlane(cam.transform.right, up);
            if (right.sqrMagnitude < 1e-8f) right = transform.right;
            right.Normalize();
            var head = HeadTop;
            var half = _slipSize.x * 0.5f;
            var side = _spot.Side;
            // The middle of the slip's lower edge, whole; and as rolled (SlipRoll), its near edge kept by the thread, so it
            // unrolls out from the thread and rolls back to it.
            var anchor = head + up * _slipRise + right * (side * (half + _slipNearEdge));
            var across = Mathf.Max(0.001f, _roll.Across);
            var tall = Mathf.Max(0.001f, _roll.Up);
            var rolled = head + up * _slipRise + right * (side * (half * across + _slipNearEdge));
            var eye = cam.transform.position;
            var away = anchor - eye;
            // Square to the camera, its up the camera's up (not the villager's), so it reads level in the frame even
            // when the view looks down on the table or rolls.
            var rot = away.sqrMagnitude > 1e-8f ? Billboard(away, cam.transform.up, up) : _caption.transform.rotation;
            // Drawn in toward the eye when the world hides it everywhere (SpotFor), scaled alike: the same as the eye sees it.
            var k = Mathf.Clamp(_pull, SlipSide.PullLeast, 1f);
            var at = anchor - rot * new Vector3(_slipCentreX, _slipBottom, 0f);
            _wholeAt = eye + (at - eye) * k;
            _wholeRot = rot;
            _wholeK = k;
            // The words roll with their paper, centred on it, squeezed across with it only as far as letters still read
            // (SlipRoll.GlyphsLeast); the paper, a child of the caption, takes the rest of the squeeze itself. By the time
            // the paper is narrower than the words they have faded (SlipRoll), so they never smear into a sliver.
            var glyphs = Mathf.Max(across, _roll.Glyphs);
            var atRolled = rolled - rot * new Vector3(_slipCentreX * glyphs, _slipBottom * tall, 0f);
            _caption.transform.SetPositionAndRotation(eye + (atRolled - eye) * k, rot);
            var scaleWanted = new Vector3(k * glyphs, k * tall, k);
            if (_caption.transform.localScale != scaleWanted) _caption.transform.localScale = scaleWanted;
            if (_slip != null)
            {
                var paperWanted = new Vector3(_slipSize.x * across / glyphs, _slipSize.y, _slipSize.z);
                if (_slip.localScale != paperWanted) _slip.localScale = paperWanted;
            }

            if (_thread == null) return;
            // No thread to a slip that has hardly begun to unroll (or is all but rolled away): it would hang from nothing.
            var threadOn = _roll.Across >= 0.05f;
            if (_captionShown && _thread.gameObject.activeSelf != threadOn) _thread.gameObject.SetActive(threadOn);
            if (!threadOn) return;
            var from = head + up * 0.001f;
            var slipRight = rot * Vector3.right;
            var slipUp = rot * Vector3.up;
            // To the near lower corner; hung low beside the shoulders, to the near upper corner.
            var to = rolled - slipRight * (side * Mathf.Max(0f, half * across - 0.006f));
            if (_spot.Low) to += slipUp * Mathf.Max(0f, _slipSize.y * tall - 0.004f);
            to = eye + (to - eye) * k;
            var d = to - from;
            var length = d.magnitude;
            if (length < 1e-5f) return;
            var scale = transform.lossyScale.x > 1e-6f ? 1f / transform.lossyScale.x : 1f;
            _thread.SetPositionAndRotation(from + d * 0.5f, Quaternion.FromToRotation(Vector3.up, d / length));
            _thread.localScale = new Vector3(0.001f * scale, length * scale, 0.001f * scale);
        }

        /// <summary>
        /// How opaque the slip's paper is (SlipRoll.Paper): whole, it is the solid words paper; fading, its see-through twin
        /// with the tint's alpha, so a slip whose words have gone leaves no bare card behind (round 14, V9).
        /// </summary>
        private void SetPaper(float paper)
        {
            if (_slipRenderer == null) return;
            paper = Mathf.Clamp01(paper);
            if (Mathf.Abs(paper - _paperSet) <= 0.004f && !(paper >= 1f && _paperSet < 1f) && !(paper <= 0f && _paperSet > 0f)) return;
            _paperSet = paper;
            var fading = paper < 1f && _slipFading != null;
            var wanted = fading ? _slipFading : _slipSolid;
            if (wanted != null && _slipRenderer.sharedMaterial != wanted) _slipRenderer.sharedMaterial = wanted;
            if (_paperBlock == null) _paperBlock = new MaterialPropertyBlock();
            _slipRenderer.GetPropertyBlock(_paperBlock);
            var c = FolioPalette.Paper;
            c.a = fading ? paper : 1f;
            _paperBlock.SetColor("_BaseColor", c);
            _slipRenderer.SetPropertyBlock(_paperBlock);
        }

        private static readonly System.Collections.Generic.List<Renderer> RoofRenderers = new System.Collections.Generic.List<Renderer>();

        /// <summary>
        /// How far the speech slip must climb above its usual place to clear the roofs of the buildings under it
        /// (within the slip's width on its side and a cell around), capped at SlipClimb. Worked out once per line.
        /// </summary>
        private float RoofsAround()
        {
            if (_structures == null || _island == null) return 0f;
            var up = transform.up;
            var usual = Vector3.Dot(HeadTop, up) + SlipLift;
            var reach = _slipSize.x + SlipAside + _island.CellSize * 1.5f;
            var me = transform.position;
            var climb = 0f;
            for (var i = 0; i < _structures.Count; i++)
            {
                var s = _structures[i];
                var t = s != null ? _island.FindStructure(s.id) : null;
                if (t == null) continue;
                var flat = Vector3.ProjectOnPlane(t.position - me, up);
                if (flat.magnitude > reach) continue;
                t.GetComponentsInChildren(false, RoofRenderers);
                for (var k = 0; k < RoofRenderers.Count; k++)
                {
                    var r = RoofRenderers[k];
                    if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                    climb = Mathf.Max(climb, Vector3.Dot(r.bounds.max, up) + 0.004f - usual);
                }
                RoofRenderers.Clear();
            }
            return Mathf.Clamp(climb, 0f, SlipClimb);
        }

        private void BuildExclaim()
        {
            var text = new GameObject("Noticed").AddComponent<TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.fontSize = 0.14f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = FolioPalette.Ink;
            text.fontStyle = FontStyles.Bold;
            text.rectTransform.sizeDelta = new Vector2(0.016f, 0.02f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.text = "!";
            text.Voice();
            // The mark sits on a small tab of paper, like every word in the book.
            var tab = new GameObject("Tab");
            tab.transform.SetParent(text.transform, false);
            tab.transform.localPosition = new Vector3(0f, 0f, 0.0012f);
            tab.transform.localScale = new Vector3(0.011f, 0.017f, 0.0008f);
            tab.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var tr = tab.AddComponent<MeshRenderer>();
            tr.sharedMaterial = _island.paperMaterial != null ? _island.paperMaterial : FolioMaterials.Paper;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", FolioPalette.Paper);
            tr.SetPropertyBlock(block);
            FolioMaterials.AboveWeather(tr, text); // over the rain, like the speech slip
            _exclaim = text.transform;
            _exclaimText = text;
            _exclaimPop = new CoreSpring(0f, 0f, CoreSpring.Paper);
            _exclaim.gameObject.SetActive(false);
        }

        /// <summary>
        /// For a recording: stands this villager at a world point off their cell (at the outpost on the new ground, say),
        /// still, until called with null; then they walk back to wherever their day has taken them. While standing there
        /// their cell, their place in it, the walls and their neighbours don't move them.
        /// </summary>
        public void StandAt(Vector3? world)
        {
            _standAt = world;
            if (!world.HasValue) return;
            var local = transform.parent != null ? transform.parent.InverseTransformPoint(world.Value) : world.Value;
            transform.localPosition = local;
        }

        /// <summary>Whether the villager stands where a recording put them (StandAt), off their cell.</summary>
        public bool StandingAt => _standAt.HasValue;

        private Vector3? _standAt;

        private void Update()
        {
            if (State == null || _island == null) return;
            float dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            var target = _island.CellToLocal(State.Cell) + Vector3.up * _island.TopY;
            var p = transform.localPosition;
            // A villager the giant is looking at (or one choosing a whisper) stops where they stand to look
            // back; once let go they walk on to wherever their day has taken them in the meantime.
            var holding = _watched || _listening;
            var placed = _standAt.HasValue;
            if (placed) target = transform.parent != null ? transform.parent.InverseTransformPoint(_standAt.Value) : _standAt.Value;
            else if (holding) target = new Vector3(p.x, target.y, p.z);
            else
            {
                // Several in one cell (at a door, at the well) each take their own place in it, clear of the walls.
                target += SlotInCell();
                target = OutsideBuildings(target);
            }
            var next = new Vector3(CoreMotion.Damp(p.x, target.x, 8f, dt), target.y, CoreMotion.Damp(p.z, target.z, 8f, dt));
            // Out of the buildings first, then apart: stepping clear of the walls last pushed a crowd back into a heap.
            if (placed) next = target;
            else
            {
                next = OutsideBuildings(next);
                next = KeepApart(next, holding);
            }
            if ((next - p).sqrMagnitude > 1e-12f) transform.localPosition = next;

            var flat = new Vector3(target.x - next.x, 0f, target.z - next.z);
            // Walking is judged by speed, so one standing a step aside for a neighbour doesn't bob on the spot.
            var step = new Vector3(next.x - p.x, 0f, next.z - p.z);
            bool moving = !holding && !placed && flat.sqrMagnitude > 1e-6f && step.sqrMagnitude > (0.004f * dt) * (0.004f * dt);
            var cam = Camera.main;
            var glancing = Time.time < _glanceUntil;
            Face(cam, next, flat, moving, glancing, dt);

            _bob = moving ? _bob + dt * 14f : 0f;
            float wave = Time.time < _waveUntil && !Comfort.Enabled ? Mathf.Abs(Mathf.Sin((_waveUntil - Time.time) * 8f)) * 0.35f : 0f;
            // The notice hop: up and stretched, then a short squash as the feet land.
            float hop = 0f, squash = 1f;
            if (_hop >= 0f)
            {
                _hop += dt;
                if (_hop < HopAir)
                {
                    var k = Mathf.Sin(Mathf.PI * _hop / HopAir);
                    hop = 0.55f * k;
                    squash = 1f + 0.22f * k;
                }
                else if (_hop < HopAir + HopLand) squash = 1f - 0.2f * Mathf.Sin(Mathf.PI * (_hop - HopAir) / HopLand);
                else _hop = -1f;
            }
            var lookTarget = _watched || _listening ? 1f : glancing ? 0.5f : 0f;
            _lookUp = CoreMotion.Damp(_lookUp, lookTarget, 6f, dt);
            if (_lookUp < 1e-3f && lookTarget <= 0f) _lookUp = 0f;
            if (_body != null)
            {
                float s = _figure;
                // The feet stay on the ground while the figure squashes: its centre is at its scaled half height.
                var bodyPos = new Vector3(0f, s * squash + (Mathf.Abs(Mathf.Sin(_bob)) * 0.25f + wave + hop) * s, 0f);
                if (bodyPos != _bodyPosSet) { _body.localPosition = bodyPos; _bodyPosSet = bodyPos; }
                // Leaning back to look up at the giant reads clearly even at this size; with a wall right behind
                // them, only a little, so the head never tips into the house.
                var lean = -(WallBehind(next) ? LookUpLeanByWall : LookUpLean) * _lookUp;
                if (lean != _bodyLeanSet) { _body.localRotation = Quaternion.Euler(lean, 0f, 0f); _bodyLeanSet = lean; }
                // A flip folds the doll's width through nothing (DollFacing), as a paper figure turning round.
                var width = DollFacing.FlipWidth(_flip);
                var shape = squash * 10f + width;
                if (shape != _bodySquashSet)
                {
                    var w = 1f / Mathf.Sqrt(squash);
                    _body.localScale = new Vector3(s * w * Mathf.Max(0.02f, width), s * squash, s * PaperDoll.Depth * w);
                    _bodySquashSet = shape;
                }
            }
            ApplyStand();
            if (_bodyShown) PoseLimbs(_bob, moving ? 1f : 0f, Time.time < _waveUntil ? 1f : 0f);
            UpdateUmbrella(dt);

            // The slip and the "!" are placed for the eyes that read them (SlipView); the figure turns to the head.
            var slipCam = SlipView;
            UpdateExclaim(slipCam, dt);
            UpdateSlip(slipCam, dt);
        }

        /// <summary>
        /// The speech slip, each frame. Speak and HideSpeech change what is drawn at once (Speak starts the slip rolled
        /// away, HideSpeech takes it down), so whatever says or takes down a line between this Update and the frame being
        /// drawn (a recording renders its frame in the coroutine step, before LateUpdate), the frame never shows a full
        /// card with no words: round 11 flashed one frame of blank paper that way.
        /// </summary>
        private void UpdateSlip(Camera slipCam, float dt)
        {
            if (_caption == null) return;
            var until = _speechUntil - Time.time;
            var visible = until > 0f && _stand > 0.99f && _bodyShown;
            ShowCaption(visible);
            if (!visible) return;
            // It unrolls over its first six frames and rolls back up over its last SlipRoll.CloseSeconds, its words
            // whole on most of the paper and gone before it is half rolled (SlipRoll), so it never shows as a bare card.
            _roll = SlipRoll.At(SlipRoll.Roll(Time.time - _speechStarted, until));
            var words = _roll.Words;
            SetPaper(_roll.Paper);
            if (Mathf.Abs(words - _alphaSet) > 0.004f || (words >= 1f && _alphaSet < 1f) || (words <= 0f && _alphaSet > 0f))
            {
                _caption.alpha = words;
                _alphaSet = words;
            }
            // Its spot is checked again while it is up, not while it rolls away. Once its words are whole it keeps its place:
            // only how far it is drawn in toward the eye follows the world (that never moves it in the view). Round 12's
            // faith answer picked its side again 0.8 s into the read, as a smoke puff rose into it, and leapt 40% of the
            // frame in one frame (1:09.2); the side is picked before the first frame, smoke to come included (SpotFor).
            // A cut (PlaceSlipsAgain) still picks afresh: the view it was placed for is gone.
            if (slipCam != null && Time.time >= _spotCheckAt && until > SlipRoll.CloseSeconds)
            {
                _spotCheckAt = Time.time + SpotEvery;
                var whole = _roll.Across >= 1f && _roll.Words >= 1f;
                _spot = SpotFor(slipCam, _spotAfresh ? (SlipSide.Spot?)null : _spot, hold: whole && !_spotAfresh);
                _spotAfresh = false;
            }
            // Drawn in (or let back) toward the eye over about a fifth of a second; at once after a cut.
            _pull = _pullSnap ? _pullTarget : Mathf.Lerp(_pull, _pullTarget, 1f - Mathf.Exp(-dt * 10f));
            _pullSnap = false;
            if (slipCam != null) PlaceSpeech(slipCam);
        }

        /// <summary>The "!" pops up above the head on a paper spring, holds, and folds away.</summary>
        private void UpdateExclaim(Camera cam, float dt)
        {
            if (_exclaim == null) return;
            _exclaimPop.Target = Time.time < _exclaimUntil ? 1f : 0f;
            if (_exclaimPop.Target <= 0f && _exclaimPop.Value < 0.02f && _exclaimPop.Velocity <= 0.01f)
            {
                if (_exclaim.gameObject.activeSelf) _exclaim.gameObject.SetActive(false);
                _exclaimPop.Value = 0f;
                _exclaimPop.Velocity = 0f;
                _exclaimSet = -1f;
                return;
            }
            _exclaimPop.Step(dt);
            if (!_exclaim.gameObject.activeSelf) _exclaim.gameObject.SetActive(true);
            var k = Mathf.Max(0f, _exclaimPop.Value);
            if (Mathf.Abs(k - _exclaimSet) > 1e-4f) { _exclaim.localScale = new Vector3(k, k, k); _exclaimSet = k; }
            if (cam == null) return;
            var up = transform.up;
            // Just above the head and nudged away from where words would hang, rising a little as it pops.
            var right = Vector3.ProjectOnPlane(cam.transform.right, up).normalized;
            var side = SpeechSideFor(transform.position, _island.transform.position, cam.transform);
            var at = HeadTop + up * (0.006f + 0.008f * k) - right * (side * 0.004f);
            var away = at - cam.transform.position;
            _exclaim.SetPositionAndRotation(at, away.sqrMagnitude > 1e-8f ? Billboard(away, cam.transform.up, up) : _exclaim.rotation);
        }

        /// <summary>
        /// A paper tab turned to face along <paramref name="away"/> (from the eye), standing up the camera's up, or the
        /// villager's when the camera's up lies along the way it faces.
        /// </summary>
        private static Quaternion Billboard(Vector3 away, Vector3 camUp, Vector3 fallbackUp)
        {
            var upward = Vector3.ProjectOnPlane(camUp, away);
            if (upward.sqrMagnitude < 1e-8f) upward = Vector3.ProjectOnPlane(fallbackUp, away);
            if (upward.sqrMagnitude < 1e-8f) return Quaternion.LookRotation(away);
            return Quaternion.LookRotation(away, upward);
        }

        /// <summary>How far the dressed figure reaches from its middle, metres: what must stay clear of walls and boughs.</summary>
        private float Reach => _figure * BodyReach;

        /// <summary>
        /// Pushes a position (island-local) out of every footprint on the island (IslandBuilder.Footprints: buildings
        /// with their roof overhang, the tower, trees, the landmark's foot), plus the figure's reach, to the nearest
        /// spot clear of all of them. A villager standing clear (at a door, walking past) is never moved.
        /// </summary>
        private Vector3 OutsideBuildings(Vector3 at)
        {
            if (_island == null) return at;
            var prints = _island.Footprints;
            if (prints == null || prints.Count == 0) return at;
            float x = at.x, z = at.z;
            Crowding.PushOut(ref x, ref z, Reach, prints);
            at.x = x;
            at.z = z;
            return at;
        }

        /// <summary>True when a wall or a tree stands right behind the figure, where its head would go as it leans back.</summary>
        private bool WallBehind(Vector3 at)
        {
            if (_island == null) return false;
            var prints = _island.Footprints;
            if (prints == null || prints.Count == 0) return false;
            var back = transform.localRotation * Vector3.back;
            var reach = _figure * 0.55f; // the head's sway when leaning back the full way
            return !Crowding.Clear(at.x + back.x * reach, at.z + back.z * reach, Reach, prints);
        }

        /// <summary>
        /// This villager's place in its cell (an offset from the cell's middle, island-local): the middle when alone,
        /// else its own slot among those whose simulation cell is the same, ranked in the order they were made.
        /// </summary>
        private Vector3 SlotInCell()
        {
            var count = 0;
            var rank = 0;
            for (var i = 0; i < All.Count; i++)
            {
                var v = All[i];
                if (v == null || v._island != _island || v.State == null || !v.State.Cell.Equals(State.Cell)) continue;
                if (v == this) rank = count;
                count++;
            }
            if (count <= 1) return Vector3.zero;
            Crowding.Slot(rank, count, _figure * Apart, out var dx, out var dz);
            return new Vector3(dx, 0f, dz);
        }

        /// <summary>
        /// Steps a position (island-local) clear of every other villager on this island, so no two bodies ever share
        /// a spot: each takes half the step, or all of it when the other is held by the giant's look (or a whisper);
        /// a held villager never steps. Only villagers that have stood up count. It runs ApartPasses passes, so a
        /// step clear of one neighbour that lands on another is undone in the same frame. No allocation.
        /// </summary>
        private Vector3 KeepApart(Vector3 at, bool holding)
        {
            if (holding || _stand < 0.5f) return at;
            var min = _figure * Apart;
            var me = All.IndexOf(this);
            for (var pass = 0; pass < ApartPasses; pass++)
            {
                var moved = false;
                for (var i = 0; i < All.Count; i++)
                {
                    var v = All[i];
                    if (v == null || v == this || v._island != _island || v._stand < 0.5f) continue;
                    var o = v.transform.localPosition;
                    var share = v._watched || v._listening ? 1f : 0.5f;
                    Crowding.Separate(at.x, at.z, o.x, o.z, min, share, me < i ? -1 : 1, out var sx, out var sz);
                    if (sx == 0f && sz == 0f) continue;
                    at.x += sx;
                    at.z += sz;
                    moved = true;
                }
                if (!moved) break;
            }
            return at;
        }

        // Facing: whether the doll shows the viewer its back, and a flip under way (seconds in, or past FlipSeconds).
        private bool _showsBack;
        private float _flip = DollFacing.FlipSeconds;
        private float _flipTo;

        /// <summary>
        /// Turns the doll. Watched, listening, glancing up or waving, it turns to the viewer. Otherwise it never shows
        /// the viewer its edge (DollFacing): walking, it faces them three-quarter on, turned toward where it goes (or
        /// shows its back three-quarter on, walking away); standing, it turns back from side-on as the viewer walks
        /// round it. A turn that would pass the edge is a quick flip instead, the width folding through nothing.
        /// </summary>
        private void Face(Camera cam, Vector3 at, Vector3 walk, bool moving, bool glancing, float dt)
        {
            var yaw = transform.localEulerAngles.y;
            if (_flip < DollFacing.FlipSeconds)
            {
                var was = _flip;
                _flip += dt;
                // Half-way, edge-on and no width at all: turned round at once.
                if (!DollFacing.FlipTurned(was) && DollFacing.FlipTurned(_flip)) transform.localRotation = Quaternion.Euler(0f, _flipTo, 0f);
                return;
            }
            if (cam == null || transform.parent == null)
            {
                if (moving) Turn(Quaternion.LookRotation(walk), 10f, dt);
                return;
            }
            var toCam = transform.parent.InverseTransformPoint(cam.transform.position) - at;
            toCam.y = 0f;
            if (toCam.sqrMagnitude < 1e-8f) return;
            var camYaw = Mathf.Atan2(toCam.x, toCam.z) * Mathf.Rad2Deg;
            var current = DollFacing.Wrap(yaw - camYaw);
            float goal;
            var rate = 10f;
            if (_watched || _listening || glancing || Time.time < _waveUntil)
            {
                goal = 0f;
                rate = glancing && !_watched ? 8f : 12f;
            }
            else if (moving && walk.sqrMagnitude > 1e-10f)
                goal = DollFacing.Toward(Mathf.Atan2(walk.x, walk.z) * Mathf.Rad2Deg - camYaw, ref _showsBack);
            else
                goal = DollFacing.Settle(current, ref _showsBack);
            if (DollFacing.NeedsFlip(current, goal))
            {
                _flip = 0f;
                _flipTo = camYaw + goal;
                return;
            }
            Turn(Quaternion.Euler(0f, camYaw + goal, 0f), rate, dt);
        }

        private void Turn(Quaternion to, float rate, float dt)
        {
            var from = transform.localRotation;
            if (Quaternion.Angle(from, to) < 0.05f) return;
            transform.localRotation = Quaternion.Slerp(from, to, 1f - Mathf.Exp(-rate * dt));
        }
    }
}
