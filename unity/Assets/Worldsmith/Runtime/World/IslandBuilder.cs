using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Flow;
using Worldsmith.Core.Interaction;
using Worldsmith.Input;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CubicBezier = Worldsmith.Core.Design.CubicBezier;

namespace Worldsmith.World
{
    /// <summary>
    /// Builds the paper island for a WorldSpec under this transform and plays the "unfold" entrance:
    /// the base sheet settles first, then each structure hinges up from the page like a pop-up book, in a
    /// staggered wave from the centre, overshooting a little before it settles.
    /// Hand-made kit prefabs are used when assigned; otherwise a clean folded-paper placeholder is built,
    /// so the island always appears even before art or generated models arrive.
    /// The island sits on the right page of the atlas, so it is sized to fit inside that page. As its sheets
    /// fold up, the whole island rises a few centimetres off the page on four folded paper V-struts, so it
    /// truly stands up out of the book; everything standing on it (buildings, dressing) rides with it, and
    /// villagers (children of this transform, not of the lifted island) add Lift to their height (TopY).
    /// </summary>
    public sealed class IslandBuilder : MonoBehaviour
    {
        [Tooltip("Island width in metres. The grid maps onto this square; keep it inside the right page (0.36 m).")]
        public float islandSize = 0.32f;
        [Tooltip("Optional prefab per structure kind, e.g. house, well, tower.")]
        public List<KindPrefab> kit = new List<KindPrefab>();
        public Material paperMaterial;

        [System.Serializable]
        public struct KindPrefab { public string kind; public GameObject prefab; }

        /// <summary>Height of the island's top sheet above the page, in metres: where buildings, dressing and villagers stand.</summary>
        public const float SurfaceY = 0.0146f;
        /// <summary>How far the finished island stands above the page, in metres.</summary>
        public const float LiftHeight = 0.06f;

        // The dark plinth: a thin sheet lifted clear of the page so the two never fight for the same depth.
        private const float PlinthBottom = 0.0006f;
        private const float PlinthThickness = 0.002f;
        private const float PlinthScale = 1.05f;
        // Rock, grass and paths stack on the plinth, each one sheet thick.
        private const float LayerThickness = 0.004f;
        private const float LayerBase = PlinthBottom + PlinthThickness; // bottom of the rock sheet
        // Lanterns: the walls only warm a little at night, the windows carry the light.
        private const float WindowGlow = 2f;
        // Ease-out-back strength for a peak of about 1.15.
        private const float Overshoot = 2.16f;
        // Construction stops for the frame after this many seconds, so a big village doesn't hitch.
        private const float FrameBudget = 0.0025f;
        // The rise off the page: a gentler ease-out-back than the buildings', peaking about 10% high.
        private const float LiftOvershoot = 1.70158f;
        // The V-struts: each leg is a strip of card this wide and thick; the feet meet on the page and the
        // two tops spread this far apart (each side) under the plinth.
        private const float StrutWidth = 0.012f;
        private const float StrutThickness = 0.0008f;
        private const float StrutSpread = 0.011f;

        private sealed class Folded
        {
            public Transform Holder;
            public Transform Hinge;
            public Transform Roof;
            public Vector3 RoofScale;
        }

        private readonly Dictionary<string, Transform> _structures = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Folded> _folds = new Dictionary<string, Folded>();
        private readonly List<Transform> _layers = new List<Transform>();
        private readonly List<Transform> _decor = new List<Transform>();
        private readonly List<Vector3> _decorScale = new List<Vector3>();
        private Transform _plinth;
        private Transform _root;
        private Transform _struts;
        private readonly List<Transform> _legs = new List<Transform>();
        private int _buildId;
        private float _liftApplied = -1f;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");

        public float CellSize => islandSize / WorldLimits.Grid;

        /// <summary>How far the island stands above the page right now, in metres (0 while folded flat, LiftHeight once risen).</summary>
        public float Lift { get; private set; }

