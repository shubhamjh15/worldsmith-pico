// Where something the player must read and pinch should float: in the band a seated player looks at without
// lifting their head, a little below eye level, within arm's reach and nearer than the table it is about.
using System;

namespace Worldsmith.Core.Design
{
    public static class ViewBand
    {
        /// <summary>Degrees below eye level: the top and bottom of the comfortable band for reading while seated.</summary>
        public const float Top = 10f, Bottom = 25f;

        /// <summary>A whisper fan never floats nearer than this, or further than this, from the eye (metres).</summary>
        public const float NearestReach = 0.3f, FurthestReach = 0.5f;

        /// <summary>How much of the way from the eye to the villager the fan floats: nearer than them, so it never sinks into the village.</summary>
        public const float TowardSubject = 0.8f;

        /// <summary>
        /// How far from the eye the fan floats: most of the way to the villager it is for, within arm's reach,
        /// and never at or beyond the villager.
        /// </summary>
        public static float Distance(float subjectDistance)
        {
            if (subjectDistance <= 0f) return NearestReach;
            var d = Clamp(subjectDistance * TowardSubject, NearestReach, FurthestReach);
            return Math.Min(d, subjectDistance * 0.95f);
        }

        /// <summary>
        /// The pitch (degrees below eye level) for the middle of something <paramref name="halfHeight"/> degrees tall
        /// (half its height, as seen) that belongs to a subject seen at <paramref name="subjectPitch"/>: just above
        /// the subject with a <paramref name="gap"/>, kept inside the comfortable band [Top, Bottom]. When
        /// <paramref name="ceilingPitch"/> is given (the top of a speech slip already on show), its lower edge stays
        /// above that too, even if that lifts it a little over the band, but never above eye level.
        /// </summary>
        public static float Pitch(float subjectPitch, float halfHeight, float gap, float? ceilingPitch = null)
        {
            halfHeight = Math.Max(0f, halfHeight);
            var want = Clamp(subjectPitch - halfHeight - Math.Max(0f, gap), Top, Bottom);
            if (ceilingPitch.HasValue) want = Math.Min(want, ceilingPitch.Value - halfHeight - Math.Max(0f, gap));
            return Math.Max(halfHeight, want);
        }

        /// <summary>Half of <paramref name="size"/> (metres) as seen from <paramref name="distance"/>, in degrees.</summary>
        public static float HalfAngle(float size, float distance)
        {
            if (distance <= 1e-5f) return 90f;
            return (float)(Math.Atan(Math.Max(0f, size) * 0.5 / distance) * 180.0 / Math.PI);
        }

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
