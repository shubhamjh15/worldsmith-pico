using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;

namespace Worldsmith.World
{
    /// <summary>
    /// Dresses a built island so it reads as a crafted paper diorama rather than boxes on a board:
    /// stepping-stone paths from every building to the heart of the village, a ring of folded pines and
    /// loose rocks around the coast, all placed from the world's own seed, so the same world always looks
    /// the same and two worlds never do. Pure decoration: no colliders, nothing the hands can hit, and
    /// every piece shares two meshes and one material, so the whole set draws in a few instanced batches,
    /// and none of it casts shadows (each piece is smaller than a shadow texel at this scale).
    /// Built as a coroutine on a per-frame time budget, so a big island never stalls the headset; every
    /// piece is made hidden, and the island unfolds it in its turn.
    /// </summary>
    public static class IslandDressing
    {
        /// <summary>
        /// Builds the dressing under <paramref name="parent"/>, adding the pieces (inactive) to
        /// <paramref name="pieces"/> in the order they should unfold. Yields a frame whenever a frame has
        /// spent <paramref name="frameBudget"/> seconds on it; stops early if the parent is destroyed.
        /// The layout depends only on the world's seed, never on how the frames fall.
        /// </summary>
        public static IEnumerator Build(WorldSpec world, IslandBuilder island, Transform parent, Material material,
                                        List<Transform> pieces, float frameBudget)
        {
            if (pieces == null || world == null || world.structures == null || world.structures.Count == 0) yield break;
            var frameStart = Time.realtimeSinceStartup;

            var rng = new System.Random(StableHash(world.seed ?? world.title ?? "worldsmith"));
            var grid = WorldLimits.Grid;
            var cell = island.CellSize;
            var top = IslandBuilder.SurfaceY; // the top sheet of the island

            // Cells a building stands on, and a one-cell margin around it, stay clear.
            var blocked = new bool[grid, grid];
            foreach (var s in world.structures)
                for (var dx = -1; dx <= 1; dx++)
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        int x = s.cell.x + dx, y = s.cell.y + dy;
                        if (x >= 0 && y >= 0 && x < grid && y < grid) blocked[x, y] = true;
                    }

            // The heart of the village: the building nearest the middle of the grid.
            var middle = new Vector2((grid - 1) * 0.5f, (grid - 1) * 0.5f);
            var heart = world.structures[0];
            foreach (var s in world.structures)
                if ((new Vector2(s.cell.x, s.cell.y) - middle).sqrMagnitude < (new Vector2(heart.cell.x, heart.cell.y) - middle).sqrMagnitude)
                    heart = s;

