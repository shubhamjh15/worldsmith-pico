// Which way a paper doll faces. A doll cut from card reads from the front or the back and turns into a sliver from the
// side, so a villager never faces straight along its walk when that walk runs across the viewer's sight: it faces
// the viewer three-quarter on (or, walking away, shows its back three-quarter on), turned toward where it is going by
// at most MaxOff. When the way it walks swings from toward the viewer to away from them, it does not turn through
// the edge: it flips, its width folding to nothing and opening again the other way round, as a paper figure would.
// Angles are yaw in degrees, measured from the direction that looks straight at the viewer (0: facing the viewer,
// 180: its back to them), positive and negative either way round. Engine-free and tested; VillagerView and the porter use it.
using System;

namespace Worldsmith.Core.Design
{
    public static class DollFacing
    {
        /// <summary>The most a doll turns away from facing the viewer (or from showing them its back), degrees.</summary>
        public const float MaxOff = 40f;

        /// <summary>How much of the walk's angle off the viewer the doll takes, before MaxOff caps it.</summary>
        public const float Blend = 0.5f;

        /// <summary>
        /// The swing past side-on (degrees) before a walk counts as having turned from toward the viewer to away from
        /// them, or back: a doll walking straight across the view keeps whichever side it showed, rather than flipping
        /// to and fro.
        /// </summary>
        public const float Hysteresis = 22f;

        /// <summary>Seconds a flip takes: the width folds to nothing and opens again.</summary>
        public const float FlipSeconds = 0.12f;

        /// <summary>Wraps an angle to -180..180.</summary>
        public static float Wrap(float degrees)
        {
            var a = degrees % 360f;
            if (a > 180f) a -= 360f;
            else if (a <= -180f) a += 360f;
            return a;
        }

        /// <summary>
        /// Updates whether a doll walking at <paramref name="walk"/> (degrees from the viewer) shows its back: it turns
        /// its back once the walk is past side-on by <see cref="Hysteresis"/>, and its front once back the other way by
        /// as much.
        /// </summary>
        public static bool ShowsBack(float walk, bool back)
        {
            var off = Math.Abs(Wrap(walk));
            if (!back && off > 90f + Hysteresis) return true;
            if (back && off < 90f - Hysteresis) return false;
            return back;
        }

        /// <summary>
        /// Where a doll walking at <paramref name="walk"/> faces (degrees from the viewer): toward the viewer, turned a
        /// share of the way along its walk and never more than MaxOff; or, once it walks away (<paramref name="back"/>,
        /// updated here), its back to the viewer, turned along its walk in the same way.
        /// </summary>
        public static float Toward(float walk, ref bool back)
        {
            walk = Wrap(walk);
            back = ShowsBack(walk, back);
            if (!back) return Clamp(walk * Blend, -MaxOff, MaxOff);
            var off = Wrap(walk - 180f);
            return Wrap(180f + Clamp(off * Blend, -MaxOff, MaxOff));
        }

        /// <summary>
        /// Where a doll standing still at <paramref name="current"/> (degrees from the viewer) should face: where it is,
        /// if that is within MaxOff of the viewer or of showing its back; else the nearest such way. A viewer walking
        /// round a standing doll never sees it side-on.
        /// </summary>
        public static float Settle(float current, ref bool back)
        {
            current = Wrap(current);
            back = Math.Abs(current) > 90f;
            if (!back) return Clamp(current, -MaxOff, MaxOff);
            var off = Wrap(current - 180f);
            return Wrap(180f + Clamp(off, -MaxOff, MaxOff));
        }

        /// <summary>How far a facing is from straight at the viewer or straight away from them, degrees (0..90).</summary>
        public static float OffAxis(float facing)
        {
            var a = Math.Abs(Wrap(facing));
            return Math.Min(a, 180f - a);
        }

        /// <summary>
        /// Whether turning from <paramref name="from"/> to <paramref name="to"/> (degrees from the viewer) would pass the
        /// doll's edge to the viewer: the two lie on different sides of side-on. Then it flips instead of turning.
        /// </summary>
        public static bool NeedsFlip(float from, float to)
        {
            var a = Math.Abs(Wrap(from)) > 90f;
            var b = Math.Abs(Wrap(to)) > 90f;
            if (a != b) return true;
            // On the same side but a long way round (a doll left facing past side-on): flip rather than sweep.
            return Math.Abs(Wrap(to - from)) > 2f * MaxOff + 10f;
        }

        /// <summary>
        /// The doll's width during a flip, <paramref name="t"/> seconds in: from whole down to nothing at the half-way
        /// point, where it is turned round, and whole again at the end.
        /// </summary>
        public static float FlipWidth(float t)
        {
            if (t <= 0f || t >= FlipSeconds) return 1f;
            return (float)Math.Abs(Math.Cos(Math.PI * t / FlipSeconds));
        }

        /// <summary>True once a flip <paramref name="t"/> seconds in has reached its half-way point, where the doll turns round.</summary>
        public static bool FlipTurned(float t) => t >= FlipSeconds * 0.5f;

        private static float Clamp(float x, float lo, float hi) => x < lo ? lo : x > hi ? hi : x;
    }
}