        /// <summary>Height of the island's top sheet above this transform right now: SurfaceY plus Lift.</summary>
        public float TopY => SurfaceY + Lift;

        /// <summary>The key of the current world's coastline (PaperMeshes.Contour(CoastKey, CoastWobble) is the rock sheet).</summary>
        public int CoastKey { get; private set; }

        /// <summary>The wobble of the rock sheet's coastline, for PaperMeshes.Contour/ContourOutline.</summary>
        public const float CoastWobble = 0.04f;

        /// <summary>True once Build has cut a coastline for the current world (CoastKey and CoastWash are valid).</summary>
        public bool HasCoast { get; private set; }

        /// <summary>The current world's first wash: the colour its ink and its grass are made from.</summary>
        public Color CoastWash { get; private set; } = FolioPalette.Glow;

        /// <summary>The world position of a cell's centre on the island's top sheet, lift included.</summary>
        public Vector3 CellToWorld(Cell c) => transform.TransformPoint(CellToLocal(c) + Vector3.up * TopY);

        private Material Mat => paperMaterial != null ? paperMaterial : FolioMaterials.Paper;

        public Vector3 CellToLocal(Cell c)
        {
            float half = islandSize * 0.5f;
            return new Vector3(-half + (c.x + 0.5f) * CellSize, 0f, -half + (c.y + 0.5f) * CellSize);
        }

        public Transform FindStructure(string id) => id != null && _structures.TryGetValue(id, out var t) ? t : null;

        public void Clear()
        {
            _buildId++; // a build still in progress stops at its next step
            _structures.Clear();
            _folds.Clear();
            _layers.Clear();
            _decor.Clear();
            _decorScale.Clear();
            _plinth = null;
            if (_root != null) Destroy(_root.gameObject);
            _root = null;
            _legs.Clear();
            if (_struts != null) Destroy(_struts.gameObject);
            _struts = null;
            Lift = 0f;
            _liftApplied = -1f;
            HasCoast = false;
            // The old world's coastlines go with it (the plinth mesh is kept: it is not one of them).
            PaperMeshes.ClearContours();
        }

        /// <summary>
        /// Builds the island. With a creation sequence everything starts folded flat and ApplyCreation
        /// drives it; without one the island plays its own quick unfold (used when skipping the intro).
        /// Construction is spread over a few frames so a large village never stalls the headset.
        /// </summary>
        public IEnumerator Build(WorldSpec world, CreationSequence sequence = null)
        {
            Clear();
            var build = ++_buildId;
            var frameStart = Time.realtimeSinceStartup;
            _root = new GameObject("Island").transform;
            _root.SetParent(transform, false);
            var hidden = sequence != null; // ApplyCreation reveals each piece in its turn

            // Every world cuts its own coastline from its seed, and takes its washes from its palette.
            var coast = IslandDressing.StableHash(world.seed ?? world.title ?? "worldsmith");
            var wash = FolioPalette.Wash(world.palette);
            CoastKey = coast;
            CoastWash = wash[0];
            HasCoast = true;

            // The four folded struts the island rises on; flat (hidden) until the sheets start to lift.
            BuildStruts();
            SetLift(0f);

            // A dark sheet under everything, a little wider than the island, so the diorama reads as
            // one made object on the page. It floats just above the paper so the two never z-fight.
            var plinth = Part("Plinth", _root, PaperMeshes.Plinth,
                              new Vector3(islandSize * PlinthScale, PlinthThickness, islandSize * PlinthScale),
                              new Vector3(0f, PlinthBottom + PlinthThickness * 0.5f, 0f),
                              Color.Lerp(FolioPalette.PaperShade, FolioPalette.Ink, 0.45f), castShadows: true);
            _plinth = plinth;
            if (hidden) plinth.gameObject.SetActive(false);

            // Three paper layers fold up in turn: rock, grass, paths. Each is a little smaller and higher,
            // and each is cut by hand: a rounded sheet with its own wobbling edge, like a topographic model.
            // Rock is the world's first wash darkened toward ink, so the cliff reads under the grass; grass and
            // paths are paper washed with the world's colours.
            var layerColours = new[]
            {
                Color.Lerp(wash[0], FolioPalette.Ink, 0.25f),
                Color.Lerp(FolioPalette.Paper, wash[0], 0.6f),
                Color.Lerp(FolioPalette.Paper, wash[1 % wash.Count], 0.35f),
            };
            for (int i = 0; i < CreationSequence.LayerCount; i++)
            {
                float inset = 1f - i * 0.06f;
                var layer = Part(LayerNames[i], _root, PaperMeshes.Contour(coast + i * 7919, CoastWobble - i * 0.01f),
                                 new Vector3(islandSize * inset, LayerThickness, islandSize * inset),
                                 new Vector3(0f, LayerCentre(i), 0f), layerColours[i], castShadows: true);
                if (i == 0)
                {
                    // The ground target spans the whole island's height, so a pinch on any sheet lands on it.
                    var box = layer.gameObject.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 1f, 0f);
                    box.size = new Vector3(1.06f, 3f, 1.06f);
                    var ground = layer.gameObject.AddComponent<HandTargetable>();
                    ground.kind = TargetKind.Ground;
                    ground.displayName = "the village";
                    ground.cellAt = p => LocalToCell(_root.InverseTransformPoint(p));
                }
                if (hidden) layer.gameObject.SetActive(false);
                _layers.Add(layer);
            }

