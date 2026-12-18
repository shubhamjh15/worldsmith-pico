using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Worldsmith.Core.Chronicle;
using SeedCardLayout = Worldsmith.Core.Design.SeedCardLayout;
using ViewBand = Worldsmith.Core.Design.ViewBand;
using Motion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.World;

namespace Worldsmith.Book
{
    /// <summary>
    /// The open atlas on the table. Left page: the seed written in ink during creation, prompts and errors
    /// on the blank page, and the chronicle when reading, with a footer for the title, notes and the day.
    /// Right page: ink that bleeds out into the world's own coastline while the director thinks and the
    /// island forms, then dries to a thin outline on the page beneath the risen island, and the seed cards,
    /// propped up on the page in a column (never past its edges, never over the left page's words). The island itself rises from the right page and fits inside it, so
    /// the left page's text is never covered. Beside the book stand an ink pot and the red quill (pinch to
    /// write); two ribbon bookmarks come out of the left page, "New page" and "Chronicle", so the book can
    /// always be reached even while a world covers the right page. Turning a chronicle page swings a paper
    /// leaf over the spine. A soft contact shadow under the book sets it down on the table.
    /// Built from primitives so it works before art lands; art can replace the meshes without code changes.
    /// </summary>
    public sealed class BookView : MonoBehaviour
    {
        /// <summary>HandTargetable id of the ribbon bookmark (kind Book). A pinch on it can be routed to a new world.</summary>
        public const string NewPageId = "new-page";
        /// <summary>HandTargetable id of the "Chronicle" ribbon bookmark (kind Book): a pinch opens or closes the chronicle.</summary>
        public const string ChronicleId = "chronicle";
        /// <summary>HandTargetable id of the "Comfort" ribbon bookmark (kind Book): a pinch turns the comfort setting on or off.</summary>
        public const string ComfortId = "comfort";
        /// <summary>HandTargetable id of the pages and the cover (kind Book).</summary>
        public const string AtlasId = "atlas";
        /// <summary>How long a chronicle page takes to turn, in seconds.</summary>
        public const float PageTurnSeconds = 0.55f;
        /// <summary>
        /// How long the leaf takes to lift off the right page and fold over to the left when a new page opens. At 0.4 s the
        /// turn ended at 0.30 s (it lands at 93% of its ease) and its middle, the old island on its edge, passed in four
        /// frames (round 21, 2589 to 2593): too quick to read as a page being turned with a world riding on it.
        /// </summary>
        public const float NewPageTurnSeconds = 0.65f;

        /// <summary>A chronicle page has started to turn (the leaf lifts). Hook a page sound here if the caller doesn't play one.</summary>
        public event System.Action PageTurned;

        /// <summary>
        /// True while a book is showing its chronicle. The coach's hint slip (CoachView) stays down while it is, so no
        /// leftover hint ghosts on the page the player is reading.
        /// </summary>
        public static bool ChronicleOpen { get; private set; }

        /// <summary>Raised when a chronicle opens or turns a page: anything lying over the pages should clear away.</summary>
        public static event System.Action ChronicleShown;
        /// <summary>How long a note from ShowNote stays in the footer before it fades.</summary>
        public const float NoteSeconds = 6f;

        [Tooltip("Width of one page in metres.")]
        public float pageWidth = 0.36f;
        public float pageDepth = 0.46f;
        public Material paperMaterial;
        public Material inkMaterial;

        // Type sizes (TextMeshPro world units: 0.1 = a 10 mm em). Body copy is book-sized at arm's length.
        private const float BodySize = 0.29f;
        private const float FooterSize = 0.17f;
        private const float HelpSize = 0.18f;   // round 21: at 0.15 the hint read as fine print in the film
        private const float DaySize = 0.15f;
        // The world's name in the footer is set on one line, shrunk to as little as this share of FooterSize rather than
        // wrapped: round 12's film broke "Lanterns of the Long Dune" as "Lanterns of the Long / Dune", an orphan whose first
        // line rose under the help line above it. Only a name too long to fit even this small wraps (SetFooter).
        private const float FooterLeast = 0.75f;
        private const float PageTop = 0.02f;   // the pages are 2 cm blocks
        private const float TextLift = 0.001f; // text floats a hair above the paper

        /// <summary>Where the island should sit: the middle of the right page.</summary>
        public Transform IslandAnchor { get; private set; }

        private TextMeshPro _left;
        private TextMeshPro _leftFooter;
        private TextMeshPro _note;
        private TextMeshPro _noteRight;
        private TextMeshPro _title;     // the world's name, under its island on the right page, like a plate under a model
        private TextMeshPro _help;
        private TextMeshPro _day;
        private TextMeshPro _folio;     // the chronicle's page count, centred in the footer while reading
        private Collider _rightPageHit;
        private bool _living;

        /// <summary>True while a world stands on the right page (see SetLiving).</summary>
        public bool IsLiving => _living;
        private Vector2 _leftSize;
        private Transform _ink;          // the wash of ink, the island's coastline filled in
        private Transform _inkLine;      // the same coastline as a 4 mm outline, left on the page under the island
        private MeshFilter _inkFilter, _inkLineFilter;
        private Renderer _inkRenderer, _inkLineRenderer;
        private int _inkKey;
        private bool _inkKeyed;          // _inkKey names a coastline (otherwise the ink is a plain blot)
        private float _inkSize, _inkFill, _inkLine01; // targets: footprint 0..1 of the island, fill and outline opacity 0..1
        private Color _inkTint, _inkTintTarget;
        private float _inkFillSet = -1f, _inkLineSet = -1f;
        private bool _inkMeshKeyed;      // the meshes on the two ink renderers are this coastline's
        private int _inkMeshKey;
        private float _inkMeshInner;
        private Transform _shadow;
        private float _shadowOpenSet = -1f;
        private Color _inkTintSet;
        private float _inkScaleSet = -1f, _inkLineScaleSet = -1f, _inkRevealSet = -1f, _inkDrySet = -1f;
        private float _thinkingInk;      // how far the ink had spread while thinking: creation carries on from there
        private int _thinkingLetters;    // how much of the sentence was already written while thinking
        private float _thinkingUnseen;   // seconds of the thinking spent with the words held under a new page's leaf
        private IslandBuilder _island;
        private Transform _leafPivot;
        private float _turn = -1f;       // seconds into a page turn, or < 0 when no page is turning
        private bool _turnBack;
        private bool _turnSwapped;
        private int _turnTo;
        private float _newLeaf = -1f;    // seconds into a new page's turn (TurnToNewPage), or < 0 when none is turning
        private Renderer _leafPaper;
        // What the new page's leaf carries over (LiftOldPage): the last world, its inked coast, and the left page's words as
        // they stood, until the leaf passes upright. Round 12 (V5): the page cleared first and a blank leaf turned.
        private Transform _oldPage;      // on the leaf: the world and its coast
        private Transform _oldWorld;     // the world itself, under _oldPage
        private readonly List<GameObject> _oldWords = new List<GameObject>(); // copies of the left page's words, lying where they were
        private readonly List<GameObject> _wordsHeld = new List<GameObject>(); // the new page's own words and seed cards, out of sight until then
        private bool _holdingNewPage;    // a new page's leaf hasn't landed: what the new page lays out waits (_wordsHeld)
        private float _creationUnseen;   // seconds of the creation's writing spent with the words held under a new page's leaf
        private float _creationLastT = -1f;
        private Transform _cover;
        private Transform _feather;
        private TextMeshPro _comfortLabel, _newPageLabel, _chronicleLabel;
        private Quaternion _featherRest;
        private float _featherAway;  // how far the quill has given way to the coast quill (0 in its pot, 1 gone)
        private float _open;          // 0 closed, 1 open
        private float _openTarget;
        private float _thinking;      // seconds spent thinking, for the pulsing ink
        private bool _isThinking;
        private float _noteUntil;
        private float _noteShown;
        private float _noteApplied = -1f;
        private readonly List<CardView> _cards = new List<CardView>();
        // When the cards on show put themselves away (a passing note); below zero, they wait for a pinch.
        private float _cardsUntil = -1f;
        private List<ChroniclePage> _pages;
        private int _page;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int DryId = Shader.PropertyToID("_Dry");

        private Material Paper => paperMaterial != null ? paperMaterial : FolioMaterials.Paper;

        private void Awake()
        {
            // Both typefaces and their common glyphs, before the first page is shown.
            FolioType.Prewarm();
            Build();
        }

