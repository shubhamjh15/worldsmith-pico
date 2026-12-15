// Where the paper rainbow stands: not in the village, but out on the sea (or sand, or ice) round the island, behind
// it as the viewer sees it, so it arches over the bay with the village in front of it. Its two feet are planted on
// that sheet, in the band between the rock's coast and the sea's edge, whichever way the viewer stands. Geometry only,
// in "unit island" space (IslandShape's: the village grid spans -0.5..0.5); RainbowView scales it and draws it.
using System;

namespace Worldsmith.Core.Design
{
    public static class RainbowFeet
    {
        /// <summary>The arc's outer radius, as a share of the island's width: about 8 cm over a 32 cm island.</summary>
        public const float Radius = 0.25f;

        /// <summary>How wide the six strips are together, as a share of the outer radius (RainbowView's bands and gaps).</summary>
        public const float BandsShare = 0.3f;

        /// <summary>The radius from the island's centre of the middle of the sea band at an angle (radians).</summary>
        public static float BandMiddle(IslandShape shape, float angle)
        {
            var rock = IslandShape.RadiusAt(shape.Top, angle) + (IslandShape.Layers - 1) * IslandShape.TerraceStep;
            var sea = IslandShape.RadiusAt(shape.Sea, angle);
            return sea > rock ? 0.5f * (rock + sea) : sea;
        }

        /// <summary>The rock's coast at an angle: inside it is the island, and no foot stands there.</summary>
        public static float Coast(IslandShape shape, float angle) =>
            IslandShape.RadiusAt(shape.Top, angle) + (IslandShape.Layers - 1) * IslandShape.TerraceStep;

        /// <summary>
        /// Where the arc stands for a viewer looking along (<paramref name="awayX"/>, <paramref name="awayZ"/>) (the level
        /// direction from the viewer to the island's centre, unit island space, normalised here). The arc's middle
        /// (<paramref name="x"/>, <paramref name="z"/>) lies on the far side of the island; its plane is turned from
        /// square-on to the viewer by <paramref name="tilt"/> degrees (about the vertical, positive turning its right
        /// foot away from the viewer) so that each foot's middle lands on the middle of the sea band where it stands,
        /// however uneven the coast; and its outer radius is <paramref name="radius"/>, no larger than
        /// <see cref="Radius"/> (smaller round a very small island).
        /// </summary>
        public static void Place(IslandShape shape, float awayX, float awayZ, out float x, out float z, out float tilt, out float radius)
        {
            Normalise(ref awayX, ref awayZ);
            float rx = awayZ, rz = -awayX;
            var away = Math.Atan2(awayZ, awayX);

            // Never wider than the sea band lets both feet stand on it.
            var nearest = float.MaxValue;
            for (var i = 0; i < IslandShape.Segments; i++) nearest = Math.Min(nearest, BandMiddle(shape, IslandShape.AngleOf(i)));
            radius = Math.Min(Radius, nearest * 0.7f);
            var span = 2f * Half(radius);

            // Try the left foot at angles round the far side; for each, the right foot is where the band's middle is
            // one span away, going round clockwise. Keep the pair whose arc is nearest square-on and centred.
            var best = float.MaxValue;
            x = z = tilt = 0f;
            const int tries = 120;
            for (var i = 0; i <= tries; i++)
            {
                var left = away + Math.PI * (0.05 + 0.8 * i / tries);
                Middle(shape, left, out var lx, out var lz);
                if (!RightFoot(shape, left, lx, lz, span, out var px, out var pz)) continue;
                float mx = 0.5f * (lx + px), mz = 0.5f * (lz + pz);
                var behind = mx * awayX + mz * awayZ;
                if (behind < 0.1f) continue;
                float dx = px - lx, dz = pz - lz;
                var d = (float)Math.Sqrt(dx * dx + dz * dz);
                // Signed angle from the viewer's right to the way from the left foot to the right one.
                var turn = (float)(Math.Atan2(rx * dz - rz * dx, rx * dx + rz * dz) * 180.0 / Math.PI);
                var across = mx * rx + mz * rz;
                var score = Math.Abs(turn) + 60f * Math.Abs(across) / Math.Max(1e-4f, span);
                if (score >= best || d < 1e-4f) continue;
                best = score;
                x = mx;
                z = mz;
                tilt = turn;
            }
            if (best == float.MaxValue)
            {
                // No pair fits (an island with no sea round it): stand square-on, behind the middle.
                x = awayX * nearest;
                z = awayZ * nearest;
            }
        }

        /// <summary>A foot's middle (unit island space) for a placement, either side (-1 left, +1 right as the viewer sees it).</summary>
        public static void Foot(float x, float z, float tilt, float radius, int side, float awayX, float awayZ, out float fx, out float fz)
        {
            Normalise(ref awayX, ref awayZ);
            // The viewer's right, turned by the tilt (positive takes the right foot away from the viewer).
            var t = tilt * Math.PI / 180.0;
            float c = (float)Math.Cos(t), s = (float)Math.Sin(t);
            float rx = awayZ, rz = -awayX;
            var ux = rx * c + awayX * s;
            var uz = rz * c + awayZ * s;
            var half = Half(radius) * side;
            fx = x + ux * half;
            fz = z + uz * half;
        }

        /// <summary>How far each foot's middle is from the arc's middle, for an outer radius.</summary>
        public static float Half(float radius) => radius * (1f - 0.5f * BandsShare);

        private static void Middle(IslandShape shape, double angle, out float x, out float z)
        {
            var m = BandMiddle(shape, (float)angle);
            x = (float)(Math.Cos(angle) * m);
            z = (float)(Math.Sin(angle) * m);
        }

        /// <summary>Going clockwise round the band's middle from the left foot, the first point one span from it.</summary>
        private static bool RightFoot(IslandShape shape, double left, float lx, float lz, float span, out float px, out float pz)
        {
            px = pz = 0f;
            double lo = left, hi = left;
            var found = false;
            for (var k = 1; k <= 180; k++)
            {
                hi = left - k * Math.PI / 180.0;
                Middle(shape, hi, out px, out pz);
                if (Dist(lx, lz, px, pz) >= span) { found = true; break; }
                lo = hi;
            }
            if (!found) return false;
            for (var k = 0; k < 20; k++)
            {
                var mid = 0.5 * (lo + hi);
                Middle(shape, mid, out px, out pz);
                if (Dist(lx, lz, px, pz) >= span) hi = mid; else lo = mid;
            }
            Middle(shape, hi, out px, out pz);
            return true;
        }

        private static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static void Normalise(ref float x, ref float z)
        {
            var len = (float)Math.Sqrt(x * x + z * z);
            if (len < 1e-6f) { x = 0f; z = 1f; }
            else { x /= len; z /= len; }
        }
    }
}
