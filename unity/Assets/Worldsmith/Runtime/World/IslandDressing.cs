using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// Dresses a built island so it reads as a crafted paper diorama rather than boxes on a board:
    /// stepping-stone paths from every building to the heart of the village, a ring of folded trees and
    /// loose rocks inside the coast (pines, or cacti in a desert, snowy pines on the tundra, crystal shards on a
    /// glass reef), clear of the landmark, all placed from the world's own seed, so the same world always looks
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
            var shape = island.Shape;
            var biome = shape != null ? shape.Biome : "meadow";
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

            // The kind of tree the land grows.
            var treeMesh = PaperMeshes.Pine;
            var treeWidth = 0.72f;
            if (biome == "desert") { treeMesh = PaperMeshes.Cactus; treeWidth = 1f; foliage = new List<Color> { Color.Lerp(FolioPalette.Ok, FolioPalette.Glow, 0.25f), Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.15f) }; }
            else if (biome == "tundra") foliage = new List<Color> { Color.Lerp(FolioPalette.Ok, Color.white, 0.35f), Color.Lerp(FolioPalette.Ok, FolioPalette.Night, 0.3f) };
            else if (biome == "volcanic") foliage = new List<Color> { Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.35f), Color.Lerp(FolioPalette.Ok, FolioPalette.PaperShade, 0.2f), foliage[0] };
            else if (biome == "jungle") foliage = new List<Color> { Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.15f), FolioPalette.Ok, Color.Lerp(FolioPalette.Ok, FolioPalette.Glow, 0.2f) };
            var shards = new[] { new Color(0.56f, 0.80f, 0.86f), new Color(0.74f, 0.70f, 0.93f) };

            // Trees grow toward the coast, in small clumps, never on a path, against a wall, on the landmark or in the sea.
            var trees = 0;
            var wanted = biome == "desert" ? 8 + rng.Next(5) : biome == "jungle" ? 26 + rng.Next(8) : 16 + rng.Next(8);
            for (var attempt = 0; attempt < 400 && trees < wanted; attempt++)
            {
                int x = rng.Next(grid), y = rng.Next(grid);
                if (blocked[x, y] || pathCells.Contains(x * grid + y)) continue;
                var r = (new Vector2(x, y) - middle).magnitude / (grid * 0.5f);
                if (r < 0.4f || !Clear(shape, x, y, 0.035f)) continue; // the middle belongs to the village
                var clump = biome == "desert" ? 1 : 1 + rng.Next(3);
                for (var k = 0; k < clump && trees < wanted; k++)
                {
                    var jitter = new Vector3(((float)rng.NextDouble() - 0.5f) * cell * 0.8f, 0f, ((float)rng.NextDouble() - 0.5f) * cell * 0.8f);
                    var height = cell * Mathf.Lerp(0.95f, 1.6f, (float)rng.NextDouble());
                    var colour = Color.Lerp(foliage[rng.Next(foliage.Count)], FolioPalette.Ink, (float)rng.NextDouble() * 0.18f);
                    var mesh = treeMesh;
                    var width = treeWidth;
                    if (biome == "crystal" && rng.Next(3) > 0)
                    {
                        // A glass reef grows shards more than trees.
                        mesh = PaperMeshes.Spire;
                        width = 0.28f;
                        height *= 0.8f;
                        colour = shards[rng.Next(shards.Length)];
                    }
                    var tree = Piece(mesh == PaperMeshes.Spire ? "Shard" : "Tree", mesh, parent, material, colour);
                    tree.localPosition = island.CellToLocal(new Cell(x, y)) + jitter + Vector3.up * top;
                    tree.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    tree.localScale = new Vector3(height * width, height, height * width);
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
                if (r < 0.55f || !Clear(shape, x, y, 0.02f)) continue;
                var size = cell * Mathf.Lerp(0.25f, 0.55f, (float)rng.NextDouble());
                var stone = biome == "volcanic" ? Color.Lerp(FolioPalette.Ink, FolioPalette.InkDim, 0.45f) : Color.Lerp(FolioPalette.PaperShade, FolioPalette.InkDim, 0.25f);
                var rock = Piece("Rock", PaperMeshes.Stone, parent, material, stone);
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

        /// <summary>True when a cell's centre is on the island's top sheet (at least inset inside the coast) and off the landmark.</summary>
        private static bool Clear(IslandShape shape, int x, int y, float inset)
        {
            if (shape == null) return true;
            IslandShape.CellCentre(new Cell(x, y), out var ux, out var uz);
            if (!shape.OnLand(ux, uz, inset)) return false;
            if (shape.Landmark == Landmark.None) return true;
            var dx = ux - shape.LandmarkX;
            var dz = uz - shape.LandmarkZ;
            var keep = shape.LandmarkRadius + 0.03f;
            return dx * dx + dz * dz > keep * keep;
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
