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
    /// on the blank page, and the chronicle when reading. Right page: the ink that bleeds into a coastline
    /// while the director thinks, and the seed cards. The island itself rises from the right page.
    /// Built from primitives so it works before art lands; art can replace the meshes without code changes.
    /// </summary>
    public sealed class BookView : MonoBehaviour
    {
        [Tooltip("Width of one page in metres.")]
        public float pageWidth = 0.36f;
        public float pageDepth = 0.46f;
        public Material paperMaterial;
        public Material inkMaterial;

        /// <summary>Where the island should sit: the middle of the right page.</summary>
        public Transform IslandAnchor { get; private set; }

        private TextMeshPro _left;
        private TextMeshPro _leftFooter;
        private Transform _ink;
        private Transform _cover;
        private float _open;          // 0 closed, 1 open
        private float _openTarget;
        private float _thinking;      // seconds spent thinking, for the pulsing ink
        private bool _isThinking;
        private readonly List<CardView> _cards = new List<CardView>();
        private List<ChroniclePage> _pages;
        private int _page;

        private void Awake() => Build();

        private void Build()
        {
            var spine = new GameObject("Book").transform;
            spine.SetParent(transform, false);

            MakeSlab("Left page", spine, new Vector3(-pageWidth * 0.5f, 0.01f, 0f), new Vector3(pageWidth, 0.02f, pageDepth), FolioPalette.Paper);
            var right = MakeSlab("Right page", spine, new Vector3(pageWidth * 0.5f, 0.01f, 0f), new Vector3(pageWidth, 0.02f, pageDepth), FolioPalette.Paper);
            var bookTarget = right.gameObject.AddComponent<HandTargetable>();
            bookTarget.kind = TargetKind.Book;
            bookTarget.displayName = "the atlas";

            _cover = MakeSlab("Cover", spine, Vector3.zero, new Vector3(pageWidth, 0.012f, pageDepth), FolioPalette.Ink);
            _cover.GetComponent<Collider>().enabled = true;
            // A little larger than the pages, so the binding frames them when the book lies open.
            _cover.localScale = new Vector3(pageWidth * 1.04f, 0.012f, pageDepth * 1.05f);
            _cover.gameObject.AddComponent<HandTargetable>().kind = TargetKind.Book;

            var quill = MakeSlab("Quill", spine, new Vector3(-pageWidth * 0.92f, 0.03f, -pageDepth * 0.35f), new Vector3(0.012f, 0.012f, 0.16f), FolioPalette.Accent);
            quill.localRotation = Quaternion.Euler(0f, 28f, 0f);
            quill.gameObject.AddComponent<HandTargetable>().kind = TargetKind.Quill;

            _left = MakeText("Left text", spine, new Vector3(-pageWidth * 0.5f, 0.021f, 0.01f), new Vector2(pageWidth * 0.82f, pageDepth * 0.8f), 0.22f);
            _leftFooter = MakeText("Left footer", spine, new Vector3(-pageWidth * 0.5f, 0.021f, -pageDepth * 0.43f), new Vector2(pageWidth * 0.82f, 0.04f), 0.12f);
            _leftFooter.color = FolioPalette.InkDim;

            var ink = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ink.name = "Ink";
            Destroy(ink.GetComponent<Collider>());
            ink.transform.SetParent(spine, false);
            ink.transform.localPosition = new Vector3(pageWidth * 0.5f, 0.0205f, 0f);
            var r = ink.GetComponent<Renderer>();
            if (inkMaterial != null) r.sharedMaterial = inkMaterial;
            Tint(r, FolioPalette.Ink);
            _ink = ink.transform;
            SetInk(0f);

            IslandAnchor = new GameObject("Island anchor").transform;
            IslandAnchor.SetParent(spine, false);
            IslandAnchor.localPosition = new Vector3(pageWidth * 0.5f, 0.02f, 0f);

            ShowClosed();
        }

        // ---- states -------------------------------------------------------------------------------

        public void ShowClosed()
        {
            _openTarget = 0f;
            _left.text = "";
            _leftFooter.text = "";
            ClearCards();
        }

        public void ShowBlankPage(IList<string> seedCards, string error)
        {
            _openTarget = 1f;
            _isThinking = false;
            _pages = null;
            SetInk(0f);
            _left.fontStyle = FontStyles.Italic;
            _left.text = string.IsNullOrEmpty(error)
                ? "Write one sentence, and a world will rise from it.\n\nPinch the quill to write, or choose a page to the right."
                : error;
            _left.color = string.IsNullOrEmpty(error) ? FolioPalette.InkDim : FolioPalette.Accent;
            _leftFooter.text = "";
            // Seed cards stand side by side above the right page, each its own card to read and pinch.
            ShowCards(seedCards, IslandAnchor, new Vector3(0f, 0.07f, -0.02f), stack: false);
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

        private void RenderPage()
        {
            var page = _pages[_page];
            var accent = ColorUtility.ToHtmlStringRGB(FolioPalette.Accent);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < page.Lines.Count; i++)
            {
                var line = page.Lines[i];
                if (page.Headings.Contains(i)) sb.Append("<b><size=120%>").Append(line).Append("</size></b>");
                else if (page.AccentLines.Contains(i)) sb.Append("<color=#").Append(accent).Append(">").Append(line).Append("</color>");
                else sb.Append(line);
                sb.Append('\n');
            }
            _left.fontStyle = FontStyles.Normal;
            _left.color = FolioPalette.Ink;
            _left.maxVisibleCharacters = 99999;
            _left.text = sb.ToString();
            _leftFooter.text = $"{_page + 1} of {_pages.Count}  ·  swipe to turn, pinch the atlas to close";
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
                _cards.Add(CardView.Create(anchor, texts[i], pos, Motion.StaggerDelay(i, Motion.BuildingStagger), paperMaterial));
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
        }

        private void SetInk(float k)
        {
            k = Mathf.Clamp01(k);
            var d = Mathf.Lerp(0f, pageWidth * 0.95f, k);
            _ink.localScale = new Vector3(d, 0.0003f, d * 1.15f);
            _ink.gameObject.SetActive(k > 0.001f);
        }

        // ---- helpers ------------------------------------------------------------------------------

        private Transform MakeSlab(string name, Transform parent, Vector3 pos, Vector3 size, Color colour)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (paperMaterial != null) r.sharedMaterial = paperMaterial;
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
            t.Voice();
            return t;
        }

        private static void Tint(Renderer r, Color c)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }
    }
}
