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
    /// the base sheet settles first, then each structure folds up in a staggered wave from the centre.
    /// Hand-made kit prefabs are used when assigned; otherwise a clean folded-paper placeholder is built,
    /// so the island always appears even before art or generated models arrive.
    /// </summary>
    public sealed class IslandBuilder : MonoBehaviour
    {
        [Tooltip("Island width in metres. The grid maps onto this square.")]
        public float islandSize = 0.6f;
        [Tooltip("Optional prefab per structure kind, e.g. house, well, tower.")]
        public List<KindPrefab> kit = new List<KindPrefab>();
        public Material paperMaterial;

        [System.Serializable]
        public struct KindPrefab { public string kind; public GameObject prefab; }

        private readonly Dictionary<string, Transform> _structures = new Dictionary<string, Transform>();
        private readonly List<Transform> _layers = new List<Transform>();
        private readonly List<Transform> _decor = new List<Transform>();
        private readonly List<Vector3> _decorScale = new List<Vector3>();
        private Transform _plinth;
        private Transform _root;

        public float CellSize => islandSize / WorldLimits.Grid;

        public Vector3 CellToLocal(Cell c)
        {
            float half = islandSize * 0.5f;
            return new Vector3(-half + (c.x + 0.5f) * CellSize, 0f, -half + (c.y + 0.5f) * CellSize);
        }

        public Transform FindStructure(string id) => _structures.TryGetValue(id, out var t) ? t : null;

        public void Clear()
        {
            _structures.Clear();
            _layers.Clear();
            _decor.Clear();
            _decorScale.Clear();
            _plinth = null;
            if (_root != null) Destroy(_root.gameObject);
            _root = null;
        }

        /// <summary>
        /// Builds the island. With a creation sequence everything starts folded flat and ApplyCreation
        /// drives it; without one the island plays its own quick unfold (used when skipping the intro).
        /// </summary>
        public IEnumerator Build(WorldSpec world, CreationSequence sequence = null)
        {
            Clear();
            _root = new GameObject("Island").transform;
            _root.SetParent(transform, false);

            // Every world cuts its own coastline from its seed.
            var coast = IslandDressing.StableHash(world.seed ?? world.title ?? "worldsmith");

            // A dark ink sheet under everything, a little wider than the island, so the diorama reads as
            // one made object on any table or floor the passthrough shows.
            var plinth = new GameObject("Plinth");
            plinth.transform.SetParent(_root, false);
            plinth.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Plinth;
            plinth.AddComponent<MeshRenderer>();
            Tint(plinth, Color.Lerp(FolioPalette.Ink, FolioPalette.InkDim, 0.35f));
            _plinth = plinth.transform;
            _plinth.localScale = new Vector3(islandSize * 1.08f, 0.003f, islandSize * 1.08f);
            _plinth.localPosition = new Vector3(0f, -0.0015f, 0f);

            // Three paper layers fold up in turn: rock, grass, paths. Each is a little smaller and higher,
            // and each is cut by hand: a rounded sheet with its own wobbling edge, like a topographic model.
            for (int i = 0; i < CreationSequence.LayerCount; i++)
            {
                var layer = GameObject.CreatePrimitive(PrimitiveType.Cube);
                layer.name = LayerNames[i];
                layer.GetComponent<MeshFilter>().sharedMesh = PaperMeshes.Contour(coast + i * 7919, 0.04f - i * 0.01f);
                layer.transform.SetParent(_root, false);
                float inset = 1f - i * 0.06f;
                layer.transform.localScale = new Vector3(islandSize * inset, 0.004f, islandSize * inset);
                layer.transform.localPosition = new Vector3(0f, 0.002f + i * 0.004f, 0f);
                Tint(layer, i == 0 ? FolioPalette.PaperShade : FolioPalette.FromWorld(world.palette, i - 1));
                if (i == 0)
                {
                    var ground = layer.AddComponent<HandTargetable>();
                    ground.kind = TargetKind.Ground;
                    ground.displayName = "the village";
                    ground.cellAt = p => LocalToCell(_root.InverseTransformPoint(p));
                }
                else Destroy(layer.GetComponent<Collider>());
                _layers.Add(layer.transform);
            }

            var pieces = new List<Transform>();
            var order = new List<StructurePlan>(world.structures);
            var centre = new Cell(WorldLimits.Grid / 2, WorldLimits.Grid / 2);
            order.Sort((a, b) => a.cell.Manhattan(centre).CompareTo(b.cell.Manhattan(centre)));

            for (int i = 0; i < order.Count; i++)
            {
                var s = order[i];
                var piece = MakeStructure(s, world, i);
                piece.SetParent(_root, false);
                piece.localPosition = CellToLocal(s.cell) + Vector3.up * 0.012f;
                piece.localScale = new Vector3(1f, 0f, 1f);
                var target = piece.gameObject.AddComponent<HandTargetable>();
                target.kind = TargetKind.Structure;
                target.id = s.id;
                target.displayName = string.IsNullOrEmpty(s.name) ? s.kind : s.name;
                _structures[s.id] = piece;
                pieces.Add(piece);
            }

            // Paths, pines and rocks: dressing from the world's seed, folded flat until the paths sheet lands.
            foreach (var d in IslandDressing.Build(world, this, _root, paperMaterial != null ? paperMaterial : FolioMaterials.Paper))
            {
                _decor.Add(d);
                _decorScale.Add(d.localScale);
            }

            if (sequence != null)
            {
                ApplyCreation(sequence, 0f);
                yield break;
            }
            foreach (var l in _layers) l.localScale = new Vector3(l.localScale.x, 0.004f, l.localScale.z);
            StartCoroutine(UnfoldDecor());
            yield return Unfold(pieces);
        }

        private static readonly string[] LayerNames = { "Rock", "Grass", "Paths" };

        /// <summary>Samples the ink-to-island timeline at time t.</summary>
        public void ApplyCreation(CreationSequence sequence, float t)
        {
            for (int i = 0; i < _layers.Count; i++)
            {
                var k = sequence.Layer(i, t);
                var l = _layers[i];
                // A layer lies flat on the page and lifts while it grows to full size.
                float inset = 1f - i * 0.06f;
                float size = islandSize * inset * Mathf.Lerp(0.85f, 1f, k);
                l.localScale = new Vector3(size, Mathf.Lerp(0.0005f, 0.004f, k), size);
                l.gameObject.SetActive(k > 0f);
            }
            if (_plinth != null)
            {
                var k0 = sequence.Layer(0, t);
                _plinth.gameObject.SetActive(k0 > 0f);
                _plinth.localScale = new Vector3(islandSize * Mathf.Lerp(0.9f, 1.08f, k0), 0.003f, islandSize * Mathf.Lerp(0.9f, 1.08f, k0));
            }
            for (int i = 0; i < _decor.Count; i++)
            {
                if (_decor[i] == null) continue;
                // Each piece pops up a beat after the one before, once the paths sheet is down.
                var k = sequence.Layer(CreationSequence.LayerCount - 1, t - DecorStagger * i);
                SetDecor(i, k);
            }
            foreach (var pair in _structures)
            {
                if (pair.Value == null) continue;
                var k = sequence.Building(pair.Key, t);
                pair.Value.localScale = new Vector3(1f, k, 1f);
                pair.Value.gameObject.SetActive(k > 0f);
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

        private void SetDecor(int i, float k)
        {
            var d = _decor[i];
            var s = _decorScale[i];
            d.localScale = new Vector3(s.x * Mathf.Lerp(0.6f, 1f, k), s.y * Mathf.Max(0.0001f, k), s.z * Mathf.Lerp(0.6f, 1f, k));
            d.gameObject.SetActive(k > 0f);
        }

        private IEnumerator UnfoldDecor()
        {
            float total = CoreMotion.PageTurn + DecorStagger * _decor.Count;
            for (float t = 0f; t < total; t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime))
            {
                for (int i = 0; i < _decor.Count; i++)
                {
                    if (_decor[i] == null) continue;
                    var local = Mathf.Clamp01((t - DecorStagger * i) / CoreMotion.PageTurn);
                    SetDecor(i, CubicBezier.EaseOut.Evaluate(local));
                }
                yield return null;
            }
            for (int i = 0; i < _decor.Count; i++) if (_decor[i] != null) SetDecor(i, 1f);
        }

        private IEnumerator Unfold(List<Transform> pieces)
        {
            float duration = CoreMotion.PageTurn;
            float total = duration + CoreMotion.StaggerDelay(pieces.Count, CoreMotion.BuildingStagger);
            float t = 0f;
            while (t < total)
            {
                t += Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (pieces[i] == null) continue;
                    float local = Mathf.Clamp01((t - CoreMotion.StaggerDelay(i, CoreMotion.BuildingStagger)) / duration);
                    float k = CubicBezier.EaseOut.Evaluate(local);
                    pieces[i].localScale = new Vector3(1f, k, 1f);
                }
                yield return null;
            }
            foreach (var p in pieces) if (p != null) p.localScale = Vector3.one;
        }

        private Transform MakeStructure(StructurePlan s, WorldSpec world, int index)
        {
            foreach (var k in kit)
            {
                if (k.kind == s.kind && k.prefab != null)
                {
                    var go = Instantiate(k.prefab);
                    go.name = s.id;
                    // Hands need something to hit; kit art doesn't always ship with colliders.
                    if (go.GetComponentInChildren<Collider>() == null)
                    {
                        var box = go.AddComponent<BoxCollider>();
                        box.size = new Vector3(CellSize * 0.8f, CellSize * HeightFor(s.kind), CellSize * 0.8f);
                        box.center = new Vector3(0f, box.size.y * 0.5f, 0f);
                    }
                    return go.transform;
                }
            }
            return MakePlaceholder(s, world, index);
        }

        private Transform MakePlaceholder(StructurePlan s, WorldSpec world, int index)
        {
            var holder = new GameObject(s.id).transform;
            float w = CellSize * 0.8f;
            float h = HeightFor(s.kind) * CellSize;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(holder, false);
            body.transform.localScale = new Vector3(w, h, w);
            body.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
            Tint(body, FolioPalette.Paper);
            Lantern(body, LanternFor(s.kind)); // lived-in buildings glow through their paper walls at night
            if (LanternFor(s.kind) > 0f && s.kind != "monument") Openings(holder, w, h);
            else if (s.kind == "farm") Furrows(holder, w, h, world, index);

            // A folded paper gable with a slight overhang, like a pop-up book roof.
            var roof = new GameObject("Roof");
            roof.transform.SetParent(holder, false);
            roof.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.GableRoof;
            roof.AddComponent<MeshRenderer>();
            roof.transform.localScale = new Vector3(w * 1.25f, w * 0.9f, w * 1.12f);
            roof.transform.localPosition = new Vector3(0f, h, 0f);
            roof.transform.localRotation = Quaternion.Euler(0f, (index % 2) * 90f, 0f); // ridges vary, like a real village
            Tint(roof, FolioPalette.FromWorld(world.palette, 2 + index));

            return holder;
        }

        /// <summary>
        /// A door and windows cut into the side that faces the player (-z) and the two flanks. Windows are
        /// ink by day and light up from inside at night, so a village shows where people live after dark.
        /// </summary>
        private void Openings(Transform holder, float w, float h)
        {
            var inset = 0.0006f;
            var doorH = Mathf.Min(h * 0.5f, w * 0.62f);
            Slit(holder, new Vector3(w * 0.26f, doorH, 0.0012f), new Vector3(0f, doorH * 0.5f, -w * 0.5f - inset), FolioPalette.Ink, 0f);

            var pane = w * 0.17f;
            // The first row sits beside the door, the rest stack above it while they fit under the eaves.
            for (var r = 0; r < 4; r++)
            {
                var y = Mathf.Max(pane * 1.2f, doorH * 0.7f) + r * pane * 2.2f;
                if (y + pane * 0.8f > h) break;
                Slit(holder, new Vector3(pane, pane, 0.0012f), new Vector3(-w * 0.3f, y, -w * 0.5f - inset), FolioPalette.Ink, 1.8f);
                Slit(holder, new Vector3(pane, pane, 0.0012f), new Vector3(w * 0.3f, y, -w * 0.5f - inset), FolioPalette.Ink, 1.8f);
                Slit(holder, new Vector3(0.0012f, pane, pane), new Vector3(-w * 0.5f - inset, y, 0f), FolioPalette.Ink, 1.8f);
                Slit(holder, new Vector3(0.0012f, pane, pane), new Vector3(w * 0.5f + inset, y, 0f), FolioPalette.Ink, 1.8f);
            }
        }

        /// <summary>Raised rows across a field, in the world's colours, so a farm reads as tilled land.</summary>
        private void Furrows(Transform holder, float w, float h, WorldSpec world, int index)
        {
            var colour = Color.Lerp(FolioPalette.FromWorld(world.palette, 3 + index), FolioPalette.Ok, 0.5f);
            for (var i = 0; i < 4; i++)
            {
                var x = -w * 0.36f + i * w * 0.24f;
                Slit(holder, new Vector3(w * 0.1f, h * 0.9f, w * 0.86f), new Vector3(x, h + h * 0.45f, 0f), colour, 0f);
            }
        }

        private void Slit(Transform parent, Vector3 size, Vector3 localPos, Color colour, float glow)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = glow > 0f ? "Window" : "Cut";
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localScale = size;
            go.transform.localPosition = localPos;
            Tint(go, colour);
            Lantern(go, glow);
        }

        private static float HeightFor(string kind)
        {
            switch (kind)
            {
                case "tower": return 3.2f;
                case "temple": return 2.2f;
                case "monument": return 2.6f;
                case "well": return 0.5f;
                case "farm": return 0.3f;
                case "bridge":
                case "dock": return 0.25f;
                default: return 1.1f;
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

        /// <summary>How brightly a building glows at night (the paper shader multiplies by darkness).</summary>
        private static void Lantern(GameObject go, float glow)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || glow <= 0f) return;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetFloat("_Glow", glow);
            r.SetPropertyBlock(block);
        }

        private void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            if (paperMaterial != null) r.sharedMaterial = paperMaterial;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            r.SetPropertyBlock(block);
        }
    }
}
