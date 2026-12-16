// Which side of a villager its speech slip hangs on. Usually away from the island's middle, so the slip covers
// shore and not the village; but while something stands in the sky over the island (the paper rainbow), the slip
// takes whichever side covers less of it, so a villager calling out the rainbow never hides it. Positions are
// measured across the viewer's view (along the view's right, in metres or any one unit). Engine-free and tested.
// Place (below) is the two-dimensional choice: the slip as a rectangle in the view (across and up, as angles), against
// the rainbow's arc (a half ring standing on its feet) and any landmark the line names (a box), trying each side above
// the head and each side low beside the shoulders, and taking the spot that covers least of them.
// A spot the world hides (a house, the volcano, a tree between the eye and the slip) costs what it hides: the view
// measures, for each spot, the share of a small grid over the slip's rectangle that something nearer than the slip
// stands in front of (Hidden), and when every spot is hidden the slip is drawn in along the eye's line until it is in
// front of what hid it (PullToward), the same size and in the same place as the eye sees it.
using System;
using System.Collections.Generic;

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

        /// <summary>The share of an arc's half ring a spot may cover and still count as clear of it.</summary>
        public const float ArcClear = 0.25f;
        /// <summary>What hanging low beside the shoulders costs against hanging above the head (it covers the village).</summary>
        public const float LowCost = 0.08f;
        /// <summary>What climbing over the arc costs (a long thread, the words far from the one saying them).</summary>
        public const float OverCost = 0.12f;
        /// <summary>What the other side costs against the usual one (away from the island's middle).</summary>
        public const float OtherSideCost = 0.04f;
        /// <summary>How much better a new spot must be before a slip that is showing moves to it, so it never flickers.</summary>
        public const float Hysteresis = 0.1f;
        /// <summary>What a spot costs when the world hides all of it (in part, that share of it): more than any other cost.</summary>
        public const float HiddenCost = 1f;
        /// <summary>The share of a slip that may be hidden before it is drawn in toward the eye (PullToward).</summary>
        public const float PullFrom = 0.1f;
        /// <summary>
        /// The grid over a slip's rectangle that sight lines are tested along: this many points each way (the view runs
        /// <see cref="GridAcross"/> across and this many up). Round 11's film hung a two-line slip with its bottom line in
        /// the island's top tier ("re" of "really") and a smoke puff on the first letters of a one-line slip: three rows
        /// up a two-line slip ran through its bottom margin, between its lines and through its top margin, so a word
        /// could be hidden with every sight line clear. Seven rows put at least one through the letters of every line of
        /// a slip of one, two or three lines (TextCover's lines; TextCoverTests checks it), as the film's own text check
        /// samples them.
        /// </summary>
        public const int GridSteps = 7;
        /// <summary>
        /// The view's own sight grid runs this many points across a slip (GridSteps up it). Round 17's film hung a slip on
        /// the volcano's side, and the narrow grey top stood between the 3 by 3 grid's columns (a sixth and a half of the
        /// way across) on a fifth of the words; seven columns leave no gap a peak or a spire fits through.
        /// </summary>
        public const int GridAcross = 7;
        /// <summary>
        /// The least a spot costs as hidden once any sight line to it is blocked: more than Hysteresis and either side's
        /// or hang's cost together, so a slip never stays where the world stands in front of part of its words.
        /// </summary>
        public const float HiddenLeast = 0.25f;

        // The arc's half ring is sampled this finely (angles round it, rings across it) to measure what a slip covers.
        private const int ArcAngles = 48, ArcRings = 4;

        /// <summary>How a slip hangs from its speaker.</summary>
        public enum Hang
        {
            /// <summary>Above the head, to one side: the usual place.</summary>
            Above,
            /// <summary>Low beside the shoulders, its top at the head, clear of the body.</summary>
            Low,
            /// <summary>Climbed over the top of the arc (as far as it may climb), to one side.</summary>
            Over,
        }

        /// <summary>Where a slip hangs (see <see cref="Place"/>): <see cref="Side"/> +1 for the viewer's right of the speaker, -1 for the left.</summary>
        public readonly struct Spot : IEquatable<Spot>
        {
            public readonly float Side;
            public readonly Hang Hang;
            public Spot(float side, Hang hang) { Side = side >= 0f ? 1f : -1f; Hang = hang; }
            public bool Low => Hang == Hang.Low;
            public bool Equals(Spot o) => Side == o.Side && Hang == o.Hang;
            public override bool Equals(object o) => o is Spot s && Equals(s);
            public override int GetHashCode() => (Side > 0f ? 4 : 0) + (int)Hang;
            public override string ToString() => $"{Hang} {(Side > 0f ? "right" : "left")}";
        }

        /// <summary>A rectangle in the view: across (x, to the right) and up (y), in any one unit (angles, say).</summary>
        public readonly struct Box
        {
            public readonly float X0, Y0, X1, Y1;
            public Box(float x0, float y0, float x1, float y1)
            {
                X0 = Math.Min(x0, x1); X1 = Math.Max(x0, x1);
                Y0 = Math.Min(y0, y1); Y1 = Math.Max(y0, y1);
            }
            public float Area => (X1 - X0) * (Y1 - Y0);
            public bool Contains(float x, float y) => x >= X0 && x <= X1 && y >= Y0 && y <= Y1;
            public bool Valid => Finite(X0) && Finite(X1) && Finite(Y0) && Finite(Y1);
        }

        /// <summary>
        /// A rainbow in the view: the middle between its feet (<see cref="FootX"/>, <see cref="FootY"/>) and its outer and
        /// inner radii, standing up from the feet as a half ring.
        /// </summary>
        public readonly struct Arc
        {
            public readonly float FootX, FootY, Outer, Inner;
            public Arc(float footX, float footY, float outer, float inner)
            {
                FootX = footX; FootY = footY;
                Outer = Finite(outer) ? Math.Max(0f, outer) : 0f;
                Inner = Finite(inner) ? Math.Max(0f, Math.Min(Outer, inner)) : 0f;
            }
            public bool Valid => Outer > 0f && Finite(FootX) && Finite(FootY);
            /// <summary>The top of the arc.</summary>
            public float Crown => FootY + Outer;
        }

        /// <summary>
        /// The size of a slip and how it hangs from its speaker, in the view's units: its <see cref="Width"/> and
        /// <see cref="Height"/>; above the head its lower edge is <see cref="Lift"/> over the head top and its near edge
        /// <see cref="Aside"/> to the side; low beside the shoulders its near edge is <see cref="LowAside"/> to the side,
        /// clear of the body; and it may climb at most <see cref="MaxClimb"/> above its usual place to get over an arc.
        /// </summary>
        public readonly struct Slip
        {
            public readonly float Width, Height, Lift, Aside, LowAside, MaxClimb;
            public Slip(float width, float height, float lift, float aside, float lowAside, float maxClimb)
            {
                Width = Pos(width); Height = Pos(height); Lift = Pos(lift); Aside = Pos(aside); LowAside = Pos(lowAside); MaxClimb = Pos(maxClimb);
            }
            private static float Pos(float v) => Finite(v) ? Math.Max(0f, v) : 0f;
        }

        /// <summary>
        /// The rectangle a slip takes at a spot, for a speaker whose head top is at (<paramref name="headX"/>,
        /// <paramref name="headY"/>). Over an arc, the slip's lower edge goes a little over the arc's crown, but never
        /// more than the slip's MaxClimb above where it usually hangs (and never below it).
        /// </summary>
        public static Box Rect(Spot spot, float headX, float headY, Slip slip, Arc? arc = null)
        {
            var near = spot.Low ? slip.LowAside : slip.Aside;
            var x0 = headX + spot.Side * near;
            var x1 = headX + spot.Side * (near + slip.Width);
            var usual = headY + slip.Lift;
            float bottom;
            switch (spot.Hang)
            {
                case Hang.Low: bottom = headY - slip.Height; break;
                case Hang.Over:
                    var over = arc.HasValue && arc.Value.Valid ? arc.Value.Crown + slip.Lift : usual;
                    bottom = Math.Max(usual, Math.Min(usual + slip.MaxClimb, over));
                    break;
                default: bottom = usual; break;
            }
            return new Box(x0, bottom, x1, bottom + slip.Height);
        }

        /// <summary>
        /// The share of the arc's half ring (by area, 0 to 1) that a rectangle covers. 0 for an arc of no size, or for
        /// anything that isn't a number.
        /// </summary>
        public static float ArcCovered(Box box, Arc arc)
        {
            if (!arc.Valid || !box.Valid) return 0f;
            double covered = 0, all = 0;
            for (var r = 0; r < ArcRings; r++)
            {
                var rho = arc.Inner + (arc.Outer - arc.Inner) * (r + 0.5f) / ArcRings;
                for (var a = 0; a < ArcAngles; a++)
                {
                    var theta = Math.PI * (a + 0.5) / ArcAngles;
                    var x = arc.FootX + (float)(Math.Cos(theta) * rho);
                    var y = arc.FootY + (float)(Math.Sin(theta) * rho);
                    all += rho;
                    if (box.Contains(x, y)) covered += rho;
                }
            }
            return all > 0 ? (float)Math.Max(0.0, Math.Min(1.0, covered / all)) : 0f;
        }

        /// <summary>The share of <paramref name="keep"/>'s area (0 to 1) that <paramref name="box"/> covers.</summary>
        public static float BoxCovered(Box box, Box keep)
        {
            if (!box.Valid || !keep.Valid) return 0f;
            var w = Overlap(box.X0, box.X1, keep.X0, keep.X1);
            var h = Overlap(box.Y0, box.Y1, keep.Y0, keep.Y1);
            var area = keep.Area;
            if (!(area > 1e-12f)) return w > 0f && h > 0f ? 1f : 0f;
            return Math.Max(0f, Math.Min(1f, w * h / area));
        }

        /// <summary>
        /// What a spot costs: the share of the arc it covers plus the share of each kept-clear box, plus a little for
        /// hanging low, for climbing over and for leaving the usual side, so with nothing to keep clear the slip stays
        /// above the head on the usual side.
        /// </summary>
        public static float Cost(Spot spot, float usualSide, float headX, float headY, Slip slip, Arc? arc, IReadOnlyList<Box> keep,
                                 Func<Spot, float> hidden = null)
        {
            var rect = Rect(spot, headX, headY, slip, arc);
            var cost = 0f;
            if (arc.HasValue) cost += ArcCovered(rect, arc.Value);
            if (keep != null)
                for (var i = 0; i < keep.Count; i++) cost += BoxCovered(rect, keep[i]);
            if (spot.Hang == Hang.Low) cost += LowCost;
            else if (spot.Hang == Hang.Over) cost += OverCost;
            if (spot.Side != (usualSide >= 0f ? 1f : -1f)) cost += OtherSideCost;
            if (hidden != null) cost += HiddenCost * Share(hidden(spot));
            return cost;
        }

        private static readonly Hang[] Hangs = { Hang.Above, Hang.Low, Hang.Over };

        /// <summary>
        /// Where a speaker's slip hangs: of the six spots (either side; above the head, low beside the shoulders, or
        /// climbed over the arc), the one that covers least of the rainbow's arc (<paramref name="arc"/>, when one
        /// stands) and of each box in <paramref name="keep"/> (a landmark the line names, say), the usual side above the
        /// head when nothing is in the way. A slip already showing at <paramref name="current"/> stays there unless
        /// another spot is better by <see cref="Hysteresis"/>, so a re-check while the speaker walks never makes it
        /// flicker. Positions are in the view (across and up, as angles or any one unit); <paramref name="usualSide"/> is
        /// the side away from the island's middle. Anything that isn't a number leaves the slip where it is (or usual).
        /// <paramref name="hidden"/>, when given, is the share of each spot's slip (0 to 1) that the world hides from the
        /// eye (see <see cref="Hidden"/>): a hidden spot costs <see cref="HiddenCost"/> for all of it, so a slip moves to
        /// a spot the eye can see before any other concern.
        /// </summary>
        public static Spot Place(float usualSide, float headX, float headY, Slip slip, Arc? arc, IReadOnlyList<Box> keep, Spot? current = null,
                                 Func<Spot, float> hidden = null)
        {
            var usual = new Spot(usualSide, Hang.Above);
            if (!Finite(headX) || !Finite(headY)) return current ?? usual;
            var best = usual;
            var bestCost = Cost(usual, usualSide, headX, headY, slip, arc, keep, hidden);
            foreach (var hang in Hangs)
                foreach (var side in new[] { usual.Side, -usual.Side })
                {
                    var spot = new Spot(side, hang);
                    if (spot.Equals(usual)) continue;
                    if (hang == Hang.Over && !(arc.HasValue && arc.Value.Valid)) continue; // nothing to climb over
                    var c = Cost(spot, usualSide, headX, headY, slip, arc, keep, hidden);
                    if (c < bestCost - 1e-6f) { best = spot; bestCost = c; }
                }
            if (current.HasValue && !current.Value.Equals(best))
            {
                var stay = Cost(current.Value, usualSide, headX, headY, slip, arc, keep, hidden);
                if (stay <= bestCost + Hysteresis) return current.Value;
            }
            return best;
        }

        /// <summary>
        /// Where the <paramref name="i"/>th of <see cref="GridSteps"/> sight lines crosses a slip, as a share of its
        /// width (or height): the middles of equal strips, so the edges are tested a little in from the paper's rim.
        /// </summary>
        public static float GridAt(int i) => (Math.Max(0, Math.Min(GridSteps - 1, i)) + 0.5f) / GridSteps;

        /// <summary>The <paramref name="i"/>th of <paramref name="steps"/> sight lines across a slip, as GridAt for any count.</summary>
        public static float GridAt(int i, int steps) => steps > 0 ? (Math.Max(0, Math.Min(steps - 1, i)) + 0.5f) / steps : 0.5f;

        /// <summary>A point of the grid over <paramref name="box"/>: <paramref name="i"/> across, <paramref name="j"/> up.</summary>
        public static void GridPoint(Box box, int i, int j, out float x, out float y)
        {
            x = box.X0 + (box.X1 - box.X0) * GridAt(i);
            y = box.Y0 + (box.Y1 - box.Y0) * GridAt(j);
        }

        /// <summary>A point of a grid of <paramref name="across"/> by <paramref name="up"/> over <paramref name="box"/>.</summary>
        public static void GridPoint(Box box, int i, int j, int across, int up, out float x, out float y)
        {
            x = box.X0 + (box.X1 - box.X0) * GridAt(i, across);
            y = box.Y0 + (box.Y1 - box.Y0) * GridAt(j, up);
        }

        /// <summary>The share of sight lines that something stood in front of: <paramref name="blocked"/> of <paramref name="tried"/>, 0 to 1.</summary>
        public static float Hidden(int blocked, int tried) => tried > 0 ? Math.Max(0f, Math.Min(1f, blocked / (float)tried)) : 0f;

        /// <summary>
        /// What a spot's hidden share counts for in Place: none when no sight line is blocked, else at least HiddenLeast.
        /// </summary>
        public static float HiddenWeight(int blocked, int tried) => blocked > 0 && tried > 0 ? Math.Max(HiddenLeast, Hidden(blocked, tried)) : 0f;

        /// <summary>
        /// The share of a slip at <paramref name="box"/> (in the view), <paramref name="depth"/> from the eye, that the
        /// boxes in <paramref name="occluders"/> hide: those nearer the eye than the slip, tested at the grid's points.
        /// The engine-free form of what the view measures with sight lines.
        /// </summary>
        public static float Hidden(Box box, float depth, IReadOnlyList<Occluder> occluders)
        {
            if (!box.Valid || occluders == null || occluders.Count == 0) return 0f;
            var blocked = 0;
            for (var i = 0; i < GridSteps; i++)
                for (var j = 0; j < GridSteps; j++)
                {
                    GridPoint(box, i, j, out var x, out var y);
                    for (var k = 0; k < occluders.Count; k++)
                    {
                        var o = occluders[k];
                        if (o.Depth < depth && o.Box.Valid && o.Box.Contains(x, y)) { blocked++; break; }
                    }
                }
            return Hidden(blocked, GridSteps * GridSteps);
        }

        /// <summary>Something that may stand between the eye and a slip: its rectangle in the view and its nearest depth from the eye.</summary>
        public readonly struct Occluder
        {
            public readonly Box Box;
            public readonly float Depth;
            public Occluder(Box box, float depth) { Box = box; Depth = Finite(depth) ? depth : float.MaxValue; }
        }

        /// <summary>The nearest a slip may be drawn toward the eye, as a share of where it hangs.</summary>
        public const float PullLeast = 0.3f;

        /// <summary>
        /// When every spot is hidden by more than <see cref="PullFrom"/>, the slip is drawn in toward the eye along the
        /// eye's line through it, scaled by the same share so it looks the same size in the same place: the share (0 to
        /// 1) of its distance <paramref name="distance"/> it is drawn to, so it stands <paramref name="margin"/> in front of
        /// the nearest thing that hid it, <paramref name="nearest"/> from the eye. 1 when nothing hides it (or nothing is
        /// a number); never below <see cref="PullLeast"/>, so a slip never comes up into the face.
        /// </summary>
        public static float PullToward(float distance, float nearest, float margin = 0.01f)
        {
            if (!Finite(distance) || !Finite(nearest) || !(distance > 1e-4f) || nearest >= distance) return 1f;
            var m = Finite(margin) ? Math.Max(0f, margin) : 0f;
            return Math.Max(PullLeast, Math.Min(1f, (nearest - m) / distance));
        }

        private static float Share(float v) => Finite(v) ? Math.Max(0f, Math.Min(1f, v)) : 0f;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>The length the two spans [a0, a1] and [b0, b1] share (0 when they don't meet).</summary>
        public static float Overlap(float a0, float a1, float b0, float b1)
        {
            var lo = Math.Max(Math.Min(a0, a1), Math.Min(b0, b1));
            var hi = Math.Min(Math.Max(a0, a1), Math.Max(b0, b1));
            return Math.Max(0f, hi - lo);
        }
    }
}
