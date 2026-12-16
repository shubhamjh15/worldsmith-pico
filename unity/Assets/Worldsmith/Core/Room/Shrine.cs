// The paper shrine a village raises when one of the giant's deeds becomes a tenet (Faith.TenetRaised): a small open
// hand of folded card, high on an inked column with a vermilion cap over an inked two-step plinth (taller than a
// villager, and kept clear of them, so it never hides in the crowd), posed as the deed was done (a lowered palm for rain, an open palm turned
// up for sun, a pinch for a gift, a pointing finger for a long look, a cupped hand for a whisper, a hand spread wide
// for torn time), with a vermilion seal for "It is written" on every face. This decides what it shows and where on the island it
// stands; IslandBuilder folds it up. Engine-free and tested.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Design;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Core.Room
{
    /// <summary>How the shrine's paper hand is posed.</summary>
    public enum ShrinePose { PalmDown, PalmUp, Pinch, Point, Cupped, Spread }

    public static class Shrine
    {
        /// <summary>The words the shrine's seal stands for, as the chronicle writes them.</summary>
        public const string Inscription = "It is written";

        /// <summary>
        /// The shrine's footprint radius as a share of an island cell: it takes about two cells, and stands taller than a
        /// villager, so it reads as the village's monument rather than one more figure in the crowd.
        /// </summary>
        public const float RadiusInCells = 0.8f;

        /// <summary>
        /// Villagers keep this much further off (a share of a cell), so they never crowd round and hide it: an open ring of
        /// ground round the plinth that reads as the shrine's own.
        /// </summary>
        public const float ClearInCells = 0.6f;

        /// <summary>Trees (and crystal shards) within this many cells of the shrine's middle are taken away when it rises.</summary>
        public const float TreesClearInCells = 1.6f;

        /// <summary>
        /// ... and in front of it (toward the viewer, -z), out to this many cells and this many cells to either side, so
        /// nothing stands between the viewer and the hand.
        /// </summary>
        public const float FrontClearInCells = 3.2f, FrontHalfWidthInCells = 1.1f;

        /// <summary>
        /// Whether a tree standing at (<paramref name="dx"/>, <paramref name="dz"/>) from a shrine's middle (island-local
        /// metres, -z toward the viewer) is taken away when the shrine rises: inside the ring of
        /// <see cref="TreesClearInCells"/>, or in the lane in front of it. <paramref name="reach"/> is how far the tree's
        /// boughs spread. False for anything that isn't a number.
        /// </summary>
        public static bool Clears(float dx, float dz, float cell, float reach = 0f)
        {
            if (float.IsNaN(dx) || float.IsNaN(dz) || float.IsInfinity(dx) || float.IsInfinity(dz) || !(cell > 0f)) return false;
            var r = float.IsNaN(reach) || float.IsInfinity(reach) ? 0f : Math.Max(0f, reach);
            var ring = TreesClearInCells * cell + r;
            if (dx * dx + dz * dz <= ring * ring) return true;
            return dz < 0f && -dz <= FrontClearInCells * cell + r && Math.Abs(dx) <= FrontHalfWidthInCells * cell + r;
        }

        /// <summary>Where nobody may stand round a shrine, as a share of an island cell.</summary>
        public static float KeepOffInCells => RadiusInCells + ClearInCells;

        /// <summary>Rings of spots tried round the preferred one, and spots on each ring.</summary>
        public const int Rings = 10, PerRing = 12;

        /// <summary>The hand's pose for a deed.</summary>
        public static ShrinePose PoseFor(IntentKind deed)
        {
            switch (deed)
            {
                case IntentKind.Rain: return ShrinePose.PalmDown;
                case IntentKind.Sun: return ShrinePose.PalmUp;
                case IntentKind.PlaceGift: return ShrinePose.Pinch;
                case IntentKind.Watch: return ShrinePose.Point;
                case IntentKind.Whisper: return ShrinePose.Cupped;
                default: return ShrinePose.Spread;
            }
        }

        /// <summary>
        /// Where a shrine of <paramref name="radius"/> stands: the preferred spot (<paramref name="preferX"/>,
        /// <paramref name="preferZ"/>, island-local metres) if it is on land and clear of every footprint, else the
        /// nearest such spot on rings <paramref name="step"/> apart round it, each ring tried from the front (-z, the
        /// viewer's side, so the shrine shows) outward to both sides. False when nowhere within
        /// <see cref="Rings"/> rings will do.
        /// </summary>
        public static bool Place(float preferX, float preferZ, float radius, float step, IReadOnlyList<Footprint> footprints,
                                 Func<float, float, bool> onLand, out float x, out float z)
        {
            x = preferX;
            z = preferZ;
            if (Fits(preferX, preferZ, radius, footprints, onLand)) return true;
            if (!(step > 0f)) return false;
            for (var ring = 1; ring <= Rings; ring++)
            {
                var d = ring * step;
                for (var k = 0; k < PerRing; k++)
                {
                    // 0, +1, -1, +2, -2, ... steps round from the front.
                    var j = (k + 1) / 2 * ((k & 1) == 1 ? 1 : -1);
                    var a = -0.5 * Math.PI + j * (2.0 * Math.PI / PerRing);
                    var cx = preferX + (float)(Math.Cos(a) * d);
                    var cz = preferZ + (float)(Math.Sin(a) * d);
                    if (!Fits(cx, cz, radius, footprints, onLand)) continue;
                    x = cx;
                    z = cz;
                    return true;
                }
            }
            return false;
        }

        /// <summary>On land (when <paramref name="onLand"/> is given) and clear of every footprint.</summary>
        public static bool Fits(float x, float z, float radius, IReadOnlyList<Footprint> footprints, Func<float, float, bool> onLand)
        {
            if (onLand != null && !onLand(x, z)) return false;
            if (footprints == null) return true;
            for (var i = 0; i < footprints.Count; i++)
                if (footprints[i].Overlaps(x, z, radius)) return false;
            return true;
        }
    }
}
