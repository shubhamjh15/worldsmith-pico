// The ink line that traces an island's coast as it rises off the page: one pen stroke that starts at the front (the side
// toward the reader), runs once round the rock's coast a little way out on the sea, and closes where it began, then
// settles into a quiet rim that stays. A quill rides the stroke's tip while it is drawn (PenAt says where and which way it
// runs), so the coast is seen being drawn and not just appearing. Geometry and timing only, in "unit island" space (IslandShape's: the village grid
// spans -0.5..0.5); IslandBuilder scales it, lays it on the sea sheet and reveals it along its length with the rise.
using System;

namespace Worldsmith.Core.Design
{
    public static class CoastTrace
    {
        /// <summary>How far out on the sea from the rock's coast the stroke runs: about 2 mm on a 32 cm island.</summary>
        public const float Gap = 0.0065f;

        /// <summary>
        /// The stroke's width: about 1.9 mm on a 32 cm island, a bold pen line that reads at film size (at 0.9 mm it was a
        /// 1 to 2 px hairline nobody saw drawn), and still narrower than twice the gap, so it never touches the rock.
        /// </summary>
        public const float Width = 0.006f;

        /// <summary>Where the pen starts and closes, radians (x = cos, z = sin): the front, toward the reader (-z).</summary>
        public const float StartAngle = (float)(-Math.PI / 2.0);

        /// <summary>
        /// The share of the rise by which the stroke has closed; over the rest it settles into a quiet rim. Most of the rise,
        /// so the pen is slow enough to follow round the coast.
        /// </summary>
        public const float DrawnBy = 0.9f;

        /// <summary>How many points Trace gives for a ring: one per segment, and the first again to close it.</summary>
        public static int PointCount(float[] ring) => ring == null || ring.Length < 3 ? 0 : ring.Length + 1;

        /// <summary>
        /// The stroke's middle line round a coast (IslandShape radii, one per angle), <paramref name="gap"/> out from it:
        /// fills <paramref name="x"/>, <paramref name="z"/> (unit island space) and <paramref name="along"/> (the share of
        /// the stroke's length from its start, 0 there and 1 back at it), counter-clockwise seen from above from
        /// <see cref="StartAngle"/>, the last point the first again. Returns the number of points (PointCount), or 0 for a
        /// ring too short to trace. The arrays must hold at least that many.
        /// </summary>
        public static int Trace(float[] ring, float gap, float[] x, float[] z, float[] along)
        {
            var count = PointCount(ring);
            if (count == 0) return 0;
            if (x == null || z == null || along == null || x.Length < count || z.Length < count || along.Length < count)
                throw new ArgumentException("The arrays must hold PointCount(ring) points.");
            var n = ring.Length;
            var length = 0.0;
            for (var i = 0; i < count; i++)
            {
                var a = StartAngle + (i % n) * Math.PI * 2.0 / n;
                var r = IslandShape.RadiusAt(ring, (float)a) + gap;
                x[i] = (float)(Math.Cos(a) * r);
                z[i] = (float)(Math.Sin(a) * r);
                if (i > 0)
                {
                    double dx = x[i] - x[i - 1], dz = z[i] - z[i - 1];
                    length += Math.Sqrt(dx * dx + dz * dz);
                }
                along[i] = (float)length;
            }
            // The closing point is the first again, exactly, so the stroke meets itself without a seam.
            x[count - 1] = x[0];
            z[count - 1] = z[0];
            var total = length > 1e-9 ? length : 1.0;
            for (var i = 0; i < count; i++) along[i] = (float)(along[i] / total);
            along[0] = 0f;
            along[count - 1] = 1f;
            return count;
        }

