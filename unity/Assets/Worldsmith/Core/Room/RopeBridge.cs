// The shape of the paper rope bridge the village hangs between two surfaces: how many planks, how far it sags, and
// where each plank hangs. Engine-free, so the curve is tested without Unity; the view only places paper on it.
using System;

namespace Worldsmith.Core.Room
{
    public static class RopeBridge
    {
        /// <summary>Centre-to-centre spacing of the planks along the span, metres (a plank is a little less, so gaps show).</summary>
        public const float PlankPitch = 0.024f;
        public const int MinPlanks = 8, MaxPlanks = 26;
        /// <summary>How far the deck sags at its middle, as a share of the span, and its limits in metres.</summary>
        public const float SagShare = 0.07f, MinSag = 0.008f, MaxSag = 0.035f;
        /// <summary>The handrail ropes sag this share of the deck's sag: they hang from posts above the deck's ends.</summary>
        public const float RailSagShare = 0.75f;
        // How round the curve is: a catenary y = cosh(Curve x), x from -1 to 1 along the span.
        private const float Curve = 1.2f;

        /// <summary>Planks across a span of <paramref name="span"/> metres.</summary>
        public static int Planks(float span)
        {
            if (!(span > 0f)) return MinPlanks;
            var n = (int)Math.Round(span / PlankPitch);
            return Math.Max(MinPlanks, Math.Min(MaxPlanks, n));
        }

        /// <summary>The deck's sag at its middle for a span, metres.</summary>
        public static float Sag(float span) => Math.Max(MinSag, Math.Min(MaxSag, Math.Max(0f, span) * SagShare));

        /// <summary>
        /// How far below the straight line between its ends the rope hangs at <paramref name="t"/> (0 at one end,
        /// 1 at the other), metres, as a negative number: a catenary, 0 at both ends and -<paramref name="sag"/> at the middle.
        /// </summary>
        public static float Drop(float t, float sag)
        {
            t = Clamp01(t);
            var c = Math.Cosh(Curve);
            return (float)(sag * (Math.Cosh(Curve * (2.0 * t - 1.0)) - c) / (c - 1.0));
        }

        /// <summary>The rope's slope at <paramref name="t"/>: d(Drop)/dt, metres per whole span (negative going down).</summary>
        public static float Slope(float t, float sag)
        {
            t = Clamp01(t);
            return (float)(sag * 2.0 * Curve * Math.Sinh(Curve * (2.0 * t - 1.0)) / (Math.Cosh(Curve) - 1.0));
        }

        /// <summary>Where plank <paramref name="i"/> of <paramref name="count"/> hangs along the span (0..1): evenly, none at the ends.</summary>
        public static float PlankAt(int i, int count) => count <= 0 ? 0.5f : (Math.Max(0, Math.Min(count - 1, i)) + 0.5f) / count;

        /// <summary>
        /// How far plank <paramref name="i"/> has come in, 0..1, when <paramref name="built"/> (0..1) of the bridge is
        /// done: one after another from the near end, each popping in over <paramref name="pop"/> of the build.
        /// </summary>
        public static float PlankShown(int i, int count, float built, float pop = 0.06f)
        {
            if (count <= 0) return 1f;
            var at = i / (float)count * (1f - pop);
            return pop <= 0f ? (built >= at ? 1f : 0f) : Clamp01((built - at) / pop);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
