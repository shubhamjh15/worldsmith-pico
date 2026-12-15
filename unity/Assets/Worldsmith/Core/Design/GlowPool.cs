// A pool of lantern light on the ground at night, made of stacked tissue: a few see-through paper discs, each
// smaller than the one under it, so where they overlap the light builds up. Each layer's opacity is worked out so
// that the stack, seen from above, falls off smoothly from the lantern outward (brightest at the middle, gone at the
// rim) instead of one flat disc of colour that reads as a patch of sand. Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class GlowPool
    {
        /// <summary>
        /// The layers of a pool of <paramref name="count"/> discs whose stacked opacity peaks at
        /// <paramref name="peak"/> (0..1) in the middle: for each layer, from the widest (index 0) to the smallest, its
        /// diameter as a share of the pool's and its own opacity. The stacked opacity at a share r of the radius follows
        /// peak * (1 - r)^2, taken at the middle of each ring.
        /// </summary>
        public static void Layers(int count, float peak, float[] diameters, float[] alphas)
        {
            if (count <= 0 || diameters == null || alphas == null) return;
            count = Math.Min(count, Math.Min(diameters.Length, alphas.Length));
            peak = Math.Max(0f, Math.Min(0.99f, peak));
            var before = 0f; // the stack's opacity under layer i, from the wider layers alone
            for (var i = 0; i < count; i++)
            {
                var outer = 1f - i / (float)count;          // this layer's radius, as a share of the pool's
                var inner = 1f - (i + 1) / (float)count;    // the next layer's
                var target = Profile(0.5f * (outer + inner), peak);
                diameters[i] = outer;
                // Over the stack so far, this layer must bring the ring between it and the next up to the target.
                var a = before >= 1f ? 0f : 1f - (1f - target) / (1f - before);
                alphas[i] = Math.Max(0f, Math.Min(1f, a));
                before = 1f - (1f - before) * (1f - alphas[i]);
            }
        }

        /// <summary>The stacked opacity wanted at a share <paramref name="r"/> of the radius: peak * (1 - r)^2.</summary>
        public static float Profile(float r, float peak)
        {
            var k = 1f - Math.Max(0f, Math.Min(1f, r));
            return peak * k * k;
        }

        /// <summary>The opacity the stacked layers give at a share <paramref name="r"/> of the radius.</summary>
        public static float StackedAt(float r, int count, float[] diameters, float[] alphas)
        {
            var clear = 1f;
            for (var i = 0; i < count && i < diameters.Length && i < alphas.Length; i++)
                if (r < diameters[i]) clear *= 1f - alphas[i];
            return 1f - clear;
        }
    }
}