        /// <summary>
        /// The two edges of the stroke round a closed middle line (as Trace gives it): each point moved
        /// <paramref name="halfWidth"/> out from the island (<paramref name="outX"/>, <paramref name="outZ"/>) and in toward
        /// it (<paramref name="inX"/>, <paramref name="inZ"/>), square to the line there (taken across its two neighbours,
        /// so the band neither pinches nor gaps at a bend, and the closing point matches the first).
        /// </summary>
        public static void Band(float[] x, float[] z, int count, float halfWidth, float[] outX, float[] outZ, float[] inX, float[] inZ)
        {
            if (count < 4) return;
            for (var i = 0; i < count; i++)
            {
                // Closed: the first and last points are the same, so their neighbours are the second and the one before last.
                var prev = i == 0 ? count - 2 : i - 1;
                var next = i == count - 1 ? 1 : i + 1;
                double tx = x[next] - x[prev], tz = z[next] - z[prev];
                var len = Math.Sqrt(tx * tx + tz * tz);
                if (len < 1e-9) { tx = 1.0; tz = 0.0; len = 1.0; }
                // Counter-clockwise seen from above, the outside is on the right of the way the line runs.
                var nx = (float)(tz / len);
                var nz = (float)(-tx / len);
                outX[i] = x[i] + nx * halfWidth;
                outZ[i] = z[i] + nz * halfWidth;
                inX[i] = x[i] - nx * halfWidth;
                inZ[i] = z[i] - nz * halfWidth;
            }
        }

        /// <summary>
        /// Where the pen is when <paramref name="drawn"/> of the stroke (a share of its length, as Drawn gives it) is drawn,
        /// on a middle line as Trace gives it (<paramref name="count"/> points): its point (<paramref name="px"/>,
        /// <paramref name="pz"/>, unit island space) and the unit direction it is moving (<paramref name="dirX"/>,
        /// <paramref name="dirZ"/>), the way the line runs there. Clamped to the stroke's two ends. False (and all zero) for
        /// a line too short to have a pen on it. No allocation.
        /// </summary>
        public static bool PenAt(float[] x, float[] z, float[] along, int count, float drawn,
                                 out float px, out float pz, out float dirX, out float dirZ)
        {
            px = pz = dirX = dirZ = 0f;
            if (x == null || z == null || along == null || count < 2 || x.Length < count || z.Length < count || along.Length < count)
                return false;
            var d = Clamp01(drawn); // a NaN clamps to the start
            // The segment [lo, lo + 1] whose share of the length holds d (along rises from 0 to 1).
            int lo = 0, hi = count - 1;
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                if (along[mid] <= d) lo = mid;
                else hi = mid;
            }
            var span = along[hi] - along[lo];
            var t = span > 1e-9f ? Clamp01((d - along[lo]) / span) : 0f;
            px = x[lo] + (x[hi] - x[lo]) * t;
            pz = z[lo] + (z[hi] - z[lo]) * t;
            double sx = x[hi] - x[lo], sz = z[hi] - z[lo];
            var len = Math.Sqrt(sx * sx + sz * sz);
            if (len < 1e-9) { dirX = 1f; dirZ = 0f; }
            else { dirX = (float)(sx / len); dirZ = (float)(sz / len); }
            return true;
        }

        /// <summary>
        /// How much of the stroke is drawn (0..1, a share of its length) at the rise's linear progress (0 lying on the page,
        /// 1 risen): it starts with the rise, runs like a pen (a little slower at its start and close than between) and has
        /// closed by <see cref="DrawnBy"/>.
        /// </summary>
        public static float Drawn(float rise)
        {
            var u = Clamp01(rise / DrawnBy);
            return u + 0.6f * (u * u * (3f - 2f * u) - u);
        }

        /// <summary>
        /// How far the closed stroke has settled from fresh ink into its quiet rim (0..1) at the rise's linear progress:
        /// nothing while it is drawn, all of it by the time the island has risen.
        /// </summary>
        public static float Quiet(float rise)
        {
            var u = Clamp01((rise - DrawnBy) / (1f - DrawnBy));
            return u * u * (3f - 2f * u);
        }

        private static float Clamp01(float v) => v > 0f ? (v < 1f ? v : 1f) : 0f;
    }
}
