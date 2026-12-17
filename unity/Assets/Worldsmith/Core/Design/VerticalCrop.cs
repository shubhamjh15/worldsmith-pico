// The vertical (9:16) cut's crop of one shot of the 16:9 film: a window the frame's full height and a share of its
// width, slid across to hold what the shot must keep (spans across the frame, 0 at its left edge to 1 at its right),
// with a margin either side, and placed so it cuts as few of the shot's other words as it can. DemoCapture records the
// spans and writes crops.txt from them; capture.yml crops each shot there. Engine-free and tested.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    public static class VerticalCrop
    {
        /// <summary>A hair of the frame's width: edges this close count as touching, not crossing.</summary>
        private const float Hair = 1e-4f;

        /// <summary>A span across the frame, Min to Max (0..1 of its width); Max below Min is nothing.</summary>
        public readonly struct Span
        {
            public readonly float Min;
            public readonly float Max;

            public Span(float min, float max)
            {
                Min = min;
                Max = max;
            }

            /// <summary>Nothing at all: the union of no spans.</summary>
            public static readonly Span None = new Span(1f, 0f);

            public bool Empty => Max < Min;
            public float Width => Empty ? 0f : Max - Min;
            public float Middle => (Min + Max) * 0.5f;

            /// <summary>This span widened to hold <paramref name="other"/> too.</summary>
            public Span With(Span other) =>
                other.Empty ? this : Empty ? other : new Span(Math.Min(Min, other.Min), Math.Max(Max, other.Max));

            /// <summary>The part of this span inside the frame (0..1).</summary>
            public Span InFrame() => Empty ? None : new Span(Math.Max(0f, Min), Math.Min(1f, Max));
        }

        /// <summary>
        /// Whether a window <paramref name="share"/> of the frame wide holds <paramref name="keep"/> (its part in the frame)
        /// with <paramref name="margin"/> to spare either side, as far as the frame allows.
        /// </summary>
        public static bool Fits(Span keep, float share, float margin)
        {
            var need = keep.InFrame();
            if (need.Empty || share <= 0f) return false;
            if (share >= 1f) return true;
            return Math.Min(1f, need.Max + margin) - Math.Max(0f, need.Min - margin) <= share + Hair;
        }

        /// <summary>
        /// The centre (0..1 across the frame) of a window <paramref name="share"/> of the frame wide that stays inside the
        /// frame and holds <paramref name="keep"/> with <paramref name="margin"/> to spare: of all such places, one that cuts
        /// the fewest of <paramref name="others"/> (a span is cut when a window edge falls inside it), and of those the
        /// nearest keep's middle. False when no window holds keep.
        /// </summary>
        public static bool TryCentre(Span keep, float share, float margin, IReadOnlyList<Span> others, out float centre)
        {
            centre = 0.5f;
            if (!Fits(keep, share, margin)) return false;
            if (share >= 1f) return true;
            var need = keep.InFrame();
            var half = share * 0.5f;
            var lo = Math.Max(half, Math.Min(1f, need.Max + margin) - half);
            var hi = Math.Min(1f - half, Math.Max(0f, need.Min - margin) + half);
            if (hi < lo) hi = lo = (lo + hi) * 0.5f; // within a hair: Fits allowed it
            var best = Clamp(need.Middle, lo, hi);
            var bestCuts = Cuts(best, half, others);
            if (bestCuts == 0 || others == null)
            {
                centre = best;
                return true;
            }
            // The count of words cut changes only where a window edge meets a word's edge, so the best place is the
            // middle itself, an end of the range, or a window edge laid on a word's edge.
            Consider(lo, need.Middle, half, others, ref best, ref bestCuts);
            Consider(hi, need.Middle, half, others, ref best, ref bestCuts);
            foreach (var o in others)
            {
                var s = o.InFrame();
                if (s.Empty) continue;
                Consider(Clamp(s.Min + half, lo, hi), need.Middle, half, others, ref best, ref bestCuts);
                Consider(Clamp(s.Max + half, lo, hi), need.Middle, half, others, ref best, ref bestCuts);
                Consider(Clamp(s.Min - half, lo, hi), need.Middle, half, others, ref best, ref bestCuts);
                Consider(Clamp(s.Max - half, lo, hi), need.Middle, half, others, ref best, ref bestCuts);
            }
            centre = best;
            return true;
        }

        /// <summary>How many of <paramref name="others"/> a window centred at <paramref name="c"/> cuts.</summary>
        public static int Cuts(float c, float half, IReadOnlyList<Span> others)
        {
            if (others == null) return 0;
            var n = 0;
            var w0 = c - half;
            var w1 = c + half;
            foreach (var o in others)
            {
                var s = o.InFrame();
                if (s.Empty || s.Width <= Hair) continue;
                if (Inside(w0, s) || Inside(w1, s)) n++;
            }
            return n;
        }

        /// <summary>
        /// The share of <paramref name="what"/> (its part in the frame) inside a window centred at <paramref name="c"/>,
        /// <paramref name="half"/> of the frame wide either side: 1 for nothing to keep or a sliver.
        /// </summary>
        public static float Kept(Span what, float c, float half)
        {
            var s = what.InFrame();
            if (s.Empty || s.Width <= Hair) return 1f;
            var inside = Math.Min(s.Max, c + half) - Math.Max(s.Min, c - half);
            return inside <= 0f ? 0f : Math.Min(1f, inside / s.Width);
        }

        private static void Consider(float c, float middle, float half, IReadOnlyList<Span> others, ref float best, ref int bestCuts)
        {
            var cuts = Cuts(c, half, others);
            if (cuts < bestCuts || (cuts == bestCuts && Math.Abs(c - middle) < Math.Abs(best - middle)))
            {
                best = c;
                bestCuts = cuts;
            }
        }

        private static bool Inside(float edge, Span s) => edge > s.Min + Hair && edge < s.Max - Hair;

        private static float Clamp(float x, float lo, float hi) => x < lo ? lo : x > hi ? hi : x;
    }
}
