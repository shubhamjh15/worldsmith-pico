using TMPro;
using UnityEngine;
using Motion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;
using Spring = Worldsmith.Core.Design.Spring;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.World;

namespace Worldsmith.Book
{
    /// <summary>
    /// A paper card the hands can tap: seed cards on the blank page and whisper cards beside a villager.
    /// Pops in on a paper spring, leans toward the player, and carries its text as the target id.
    /// While pointed at it lifts a few millimetres toward the player and brightens (SetHover); a pinch
    /// presses it in and lets it spring back (Pulse). A card either turns to face the player every frame
    /// (tilted by its style's roll), or keeps a fixed pose given at creation (the seed cards propped on the page).
    /// A whisper card is smaller and carries its intent on a coloured stripe down its left edge with an
    /// icon cut into it (help: a hand, mischief: a spark, wonder: a star), so colour is never the only cue.
    /// FlyInto sends a picked card into the villager it was meant for, shrinking as it goes.
    /// </summary>
    public sealed class CardView : MonoBehaviour
    {
        /// <summary>
        /// Card face in metres: wide enough for a seed sentence at a readable size. The seed cards stand in one column on
        /// the right page, where the page's depth, not its width, limits how tall they can be (SeedCardLayout), so the
        /// card is wide: a sentence then takes three short lines at a large type size, not four or five small ones.
        /// </summary>
        public static readonly Vector2 Size = new Vector2(0.24f, 0.09f);

        /// <summary>A whisper or note card's face in metres: small enough to hang beside a villager.</summary>
        public static readonly Vector2 SmallSize = new Vector2(0.11f, 0.052f);

        /// <summary>How a card looks: its face, its type sizes, its intent stripe and its tilt.</summary>
        public struct Style
        {
            public Vector2 Size;
            public float MinFont, MaxFont;
            /// <summary>-1 for none, else the WhisperIntent shown on the stripe.</summary>
            public int Intent;
            /// <summary>Degrees the card is turned in its own plane while it faces the player.</summary>
            public float Roll;

            /// <summary>A seed card on the blank page.</summary>
            public static Style Seed => new Style { Size = CardView.Size, MinFont = SeedMinFontSize, MaxFont = SeedMaxFontSize, Intent = -1 };

            /// <summary>A seed card scaled by <paramref name="k"/> (1 = full size), its type scaled with it.</summary>
            public static Style SeedAt(float k)
            {
                k = Mathf.Clamp(k, 0.3f, 1f);
                return new Style { Size = CardView.Size * k, MinFont = SeedMinFontSize * k, MaxFont = SeedMaxFontSize * k, Intent = -1 };
            }

            /// <summary>A small card: a whisper (with its intent) or a note about a building (intent -1).</summary>
            public static Style Small(int intent = -1, float roll = 0f) =>
                new Style { Size = SmallSize, MinFont = 0.06f, MaxFont = 0.095f, Intent = intent, Roll = roll };
        }

        /// <summary>How long a picked card takes to fly into its villager.</summary>
        public const float FlySeconds = 0.35f;
        // The intent stripe and its icon, in metres.
        private const float StripeWidth = 0.014f;
        private const float IconSize = 0.0095f;

        /// <summary>How far a hovered card lifts toward the player, in metres.</summary>
        public const float HoverLift = 0.006f;

        // TextMeshPro world units: 0.15 is a 15 mm em, a cap height of about 10.5 mm in Fraunces.
        private const float MinFontSize = 0.15f;
        private const float MaxFontSize = 0.18f;
        // A long seed sentence may shrink this far before it would be cut short with an ellipsis; a short one may grow
        // to the largest (a 20 mm em at full size) so it reads in a 720p film and on a phone.
        private const float SeedMinFontSize = 0.11f;
        private const float SeedMaxFontSize = 0.2f;
        private const float Thickness = 0.002f;

        public string Text { get; private set; }
        private Spring _pop;
        private Spring _press;
        private bool _leaving;
        private float _delay;
        private TextMeshPro _label;
        private Renderer _renderer;
        private Vector3 _home;
        private float _hover;
        private float _hoverTarget;
        private float _flash;
        private float _tintApplied = -1f;
        private bool _fixedPose;
        private Quaternion _pose;
        private Vector2 _size;
        private float _roll;
        private Collider _hit;
        // A flight into a villager: seconds so far (< 0 when not flying), from where, to what.
        private float _fly = -1f;
        private Vector3 _flyFrom;
        private Transform _flyTo;
        private Vector3 _flyToLocal;
        private System.Action<Vector3> _landed;

