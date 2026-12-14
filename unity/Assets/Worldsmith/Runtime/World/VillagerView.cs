using TMPro;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using CoreMotion = Worldsmith.Core.Design.Motion;

namespace Worldsmith.World
{
    /// <summary>
    /// One villager on the island. Follows the simulation's cell with damped motion so steps read as a walk,
    /// bobs a little while moving, stands up like a paper cut-out during creation, and shows what it says
    /// in a small ink caption on a paper slip that always faces the player.
    /// </summary>
    public sealed class VillagerView : MonoBehaviour
    {
        public const float SpeechSeconds = 4.5f;

        public VillagerState State { get; private set; }
        private IslandBuilder _island;
        private Transform _body;
        private TextMeshPro _caption;
        private Transform _slip;
        private Vector3 _slipSize;
        private bool _captionShown = true;
        private float _bob;
        private float _stand = 1f;
        private float _speechUntil;
        private float _waveUntil;

        public static VillagerView Create(VillagerState state, IslandBuilder island, Color colour)
        {
            var root = new GameObject($"Villager {state.Plan.name}");
            root.transform.SetParent(island.transform, false);
            var view = root.AddComponent<VillagerView>();
            view.State = state;
            view._island = island;

            var target = root.AddComponent<HandTargetable>();
            target.kind = TargetKind.Villager;
            target.id = state.Plan.id;
            target.displayName = state.Plan.name;

            // A stand-up paper cut-out (2 units tall, centred), not a capsule: it matches the island and
            // reads as a figure from any angle once it turns to face the player.
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            float s = island.CellSize * 0.45f;
            body.transform.localScale = new Vector3(s, s, s * 1.4f);
            body.transform.localPosition = new Vector3(0f, s, 0f);
            body.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Figure;
            var r = body.AddComponent<MeshRenderer>();
            r.sharedMaterial = island.paperMaterial != null ? island.paperMaterial : FolioMaterials.Paper;
            var hit = body.AddComponent<BoxCollider>();
            hit.size = new Vector3(1.1f, 2f, 1.2f); // a little generous: fingertips and eyes are not precise
            if (r != null)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", colour);
                r.SetPropertyBlock(block);
            }
            view._body = body.transform;

            var caption = new GameObject("Caption").AddComponent<TextMeshPro>();
            caption.transform.SetParent(root.transform, false);
            caption.transform.localPosition = new Vector3(0f, s * 3.2f, 0f);
            caption.fontSize = 0.18f;
            caption.alignment = TextAlignmentOptions.Bottom;
            caption.color = FolioPalette.Ink;
            caption.rectTransform.sizeDelta = new Vector2(0.22f, 0.08f);
            caption.textWrappingMode = TextWrappingModes.Normal;
            caption.text = "";
            caption.Voice();
            view._caption = caption;

            // Words sit on paper, never on nothing: a thin paper slip behind the caption, sized to the text.
            var slip = new GameObject("Slip");
            slip.transform.SetParent(caption.transform, false);
            slip.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var slipRenderer = slip.AddComponent<MeshRenderer>();
            slipRenderer.sharedMaterial = r.sharedMaterial;
            slipRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var slipBlock = new MaterialPropertyBlock();
            slipBlock.SetColor("_BaseColor", FolioPalette.Paper);
            slipRenderer.SetPropertyBlock(slipBlock);
            view._slip = slip.transform;
            view.ShowCaption(false);

            root.transform.localPosition = island.CellToLocal(state.Cell) + Vector3.up * IslandBuilder.SurfaceY;
            return view;
        }

        /// <summary>0 = flat on the page, 1 = standing. Driven by the creation sequence.</summary>
        public void SetStandUp(float k) => _stand = Mathf.Clamp01(k);

        public void Speak(string words)
        {
            if (string.IsNullOrWhiteSpace(words) || _caption == null) return;
            ShowCaption(true);
            _caption.text = words.Trim();
            _caption.ForceMeshUpdate();
            // Fit the slip to the words: the text's own bounds plus a small paper margin, just behind it.
            var b = _caption.textBounds;
            var pad = 0.008f;
            _slipSize = new Vector3(Mathf.Max(0.02f, b.size.x + pad * 2f), Mathf.Max(0.015f, b.size.y + pad * 1.6f), 0.0008f);
            if (_slip != null) _slip.localPosition = new Vector3(b.center.x, b.center.y, 0.0015f);
            _speechUntil = Time.time + SpeechSeconds;
        }

        /// <summary>A small hop and turn toward the player, used once when the world finishes rising.</summary>
        public void Wave() => _waveUntil = Time.time + 1.2f;

        /// <summary>The player is looking at this villager: they turn and look up at the giant.</summary>
        public void SetWatched(bool watched) => _watched = watched;
        public bool IsWatched => _watched;

        private bool _watched;
        private float _lookUp;

        /// <summary>The caption and its slip only exist on screen while there are words to show.</summary>
        private void ShowCaption(bool on)
        {
            if (_caption == null || on == _captionShown) return;
            _captionShown = on;
            _caption.gameObject.SetActive(on);
        }

        private void Update()
        {
            if (State == null || _island == null) return;
            float dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            var target = _island.CellToLocal(State.Cell) + Vector3.up * IslandBuilder.SurfaceY;
            var p = transform.localPosition;
            p.x = CoreMotion.Damp(p.x, target.x, 8f, dt);
            p.z = CoreMotion.Damp(p.z, target.z, 8f, dt);
            transform.localPosition = p;

            var flat = new Vector3(target.x - p.x, 0f, target.z - p.z);
            bool moving = flat.sqrMagnitude > 1e-6f;
            var cam = Camera.main;
            if ((_watched || Time.time < _waveUntil) && cam != null)
            {
                var toCam = transform.parent.InverseTransformPoint(cam.transform.position) - p;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 1e-6f)
                    transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.LookRotation(toCam), 1f - Mathf.Exp(-12f * dt));
            }
            else if (moving)
            {
                transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.LookRotation(flat), 1f - Mathf.Exp(-10f * dt));
            }

            _bob = moving ? _bob + dt * 14f : 0f;
            float hop = Time.time < _waveUntil ? Mathf.Abs(Mathf.Sin((_waveUntil - Time.time) * 8f)) * 0.35f : 0f;
            _lookUp = CoreMotion.Damp(_lookUp, _watched ? 1f : 0f, 6f, dt);
            if (_body != null)
            {
                float s = _island.CellSize * 0.45f;
                _body.localPosition = new Vector3(0f, s + (Mathf.Abs(Mathf.Sin(_bob)) * 0.25f + hop) * s, 0f);
                // Leaning back to look up at the giant reads clearly even at this size.
                _body.localRotation = Quaternion.Euler(-22f * _lookUp, 0f, 0f);
            }
            transform.localScale = new Vector3(1f, Mathf.Max(0.001f, _stand), 1f);

            if (_caption != null)
            {
                var visible = Time.time < _speechUntil && _stand > 0.99f;
                var a = visible ? Mathf.Clamp01((_speechUntil - Time.time) / 0.5f) : 0f;
                ShowCaption(a > 0f);
                if (a > 0f)
                {
                    _caption.alpha = a;
                    // The slip can't fade (it is opaque paper), so it rolls up as the words fade.
                    if (_slip != null) _slip.localScale = new Vector3(_slipSize.x, _slipSize.y * Mathf.SmoothStep(0f, 1f, a * 2f), _slipSize.z);
                    if (cam != null) _caption.transform.rotation = Quaternion.LookRotation(_caption.transform.position - cam.transform.position);
                }
            }
        }
    }
}
