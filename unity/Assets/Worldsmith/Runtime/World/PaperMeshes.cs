using System.Collections.Generic;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// Procedural paper shapes: flat polygons extruded to card thickness, with split vertices so
    /// every fold is crisp under the two-band paper light. Built once and shared.
    /// </summary>
    public static class PaperMeshes
    {
        private static Mesh _figure, _roof;

        /// <summary>
        /// A stand-up paper cut-out person, 2 units tall (y from -1 to 1), centred, facing +z:
        /// a trapezoid body with little shoulders and a round head, the shape every villager shares.
        /// </summary>
        public static Mesh Figure
        {
            get
            {
                if (_figure != null) return _figure;
                var body = Extrude(new[]
                {
                    new Vector2(-0.45f, -1f), new Vector2(0.45f, -1f), new Vector2(0.34f, 0.18f),
                    new Vector2(0.18f, 0.28f), new Vector2(-0.18f, 0.28f), new Vector2(-0.34f, 0.18f),
                }, 0.1f);
                var head = Extrude(Circle(new Vector2(0f, 0.63f), 0.34f, 14), 0.1f);
                _figure = Combine("Paper figure", body, head);
                return _figure;
            }
        }

        /// <summary>A folded gable roof, 1 unit wide (x), 1 deep (z), 0.6 tall (y), resting on y = 0.</summary>
        public static Mesh GableRoof
        {
            get
            {
                if (_roof != null) return _roof;
                _roof = Extrude(new[] { new Vector2(-0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0.6f) }, 1f);
                _roof.name = "Paper gable roof";
                return _roof;
            }
        }

        /// <summary>
        /// Extrudes a convex polygon (XY, counter-clockwise) along z, centred on z = 0.
        /// Faces are flat-shaded (vertices split per face) so edges read as folds.
        /// </summary>
        public static Mesh Extrude(IList<Vector2> poly, float depth)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            float hz = depth * 0.5f;
            int count = poly.Count;

            // Front (+z) and back (-z) caps as triangle fans.
            for (var side = 0; side < 2; side++)
            {
                var z = side == 0 ? hz : -hz;
                var normal = side == 0 ? Vector3.forward : Vector3.back;
                var start = v.Count;
                for (var i = 0; i < count; i++) { v.Add(new Vector3(poly[i].x, poly[i].y, z)); n.Add(normal); }
                for (var i = 1; i < count - 1; i++)
                {
                    // Unity front faces are clockwise as seen by the viewer. A counter-clockwise polygon
                    // seen from +z is mirrored, so it already appears clockwise: keep its order there.
                    if (side == 0) { t.Add(start); t.Add(start + i); t.Add(start + i + 1); }
                    else { t.Add(start); t.Add(start + i + 1); t.Add(start + i); }
                }
            }

            // Edge faces, one quad per polygon edge.
            for (var i = 0; i < count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % count];
                var edge = b - a;
                var normal = new Vector3(edge.y, -edge.x, 0f).normalized;
                var start = v.Count;
                v.Add(new Vector3(a.x, a.y, hz)); v.Add(new Vector3(b.x, b.y, hz));
                v.Add(new Vector3(b.x, b.y, -hz)); v.Add(new Vector3(a.x, a.y, -hz));
                for (var k = 0; k < 4; k++) n.Add(normal);
                t.Add(start); t.Add(start + 2); t.Add(start + 1);
                t.Add(start); t.Add(start + 3); t.Add(start + 2);
            }

            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector2[] Circle(Vector2 centre, float r, int segments)
        {
            var pts = new Vector2[segments];
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                pts[i] = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }
            return pts;
        }

        private static Mesh Combine(string name, params Mesh[] parts)
        {
            var combine = new CombineInstance[parts.Length];
            for (var i = 0; i < parts.Length; i++) combine[i] = new CombineInstance { mesh = parts[i], transform = Matrix4x4.identity };
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(combine, true, true);
            mesh.RecalculateBounds();
            foreach (var p in parts) Object.Destroy(p);
            return mesh;
        }
    }
}
