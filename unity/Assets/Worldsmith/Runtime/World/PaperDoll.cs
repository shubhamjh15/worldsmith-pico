using UnityEngine;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// The paper doll every villager is cut from, and the porter and the settlers who cross to an outpost too: a
    /// tunic in the figure's own colour, a round head with two ink eyes, two short arms and two legs with feet, every
    /// piece folded card with real thickness (so the doll reads from the side as well as the front) and rimmed in ink.
    /// Built under a "body" transform in figure units (2 tall, y from -1 at the feet to 1, facing +z), which the owner
    /// scales by its figure size, with 1.4 times the depth (<see cref="Depth"/>). Costume pieces (VillagerCostume) go on
    /// afterwards and are inked by <see cref="InkCostume"/>.
    /// </summary>
    public static class PaperDoll
    {
        /// <summary>The body's depth scale, relative to its width and height.</summary>
        public const float Depth = 1.4f;

        // Where the limbs hang from, in figure units: shoulders at the tunic's sides, hips just above the hem.
        public static readonly Vector3 Shoulder = new Vector3(0.36f, 0.17f, 0f);
        public static readonly Vector3 Hip = new Vector3(0.15f, -0.56f, 0f);
        // Doll proportions: arms that end at the hips, not at the knees, and short legs.
        public const float ArmLength = 0.42f, ArmWidth = 0.13f, HandSize = 0.17f;
        public const float LegLength = 0.38f, LegWidth = 0.17f;
        /// <summary>Width of the ink line round every piece of the doll, in figure units (about 1 mm at arm's length).</summary>
        public const float InkLine = 0.065f;
        /// <summary>The hover outline's shell name (OutlineShell skips pieces with it).</summary>
        public const string OutlineShellName = "Outline shell";

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>The doll's moving parts.</summary>
        public struct Parts
        {
            public Transform Torso, Head, ArmL, ArmR, LegL, LegR;
        }

        /// <summary>
        /// Builds the doll under <paramref name="body"/>: legs, tunic, head with two ink eyes, and arms, each piece with
        /// its ink line.
        /// </summary>
        public static Parts Build(Transform body, Material paper, Color colour, Color skin)
        {
            var sleeve = Color.Lerp(colour, FolioPalette.Ink, 0.18f);
            var hose = Color.Lerp(FolioPalette.InkDim, colour, 0.2f);
            var shoe = Color.Lerp(hose, FolioPalette.Ink, 0.4f);
            var parts = new Parts
            {
                LegL = Limb(body, "Leg L", new Vector3(-Hip.x, Hip.y, Hip.z), LegLength, LegWidth, hose, shoe, paper, foot: true),
                LegR = Limb(body, "Leg R", Hip, LegLength, LegWidth, hose, shoe, paper, foot: true),
            };
            parts.Torso = Piece(body, "Tunic", PaperMeshes.DollBody, Vector3.zero, Vector3.one, colour, paper);
            InkRim(parts.Torso);
            parts.Head = Piece(body, "Head", PaperMeshes.DollHead, Vector3.zero, Vector3.one, skin, paper);
            InkRim(parts.Head);
            // The eyes sit on the face of the round head, a little proud of it.
            for (var side = -1; side <= 1; side += 2)
            {
                var front = PaperMeshes.DollFront(0.66f) * Mathf.Sqrt(Mathf.Max(0f, 1f - 0.11f * 0.11f / (0.32f * 0.32f)));
                Piece(parts.Head, "Eye", PaperMeshes.Box, new Vector3(0.11f * side, 0.66f, front), new Vector3(0.065f, 0.075f, 0.03f), FolioPalette.Ink, paper);
            }
            parts.ArmL = Limb(body, "Arm L", new Vector3(-Shoulder.x, Shoulder.y, Shoulder.z), ArmLength, ArmWidth, sleeve, skin, paper, foot: false);
            parts.ArmR = Limb(body, "Arm R", Shoulder, ArmLength, ArmWidth, sleeve, skin, paper, foot: false);
            return parts;
        }

        /// <summary>A small, steady range of paper skin tones, picked from an id (never random).</summary>
        public static Color SkinFor(string id)
        {
            unchecked
            {
                var h = 2166136261u;
                foreach (var ch in id ?? "") { h ^= ch; h *= 16777619u; }
                var tones = new[] { 0.12f, 0.35f, 0.6f, 0.85f };
                var k = tones[(int)(h % (uint)tones.Length)];
                return Color.Lerp(Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.15f), new Color(0.48f, 0.32f, 0.22f), k);
            }
        }

        /// <summary>
        /// An arm or a leg: a pivot at the shoulder or hip with a strip of folded card hanging from it, as deep as it is
        /// wide, and at its end a round card hand or a little shoe. The strip and its end hang under one child ("Hang"),
        /// so stretching that child stretches the limb.
        /// </summary>
        public static Transform Limb(Transform body, string name, Vector3 pivot, float length, float width, Color colour, Color end,
                                     Material paper, bool foot)
        {
            var root = new GameObject(name).transform;
            root.SetParent(body, false);
            root.localPosition = pivot;
            var hang = new GameObject("Hang").transform;
            hang.SetParent(root, false);
            // As deep as it is wide once the body's depth scale is on: a square of card, never a ribbon.
            var depth = width / Depth;
            var strip = Piece(hang, "Strip", PaperMeshes.Box, new Vector3(0f, -length * 0.5f, 0f), new Vector3(width, length, depth), colour, paper);
            InkRim(strip);
            Transform tip;
            if (foot)
            {
                // A shoe: a short block pointing forward, so the feet read from the side too.
                tip = Piece(hang, "End", PaperMeshes.Box, new Vector3(0f, -length - 0.02f, 0.05f), new Vector3(width * 1.15f, 0.1f, 0.22f), end, paper);
            }
            else
            {
                // A round card hand, its face turned to the front, with some thickness (the blot's thin axis is its y).
                tip = Piece(hang, "End", PaperMeshes.Blot, new Vector3(0f, -length, 0f), new Vector3(HandSize, HandSize * 0.55f / Depth, HandSize), end, paper,
                            Quaternion.Euler(90f, 0f, 0f));
            }
            InkRim(tip);
            return root;
        }

        /// <summary>A tinted piece of the doll on the shared paper material.</summary>
        public static Transform Piece(Transform parent, string name, Mesh mesh, Vector3 pos, Vector3 scale, Color colour, Material paper,
                                      Quaternion? rotation = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = paper;
            Tint(r, colour);
            return go.transform;
        }

        /// <summary>
        /// The ink line round a piece: a copy of its mesh, a line's width larger on every side, that draws only its
        /// back faces (OutlineShell's trick), in ink. Named like a hover shell, so the hover outline skips it.
        /// </summary>
        public static void InkRim(Transform piece)
        {
            var mf = piece != null ? piece.GetComponent<MeshFilter>() : null;
            var material = FolioMaterials.BackFaces;
            if (mf == null || mf.sharedMesh == null || material == null) return;
            var bounds = mf.sharedMesh.bounds;
            var size = Vector3.Scale(bounds.size, piece.localScale);
            var grow = new Vector3(Grow(size.x, bounds.size.x), Grow(size.y, bounds.size.y), Grow(size.z, bounds.size.z));
            var shell = new GameObject(OutlineShellName);
            shell.transform.SetParent(piece, false);
            // Grown about the mesh's own centre, so a piece pivoted off its middle still gets an even line.
            shell.transform.localPosition = bounds.center - Vector3.Scale(bounds.center, grow);
            shell.transform.localScale = grow;
            shell.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = shell.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Tint(r, FolioPalette.Ink);
        }

        /// <summary>
        /// Inks the costume too: hats, aprons, packs and baskets get the same line; thin rods and threads do not (an
        /// ink line round a fishing rod would turn it into a black bar across the village).
        /// </summary>
        public static void InkCostume(Transform body)
        {
            if (body == null) return;
            for (var i = 0; i < body.childCount; i++)
            {
                var c = body.GetChild(i);
                if (c.name != "Costume") continue;
                var mf = c.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var size = Vector3.Scale(mf.sharedMesh.bounds.size, c.localScale);
                if (Mathf.Min(size.x, size.y) < 0.12f) continue;
                InkRim(c);
            }
        }

        /// <summary>
        /// Swings the arms and legs with the walk (<paramref name="phase"/> in radians, <paramref name="stride"/> 0 to 1),
        /// opposite to each other. An arm passed as null (one holding something) is left alone.
        /// </summary>
        public static void Walk(Transform armL, Transform armR, Transform legL, Transform legR, float phase, float stride)
        {
            var swing = Mathf.Sin(phase) * stride;
            if (armL != null) armL.localRotation = Quaternion.Euler(swing * ArmSwing, 0f, -ArmSpread);
            if (armR != null) armR.localRotation = Quaternion.Euler(-swing * ArmSwing, 0f, ArmSpread);
            if (legL != null) legL.localRotation = Quaternion.Euler(-swing * LegSwing, 0f, 0f);
            if (legR != null) legR.localRotation = Quaternion.Euler(swing * LegSwing, 0f, 0f);
        }

        /// <summary>How wide the arms hang from the body at rest, and how far arms and legs swing with each step (degrees).</summary>
        public const float ArmSpread = 9f, ArmSwing = 22f, LegSwing = 24f;

        /// <summary>The scale that grows a side of <paramref name="size"/> (figure units) by an ink line at each end.</summary>
        private static float Grow(float size, float meshSize) =>
            size > 1e-4f && meshSize > 1e-6f ? 1f + 2f * InkLine / size : 1f;

        private static void Tint(Renderer r, Color colour)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(_block);
        }
    }
}
