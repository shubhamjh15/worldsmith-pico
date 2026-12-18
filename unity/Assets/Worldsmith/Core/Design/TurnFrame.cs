// The book in the more worlds' turn shots. Round 16's judges (V1, 1:27.5 and 1:31.9) saw a small book adrift on an empty
// desk: 52% of the frame's width, 41% to 93% across and 30% to 70% down, the upper left 40% of the frame bare desk. The
// turn's fit only ever draws back (for the leaf's sweep) and its pan onto the desk carried the book to the right; nothing
// measured the book itself. Now the turn pushes in until the book (its pages' box on screen) is at least LeastWidth of the
// frame's width and its middle sits near the frame's (CentreMostAcross, CentreMostUp), and only then pans for the floor;
// a turn shot with more than MissMost frames short of either fails the film. Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class TurnFrame
    {
        /// <summary>
        /// The least share of the frame's width the book must fill. The judges asked 65%; round 16's second film measured
        /// what the turn can reach while the leaf's whole sweep, the New page tab and the page's words stay in the frame:
        /// 55% to 62% (the push in held short by them on every frame). 55% is the floor that still fails round 16's 52%
        /// book adrift on the desk; the push still aims for AimWidth. Round 19's judges asked for the 65% again: the push in
        /// has held the book at 68% to 70% in every passing film since round 18, so the floor is raised to what was asked.
        /// </summary>
        public const float LeastWidth = 0.65f;
        /// <summary>What the push in aims for: a little over LeastWidth, so the turn's own drift never dips under it.</summary>
        public const float AimWidth = 0.68f;
        /// <summary>How far the book's middle may sit from the frame's middle across, as a share of the frame's width.</summary>
        public const float CentreMostAcross = 0.1f;
        /// <summary>
        /// How far its middle may sit from the frame's middle up or down, as a share of the frame's height: more than across,
        /// since the leaf rises over the book and the frame keeps room above it for the leaf's sweep.
        /// </summary>
        public const float CentreMostUp = 0.22f;
        /// <summary>Frames of a turn shot that may miss (the turn's own drift settling after the cut); more fails the film.</summary>
        public const int MissMost = 3;

        /// <summary>The share of the frame's width between two viewport x's (0 to 1 across); 0 for anything not a number.</summary>
        public static float Width(float xMin, float xMax)
        {
            if (!Finite(xMin) || !Finite(xMax) || xMax <= xMin) return 0f;
            return Math.Min(xMax, 1f) - Math.Max(xMin, 0f) > 0f ? xMax - xMin : 0f;
        }

        /// <summary>Whether a book this wide (a share of the frame's width) is wide enough.</summary>
        public static bool WideEnough(float width) => Finite(width) && width >= LeastWidth - 1e-4f;

        /// <summary>How far a box's middle sits from the frame's, across (x) and up (y), as shares of the frame: signed.</summary>
        public static float OffCentre(float min, float max) => Finite(min) && Finite(max) ? (min + max) * 0.5f - 0.5f : float.NaN;

        /// <summary>Whether a box with these viewport bounds sits near enough the frame's middle.</summary>
        public static bool Centred(float xMin, float xMax, float yMin, float yMax)
        {
            var across = OffCentre(xMin, xMax);
            var up = OffCentre(yMin, yMax);
            return Finite(across) && Finite(up) && Math.Abs(across) <= CentreMostAcross + 1e-4f && Math.Abs(up) <= CentreMostUp + 1e-4f;
        }

        /// <summary>Whether the book's box on screen (viewport bounds, 0 to 1) is wide enough and centred.</summary>
        public static bool Meets(float xMin, float xMax, float yMin, float yMax) =>
            WideEnough(Width(xMin, xMax)) && Centred(xMin, xMax, yMin, yMax);

        /// <summary>
        /// About how far a camera must move straight ahead for something <paramref name="depth"/> ahead of it that fills
        /// <paramref name="width"/> of the frame's width to fill <paramref name="goal"/> of it (its width on screen goes as
        /// one over its depth). 0 when it already does, or for anything not a number or not ahead; never the whole depth.
        /// A first guess: the capture refines it on the real camera.
        /// </summary>
        public static float PushFor(float depth, float width, float goal)
        {
            if (!Finite(depth) || !Finite(width) || !Finite(goal) || depth <= 0f || width <= 0f || goal <= 0f || width >= goal) return 0f;
            return depth * (1f - width / goal);
        }

        /// <summary>
        /// The least share of the frame the book's pages should cover. Round 17's judges measured 11% to 15%: a book 65% of
        /// the frame wide seen from 18 degrees down is a thin sliver under a grey wall, the new sentence writing about
        /// 20 px high. Width alone let the search lie the camera down to make the book wide.
        /// </summary>
        public const float LeastPaper = 0.2f;

        /// <summary>
        /// The share of the frame (0 to 1) a polygon in viewport coordinates covers once clipped to the frame: the book's
        /// pages as a quad, not their box (a box counts the empty corners of a book seen at a slant). 0 for fewer than three
        /// points or anything not a number.
        /// </summary>
        public static float FrameShare(float[] xs, float[] ys)
        {
            if (xs == null || ys == null || xs.Length != ys.Length || xs.Length < 3) return 0f;
            for (var i = 0; i < xs.Length; i++) if (!Finite(xs[i]) || !Finite(ys[i])) return 0f;
            var poly = new System.Collections.Generic.List<(float x, float y)>(xs.Length);
            for (var i = 0; i < xs.Length; i++) poly.Add((xs[i], ys[i]));
            // Sutherland-Hodgman against the frame's four edges.
            poly = Clip(poly, p => p.x, 0f, true);
            poly = Clip(poly, p => p.x, 1f, false);
            poly = Clip(poly, p => p.y, 0f, true);
            poly = Clip(poly, p => p.y, 1f, false);
            if (poly.Count < 3) return 0f;
            var area = 0.0;
            for (var i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                area += (double)a.x * b.y - (double)b.x * a.y;
            }
            return (float)Math.Min(1.0, Math.Abs(area) * 0.5);
        }

        /// <summary>Whether a book covering this share of the frame covers enough of it.</summary>
        public static bool PaperEnough(float share) => Finite(share) && share >= LeastPaper - 1e-4f;

        private static System.Collections.Generic.List<(float x, float y)> Clip(
            System.Collections.Generic.List<(float x, float y)> poly, Func<(float x, float y), float> axis, float edge, bool keepAbove)
        {
            var output = new System.Collections.Generic.List<(float x, float y)>(poly.Count + 4);
            if (poly.Count == 0) return output;
            bool Inside((float x, float y) p) => keepAbove ? axis(p) >= edge : axis(p) <= edge;
            for (var i = 0; i < poly.Count; i++)
            {
                var cur = poly[i];
                var prev = poly[(i + poly.Count - 1) % poly.Count];
                var curIn = Inside(cur);
                var prevIn = Inside(prev);
                if (curIn != prevIn)
                {
                    var t = (edge - axis(prev)) / (axis(cur) - axis(prev));
                    output.Add((prev.x + (cur.x - prev.x) * t, prev.y + (cur.y - prev.y) * t));
                }
                if (curIn) output.Add(cur);
            }
            return output;
        }

        /// <summary>Whether a turn shot with this many frames short of the book's width or centre fails the film.</summary>
        public static bool Fails(int missFrames) => missFrames > MissMost;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
