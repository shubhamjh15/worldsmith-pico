// The rainbow that sun after rain leaves over the island: six paper strips in a half circle that ink in one after
// another from the outside, hold while the villagers point at it, then fade. Timing only; RainbowView draws it.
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
        /// <summary>Seconds it stands whole: long enough for the village to see it and say so.</summary>
        public const float HoldSeconds = 14f;
        public const float FadeSeconds = 1.6f;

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

        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
    }
}