            var pieces = new List<Folded>();
            var order = new List<StructurePlan>(world.structures);
            var centre = new Cell(WorldLimits.Grid / 2, WorldLimits.Grid / 2);
            order.Sort((a, b) => a.cell.Manhattan(centre).CompareTo(b.cell.Manhattan(centre)));

            for (int i = 0; i < order.Count; i++)
            {
                var s = order[i];
                var fold = MakeStructure(s, wash, i);
                var piece = fold.Holder;
                piece.SetParent(_root, false);
                piece.localPosition = CellToLocal(s.cell) + Vector3.up * SurfaceY;
                var target = piece.gameObject.AddComponent<HandTargetable>();
                target.kind = TargetKind.Structure;
                target.id = s.id;
                target.displayName = string.IsNullOrEmpty(s.name) ? s.kind : s.name;
                piece.gameObject.AddComponent<OutlineShell>(); // built only if someone asks for the hover outline
                _structures[s.id] = piece;
                _folds[s.id] = fold;
                SetFold(fold, 0f);
                pieces.Add(fold);

                if (Time.realtimeSinceStartup - frameStart > FrameBudget)
                {
                    yield return null;
                    if (build != _buildId || _root == null) yield break;
                    frameStart = Time.realtimeSinceStartup;
                }
            }

            yield return null;
            if (build != _buildId || _root == null) yield break;

            // Paths, pines and rocks: dressing from the world's seed, folded flat until the paths sheet lands.
            // Built across frames on the same budget; every piece is made hidden.
            var dressing = new List<Transform>();
            yield return IslandDressing.Build(world, this, _root, Mat, dressing, FrameBudget);
            if (build != _buildId || _root == null) yield break;
            foreach (var d in dressing)
            {
                if (d == null) continue;
                _decor.Add(d);
                _decorScale.Add(d.localScale);
                d.gameObject.SetActive(false);
            }

            if (sequence != null)
            {
                ApplyCreation(sequence, 0f);
                yield break;
            }
            for (int i = 0; i < _layers.Count; i++) _layers[i].gameObject.SetActive(true);
            if (_plinth != null) _plinth.gameObject.SetActive(true);
            StartCoroutine(UnfoldDecor(build));
            yield return Unfold(pieces, build);
        }

        private static readonly string[] LayerNames = { "Rock", "Grass", "Paths" };

