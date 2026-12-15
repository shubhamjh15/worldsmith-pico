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
    /// in a small ink caption on a paper slip that always faces the player, hung on a thread above its head.
    /// Only the newest speaker's caption shows, so a chatty village never stacks slips over the island.
    /// Villagers are children of the IslandBuilder's transform (not of the lifted island), so they stand on
    /// IslandBuilder.TopY, which follows the island as it rises off the page.
    /// Transforms are written only when they change, so a village standing still costs almost nothing.
    /// </summary>
    public sealed class VillagerView : MonoBehaviour
    {
        public const float SpeechSeconds = 4.5f;

        // The caption: a 13 mm em on a 12 cm slip, at most two lines.
        private const float CaptionSize = 0.13f;
        private const float CaptionWidth = 0.12f;
        private const int CaptionLines = 2;
        // How far the slip hangs above the head.
        private const float ThreadLength = 0.012f;
        // A target a fingertip can find: 2.5 x 3 x 2.5 cm, whatever the figure's own size.
        private static readonly Vector3 HitSize = new Vector3(0.025f, 0.03f, 0.025f);

        /// <summary>The villager whose words are showing; a new speaker hides the one before.</summary>
        private static VillagerView _speaker;

        public VillagerState State { get; private set; }
        private IslandBuilder _island;
        private Transform _body;
        private TextMeshPro _caption;
        private Transform _slip;
        private Transform _thread;
        private Vector3 _slipSize;
        private float _slipBottom;     // the slip's lower edge, in the caption's space
        private bool _captionShown = true;
        private float _bob;
        private float _stand = 1f;
        private float _speechUntil;
        private float _waveUntil;
        private float _figure;         // the figure's half height (its scale), metres
        private OutlineShell _outline;

        // Last values written, so unchanged transforms are left alone.
        private Vector3 _bodyPosSet = new Vector3(float.NaN, 0f, 0f);
        private float _bodyLeanSet = float.NaN;
        private float _standSet = float.NaN;
        private float _alphaSet = -1f;
        private float _slipRollSet = -1f;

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
            view._figure = s;
            body.transform.localScale = new Vector3(s, s, s * 1.4f);
            body.transform.localPosition = new Vector3(0f, s, 0f);
            body.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Figure;
            var r = body.AddComponent<MeshRenderer>();
            r.sharedMaterial = island.paperMaterial != null ? island.paperMaterial : FolioMaterials.Paper;
            var hit = body.AddComponent<BoxCollider>();
            // Generous: fingertips and eyes are not precise. The size is in metres, undone from the body's scale.
            hit.size = new Vector3(HitSize.x / s, HitSize.y / s, HitSize.z / (s * 1.4f));
            hit.center = new Vector3(0f, (HitSize.y * 0.5f - s) / s, 0f); // from the feet up
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", colour);
            r.SetPropertyBlock(block);
            view._body = body.transform;

            var caption = new GameObject("Caption").AddComponent<TextMeshPro>();
            caption.transform.SetParent(root.transform, false);
            caption.transform.localPosition = new Vector3(0f, s * 2.15f + ThreadLength, 0f);
            caption.fontSize = CaptionSize;
            caption.alignment = TextAlignmentOptions.Bottom;
            caption.color = FolioPalette.Ink;
            // Two lines of 13 mm type, then an ellipsis: a slip, not a page.
            caption.rectTransform.sizeDelta = new Vector2(CaptionWidth, CaptionSize * 0.135f * CaptionLines);
            // Pivot on the lower edge: the slip turns to the player about where its thread is tied.
            caption.rectTransform.pivot = new Vector2(0.5f, 0f);
            caption.textWrappingMode = TextWrappingModes.Normal;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.maxVisibleLines = CaptionLines;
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

            // The slip hangs on a 1 mm ink thread from just above the villager's head.
            var thread = new GameObject("Thread");
            thread.transform.SetParent(root.transform, false);
            thread.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var threadRenderer = thread.AddComponent<MeshRenderer>();
            threadRenderer.sharedMaterial = r.sharedMaterial;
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
            // Fit the slip to the words: the text's own bounds plus a small paper margin, just behind it.
            var b = _caption.textBounds;
            var pad = 0.006f;
            _slipSize = new Vector3(Mathf.Max(0.02f, b.size.x + pad * 2f), Mathf.Max(0.014f, b.size.y + pad * 1.6f), 0.0008f);
            if (_slip != null) _slip.localPosition = new Vector3(b.center.x, b.center.y, 0.0015f);
            _slipBottom = b.center.y - _slipSize.y * 0.5f;
            // Hang the slip so its lower edge is a thread's length above the head.
            _caption.transform.localPosition = new Vector3(0f, _figure * 2.15f + ThreadLength - _slipBottom, 0f);
            _slipRollSet = -1f;
            _alphaSet = -1f;
            PlaceThread();
            _speechUntil = Time.time + SpeechSeconds;
        }

        /// <summary>A small hop and turn toward the player, used once when the world finishes rising.</summary>
        public void Wave() => _waveUntil = Time.time + 1.2f;

        /// <summary>The player is looking at this villager: they turn and look up at the giant.</summary>
        public void SetWatched(bool watched) => _watched = watched;
        public bool IsWatched => _watched;

        private bool _watched;
        private float _lookUp;

        private void HideSpeech()
        {
            _speechUntil = 0f;
            ShowCaption(false);
        }

        private void OnDestroy()
        {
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

        /// <summary>The thread runs straight down from the slip's lower edge to just above the head.</summary>
        private void PlaceThread()
        {
            if (_thread == null || _caption == null) return;
            var headTop = _figure * 2.15f;
            var slipLow = _caption.transform.localPosition.y + _slipBottom;
            var length = Mathf.Max(0.001f, slipLow - headTop);
            _thread.localPosition = new Vector3(0f, headTop + length * 0.5f, 0f);
            _thread.localScale = new Vector3(0.001f, length, 0.001f);
        }

        private void Update()
        {
            if (State == null || _island == null) return;
            float dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            var target = _island.CellToLocal(State.Cell) + Vector3.up * _island.TopY;
            var p = transform.localPosition;
            // A villager the giant is looking at stops where they stand to look back; once the giant looks
            // away they walk on to wherever their day has taken them in the meantime.
            if (_watched) target = new Vector3(p.x, target.y, p.z);
            var next = new Vector3(CoreMotion.Damp(p.x, target.x, 8f, dt), target.y, CoreMotion.Damp(p.z, target.z, 8f, dt));
            if ((next - p).sqrMagnitude > 1e-12f) transform.localPosition = next;

            var flat = new Vector3(target.x - next.x, 0f, target.z - next.z);
            bool moving = flat.sqrMagnitude > 1e-6f;
            var cam = Camera.main;
            if ((_watched || Time.time < _waveUntil) && cam != null)
            {
                var toCam = transform.parent.InverseTransformPoint(cam.transform.position) - next;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 1e-6f) Turn(Quaternion.LookRotation(toCam), 12f, dt);
            }
            else if (moving)
            {
                Turn(Quaternion.LookRotation(flat), 10f, dt);
            }

            _bob = moving ? _bob + dt * 14f : 0f;
            float hop = Time.time < _waveUntil ? Mathf.Abs(Mathf.Sin((_waveUntil - Time.time) * 8f)) * 0.35f : 0f;
            _lookUp = CoreMotion.Damp(_lookUp, _watched ? 1f : 0f, 6f, dt);
            if (_lookUp < 1e-3f && !_watched) _lookUp = 0f;
            if (_body != null)
            {
                float s = _figure;
                var bodyPos = new Vector3(0f, s + (Mathf.Abs(Mathf.Sin(_bob)) * 0.25f + hop) * s, 0f);
                if (bodyPos != _bodyPosSet) { _body.localPosition = bodyPos; _bodyPosSet = bodyPos; }
                // Leaning back to look up at the giant reads clearly even at this size.
                var lean = -22f * _lookUp;
                if (lean != _bodyLeanSet) { _body.localRotation = Quaternion.Euler(lean, 0f, 0f); _bodyLeanSet = lean; }
            }
            var stand = Mathf.Max(0.001f, _stand);
            if (stand != _standSet) { transform.localScale = new Vector3(1f, stand, 1f); _standSet = stand; }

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
                    // Faces the player, turning about its lower edge, where the thread is tied.
                    if (cam != null)
                    {
                        var away = _caption.transform.position - cam.transform.position;
                        if (away.sqrMagnitude > 1e-8f) _caption.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
                    }
                }
            }
        }

        private void Turn(Quaternion to, float rate, float dt)
        {
            var from = transform.localRotation;
            if (Quaternion.Angle(from, to) < 0.05f) return;
            transform.localRotation = Quaternion.Slerp(from, to, 1f - Mathf.Exp(-rate * dt));
        }
    }
}
