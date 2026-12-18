using TMPro;
using UnityEngine;
using Worldsmith.World;
using CoreMotion = Worldsmith.Core.Design.Motion;

namespace Worldsmith.Book
{
    /// <summary>
    /// The onboarding hint: a narrow paper slip resting on the front margin of the right page (the strip the
    /// seed cards and the island leave clear), tilted up toward the player, with the hint in italic ink. It slides
    /// in and fades in when there is a hint and fades away when the player acts. Text sits on paper, on the book,
    /// never hanging past its edge over nothing. Beside it, a ghost hand (Demonstrate) acts out the gesture where it
    /// should be made. While the chronicle is open the slip and the ghost hand stay down: a hint left over from the
    /// last gesture is cleared when the chronicle opens or turns a page, so nothing ghosts over the page being read.
    /// </summary>
    public sealed class CoachView : MonoBehaviour
    {
        public Material paperMaterial;
        [Tooltip("Where the slip rests, relative to this transform (the Worldsmith anchor at the book): the middle of the right page's front margin, just above the paper.")]
        public Vector3 restPosition = new Vector3(0.18f, 0.0295f, -0.19f);

        // The slip leans back this far from upright (75: 15 degrees above the page), so it lies over the margin
        // rather than standing up in front of the island.
        private const float Lean = 75f;

        private Transform _slip;
        private TextMeshPro _text;
        private float _shown;
        private float _target;
        private string _next;

        /// <summary>The hint slip is still on show while it fades away (a capture can wait for it before a cut).</summary>
        public bool Leaving => _shown > 0.01f && _target <= 0f;

        public void Show(string hint)
        {
            if (string.IsNullOrEmpty(hint)) { _target = 0f; _next = null; StopDemonstrating(); return; }
            // Reading the chronicle: no hint over the page. The coach sends its next hint when the reader acts again.
            if (BookView.ChronicleOpen) { ClearHint(); return; }
            if (_shown > 0.01f && _text.text != hint) { _next = hint; _target = 0f; return; }
            _text.text = hint;
            _target = 1f;
        }

        /// <summary>A paper ghost hand acts out the hint's gesture at a place in the world (a card, the island, a ribbon).</summary>
        public void Demonstrate(GhostGesture gesture, Vector3 at) => GhostHand.Ensure().Show(gesture, at);

        /// <summary>A paper ghost hand acts out the hint's gesture on something that moves (a villager).</summary>
        public void Demonstrate(GhostGesture gesture, Transform follow, Vector3 offset = default) => GhostHand.Ensure().Show(gesture, follow, offset);

        /// <summary>The ghost hand fades away (it also goes whenever the hint does).</summary>
        public void StopDemonstrating()
        {
            var ghost = GhostHand.Current;
            if (ghost != null) ghost.Hide();
        }

        private void OnEnable() => BookView.ChronicleShown += ClearHint;

        private void OnDisable() => BookView.ChronicleShown -= ClearHint;

        /// <summary>
        /// The chronicle opened or turned a page: the hint and its ghost hand clear away at once, with no fade left
        /// greying over the page being read.
        /// </summary>
        private void ClearHint()
        {
            _target = 0f;
            _next = null;
            _shown = 0f;
            if (_slip != null) Apply(0f);
            StopDemonstrating();
        }

        private void Awake()
        {
            _slip = new GameObject("Hint slip").transform;
            _slip.SetParent(transform, false);
            _slip.localRotation = Quaternion.Euler(Lean, 0f, 0f); // tilted up toward the player's eyes

            var paper = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = paper.GetComponent<Collider>();
            if (col != null) Destroy(col);
            paper.name = "Slip";
            paper.transform.SetParent(_slip, false);
            paper.transform.localScale = new Vector3(0.32f, 0.064f, 0.0015f); // inside the 36 cm page with a margin
            var r = paper.GetComponent<Renderer>();
            r.sharedMaterial = paperMaterial != null ? paperMaterial : FolioMaterials.Paper;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // a slip in the air shouldn't shade the book

            _text = new GameObject("Hint").AddComponent<TextMeshPro>();
            _text.transform.SetParent(_slip, false);
            _text.transform.localPosition = new Vector3(0f, 0f, -0.0012f);
            _text.rectTransform.sizeDelta = new Vector2(0.30f, 0.058f);
            _text.fontSize = 0.16f; // a 16 mm em: readable at arm's length
            _text.alignment = TextAlignmentOptions.Center;
            _text.color = FolioPalette.Ink;
            _text.fontStyle = FontStyles.Italic;
            _text.textWrappingMode = TextWrappingModes.Normal;
            _text.overflowMode = TextOverflowModes.Ellipsis;
            _text.Voice();
            _text.FitInside(0.7f); // a long hint shrinks to fit the slip before it would be cut
            Apply(0f);
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            if (BookView.ChronicleOpen && (_target > 0f || _next != null)) ClearHint(); // (re)enabled while reading
            _shown = CoreMotion.Damp(_shown, _target, _target > _shown ? 7f : 11f, dt); // exits are quicker
            if (_next != null && _shown < 0.02f)
            {
                _text.text = _next;
                _next = null;
                _target = 1f;
            }
            Apply(_shown);
        }

        private void Apply(float k)
        {
            // Slides a little way in from the page's front edge and fades in.
            _slip.localPosition = restPosition + new Vector3(0f, 0f, -0.02f * (1f - k));
            _slip.gameObject.SetActive(k > 0.01f);
            if (_text != null) _text.alpha = k;
        }
    }
}
