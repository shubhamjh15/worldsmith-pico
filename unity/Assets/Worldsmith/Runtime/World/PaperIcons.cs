using UnityEngine;
using Worldsmith.Core.Interaction;

namespace Worldsmith.World
{
    /// <summary>
    /// Small cut-paper icons, about 1 unit across in XY, centred, extruded 0.2 along z: a hand for help, a
    /// spark for mischief and a star for wonder, so a whisper card's intent never rests on its colour alone.
    /// Each is a few convex pieces combined into one mesh, built once and shared.
    /// </summary>
    public static class PaperIcons
    {
        private const float Depth = 0.2f;
        private static Mesh _star, _spark, _hand;

        /// <summary>The icon for a whisper intent.</summary>
        public static Mesh For(WhisperIntent intent) =>
            intent == WhisperIntent.Help ? Hand : intent == WhisperIntent.Mischief ? Spark : Star;

        /// <summary>A five-pointed star: a pentagon with a triangle on each side.</summary>
        public static Mesh Star
        {
            get
            {
                if (_star != null) return _star;
                const float outer = 0.5f, inner = 0.2f;
                var parts = new Mesh[6];
                var pentagon = new Vector2[5];
                for (var i = 0; i < 5; i++) pentagon[i] = Polar(inner, 90f + 72f * i);
                parts[0] = PaperMeshes.Extrude(pentagon, Depth);
                for (var i = 0; i < 5; i++)
                    parts[i + 1] = PaperMeshes.Extrude(Ccw(pentagon[i], Polar(outer, 90f + 72f * i + 36f), pentagon[(i + 1) % 5]), Depth);
                _star = Combine("Icon star", parts);
                return _star;
            }
        }

        /// <summary>A zigzag spark: two slanted strokes meeting at a step, like a cut-paper lightning bolt.</summary>
        public static Mesh Spark
        {
            get
            {
                if (_spark != null) return _spark;
                var upper = PaperMeshes.Extrude(new[]
                    { new Vector2(-0.05f, -0.02f), new Vector2(0.17f, -0.02f), new Vector2(0.3f, 0.5f), new Vector2(0.06f, 0.5f) }, Depth);
                var lower = PaperMeshes.Extrude(new[]
                    { new Vector2(-0.3f, -0.5f), new Vector2(0.05f, 0.06f), new Vector2(-0.17f, 0.06f), new Vector2(-0.24f, -0.06f) }, Depth);
                var step = PaperMeshes.Extrude(new[]
                    { new Vector2(-0.24f, -0.06f), new Vector2(0.17f, -0.06f), new Vector2(0.17f, 0.06f), new Vector2(-0.24f, 0.06f) }, Depth);
                _spark = Combine("Icon spark", upper, lower, step);
                return _spark;
            }
        }

        /// <summary>An open hand: a palm, four fingers and a thumb held out to the side.</summary>
        public static Mesh Hand
        {
            get
            {
                if (_hand != null) return _hand;
                var parts = new Mesh[6];
                parts[0] = Rect(-0.24f, -0.5f, 0.24f, 0.02f);
                var tops = new[] { 0.36f, 0.5f, 0.46f, 0.3f };
                for (var i = 0; i < 4; i++)
                {
                    var x = -0.24f + i * 0.125f;
                    parts[i + 1] = Rect(x + 0.01f, 0f, x + 0.105f, tops[i]);
                }
                parts[5] = PaperMeshes.Extrude(new[]
                    { new Vector2(-0.24f, -0.3f), new Vector2(-0.2f, -0.12f), new Vector2(-0.44f, 0.08f), new Vector2(-0.5f, -0.02f) }, Depth);
                _hand = Combine("Icon hand", parts);
                return _hand;
            }
        }

        private static Mesh Rect(float x0, float y0, float x1, float y1) =>
            PaperMeshes.Extrude(new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) }, Depth);

        private static Vector2 Polar(float r, float degrees)
        {
            var a = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        /// <summary>Three points in counter-clockwise order, as Extrude wants them.</summary>
        private static Vector2[] Ccw(Vector2 a, Vector2 b, Vector2 c)
        {
            var cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            return cross >= 0f ? new[] { a, b, c } : new[] { a, c, b };
        }

        private static Mesh Combine(string name, params Mesh[] parts)
        {
            var combine = new CombineInstance[parts.Length];
            for (var i = 0; i < parts.Length; i++) combine[i] = new CombineInstance { mesh = parts[i], transform = Matrix4x4.identity };
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(combine, true, true);
            mesh.RecalculateBounds();
            for (var i = 0; i < parts.Length; i++) Object.Destroy(parts[i]);
            return mesh;
        }
    }
}
