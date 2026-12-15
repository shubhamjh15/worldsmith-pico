// The island's silhouette and its landmark, as pure geometry: a hand-cut coastline with bays and a headland
// (a soft superellipse, never a rounded slab), which always keeps every building, the paths between them and the
// landmark on land, and a landmark that says what the sentence said (a volcano, crystal spires, dunes...).
// Everything here is in "unit island" space: the 16x16 village grid spans -0.5..0.5 in x and z, +z runs away
// from the player, and a coastline is a radius for each of Segments evenly spaced angles around the centre
// (angle 0 points along +x, angles grow toward +z). Runtime views scale it by the island's size in metres.
// Deterministic: the same world always cuts the same island, on every device.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    /// <summary>What stands on the island to show the sentence's own place.</summary>
    public enum Landmark { None, Volcano, Peak, Crystals, Dunes, Hill, Islets }

    /// <summary>What lies around the island, on the sheet it stands on.</summary>
    public enum Shore { Sea, Sand, Ice }

    public sealed class IslandShape
    {
        /// <summary>Points around every coastline.</summary>
        public const int Segments = 96;
        /// <summary>Rock, grass, paths: the paper sheets the island is stacked from, outermost first.</summary>
        public const int Layers = 3;
        /// <summary>How far each sheet steps in from the one below it, like the contours of a terrain model.</summary>
        public const float TerraceStep = 0.022f;
        /// <summary>
        /// Limits of the top (paths) sheet; the rock sheet is two steps wider. The page is square, so the limit is a
        /// square too: MaxTop along the axes, further along the diagonals (see Box).
        /// </summary>
        public const float MinTop = 0.2f;
        public const float MaxTop = 0.49f;
        /// <summary>The sea sheet reaches this far beyond the rock sheet, and no further than MaxSea.</summary>
        public const float SeaMargin = 0.05f;
        public const float MaxSea = 0.575f;
        /// <summary>The raw coast before anything is kept on land: superellipse power, half width and wobble.</summary>
        public const float Power = 2.4f;
        public const float Half = 0.455f;
        public const float Wobble = 0.14f;

        private const float BuildingMargin = 0.085f; // a building and the cell its villagers stand on
        private const float PathMargin = 0.045f;

        /// <summary>Radius of the top sheet at each angle.</summary>
        public float[] Top { get; private set; }
        /// <summary>Radius of the sea (or sand, or ice) sheet at each angle.</summary>
        public float[] Sea { get; private set; }

        public string Biome { get; private set; } = "meadow";
        public Shore Shore { get; private set; } = Shore.Sea;
        public Landmark Landmark { get; private set; } = Landmark.None;
        public float LandmarkX { get; private set; }
        public float LandmarkZ { get; private set; }
        public float LandmarkRadius { get; private set; }
        /// <summary>Paper boats on the sea: a fishing village, a harbour, a dock.</summary>
        public int Boats { get; private set; }
        /// <summary>Where the boats gather (radians), or NaN to spread them around the island.</summary>
        public float Harbour { get; private set; } = float.NaN;

        /// <summary>The angle of segment i, in radians.</summary>
        public static float AngleOf(int i) => (float)(i * Math.PI * 2.0 / Segments);

        /// <summary>The unit-space centre of a grid cell.</summary>
        public static void CellCentre(Cell c, out float x, out float z)
        {
            x = (c.x + 0.5f) / WorldLimits.Grid - 0.5f;
            z = (c.y + 0.5f) / WorldLimits.Grid - 0.5f;
        }

        /// <summary>Radius of a sheet (0 rock, 1 grass, 2 paths) at segment i.</summary>
        public float LayerRadius(int layer, int i) => Top[i] + (Layers - 1 - Clamp(layer, 0, Layers - 1)) * TerraceStep;

        /// <summary>A new array with the radii of one sheet.</summary>
        public float[] LayerRing(int layer)
        {
            var ring = new float[Segments];
            for (var i = 0; i < Segments; i++) ring[i] = LayerRadius(layer, i);
            return ring;
        }

        /// <summary>The radius of a ring in any direction, between its two nearest segments.</summary>
        public static float RadiusAt(float[] ring, float angle)
        {
            var n = ring.Length;
            var u = angle / (Math.PI * 2.0) * n;
            u -= Math.Floor(u / n) * n;
            var i = (int)Math.Floor(u);
            var f = (float)(u - i);
            return ring[i % n] * (1f - f) + ring[(i + 1) % n] * f;
        }

        /// <summary>True when the point lies on the top sheet, at least <paramref name="inset"/> inside its coast.</summary>
        public bool OnLand(float x, float z, float inset = 0f)
        {
            var d = (float)Math.Sqrt(x * x + z * z);
            if (d < 1e-5f) return true;
            return d + inset <= RadiusAt(Top, (float)Math.Atan2(z, x));
        }

        /// <summary>
        /// The raw coastline of the rock sheet for a key, before a world keeps anything on land: what the ink on the
        /// page bleeds into while the world is still being thought of. <paramref name="wobble"/> scales the hand-cut waves.
        /// </summary>
        public static float[] RawCoast(int key, float wobble = Wobble)
        {
            var rng = new Random(key);
            float p1 = Next(rng) * 6.283f, p2 = Next(rng) * 6.283f, p3 = Next(rng) * 6.283f;
            // Two bays at least a radian apart, and a headland between them.
            var bay1 = Next(rng) * 6.283f;
            var bay2 = bay1 + 1.2f + Next(rng) * 3.4f;
            var cape = bay1 + (bay2 - bay1) * 0.5f + (float)Math.PI;
            var ring = new float[Segments];
            for (var i = 0; i < Segments; i++)
            {
                var a = AngleOf(i);
                double c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a));
                var r = Half / (float)Math.Pow(Math.Pow(c, Power) + Math.Pow(s, Power), 1.0 / Power);
                r *= 1f + wobble * (0.5f * Sin(2f * a + p1) + 0.3f * Sin(3f * a + p2) + 0.2f * Sin(5f * a + p3));
                r *= 1f - 0.12f * Bump(a - bay1, 0.3f) - 0.1f * Bump(a - bay2, 0.24f);
                r *= 1f + 0.07f * Bump(a - cape, 0.26f);
                ring[i] = Clamp(r, MinTop + 2f * TerraceStep, Box(a, MaxTop) + 2f * TerraceStep);
            }
            return ring;
        }

        /// <summary>The island for a world, keyed like IslandBuilder's coastline (the seed's hash).</summary>
        public static IslandShape For(WorldSpec world, int key)
        {
            var shape = new IslandShape();
            var structures = world != null && world.structures != null ? world.structures : new List<StructurePlan>();
            shape.Biome = Normal(world?.biome);
            shape.Landmark = LandmarkFor(shape.Biome, world?.seed);
            shape.Shore = shape.Biome == "desert" || shape.Landmark == Landmark.Dunes ? Shore.Sand
                        : shape.Biome == "tundra" ? Shore.Ice : Shore.Sea;

            // What must stay on land: every building with the cell its villagers stand on, and the paths
            // from each building to the heart of the village (the one nearest the middle).
            var keep = new List<(float x, float z, float m)>();
            StructurePlan heart = null;
            var best = float.MaxValue;
            foreach (var s in structures)
            {
                CellCentre(s.cell, out var x, out var z);
                if (x * x + z * z < best) { best = x * x + z * z; heart = s; }
            }
            if (heart != null)
            {
                CellCentre(heart.cell, out var hx, out var hz);
                foreach (var s in structures)
                {
                    CellCentre(s.cell, out var x, out var z);
                    keep.Add((x, z, BuildingMargin));
                    var length = (float)Math.Sqrt((x - hx) * (x - hx) + (z - hz) * (z - hz));
                    var steps = (int)(length / (0.5f / WorldLimits.Grid));
                    for (var k = 1; k < steps; k++)
                    {
                        var u = k / (float)steps;
                        keep.Add((x + (hx - x) * u, z + (hz - z) * u, PathMargin));
                    }
                }
            }

            var raw = RawCoast(key);
            if (shape.Landmark != Landmark.None) shape.PlaceLandmark(structures, keep, raw);
            if (shape.Landmark != Landmark.None) keep.Add((shape.LandmarkX, shape.LandmarkZ, shape.LandmarkRadius + 0.025f));

            var top = new float[Segments];
            var need = new float[Segments];
            for (var i = 0; i < Segments; i++)
            {
                var a = AngleOf(i);
                float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                var req = 0f;
                foreach (var (x, z, m) in keep) req = Math.Max(req, Reach(ca, sa, x, z, m));
                need[i] = Math.Min(req, Box(a, MaxTop));
                top[i] = Math.Max(raw[i] - 2f * TerraceStep, need[i]);
            }
            // Soften the bulges a kept building makes, then make sure nothing kept slipped into the sea.
            for (var pass = 0; pass < 2; pass++)
            {
                var copy = (float[])top.Clone();
                for (var i = 0; i < Segments; i++)
                    top[i] = 0.25f * copy[(i + Segments - 1) % Segments] + 0.5f * copy[i] + 0.25f * copy[(i + 1) % Segments];
            }
            for (var i = 0; i < Segments; i++) top[i] = Clamp(Math.Max(top[i], need[i]), MinTop, Box(AngleOf(i), MaxTop));
            shape.Top = top;

            // The sea follows the coast loosely: the rock sheet, smoothed over about 30 degrees, plus a margin.
            var sea = new float[Segments];
            const int span = 4;
            for (var i = 0; i < Segments; i++)
            {
                var sum = 0f;
                for (var k = -span; k <= span; k++) sum += shape.LayerRadius(0, (i + k + Segments) % Segments);
                sea[i] = Math.Min(Box(AngleOf(i), MaxSea), Math.Max(sum / (2 * span + 1), shape.LayerRadius(0, i)) + SeaMargin);
            }
            shape.Sea = sea;

            // Paper boats for a fishing village, a harbour or anywhere with a dock, gathered off the dock.
            var seed = (world?.seed ?? "").ToLowerInvariant();
            var dock = structures.Find(s => s.kind == "dock" || s.kind == "bridge");
            var seafaring = Any(seed, "fish", "boat", "harbo", "port", "cove", "sail", "pier", "net", "trade", "island", "reef", "sea");
            if (shape.Shore == Shore.Sea && (dock != null || seafaring || shape.Landmark == Landmark.Islets))
            {
                shape.Boats = 2 + (key & 1) + (shape.Landmark == Landmark.Islets ? 1 : 0);
                if (dock != null)
                {
                    CellCentre(dock.cell, out var dx, out var dz);
                    shape.Harbour = (float)Math.Atan2(dz, dx);
                }
            }
            return shape;
        }

        /// <summary>The landmark a biome (or the sentence itself) asks for.</summary>
        public static Landmark LandmarkFor(string biome, string seed)
        {
            var s = (seed ?? "").ToLowerInvariant();
            if (Any(s, "volcan", "lava", "crater", "ember")) return Landmark.Volcano;
            if (Any(s, "crystal", "glass", "echo", "prism", "gem")) return Landmark.Crystals;
            if (Any(s, "dune", "desert", "sand", "caravan")) return Landmark.Dunes;
            if (Any(s, "mountain", "peak", "glacier", "summit")) return Landmark.Peak;
            switch (Normal(biome))
            {
                case "volcanic": return Landmark.Volcano;
                case "crystal": return Landmark.Crystals;
                case "desert": return Landmark.Dunes;
                case "tundra": return Landmark.Peak;
                case "archipelago": return Landmark.Islets;
                default: return Landmark.Hill;
            }
        }

        /// <summary>
        /// How hard a volcano is erupting at a village clock (Day * 24 + Hour), 0..1: it rumbles through the half
        /// day before a scheduled eruption, erupts for half a day and calms over the day after. 0 with no eruption.
        /// </summary>
        public static float Eruption(WorldSpec world, float clock)
        {
            var e = 0f;
            if (world?.events == null) return e;
            foreach (var ev in world.events)
            {
                if (ev == null || ev.kind != "eruption") continue;
                var start = ev.day * 24f;
                float k;
                if (clock < start - 12f) k = 0f;
                else if (clock < start) k = 0.4f * (clock - (start - 12f)) / 12f;
                else if (clock < start + 1f) k = 0.4f + 0.6f * (clock - start);
                else if (clock < start + 12f) k = 1f;
                else if (clock < start + 36f) k = 1f - (clock - (start + 12f)) / 24f;
                else k = 0f;
                e = Math.Max(e, k);
            }
            return Clamp(e, 0f, 1f);
        }

        // ---- landmark ---------------------------------------------------------------------------

        private static float TargetRadius(Landmark l)
        {
            switch (l)
            {
                case Landmark.Volcano: return 0.16f;
                case Landmark.Peak: return 0.15f;
                case Landmark.Dunes: return 0.15f;
                case Landmark.Crystals: return 0.11f;
                case Landmark.Islets: return 0.08f;
                default: return 0.1f;
            }
        }

        /// <summary>The open ground furthest from every building and path, toward the back for tall landmarks.</summary>
        private void PlaceLandmark(List<StructurePlan> structures, List<(float x, float z, float m)> keep, float[] raw)
        {
            var target = TargetRadius(Landmark);
            var tall = Landmark == Landmark.Volcano || Landmark == Landmark.Peak || Landmark == Landmark.Crystals;
            var bestScore = float.MinValue;
            float bx = 0f, bz = 0f, br = 0f;
            for (var ring = 0; ring < 8; ring++)
            {
                var d = 0.14f + ring * 0.035f;
                for (var k = 0; k < 32; k++)
                {
                    var a = (float)(k * Math.PI * 2.0 / 32);
                    float x = d * (float)Math.Cos(a), z = d * (float)Math.Sin(a);
                    var clear = float.MaxValue;
                    foreach (var (kx, kz, m) in keep)
                    {
                        var gap = (float)Math.Sqrt((x - kx) * (x - kx) + (z - kz) * (z - kz)) - (m > PathMargin ? 0.06f : 0.025f);
                        if (gap < clear) clear = gap;
                    }
                    // Stay on the page: the landmark's far side may push the coast out, but never past MaxTop.
                    var room = Box(a, MaxTop) - 0.01f - d;
                    var r = Math.Min(Math.Min(clear, room), target);
                    if (r < 0.055f) continue;
                    // Bigger is better; tall ones stand behind the village so they never hide it; the raw
                    // coast is preferred over a bulge.
                    var score = r + (tall ? 0.05f * z / d : 0f) - 0.3f * Math.Max(0f, d + r - RadiusAt(raw, a) + 2f * TerraceStep);
                    if (score > bestScore) { bestScore = score; bx = x; bz = z; br = r; }
                }
            }
            if (bestScore == float.MinValue) { Landmark = Landmark.None; return; }
            LandmarkX = bx;
            LandmarkZ = bz;
            LandmarkRadius = br;
        }

        // ---- helpers ----------------------------------------------------------------------------

        /// <summary>How far along the ray (ca, sa) from the centre the far side of the disc (x, z, m) lies, or 0 if the ray misses it.</summary>
        private static float Reach(float ca, float sa, float x, float z, float m)
        {
            var along = ca * x + sa * z;
            var across = -sa * x + ca * z;
            var d2 = x * x + z * z;
            if (d2 <= m * m) return (float)Math.Sqrt(d2) + m; // the centre is inside the disc
            if (along <= 0f || Math.Abs(across) >= m) return 0f;
            return along + (float)Math.Sqrt(m * m - across * across);
        }

        private static float Bump(float da, float width)
        {
            // Wrap to -pi..pi, then a smooth Gaussian dent.
            var w = da - (float)(Math.Floor((da + Math.PI) / (Math.PI * 2.0)) * Math.PI * 2.0);
            return (float)Math.Exp(-(w / width) * (w / width));
        }

        /// <summary>The radius at angle a of a square with half-width <paramref name="half"/>: how far the page lets a sheet reach.</summary>
        public static float Box(float a, float half)
        {
            var m = Math.Max(Math.Abs(Math.Cos(a)), Math.Abs(Math.Sin(a)));
            return half / (float)m;
        }

        private static bool Any(string text, params string[] words)
        {
            foreach (var w in words) if (text.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static string Normal(string biome) => string.IsNullOrWhiteSpace(biome) ? "meadow" : biome.Trim().ToLowerInvariant();
        private static float Next(Random rng) => (float)rng.NextDouble();
        private static float Sin(float a) => (float)Math.Sin(a);
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