        private static float LayerCentre(int i) => LayerBase + LayerThickness * (i + 0.5f);

        /// <summary>Samples the ink-to-island timeline at time t.</summary>
        public void ApplyCreation(CreationSequence sequence, float t)
        {
            // The island rises off the page while its sheets fold up.
            var foldSpan = sequence.FoldUpEnd - sequence.InkBleedEnd;
            SetLift(foldSpan > 1e-4f ? Clamp01((t - sequence.InkBleedEnd) / foldSpan) : (t >= sequence.InkBleedEnd ? 1f : 0f));

            for (int i = 0; i < _layers.Count; i++)
            {
                var k = sequence.Layer(i, t);
                var l = _layers[i];
                if (l == null) continue;
                // A layer lies flat on the page and lifts while it grows to full size.
                float inset = 1f - i * 0.06f;
                float size = islandSize * inset * Mathf.Lerp(0.85f, 1f, k);
                l.localScale = new Vector3(size, Mathf.Lerp(0.0005f, LayerThickness, k), size);
                l.gameObject.SetActive(k > 0f);
            }
            if (_plinth != null)
            {
                var k0 = sequence.Layer(0, t);
                _plinth.gameObject.SetActive(k0 > 0f);
                var size = islandSize * Mathf.Lerp(0.9f, PlinthScale, k0);
                _plinth.localScale = new Vector3(size, PlinthThickness, size);
            }

            // Each dressing piece pops up a beat after the one before, once the paths sheet is down.
            var decorStart = sequence.InkBleedEnd + CreationSequence.LayerStagger * (CreationSequence.LayerCount - 1);
            for (int i = 0; i < _decor.Count; i++)
            {
                if (_decor[i] == null) continue;
                SetDecor(i, Clamp01((t - decorStart - DecorStagger * i) / CreationSequence.LayerDuration));
            }

            foreach (var pair in _folds)
            {
                var start = sequence.BuildingStart(pair.Key);
                var local = start == null ? 1f : Clamp01((t - start.Value) / CreationSequence.BuildingDuration);
                SetFold(pair.Value, local);
            }
        }

        public Cell LocalToCell(Vector3 local)
        {
            float half = islandSize * 0.5f;
            int x = Mathf.Clamp(Mathf.FloorToInt((local.x + half) / CellSize), 0, WorldLimits.Grid - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt((local.z + half) / CellSize), 0, WorldLimits.Grid - 1);
            return new Cell(x, y);
        }

        private const float DecorStagger = 0.018f;

        /// <summary>Ease-out-back: rises past 1 (to about 1.15) and settles back, like card springing up.</summary>
        private static float Back(float x) => Back(x, Overshoot);

        private static float Back(float x, float overshoot)
        {
            x = Clamp01(x);
            var u = x - 1f;
            return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
        }

        /// <summary>x is the rise's linear progress, 0 (lying on the page) to 1 (standing LiftHeight above it).</summary>
        private void SetLift(float x)
        {
            Lift = LiftHeight * Mathf.Max(0f, Back(x, LiftOvershoot));
            if (Mathf.Abs(Lift - _liftApplied) < 1e-5f) return;
            _liftApplied = Lift;
            if (_root != null) _root.localPosition = new Vector3(0f, Lift, 0f);
            UpdateStruts();
        }

