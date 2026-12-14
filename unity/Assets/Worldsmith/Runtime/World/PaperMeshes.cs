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

        private static Mesh _pine, _stone, _plinth;
        private static readonly Dictionary<int, Mesh> _contours = new Dictionary<int, Mesh>();

        /// <summary>
        /// A layer of the island as a cut sheet of paper: a rounded square (a superellipse, so the corner
        /// cells of the village grid still sit on land) with a hand-cut wobble along its coast.
        /// Unit footprint (x and z from about -0.53 to 0.53) and unit height (y from -0.5 to 0.5), so it
        /// scales exactly like the cube it replaces. The same key always returns the same coastline.
        /// </summary>
        public static Mesh Contour(int key, float wobble)
        {
            if (_contours.TryGetValue(key, out var cached) && cached != null) return cached;
            const int segments = 72;
            const float half = 0.53f, power = 6f;
            var rng = new System.Random(key);
            // A few low-frequency waves read as scissors, not noise.
            float p1 = (float)rng.NextDouble() * 6.283f, p2 = (float)rng.NextDouble() * 6.283f, p3 = (float)rng.NextDouble() * 6.283f;
            var ring = new Vector2[segments];
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                // Radius of the superellipse |x|^p + |z|^p = half^p along this direction.
                var r = half / Mathf.Pow(Mathf.Pow(Mathf.Abs(c), power) + Mathf.Pow(Mathf.Abs(sn), power), 1f / power);
                r *= 1f + wobble * (0.55f * Mathf.Sin(3f * a + p1) + 0.3f * Mathf.Sin(5f * a + p2) + 0.15f * Mathf.Sin(9f * a + p3));
                ring[i] = new Vector2(c * r, sn * r);
            }
            var mesh = Slab(ring, -0.5f, 0.5f);
            mesh.name = "Paper contour " + key;
            _contours[key] = mesh;
            return mesh;
        }

        /// <summary>A low hexagonal paper disc, 1 unit across and 1 unit tall, resting on y = 0: stepping stones and rocks.</summary>
        public static Mesh Stone
        {
            get
            {
                if (_stone != null) return _stone;
                _stone = Slab(Circle(Vector2.zero, 0.5f, 6), 0f, 1f);
                _stone.name = "Paper stone";
                return _stone;
            }
        }

        /// <summary>
        /// A folded paper pine, about 1 unit tall and 0.7 across, resting on y = 0: a short trunk and three
        /// stacked hexagonal cones, each a little narrower, every face flat so it reads as folded card.
        /// </summary>
        public static Mesh Pine
        {
            get
            {
                if (_pine != null) return _pine;
                var trunk = Slab(Circle(Vector2.zero, 0.07f, 6), 0f, 0.22f);
                var low = Cone(6, 0.36f, 0.16f, 0.62f, 0f);
                var mid = Cone(6, 0.28f, 0.4f, 0.84f, 30f);
                var top = Cone(6, 0.19f, 0.62f, 1.02f, 0f);
                _pine = Combine("Paper pine", trunk, low, mid, top);
                return _pine;
            }
        }

        /// <summary>
        /// A rounded slab of a few sheets to stand the island on, so it reads as one object on any table.
        /// Unit footprint like Contour, unit height, resting on y = 0.
        /// </summary>
        public static Mesh Plinth
        {
            get
            {
                if (_plinth != null) return _plinth;
                _plinth = Contour(0x504c4e, 0.01f);
                return _plinth;
            }
        }

        private static Mesh _box, _blot, _inkPot, _feather;

        /// <summary>
        /// A unit cube centred on the origin (x, y and z from -0.5 to 0.5), flat-shaded, with no collider:
        /// the shared stand-in for CreatePrimitive(Cube) wherever a piece only needs to be drawn.
        /// </summary>
        public static Mesh Box
        {
            get
            {
                if (_box != null) return _box;
                _box = Slab(new[] { new Vector2(-0.5f, -0.5f), new Vector2(0.5f, -0.5f), new Vector2(0.5f, 0.5f), new Vector2(-0.5f, 0.5f) }, -0.5f, 0.5f);
                _box.name = "Paper box";
                return _box;
            }
        }

        /// <summary>
        /// A round ink blot with a soft hand-made wobble: unit diameter (about -0.5 to 0.5 in x and z) and
        /// unit height (y from -0.5 to 0.5), so it scales like a flattened cylinder.
        /// </summary>
        public static Mesh Blot
        {
            get
            {
                if (_blot != null) return _blot;
                const int segments = 40;
                var ring = new Vector2[segments];
                for (var i = 0; i < segments; i++)
                {
                    var a = i * Mathf.PI * 2f / segments;
                    var r = 0.5f * (1f + 0.035f * Mathf.Sin(3f * a + 0.7f) + 0.025f * Mathf.Sin(7f * a + 2.1f) + 0.015f * Mathf.Sin(11f * a));
                    ring[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                }
                _blot = Slab(ring, -0.5f, 0.5f);
                _blot.name = "Ink blot";
                return _blot;
            }
        }

        /// <summary>
        /// A low, faceted ink pot: an eight-sided body, a narrow neck and a lip. 1 unit across and 0.8 tall,
        /// resting on y = 0, every face flat so it reads as folded card.
        /// </summary>
        public static Mesh InkPot
        {
            get
            {
                if (_inkPot != null) return _inkPot;
                var body = Slab(Circle(Vector2.zero, 0.5f, 8), 0f, 0.5f);
                var shoulder = Slab(Circle(Vector2.zero, 0.42f, 8), 0.5f, 0.58f);
                var neck = Slab(Circle(Vector2.zero, 0.26f, 8), 0.58f, 0.72f);
                var lip = Slab(Circle(Vector2.zero, 0.33f, 8), 0.72f, 0.8f);
                _inkPot = Combine("Paper ink pot", body, shoulder, neck, lip);
                return _inkPot;
            }
        }

        /// <summary>
        /// The vane of a quill feather cut from card: a slim leaf 1 unit long (y from 0.15 to 1) and about
        /// 0.16 wide, thin in z. The shaft runs along y from 0; build it separately (e.g. a scaled Box).
        /// </summary>
        public static Mesh Feather
        {
            get
            {
                if (_feather != null) return _feather;
                _feather = Extrude(new[]
                {
                    new Vector2(0f, 0.15f), new Vector2(0.06f, 0.25f), new Vector2(0.09f, 0.45f), new Vector2(0.085f, 0.7f),
                    new Vector2(0.05f, 0.9f), new Vector2(0f, 1f), new Vector2(-0.045f, 0.88f), new Vector2(-0.07f, 0.65f),
                    new Vector2(-0.065f, 0.4f), new Vector2(-0.04f, 0.22f),
                }, 0.012f);
                _feather.name = "Paper feather";
                return _feather;
            }
        }

        /// <summary>
        /// A prism from a star-shaped ring (XZ) between two heights. Caps fan from the ring's centre, so the
        /// ring may be concave as long as every point can see the centre; side faces are split per edge.
        /// </summary>
        public static Mesh Slab(IList<Vector2> ring, float y0, float y1)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            int count = ring.Count;
            var centre = Vector2.zero;
            for (var i = 0; i < count; i++) centre += ring[i];
            centre /= count;

            for (var side = 0; side < 2; side++)
            {
                var y = side == 0 ? y1 : y0;
                var normal = side == 0 ? Vector3.up : Vector3.down;
                var start = v.Count;
                v.Add(new Vector3(centre.x, y, centre.y)); n.Add(normal);
                for (var i = 0; i < count; i++) { v.Add(new Vector3(ring[i].x, y, ring[i].y)); n.Add(normal); }
                for (var i = 0; i < count; i++)
                {
                    int a = start + 1 + i, b = start + 1 + (i + 1) % count;
                    // The ring runs counter-clockwise seen from above (+y); Unity wants clockwise front faces.
                    if (side == 0) { t.Add(start); t.Add(b); t.Add(a); }
                    else { t.Add(start); t.Add(a); t.Add(b); }
                }
            }

            for (var i = 0; i < count; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % count];
                var edge = b - a;
                var normal = new Vector3(edge.y, 0f, -edge.x).normalized;
                var start = v.Count;
                v.Add(new Vector3(a.x, y1, a.y)); v.Add(new Vector3(b.x, y1, b.y));
                v.Add(new Vector3(b.x, y0, b.y)); v.Add(new Vector3(a.x, y0, a.y));
                for (var k = 0; k < 4; k++) n.Add(normal);
                t.Add(start); t.Add(start + 1); t.Add(start + 2);
                t.Add(start); t.Add(start + 2); t.Add(start + 3);
            }

            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A flat-shaded cone: a ring of the given radius at y0 rising to a point at y1, with a base.</summary>
        private static Mesh Cone(int sides, float radius, float y0, float y1, float twistDegrees)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            var twist = twistDegrees * Mathf.Deg2Rad;
            var apex = new Vector3(0f, y1, 0f);
            for (var i = 0; i < sides; i++)
            {
                float a0 = twist + i * Mathf.PI * 2f / sides, a1 = twist + (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0) * radius, y0, Mathf.Sin(a0) * radius);
                var p1 = new Vector3(Mathf.Cos(a1) * radius, y0, Mathf.Sin(a1) * radius);
                var normal = Vector3.Cross(apex - p0, p1 - p0).normalized;
                if (Vector3.Dot(normal, (p0 + p1) * 0.5f) < 0f) normal = -normal;
                var start = v.Count;
                v.Add(p0); v.Add(apex); v.Add(p1);
                for (var k = 0; k < 3; k++) n.Add(normal);
                // Wind so the face points outwards (clockwise seen from outside).
                if (Vector3.Dot(Vector3.Cross(apex - p0, p1 - p0), normal) > 0f) { t.Add(start); t.Add(start + 1); t.Add(start + 2); }
                else { t.Add(start); t.Add(start + 2); t.Add(start + 1); }
                // Base triangle, facing down.
                var b = v.Count;
                v.Add(new Vector3(0f, y0, 0f)); v.Add(p0); v.Add(p1);
                for (var k = 0; k < 3; k++) n.Add(Vector3.down);
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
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