            // Stepping stones: a slightly wandering line of flat hexagons from each building to the heart.
            var stoneShade = FolioPalette.PaperShade;
            var stonePaper = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.35f);
            var pathCells = new HashSet<int>();
            foreach (var s in world.structures)
            {
                if (s == heart) continue;
                var from = island.CellToLocal(s.cell);
                var to = island.CellToLocal(heart.cell);
                var length = Vector3.Distance(from, to);
                var steps = Mathf.FloorToInt(length / (cell * 0.62f));
                var side = Vector3.Cross(Vector3.up, (to - from).normalized);
                var bend = ((float)rng.NextDouble() - 0.5f) * cell * 1.4f;
                for (var i = 1; i < steps; i++)
                {
                    var u = i / (float)steps;
                    var p = Vector3.Lerp(from, to, u) + side * (bend * Mathf.Sin(u * Mathf.PI));
                    var c = island.LocalToCell(p);
                    // Skip the stones that would sit under a building.
                    if (Vector3.Distance(p, from) < cell * 0.75f || Vector3.Distance(p, to) < cell * 0.75f) continue;
                    pathCells.Add(c.x * grid + c.y);
                    var size = cell * Mathf.Lerp(0.34f, 0.46f, (float)rng.NextDouble());
                    var stone = Piece("Stone", PaperMeshes.Stone, parent, material, (i & 1) == 0 ? stoneShade : stonePaper);
                    stone.localPosition = p + Vector3.up * top;
                    stone.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 60f, 0f);
                    stone.localScale = new Vector3(size, 0.0016f, size);
                    pieces.Add(stone);
                    if (Time.realtimeSinceStartup - frameStart > frameBudget)
                    {
                        yield return null;
                        if (parent == null) yield break;
                        frameStart = Time.realtimeSinceStartup;
                    }
                }
            }

            // Foliage is paper green, leaning a quarter of the way toward the world's own accent, so a
            // desert of embers and a reef of glass each grow their own kind of tree without clashing.
            var lean = FolioPalette.Ok;
            if (world.palette != null)
                foreach (var hex in world.palette)
                {
                    var c = FolioPalette.Hex(hex, FolioPalette.PaperShade);
                    Color.RGBToHSV(c, out _, out var sat, out var val);
                    if (sat > 0.3f && val > 0.25f) { lean = c; break; }
                }
            var foliage = new List<Color>
            {
                Color.Lerp(FolioPalette.Ok, lean, 0.25f),
                Color.Lerp(Color.Lerp(FolioPalette.Ok, lean, 0.25f), FolioPalette.PaperShade, 0.3f),
                Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.25f),
            };

            // Pines grow toward the coast, in small clumps, never on a path or against a wall.
            var trees = 0;
            var wanted = 16 + rng.Next(8);
            for (var attempt = 0; attempt < 400 && trees < wanted; attempt++)
            {
                int x = rng.Next(grid), y = rng.Next(grid);
                if (blocked[x, y] || pathCells.Contains(x * grid + y)) continue;
                var r = (new Vector2(x, y) - middle).magnitude / (grid * 0.5f);
                if (r < 0.48f || r > 0.92f) continue; // the middle belongs to the village; the very corners to the sea
                var clump = 1 + rng.Next(3);
                for (var k = 0; k < clump && trees < wanted; k++)
                {
                    var jitter = new Vector3(((float)rng.NextDouble() - 0.5f) * cell * 0.8f, 0f, ((float)rng.NextDouble() - 0.5f) * cell * 0.8f);
                    var height = cell * Mathf.Lerp(0.95f, 1.6f, (float)rng.NextDouble());
                    var colour = Color.Lerp(foliage[rng.Next(foliage.Count)], FolioPalette.Ink, (float)rng.NextDouble() * 0.18f);
                    var tree = Piece("Pine", PaperMeshes.Pine, parent, material, colour);
                    tree.localPosition = island.CellToLocal(new Cell(x, y)) + jitter + Vector3.up * top;
                    tree.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    tree.localScale = new Vector3(height * 0.72f, height, height * 0.72f);
                    pieces.Add(tree);
                    trees++;
                    if (Time.realtimeSinceStartup - frameStart > frameBudget)
                    {
                        yield return null;
                        if (parent == null) yield break;
                        frameStart = Time.realtimeSinceStartup;
                    }
                }
                blocked[x, y] = true;
            }

            // A scatter of low rocks near the shore, the shade of the cliff paper.
            var rocks = 8 + rng.Next(6);
            for (var attempt = 0; attempt < 200 && rocks > 0; attempt++)
            {
                int x = rng.Next(grid), y = rng.Next(grid);
                if (blocked[x, y] || pathCells.Contains(x * grid + y)) continue;
                var r = (new Vector2(x, y) - middle).magnitude / (grid * 0.5f);
                if (r < 0.6f || r > 0.95f) continue;
                var size = cell * Mathf.Lerp(0.25f, 0.55f, (float)rng.NextDouble());
                var rock = Piece("Rock", PaperMeshes.Stone, parent, material, Color.Lerp(FolioPalette.PaperShade, FolioPalette.InkDim, 0.25f));
                rock.localPosition = island.CellToLocal(new Cell(x, y)) + Vector3.up * top;
                rock.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 60f, 0f);
                rock.localScale = new Vector3(size, size * 0.45f, size * 0.8f);
                pieces.Add(rock);
                blocked[x, y] = true;
                rocks--;
                if (Time.realtimeSinceStartup - frameStart > frameBudget)
                {
                    yield return null;
                    if (parent == null) yield break;
                    frameStart = Time.realtimeSinceStartup;
                }
            }
        }

        private static Transform Piece(string name, Mesh mesh, Transform parent, Material material, Color colour)
        {
            var go = new GameObject(name);
            go.SetActive(false); // hidden until the island unfolds it
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            // Every dressing piece is a couple of centimetres at most: far below a shadow texel, so it
            // only costs shadow-pass draw calls. The island's sheets and buildings carry the shadows.
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Block.Clear();
            Block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(Block);
            return go.transform;
        }

        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>FNV-1a: the same text gives the same island on every device and every run.</summary>
        public static int StableHash(string text)
        {
            unchecked
            {
                var h = (int)2166136261;
                foreach (var ch in text) { h ^= ch; h *= 16777619; }
                return h;
            }
        }
    }
}
