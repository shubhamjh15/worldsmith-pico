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
        // Two villagers' middles stay at least this far apart, in figure units: their brims may just touch.
        private const float Apart = 1.25f;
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
        private Transform _thread;
        private Vector3 _slipSize;
        private float _slipBottom;     // the slip's lower edge, in the caption's space
        private float _slipCentreX;    // the middle of the slip across, in the caption's space
        private float _speechSide = 1f; // +1: the slip hangs to the player's right of the villager, -1: to the left
        private bool _captionShown = true;
        private float _bob;
        private float _stand = 1f;
        private float _speechUntil;
        private float _waveUntil;
        private float _glanceUntil;
        private float _figure;         // the figure's half height (its scale), metres
        private float _top;            // the dressed figure's top above the feet, metres (hat included)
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
        private float _slipRollSet = -1f;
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
            body.transform.localScale = new Vector3(s, s, s * 1.4f);
            body.transform.localPosition = new Vector3(0f, s, 0f);
            var paper = island.paperMaterial != null ? island.paperMaterial : FolioMaterials.Paper;
            view._body = body.transform;

            // The role's silhouette: a hat, an apron, a basket or a tool, in the figure's own units.
            view.Costume = Costumes.For(state.Plan.role);
            view.BuildDoll(paper, colour, SkinFor(state.Plan.id ?? state.Plan.name));
            var dressedTop = VillagerCostume.Dress(body.transform, view.Costume, paper, colour);
            view._top = s * (1f + dressedTop);
            view.InkCostume();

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
            return view;
        }

        // ---- the paper doll ----------------------------------------------------------------------

        // Where the limbs hang from, in figure units: shoulders just inside the tunic's shoulders, arms in front of
        // the tunic (and of an apron), hips just above the hem.
        private static readonly Vector3 Shoulder = new Vector3(0.33f, 0.19f, 0.13f);
        private static readonly Vector3 Hip = new Vector3(0.15f, -0.56f, 0f);
        private const float ArmLength = 0.6f, ArmWidth = 0.13f, HandSize = 0.16f;
        private const float LegLength = 0.38f, LegWidth = 0.17f;
        // How wide the arms hang from the body at rest, and how far arms and legs swing with each step (degrees).
        private const float ArmSpread = 9f, ArmSwing = 30f, LegSwing = 24f;
        /// <summary>Width of the ink line round every piece of the doll, in figure units (about 1 mm at arm's length).</summary>
        private const float InkLine = 0.065f;

        private Transform _armL, _armR, _legL, _legR;
        private int _holding;            // which arm holds the role's tool still: +1 right, -1 left, 0 neither
        private Quaternion _holdPose;    // the holding arm's fixed pose
        private float _limbSet = float.NaN;
        private bool _bodyShown = true;

        /// <summary>A small, steady range of paper skin tones, picked from the villager's id (never random).</summary>
        private static Color SkinFor(string id)
        {
            unchecked
            {
                var h = 2166136261u;
                foreach (var ch in id ?? "") { h ^= ch; h *= 16777619u; }
                var tones = new[] { 0.12f, 0.35f, 0.6f, 0.85f };
                var k = tones[(int)(h % (uint)tones.Length)];
                return Color.Lerp(Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.15f), new Color(0.48f, 0.32f, 0.22f), k);
            }
        }

        /// <summary>
        /// Builds the doll under the body: legs, tunic, head with two ink eyes, and arms (the one that holds the role's
        /// tool is posed on it and never swings), each piece with its ink line. Costume pieces go on afterwards.
        /// </summary>
        private void BuildDoll(Material paper, Color colour, Color skin)
        {
            var sleeve = Color.Lerp(colour, FolioPalette.Ink, 0.18f);
            var hose = Color.Lerp(FolioPalette.InkDim, colour, 0.2f);
            _legL = Limb("Leg L", new Vector3(-Hip.x, Hip.y, Hip.z), LegLength, LegWidth, 0.1f, hose, Color.Lerp(hose, FolioPalette.Ink, 0.4f), paper);
            _legR = Limb("Leg R", Hip, LegLength, LegWidth, 0.1f, hose, Color.Lerp(hose, FolioPalette.Ink, 0.4f), paper);
            var torso = DollPiece(_body, "Tunic", PaperMeshes.DollBody, Vector3.zero, Vector3.one, colour, paper);
            InkRim(torso);
            var head = DollPiece(_body, "Head", PaperMeshes.DollHead, Vector3.zero, Vector3.one, skin, paper);
            InkRim(head);
            for (var side = -1; side <= 1; side += 2)
                DollPiece(head, "Eye", PaperMeshes.Box, new Vector3(0.11f * side, 0.66f, 0.065f), new Vector3(0.065f, 0.075f, 0.02f), FolioPalette.Ink, paper);
            _armL = Limb("Arm L", new Vector3(-Shoulder.x, Shoulder.y, Shoulder.z), ArmLength, ArmWidth, 0.09f, sleeve, skin, paper);
            _armR = Limb("Arm R", Shoulder, ArmLength, ArmWidth, 0.09f, sleeve, skin, paper);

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
                var reach = Mathf.Clamp(d.magnitude, ArmLength * 0.6f, ArmLength * 1.15f);
                var k = reach / ArmLength;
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
        /// An arm or a leg: a pivot at the shoulder or hip with a strip of card hanging from it and, at its end, a hand
        /// or a foot. The strip and its end hang under one child, so stretching that child stretches the limb.
        /// </summary>
        private Transform Limb(string name, Vector3 pivot, float length, float width, float depth, Color colour, Color end, Material paper)
        {
            var root = new GameObject(name).transform;
            root.SetParent(_body, false);
            root.localPosition = pivot;
            var hang = new GameObject("Hang").transform;
            hang.SetParent(root, false);
            var strip = DollPiece(hang, "Strip", PaperMeshes.Box, new Vector3(0f, -length * 0.5f, 0f), new Vector3(width, length, depth), colour, paper);
            InkRim(strip);
            // A round card hand or foot, its face turned to the front (the blot's thin axis is its y).
            var tip = DollPiece(hang, "End", PaperMeshes.Blot, new Vector3(0f, -length, 0f), new Vector3(HandSize, depth * 1.1f, HandSize), end, paper,
                                Quaternion.Euler(90f, 0f, 0f));
            InkRim(tip);
            return root;
        }

        private static Transform DollPiece(Transform parent, string name, Mesh mesh, Vector3 pos, Vector3 scale, Color colour, Material paper,
                                           Quaternion? rotation = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = paper;
            if (_dollBlock == null) _dollBlock = new MaterialPropertyBlock();
            _dollBlock.Clear();
            _dollBlock.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(_dollBlock);
            return go.transform;
        }

        private static MaterialPropertyBlock _dollBlock;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>
        /// The ink line round a piece: a copy of its mesh, a line's width larger on every side, that draws only its
        /// back faces (OutlineShell's trick), in ink. Named like a hover shell, so the hover outline skips it.
        /// </summary>
        private static void InkRim(Transform piece)
        {
            var mf = piece != null ? piece.GetComponent<MeshFilter>() : null;
            var material = FolioMaterials.BackFaces;
            if (mf == null || mf.sharedMesh == null || material == null) return;
            var bounds = mf.sharedMesh.bounds;
            var size = Vector3.Scale(bounds.size, piece.localScale);
            var grow = new Vector3(Grow(size.x, bounds.size.x), Grow(size.y, bounds.size.y), Grow(size.z, bounds.size.z));
            var shell = new GameObject(OutlineShellName);
            shell.transform.SetParent(piece, false);
            // Grown about the mesh's own centre, so a piece pivoted off its middle still gets an even line.
            shell.transform.localPosition = bounds.center - Vector3.Scale(bounds.center, grow);
            shell.transform.localScale = grow;
            shell.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = shell.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (_dollBlock == null) _dollBlock = new MaterialPropertyBlock();
            _dollBlock.Clear();
            _dollBlock.SetColor(BaseColorId, FolioPalette.Ink);
            r.SetPropertyBlock(_dollBlock);
        }

        /// <summary>The scale that grows a side of <paramref name="size"/> (figure units) by an ink line at each end.</summary>
        private static float Grow(float size, float meshSize) =>
            size > 1e-4f && meshSize > 1e-6f ? 1f + 2f * InkLine / size : 1f;

        /// <summary>The hover outline's shell name (OutlineShell skips pieces with it).</summary>
        private const string OutlineShellName = "Outline shell";

        /// <summary>
        /// Inks the costume too: hats, aprons, packs and baskets get the same line; thin rods and threads do not (an
        /// ink line round a fishing rod would turn it into a black bar across the village).
        /// </summary>
        private void InkCostume()
        {
            if (_body == null) return;
            for (var i = 0; i < _body.childCount; i++)
            {
                var c = _body.GetChild(i);
                if (c.name != "Costume") continue;
                var mf = c.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var size = Vector3.Scale(mf.sharedMesh.bounds.size, c.localScale);
                if (Mathf.Min(size.x, size.y) < 0.12f) continue;
                InkRim(c);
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
            var swing = Mathf.Sin(phase) * stride;
            if (_armL != null && _holding != -1) _armL.localRotation = Quaternion.Euler(swing * ArmSwing, 0f, -ArmSpread);
            if (_armR != null && _holding != 1)
            {
                var r = Quaternion.Euler(-swing * ArmSwing, 0f, ArmSpread);
                // A wave: the arm swings up beside the head and back and forth there.
                if (wave > 0f) r = Quaternion.Slerp(r, Quaternion.Euler(0f, 0f, 150f + 15f * Mathf.Sin(Time.time * 14f)), wave);
                _armR.localRotation = r;
            }
            if (_legL != null) _legL.localRotation = Quaternion.Euler(-swing * LegSwing, 0f, 0f);
            if (_legR != null) _legR.localRotation = Quaternion.Euler(swing * LegSwing, 0f, 0f);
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

        /// <summary>The top of the head (hat included) in world space: where threads are tied.</summary>
        public Vector3 HeadTop => transform.position + transform.up * (_top * Mathf.Max(0.001f, _stand));

        /// <summary>Half the figure's width at its feet, metres: what a ring on the ground around it should clear.</summary>
        public float FootRadius => _figure * BodyHalfWidth;

        /// <summary>True while a caption is on show.</summary>
        public bool Speaking => _captionShown && _caption != null;

        /// <summary>Every villager on show (the ghost hand keeps off their speech slips).</summary>
        public static System.Collections.Generic.IReadOnlyList<VillagerView> Live => All;

        /// <summary>Seconds since this villager's words went up (large when nothing is being said).</summary>
        public float SpeakingFor => Speaking ? Time.time - _speechStarted : float.MaxValue;

        /// <summary>The four corners of the speech slip's paper in world space, while words are showing.</summary>
        public bool TrySlipCorners(Vector3[] corners)
        {
            if (!Speaking || _slip == null || corners == null || corners.Length < 4) return false;
            corners[0] = _slip.TransformPoint(new Vector3(-0.5f, -0.5f, 0f));
            corners[1] = _slip.TransformPoint(new Vector3(0.5f, -0.5f, 0f));
            corners[2] = _slip.TransformPoint(new Vector3(0.5f, 0.5f, 0f));
            corners[3] = _slip.TransformPoint(new Vector3(-0.5f, 0.5f, 0f));
            return true;
        }

        private float _speechStarted;

        /// <summary>The middle of the speech slip in world space (or the head, when nothing is being said).</summary>
        public Vector3 SpeechCentre => Speaking && _slip != null ? _slip.position : HeadTop;

        /// <summary>0 = flat on the page, 1 = standing. Driven by the creation sequence.</summary>
        public void SetStandUp(float k) => _stand = Mathf.Clamp01(k);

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

            ShowCaption(true);
            _caption.text = words.Trim();
            _caption.ForceMeshUpdate();
            // Fit the slip to the words as laid out (after auto-size): the glyphs' bounds, never less than the
            // rendered lines' height, plus a paper margin all round, just behind the text.
            var b = _caption.textBounds;
            var height = Mathf.Max(b.size.y, _caption.renderedHeight);
            var width = Mathf.Max(b.size.x, Mathf.Min(_caption.renderedWidth, CaptionWidth));
            _slipSize = new Vector3(Mathf.Max(0.02f, width + SlipPadX * 2f), Mathf.Max(0.014f, height + SlipPadY * 2f), 0.0008f);
            if (_slip != null) _slip.localPosition = new Vector3(b.center.x, b.center.y, 0.0015f);
            _slipBottom = b.center.y - _slipSize.y * 0.5f;
            _slipCentreX = b.center.x;
            _slipClear = RoofsAround();
            // The slip hangs away from the middle of the island, and keeps that side while it shows.
            var cam = Camera.main;
            _speechSide = SpeechSideFor(transform.position, _island.transform.position, cam != null ? cam.transform : null);
            _slipRollSet = -1f;
            _alphaSet = -1f;
            _speechUntil = Time.time + SpeechSeconds;
            _speechStarted = Time.time;
            if (cam != null) PlaceSpeech(cam);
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

        private void HideSpeech()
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
        /// Hangs the slip above the head and to the side, facing the player, and runs the thread from the top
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
            var anchor = head + up * (SlipLift + _slipClear) + right * (_speechSide * (half + SlipAside));
            var away = anchor - cam.transform.position;
            var rot = away.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(away, up) : _caption.transform.rotation;
            _caption.transform.SetPositionAndRotation(anchor - rot * new Vector3(_slipCentreX, _slipBottom, 0f), rot);

            if (_thread == null) return;
            var from = head + up * 0.001f;
            var to = anchor - right * (_speechSide * Mathf.Max(0f, half - 0.006f));
            var d = to - from;
            var length = d.magnitude;
            if (length < 1e-5f) return;
            var scale = transform.lossyScale.x > 1e-6f ? 1f / transform.lossyScale.x : 1f;
            _thread.SetPositionAndRotation(from + d * 0.5f, Quaternion.FromToRotation(Vector3.up, d / length));
            _thread.localScale = new Vector3(0.001f * scale, length * scale, 0.001f * scale);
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
            _exclaim = text.transform;
            _exclaimText = text;
            _exclaimPop = new CoreSpring(0f, 0f, CoreSpring.Paper);
            _exclaim.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (State == null || _island == null) return;
            float dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            var target = _island.CellToLocal(State.Cell) + Vector3.up * _island.TopY;
            var p = transform.localPosition;
            // A villager the giant is looking at (or one choosing a whisper) stops where they stand to look
            // back; once let go they walk on to wherever their day has taken them in the meantime.
            var holding = _watched || _listening;
            if (holding) target = new Vector3(p.x, target.y, p.z);
            else
            {
                // Several in one cell (at a door, at the well) each take their own place in it, clear of the walls.
                target += SlotInCell();
                target = OutsideBuildings(target);
            }
            var next = new Vector3(CoreMotion.Damp(p.x, target.x, 8f, dt), target.y, CoreMotion.Damp(p.z, target.z, 8f, dt));
            next = KeepApart(next, holding);
            next = OutsideBuildings(next);
            if ((next - p).sqrMagnitude > 1e-12f) transform.localPosition = next;

            var flat = new Vector3(target.x - next.x, 0f, target.z - next.z);
            // Walking is judged by speed, so one standing a step aside for a neighbour doesn't bob on the spot.
            var step = new Vector3(next.x - p.x, 0f, next.z - p.z);
            bool moving = !holding && flat.sqrMagnitude > 1e-6f && step.sqrMagnitude > (0.004f * dt) * (0.004f * dt);
            var cam = Camera.main;
            var glancing = Time.time < _glanceUntil;
            if ((_watched || _listening || glancing || Time.time < _waveUntil) && cam != null)
            {
                var toCam = transform.parent.InverseTransformPoint(cam.transform.position) - next;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 1e-6f) Turn(Quaternion.LookRotation(toCam), glancing && !_watched ? 8f : 12f, dt);
            }
            else if (moving)
            {
                Turn(Quaternion.LookRotation(flat), 10f, dt);
            }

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
                if (squash != _bodySquashSet)
                {
                    var w = 1f / Mathf.Sqrt(squash);
                    _body.localScale = new Vector3(s * w, s * squash, s * 1.4f * w);
                    _bodySquashSet = squash;
                }
            }
            var stand = Mathf.Max(0.001f, _stand);
            if (stand != _standSet) { transform.localScale = new Vector3(1f, stand, 1f); _standSet = stand; }
            // Still lying flat in the ink: nothing shows (a flattened hat or rod reads as a stray speck on the page).
            var bodyShown = _stand > 0.03f;
            if (_body != null && bodyShown != _bodyShown) { _body.gameObject.SetActive(bodyShown); _bodyShown = bodyShown; }
            if (bodyShown) PoseLimbs(_bob, moving ? 1f : 0f, Time.time < _waveUntil ? 1f : 0f);

            UpdateExclaim(cam, dt);

            if (_caption != null)
            {
                var visible = Time.time < _speechUntil && _stand > 0.99f;
                var a = visible ? Mathf.Clamp01((_speechUntil - Time.time) / 0.5f) : 0f;
                ShowCaption(a > 0f);
                if (a > 0f)
                {
                    if (Mathf.Abs(a - _alphaSet) > 0.004f || (a >= 1f && _alphaSet < 1f)) { _caption.alpha = a; _alphaSet = a; }
                    // The slip can't fade (it is opaque paper), so it rolls up as the words fade.
                    var roll = Mathf.SmoothStep(0f, 1f, a * 2f);
                    if (_slip != null && roll != _slipRollSet)
                    {
                        _slip.localScale = new Vector3(_slipSize.x, _slipSize.y * roll, _slipSize.z);
                        _slipRollSet = roll;
                    }
                    if (cam != null) PlaceSpeech(cam);
                }
            }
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
            _exclaim.SetPositionAndRotation(at, away.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(away, up) : _exclaim.rotation);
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
        /// a held villager never steps. Only villagers that have stood up count.
        /// </summary>
        private Vector3 KeepApart(Vector3 at, bool holding)
        {
            if (holding || _stand < 0.5f) return at;
            var min = _figure * Apart;
            var me = All.IndexOf(this);
            for (var i = 0; i < All.Count; i++)
            {
                var v = All[i];
                if (v == null || v == this || v._island != _island || v._stand < 0.5f) continue;
                var o = v.transform.localPosition;
                var share = v._watched || v._listening ? 1f : 0.5f;
                Crowding.Separate(at.x, at.z, o.x, o.z, min, share, me < i ? -1 : 1, out var sx, out var sz);
                at.x += sx;
                at.z += sz;
            }
            return at;
        }

        private void Turn(Quaternion to, float rate, float dt)
        {
            var from = transform.localRotation;
            if (Quaternion.Angle(from, to) < 0.05f) return;
            transform.localRotation = Quaternion.Slerp(from, to, 1f - Mathf.Exp(-rate * dt));
        }
    }
}
