using TMPro;
using UnityEngine;
using Motion = Worldsmith.Core.Design.Motion;
using Spring = Worldsmith.Core.Design.Spring;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using Worldsmith.World;

namespace Worldsmith.Book
{
    /// <summary>
    /// A paper card the hands can tap: seed cards on the blank page and whisper cards over a villager.
    /// Pops in on a paper spring, leans toward the player, and carries its text as the target id.
    /// While pointed at it lifts a few millimetres toward the player and brightens (SetHover); a pinch
    /// presses it in and lets it spring back (Pulse). A card either turns to face the player every frame,
    /// or keeps a fixed pose given at creation (the fanned seed cards).
    /// </summary>
    public sealed class CardView : MonoBehaviour
    {
        /// <summary>Card face in metres: wide enough for a seed sentence at a readable size.</summary>
        public static readonly Vector2 Size = new Vector2(0.18f, 0.09f);

        /// <summary>How far a hovered card lifts toward the player, in metres.</summary>
        public const float HoverLift = 0.006f;

        // TextMeshPro world units: 0.15 is a 15 mm em, a cap height of about 10.5 mm in Fraunces.
        private const float MinFontSize = 0.15f;
        private const float MaxFontSize = 0.18f;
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

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <param name="localRotation">A fixed pose relative to the parent; null turns the card to the player every frame.</param>
        public static CardView Create(Transform parent, string text, Vector3 localPosition, float delay, Material material = null,
                                      Quaternion? localRotation = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Card";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = Vector3.zero;
            var r = go.GetComponent<Renderer>();
            if (material == null) material = FolioMaterials.Paper;
            if (material != null) r.sharedMaterial = material;

            var view = go.AddComponent<CardView>();
            view.Text = text;
            view._pop = new Spring(0f, 1f, Spring.Paper);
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

            var label = new GameObject("Label").AddComponent<TextMeshPro>();
            label.transform.SetParent(go.transform, false);
            // The card is scaled to Size times its pop; the label undoes Size (not the pop), so the text
            // pops in with the card. It sits just in front of the face.
            label.transform.localPosition = new Vector3(0f, 0f, -0.55f);
            label.transform.localScale = new Vector3(1f / Size.x, 1f / Size.y, 1f);
            label.text = text;
            label.color = FolioPalette.Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.enableAutoSizing = true;
            label.fontSizeMin = MinFontSize;
            label.fontSizeMax = MaxFontSize;
            label.rectTransform.sizeDelta = new Vector2(Size.x * 0.88f, Size.y * 0.8f);
            label.Voice();
            view._label = label;
            return view;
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
            _leaving = true;
            _pop.Target = 0f;
            _hoverTarget = 0f;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, Motion.MaxDeltaTime);
            if (_delay > 0f) { _delay -= dt; return; }
            _pop.Step(dt);
            _press.Step(dt);
            _hover = Motion.Damp(_hover, _hoverTarget, _hoverTarget > _hover ? 18f : 10f, dt);
            _flash = Mathf.Max(0f, _flash - dt * 4f);

            var k = Mathf.Max(0f, _pop.Value) * Mathf.Max(0.5f, _press.Value);
            transform.localScale = new Vector3(Size.x * k, Size.y * k, Thickness * k + 0.0001f);

            if (_fixedPose)
            {
                transform.localRotation = _pose;
            }
            else
            {
                var cam = Camera.main;
                if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            }
            // Lift toward the player: the card faces away from the camera along +z, so toward is -forward.
            var parent = transform.parent;
            var home = parent != null ? parent.TransformPoint(_home) : _home;
            transform.position = home - transform.forward * (HoverLift * _hover);

            ApplyTint(Mathf.Max(_hover * 0.6f, _flash));
            if (_leaving && _pop.Value < 0.02f) Destroy(gameObject);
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
