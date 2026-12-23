using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Design;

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

        private static Mesh _dollBody, _dollHead, _dollCap, _dollTallCap;

        // The doll's tunic as rows up its height (figure units): y, half width, half depth. The depth is about two
        // fifths of the width here, and the body's 1.4 depth scale makes it 55 to 60% of the width as seen, so the
        // tunic reads as a folded card prism from any side, not a sheet.
        private static readonly float[] TunicY = { -0.62f, 0.2f, 0.31f };
        private static readonly float[] TunicW = { 0.42f, 0.3f, 0.12f };
        private static readonly float[] TunicD = { 0.17f, 0.13f, 0.07f };
        // The head: a faceted ball, round across, a little shallower front to back (figure units, before the depth scale).
        private const float HeadY = 0.63f, HeadR = 0.32f, HeadDepth = 0.2f;

        /// <summary>
        /// A paper doll's tunic, in the same figure units as <see cref="Figure"/> (2 tall, y from -1 to 1, facing +z):
        /// a flared hem at y = -0.62, sloping shoulders at 0.2 and a short neck up to 0.31. Its cross-section is a
        /// rounded, faceted card prism (each facet flat, so it reads as folded card), so the doll has body seen from the
        /// side as well as the front. Legs, arms and the head are separate pieces (see <see cref="DollHead"/>), so they
        /// can move and be outlined on their own.
        /// </summary>
        public static Mesh DollBody
        {
            get
            {
                if (_dollBody != null) return _dollBody;
                _dollBody = Loft(TunicY, TunicW, TunicD, 12, 3f);
                _dollBody.name = "Paper doll body";
                return _dollBody;
            }
        }

        /// <summary>
        /// A paper doll's head: a faceted ball of radius 0.32 centred at y = 0.63, 0.2 deep front to back (in figure
        /// units), so it is a round head from the side as well as the front.
        /// </summary>
        public static Mesh DollHead
        {
            get
            {
                if (_dollHead != null) return _dollHead;
                _dollHead = Ball(new Vector3(0f, HeadY, 0f), new Vector3(HeadR, HeadR, HeadDepth), 12, 7);
                _dollHead.name = "Paper doll head";
                return _dollHead;
            }
        }

        /// <summary>
        /// How far the front of the doll (tunic or head) stands out at height y, in figure units before the body's depth
        /// scale: where an apron, a sash or a pair of goggles goes so it lies on the doll rather than inside it.
        /// </summary>
        public static float DollFront(float y)
        {
            if (y >= TunicY[TunicY.Length - 1])
            {
                var k = (y - HeadY) / HeadR;
                return k >= 1f ? 0f : HeadDepth * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k));
            }
            if (y <= TunicY[0]) return TunicD[0];
            for (var i = 1; i < TunicY.Length; i++)
                if (y <= TunicY[i]) return Mathf.Lerp(TunicD[i - 1], TunicD[i], (y - TunicY[i - 1]) / (TunicY[i] - TunicY[i - 1]));
            return TunicD[TunicD.Length - 1];
        }

        /// <summary>
        /// A peaked cap for a doll: a faceted cone, 1 wide at its base, 0.55 tall and 0.4 deep, resting on y = 0, so it
        /// sits on the round head as a hat from every side.
        /// </summary>
        public static Mesh DollCap
        {
            get
            {
                if (_dollCap != null) return _dollCap;
                _dollCap = Loft(new[] { 0f, 0.55f }, new[] { 0.5f, 0.02f }, new[] { 0.2f, 0.01f }, 10, 2.2f);
                _dollCap.name = "Paper doll cap";
                return _dollCap;
            }
        }

        /// <summary>A paper umbrella's canopy: eight flat panels rising to a point, 2 wide and 1 tall, its rim at y 0.</summary>
        public static Mesh Umbrella
        {
            get
            {
                if (_umbrella != null) return _umbrella;
                _umbrella = Loft(new[] { 0f, 0.12f, 1f }, new[] { 1f, 0.92f, 0.03f }, new[] { 1f, 0.92f, 0.03f }, 8, 2f);
                _umbrella.name = "Paper umbrella";
                return _umbrella;
            }
        }

        private static Mesh _umbrella;

        /// <summary>A tall pointed hat for a doll: 1 wide at its base, 1.15 tall and 0.4 deep, its tip leaning a little.</summary>
        public static Mesh DollTallCap
        {
            get
            {
                if (_dollTallCap != null) return _dollTallCap;
                _dollTallCap = Loft(new[] { 0f, 1.15f }, new[] { 0.5f, 0.02f }, new[] { 0.2f, 0.01f }, 10, 2.2f, new Vector2(0.08f, 0f));
                _dollTallCap.name = "Paper doll tall hat";
                return _dollTallCap;
            }
        }

        /// <summary>
        /// A faceted prism lofted up y through rows of rounded cross-sections: at ys[i], a superellipse (power
        /// <paramref name="power"/>, 2 is an ellipse, higher is squarer) of half width ws[i] (x) and half depth ds[i]
        /// (z), with <paramref name="segments"/> facets round. Every facet is flat (split vertices), so it reads as
        /// folded card; the top and bottom are capped. <paramref name="lean"/> shifts the last row (x, z), for a tip that leans.
        /// </summary>
        public static Mesh Loft(IList<float> ys, IList<float> ws, IList<float> ds, int segments, float power, Vector2 lean = default)
        {
            var rows = ys.Count;
            var ring = new Vector3[rows, segments];
            for (var r = 0; r < rows; r++)
            {
                var shift = r == rows - 1 ? lean : Vector2.zero;
                for (var i = 0; i < segments; i++)
                {
                    var a = i * Mathf.PI * 2f / segments;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    var x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / power) * ws[r];
                    var z = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 2f / power) * ds[r];
                    ring[r, i] = new Vector3(x + shift.x, ys[r], z + shift.y);
                }
            }
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            var centre = Vector3.zero;
            for (var r = 0; r < rows; r++) for (var i = 0; i < segments; i++) centre += ring[r, i];
            centre /= rows * segments;
            for (var r = 0; r + 1 < rows; r++)
                for (var i = 0; i < segments; i++)
                {
                    var j = (i + 1) % segments;
                    Tri(v, n, t, ring[r, i], ring[r, j], ring[r + 1, j], centre);
                    Tri(v, n, t, ring[r, i], ring[r + 1, j], ring[r + 1, i], centre);
                }
            // Caps, fanned from each end row's middle.
            for (var e = 0; e < 2; e++)
            {
                var r = e == 0 ? 0 : rows - 1;
                var mid = Vector3.zero;
                for (var i = 0; i < segments; i++) mid += ring[r, i];
                mid /= segments;
                for (var i = 0; i < segments; i++) Tri(v, n, t, mid, ring[r, i], ring[r, (i + 1) % segments], centre);
            }
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A faceted ellipsoid of the given radii about a centre: <paramref name="around"/> facets round, <paramref name="up"/> bands from pole to pole.</summary>
        public static Mesh Ball(Vector3 centre, Vector3 radii, int around, int up)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            Vector3 P(int band, int i)
            {
                var lat = Mathf.PI * band / up - Mathf.PI * 0.5f;
                var lon = Mathf.PI * 2f * i / around;
                var c = Mathf.Cos(lat);
                return centre + new Vector3(Mathf.Cos(lon) * c * radii.x, Mathf.Sin(lat) * radii.y, Mathf.Sin(lon) * c * radii.z);
            }
            for (var b = 0; b < up; b++)
                for (var i = 0; i < around; i++)
                {
                    var j = (i + 1) % around;
                    if (b > 0) Tri(v, n, t, P(b, i), P(b, j), P(b + 1, j), centre);
                    if (b < up - 1 || b == 0) Tri(v, n, t, P(b, i), P(b + 1, j), P(b + 1, i), centre);
                }
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>One flat triangle, wound so its front faces away from <paramref name="inside"/>; skipped when it has no area.</summary>
        private static void Tri(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-12f) return;
            normal.Normalize();
            if (Vector3.Dot(normal, (a + b + c) / 3f - inside) < 0f) { normal = -normal; var tmp = b; b = c; c = tmp; }
            var s = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(normal); n.Add(normal); n.Add(normal);
            // Unity's front faces are clockwise seen from the front: Cross(b - a, c - a) points out of the front.
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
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

        private static Mesh _pine, _stone, _plinth, _ring;
        private static readonly Dictionary<int, Mesh> _contours = new Dictionary<int, Mesh>();
        private static readonly Dictionary<int, float[]> _rings = new Dictionary<int, float[]>();
        private static readonly Dictionary<string, Mesh> _outlines = new Dictionary<string, Mesh>();
        // Each world cuts a few coastlines; past this many cached meshes the cache starts over, so a long
        // session of new worlds never piles meshes up. IslandBuilder.Clear also empties it.
        private const int MaxCachedContours = 48;

        /// <summary>
        /// A layer of the island as a cut sheet of paper: the raw coastline of IslandShape.RawCoast(key, wobble), a
        /// soft superellipse with hand-cut waves, two bays and a headland. Unit footprint (the village grid spans
        /// -0.5..0.5 in x and z) and unit height (y from -0.5 to 0.5). The same key always returns the same coast,
        /// and once a world has cut its own coast for a key (Contour(key, radii)) that is the one returned.
        /// Cached until ClearContours: a mesh from here may be destroyed when the island is cleared, so
        /// callers that keep one should check it for null and ask again.
        /// </summary>
        public static Mesh Contour(int key, float wobble)
        {
            if (_contours.TryGetValue(key, out var cached) && cached != null) return cached;
            return Contour(key, IslandShape.RawCoast(key, wobble));
        }

        /// <summary>
        /// The sheet for a coastline given as IslandShape radii (one per angle), cached under <paramref name="key"/>
        /// so the ink on the page and the island share one coast. Replaces whatever the key held.
        /// </summary>
        public static Mesh Contour(int key, float[] radii)
        {
            if (_contours.TryGetValue(key, out var old) && old != null) Object.Destroy(old);
            if (_contours.Count >= MaxCachedContours) ClearContours();
            var mesh = Slab(Polar(radii, 0f, 0f, 1f), -0.5f, 0.5f, Vector2.zero);
            mesh.name = "Paper contour " + key;
            _contours[key] = mesh;
            _rings[key] = radii;
            return mesh;
        }

        /// <summary>
        /// The coastline of Contour(key, ...) as a flat band of ink: the area between the coast and the
        /// same coast scaled by <paramref name="inner"/> (0..1) about its centre. Same unit footprint and
        /// height as Contour, so the two line up at the same scale. Cached and cleared with the contours.
        /// </summary>
        public static Mesh ContourOutline(int key, float wobble, float inner)
        {
            inner = Mathf.Clamp(inner, 0f, 0.995f);
            var id = key + ":" + Mathf.RoundToInt(wobble * 10000f) + ":" + Mathf.RoundToInt(inner * 10000f);
            if (_outlines.TryGetValue(id, out var cached) && cached != null) return cached;
            if (_outlines.Count >= MaxCachedContours) ClearContours();
            if (!_rings.TryGetValue(key, out var radii) || radii == null) radii = IslandShape.RawCoast(key, wobble);
            var mesh = Annulus(Polar(radii, 0f, 0f, 1f), inner, -0.5f, 0.5f, Vector2.zero);
            mesh.name = "Paper coast outline " + key;
            _outlines[id] = mesh;
            return mesh;
        }

        /// <summary>Destroys every cached coastline (Contour and ContourOutline). Called when the island is cleared.</summary>
        public static void ClearContours()
        {
            foreach (var m in _contours.Values) if (m != null) Object.Destroy(m);
            foreach (var m in _outlines.Values) if (m != null) Object.Destroy(m);
            _contours.Clear();
            _outlines.Clear();
            _rings.Clear();
        }

        /// <summary>
        /// Empties the coastline cache as ClearContours does, but destroys nothing: the meshes are handed to the caller, who
        /// owns them from here and destroys them. For a world lifted off the page whole (IslandBuilder.LiftOff), whose sheets
        /// and inked outline must outlive the cleared page until the leaf carrying them has turned.
        /// </summary>
        public static List<Mesh> TakeContours()
        {
            var taken = new List<Mesh>();
            foreach (var m in _contours.Values) if (m != null) taken.Add(m);
            foreach (var m in _outlines.Values) if (m != null && !taken.Contains(m)) taken.Add(m);
            _contours.Clear();
            _outlines.Clear();
            _rings.Clear();
            return taken;
        }

        /// <summary>
        /// An uncached sheet cut along a polar coastline (IslandShape radii, scaled by <paramref name="scale"/>, centred
        /// on x, z), between two heights. The caller owns the mesh and destroys it.
        /// </summary>
        public static Mesh Sheet(float[] radii, float x, float z, float scale, float y0, float y1)
        {
            var mesh = Slab(Polar(radii, x, z, scale), y0, y1, new Vector2(x, z));
            mesh.name = "Paper sheet";
            return mesh;
        }

        /// <summary>An uncached flat band along a polar coastline, from the coast to <paramref name="inner"/> of it. The caller owns the mesh.</summary>
        public static Mesh SheetOutline(float[] radii, float inner, float y0, float y1)
        {
            var mesh = Annulus(Polar(radii, 0f, 0f, 1f), Mathf.Clamp(inner, 0f, 0.995f), y0, y1, Vector2.zero);
            mesh.name = "Paper sheet outline";
            return mesh;
        }

        /// <summary>
        /// A thin flat ring, 1 unit across (outer radius 0.5, inner radius 0.36) and 1 unit tall (y from
        /// -0.5 to 0.5): an ink circle drawn on whatever it lies on, e.g. the pointer reticle.
        /// </summary>
        public static Mesh Ring
        {
            get
            {
                if (_ring != null) return _ring;
                _ring = Annulus(Circle(Vector2.zero, 0.5f, 32), 0.72f, -0.5f, 0.5f);
                _ring.name = "Ink ring";
                return _ring;
            }
        }

        /// <summary>Points of a polar coastline (radii at evenly spaced angles from +x toward +z), counter-clockwise from above.</summary>
        private static Vector2[] Polar(float[] radii, float x, float z, float scale)
        {
            var n = radii.Length;
            var ring = new Vector2[n];
            for (var i = 0; i < n; i++)
            {
                var a = i * Mathf.PI * 2f / n;
                ring[i] = new Vector2(x + Mathf.Cos(a) * radii[i] * scale, z + Mathf.Sin(a) * radii[i] * scale);
            }
            return ring;
        }

        /// <summary>The old rounded-square ring, kept only for the plinth's soft slab.</summary>
        private static Vector2[] Coast(int key, float wobble)
        {
            const int segments = 72;
            const float half = 0.53f, power = 6f;
            var rng = new System.Random(key);
            float p1 = (float)rng.NextDouble() * 6.283f, p2 = (float)rng.NextDouble() * 6.283f, p3 = (float)rng.NextDouble() * 6.283f;
            var ring = new Vector2[segments];
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                var r = half / Mathf.Pow(Mathf.Pow(Mathf.Abs(c), power) + Mathf.Pow(Mathf.Abs(sn), power), 1f / power);
                r *= 1f + wobble * (0.55f * Mathf.Sin(3f * a + p1) + 0.3f * Mathf.Sin(5f * a + p2) + 0.15f * Mathf.Sin(9f * a + p3));
                ring[i] = new Vector2(c * r, sn * r);
            }
            return ring;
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
                // Built outside the contour cache, so clearing the island's coastlines never takes it.
                _plinth = Slab(Coast(0x504c4e, 0.01f), -0.5f, 0.5f);
                _plinth.name = "Paper plinth";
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

        private static Mesh _boat, _confetti, _spire, _cactus;

        /// <summary>
        /// A folded paper boat, 1 unit long (x from -0.5 to 0.5), 0.34 across and about 0.9 tall with its sail,
        /// resting its keel on y = 0: a trapezoid hull, a thin mast and a triangular sail.
        /// </summary>
        public static Mesh Boat
        {
            get
            {
                if (_boat != null) return _boat;
                var hull = Extrude(new[] { new Vector2(-0.32f, 0f), new Vector2(0.32f, 0f), new Vector2(0.5f, 0.22f), new Vector2(-0.5f, 0.22f) }, 0.34f);
                var sail = Extrude(new[] { new Vector2(-0.04f, 0.24f), new Vector2(0.3f, 0.24f), new Vector2(-0.04f, 0.88f) }, 0.02f);
                var mast = Slab(Circle(new Vector2(-0.06f, 0f), 0.022f, 4), 0.2f, 0.9f);
                _boat = Combine("Paper boat", hull, sail, mast);
                return _boat;
            }
        }

        /// <summary>A scrap of cut paper: a thin triangle about 1 unit across, centred. Confetti and ash.</summary>
        public static Mesh Confetti
        {
            get
            {
                if (_confetti != null) return _confetti;
                _confetti = Extrude(new[] { new Vector2(0f, 0.5f), new Vector2(-0.43f, -0.25f), new Vector2(0.43f, -0.25f) }, 0.06f);
                _confetti.name = "Paper scrap";
                return _confetti;
            }
        }

        /// <summary>
        /// A crystal spire folded from card: a six-sided prism 1 unit across, rising from y = 0 to 0.72 and closing
        /// to a point at y = 1, every face flat so each one catches the light on its own.
        /// </summary>
        public static Mesh Spire
        {
            get
            {
                if (_spire != null) return _spire;
                var shaft = Slab(Circle(Vector2.zero, 0.5f, 6), 0f, 0.72f);
                var tip = Cone(6, 0.5f, 0.72f, 1f, 0f);
                _spire = Combine("Paper spire", shaft, tip);
                return _spire;
            }
        }

        /// <summary>A paper saguaro about 1 unit tall and 0.7 across, resting on y = 0: a faceted trunk and two raised arms.</summary>
        public static Mesh Cactus
        {
            get
            {
                if (_cactus != null) return _cactus;
                var trunk = Slab(Circle(Vector2.zero, 0.13f, 6), 0f, 0.92f);
                var cap = Cone(6, 0.13f, 0.92f, 1f, 0f);
                var elbowL = Slab(Circle(new Vector2(-0.18f, 0f), 0.09f, 6), 0.34f, 0.46f);
                var armL = Slab(Circle(new Vector2(-0.27f, 0f), 0.085f, 6), 0.34f, 0.72f);
                var elbowR = Slab(Circle(new Vector2(0.18f, 0f), 0.08f, 6), 0.48f, 0.58f);
                var armR = Slab(Circle(new Vector2(0.26f, 0f), 0.075f, 6), 0.48f, 0.8f);
                _cactus = Combine("Paper cactus", trunk, cap, elbowL, armL, elbowR, armR);
                return _cactus;
            }
        }

        private static Mesh _pyramid;

        /// <summary>A four-sided paper pyramid roof, 1 unit across its base (x and z from -0.5 to 0.5), 1 unit tall, resting on y = 0.</summary>
        public static Mesh PyramidRoof
        {
            get
            {
                if (_pyramid != null) return _pyramid;
                _pyramid = Cone(4, 0.7071f, 0f, 1f, 45f);
                _pyramid.name = "Paper pyramid roof";
                return _pyramid;
            }
        }

        /// <summary>
        /// A tapered contour sheet: the ring <paramref name="bottom"/> at y0 joined by sloping, flat-shaded walls to the ring
        /// <paramref name="top"/> at y1, with flat caps fanned from each ring's own centre. Both rings have the same
        /// number of points, counter-clockwise seen from above, and each must be star-shaped about its centre. Stacked
        /// with each top a little wider than the next bottom, these make a cone of ragged terraces (a volcano, a
        /// peak) instead of a stack of upright drums. The caller owns the mesh.
        /// </summary>
        public static Mesh Frustum(IList<Vector2> bottom, IList<Vector2> top, float y0, float y1, Vector2 centreBottom, Vector2 centreTop)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            var count = bottom.Count;
            var cb = new Vector3(centreBottom.x, y0, centreBottom.y);
            var ct = new Vector3(centreTop.x, y1, centreTop.y);
            for (var i = 0; i < count; i++)
            {
                var j = (i + 1) % count;
                Vector3 ta = At(top[i], y1), tb = At(top[j], y1), ba = At(bottom[i], y0), bb = At(bottom[j], y0);
                var mid = (ta + tb + ba + bb) * 0.25f;
                var outward = new Vector3(mid.x - (cb.x + ct.x) * 0.5f, 0f, mid.z - (cb.z + ct.z) * 0.5f);
                Quad(v, n, uv, t, ta, tb, bb, ba, outward, 1f);
                Tri(v, n, uv, t, ct, ta, tb, Vector3.up);
                Tri(v, n, uv, t, cb, ba, bb, Vector3.down);
            }
            return Finish("Paper frustum", v, n, uv, t);
        }

        /// <summary>
        /// A crater's lip: a ring of card whose outer wall slopes from <paramref name="outerBottom"/> at y0 up to
        /// <paramref name="outerTop"/>, a flat-ish top band to <paramref name="innerTop"/>, and an inner wall falling
        /// back into the crater to <paramref name="innerBottom"/> at y0. <paramref name="lipHeight"/> gives the top's
        /// height at each point, so the rim can be notched where lava spilled. No floor: the sheet below is the floor.
        /// </summary>
        public static Mesh CraterRim(IList<Vector2> outerBottom, IList<Vector2> outerTop, IList<Vector2> innerTop, IList<Vector2> innerBottom,
                                     IList<float> lipHeight, float y0, Vector2 centre)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            var count = outerBottom.Count;
            for (var i = 0; i < count; i++)
            {
                var j = (i + 1) % count;
                float hi = lipHeight[i], hj = lipHeight[j];
                Vector3 ob0 = At(outerBottom[i], y0), ob1 = At(outerBottom[j], y0);
                Vector3 ot0 = At(outerTop[i], hi), ot1 = At(outerTop[j], hj);
                Vector3 it0 = At(innerTop[i], hi), it1 = At(innerTop[j], hj);
                Vector3 ib0 = At(innerBottom[i], y0), ib1 = At(innerBottom[j], y0);
                var mid = (ot0 + ot1) * 0.5f;
                var outward = new Vector3(mid.x - centre.x, 0f, mid.z - centre.y);
                Quad(v, n, uv, t, ot0, ot1, ob1, ob0, outward, 1f);
                Quad(v, n, uv, t, it0, it1, ot1, ot0, Vector3.up, 1f);
                Quad(v, n, uv, t, ib0, ib1, it1, it0, -outward, 1f);
            }
            return Finish("Paper crater rim", v, n, uv, t);
        }

        private static Vector3 At(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        /// <summary>A flat-shaded quad, wound so its face points along <paramref name="outward"/>.</summary>
        private static void Quad(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, float u)
        {
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-14f) normal = Vector3.Cross(c - a, d - a);
            if (normal.sqrMagnitude < 1e-14f) return; // degenerate: nothing to draw
            // Unity's front faces wind clockwise, for which Cross(b - a, c - a) points at the viewer.
            var flip = Vector3.Dot(normal, outward) < 0f;
            normal = (flip ? -normal : normal).normalized;
            var s = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (var k = 0; k < 4; k++) { n.Add(normal); uv.Add(new Vector2(u, 0f)); }
            if (!flip) { t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3); }
            else { t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s); t.Add(s + 3); t.Add(s + 2); }
        }

        /// <summary>A cap triangle (centre first, uv.x 0 there and 1 on the ring), wound to face <paramref name="outward"/>.</summary>
        private static void Tri(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 centre, Vector3 b, Vector3 c, Vector3 outward)
        {
            var normal = Vector3.Cross(b - centre, c - centre);
            if (normal.sqrMagnitude < 1e-14f) return;
            var flip = Vector3.Dot(normal, outward) < 0f;
            var s = v.Count;
            v.Add(centre); v.Add(b); v.Add(c);
            for (var k = 0; k < 3; k++) n.Add(outward.normalized);
            uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.right);
            if (!flip) { t.Add(s); t.Add(s + 1); t.Add(s + 2); }
            else { t.Add(s); t.Add(s + 2); t.Add(s + 1); }
        }

        private static Mesh Finish(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A prism from a star-shaped ring (XZ) between two heights. Caps fan from the ring's centre, so the
        /// ring may be concave as long as every point can see the centre; side faces are split per edge.
        /// </summary>
        public static Mesh Slab(IList<Vector2> ring, float y0, float y1)
        {
            var centre = Vector2.zero;
            for (var i = 0; i < ring.Count; i++) centre += ring[i];
            return Slab(ring, y0, y1, centre / ring.Count);
        }

        /// <summary>Slab with its caps fanned from <paramref name="centre"/>, which every point of the ring must see (a polar coast's own centre).</summary>
        public static Mesh Slab(IList<Vector2> ring, float y0, float y1, Vector2 centre)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            int count = ring.Count;

            // uv.x is how far out from the centre toward the ring a point lies (0 at the centre, 1 on the ring and
            // the walls), so Paper.shader's _Reveal can spread a sheet out from its middle like ink.
            for (var side = 0; side < 2; side++)
            {
                var y = side == 0 ? y1 : y0;
                var normal = side == 0 ? Vector3.up : Vector3.down;
                var start = v.Count;
                v.Add(new Vector3(centre.x, y, centre.y)); n.Add(normal); uv.Add(Vector2.zero);
                for (var i = 0; i < count; i++) { v.Add(new Vector3(ring[i].x, y, ring[i].y)); n.Add(normal); uv.Add(Vector2.right); }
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
                for (var k = 0; k < 4; k++) { n.Add(normal); uv.Add(Vector2.right); }
                t.Add(start); t.Add(start + 1); t.Add(start + 2);
                t.Add(start); t.Add(start + 2); t.Add(start + 3);
            }

            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A flat band between a star-shaped ring (XZ) and the same ring scaled by <paramref name="inner"/>
        /// about its centre, between two heights: top and bottom faces and the outer edge, no inner wall
        /// (it is only ever seen from above, lying flat).
        /// </summary>
        private static Mesh Annulus(IList<Vector2> ring, float inner, float y0, float y1)
        {
            var centre = Vector2.zero;
            for (var i = 0; i < ring.Count; i++) centre += ring[i];
            return Annulus(ring, inner, y0, y1, centre / ring.Count);
        }

        private static Mesh Annulus(IList<Vector2> ring, float inner, float y0, float y1, Vector2 centre)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            int count = ring.Count;

            for (var side = 0; side < 2; side++)
            {
                var y = side == 0 ? y1 : y0;
                var normal = side == 0 ? Vector3.up : Vector3.down;
                var start = v.Count;
                for (var i = 0; i < count; i++)
                {
                    var o = ring[i];
                    var p = centre + (o - centre) * inner;
                    v.Add(new Vector3(o.x, y, o.y)); n.Add(normal);
                    v.Add(new Vector3(p.x, y, p.y)); n.Add(normal);
                }
                for (var i = 0; i < count; i++)
                {
                    int j = (i + 1) % count;
                    int oi = start + i * 2, ii = oi + 1, oj = start + j * 2, ij = oj + 1;
                    // As in Slab: clockwise seen from above for the top, the other way for the bottom.
                    if (side == 0) { t.Add(ii); t.Add(oj); t.Add(oi); t.Add(ii); t.Add(ij); t.Add(oj); }
                    else { t.Add(ii); t.Add(oi); t.Add(oj); t.Add(ii); t.Add(oj); t.Add(ij); }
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
