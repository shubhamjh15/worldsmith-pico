using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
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
            if (_root != null) Destroy(_root.gameObject);
            _root = null;
        }

        public IEnumerator Build(WorldSpec world)
        {
            Clear();
            _root = new GameObject("Island").transform;
            _root.SetParent(transform, false);

            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sheet.name = "Sheet";
            Destroy(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(_root, false);
            sheet.transform.localScale = new Vector3(islandSize, 0.004f, islandSize);
            Tint(sheet, FolioPalette.FromWorld(world.palette, 0));

            var pieces = new List<Transform>();
            var order = new List<StructurePlan>(world.structures);
            var centre = new Cell(WorldLimits.Grid / 2, WorldLimits.Grid / 2);
            order.Sort((a, b) => a.cell.Manhattan(centre).CompareTo(b.cell.Manhattan(centre)));

            for (int i = 0; i < order.Count; i++)
            {
                var s = order[i];
                var piece = MakeStructure(s, world, i);
                piece.SetParent(_root, false);
                piece.localPosition = CellToLocal(s.cell);
                piece.localScale = new Vector3(1f, 0f, 1f);
                _structures[s.id] = piece;
                pieces.Add(piece);
            }

            yield return Unfold(pieces);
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

            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.name = "Roof";
            Destroy(roof.GetComponent<Collider>());
            roof.transform.SetParent(holder, false);
            roof.transform.localScale = new Vector3(w * 0.72f, w * 0.72f, w * 1.02f);
            roof.transform.localPosition = new Vector3(0f, h, 0f);
            roof.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Tint(roof, FolioPalette.FromWorld(world.palette, 2 + index));

            return holder;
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

        private void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            if (paperMaterial != null) r.sharedMaterial = paperMaterial;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }
    }
}