        /// <summary>The card's face size in metres.</summary>
        public Vector2 FaceSize => _size;
        /// <summary>The whisper intent on the stripe, or -1.</summary>
        public int Intent { get; private set; } = -1;
        /// <summary>True while the card flies into a villager.</summary>
        public bool Flying => _fly >= 0f;
        /// <summary>True once the card is on its way out: flying into a villager, or folding away after a pick.</summary>
        public bool Leaving => _leaving || Flying;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private static readonly System.Collections.Generic.List<CardView> LiveCards = new System.Collections.Generic.List<CardView>();

        /// <summary>Every card on show, so the ghost hand can keep off their faces.</summary>
        public static System.Collections.Generic.IReadOnlyList<CardView> Live => LiveCards;

        private void OnEnable() { if (!LiveCards.Contains(this)) LiveCards.Add(this); }
        private void OnDisable() => LiveCards.Remove(this);

        /// <summary>The four corners of the card's face in world space, as it is drawn now (pop and all).</summary>
        public void FaceCorners(Vector3[] corners)
        {
            var t = transform;
            corners[0] = t.TransformPoint(new Vector3(-0.5f, -0.5f, 0f));
            corners[1] = t.TransformPoint(new Vector3(0.5f, -0.5f, 0f));
            corners[2] = t.TransformPoint(new Vector3(0.5f, 0.5f, 0f));
            corners[3] = t.TransformPoint(new Vector3(-0.5f, 0.5f, 0f));
        }

        /// <summary>
        /// The four world corners of the card's words as they are laid out (the label's text bounds, not its box), so the
        /// ghost hand can keep off them. False while the card shows no words.
        /// </summary>
        public bool WordCorners(Vector3[] corners)
        {
            if (_label == null || !_label.isActiveAndEnabled) return false;
            var b = _label.textBounds;
            if (!(b.size.x > 1e-6f) || !(b.size.y > 1e-6f)) return false;
            var t = _label.transform;
            corners[0] = t.TransformPoint(new Vector3(b.min.x, b.min.y, 0f));
            corners[1] = t.TransformPoint(new Vector3(b.max.x, b.min.y, 0f));
            corners[2] = t.TransformPoint(new Vector3(b.max.x, b.max.y, 0f));
            corners[3] = t.TransformPoint(new Vector3(b.min.x, b.max.y, 0f));
            return true;
        }

        /// <param name="localRotation">A fixed pose relative to the parent; null turns the card to the player every frame.</param>
        public static CardView Create(Transform parent, string text, Vector3 localPosition, float delay, Material material = null,
                                      Quaternion? localRotation = null) =>
            Create(parent, text, localPosition, delay, material, localRotation, Style.Seed);

        /// <param name="localRotation">A fixed pose relative to the parent; null turns the card to the player every frame.</param>
        public static CardView Create(Transform parent, string text, Vector3 localPosition, float delay, Material material,
                                      Quaternion? localRotation, Style style)
        {
            var size = style.Size.x > 0f && style.Size.y > 0f ? style.Size : Size;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Card";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = Vector3.zero;
            var r = go.GetComponent<Renderer>();
            if (material == null) material = FolioMaterials.Paper;
            if (material != null) r.sharedMaterial = material;
            // A generous target: a little wider and taller than the face, and 1.2 cm deep, so a fingertip that
            // stops short or pushes through still finds it.
            var box = go.GetComponent<BoxCollider>();
            if (box != null) box.size = new Vector3(1.1f, 1.1f, 6f);

            var view = go.AddComponent<CardView>();
            view.Text = text;
            view._size = size;
            view._roll = style.Roll;
            view._hit = box;
            view.Intent = style.Intent;
            view._pop = new Spring(0f, 1f, Comfort.Enabled ? Spring.Ui : Spring.Paper);
            view._press = new Spring(1f, 1f, Spring.Ui);
            view._delay = delay;
            view._renderer = r;
            view._home = localPosition;
            view._fixedPose = localRotation.HasValue;
            view._pose = localRotation ?? Quaternion.identity;
            if (view._fixedPose) go.transform.localRotation = view._pose;
            view.ApplyTint(0f);

            var target = go.AddComponent<HandTargetable>();
            target.kind = TargetKind.Card;
            target.id = text;
            target.displayName = text;

            // The intent stripe down the left edge, and its icon near the top, in the card's unit space.
            var stripe = 0f;
            if (style.Intent >= 0)
            {
                stripe = StripeWidth;
                var intent = (WhisperIntent)Mathf.Clamp(style.Intent, 0, 2);
                var colour = FolioPalette.Whisper(intent);
                var sx = StripeWidth / size.x;
                Part(go.transform, "Intent stripe", PaperMeshes.Box, new Vector3(-0.5f + sx * 0.5f, 0f, -0.52f),
                     new Vector3(sx, 1f, 0.06f), material, colour);
                // Ink on the light gold, paper on the darker blue and vermilion: the icon always shows.
                var iconColour = FolioPalette.Luma(colour) > 0.55f ? FolioPalette.Ink : FolioPalette.Paper;
                var iy = 0.5f - (IconSize * 0.5f + 0.004f) / size.y;
                Part(go.transform, "Intent icon", PaperIcons.For(intent), new Vector3(-0.5f + sx * 0.5f, iy, -0.6f),
                     new Vector3(IconSize / size.x, IconSize / size.y, 0.2f), material, iconColour);
            }

            var label = new GameObject("Label").AddComponent<TextMeshPro>();
            label.transform.SetParent(go.transform, false);
            // The card is scaled to its size times its pop; the label undoes the size (not the pop), so the
            // text pops in with the card. It sits just in front of the face, clear of the stripe.
            label.transform.localPosition = new Vector3(stripe * 0.5f / size.x, 0f, -0.55f);
            label.transform.localScale = new Vector3(1f / size.x, 1f / size.y, 1f);
            label.text = text;
            label.color = FolioPalette.Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.enableAutoSizing = true;
            label.fontSizeMin = style.MinFont > 0f ? style.MinFont : MinFontSize;
            label.fontSizeMax = style.MaxFont > 0f ? style.MaxFont : MaxFontSize;
            label.rectTransform.sizeDelta = new Vector2(size.x * 0.88f - stripe, size.y * 0.8f);
            label.Voice();
            view._label = label;
            return view;
        }

