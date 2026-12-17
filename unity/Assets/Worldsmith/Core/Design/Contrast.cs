// Contrast between words and the paper they are printed on, as WCAG 2 measures it: the relative luminance of each
// colour (sRGB, 0..1 a channel) and the ratio (lighter + 0.05) / (darker + 0.05), from 1:1 to 21:1. 4.5:1 is the least
// for body text. The film's end measures the last world's name on screen this way (round 24 ended on grey-violet ink at
// about 3.8:1 on the night-greyed page). Engine-free and tested.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    public static class Contrast
    {
        /// <summary>The least ratio for words to read (WCAG 2, AA, normal text).</summary>
        public const float Readable = 4.5f;

        /// <summary>One sRGB channel (0..1) as linear light.</summary>
        public static float Linear(float c)
        {
            c = c < 0f ? 0f : c > 1f ? 1f : c;
            return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f);
        }

        /// <summary>The relative luminance of an sRGB colour (channels 0..1): 0 for black, 1 for white.</summary>
        public static float Luminance(float r, float g, float b) =>
            0.2126f * Linear(r) + 0.7152f * Linear(g) + 0.0722f * Linear(b);

        /// <summary>The contrast ratio of two relative luminances, whichever is lighter: 1 to 21.</summary>
        public static float Ratio(float luminanceA, float luminanceB)
        {
            var hi = Math.Max(luminanceA, luminanceB);
            var lo = Math.Min(luminanceA, luminanceB);
            return (hi + 0.05f) / (lo + 0.05f);
        }

        /// <summary>The contrast ratio of two sRGB colours (channels 0..1).</summary>
        public static float Ratio(float r1, float g1, float b1, float r2, float g2, float b2) =>
            Ratio(Luminance(r1, g1, b1), Luminance(r2, g2, b2));

        /// <summary>The share of a box over printed words taken as ink (its darkest pixels) when measuring them on screen.</summary>
        public const float InkShare = 0.03f;
        /// <summary>The share of the box at or below which the paper is read: the words cover well under a quarter of it.</summary>
        public const float PaperShare = 0.75f;

        /// <summary>
        /// Words measured on screen: the relative luminances of the pixels in a box round them. The ink is the darkest
        /// InkShare of them (the glyphs' solid cores, not their soft edges) and the paper the PaperShare point (above the
        /// words, below any glint); the ratio of the two. False with too few pixels to tell (under 50).
        /// </summary>
        public static bool Measure(IList<float> luminances, out float ratio, out float ink, out float paper)
        {
            ratio = 1f;
            ink = paper = 0f;
            if (luminances == null || luminances.Count < 50) return false;
            var sorted = new List<float>(luminances);
            sorted.Sort();
            ink = At(sorted, InkShare);
            paper = At(sorted, PaperShare);
            ratio = Ratio(ink, paper);
            return true;
        }

        private static float At(List<float> sorted, float share)
        {
            var i = (int)Math.Round(share * (sorted.Count - 1));
            return sorted[i < 0 ? 0 : i >= sorted.Count ? sorted.Count - 1 : i];
        }
    }
}