        /// <summary>Four V-struts under the plinth, a quarter of the way in from each corner.</summary>
        private void BuildStruts()
        {
            _legs.Clear();
            if (_struts != null) Destroy(_struts.gameObject);
            _struts = new GameObject("Struts").transform;
            _struts.SetParent(transform, false);
            var colour = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.6f);
            for (var i = 0; i < 4; i++)
                for (var side = 0; side < 2; side++)
                    _legs.Add(Part("Strut leg", _struts, PaperMeshes.Box, Vector3.one * 0.0001f, Vector3.zero, colour, castShadows: true));
        }

        private void UpdateStruts()
        {
            if (_struts == null) return;
            var top = Lift + PlinthBottom; // the plinth's underside
            var show = Lift > 0.002f;
            if (_struts.gameObject.activeSelf != show) _struts.gameObject.SetActive(show);
            if (!show) return;
            var corner = islandSize * 0.28f;
            for (var i = 0; i < _legs.Count; i++)
            {
                var leg = _legs[i];
                if (leg == null) continue;
                var strut = i / 2;
                var side = (i & 1) == 0 ? -1f : 1f;
                var cx = (strut & 1) == 0 ? -corner : corner;
                var cz = (strut & 2) == 0 ? -corner : corner;
                // Each leg runs from the fold on the page up to one edge of the V under the plinth.
                var foot = new Vector3(cx, 0.0003f, cz);
                var head = new Vector3(cx + side * StrutSpread, top, cz);
                var along = head - foot;
                var length = along.magnitude;
                leg.localPosition = (foot + head) * 0.5f;
                leg.localRotation = Quaternion.FromToRotation(Vector3.up, along / Mathf.Max(1e-5f, length));
                leg.localScale = new Vector3(StrutThickness, length, StrutWidth);
            }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        /// <summary>x is the piece's own linear progress, 0 (folded flat) to 1 (standing).</summary>
        private void SetDecor(int i, float x)
        {
            var d = _decor[i];
            var s = _decorScale[i];
            var spread = Mathf.Lerp(0.6f, 1f, CubicBezier.EaseOut.Evaluate(x));
            d.localScale = new Vector3(s.x * spread, s.y * Mathf.Max(0.0001f, Back(x)), s.z * spread);
            d.gameObject.SetActive(x > 0f);
        }

        /// <summary>
        /// x is the building's own linear progress. It hinges up from lying flat behind its footprint,
        /// swings a little past upright toward the player and settles; the roof follows a beat later.
        /// </summary>
        private static void SetFold(Folded f, float x)
        {
            if (f == null || f.Holder == null) return;
            f.Holder.gameObject.SetActive(x > 0f);
            if (f.Hinge != null)
            {
                f.Hinge.localRotation = Quaternion.Euler(90f * (1f - Back(x)), 0f, 0f);
                f.Hinge.localScale = new Vector3(1f, Mathf.Lerp(0.5f, 1f, CubicBezier.EaseOut.Evaluate(x)), 1f);
            }
            if (f.Roof != null)
            {
                var r = Clamp01((x - 0.25f) / 0.75f);
                var spread = Mathf.Lerp(0.7f, 1f, CubicBezier.EaseOut.Evaluate(r));
                f.Roof.localScale = new Vector3(f.RoofScale.x * spread, f.RoofScale.y * Mathf.Max(0.0001f, Back(r)), f.RoofScale.z * spread);
            }
        }

        private IEnumerator UnfoldDecor(int build)
        {
            float total = CoreMotion.PageTurn + DecorStagger * _decor.Count;
            for (float t = 0f; t < total; t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime))
            {
                if (build != _buildId) yield break;
                for (int i = 0; i < _decor.Count; i++)
                {
                    if (_decor[i] == null) continue;
                    SetDecor(i, Clamp01((t - DecorStagger * i) / CoreMotion.PageTurn));
                }
                yield return null;
            }
            if (build != _buildId) yield break;
            for (int i = 0; i < _decor.Count; i++) if (_decor[i] != null) SetDecor(i, 1f);
        }

        private IEnumerator Unfold(List<Folded> pieces, int build)
        {
            float duration = CoreMotion.PageTurn;
            float total = duration + CoreMotion.StaggerDelay(pieces.Count, CoreMotion.BuildingStagger);
            float t = 0f;
            while (t < total)
            {
                if (build != _buildId) yield break;
                t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
                SetLift(Clamp01(t / duration));
                for (int i = 0; i < pieces.Count; i++)
                    SetFold(pieces[i], Clamp01((t - CoreMotion.StaggerDelay(i, CoreMotion.BuildingStagger)) / duration));
                yield return null;
            }
            if (build != _buildId) yield break;
            SetLift(1f);
            foreach (var p in pieces) SetFold(p, 1f);
        }

        private Folded MakeStructure(StructurePlan s, IList<Color> wash, int index)
        {
            foreach (var k in kit)
            {
                if (k.kind == s.kind && k.prefab != null)
                {
                    var holder = new GameObject(s.id).transform;
                    var depth = CellSize * 0.8f;
                    var content = MakeHinge(holder, depth, out var hinge);
                    var go = Instantiate(k.prefab, content, false);
                    go.name = k.prefab.name;
                    // Hands need something to hit; kit art doesn't always ship with colliders.
                    if (go.GetComponentInChildren<Collider>() == null)
                    {
                        var box = go.AddComponent<BoxCollider>();
                        box.size = new Vector3(depth, CellSize * HeightFor(s.kind), depth);
                        box.center = new Vector3(0f, box.size.y * 0.5f, 0f);
                    }
                    return new Folded { Holder = holder, Hinge = hinge };
                }
            }
            return MakePlaceholder(s, wash, index);
        }

        /// <summary>
        /// holder (at the cell) / Hinge (on the back edge of the footprint) / Folded (the piece itself, back
        /// at the cell centre). Turning the hinge lays the piece flat behind its footprint, like a pop-up.
        /// </summary>
        private static Transform MakeHinge(Transform holder, float depth, out Transform hinge)
        {
            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(holder, false);
            hinge.localPosition = new Vector3(0f, 0f, depth * 0.5f);
            var content = new GameObject("Folded").transform;
            content.SetParent(hinge, false);
            content.localPosition = new Vector3(0f, 0f, -depth * 0.5f);
            return content;
        }

        private Folded MakePlaceholder(StructurePlan s, IList<Color> wash, int index)
        {
            var holder = new GameObject(s.id).transform;
            float w = CellSize * 0.8f;
            float h = HeightFor(s.kind) * CellSize;
            var content = MakeHinge(holder, w, out var hinge);

            var body = Part("Body", content, PaperMeshes.Box, new Vector3(w, h, w), new Vector3(0f, h * 0.5f, 0f), FolioPalette.Paper, castShadows: true);
            // A slightly generous box: buildings are small and fingertips are not precise.
            var hit = body.gameObject.AddComponent<BoxCollider>();
            hit.center = new Vector3(0f, 0.05f, 0f);
            hit.size = new Vector3(1.3f, 1.1f, 1.3f);
            var lantern = LanternFor(s.kind);
            // Lived-in buildings: the walls warm a little at night, the windows carry the light.
            Lantern(body.gameObject, lantern * 0.2f);
            if (lantern > 0f && s.kind != "monument") Openings(content, w, h);
            else if (s.kind == "farm") Furrows(content, w, h, wash, index);

            // A folded paper gable with a slight overhang, like a pop-up book roof, in one of the world's washes.
            var roofColour = Color.Lerp(wash[(2 + index) % wash.Count], FolioPalette.Ink, 0.12f);
            var roof = Part("Roof", content, PaperMeshes.GableRoof, new Vector3(w * 1.25f, w * 0.9f, w * 1.12f), new Vector3(0f, h, 0f), roofColour, castShadows: true);
            roof.localRotation = Quaternion.Euler(0f, (index % 2) * 90f, 0f); // ridges vary, like a real village

            return new Folded { Holder = holder, Hinge = hinge, Roof = roof, RoofScale = roof.localScale };
        }

        /// <summary>
        /// A door and windows cut into the side that faces the player (-z) and the two flanks. Windows are
        /// ink by day and light up from inside at night, so a village shows where people live after dark.
        /// </summary>
        private void Openings(Transform parent, float w, float h)
        {
            var inset = 0.0006f;
            var doorH = Mathf.Min(h * 0.5f, w * 0.62f);
            Slit(parent, new Vector3(w * 0.26f, doorH, 0.0012f), new Vector3(0f, doorH * 0.5f, -w * 0.5f - inset), FolioPalette.Ink, 0f);

            var pane = w * 0.24f;
            // The first row sits beside the door, the rest stack above it while they fit under the eaves.
            for (var r = 0; r < 4; r++)
            {
                var y = Mathf.Max(pane * 1.2f, doorH * 0.7f) + r * pane * 2.2f;
                if (y + pane * 0.8f > h) break;
                Slit(parent, new Vector3(pane, pane, 0.0012f), new Vector3(-w * 0.3f, y, -w * 0.5f - inset), FolioPalette.Ink, WindowGlow);
                Slit(parent, new Vector3(pane, pane, 0.0012f), new Vector3(w * 0.3f, y, -w * 0.5f - inset), FolioPalette.Ink, WindowGlow);
                Slit(parent, new Vector3(0.0012f, pane, pane), new Vector3(-w * 0.5f - inset, y, 0f), FolioPalette.Ink, WindowGlow);
                Slit(parent, new Vector3(0.0012f, pane, pane), new Vector3(w * 0.5f + inset, y, 0f), FolioPalette.Ink, WindowGlow);
            }
        }

        /// <summary>Raised rows across a field, in the world's washes, so a farm reads as tilled land.</summary>
        private void Furrows(Transform parent, float w, float h, IList<Color> wash, int index)
        {
            var colour = Color.Lerp(wash[(3 + index) % wash.Count], FolioPalette.Ok, 0.5f);
            for (var i = 0; i < 4; i++)
            {
                var x = -w * 0.36f + i * w * 0.24f;
                Slit(parent, new Vector3(w * 0.1f, h * 0.9f, w * 0.86f), new Vector3(x, h + h * 0.45f, 0f), colour, 0f);
            }
        }

        /// <summary>A small cut piece: no collider and no shadow (it is far smaller than a shadow texel).</summary>
        private void Slit(Transform parent, Vector3 size, Vector3 localPos, Color colour, float glow)
        {
            var t = Part(glow > 0f ? "Window" : "Cut", parent, PaperMeshes.Box, size, localPos, colour, castShadows: false);
            Lantern(t.gameObject, glow);
        }

        /// <summary>A drawn piece on a shared mesh, tinted per renderer; no collider.</summary>
        private Transform Part(string name, Transform parent, Mesh mesh, Vector3 scale, Vector3 localPos, Color colour, bool castShadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            if (!castShadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(go, colour);
            return go.transform;
        }

        /// <summary>Height in cells: half again the plain proportions, so the village reads from arm's length.</summary>
        private static float HeightFor(string kind)
        {
            const float scale = 1.5f;
            switch (kind)
            {
                case "tower": return 3.2f * scale;
                case "temple": return 2.2f * scale;
                case "monument": return 2.6f * scale;
                case "well": return 0.5f * scale;
                case "farm": return 0.3f * scale;
                case "bridge":
                case "dock": return 0.25f * scale;
                default: return 1.1f * scale;
            }
        }

        private static float LanternFor(string kind)
        {
            switch (kind)
            {
                case "farm":
                case "dock":
                case "bridge":
                case "well": return 0f;
                case "temple":
                case "tower": return 0.9f;
                default: return 0.6f;
            }
        }

        /// <summary>How brightly a piece glows at night (the paper shader multiplies by darkness), per renderer.</summary>
        private static void Lantern(GameObject go, float glow)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || glow <= 0f) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(GlowId, glow);
            r.SetPropertyBlock(_block);
        }

        private void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var m = Mat;
            if (m != null) r.sharedMaterial = m;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
        }
    }
}
