using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// Dresses a villager's paper cut-out for its role (see Core Costumes): a hat, an apron, a basket or a
    /// tool, each a few pieces of tinted card on the shared paper material, so the silhouette tells a fisher
    /// from a smith at arm's length. Pieces are children of the figure's body, in the figure's own units
    /// (2 tall, y from -1 to 1, the head's top at 0.95, facing +z), so they hop, lean and squash with it. The doll has
    /// real depth (PaperDoll), so anything worn on its front or back sits on its surface there (PaperMeshes.DollFront),
    /// and hats are rounded cones that sit on the round head from every side.
    /// Built once when the villager is made; nothing here runs per frame.
    /// Tools stay close to the body (a rod at most 14 degrees off upright, nothing past 0.9 figure units to the
    /// side), so a villager at a building's door never pokes a rod or a plank through its wall or roof.
    /// </summary>
    public static class VillagerCostume
    {
        private static Mesh _bell, _star;
        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>Adds the costume's pieces under the body. Returns the top of the dressed figure in figure units.</summary>
        public static float Dress(Transform body, Costume costume, Material material, Color tint)
        {
            var ink = FolioPalette.Ink;
            var dim = FolioPalette.InkDim;
            var leather = Color.Lerp(FolioPalette.Glow, ink, 0.45f);
            var straw = Color.Lerp(FolioPalette.Glow, FolioPalette.Paper, 0.25f);
            var top = 0.97f;
            switch (costume)
            {
                case Costume.Fisher:
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 0.93f, 0f), new Vector3(0f, 0f, -6f), new Vector3(1.15f, 0.07f, 0.9f), Color.Lerp(FolioPalette.Wonder, FolioPalette.Paper, 0.2f), material);
                    Piece(body, PaperMeshes.Blot, new Vector3(0f, 1.03f, 0f), Vector3.zero, new Vector3(0.62f, 0.2f, 0.45f), Color.Lerp(FolioPalette.Wonder, FolioPalette.Paper, 0.2f), material);
                    // The rod leans only a little off upright; the line hangs from its tip.
                    Piece(body, PaperMeshes.Box, new Vector3(0.55f, 0.1f, 0.06f), new Vector3(0f, 0f, -14f), new Vector3(0.05f, 1.8f, 0.05f), dim, material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.77f, 0.6f, 0.06f), Vector3.zero, new Vector3(0.02f, 0.74f, 0.02f), ink, material);
                    top = 1.13f;
                    break;
                case Costume.Smith:
                    Piece(body, PaperMeshes.Box, new Vector3(0f, -0.38f, Front(-0.38f, 0.02f)), Vector3.zero, new Vector3(0.64f, 1.05f, 0.04f), Color.Lerp(ink, dim, 0.4f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 0.1f, Front(0.1f, 0.02f)), Vector3.zero, new Vector3(0.36f, 0.3f, 0.04f), Color.Lerp(ink, dim, 0.4f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(-0.55f, -0.25f, 0.06f), new Vector3(0f, 0f, 20f), new Vector3(0.07f, 0.8f, 0.06f), leather, material);
                    Piece(body, PaperMeshes.Box, new Vector3(-0.69f, 0.13f, 0.06f), new Vector3(0f, 0f, 20f), new Vector3(0.36f, 0.17f, 0.13f), dim, material);
                    break;
                case Costume.Farmer:
                    Piece(body, PaperMeshes.Blot, new Vector3(0f, 0.9f, 0f), Vector3.zero, new Vector3(1.4f, 0.06f, 0.8f), straw, material);
                    Piece(body, PaperMeshes.Blot, new Vector3(0f, 0.99f, 0f), Vector3.zero, new Vector3(0.62f, 0.18f, 0.42f), straw, material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.58f, -0.38f, 0.05f), Vector3.zero, new Vector3(0.44f, 0.3f, 0.3f), leather, material);
                    Piece(body, PaperMeshes.Ring, new Vector3(0.58f, -0.22f, 0.05f), new Vector3(90f, 0f, 0f), new Vector3(0.38f, 0.04f, 0.38f), leather, material);
                    top = 1.08f;
                    break;
                case Costume.Lookout:
                    Piece(body, PaperMeshes.DollCap, new Vector3(0f, 0.84f, 0f), Vector3.zero, new Vector3(0.85f, 0.85f, 1f), Color.Lerp(FolioPalette.Help, ink, 0.25f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.5f, 0.64f, 0.08f), new Vector3(0f, 0f, 12f), new Vector3(0.62f, 0.13f, 0.13f), dim, material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.82f, 0.71f, 0.08f), new Vector3(0f, 0f, 12f), new Vector3(0.1f, 0.2f, 0.18f), ink, material);
                    top = 1.33f;
                    break;
                case Costume.Lantern:
                    Piece(body, PaperMeshes.Box, new Vector3(0.5f, 0.25f, 0.06f), Vector3.zero, new Vector3(0.05f, 1.7f, 0.05f), dim, material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.62f, 1.08f, 0.06f), Vector3.zero, new Vector3(0.28f, 0.05f, 0.05f), dim, material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.74f, 0.88f, 0.06f), Vector3.zero, new Vector3(0.22f, 0.3f, 0.22f), FolioPalette.Glow, material, glow: 0.8f);
                    Piece(body, PaperMeshes.Box, new Vector3(0.74f, 1.05f, 0.06f), Vector3.zero, new Vector3(0.28f, 0.05f, 0.26f), ink, material);
                    top = 1.12f;
                    break;
                case Costume.StarHat:
                    Piece(body, PaperMeshes.DollTallCap, new Vector3(0f, 0.84f, 0f), Vector3.zero, new Vector3(0.84f, 1f, 1f), Color.Lerp(FolioPalette.Help, ink, 0.4f), material);
                    Piece(body, PaperMeshes.Blot, new Vector3(0f, 0.85f, 0f), Vector3.zero, new Vector3(1.05f, 0.06f, 0.6f), Color.Lerp(FolioPalette.Help, ink, 0.4f), material);
                    Piece(body, Star, new Vector3(0.05f, 1.22f, 0.16f), Vector3.zero, new Vector3(0.3f, 0.3f, 1f), FolioPalette.Wonder, material);
                    top = 1.98f;
                    break;
                case Costume.Trader:
                    Piece(body, PaperMeshes.Box, new Vector3(0f, -0.08f, -Front(-0.08f, 0.15f)), Vector3.zero, new Vector3(0.82f, 0.85f, 0.32f), leather, material);
                    Piece(body, PaperMeshes.Blot, new Vector3(0f, 0.42f, -Front(-0.08f, 0.15f)), new Vector3(0f, 0f, 90f), new Vector3(0.28f, 1.15f, 0.28f), Color.Lerp(FolioPalette.Mischief, FolioPalette.Paper, 0.35f), material);
                    break;
                case Costume.Goggles:
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 0.95f, 0f), Vector3.zero, new Vector3(0.7f, 0.12f, 0.5f), dim, material);
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 0.66f, 0f), Vector3.zero, new Vector3(0.68f, 0.07f, 0.44f), ink, material);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        Piece(body, PaperMeshes.Blot, new Vector3(0.17f * side, 0.66f, Front(0.66f, 0.01f) * 0.85f), new Vector3(90f, 0f, 0f), new Vector3(0.27f, 0.04f, 0.27f), Color.Lerp(FolioPalette.Glow, Color.white, 0.5f), material);
                        Piece(body, PaperMeshes.Ring, new Vector3(0.17f * side, 0.66f, Front(0.66f, 0.03f) * 0.85f), new Vector3(90f, 0f, 0f), new Vector3(0.32f, 0.04f, 0.32f), ink, material);
                    }
                    top = 1.01f;
                    break;
                case Costume.Bell:
                    Piece(body, PaperMeshes.Box, new Vector3(0.6f, 0.16f, 0.06f), Vector3.zero, new Vector3(0.06f, 0.3f, 0.06f), leather, material);
                    Piece(body, BellMesh, new Vector3(0.6f, -0.2f, 0.06f), Vector3.zero, new Vector3(1f, 1f, 1f), Color.Lerp(FolioPalette.Wonder, ink, 0.25f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(0f, -0.2f, Front(-0.2f, 0.015f)), new Vector3(0f, 0f, 35f), new Vector3(0.12f, 1.25f, 0.03f), Color.Lerp(FolioPalette.Help, FolioPalette.Paper, 0.2f), material);
                    break;
                case Costume.Baker:
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 1.08f, 0f), Vector3.zero, new Vector3(0.5f, 0.36f, 0.38f), Color.Lerp(FolioPalette.Paper, Color.white, 0.6f), material);
                    Piece(body, PaperMeshes.Blot, new Vector3(0f, 1.28f, 0f), Vector3.zero, new Vector3(0.74f, 0.22f, 0.5f), Color.Lerp(FolioPalette.Paper, Color.white, 0.6f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(0f, -0.38f, Front(-0.38f, 0.015f)), Vector3.zero, new Vector3(0.6f, 1f, 0.03f), Color.Lerp(FolioPalette.Paper, Color.white, 0.4f), material);
                    top = 1.39f;
                    break;
                case Costume.Crook:
                    Piece(body, PaperMeshes.Box, new Vector3(-0.5f, 0f, 0.06f), Vector3.zero, new Vector3(0.05f, 2f, 0.05f), leather, material);
                    Piece(body, PaperMeshes.Ring, new Vector3(-0.64f, 1.08f, 0.06f), new Vector3(90f, 0f, 0f), new Vector3(0.32f, 0.05f, 0.32f), leather, material);
                    top = 1.24f;
                    break;
                case Costume.Builder:
                    Piece(body, PaperMeshes.Box, new Vector3(0.12f, 0.36f, -0.02f), new Vector3(0f, 0f, -12f), new Vector3(1.3f, 0.09f, 0.3f), Color.Lerp(FolioPalette.Glow, ink, 0.3f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 0.95f, 0f), Vector3.zero, new Vector3(0.74f, 0.11f, 0.5f), Color.Lerp(FolioPalette.Mischief, ink, 0.3f), material);
                    top = 1.01f;
                    break;
                case Costume.Satchel:
                    Piece(body, PaperMeshes.Box, new Vector3(0f, -0.12f, Front(-0.12f, 0.015f)), new Vector3(0f, 0f, -38f), new Vector3(0.08f, 1.45f, 0.03f), Color.Lerp(ink, dim, 0.3f), material);
                    Piece(body, PaperMeshes.Box, new Vector3(0.52f, -0.55f, 0.07f), Vector3.zero, new Vector3(0.42f, 0.34f, 0.16f), leather, material);
                    break;
                default: // Scarf
                    Piece(body, PaperMeshes.Box, new Vector3(0f, 0.27f, 0f), Vector3.zero, new Vector3(0.62f, 0.12f, 2f * Front(0.27f, 0.04f)), Color.Lerp(FolioPalette.Mischief, FolioPalette.Paper, 0.2f), material);
                    // Its tail hangs down the front from the knot, a little to one side (out sideways it read as a plank
                    // carried across the chest).
                    Piece(body, PaperMeshes.Box, new Vector3(-0.16f, 0.03f, Front(0.03f, 0.02f)), new Vector3(0f, 0f, -8f), new Vector3(0.14f, 0.48f, 0.03f), Color.Lerp(FolioPalette.Mischief, FolioPalette.Paper, 0.2f), material);
                    break;
            }
            return top;
        }

        private static void Piece(Transform body, Mesh mesh, Vector3 pos, Vector3 euler, Vector3 scale, Color colour, Material material, float glow = 0f)
        {
            var go = new GameObject("Costume");
            go.transform.SetParent(body, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, colour);
            if (glow > 0f && material != null && material.HasProperty("_Glow")) _block.SetFloat("_Glow", glow);
            r.SetPropertyBlock(_block);
        }

        /// <summary>A hand bell: a flared trapezoid in figure units.</summary>
        private static Mesh BellMesh => _bell != null ? _bell : (_bell = Named(PaperMeshes.Extrude(new[]
            { new Vector2(-0.2f, -0.15f), new Vector2(0.2f, -0.15f), new Vector2(0.1f, 0.15f), new Vector2(-0.1f, 0.15f) }, 0.22f), "Costume bell"));

        /// <summary>A five-pointed paper star, 1 across.</summary>
        private static Mesh Star => _star != null ? _star : (_star = PaperIcons.Star);

        /// <summary>Where a piece worn at height y sits on the doll's front (or, negated, its back), plus a little standoff.</summary>
        private static float Front(float y, float standoff) => PaperMeshes.DollFront(y) + standoff;

        private static Mesh Named(Mesh m, string name)
        {
            m.name = name;
            return m;
        }
    }
}
