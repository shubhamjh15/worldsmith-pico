using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Book;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Marks a collider as something the hands can act on. The island, buildings, villagers, the book
    /// and the quill each carry one, so the hand tracker only has to say what is under the fingertip.
    /// While a hand, controller or mouse points at it, it brightens a little so the player knows what a
    /// pinch would act on.
    /// </summary>
    public sealed class HandTargetable : MonoBehaviour
    {
        public TargetKind kind = TargetKind.Ground;
        public string id;
        public string displayName;
        [Tooltip("How much _Glow rises while pointed at. The Paper shader only shows _Glow at night, so the base colour lifts a little too.")]
        public float hoverGlow = 0.35f;
        [Tooltip("How far the base colour moves toward white while pointed at.")]
        [Range(0f, 0.5f)] public float hoverLift = 0.08f;

        /// <summary>For the ground: converts a world point to a grid cell.</summary>
        public System.Func<Vector3, Worldsmith.Core.Cell> cellAt;

        /// <summary>True while the player's pointer rests on this target.</summary>
        public bool IsHovered { get; private set; }

        /// <summary>The whole island is ground; lighting all of it on every glance would only be noise.</summary>
        public bool ShowsHover => kind != TargetKind.Ground && kind != TargetKind.None;

        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly List<Renderer> Found = new List<Renderer>();
        private static MaterialPropertyBlock _block;

        private struct Lit
        {
            public Renderer Renderer;
            public bool HasGlow;
            public float GlowSet;
            public bool HasColour;
            public Color ColourBefore;
            public Color ColourSet;
        }

        private readonly List<Lit> _lit = new List<Lit>();

        public HandTarget ToTarget(Vector3 worldPoint)
        {
            var t = new HandTarget { Kind = kind, Id = id, Name = displayName };
            if (cellAt != null) t.Cell = cellAt(worldPoint);
            return t;
        }

        /// <summary>Finds the targetable on a hit collider or its parents.</summary>
        public static bool TryResolve(Collider c, Vector3 point, out HandTarget target)
        {
            target = HandTarget.Nothing;
            if (c == null) return false;
            var t = c.GetComponentInParent<HandTargetable>();
            if (t == null) return false;
            target = t.ToTarget(point);
            return true;
        }

        /// <summary>Called by GestureInput as the pointer arrives on (true) or leaves (false) this target.</summary>
        public void SetHovered(bool on)
        {
            if (on == IsHovered) return;
            IsHovered = on;
            if (!ShowsHover) return;
            // A card animates its own hover (it lifts and brightens, and owns its tint every frame).
            if (TryGetComponent(out CardView card)) { card.SetHover(on); return; }
            if (on) Brighten(); else Restore();
            // Buildings and villagers also get a thin vermilion shell, so the target reads at arm's length.
            var outline = GetComponentInParent<Worldsmith.World.OutlineShell>();
            if (outline != null) outline.SetOutline(on);
        }

        /// <summary>
        /// A pinch landed here: a card answers with its own press; anything else (a villager, a building, the
        /// quill) squashes to 92% for 0.12 s so the player sees the pinch registered.
        /// </summary>
        public void Pressed()
        {
            if (TryGetComponent(out CardView card)) { card.Pulse(); return; }
            if (!TryGetComponent(out PressSquash squash)) squash = gameObject.AddComponent<PressSquash>();
            squash.Play();
        }

        private void OnDisable()
        {
            if (IsHovered) { Restore(); IsHovered = false; }
        }

        private void Brighten()
        {
            _lit.Clear();
            if (_block == null) _block = new MaterialPropertyBlock();
            // Only renderers that belong to this target, not to a target nested inside it.
            GetComponentsInChildren(false, Found);
            for (var i = 0; i < Found.Count; i++)
            {
                var r = Found[i];
                if (r == null || r.GetComponentInParent<HandTargetable>() != this) continue;
                var m = r.sharedMaterial;
                if (m == null) continue;
                var hasGlow = m.HasProperty(GlowId);
                var hasColour = m.HasProperty(BaseColorId);
                if (!hasGlow && !hasColour) continue; // text and other non-paper renderers keep their look

                r.GetPropertyBlock(_block);
                var lit = new Lit { Renderer = r, HasGlow = hasGlow, HasColour = hasColour };
                if (hasGlow)
                {
                    // Read the current value first (lanterns already glow), then add to it.
                    var before = _block.HasFloat(GlowId) ? _block.GetFloat(GlowId) : m.GetFloat(GlowId);
                    lit.GlowSet = before + hoverGlow;
                    _block.SetFloat(GlowId, lit.GlowSet);
                }
                if (hasColour)
                {
                    lit.ColourBefore = _block.HasColor(BaseColorId) ? _block.GetColor(BaseColorId) : m.GetColor(BaseColorId);
                    lit.ColourSet = Color.Lerp(lit.ColourBefore, Color.white, hoverLift);
                    lit.ColourSet.a = lit.ColourBefore.a;
                    _block.SetColor(BaseColorId, lit.ColourSet);
                }
                r.SetPropertyBlock(_block);
                _lit.Add(lit);
            }
            Found.Clear();
        }

        private void Restore()
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            for (var i = 0; i < _lit.Count; i++)
            {
                var lit = _lit[i];
                if (lit.Renderer == null) continue;
                lit.Renderer.GetPropertyBlock(_block);
                // Undo only what is still ours: if a view set a new value meanwhile (a lantern lit at
                // dusk, a new tint), that value wins and is left alone.
                if (lit.HasGlow && Mathf.Approximately(_block.GetFloat(GlowId), lit.GlowSet))
                    _block.SetFloat(GlowId, lit.GlowSet - hoverGlow);
                if (lit.HasColour && _block.GetColor(BaseColorId) == lit.ColourSet)
                    _block.SetColor(BaseColorId, lit.ColourBefore);
                lit.Renderer.SetPropertyBlock(_block);
            }
            _lit.Clear();
        }
    }
}
