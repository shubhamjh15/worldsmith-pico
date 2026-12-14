using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Worldsmith.Core.Chronicle;
using Motion = Worldsmith.Core.Design.Motion;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.World;

namespace Worldsmith.Book
{
    /// <summary>
    /// The open atlas on the table. Left page: the seed written in ink during creation, prompts and errors
    /// on the blank page, and the chronicle when reading, with a footer for the title, notes and the day.
    /// Right page: the ink that bleeds into a coastline while the director thinks, and the seed cards. The
    /// island itself rises from the right page and fits inside it, so the left page's text is never covered.
    /// Beside the book stand an ink pot and the red quill (pinch to write); a ribbon bookmark comes out of
    /// the left page ("New page"), so the book can always be reached even while a world covers the right page.
    /// Built from primitives so it works before art lands; art can replace the meshes without code changes.
    /// </summary>
    public sealed class BookView : MonoBehaviour
    {
        /// <summary>HandTargetable id of the ribbon bookmark (kind Book). A pinch on it can be routed to a new world.</summary>
        public const string NewPageId = "new-page";
        /// <summary>HandTargetable id of the pages and the cover (kind Book).</summary>
        public const string AtlasId = "atlas";
        /// <summary>How long a note from ShowNote stays in the footer before it fades.</summary>
        public const float NoteSeconds = 6f;

        [Tooltip("Width of one page in metres.")]
        public float pageWidth = 0.36f;
        public float pageDepth = 0.46f;
        public Material paperMaterial;
        public Material inkMaterial;

        // Type sizes (TextMeshPro world units: 0.1 = a 10 mm em). Body copy is book-sized at arm's length.
        private const float BodySize = 0.29f;
        private const float FooterSize = 0.2f;
        private const float DaySize = 0.15f;
        private const float PageTop = 0.02f;   // the pages are 2 cm blocks
        private const float TextLift = 0.001f; // text floats a hair above the paper

        /// <summary>Where the island should sit: the middle of the right page.</summary>
        public Transform IslandAnchor { get; private set; }

        private TextMeshPro _left;
        private TextMeshPro _leftFooter;
        private TextMeshPro _note;
        private TextMeshPro _day;
        private Vector2 _leftSize;
        private Transform _ink;
        private Transform _cover;
        private Transform _feather;
        private Quaternion _featherRest;
        private float _open;          // 0 closed, 1 open
        private float _openTarget;
        private float _thinking;      // seconds spent thinking, for the pulsing ink
        private bool _isThinking;
        private float _noteUntil;
        private float _noteShown;
        private float _noteApplied = -1f;
        private readonly List<CardView> _cards = new List<CardView>();
        private List<ChroniclePage> _pages;
        private int _page;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Material Paper => paperMaterial != null ? paperMaterial : FolioMaterials.Paper;

        private void Awake() => Build();

