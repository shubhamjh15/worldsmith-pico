// The rainbow that sun after rain leaves over the island: six paper strips in a half circle that ink in one after
// another from the outside, hold while the villagers point at it, then fade. A rainbow is a daylight thing that
// lasts a little while after the rain: it never stands into dusk, and if the village's time is pulled forward
// past it, it goes at once. Timing only; RainbowView draws it.
using System;

namespace Worldsmith.Core.Design
{
    public static class RainbowArc
    {
        /// <summary>The strips' colours, outermost first (SafeColours.Rainbow).</summary>
        public static string[] Bands => SafeColours.Rainbow;

        /// <summary>Seconds until every strip is drawn whole.</summary>
        public const float InkSeconds = 1.5f;
        /// <summary>Seconds one strip takes to sweep from foot to foot.</summary>
        public const float BandSeconds = 0.9f;
        /// <summary>Seconds it stands whole: long enough for the village to see it and say so, short enough to believe.</summary>
        public const float HoldSeconds = 10f;
        public const float FadeSeconds = 1.6f;
        /// <summary>Seconds a rainbow takes to go when it is cut short (dusk, or time pulled forward past it).</summary>
        public const float CutSeconds = 0.5f;
        /// <summary>
        /// How dark the island may be (Daylight's Night, 0 by day to 1 at night) and still hold a rainbow. Past this the
        /// sun is a few degrees off the horizon and the lanterns are coming on: dusk, and no rainbow stands.
        /// </summary>
        public const float DuskNight = 0.15f;

        public static float Lifetime => InkSeconds + HoldSeconds + FadeSeconds;

        /// <summary>Seconds between one strip starting and the next, so the last ends exactly at InkSeconds.</summary>
        public static float Stagger => (InkSeconds - BandSeconds) / Math.Max(1, Bands.Length - 1);

        /// <summary>How much of a strip's half circle is drawn (0 to 1, eased) t seconds after the rainbow began.</summary>
        public static float Drawn(int band, float t)
        {
            var x = Clamp01((t - band * Stagger) / BandSeconds);
            return x * x * (3f - 2f * x);
        }

        /// <summary>How opaque the whole rainbow is t seconds after it began: whole until the fade, then down to 0.</summary>
        public static float Opacity(float t) => 1f - Clamp01((t - InkSeconds - HoldSeconds) / FadeSeconds);

        public static bool Over(float t) => t >= Lifetime;

        /// <summary>Whether the sky can hold a rainbow at this darkness (Daylight's Night): never from dusk on.</summary>
        public static bool SkyAllows(float night) => night < DuskNight;

        /// <summary>
        /// Whether a rainbow standing for <paramref name="villageHours"/> of the village's own clock has outlived itself
        /// at the village's pace (<paramref name="hoursPerSecond"/>): time pulled forward past its whole life. A clock
        /// that ran backwards (a new village) counts too. With no pace known only the backwards clock counts.
        /// </summary>
        public static bool Outlived(float villageHours, float hoursPerSecond)
        {
            if (villageHours < -1e-4f) return true;
            return hoursPerSecond > 0f && villageHours > hoursPerSecond * Lifetime;
        }

        /// <summary>Whether a standing rainbow must go now: dusk has come, or the village's time has run past it.</summary>
        public static bool ShouldCut(float night, float villageHours, float hoursPerSecond) =>
            !SkyAllows(night) || Outlived(villageHours, hoursPerSecond);

        /// <summary>
        /// The opacity of a rainbow t seconds old that was cut short at <paramref name="cutAt"/> seconds (negative: never
        /// cut): its usual hold and fade, but from the cut it goes in <see cref="CutSeconds"/>, whatever was left.
        /// </summary>
        public static float Opacity(float t, float cutAt)
        {
            var usual = Opacity(t);
            if (cutAt < 0f) return usual;
            return Math.Min(usual, 1f - Clamp01((t - cutAt) / CutSeconds));
        }

        /// <summary>Whether a rainbow t seconds old, cut short at <paramref name="cutAt"/> (negative: never), is gone.</summary>
        public static bool Over(float t, float cutAt) => Over(t) || cutAt >= 0f && t >= cutAt + CutSeconds;

        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    }
}
