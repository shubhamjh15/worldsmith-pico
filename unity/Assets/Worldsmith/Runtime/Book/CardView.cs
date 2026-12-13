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
    /// A small paper card the hands can tap: seed cards on the blank page and whisper cards over a villager.
    /// Pops in on a paper spring, leans toward the player, and carries its text as the target id.
    /// </summary>
    public sealed class CardView : MonoBehaviour
    {
        public static readonly Vector2 Size = new Vector2(0.14f, 0.05f);

        public string Text { get; private set; }
        private Spring _pop;
        private bool _leaving;

        public static CardView Create(Transform parent, string text, Vector3 localPosition, float delay, Material material = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Card";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = Vector3.zero;
            var r = go.GetComponent<Renderer>();
            if (material != null) r.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", FolioPalette.Paper);
            block.SetColor("_Color", FolioPalette.Paper);
            r.SetPropertyBlock(block);

            var view = go.AddComponent<CardView>();
            view.Text = text;
            view._pop = new Spring(0f, 1f, Spring.Paper);
            view._delay = delay;

            var target = go.AddComponent<HandTargetable>();
            target.kind = TargetKind.Card;
            target.id = text;
            target.displayName = text;

            var label = new GameObject("Label").AddComponent<TextMeshPro>();
            label.transform.SetParent(go.transform, false);
            // The card is scaled, so the label undoes that scale and sits just in front of the face.
            label.transform.localPosition = new Vector3(0f, 0f, -0.55f);
            label.text = text;
            label.color = FolioPalette.Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 0.05f;
            label.fontSizeMax = 0.16f;
            label.rectTransform.sizeDelta = new Vector2(Size.x * 0.9f, Size.y * 0.85f);
            label.Voice();
            view._label = label;
            return view;
        }

        private float _delay;
        private TextMeshPro _label;

        public void Dismiss()
        {
            _leaving = true;
            _pop.Target = 0f;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, Motion.MaxDeltaTime);
            if (_delay > 0f) { _delay -= dt; return; }
            _pop.Step(dt);
            var k = Mathf.Max(0f, _pop.Value);
            transform.localScale = new Vector3(Size.x * k, Size.y * k, 0.002f * k + 0.0001f);
            if (_label != null)
            {
                var s = transform.localScale;
                _label.transform.localScale = new Vector3(s.x > 0 ? 1f / s.x : 0f, s.y > 0 ? 1f / s.y : 0f, 1f) * (k > 0 ? 1f : 0f);
            }
            var cam = Camera.main;
            if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            if (_leaving && _pop.Value < 0.02f) Destroy(gameObject);
        }
    }
}
