// The shape of one hachure stroke, the ink an old map draws down a hillside (Paper.shader's Hachure draws them, with
// these numbers: keep the two in step). Each stroke down a slope is a pen stroke, not a slot: it starts on a round nib at
// its top, where the pen presses hardest, and narrows to a point at its foot as the pen lifts; it is longer on steeper
// ground, a little longer or shorter than its neighbours, and its ink a shade lighter or darker than theirs, paling a
// little toward the tip as the pen runs dry. Round 22 (V10): strokes of one width and one length, all full dark, read as
// rectangular slots cut in the volcano, not as engraving. Shape only, in shares of a stroke and metres; no engine.
using System;

namespace Worldsmith.Core.Design
{
    public static class HachureStroke
    {
        /// <summary>Strokes down a slope per metre: one starts every 16 mm or so (a stroke and the gap after it).</summary>
        public const float DashesPerMetre = 62f;

        /// <summary>The share of that pitch drawn on the gentlest slope that is inked, and on the steepest (the rest is gap).</summary>
        public const float ShortestShare = 0.5f, LongestShare = 0.9f;

        /// <summary>How much shorter than its slope's length a stroke may be drawn (its own jitter, 0 to 1, times this).</summary>
        public const float LengthJitter = 0.18f;

        /// <summary>The share of a stroke its round nib takes at the top before the stroke reaches its full width.</summary>
        public const float HeadShare = 0.08f;

        /// <summary>How the width falls from the nib to the tip: (1 - t) to this power, fuller than a wedge, so it reads as a line.</summary>
        public const float TipPower = 0.55f;

        /// <summary>The faintest a stroke's ink is against the darkest (its own shade, 0 to 1, picks between them).</summary>
        public const float InkLow = 0.82f;

        /// <summary>How much paler a stroke's ink is at its tip than at its nib.</summary>
        public const float TipPaling = 0.15f;

        /// <summary>A stroke's half-width at its nib, as a share of the hachure spacing: this on a half-lit slope, plus the next in full shade.</summary>
        public const float NibWidthLit = 0.06f, NibWidthShade = 0.2f;

        /// <summary>
        /// The mean of Taper over a whole stroke: where strokes crowd closer than a pixel down the slope, the shader draws
        /// them at this share of the nib's width instead, so a far slope keeps the same tone as a near one.
        /// </summary>
        public const float TaperMean = 0.628f;

        /// <summary>
        /// The share of its pitch a stroke is drawn over (the rest is the gap before the next): longer on steeper ground
        /// (<paramref name="steep"/> 0 on the gentlest slope inked, 1 on the steepest), shortened by its own
        /// <paramref name="jitter"/> (0 to 1). Always leaves a gap.
        /// </summary>
        public static float DrawnShare(float steep, float jitter) =>
            Lerp(ShortestShare, LongestShare, Clamp01(steep)) * (1f - LengthJitter * Clamp01(jitter));

        /// <summary>A stroke's drawn length in metres (DrawnShare of the pitch).</summary>
        public static float DrawnLength(float steep, float jitter) => DrawnShare(steep, jitter) / DashesPerMetre;

        /// <summary>
        /// A stroke's width at <paramref name="t"/> along it (0 at its top, 1 at its tip), as a share of its nib's width: a
        /// round nib over HeadShare, then narrowing to nothing at the tip. Nothing outside 0..1.
        /// </summary>
        public static float Taper(float t)
        {
            if (!(t > 0f) || t >= 1f) return 0f;
            var head = 1f;
            if (t < HeadShare)
            {
                var k = 1f - t / HeadShare;
                head = (float)Math.Sqrt(Math.Max(0f, 1f - k * k));
            }
            return head * (float)Math.Pow(1f - t, TipPower);
        }

        /// <summary>
        /// How dark a stroke's ink is at <paramref name="t"/> along it, 0 to 1: its own <paramref name="shade"/> (0 to 1)
        /// between InkLow and full, paling by TipPaling toward the tip.
        /// </summary>
        public static float Tone(float t, float shade) =>
            Lerp(InkLow, 1f, Clamp01(shade)) * (1f - TipPaling * Clamp01(t));

        /// <summary>A stroke's half-width at its nib as a share of the hachure spacing, for a slope's hachure weight (0 to 1).</summary>
        public static float NibWidth(float weight) => NibWidthLit + NibWidthShade * Clamp01(weight);

        private static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
