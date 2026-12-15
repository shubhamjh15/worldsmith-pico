// Which side of a villager its speech slip hangs on. Usually away from the island's middle, so the slip covers
// shore and not the village; but while something stands in the sky over the island (the paper rainbow), the slip
// takes whichever side covers less of it, so a villager calling out the rainbow never hides it. Positions are
// measured across the viewer's view (along the view's right, in metres or any one unit). Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class SlipSide
    {
        /// <summary>
        /// +1 to hang the slip to the viewer's right of the speaker, -1 to the left. <paramref name="speakerX"/> and
        /// <paramref name="islandX"/> are where the speaker and the island's middle are across the view; the slip runs
        /// <paramref name="slipWidth"/> out from the speaker on its side (plus <paramref name="aside"/>). When
        /// <paramref name="skyHalf"/> is above 0, something stands in the sky from <paramref name="skyX"/> -
        /// <paramref name="skyHalf"/> to <paramref name="skyX"/> + <paramref name="skyHalf"/>: the slip takes the side
        /// that covers less of it, and keeps away from the island's middle only when both sides cover it alike.
        /// </summary>
        public static float Choose(float speakerX, float islandX, float slipWidth, float aside, float skyX, float skyHalf)
        {
            // Away from the island's middle (ties go left, as VillagerView.SpeechSideFor did).
            var usual = islandX - speakerX >= 0f ? -1f : 1f;
            if (!(skyHalf > 0f) || float.IsNaN(skyX)) return usual;
            var w = Math.Max(0f, slipWidth) + Math.Max(0f, aside);
            var right = Overlap(speakerX + Math.Max(0f, aside), speakerX + w, skyX - skyHalf, skyX + skyHalf);
            var left = Overlap(speakerX - w, speakerX - Math.Max(0f, aside), skyX - skyHalf, skyX + skyHalf);
            if (Math.Abs(right - left) <= 1e-6f) return usual;
            return right < left ? 1f : -1f;
        }

        /// <summary>The length the two spans [a0, a1] and [b0, b1] share (0 when they don't meet).</summary>
        public static float Overlap(float a0, float a1, float b0, float b1)
        {
            var lo = Math.Max(Math.Min(a0, a1), Math.Min(b0, b1));
            var hi = Math.Min(Math.Max(a0, a1), Math.Max(b0, b1));
            return Math.Max(0f, hi - lo);
        }
    }
}