        private void Build()
        {
            var spine = new GameObject("Book").transform;
            spine.SetParent(transform, false);

            var left = MakeSlab("Left page", spine, new Vector3(-pageWidth * 0.5f, PageTop * 0.5f, 0f), new Vector3(pageWidth, PageTop, pageDepth), FolioPalette.Paper);
            var right = MakeSlab("Right page", spine, new Vector3(pageWidth * 0.5f, PageTop * 0.5f, 0f), new Vector3(pageWidth, PageTop, pageDepth), FolioPalette.Paper);
            // Both pages are the atlas: once a world stands on the right page, the left one still answers.
            // While a world is living the right page's target is switched off (SetLiving), so taps aimed
            // at the island never land on the page beneath it.
            BookTarget(left.gameObject, AtlasId, "the atlas");
            BookTarget(right.gameObject, AtlasId, "the atlas");
            _rightPageHit = right.GetComponent<Collider>();

            _cover = MakeSlab("Cover", spine, Vector3.zero, new Vector3(pageWidth, 0.012f, pageDepth), FolioPalette.Ink);
            _cover.GetComponent<Collider>().enabled = true;
            // A little larger than the pages, so the binding frames them when the book lies open.
            _cover.localScale = new Vector3(pageWidth * 1.04f, 0.012f, pageDepth * 1.05f);
            BookTarget(_cover.gameObject, AtlasId, "the atlas");
            // And the back cover, under the right page block, so the open book lies on a whole binding: round 20's judges saw
            // the dark edge run under the left half of the book only and stop, the book reading as a broken slab.
            var back = MakeSlab("Cover (back)", spine, new Vector3(pageWidth * 0.5f, -0.007f, 0f), new Vector3(pageWidth, 0.012f, pageDepth), FolioPalette.Ink);
            back.localScale = new Vector3(pageWidth * 1.04f, 0.012f, pageDepth * 1.05f);
            // Nothing to pinch: a hand aimed at the island's rim must not land on it under the right page.
            back.GetComponent<Collider>().enabled = false;

            BuildQuill(spine);
            // Ribbons differ by colour (colour-blind-safe: brick, blue, ochre) and by the cut of the tail
            // (square, forked, pointed), so they never depend on telling red from green.
            _newPageLabel = BuildBookmark(spine, -pageWidth * 0.9f, NewPageId, "a new page", "New page", FolioPalette.RibbonNewPage, -6f, RibbonEnd.Square);
            _chronicleLabel = BuildBookmark(spine, -pageWidth * 0.6f, ChronicleId, "the chronicle", "Chronicle", FolioPalette.RibbonChronicle, 5f, RibbonEnd.Fork);
            _comfortLabel = BuildBookmark(spine, pageWidth * 0.85f, ComfortId, "the comfort ribbon", ComfortTag(Comfort.Enabled),
                                          FolioPalette.RibbonComfort, 4f, RibbonEnd.Point);
            Comfort.Changed += OnComfortChanged;
            BuildContactShadow(spine);
            BuildLeaf(spine);

            // Left page: body text above, a footer row (title or page count, and the day) along the front edge.
            var textWidth = pageWidth * 0.82f;
            var bodyTop = pageDepth * 0.5f - 0.025f;
            var bodyBottom = -pageDepth * 0.5f + 0.115f; // clear of the help line above the footer
            _leftSize = new Vector2(textWidth, bodyTop - bodyBottom);
            _left = MakeText("Left text", spine, new Vector3(-pageWidth * 0.5f, PageTop + TextLift, (bodyTop + bodyBottom) * 0.5f), _leftSize, BodySize);

            var footerZ = -pageDepth * 0.5f + 0.05f;
            var mainWidth = textWidth * 0.74f;
            var dayWidth = textWidth * 0.24f;
            var leftEdge = -pageWidth * 0.5f - textWidth * 0.5f;
            var rightEdge = -pageWidth * 0.5f + textWidth * 0.5f;
            _leftFooter = MakeText("Left footer", spine, new Vector3(leftEdge + mainWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(mainWidth, 0.06f), FooterSize);
            _leftFooter.color = FolioPalette.InkDim;
            _leftFooter.alignment = TextAlignmentOptions.BottomLeft;

            _day = MakeText("Day", spine, new Vector3(rightEdge - dayWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(dayWidth, 0.06f), DaySize);
            _day.SmallCaps();
            _day.color = FolioPalette.InkDim;
            _day.alignment = TextAlignmentOptions.BottomRight;

            // The chronicle's page count: small capitals like the day, in the middle of the footer, so the
            // bottom-left corner never stacks a page count under the help line.
            var folioWidth = textWidth * 0.4f;
            _folio = MakeText("Folio", spine, new Vector3(-pageWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(folioWidth, 0.06f), DaySize);
            _folio.SmallCaps();
            _folio.color = FolioPalette.InkDim;
            _folio.alignment = TextAlignmentOptions.Bottom;
            _folio.textWrappingMode = TextWrappingModes.NoWrap;

            // Gesture help sits on its own line above the footer, with a clear line of paper between them, so the
            // footer stays a short title or page count.
            _help = MakeText("Help", spine, new Vector3(-pageWidth * 0.5f, PageTop + TextLift, footerZ + 0.042f), new Vector2(textWidth, 0.03f), HelpSize);
            _help.color = FolioPalette.InkDim;
            _help.fontStyle = FontStyles.Italic;
            _help.alignment = TextAlignmentOptions.BottomLeft;
            _help.textWrappingMode = TextWrappingModes.NoWrap;
            // One line that shrinks to fit, so a long hint never stops mid-word at the page edge.
            _help.enableAutoSizing = true;
            _help.fontSizeMin = HelpSize * 0.75f;
            _help.fontSizeMax = HelpSize;
            _help.overflowMode = TextOverflowModes.Overflow;

            // The world's name stands under its island, along the right page's front edge, centred like a plate under a
            // model. It used to sit in the left page's footer corner, half a book from the world it names, so the film's
            // last shot could hold the name or the island at a readable size but not both (round 19, V1: the name 3% of
            // the frame at the lower left, the island at the right, two thirds of the frame empty page between them).
            _title = MakeText("World name", spine, new Vector3(pageWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(textWidth, 0.06f), FooterSize);
            _title.color = FolioPalette.InkDim;
            _title.alignment = TextAlignmentOptions.Bottom;

            // A note shows on both pages' footers, so it's seen whichever page the player is looking at.
            _note = MakeText("Note", spine, new Vector3(-pageWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(textWidth, 0.06f), FooterSize);
            _noteRight = MakeText("Note (right page)", spine, new Vector3(pageWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(textWidth, 0.06f), FooterSize);
            foreach (var note in new[] { _note, _noteRight })
            {
                note.color = Color.Lerp(FolioPalette.Accent, FolioPalette.Ink, 0.35f);
                note.fontStyle = FontStyles.Italic;
                note.alignment = TextAlignmentOptions.BottomLeft;
                note.alpha = 0f;
            }

            // The ink that bleeds into a coastline, lying just on the right page under the island: a wash
            // that grows to the island's own coast, and the outline it dries to. See-through paper, so the
            // ink is a wash rather than a black cut-out (see FolioMaterials.SeeThrough).
            var wash = FolioMaterials.SeeThrough != null ? FolioMaterials.SeeThrough : (inkMaterial != null ? inkMaterial : Paper);
            _ink = MakeInk("Ink", spine, wash, PageTop + 0.0003f, out _inkFilter, out _inkRenderer);
            _inkLine = MakeInk("Ink outline", spine, wash, PageTop + 0.00045f, out _inkLineFilter, out _inkLineRenderer);
            _inkTint = _inkTintTarget = InkTint(FolioPalette.Glow);
            SetInk(0f);

            IslandAnchor = new GameObject("Island anchor").transform;
            IslandAnchor.SetParent(spine, false);
            IslandAnchor.localPosition = new Vector3(pageWidth * 0.5f, PageTop, 0f);

            ShowClosed();
        }

        private Transform MakeInk(string name, Transform spine, Material material, float y, out MeshFilter filter, out Renderer renderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(spine, false);
            go.transform.localPosition = new Vector3(pageWidth * 0.5f, y, 0f);
            filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = PaperMeshes.Blot;
            var r = go.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // see-through: no shadow pass
            r.receiveShadows = false;
            renderer = r;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>
        /// A soft contact shadow under the whole book: a few stacked, slightly smaller rounded washes of ink,
        /// each faint, so the darkness falls off toward the edge like a real shadow on a table, about 0.35 at
        /// the middle. Lies just under the open cover, 1.1 times the book's footprint; casts nothing.
        /// </summary>
        private void BuildContactShadow(Transform spine)
        {
            var material = FolioMaterials.SeeThrough;
            if (material == null) return;
            const int layers = 5;
            const float perLayer = 0.083f; // 1 - (1 - 0.083)^5 = 0.35 where all five overlap
            var width = pageWidth * 2.08f * 1.1f;
            var depth = pageDepth * 1.05f * 1.1f;
            var mesh = PaperMeshes.Plinth; // a rounded square of unit footprint (about 1.06 across)
            _shadow = new GameObject("Contact shadow").transform;
            _shadow.SetParent(spine, false);
            for (var i = 0; i < layers; i++)
            {
                var k = Mathf.Lerp(1f, 0.84f, i / (float)(layers - 1));
                var go = new GameObject("Shadow layer");
                go.transform.SetParent(_shadow, false);
                go.transform.localScale = new Vector3(width * k / 1.06f, 0.0001f, depth * (1f - (1f - k) * 1.6f) / 1.06f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var c = FolioPalette.Ink;
                c.a = perLayer;
                Tint(r, c);
            }
        }

        /// <summary>The leaf that swings over the spine when a chronicle page turns; hidden at rest.</summary>
        private void BuildLeaf(Transform spine)
        {
            _leafPivot = new GameObject("Page leaf").transform;
            _leafPivot.SetParent(spine, false);
            _leafPivot.localPosition = new Vector3(0f, PageTop + 0.0004f, 0f);
            // Just under the text when it lies flat, so a lifting leaf never hides a line it rests on.
            var leaf = Piece("Leaf", _leafPivot, PaperMeshes.Box, new Vector3(-pageWidth * 0.49f, 0f, 0f), Quaternion.identity,
                             new Vector3(pageWidth * 0.98f, 0.0006f, pageDepth * 0.97f), FolioPalette.Paper, shadows: false);
            _leafPaper = leaf.GetComponent<Renderer>();
            // Its back: round 14 (V5, 1:29.3, 1:33.7) turned one unshaded cream past upright, so for two frames the book was a
            // single bent cream shape. A sheet a shade darker (LeafBackShade) lies on the face hidden as the turn starts,
            // inked round its three free edges; PlaceLeafBack puts it on the right face for the way the leaf turns.
            var w = pageWidth * 0.98f;
            var d = pageDepth * 0.97f;
            var back = FolioPalette.Paper * LeafBackShade;
            back.a = 1f;
            _leafBack = new GameObject("Leaf back").transform;
            _leafBack.SetParent(_leafPivot, false);
            Piece("Back", _leafBack, PaperMeshes.Box, new Vector3(-w * 0.5f, 0.00025f, 0f), Quaternion.identity,
                  new Vector3(w - 0.001f, 0.0001f, d - 0.001f), back, shadows: false);
            var line = LeafEdgeLine;
            Piece("Back edge", _leafBack, PaperMeshes.Box, new Vector3(-w + line, 0.00034f, 0f), Quaternion.identity,
                  new Vector3(line, 0.00004f, d - line), FolioPalette.InkDim, shadows: false);
            foreach (var side in new[] { -1f, 1f })
                Piece("Back edge", _leafBack, PaperMeshes.Box, new Vector3(-w * 0.5f, 0.00034f, side * (d * 0.5f - line)), Quaternion.identity,
                      new Vector3(w, 0.00004f, line), FolioPalette.InkDim, shadows: false);
            _leafPivot.gameObject.SetActive(false);
        }

        /// <summary>How much darker the leaf's back is than its front (12%), and the width of the ink line round it, metres.</summary>
        private const float LeafBackShade = 0.88f, LeafEdgeLine = 0.0012f;
        private Transform _leafBack;

        /// <summary>
        /// Puts the leaf's darker back on the face the reader can't see as the turn starts: its top (+y) for a leaf lifting
        /// off the right page (a new page, a chronicle turn forward), its underside for one lifting off the left (a turn back).
        /// </summary>
        private void PlaceLeafBack(bool underside)
        {
            if (_leafBack == null) return;
            _leafBack.localScale = new Vector3(1f, underside ? -1f : 1f, 1f);
        }

        /// <summary>
        /// An ink pot standing beside the left page with the red quill in it: pinch the quill to write.
        /// Built from folded-paper meshes and the paper material, tinted, so it matches the island.
        /// </summary>
        private void BuildQuill(Transform spine)
        {
            var root = new GameObject("Quill").transform;
            root.SetParent(spine, false);
            root.localPosition = new Vector3(-pageWidth - 0.045f, 0f, pageDepth * 0.15f);
            var hit = root.gameObject.AddComponent<BoxCollider>(); // generous: the quill is thin
            hit.center = new Vector3(-0.012f, 0.09f, 0f);
            hit.size = new Vector3(0.08f, 0.19f, 0.07f);
            var target = root.gameObject.AddComponent<HandTargetable>();
            target.kind = TargetKind.Quill;
            target.displayName = "the quill";

            Piece("Ink pot", root, PaperMeshes.InkPot, Vector3.zero, Quaternion.identity, new Vector3(0.046f, 0.05f, 0.046f),
                  Color.Lerp(FolioPalette.Ink, FolioPalette.InkDim, 0.2f), shadows: true);
            // A little ink shows at the mouth of the pot.
            Piece("Ink", root, PaperMeshes.Blot, new Vector3(0f, 0.0405f, 0f), Quaternion.identity, new Vector3(0.017f, 0.0008f, 0.017f),
                  FolioPalette.Ink, shadows: false);

            _feather = new GameObject("Feather").transform;
            _feather.SetParent(root, false);
            _feather.localPosition = new Vector3(0f, 0.03f, 0f);
            _featherRest = Quaternion.Euler(-14f, 25f, 18f); // leans out and back, as a quill rests in a pot
            _feather.localRotation = _featherRest;
            Piece("Vane", _feather, PaperMeshes.Feather, Vector3.zero, Quaternion.identity, new Vector3(0.15f, 0.15f, 0.15f),
                  FolioPalette.Accent, shadows: true);
            Piece("Shaft", _feather, PaperMeshes.Box, new Vector3(0f, 0.055f, 0f), Quaternion.identity, new Vector3(0.0025f, 0.15f, 0.0025f),
                  FolioPalette.Paper, shadows: false);
        }

        /// <summary>
        /// A ribbon bookmark tucked into the left page, coming out of its front edge and lying on the table
        /// with a small paper tag that names it ("New page", "Chronicle"). Each is a Book target outside the
        /// island, so the book's gestures stay reachable while a world covers the right page.
        /// </summary>
        private enum RibbonEnd { Square, Fork, Point }

        private TextMeshPro BuildBookmark(Transform spine, float x, string id, string displayName, string tag, Color ribbon, float yawDegrees,
                                          RibbonEnd end)
        {
            var root = new GameObject("Bookmark " + tag).transform;
            root.SetParent(spine, false);
            root.localPosition = new Vector3(x, 0f, -pageDepth * 0.5f);
            var hit = root.gameObject.AddComponent<BoxCollider>();
            hit.center = new Vector3(0f, 0.012f, -0.05f);
            hit.size = new Vector3(0.09f, 0.03f, 0.1f);
            BookTarget(root.gameObject, id, displayName);

            // Down the front edge of the page block, then along the table.
            Piece("Ribbon edge", root, PaperMeshes.Box, new Vector3(0f, PageTop * 0.5f + 0.0005f, -0.0008f), Quaternion.identity,
                  new Vector3(0.016f, PageTop - 0.001f, 0.0012f), ribbon, shadows: false);
            Piece("Ribbon", root, PaperMeshes.Box, new Vector3(0f, 0.0006f, -0.026f), Quaternion.identity,
                  new Vector3(0.016f, 0.0012f, 0.052f), ribbon, shadows: false);

            var yaw = Quaternion.Euler(0f, yawDegrees, 0f);
            var tagAt = new Vector3(0.004f, 0.0014f, -0.068f);
            Piece("Tag", root, PaperMeshes.Box, tagAt, yaw, new Vector3(TagSize.x, 0.0016f, TagSize.y), FolioPalette.Paper, shadows: false);
            // The words sit inside the tag with a margin all round, on one line that shrinks until it fits
            // ("Comfort: off" used to run past the tag's edge onto the table and read "Comfort: of").
            var label = MakeText("Tag label", root, tagAt + new Vector3(0f, 0.0011f, 0f), TagSize - new Vector2(2f * TagMargin, 2f * TagMargin), 0.13f);
            label.transform.localRotation = yaw * Quaternion.Euler(90f, 0f, 0f);
            label.alignment = TextAlignmentOptions.Center;
            label.fontStyle = FontStyles.Italic;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.FitInside(0.5f);
            label.text = tag;

            // The tail shows past the tag: cut square, forked like a swallow's tail, or to a point.
            var tail = new Vector3(0f, 0.0006f, -0.093f);
            switch (end)
            {
                case RibbonEnd.Square:
                    Piece("Ribbon tail", root, PaperMeshes.Box, tail, Quaternion.identity, new Vector3(0.016f, 0.0012f, 0.016f), ribbon, shadows: false);
                    break;
                case RibbonEnd.Fork:
                    Piece("Ribbon tail L", root, PaperMeshes.Box, tail + new Vector3(-0.004f, 0f, -0.002f), Quaternion.Euler(0f, -22f, 0f),
                          new Vector3(0.0065f, 0.0012f, 0.02f), ribbon, shadows: false);
                    Piece("Ribbon tail R", root, PaperMeshes.Box, tail + new Vector3(0.004f, 0f, -0.002f), Quaternion.Euler(0f, 22f, 0f),
                          new Vector3(0.0065f, 0.0012f, 0.02f), ribbon, shadows: false);
                    break;
                default:
                    Piece("Ribbon tail", root, PaperMeshes.Box, tail + new Vector3(0f, 0f, 0.002f), Quaternion.identity,
                          new Vector3(0.016f, 0.0012f, 0.012f), ribbon, shadows: false);
                    Piece("Ribbon point", root, PaperMeshes.Box, tail + new Vector3(0f, 0f, -0.004f), Quaternion.Euler(0f, 45f, 0f),
                          new Vector3(0.0113f, 0.0012f, 0.0113f), ribbon, shadows: false);
                    break;
            }
            return label;
        }

        // A ribbon's paper tag, and the margin its label keeps inside it, metres.
        private static readonly Vector2 TagSize = new Vector2(0.085f, 0.036f);
        private const float TagMargin = 0.004f;

        private static string ComfortTag(bool on) => on ? "Comfort: on" : "Comfort: off";

        private void OnComfortChanged(bool on)
        {
            if (_comfortLabel != null) _comfortLabel.text = ComfortTag(on);
        }

        private void OnDestroy()
        {
            Comfort.Changed -= OnComfortChanged;
            if (_reading) ChronicleOpen = false;
        }

        /// <summary>The world position of a ribbon's paper tag (NewPageId, ChronicleId or ComfortId), for pointing at it.</summary>
        public bool TryGetRibbon(string id, out Vector3 at)
        {
            var label = id == NewPageId ? _newPageLabel : id == ChronicleId ? _chronicleLabel : id == ComfortId ? _comfortLabel : null;
            at = label != null ? label.transform.position : transform.position;
            return label != null;
        }

        // ---- states -------------------------------------------------------------------------------

        /// <summary>The look-to-pick hint, on the help line of the blank page while no hands or controllers are seen.</summary>
        public const string LookHint = "Looking at a card for 2 seconds picks it.";

        /// <summary>Shows or clears <see cref="LookHint"/> on the help line; it never replaces another help text.</summary>
        public void SetLookHint(bool on)
        {
            if (_help == null) return;
            if (on && string.IsNullOrEmpty(_help.text)) _help.text = LookHint;
            else if (!on && _help.text == LookHint) _help.text = "";
        }

        public void ShowClosed()
        {
            _openTarget = 0f;
            _left.text = "";
            _leftFooter.text = "";
            _title.text = "";
            SetFolio("");
            _help.text = "";
            SetReading(false);
            SetDay(0);
            ClearCards();
            _newLeaf = -1f;
            StopTurn();
            DropOldPage(); // a new page's turn cut short: nothing stays held out of sight
            SetLiving(false);
            _inkKeyed = false;
            SetInk(0f);
        }

        /// <summary>
        /// True while a world stands on the right page: the right page stops being a target (taps aimed at
        /// the island must land on the island), and the left page's atlas still answers. Called by the
        /// Show* states; public so the app can force it.
        /// </summary>
        public void SetLiving(bool living)
        {
            _living = living;
            if (_rightPageHit != null) _rightPageHit.enabled = !living;
        }

        public void ShowBlankPage(IList<string> seedCards, string error)
        {
            _openTarget = 1f;
            _isThinking = false;
            _pages = null;
            SetReading(false);
            _inkKeyed = false; // the last world's coast is gone with it
            SetInk(0f);
            SetDay(0);
            _left.fontStyle = FontStyles.Italic;
            _left.maxVisibleCharacters = 99999;
            _left.text = string.IsNullOrEmpty(error)
                ? "Write one sentence, and a world will rise from it.\n\nPinch a card on the right, or pinch the red quill to write your own."
                : "This world wouldn't open. Pick a card to grow one that's ready.";
            _left.color = string.IsNullOrEmpty(error) ? FolioPalette.InkDim : FolioPalette.Accent;
            _leftFooter.text = "";
            _title.text = "";
            SetFolio("");
            _help.text = "";
            StopTurn();
            SetLiving(false);
            // Seed cards stand on the right page, each its own card to read and pinch, clear of the left page's words.
            LayCardsOnPage(seedCards, IslandAnchor);
        }

        public void ShowThinking(string seed)
        {
            ClearCards();
            _isThinking = true;
            _thinking = 0f;
            _left.fontStyle = FontStyles.Normal;
            _left.color = FolioPalette.Ink;
            _left.text = seed;
            _left.maxVisibleCharacters = 0;
            _thinkingInk = 0f;
            _thinkingLetters = 0;
            _thinkingUnseen = 0f;
            _creationUnseen = 0f;
            _creationLastT = -1f;
            SetFooter("The ink is finding its shape…");
            _title.text = "";
            SetReading(false);
            SetFolio("");
            _help.text = "";
            StopTurn();
            SetLiving(false);
            // The ink takes the coastline this sentence will cut (the island keys its coast on the seed).
            if (!string.IsNullOrEmpty(seed)) KeyInk(IslandDressing.StableHash(seed), FolioPalette.Glow);
        }

        /// <summary>Called every frame of the creation moment.</summary>
        public void ShowCreation(CreationSequence sequence, float t)
        {
            _isThinking = false;
            // The sentence goes on from where the thinking left it, never typed twice. While a new page's leaf still turns
            // over it (its words held, TurnToNewPage), the writing waits, so it starts where the leaf lands rather than
            // showing a handful of letters at once (round 15, V4: "Isl" stood beside the upright leaf).
            if (_creationLastT < 0f || t < _creationLastT) _creationLastT = t;
            if (_holdingNewPage || _newLeaf >= 0f) _creationUnseen += t - _creationLastT;
            _creationLastT = t;
            _left.maxVisibleCharacters = Mathf.Max(_thinkingLetters, sequence.LettersVisible(t - _creationUnseen));
            if (!string.IsNullOrEmpty(_leftFooter.text)) _leftFooter.text = "";
            if (!string.IsNullOrEmpty(_title.text)) _title.text = "";
            // The ink bleeds out to the island's own coast, then, as the sheets fold up and the island
            // lifts away, the wash dries back to a thin outline of that coast on the page beneath it.
            var island = Island;
            if (island != null && island.HasCoast) KeyInk(island.CoastKey, island.CoastWash);
            var foldSpan = sequence.FoldUpEnd - sequence.InkBleedEnd;
            var dry = foldSpan > 1e-4f ? Mathf.Clamp01((t - sequence.InkBleedEnd) / foldSpan) : (t >= sequence.InkBleedEnd ? 1f : 0f);
            dry = CubicBezier.EaseInOut.Evaluate(dry);
            // The ink is already bleeding while the sentence is written, and never shrinks back from the
            // wash that breathed on the page while the world was being thought up.
            var bleed = sequence.InkBleed(t);
            _inkSize = Mathf.Max(bleed, _thinkingInk);
            _inkFill = 1f - dry;
            _inkLine01 = dry;
        }

        /// <summary>
        /// Sets the footer's line (the world's name, or the ink's note while it is thought up) on one line that shrinks to
        /// fit its box, down to FooterLeast of its size, so a name never breaks with one word left under the rest. A line
        /// that would need to be smaller still wraps, shrinking as before (FitInside), rather than end in an ellipsis.
        /// </summary>
        private void SetFooter(string text) => SetFooterLine(_leftFooter, text);

        /// <summary>The world's name under its island (the right page's plate), set like the footer: one line that shrinks to fit.</summary>
        private void SetTitle(string text) => SetFooterLine(_title, text);

        private static void SetFooterLine(TextMeshPro line, string text)
        {
            text ??= "";
            var width = line.rectTransform.sizeDelta.x;
            // TextMeshPro measures a line at its largest size (fontSizeMax: FooterSize) with nothing wrapped.
            var wide = text.Length == 0 ? 0f : line.GetPreferredValues(text).x;
            var oneLine = wide <= width / FooterLeast;
            line.textWrappingMode = oneLine ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
            line.fontSizeMin = FooterSize * (oneLine ? FooterLeast : 0.7f);
            line.text = text;
        }

        public void ShowLiving(string title)
        {
            _left.maxVisibleCharacters = 99999;
            SetFooter("");
            SetTitle(string.IsNullOrEmpty(title) ? "" : title);
            SetFolio("");
            SetReading(false);
            _help.text = "Pinch the Chronicle ribbon to read what they wrote.";
            ClearCards();
            StopTurn();
            SetLiving(true);
            DryInk();
        }

        /// <summary>The chronicle opens on a page with at least this many of the newest entries.</summary>
        public const int NewestOnChroniclePage = 3;

        public void ShowChronicle(ChronicleBook book)
        {
            _pages = book.Paginate(NewestOnChroniclePage); // opens on the latest three entries, the giant's deed among them
            _page = Mathf.Max(0, _pages.Count - 1); // open on the newest page
            StopTurn();
            SetLiving(true); // the world still stands on the right page
            SetReading(true);
            RenderPage();
        }

        /// <summary>
        /// Turns the chronicle by delta pages (negative turns back): a paper leaf swings over the spine over
        /// PageTurnSeconds, easing in and out, and the text changes as it passes upright. Raises PageTurned.
        /// </summary>
        public void NextChroniclePage(int delta)
        {
            if (_pages == null || _pages.Count == 0) return;
            if (_turn >= 0f) FinishTurn(); // a second swipe mid-turn lands the first page at once
            _newLeaf = -1f;
            DropOldPage();
            var to = Mathf.Clamp(_page + delta, 0, _pages.Count - 1);
            if (to == _page) return;
            _turnTo = to;
            _turnBack = delta < 0;
            _turnSwapped = false;
            _turn = 0f;
            if (_leafPivot != null)
            {
                _leafPivot.localRotation = Quaternion.Euler(0f, 0f, LeafAngle(0f));
                PlaceLeafBack(_turnBack);
                _leafPivot.gameObject.SetActive(true);
            }
            PageTurned?.Invoke();
            ChronicleShown?.Invoke();
        }

        /// <summary>Rotation of the leaf about the spine at eased progress e: turning back lifts the left
        /// page over to the right (0 to -180 degrees); turning forward brings the right one over to the left.</summary>
        private float LeafAngle(float e) => _turnBack ? -180f * e : -180f * (1f - e);

        private void FinishTurn()
        {
            if (_turn < 0f) return;
            if (!_turnSwapped) { _page = _turnTo; _turnSwapped = true; RenderPage(); }
            _turn = -1f;
            if (_leafPivot != null) _leafPivot.gameObject.SetActive(false);
        }

        /// <summary>Drops a turn in progress without changing the page (the chronicle closed or the book changed state).
        /// A new page's turn (TurnToNewPage) plays on: the seed given on the new page doesn't stop the page turning to it.</summary>
        private void StopTurn()
        {
            _turn = -1f;
            if (_leafPivot != null && _newLeaf < 0f) _leafPivot.gameObject.SetActive(false);
        }

        /// <summary>
        /// The page turns to a new one: the paper leaf lifts off the right page, where the last world stood, and folds over
        /// the spine onto the left over NewPageTurnSeconds, easing in and out. The pages beneath already show the new page.
        /// Call it after the page has cleared (the blank page's own state drops a chronicle turn). What LiftOldPage took up
        /// before the page cleared goes over on the leaf: the last world and its inked coast stand on the leaf as it lifts,
        /// and the left page's old words lie where they were, the new page's words and seed cards out of sight, until the
        /// leaf passes upright (OldPageGoesAt), when all of it clears and the new page shows. Round 12 (V5, 1:28.4 and 1:32.8): the
        /// world blinked off a frame before the leaf lifted, so the film turned a blank sheet.
        /// </summary>
        public void TurnToNewPage()
        {
            if (_leafPivot == null) { DropOldPage(); return; }
            _turn = -1f;
            _newLeaf = 0f;
            _leafPivot.localRotation = Quaternion.Euler(0f, 0f, -180f);
            PlaceLeafBack(false);
            _leafPivot.gameObject.SetActive(true);
            if (_oldPage != null)
            {
                // A hair above the leaf's paper, which lies over the right page now: the coast's ink isn't hidden under it.
                _oldPage.position += _oldPage.up * OldPageLift;
                _oldPage.SetParent(_leafPivot, true);
            }
            // The new page's words wait until the leaf has landed (the old ones clear upright), so the two never lie over
            // each other and none is written beside the standing leaf (round 15, V4: "Isl" at 1:28.4, "A" at 1:32.8); and its
            // seed cards, which stand on the right page under the lifting leaf, wait with them, so none shows through or
            // under the leaf before it has passed (round 22). ShowNewPage shows them as the leaf lands, or DropOldPage at once
            // should the turn never run.
            _holdingNewPage = true;
            foreach (var t in LeftWords)
                if (t != null && t.gameObject.activeSelf) { t.gameObject.SetActive(false); _wordsHeld.Add(t.gameObject); }
            foreach (var c in _cards) HoldCard(c);
        }

        /// <summary>A card the new page lays out while its leaf is short of upright: out of sight until DropOldPage.</summary>
        private void HoldCard(CardView card)
        {
            if (!_holdingNewPage || card == null || !card.gameObject.activeSelf) return;
            card.gameObject.SetActive(false);
            _wordsHeld.Add(card.gameObject);
        }

        /// <summary>How far (eased, 0 to 1) a new page's leaf has turned when the old words clear: upright, over the spine. The new
        /// page's own words and cards wait until the leaf lands (ShowNewPage).</summary>
        public const float OldPageGoesAt = 0.5f;
        /// <summary>How far (eased) it has turned when the old world it carries clears: about 135 degrees, three quarters over.</summary>
        public const float OldWorldGoesAt = 0.75f;

        /// <summary>Seconds from the start of a new page's turn to OldWorldGoesAt: what goes with the old world fades over them.</summary>
        public static float OldWorldFadeSeconds
        {
            get
            {
                float lo = 0f, hi = 1f;
                for (var k = 0; k < 20; k++)
                {
                    var mid = (lo + hi) * 0.5f;
                    if (CubicBezier.EaseInOut.Evaluate(mid) < OldWorldGoesAt) lo = mid;
                    else hi = mid;
                }
                return hi * NewPageTurnSeconds;
            }
        }
        /// <summary>Metres the carried world and its ink are raised off the page, onto the leaf lying over it.</summary>
        private const float OldPageLift = 0.0008f;

        /// <summary>Whether a new page's leaf is still turning (TurnToNewPage).</summary>
        public bool NewPageTurning => _newLeaf >= 0f;

        /// <summary>How far a new page's leaf has turned, eased: 0 lying on the right page, 1 over on the left; -1 when none turns.</summary>
        public float NewPageTurn => _newLeaf >= 0f ? CubicBezier.EaseInOut.Evaluate(Mathf.Clamp01(_newLeaf / NewPageTurnSeconds)) : -1f;

        /// <summary>How far (eased) a new page's leaf will have turned <paramref name="seconds"/> from now; -1 when none turns.</summary>
        public float NewPageTurnAfter(float seconds) =>
            _newLeaf >= 0f ? CubicBezier.EaseInOut.Evaluate(Mathf.Clamp01((_newLeaf + Mathf.Max(0f, seconds)) / NewPageTurnSeconds)) : -1f;

        /// <summary>The last world while a new page's leaf carries it over (TurnToNewPage), or null.</summary>
        public Transform OldWorldOnLeaf => _oldWorld;

        /// <summary>The turning leaf's own paper (for the film's checks).</summary>
        public Renderer LeafPaper => _leafPaper;

        /// <summary>Whether this is part of the old page on its way over (the carried world, its ink, the old words).</summary>
        public bool OnOldPage(Transform t)
        {
            if (t == null) return false;
            if (_oldPage != null && t.IsChildOf(_oldPage)) return true;
            foreach (var w in _oldWords) if (w != null && t.IsChildOf(w.transform)) return true;
            return false;
        }

        /// <summary>
        /// Before the page clears for a new one: takes up the old page for the leaf to carry over (TurnToNewPage). The
        /// world lifted off it (WorldDirector.LiftOffPage, or null) and a copy of its inked coast go onto the leaf; a copy
        /// of the left page's words as they stand stays where they lie. Anything held from an earlier turn goes first.
        /// If no turn follows, DropOldPage clears it.
        /// </summary>
        public void LiftOldPage(Transform world)
        {
            DropOldPage();
            var spine = _leafPivot != null ? _leafPivot.parent : transform;
            if (world != null || (_inkLine != null && _inkLine.gameObject.activeSelf))
            {
                _oldPage = new GameObject("Old page").transform;
                _oldPage.SetParent(spine, false);
                if (world != null)
                {
                    _oldWorld = world;
                    world.SetParent(_oldPage, true);
                }
                // The world's name is printed on the page the leaf carries, so it turns over with its island.
                if (_title != null && _title.gameObject.activeSelf && _title.alpha > 0.01f && !string.IsNullOrWhiteSpace(_title.text))
                {
                    var plate = Instantiate(_title.gameObject, _oldPage, true);
                    plate.name = "World name (old page)";
                    _title.text = "";
                }
                if (_inkLine != null && _inkLine.gameObject.activeSelf)
                {
                    var ink = Instantiate(_inkLine.gameObject, _oldPage, true);
                    ink.name = "Ink outline (old page)";
                    // A property block isn't copied with the object: the outline's colour and opacity are.
                    var block = new MaterialPropertyBlock();
                    _inkLineRenderer.GetPropertyBlock(block);
                    var r = ink.GetComponent<Renderer>();
                    if (r != null) r.SetPropertyBlock(block);
                }
            }
            foreach (var t in LeftWords)
            {
                if (t == null || !t.gameObject.activeSelf || t.alpha < 0.01f || string.IsNullOrWhiteSpace(t.text)) continue;
                var copy = Instantiate(t.gameObject, t.transform.parent, false);
                copy.name = t.name + " (old page)";
                _oldWords.Add(copy);
            }
        }

        /// <summary>
        /// Clears what the leaf carried over (LiftOldPage) and shows the new page's own words: when the leaf lands, or at
        /// once if the turn stops or never starts.
        /// </summary>
        public void DropOldPage()
        {
            DropOldWorld();
            ShowNewPage();
        }

        /// <summary>The old world on the leaf and its ink clear (OldWorldGoesAt); the new page's words still wait for the landing.</summary>
        private void DropOldWorld()
        {
            if (_oldPage != null) Destroy(_oldPage.gameObject);
            else if (_oldWorld != null) Destroy(_oldWorld.gameObject);
            _oldPage = null;
            _oldWorld = null;
        }

        /// <summary>The left page's old words clear; the old world stays on the leaf, and the new page's words wait for it to land.</summary>
        private void DropOldWords()
        {
            foreach (var w in _oldWords) if (w != null) Destroy(w);
            _oldWords.Clear();
        }

        /// <summary>The new page's own words and seed cards show: as its leaf lands, or at once if the turn stops or never starts.</summary>
        private void ShowNewPage()
        {
            DropOldWords();
            _holdingNewPage = false;
            foreach (var w in _wordsHeld) if (w != null) w.SetActive(true);
            _wordsHeld.Clear();
        }

        /// <summary>The left page's words, as LiftOldPage copies them: the body, the footer, the day, the page count and the help line.</summary>
        private IEnumerable<TextMeshPro> LeftWords
        {
            get
            {
                yield return _left;
                yield return _leftFooter;
                yield return _day;
                yield return _folio;
                yield return _help;
            }
        }

        /// <summary>
        /// What a new page's leaf will carry, or carries, over: the bounds, in the spine's frame about the leaf's hinge, of
        /// what stands on the right page (the world, or the old page on the leaf, laid back flat as it started). False when
        /// nothing stands there: the leaf turns bare. The film frames the leaf's whole sweep with it (LeafSweep).
        /// </summary>
        public bool LeafLoad(out Bounds load)
        {
            load = default;
            if (_leafPivot == null) return false;
            var spine = _leafPivot.parent;
            var on = _oldPage != null ? _oldPage : Island != null ? Island.transform : null;
            if (on == null) return false;
            // On the leaf it has turned with it: measure it as it lay at the start, flat on the right page.
            var back = Quaternion.Inverse(Quaternion.Euler(0f, 0f, _oldPage != null ? 180f - 180f * (1f - Mathf.Max(0f, NewPageTurn)) : 0f));
            var found = false;
            foreach (var r in on.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                // The world itself, not the sky over it (the weather hangs under the island's object too) or its motes.
                if (r is ParticleSystemRenderer || r.GetComponentInParent<WeatherView>() != null) continue;
                var b = r.bounds;
                for (var k = 0; k < 8; k++)
                {
                    var w = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                    var p = back * (spine.InverseTransformPoint(w) - _leafPivot.localPosition);
                    if (!found) { load = new Bounds(p, Vector3.zero); found = true; }
                    else load.Encapsulate(p);
                }
            }
            return found;
        }

        /// <summary>
        /// Points round the whole sweep of a new page's leaf, in world space, into <paramref name="into"/>: the leaf's far
        /// edge from the right page over the spine to the left, and the corners of its <paramref name="load"/> (LeafLoad,
        /// when it has one) from lying flat to about 135 degrees, where the load clears (OldWorldGoesAt).
        /// </summary>
        public void LeafSweep(Bounds? load, List<Vector3> into)
        {
            if (_leafPivot == null || into == null) return;
            var spine = _leafPivot.parent;
            var half = pageDepth * 0.485f;
            var edge = pageWidth * 0.98f;
            for (var a = 0; a <= 180; a += 15)
            {
                var turn = Quaternion.Euler(0f, 0f, a);
                foreach (var z in new[] { -half, half })
                    into.Add(spine.TransformPoint(_leafPivot.localPosition + turn * new Vector3(edge, 0f, z)));
                if (load == null || a > 135) continue;
                var b = load.Value;
                for (var k = 0; k < 8; k++)
                {
                    var p = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                    into.Add(spine.TransformPoint(_leafPivot.localPosition + turn * p));
                }
            }
        }

        public void CloseChronicle(string title)
        {
            StopTurn();
            _pages = null;
            ShowLiving(title);
        }

        /// <summary>
        /// A short line in the footer, e.g. "No connection, so this opened Ember Cove instead". It fades in
        /// over the footer, stays for NoteSeconds and fades out, and the footer comes back. A new note
        /// replaces the one showing; empty text clears it.
        /// </summary>
        public void ShowNote(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) { _noteUntil = 0f; return; }
            _note.text = text.Trim();
            _noteRight.text = _note.text;
            _noteUntil = Time.time + NoteSeconds;
        }

        /// <summary>
        /// The village day in the footer ("Day 2"). 0 or less hides it. While the chronicle is open the footer day is
        /// kept back: every chronicle page opens on its own day heading, and a second "Day 3" under it reads as a
        /// mistake. It comes back when the chronicle closes.
        /// </summary>
        public void SetDay(int day) => SetDay(day > 0 ? $"Day {day}" : "");

        /// <summary>The footer's words for the village's time ("Day 2", "Night 2"; Daylight.Footer); empty hides it.</summary>
        public void SetDay(string footer)
        {
            _dayShown = footer ?? "";
            ApplyDay();
        }

        private string _dayShown = "";
        private bool _reading, _readingSet;

        private void ApplyDay()
        {
            if (_day == null) return;
            var text = !_reading ? _dayShown : "";
            if (_day.text != text) _day.text = text;
        }

        /// <summary>The chronicle opened (true) or closed (false): the footer day steps aside, the coach's slip clears.</summary>
        private void SetReading(bool reading)
        {
            var opened = reading && !_reading;
            var changed = reading != _reading || !_readingSet;
            _reading = reading;
            _readingSet = true;
            ChronicleOpen = reading;
            // The chronicle's last page may hold a little more than a page (the newest three entries together), so
            // its text may shrink further; every other page keeps the usual limit.
            if (changed && _left != null) _left.FitInside(reading ? ChronicleBook.LastPageScale : 0.7f);
            ApplyDay();
            if (opened) ChronicleShown?.Invoke();
        }

        private void RenderPage()
        {
            if (_pages == null || _pages.Count == 0) return;
            var page = _pages[_page];
            var accent = ColorUtility.ToHtmlStringRGB(FolioPalette.Accent);
            var dim = ColorUtility.ToHtmlStringRGB(FolioPalette.InkDim);
            var lines = new List<string>(page.Lines.Count + page.GapsBefore.Count);
            for (int i = 0; i < page.Lines.Count; i++)
            {
                var line = page.Lines[i];
                var heading = page.Headings.Contains(i);
                // White space between entries, a little more before a new day: no two entries ever touch.
                if (page.GapsBefore.Contains(i)) lines.Add(heading ? DayGap : EntryGap);
                // A day heading is set apart from the words: small, bold, spaced capitals in the dim ink, with a sliver
                // of white space under it, so the tall first line of the entry never reaches up into it.
                if (heading)
                {
                    lines.Add("<size=72%><b><cspace=0.12em><color=#" + dim + ">" + line.ToUpperInvariant() + "</color></cspace></b></size>");
                    lines.Add(HeadingGap);
                }
                // Each line is kept whole as the chronicle wrapped it (which never leaves a word alone on an entry's
                // last line): if it is wider than the page, the text shrinks to fit rather than breaking it again,
                // which is how "new" came to stand alone on a line.
                else if (page.AccentLines.Contains(i)) lines.Add("<nobr><color=#" + accent + ">" + line + "</color></nobr>");
                else lines.Add("<nobr>" + line + "</nobr>");
            }
            _left.fontStyle = FontStyles.Normal;
            _left.color = FolioPalette.Ink;
            _left.maxVisibleCharacters = 99999;

            // The chronicle keeps each entry whole on its page and the text shrinks (FitInside) to fit it. Only if
            // even the smallest size can't hold the page are its oldest lines dropped, marked with an ellipsis.
            var first = 0;
            var text = Join(lines, first);
            while (first < lines.Count - 1 && !FitsLeft(text))
            {
                first++;
                text = Join(lines, first);
            }
            _left.text = text;
            // The page count sits in the middle of the footer (the title's corner stays empty while reading).
            _leftFooter.text = "";
            SetFolio($"Page {_page + 1} of {_pages.Count}");
            _help.text = _page > 0 ? "Swipe back for earlier days  ·  pinch to close" : "Pinch the page to close";
        }

        // A blank line of reduced height: between two entries of a day, and (taller) before a new day's heading.
        private const string EntryGap = "<size=40%> </size>";
        private const string DayGap = "<size=65%> </size>";
        // Under a day heading, before its first entry.
        private const string HeadingGap = "<size=45%> </size>";

        private void SetFolio(string text)
        {
            if (_folio != null && _folio.text != text) _folio.text = text;
        }

        /// <summary>True if <paramref name="text"/> fits the left page at the smallest size its auto-size may use.</summary>
        private bool FitsLeft(string text)
        {
            var auto = _left.enableAutoSizing;
            var size = _left.fontSize;
            _left.enableAutoSizing = false;
            _left.fontSize = auto ? _left.fontSizeMin : size;
            var fits = _left.GetPreferredValues(text, _leftSize.x, 100f).y <= _leftSize.y;
            _left.fontSize = size;
            _left.enableAutoSizing = auto;
            return fits;
        }

        private static string Join(List<string> lines, int first)
        {
            var sb = new System.Text.StringBuilder();
            if (first > 0) sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(FolioPalette.InkDim)).Append(">…</color>\n");
            for (int i = first; i < lines.Count; i++)
            {
                sb.Append(lines[i]);
                if (i < lines.Count - 1) sb.Append('\n');
            }
            return sb.ToString();
        }

        // ---- cards --------------------------------------------------------------------------------

        /// <param name="linger">Seconds before a passing note folds itself away; 0 keeps the cards until they are pinched.</param>
        public void ShowCards(IList<string> texts, Transform anchor, Vector3 offset, bool stack, float linger = 0f)
        {
            ClearCards();
            if (texts == null || anchor == null) return;
            _cardsUntil = linger > 0f ? Time.time + linger : -1f;
            for (int i = 0; i < texts.Count; i++)
            {
                var pos = stack
                    ? offset + new Vector3(0f, i * (CardView.Size.y + 0.012f), 0f)
                    : offset + new Vector3((i - (texts.Count - 1) * 0.5f) * (CardView.Size.x + 0.01f), 0f, 0f);
                _cards.Add(CardView.Create(anchor, texts[i], pos, Motion.StaggerDelay(i, Motion.BuildingStagger), Paper));
            }
        }

        // Seed cards stand on the right page only: inside its edges, behind the coach's hint slip and the footer line
        // where a note shows, propped up and leaning back like place cards, so the left page's words are never covered.
        private const float SeedMargin = 0.02f;      // paper left clear round the cards
        // From the page's front edge: the hint slip (CoachView, 15 degrees off the paper across the front margin) and the
        // paper its top edge hides from a low look, with a margin, so a card never stands behind the hint's words.
        private const float SeedFooterClear = 0.12f;
        private const float SeedLean = 72f;          // degrees back from upright
        // How far below level the lowest look at the page goes (a seated player looks from higher, 30 to 45 degrees; the
        // film's wide shot from about 28): rows are spaced for it, so a card never hides the one behind it.
        private const float SeedSight = 25f;
        private const float SeedGap = 0.01f;
        private const float SeedSpread = 1.5f;       // spare paper spreads the rows evenly, up to half again their pitch

        /// <summary>
        /// Lays the seed cards out on the right page (<paramref name="anchor"/> is its middle, on the paper) with
        /// SeedCardLayout: one column of cards propped up and leaning back toward the player, the first furthest
        /// back, evenly spaced, each clear of the one in front of it as the player sees them; more cards than fit at
        /// full size go into columns or shrink together. Never past the page's edges, never onto the left page or the
        /// hint slip. Every card is the same size and sets its words at the same type size (the largest at which every
        /// card's sentence fits), so a short sentence doesn't shout over a long one.
        /// </summary>
        public void LayCardsOnPage(IList<string> texts, Transform anchor)
        {
            ClearCards();
            if (texts == null || anchor == null || texts.Count == 0) return;
            var back = pageDepth * 0.5f - SeedMargin;
            var front = -pageDepth * 0.5f + SeedFooterClear;
            var layout = SeedCardLayout.Arrange(texts.Count, pageWidth - 2f * SeedMargin, back - front,
                                                CardView.Size.x, CardView.Size.y, SeedLean, SeedSight, SeedGap, SeedSpread);
            var pose = Quaternion.Euler(SeedLean, 0f, 0f); // the top leans away from the player
            var middle = (back + front) * 0.5f;
            var type = float.MaxValue;
            for (int i = 0; i < layout.Slots.Length; i++)
            {
                var slot = layout.Slots[i];
                var pos = new Vector3(slot.X, slot.Y + 0.0015f, middle + slot.Z);
                var card = CardView.Create(anchor, texts[i], pos, Motion.StaggerDelay(i, Motion.BuildingStagger), Paper, pose,
                                           CardView.Style.SeedAt(slot.Scale));
                _cards.Add(card);
                type = Mathf.Min(type, card.FittingFontSize());
            }
            foreach (var card in _cards) if (card != null) card.SetFontSize(type);
            // Under a new page's leaf still lifting: they stand up as it passes (TurnToNewPage), not through it.
            foreach (var card in _cards) HoldCard(card);
        }

        // ---- whisper fan ----------------------------------------------------------------------------

        private const float FanGap = 0.008f;       // between neighbouring cards along the arc
        private const float FanRoll = 7f;          // each outer card turned this far out, like cards held in a hand
        private const float FanDrop = 0.006f;      // the outer cards sit this much lower than the middle one
        private const float FanGapDegrees = 3f;    // the fan's lower edge clears the villager's head (or slip) by this, as seen
        private Transform _fanThread;
        private VillagerView _fanFor;
        private CardView _fanTie;                  // the card the thread is tied to
        private Vector3 _fanTieAt;                 // where on that card, in its face units

        /// <summary>True while whisper cards hang beside a villager.</summary>
        public bool HasWhisperFan => _fanFor != null && _fanTie != null;

        /// <summary>
        /// Whisper cards as a compact fan above the villager, tied to their head by a thread: three small cards
        /// side by side in a shallow arc (help, mischief, wonder from the viewer's left), the outer two turned a
        /// little outward, each carrying its intent's colour stripe and icon and always turned to the viewer, so
        /// they read from where the player stands. The fan floats where a seated player reads without lifting
        /// their head (ViewBand: 10 to 25 degrees below eye level, just above the villager as seen) and nearer than
        /// the villager, within arm's reach, in line with them, so the thread is short and the cards are theirs.
        /// A speech slip already on show stays clear: the fan goes above it. The fan hangs on the island, not on
        /// the villager, so a villager who shuffles doesn't carry the cards out from under a pinch.
        /// </summary>
        public void ShowWhisperFan(IList<string> texts, Transform island, VillagerView villager)
        {
            ClearCards();
            if (texts == null || island == null || villager == null || texts.Count == 0) return;
            var cam = Camera.main;
            var size = CardView.SmallSize;
            var n = Mathf.Min(texts.Count, 3);
            var head = villager.HeadTop;

            Vector3 right, up, centre;
            var spacing = size.x + FanGap + size.y * Mathf.Sin(FanRoll * Mathf.Deg2Rad); // rolled corners never touch
            var fanHeight = size.y + FanDrop;
            _fanTieAt = new Vector3(0f, -0.45f, 0f);
            if (cam != null)
            {
                var eye = cam.transform.position;
                var lift = island.up;
                centre = FanCentre(eye, lift, head, villager.Speaking ? villager.SpeechCentre + lift * 0.02f : (Vector3?)null, fanHeight);
                // The fan's own frame: across the line of sight, and up as the table's up seen from the eye.
                var forward = (centre - eye).normalized;
                right = Vector3.Cross(lift, forward);
                if (right.sqrMagnitude < 1e-6f) right = cam.transform.right;
                right.Normalize();
                up = Vector3.Cross(forward, right).normalized;
            }
            else
            {
                right = island.right;
                up = island.up;
                centre = head + up * (0.02f + fanHeight * 0.5f);
            }

            var tie = 0;
            var nearest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var u = i - (n - 1) * 0.5f;
                var world = centre + right * (u * spacing) - up * (Mathf.Abs(u) * FanDrop);
                var style = CardView.Style.Small((int)WhisperCards.IntentAt(i), -u * FanRoll);
                _cards.Add(CardView.Create(island, texts[i], island.InverseTransformPoint(world),
                                           Motion.StaggerDelay(i, Motion.BuildingStagger), Paper, null, style));
                // The thread goes to the card nearest the villager, as the viewer sees it.
                var d = Mathf.Abs(Vector3.Dot(world - head, right));
                if (d < nearest) { nearest = d; tie = i; }
            }
            _fanFor = villager;
            _fanTie = _cards.Count > tie ? _cards[tie] : null;
            _cardsUntil = -1f;
        }

        /// <summary>
        /// Where the fan's middle goes (world space): in line with the villager's head as the eye sees it across
        /// the table, ViewBand.Distance from the eye (nearer than the villager, within reach), and at the pitch
        /// ViewBand.Pitch picks, just above the villager (and above <paramref name="slipTop"/>, a speech slip's top,
        /// when one shows), inside the band 10 to 25 degrees below eye level.
        /// </summary>
        private static Vector3 FanCentre(Vector3 eye, Vector3 up, Vector3 head, Vector3? slipTop, float fanHeight)
        {
            var toHead = head - eye;
            var reach = toHead.magnitude;
            var level = Vector3.ProjectOnPlane(toHead, up);
            if (level.sqrMagnitude < 1e-6f) level = Vector3.ProjectOnPlane(Vector3.forward, up);
            level.Normalize();
            var distance = ViewBand.Distance(reach);
            var half = ViewBand.HalfAngle(fanHeight, distance);
            float? ceiling = slipTop.HasValue ? PitchBelowLevel(slipTop.Value - eye, up) : (float?)null;
            var pitch = ViewBand.Pitch(PitchBelowLevel(toHead, up), half, FanGapDegrees, ceiling) * Mathf.Deg2Rad;
            return eye + (level * Mathf.Cos(pitch) - up * Mathf.Sin(pitch)) * distance;
        }

        /// <summary>Degrees a direction points below the level plane (negative above it).</summary>
        private static float PitchBelowLevel(Vector3 direction, Vector3 up)
        {
            if (direction.sqrMagnitude < 1e-10f) return 0f;
            return Mathf.Asin(Mathf.Clamp(-Vector3.Dot(direction.normalized, up), -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// The picked whisper card flies into the villager it was meant for; the rest fold away. The thread
        /// stays tied to the flying card until it lands. <paramref name="landed"/> gets the landing point.
        /// False if no card on show has that text (the caller then just clears them).
        /// </summary>
        public bool SendWhisper(string text, VillagerView villager, System.Action<Vector3> landed)
        {
            CardView picked = null;
            foreach (var c in _cards)
                if (c != null && c.Text == text) { picked = c; break; }
            if (picked == null || villager == null) { ClearCards(); return false; }
            _cards.Remove(picked);
            var chest = Vector3.Lerp(villager.transform.position, villager.HeadTop, 0.6f);
            picked.FlyInto(villager.transform, villager.transform.InverseTransformPoint(chest), landed);
            var keep = villager;
            ClearCards();
            _fanFor = keep;
            _fanTie = picked;
            return true;
        }

        /// <summary>The middle of the cards on show (world space), or false when none are.</summary>
        public bool TryGetCards(out Vector3 centre)
        {
            centre = Vector3.zero;
            var count = 0;
            foreach (var c in _cards)
            {
                if (c == null) continue;
                centre += c.transform.position;
                count++;
            }
            if (count == 0) return false;
            centre /= count;
            return true;
        }

        /// <summary>The thread from the head of the villager being whispered to, to the near lower corner of its card.</summary>
        private void LateUpdate()
        {
            var show = _fanFor != null && _fanTie != null;
            if (!show)
            {
                if (_fanThread != null && _fanThread.gameObject.activeSelf) _fanThread.gameObject.SetActive(false);
                _fanFor = null;
                _fanTie = null;
                return;
            }
            if (_fanThread == null)
                _fanThread = Piece("Whisper thread", transform, PaperMeshes.Box, Vector3.zero, Quaternion.identity, Vector3.one,
                                   Color.Lerp(FolioPalette.Ink, FolioPalette.Paper, 0.25f), shadows: false);
            if (!_fanThread.gameObject.activeSelf) _fanThread.gameObject.SetActive(true);
            var from = _fanFor.HeadTop;
            // The card's local space is its face in units: its near lower corner, toward the villager.
            var to = _fanTie.Flying ? _fanTie.transform.position : _fanTie.transform.TransformPoint(_fanTieAt);
            var d = to - from;
            var length = d.magnitude;
            if (length < 1e-4f) { _fanThread.localScale = Vector3.zero; return; }
            var scale = transform.lossyScale.x > 1e-6f ? 1f / transform.lossyScale.x : 1f;
            _fanThread.SetPositionAndRotation(from + d * 0.5f, Quaternion.FromToRotation(Vector3.up, d / length));
            _fanThread.localScale = new Vector3(0.0009f * scale, length * scale, 0.0009f * scale);
        }

        public void ClearCards()
        {
            // A card held out of sight under a new page's leaf (HoldCard) can't play its fold away: it simply goes.
            foreach (var c in _cards)
                if (c != null)
                {
                    if (!c.gameObject.activeSelf) Destroy(c.gameObject);
                    else c.Dismiss();
                }
            _cards.Clear();
            _cardsUntil = -1f;
            if (_fanTie != null && !_fanTie.Flying) _fanTie = null; // a card in flight keeps its thread until it lands
        }

        // ---- motion -------------------------------------------------------------------------------

        private void Update()
        {
            if (_cardsUntil > 0f && Time.time >= _cardsUntil) ClearCards();
            float dt = Mathf.Min(Time.deltaTime, Motion.MaxDeltaTime);
            _open = Motion.Damp(_open, _openTarget, 7f, dt);
            // The cover swings from lying on the right page (closed) to lying flat on the left (open).
            // Open, it ends up beneath the left page block, as in a real book, so the page and its text
            // stay visible and the cover shows only as a thin dark binding around the pages.
            _cover.localRotation = Quaternion.Euler(0f, 0f, 180f * _open);
            var pivot = new Vector3(0f, Mathf.Lerp(0.022f, -0.007f, _open), 0f);
            _cover.localPosition = pivot + _cover.localRotation * new Vector3(pageWidth * 0.5f, 0f, 0f);

            if (_isThinking)
            {
                _thinking += dt;
                // Ink spreads slowly and breathes while we wait, so the wait itself feels like the world forming.
                var spread = 1f - Mathf.Exp(-_thinking * 0.35f);
                SetInk(0.15f + 0.25f * spread + 0.03f * Mathf.Sin(_thinking * 3f));
                _thinkingInk = Mathf.Max(_thinkingInk, _inkSize);
                // The sentence starts writing itself once it can be seen: held under a new page's leaf (TurnToNewPage), it
                // would otherwise show up a handful of letters at once as the leaf passes.
                // Round 14 (V5, 1:29.3): it began as the leaf stood upright ("Isl" beside it); now not before the leaf lands.
                if (_holdingNewPage || _newLeaf >= 0f) _thinkingUnseen += dt;
                _thinkingLetters = Mathf.Min(_left.text.Length, (int)(Mathf.Max(0f, _thinking - _thinkingUnseen) / Motion.LetterStagger));
                _left.maxVisibleCharacters = _thinkingLetters;
            }

            // The contact shadow stays just under the book's lowest sheet: the open cover lies beneath the pages.
            if (_shadow != null && Mathf.Abs(_open - _shadowOpenSet) > 0.001f)
            {
                _shadowOpenSet = _open;
                _shadow.localPosition = new Vector3(0f, Mathf.Lerp(-0.0006f, -0.0136f, Mathf.Clamp01(_open)), 0f);
            }

            // The ink: size, opacity and colour ease toward what the state asks for.
            _inkTint = Color.Lerp(_inkTint, _inkTintTarget, 1f - Mathf.Exp(-6f * dt));
            ApplyInk();

            // A chronicle page turning: the leaf swings over the spine, and the text changes as it passes upright.
            if (_turn >= 0f)
            {
                _turn += dt;
                var e = CubicBezier.EaseInOut.Evaluate(Mathf.Clamp01(_turn / PageTurnSeconds));
                if (!_turnSwapped && e >= 0.5f) { _page = _turnTo; _turnSwapped = true; RenderPage(); }
                if (_leafPivot != null) _leafPivot.localRotation = Quaternion.Euler(0f, 0f, LeafAngle(e));
                // It slips out of sight just before it would lie down on the far page (and the island on it).
                if (_turn >= PageTurnSeconds || e > 0.93f) FinishTurn();
            }
            else if (_newLeaf >= 0f)
            {
                // A new page: the right page's leaf lifts and folds over to the left, as a forward chronicle turn does.
                _newLeaf += dt;
                var e = CubicBezier.EaseInOut.Evaluate(Mathf.Clamp01(_newLeaf / NewPageTurnSeconds));
                if (_leafPivot != null) _leafPivot.localRotation = Quaternion.Euler(0f, 0f, -180f * (1f - e));
                // Upright: the old words clear. The old world rides on, seen from the side as the leaf goes over, until
                // OldWorldGoesAt (about 135 degrees): round 14 (V5) cleared it upright, and past that the bare leaf was all
                // the film showed. The new page's words and cards wait for the landing: round 15 (V4, 1:28.4, 1:32.8) saw the
                // new seed's first letters beside the upright leaf.
                if (e >= OldPageGoesAt) DropOldWords();
                if (e >= OldWorldGoesAt) DropOldWorld();
                // Out of sight just before it would lie down over the new sentence on the left page: it has landed, and the
                // new page's words show (the writing starts from there: ShowCreation, the thinking's unseen seconds).
                if (_newLeaf >= NewPageTurnSeconds || e > 0.93f)
                {
                    _newLeaf = -1f;
                    DropOldPage();
                    if (_leafPivot != null) _leafPivot.gameObject.SetActive(false);
                }
            }

            // The quill stirs a little in its pot, as if the room had a breeze. While its small copy draws a new island's
            // coast (IslandBuilder.CoastPenShown), it shrinks out of the pot as that one grows in, and back after.
            if (_feather != null)
            {
                _feather.localRotation = _featherRest * Quaternion.Euler(0f, 0f, 2.5f * Mathf.Sin(Time.time * 1.3f));
                var away = IslandBuilder.CoastPenFrame >= Time.frameCount - 1 ? Mathf.Clamp01(IslandBuilder.CoastPenShown) : 0f;
                if (Mathf.Abs(away - _featherAway) > 1e-4f)
                {
                    _featherAway = away;
                    var k = Mathf.Max(0.001f, 1f - away);
                    _feather.localScale = new Vector3(k, k, k);
                    _feather.gameObject.SetActive(away < 0.999f);
                }
            }

            // A note fades in over the footer and gives it back when it fades out.
            var noteTarget = Time.time < _noteUntil ? 1f : 0f;
            _noteShown = Motion.Damp(_noteShown, noteTarget, noteTarget > _noteShown ? 8f : 3f, dt);
            if (Mathf.Abs(_noteShown - _noteApplied) > 0.002f)
            {
                _noteApplied = _noteShown < 0.002f ? 0f : _noteShown;
                _note.alpha = _noteApplied;
                _noteRight.alpha = _noteApplied;
                _leftFooter.alpha = 1f - _noteApplied;
                _title.alpha = 1f - _noteApplied;
                _day.alpha = 1f - _noteApplied;
                if (_folio != null) _folio.alpha = 1f - _noteApplied;
            }
        }

        /// <summary>A wash of ink growing to k (0..1) of the island's coast, with no outline: the thinking and blank states.</summary>
        private void SetInk(float k)
        {
            _inkSize = Mathf.Clamp01(k);
            _inkFill = 1f;
            _inkLine01 = 0f;
            ApplyInk();
        }

        /// <summary>The island has risen: only the outline of its coast stays on the page.</summary>
        private void DryInk()
        {
            var island = Island;
            if (island != null && island.HasCoast) KeyInk(island.CoastKey, island.CoastWash);
            _inkSize = 1f;
            _inkFill = 0f;
            _inkLine01 = _inkKeyed ? 1f : 0f;
            ApplyInk();
        }

        /// <summary>The island this book holds: the app parents the IslandBuilder under IslandAnchor.</summary>
        private IslandBuilder Island
        {
            get
            {
                if (_island == null && IslandAnchor != null) _island = IslandAnchor.GetComponentInChildren<IslandBuilder>();
                return _island;
            }
        }

        private float IslandSize => Island != null ? Island.islandSize : pageWidth * 0.89f;

        /// <summary>The ink's colour for a world: near-black ink with only a breath of the world's colour in it.</summary>
        private static Color InkTint(Color wash)
        {
            var c = Color.Lerp(FolioPalette.Ink, wash, 0.08f);
            c.a = 1f;
            return c;
        }

        /// <summary>Gives the ink a coastline (the island's rock sheet) and the colour of its world.</summary>
        private void KeyInk(int key, Color wash)
        {
            _inkTintTarget = InkTint(wash);
            _inkKey = key;
            _inkKeyed = true;
        }

        /// <summary>Writes the ink's meshes, scale and colour, only where they changed.</summary>
        private void ApplyInk()
        {
            if (_ink == null) return;
            var size = IslandSize * 1.02f; // the coast, a hair wider than the island
            var lineInner = 1f - 0.004f / Mathf.Max(0.01f, 0.53f * size); // 4 mm of ink inside the coast
            // Coastline meshes are destroyed when the island is cleared; ask again whenever one is gone.
            if (_inkKeyed)
            {
                if (!_inkMeshKeyed || _inkMeshKey != _inkKey || Mathf.Abs(_inkMeshInner - lineInner) > 1e-4f
                    || _inkFilter.sharedMesh == null || _inkLineFilter.sharedMesh == null)
                {
                    _inkFilter.sharedMesh = PaperMeshes.Contour(_inkKey, IslandBuilder.CoastWobble);
                    _inkLineFilter.sharedMesh = PaperMeshes.ContourOutline(_inkKey, IslandBuilder.CoastWobble, lineInner);
                    _inkMeshKeyed = true;
                    _inkMeshKey = _inkKey;
                    _inkMeshInner = lineInner;
                }
            }
            else if (_inkMeshKeyed || _inkFilter.sharedMesh == null)
            {
                _inkFilter.sharedMesh = PaperMeshes.Blot;
                _inkMeshKeyed = false;
            }

            // The ink lies at the full coast and spreads over it from the middle with a ragged, wet, feathered front
            // (Paper.shader's _Reveal). It never fades to a grey wash: it stays near-black and, as the island lifts,
            // dries back from the middle outward behind a tide line (_Dry), leaving the coast's inked outline.
            var reveal = Mathf.Clamp01(_inkSize);
            var dry = 1f - Mathf.Clamp01(_inkFill);
            var fillAlpha = InkOpacity;
            var fillOn = reveal > 0.002f && dry < 0.995f;
            if (_ink.gameObject.activeSelf != fillOn) _ink.gameObject.SetActive(fillOn);
            if (fillOn && Mathf.Abs(size - _inkScaleSet) > 1e-5f)
            {
                _inkScaleSet = size;
                _ink.localScale = new Vector3(size, 0.0003f, size);
            }
            if (fillOn && (Mathf.Abs(reveal - _inkRevealSet) > 1e-4f || Mathf.Abs(dry - _inkDrySet) > 1e-4f))
            {
                _inkRevealSet = reveal;
                _inkDrySet = dry;
                Reveal(_inkRenderer, reveal >= 0.999f ? 1f : reveal, dry <= 0.001f ? 0f : dry);
            }

            // The outline inks in as the wash dries back to it, as a faint ghost of the coast (DriedLineShare): at full
            // ink it read as a stray black loop on the page under the lifted island (round 21, frames 1543 to 1660 and
            // 3090 to 3135), seen from the side well away from the coast it echoes.
            var lineAlpha = InkOpacity * DriedLineShare * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_inkLine01 * 1.6f - 0.3f));
            var lineOn = _inkKeyed && lineAlpha > 0.003f;
            if (_inkLine.gameObject.activeSelf != lineOn) _inkLine.gameObject.SetActive(lineOn);
            if (lineOn && Mathf.Abs(size - _inkLineScaleSet) > 1e-5f)
            {
                _inkLineScaleSet = size;
                _inkLine.localScale = new Vector3(size, 0.0003f, size);
            }

            if (fillOn && (Mathf.Abs(fillAlpha - _inkFillSet) > 0.002f || !Same(_inkTint, _inkTintSet)))
            {
                _inkFillSet = fillAlpha;
                var c = _inkTint; c.a = fillAlpha;
                Tint(_inkRenderer, c);
            }
            if (lineOn && (Mathf.Abs(lineAlpha - _inkLineSet) > 0.002f || !Same(_inkTint, _inkTintSet)))
            {
                _inkLineSet = lineAlpha;
                var c = _inkTint; c.a = lineAlpha;
                Tint(_inkLineRenderer, c);
            }
            _inkTintSet = _inkTint;
            if (!fillOn) _inkFillSet = -1f;
            if (!lineOn) _inkLineSet = -1f;
        }

        private static bool Same(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.002f && Mathf.Abs(a.g - b.g) < 0.002f && Mathf.Abs(a.b - b.b) < 0.002f;

        // ---- helpers ------------------------------------------------------------------------------

        private static void BookTarget(GameObject go, string id, string displayName)
        {
            var t = go.AddComponent<HandTargetable>();
            t.kind = TargetKind.Book;
            t.id = id;
            t.displayName = displayName;
        }

        private Transform MakeSlab(string name, Transform parent, Vector3 pos, Vector3 size, Color colour)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            var m = Paper;
            if (m != null) r.sharedMaterial = m;
            Tint(r, colour);
            return go.transform;
        }

        /// <summary>A drawn paper piece on a shared mesh, tinted, with no collider.</summary>
        private Transform Piece(string name, Transform parent, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Color colour, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            var m = Paper;
            if (m != null) r.sharedMaterial = m;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(r, colour);
            return go.transform;
        }

        private static TextMeshPro MakeText(string name, Transform parent, Vector3 pos, Vector2 size, float fontSize)
        {
            var t = new GameObject(name).AddComponent<TextMeshPro>();
            t.transform.SetParent(parent, false);
            t.transform.localPosition = pos;
            t.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // lies on the page, readable from the player's side
            t.rectTransform.sizeDelta = size;
            t.fontSize = fontSize;
            t.color = FolioPalette.Ink;
            t.alignment = TextAlignmentOptions.TopLeft;
            t.richText = true;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.Voice();
            // Every page text shrinks (down to 70%) before it would run past its box or end in an ellipsis.
            t.FitInside();
            return t;
        }

        /// <summary>Near-black ink, almost opaque: it must read as ink on paper, never as a grey stain.</summary>
        private const float InkOpacity = 0.95f;
        /// <summary>The dried coast's outline on the page, as a share of InkOpacity: a pencil-faint ghost, not a black line.</summary>
        private const float DriedLineShare = 0.3f;

        private static void Reveal(Renderer r, float reveal, float dry)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(RevealId, reveal);
            _block.SetFloat(DryId, dry);
            r.SetPropertyBlock(_block);
        }

        private static void Tint(Renderer r, Color c)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
        }
    }
}