        private void Build()
        {
            var spine = new GameObject("Book").transform;
            spine.SetParent(transform, false);

            var left = MakeSlab("Left page", spine, new Vector3(-pageWidth * 0.5f, PageTop * 0.5f, 0f), new Vector3(pageWidth, PageTop, pageDepth), FolioPalette.Paper);
            var right = MakeSlab("Right page", spine, new Vector3(pageWidth * 0.5f, PageTop * 0.5f, 0f), new Vector3(pageWidth, PageTop, pageDepth), FolioPalette.Paper);
            // Both pages are the atlas: once a world stands on the right page, the left one still answers.
            BookTarget(left.gameObject, AtlasId, "the atlas");
            BookTarget(right.gameObject, AtlasId, "the atlas");

            _cover = MakeSlab("Cover", spine, Vector3.zero, new Vector3(pageWidth, 0.012f, pageDepth), FolioPalette.Ink);
            _cover.GetComponent<Collider>().enabled = true;
            // A little larger than the pages, so the binding frames them when the book lies open.
            _cover.localScale = new Vector3(pageWidth * 1.04f, 0.012f, pageDepth * 1.05f);
            BookTarget(_cover.gameObject, AtlasId, "the atlas");

            BuildQuill(spine);
            BuildBookmark(spine);

            // Left page: body text above, a footer row (title or page count, and the day) along the front edge.
            var textWidth = pageWidth * 0.82f;
            var bodyTop = pageDepth * 0.5f - 0.025f;
            var bodyBottom = -pageDepth * 0.5f + 0.105f;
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

            _note = MakeText("Note", spine, new Vector3(-pageWidth * 0.5f, PageTop + TextLift, footerZ), new Vector2(textWidth, 0.06f), FooterSize);
            _note.color = Color.Lerp(FolioPalette.Accent, FolioPalette.Ink, 0.35f);
            _note.fontStyle = FontStyles.Italic;
            _note.alignment = TextAlignmentOptions.BottomLeft;
            _note.alpha = 0f;

            // The ink that bleeds into a coastline: a round blot lying just on the right page, under the island.
            var ink = new GameObject("Ink");
            ink.transform.SetParent(spine, false);
            ink.transform.localPosition = new Vector3(pageWidth * 0.5f, PageTop + 0.0003f, 0f);
            ink.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Blot;
            var r = ink.AddComponent<MeshRenderer>();
            r.sharedMaterial = inkMaterial != null ? inkMaterial : Paper;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(r, FolioPalette.Ink);
            _ink = ink.transform;
            SetInk(0f);

            IslandAnchor = new GameObject("Island anchor").transform;
            IslandAnchor.SetParent(spine, false);
            IslandAnchor.localPosition = new Vector3(pageWidth * 0.5f, PageTop, 0f);

            ShowClosed();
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
        /// with a small paper tag that says "New page". It is a Book target (id NewPageId) outside the island,
        /// so the book's gestures stay reachable while a world covers the right page.
        /// </summary>
        private void BuildBookmark(Transform spine)
        {
            var root = new GameObject("Bookmark").transform;
            root.SetParent(spine, false);
            root.localPosition = new Vector3(-pageWidth * 0.84f, 0f, -pageDepth * 0.5f);
            var hit = root.gameObject.AddComponent<BoxCollider>();
            hit.center = new Vector3(0f, 0.012f, -0.05f);
            hit.size = new Vector3(0.1f, 0.03f, 0.1f);
            BookTarget(root.gameObject, NewPageId, "a new page");

            var ribbon = Color.Lerp(FolioPalette.Accent, FolioPalette.Ink, 0.3f);
            // Down the front edge of the page block, then along the table.
            Piece("Ribbon edge", root, PaperMeshes.Box, new Vector3(0f, PageTop * 0.5f + 0.0005f, -0.0008f), Quaternion.identity,
                  new Vector3(0.016f, PageTop - 0.001f, 0.0012f), ribbon, shadows: false);
            Piece("Ribbon", root, PaperMeshes.Box, new Vector3(0f, 0.0006f, -0.026f), Quaternion.identity,
                  new Vector3(0.016f, 0.0012f, 0.052f), ribbon, shadows: false);

            var yaw = Quaternion.Euler(0f, -6f, 0f);
            var tagAt = new Vector3(0.004f, 0.0014f, -0.068f);
            Piece("Tag", root, PaperMeshes.Box, tagAt, yaw, new Vector3(0.085f, 0.0016f, 0.036f), FolioPalette.Paper, shadows: false);
            var label = MakeText("Tag label", root, tagAt + new Vector3(0f, 0.0011f, 0f), new Vector2(0.08f, 0.032f), 0.13f);
            label.transform.localRotation = yaw * Quaternion.Euler(90f, 0f, 0f);
            label.alignment = TextAlignmentOptions.Center;
            label.fontStyle = FontStyles.Italic;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.text = "New page";
        }

        // ---- states -------------------------------------------------------------------------------

        public void ShowClosed()
        {
            _openTarget = 0f;
            _left.text = "";
            _leftFooter.text = "";
            SetDay(0);
            ClearCards();
        }

        public void ShowBlankPage(IList<string> seedCards, string error)
        {
            _openTarget = 1f;
            _isThinking = false;
            _pages = null;
            SetInk(0f);
            SetDay(0);
            _left.fontStyle = FontStyles.Italic;
            _left.maxVisibleCharacters = 99999;
            _left.text = string.IsNullOrEmpty(error)
                ? "Write one sentence, and a world will rise from it.\n\nPinch a card on the right, or pinch the red quill to write your own."
                : "This world wouldn't open. Pick a card to grow one that's ready.";
            _left.color = string.IsNullOrEmpty(error) ? FolioPalette.InkDim : FolioPalette.Accent;
            _leftFooter.text = "";
            // Seed cards stand in a column over the right page, each its own card to read and pinch.
            ShowCards(seedCards, IslandAnchor, new Vector3(0f, 0.06f, -0.03f), stack: true);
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
            _leftFooter.text = "The ink is finding its shape…";
        }

        /// <summary>Called every frame of the creation moment.</summary>
        public void ShowCreation(CreationSequence sequence, float t)
        {
            _isThinking = false;
            _left.maxVisibleCharacters = sequence.LettersVisible(t);
            SetInk(sequence.InkBleed(t));
            _leftFooter.text = "";
        }

        public void ShowLiving(string title)
        {
            _left.maxVisibleCharacters = 99999;
            _leftFooter.text = string.IsNullOrEmpty(title) ? "" : title;
            ClearCards();
        }

        public void ShowChronicle(ChronicleBook book)
        {
            _pages = book.Paginate();
            _page = Mathf.Max(0, _pages.Count - 1); // open on the newest page
            RenderPage();
        }

        public void NextChroniclePage(int delta)
        {
            if (_pages == null || _pages.Count == 0) return;
            _page = Mathf.Clamp(_page + delta, 0, _pages.Count - 1);
            RenderPage();
        }

        public void CloseChronicle(string title)
        {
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
            _noteUntil = Time.time + NoteSeconds;
        }

        /// <summary>The village day in the footer ("Day 2"). 0 or less hides it.</summary>
        public void SetDay(int day)
        {
            if (_day == null) return;
            var text = day > 0 ? $"Day {day}" : "";
            if (_day.text != text) _day.text = text;
        }

        private void RenderPage()
        {
            if (_pages == null || _pages.Count == 0) return;
            var page = _pages[_page];
            var accent = ColorUtility.ToHtmlStringRGB(FolioPalette.Accent);
            var lines = new List<string>(page.Lines.Count);
            for (int i = 0; i < page.Lines.Count; i++)
            {
                var line = page.Lines[i];
                if (page.Headings.Contains(i)) lines.Add("<b><size=110%>" + line + "</size></b>");
                else if (page.AccentLines.Contains(i)) lines.Add("<color=#" + accent + ">" + line + "</color>");
                else lines.Add(line);
            }
            _left.fontStyle = FontStyles.Normal;
            _left.color = FolioPalette.Ink;
            _left.maxVisibleCharacters = 99999;

            // The page wraps at book size, so it can hold fewer lines than the chronicle wrote: keep the
            // newest lines that fit, and mark the cut with an ellipsis at the top.
            var first = 0;
            var text = Join(lines, first);
            while (first < lines.Count - 1 && _left.GetPreferredValues(text, _leftSize.x, 100f).y > _leftSize.y)
            {
                first++;
                text = Join(lines, first);
            }
            _left.text = text;
            _leftFooter.text = $"{_page + 1} of {_pages.Count}  ·  swipe to turn back, pinch to close";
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

        public void ShowCards(IList<string> texts, Transform anchor, Vector3 offset, bool stack)
        {
            ClearCards();
            if (texts == null || anchor == null) return;
            for (int i = 0; i < texts.Count; i++)
            {
                var pos = stack
                    ? offset + new Vector3(0f, i * (CardView.Size.y + 0.012f), 0f)
                    : offset + new Vector3((i - (texts.Count - 1) * 0.5f) * (CardView.Size.x + 0.01f), 0f, 0f);
                _cards.Add(CardView.Create(anchor, texts[i], pos, Motion.StaggerDelay(i, Motion.BuildingStagger), Paper));
            }
        }

        public void ClearCards()
        {
            foreach (var c in _cards) if (c != null) c.Dismiss();
            _cards.Clear();
        }

        // ---- motion -------------------------------------------------------------------------------

        private void Update()
        {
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
                _left.maxVisibleCharacters = Mathf.Min(_left.text.Length, (int)(_thinking / Motion.LetterStagger));
            }

            // The quill stirs a little in its pot, as if the room had a breeze.
            if (_feather != null)
                _feather.localRotation = _featherRest * Quaternion.Euler(0f, 0f, 2.5f * Mathf.Sin(Time.time * 1.3f));

            // A note fades in over the footer and gives it back when it fades out.
            var noteTarget = Time.time < _noteUntil ? 1f : 0f;
            _noteShown = Motion.Damp(_noteShown, noteTarget, noteTarget > _noteShown ? 8f : 3f, dt);
            if (Mathf.Abs(_noteShown - _noteApplied) > 0.002f)
            {
                _noteApplied = _noteShown < 0.002f ? 0f : _noteShown;
                _note.alpha = _noteApplied;
                _leftFooter.alpha = 1f - _noteApplied;
                _day.alpha = 1f - _noteApplied;
            }
        }

        private void SetInk(float k)
        {
            k = Mathf.Clamp01(k);
            var d = Mathf.Lerp(0f, pageWidth * 0.95f, k);
            _ink.localScale = new Vector3(d, 0.0003f, d * 1.15f);
            _ink.gameObject.SetActive(k > 0.001f);
        }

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
            return t;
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
