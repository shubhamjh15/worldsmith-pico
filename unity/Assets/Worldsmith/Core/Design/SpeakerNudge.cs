// Turning a close a little so the one speaking is seen whole. The faith close is framed from across the line between
// the one who asks and the one who answers, and its yaw is chosen before anyone speaks; round 16 (V6, 1:08.4) filmed Tobin,
// rimmed in lantern light while answering, half hidden behind another villager standing nearer the camera. While a speaker
// is rimmed the close turns, a few degrees at a time and no further than MostDegrees, to the nearest yaw from which the
// speaker's body is at most ClearMost hidden and their slip still fits; if none clears, to the one that hides the least,
// as long as it is a real gain (Better). Hidden measures how much of a body (its pieces' rectangles in the view, each
// weighted by its area) stands behind nearer things, with SlipSide's grid. Engine-free and tested; DemoCapture uses it.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    public static class SpeakerNudge
    {
        /// <summary>The yaws tried, this far apart (degrees).</summary>
        public const float StepDegrees = 4f;

        /// <summary>The most the close turns from where it was framed (degrees), either way.</summary>
        public const float MostDegrees = 20f;

        /// <summary>A speaker this share hidden or less is in plain sight.</summary>
        public const float ClearMost = 0.1f;

        /// <summary>A turn that clears nothing is taken only if it hides at least this share less than where the close is.</summary>
        public const float Better = 0.15f;

        /// <summary>
        /// The yaw offset (degrees from the close's own) to turn to: of the offsets StepDegrees apart up to MostDegrees, the
        /// one nearest <paramref name="current"/> (then nearest 0) from which the speaker is clear (hiddenAt at most
        /// ClearMost) and their slip fits (fitsAt); failing that, the fitting offset that hides the least, if it hides
        /// Better less than <paramref name="current"/>; else current (or 0 if current no longer fits). A hidden share that
        /// isn't a number counts as wholly hidden.
        /// </summary>
        public static float Choose(Func<float, float> hiddenAt, Func<float, bool> fitsAt, float current = 0f)
        {
            if (hiddenAt == null) return 0f;
            if (!Finite(current)) current = 0f;
            current = Math.Max(-MostDegrees, Math.Min(MostDegrees, current));
            var offsets = new List<float>();
            var steps = (int)Math.Floor(MostDegrees / StepDegrees + 1e-4f);
            for (var i = -steps; i <= steps; i++) offsets.Add(i * StepDegrees);
            if (!offsets.Contains(current)) offsets.Add(current);
            offsets.Sort((a, b) =>
            {
                var c = Math.Abs(a - current).CompareTo(Math.Abs(b - current));
                return c != 0 ? c : Math.Abs(a).CompareTo(Math.Abs(b));
            });

            float? best = null;
            var bestHidden = float.MaxValue;
            var currentHidden = 1f;
            var currentFits = false;
            foreach (var off in offsets)
            {
                var fits = fitsAt == null || fitsAt(off);
                var hidden = Share(hiddenAt(off));
                if (off == current) { currentHidden = hidden; currentFits = fits; }
                if (!fits) continue;
                if (hidden <= ClearMost) return off;
                if (hidden < bestHidden) { bestHidden = hidden; best = off; }
            }
            if (best != null && bestHidden <= currentHidden - Better) return best.Value;
            return currentFits ? current : 0f;
        }

        /// <summary>
        /// How much of a body is hidden, 0 to 1: each of its pieces (a rectangle in the view and its depth from the eye)
        /// measured against the occluders nearer than it (SlipSide.Hidden), weighted by the piece's area. 0 with no piece.
        /// </summary>
        public static float Hidden(IReadOnlyList<(SlipSide.Box box, float depth)> pieces, IReadOnlyList<SlipSide.Occluder> occluders)
        {
            if (pieces == null || pieces.Count == 0) return 0f;
            double hidden = 0.0, area = 0.0;
            foreach (var (box, depth) in pieces)
            {
                if (!box.Valid || !(box.Area > 0f)) continue;
                hidden += box.Area * (double)SlipSide.Hidden(box, depth, occluders);
                area += box.Area;
            }
            return area > 0.0 ? (float)(hidden / area) : 0f;
        }

        private static float Share(float v) => Finite(v) ? Math.Max(0f, Math.Min(1f, v)) : 1f;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