        private static void Part(Transform card, string name, Mesh mesh, Vector3 pos, Vector3 scale, Material material, Color colour)
        {
            var go = new GameObject(name);
            go.transform.SetParent(card, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(_block);
        }

        /// <summary>
        /// The largest type size (between the card's least and greatest) at which its words fit the face whole, measured
        /// without auto-sizing, so a row of cards can share one size (SetFontSize). The words are wrapped here the way the
        /// label wraps them (greedily, at spaces) and measured a line at a time: TextMeshPro's preferred width is the width
        /// of the text unwrapped, so measuring the whole sentence against the face's width never fits, and every card fell
        /// to its least size (round 6's cards read at a 6 px x-height in a 1080p film).
        /// </summary>
        public float FittingFontSize()
        {
            if (_label == null) return 0f;
            var auto = _label.enableAutoSizing;
            var size = _label.fontSize;
            var lo = _label.fontSizeMin;
            var hi = Mathf.Max(lo, _label.fontSizeMax);
            var box = _label.rectTransform.sizeDelta * FitSlack;
            _label.enableAutoSizing = false;
            var fit = lo;
            if (FitsAt(hi, box)) fit = hi;
            else
                for (var i = 0; i < 10; i++)
                {
                    var mid = (lo + hi) * 0.5f;
                    if (FitsAt(mid, box)) { fit = mid; lo = mid; }
                    else hi = mid;
                }
            _label.fontSize = size;
            _label.enableAutoSizing = auto;
            _label.text = Text; // measuring may leave another string in the label
            return fit;
        }

        // A little room kept inside the face when fitting, for the difference between this wrap and the label's own.
        private const float FitSlack = 0.97f;
        // Wide and tall enough that a single line is never wrapped while it is measured.
        private const float Unbounded = 1000f;
        private static readonly char[] Spaces = { ' ' };
        private readonly System.Text.StringBuilder _lines = new System.Text.StringBuilder();
        private readonly System.Text.StringBuilder _line = new System.Text.StringBuilder();

        /// <summary>Whether the card's words, wrapped at spaces into the face's width at this size, fit its height.</summary>
        private bool FitsAt(float size, Vector2 box)
        {
            _label.fontSize = size;
            var words = (Text ?? "").Split(Spaces, System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return true;
            _lines.Clear();
            _line.Clear();
            foreach (var word in words)
            {
                if (LineWidth(word) > box.x) return false; // a word wider than the face would be broken mid-word
                if (_line.Length == 0) { _line.Append(word); continue; }
                var longer = _line.ToString() + " " + word;
                if (LineWidth(longer) <= box.x) { _line.Append(' ').Append(word); continue; }
                if (_lines.Length > 0) _lines.Append('\n');
                _lines.Append(_line);
                _line.Clear().Append(word);
            }
            if (_lines.Length > 0) _lines.Append('\n');
            _lines.Append(_line);
            return _label.GetPreferredValues(_lines.ToString(), Unbounded, Unbounded).y <= box.y;
        }

        private float LineWidth(string line) => _label.GetPreferredValues(line, Unbounded, Unbounded).x;

        /// <summary>Sets the card's words at one type size (no auto-sizing), as FittingFontSize measured it.</summary>
        public void SetFontSize(float size)
        {
            if (_label == null || !(size > 0f)) return;
            _label.enableAutoSizing = false;
            _label.fontSize = size;
        }

        /// <summary>The pointer rests on this card (true) or has left it (false): it lifts and brightens a little.</summary>
        public void SetHover(bool on) => _hoverTarget = on ? 1f : 0f;

        /// <summary>A pinch landed on this card: it presses in and springs back, with a brief brightening.</summary>
        public void Pulse()
        {
            _press.Value = 0.9f;
            _press.Velocity = -1.5f;
            _flash = 1f;
        }

        public void Dismiss()
        {
            if (Flying) return; // a card on its way into a villager finishes its flight
            _leaving = true;
            _pop.Target = 0f;
            _hoverTarget = 0f;
        }

        /// <summary>
        /// Sends the card into a villager: it flies from where it hangs to <paramref name="localPoint"/> in the
        /// target's space over FlySeconds, arcing up a little and shrinking as it goes, can't be pinched again
        /// on the way, and is gone when it lands. <paramref name="landed"/> gets the world point it landed at.
        /// </summary>
        public void FlyInto(Transform target, Vector3 localPoint, System.Action<Vector3> landed)
        {
            if (target == null) { Dismiss(); return; }
            _fly = 0f;
            _flyFrom = transform.position;
            _flyTo = target;
            _flyToLocal = localPoint;
            _landed = landed;
            _hoverTarget = 0f;
            _delay = 0f;
            if (_hit != null) _hit.enabled = false;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, Motion.MaxDeltaTime);
            if (_fly >= 0f) { Fly(dt); return; }
            if (_delay > 0f) { _delay -= dt; return; }
            _pop.Step(dt);
            _press.Step(dt);
            _hover = Motion.Damp(_hover, _hoverTarget, _hoverTarget > _hover ? 18f : 10f, dt);
            _flash = Mathf.Max(0f, _flash - dt * 4f);

            var k = Mathf.Max(0f, _pop.Value) * Mathf.Max(0.5f, _press.Value);
            transform.localScale = new Vector3(_size.x * k, _size.y * k, Thickness * k + 0.0001f);

            if (_fixedPose)
            {
                transform.localRotation = _pose;
            }
            else
            {
                // Turned to the eye; a card at the eye itself keeps its last turn (LookRotation of nothing logs every frame
                // and snaps the card square to the world), as the card does when it is taken (below).
                var cam = Camera.main;
                var away = cam != null ? transform.position - cam.transform.position : Vector3.zero;
                if (away.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(away, Vector3.up) * Quaternion.Euler(0f, 0f, _roll);
            }
            // Lift toward the player: the card faces away from the camera along +z, so toward is -forward.
            var parent = transform.parent;
            var home = parent != null ? parent.TransformPoint(_home) : _home;
            transform.position = home - transform.forward * (HoverLift * _hover);

            ApplyTint(Mathf.Max(_hover * 0.6f, _flash));
            if (_leaving && _pop.Value < 0.02f) Destroy(gameObject);
        }

        private void Fly(float dt)
        {
            _fly += dt;
            var t = Mathf.Clamp01(_fly / FlySeconds);
            var e = CubicBezier.EaseInOut.Evaluate(t);
            var to = _flyTo != null ? _flyTo.TransformPoint(_flyToLocal) : _flyFrom;
            var up = _flyTo != null ? _flyTo.up : Vector3.up;
            // A small arc over the top, unless comfort asks for the plainest path.
            var arc = Comfort.Enabled ? 0f : Mathf.Sin(Mathf.PI * t) * 0.025f;
            transform.position = Vector3.LerpUnclamped(_flyFrom, to, e) + up * arc;
            var k = Mathf.Lerp(1f, 0.1f, e);
            transform.localScale = new Vector3(_size.x * k, _size.y * k, Thickness * k + 0.0001f);
            var cam = Camera.main;
            if (cam != null)
            {
                var away = transform.position - cam.transform.position;
                if (away.sqrMagnitude > 1e-8f)
                    transform.rotation = Quaternion.LookRotation(away, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Lerp(_roll, _roll + 25f, e));
            }
            ApplyTint(0.4f * (1f - t));
            if (t < 1f) return;
            var landed = _landed;
            _landed = null;
            _fly = -1f;
            landed?.Invoke(to);
            Destroy(gameObject);
        }

        /// <summary>0 = plain paper, 1 = fully brightened. Written only when it changes, so batching stays cheap.</summary>
        private void ApplyTint(float bright)
        {
            if (_renderer == null) return;
            var target = bright < 0.004f ? 0f : bright;
            if (target == _tintApplied || (target > 0f && Mathf.Abs(target - _tintApplied) < 0.004f)) return;
            _tintApplied = target;
            if (_block == null) _block = new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_block);
            var c = Color.Lerp(FolioPalette.Paper, Color.white, 0.55f * _tintApplied);
            _block.SetColor(BaseColorId, c);
            _renderer.SetPropertyBlock(_block);
        }
    }
}
