// How villagers keep out of each other and out of what stands on the island. Engine-free so the rules can be
// tested: the view (VillagerView) feeds it island-local positions in metres.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    /// <summary>
    /// Something on the island a villager must not stand inside: a building's footprint (a rectangle, walls
    /// and roof overhang) or a round one (a tree, a landmark's foot). Island-local x and z, metres.
    /// </summary>
    public readonly struct Footprint
    {
        public readonly float X, Z;
        /// <summary>Half the width (x) and half the depth (z); for a round footprint both are its radius.</summary>
        public readonly float HalfX, HalfZ;
        public readonly bool Round;

        public Footprint(float x, float z, float halfX, float halfZ)
        {
            X = x; Z = z; HalfX = Math.Max(0f, halfX); HalfZ = Math.Max(0f, halfZ); Round = false;
        }

        private Footprint(float x, float z, float radius, bool round)
        {
            X = x; Z = z; HalfX = HalfZ = Math.Max(0f, radius); Round = round;
        }

        public static Footprint Circle(float x, float z, float radius) => new Footprint(x, z, radius, true);

        /// <summary>True if a body of the given radius standing at (x, z) reaches into this footprint.</summary>
        public bool Overlaps(float x, float z, float radius)
        {
            var dx = x - X;
            var dz = z - Z;
            if (Round)
            {
                var r = HalfX + radius;
                return dx * dx + dz * dz < r * r - 1e-10f;
            }
            return Math.Abs(dx) < HalfX + radius - 1e-6f && Math.Abs(dz) < HalfZ + radius - 1e-6f;
        }
    }

    public static class Crowding
    {
        /// <summary>
        /// Moves a body of <paramref name="radius"/> standing at (x, z) out of every footprint, to the nearest
        /// spot that is clear of all of them: just past a side or a corner of a building, or round a tree. Two
        /// buildings side by side never bounce a body back and forth between them; it leaves by the way out
        /// that is clear of both. A body that is already clear is never moved. Standing dead centre in a
        /// building, it leaves by the front (-z, the door side, toward the player).
        /// </summary>
        public static void PushOut(ref float x, ref float z, float radius, IReadOnlyList<Footprint> footprints)
        {
            if (footprints == null || footprints.Count == 0 || Clear(x, z, radius, footprints)) return;
            var bestD = float.MaxValue;
            float bx = x, bz = z;
            // One step: the nearest way out of any footprint that lands clear of every footprint.
            for (var i = 0; i < footprints.Count; i++)
            {
                var n = Exits(footprints[i], x, z, radius, Candidates);
                for (var k = 0; k < n; k++)
                {
                    var cx = Candidates[2 * k];
                    var cz = Candidates[2 * k + 1];
                    var d = (cx - x) * (cx - x) + (cz - z) * (cz - z);
                    if (d < bestD - 1e-12f && Clear(cx, cz, radius, footprints)) { bestD = d; bx = cx; bz = cz; }
                }
            }
            if (bestD < float.MaxValue) { x = bx; z = bz; return; }

            // Hemmed in: a way out of one footprint, then out of the one it lands in.
            for (var i = 0; i < footprints.Count; i++)
            {
                var n = Exits(footprints[i], x, z, radius, Candidates);
                for (var k = 0; k < n; k++)
                {
                    var cx = Candidates[2 * k];
                    var cz = Candidates[2 * k + 1];
                    for (var j = 0; j < footprints.Count; j++)
                    {
                        if (j == i || !footprints[j].Overlaps(cx, cz, radius)) continue;
                        var m = Exits(footprints[j], cx, cz, radius, Second);
                        for (var q = 0; q < m; q++)
                        {
                            var ex = Second[2 * q];
                            var ez = Second[2 * q + 1];
                            var d = (ex - x) * (ex - x) + (ez - z) * (ez - z);
                            if (d < bestD - 1e-12f && Clear(ex, ez, radius, footprints)) { bestD = d; bx = ex; bz = ez; }
                        }
                    }
                }
            }
            if (bestD < float.MaxValue) { x = bx; z = bz; return; }

            // Walled in on every side (it can't happen on a real island): out of each in turn, the shorter way.
            for (var pass = 0; pass < 4; pass++)
                for (var i = 0; i < footprints.Count; i++)
                {
                    var f = footprints[i];
                    if (!f.Overlaps(x, z, radius)) continue;
                    Exits(f, x, z, radius, Candidates);
                    x = Candidates[0];
                    z = Candidates[1];
                }
        }

        private static readonly float[] Candidates = new float[16];
        private static readonly float[] Second = new float[16];
        private const float Margin = 1e-5f;

        /// <summary>
        /// The ways out of one footprint from (x, z), nearest first for a building's sides: straight out the front,
        /// back, left and right, then past its four corners; for a round one, straight away from its middle.
        /// Pairs of x, z in <paramref name="into"/>; returns how many.
        /// </summary>
        private static int Exits(Footprint f, float x, float z, float radius, float[] into)
        {
            if (f.Round)
            {
                var dx = x - f.X;
                var dz = z - f.Z;
                var d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d < 1e-6f) { dx = 0f; dz = -1f; d = 1f; }
                var r = f.HalfX + radius + Margin;
                into[0] = f.X + dx / d * r;
                into[1] = f.Z + dz / d * r;
                return 1;
            }
            var hx = f.HalfX + radius + Margin;
            var hz = f.HalfZ + radius + Margin;
            // The shorter way out first; at a tie (dead centre) the front comes first.
            var ox = hx - Math.Abs(x - f.X);
            var oz = hz - Math.Abs(z - f.Z);
            var sideX = x - f.X >= 0f ? hx : -hx;
            var sideZ = z - f.Z > 0f ? hz : -hz;
            if (ox < oz)
            {
                into[0] = f.X + sideX; into[1] = z;
                into[2] = x; into[3] = f.Z + sideZ;
            }
            else
            {
                into[0] = x; into[1] = f.Z + sideZ;
                into[2] = f.X + sideX; into[3] = z;
            }
            into[4] = f.X - sideX; into[5] = z;
            into[6] = x; into[7] = f.Z - sideZ;
            into[8] = f.X - hx; into[9] = f.Z - hz;
            into[10] = f.X + hx; into[11] = f.Z - hz;
            into[12] = f.X - hx; into[13] = f.Z + hz;
            into[14] = f.X + hx; into[15] = f.Z + hz;
            return 8;
        }

        /// <summary>True if a body of <paramref name="radius"/> at (x, z) is clear of every footprint.</summary>
        public static bool Clear(float x, float z, float radius, IReadOnlyList<Footprint> footprints)
        {
            if (footprints == null) return true;
            for (var i = 0; i < footprints.Count; i++) if (footprints[i].Overlaps(x, z, radius)) return false;
            return true;
        }

        /// <summary>
        /// Where in a shared cell the villager ranked <paramref name="rank"/> of <paramref name="count"/> stands, as an
        /// offset from the cell's middle: alone, the middle; two, side by side; more, round a small ring with the
        /// first toward the front (-z), every pair of neighbours at least <paramref name="spacing"/> apart.
        /// </summary>
        public static void Slot(int rank, int count, float spacing, out float dx, out float dz)
        {
            dx = 0f;
            dz = 0f;
            if (count <= 1 || spacing <= 0f) return;
            rank = ((rank % count) + count) % count;
            if (count == 2)
            {
                dx = (rank == 0 ? -0.5f : 0.5f) * spacing;
                return;
            }
            // Neighbours on a ring of n are a chord 2 r sin(pi / n) apart.
            var r = spacing / (2f * (float)Math.Sin(Math.PI / count));
            var a = -Math.PI * 0.5f + 2.0 * Math.PI * rank / count;
            dx = (float)Math.Cos(a) * r;
            dz = (float)Math.Sin(a) * r;
        }

        /// <summary>
        /// How far a villager at (x, z) should step to clear a neighbour at (ox, oz) when the two must stand at
        /// least <paramref name="minDistance"/> apart: zero when they already do. <paramref name="share"/> is this
        /// villager's part of the gap (0.5 when both step aside, 1 when the neighbour holds still, 0 to hold still).
        /// Two standing on the same spot part along x, the lower <paramref name="tieBreak"/> to the left.
        /// </summary>
        public static void Separate(float x, float z, float ox, float oz, float minDistance, float share, int tieBreak,
                                    out float stepX, out float stepZ)
        {
            stepX = 0f;
            stepZ = 0f;
            if (minDistance <= 0f || share <= 0f) return;
            var dx = x - ox;
            var dz = z - oz;
            var d2 = dx * dx + dz * dz;
            if (d2 >= minDistance * minDistance) return;
            var d = (float)Math.Sqrt(d2);
            var push = (minDistance - d) * Math.Min(1f, share);
            if (d < 1e-6f) { dx = tieBreak < 0 ? -1f : 1f; dz = 0f; d = 1f; }
            stepX = dx / d * push;
            stepZ = dz / d * push;
        }
    }
}
