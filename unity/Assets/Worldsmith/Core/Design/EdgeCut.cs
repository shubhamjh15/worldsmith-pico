// Things cut by the frame's edges in a move, and the nudges that clear them. Round 16's judges (V3, 1:30.8 to 1:31.9)
// saw the Glass Reef's push in still bite at three edges: a building at the right, an orange roof at the bottom left, and at
// the end a villager by the bottom and a building by the left. The edge guard measured the bottom but searched without it,
// tried yaw alone, and only warned. Now a box (a building, a villager) is cut by a side, the bottom or the top when more
// than a little of it, and not all of it, is past that edge (OutAcross, OutUpDown, IsCut); the guard tries a small grid of
// nudges (yaw, pitch and a short draw back), nearest the one it holds first (Nudges); and a cut left in a move's last
// LastFrames frames fails the film (FailsAtEnd). Engine-free and tested.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    public static class EdgeCut
    {
        /// <summary>The move's last frames that must cut nothing.</summary>
        public const int LastFrames = 10;
        /// <summary>
        /// What a step of pitch and a step of drawing back cost against a step of yaw when the nudges are ordered: a turn
        /// aside changes the shot least, so it is tried first; a tilt or a draw back comes next.
        /// </summary>
        public const float PitchWeight = 1.5f, BackWeight = 1.5f;

        /// <summary>
        /// The share of a box's width past the frame's left or right edge, the larger: 0 inside, 1 wholly out. Viewport x
        /// runs 0 to 1 across. 0 for a box with no width or anything not a number.
        /// </summary>
        public static float OutAcross(float xMin, float xMax) => Out(xMin, xMax);

        /// <summary>The share of a box's height past the frame's bottom or top edge, the larger, as OutAcross.</summary>
        public static float OutUpDown(float yMin, float yMax) => Out(yMin, yMax);

        /// <summary>Whether a box with this share past an edge is cut there: more than <paramref name="most"/>, and not wholly out.</summary>
        public static bool IsCut(float outShare, float most) => Finite(outShare) && outShare > most && outShare < 1f;

        /// <summary>Whether a box is cut by the frame's bottom rather than its top (the larger share past it).</summary>
        public static bool ByBottom(float yMin, float yMax)
        {
            var size = yMax - yMin;
            if (!Finite(size) || size <= 1e-5f) return false;
            return Clamp01(-yMin / size) >= Clamp01((yMax - 1f) / size);
        }

        /// <summary>Whether a move with this many cut frames in its last LastFrames fails the film.</summary>
        public static bool FailsAtEnd(int cutInLast) => cutInLast > 0;

        /// <summary>A nudge to a move's camera: degrees of yaw aside, degrees of pitch (down), metres drawn back.</summary>
        public readonly struct Nudge
        {
            public readonly float Yaw, Pitch, Back;
            public Nudge(float yaw, float pitch, float back) { Yaw = yaw; Pitch = pitch; Back = back; }
            public override string ToString() => $"yaw {Yaw:+0.0;-0.0}, pitch {Pitch:+0.0;-0.0}, back {Back:F3} m";
        }

        /// <summary>How far a nudge is from another, in steps: yaw steps, and pitch and draw back steps weighted.</summary>
        public static float Cost(Nudge a, Nudge from, float yawStep, float pitchStep, float backStep) =>
            Steps(a.Yaw - from.Yaw, yawStep) + PitchWeight * Steps(a.Pitch - from.Pitch, pitchStep) + BackWeight * Steps(a.Back - from.Back, backStep);

        /// <summary>
        /// Every nudge on the grid (yaw from -yawMost to yawMost by yawStep, pitch likewise, drawn back from 0 to backMost by
        /// backStep), nearest <paramref name="from"/> first (Cost), ties to the smaller nudge, then the earlier on the grid.
        /// A limit of 0 (or a step that isn't positive) keeps that part at 0. <paramref name="from"/> itself comes first when on it.
        /// </summary>
        public static List<Nudge> Nudges(Nudge from, float yawStep, float yawMost, float pitchStep, float pitchMost, float backStep, float backMost)
        {
            var yaws = Grid(yawStep, -yawMost, yawMost);
            var pitches = Grid(pitchStep, -pitchMost, pitchMost);
            var backs = Grid(backStep, 0f, backMost);
            var all = new List<(Nudge n, float cost, float size, int order)>();
            var order = 0;
            foreach (var b in backs)
                foreach (var p in pitches)
                    foreach (var y in yaws)
                    {
                        var n = new Nudge(y, p, b);
                        var size = Cost(n, default, yawStep, pitchStep, backStep);
                        all.Add((n, Cost(n, from, yawStep, pitchStep, backStep), size, order++));
                    }
            all.Sort((a, c) =>
            {
                var k = a.cost.CompareTo(c.cost);
                if (k != 0) return k;
                k = a.size.CompareTo(c.size);
                return k != 0 ? k : a.order.CompareTo(c.order);
            });
            var result = new List<Nudge>(all.Count);
            foreach (var e in all) result.Add(e.n);
            return result;
        }

        private static List<float> Grid(float step, float lo, float hi)
        {
            var values = new List<float>();
            if (!Finite(step) || step <= 0f || !Finite(lo) || !Finite(hi) || hi < lo) { values.Add(0f); return values; }
            var first = (int)Math.Ceiling(lo / step - 1e-4f);
            var last = (int)Math.Floor(hi / step + 1e-4f);
            for (var k = first; k <= last; k++) values.Add(k * step);
            if (values.Count == 0) values.Add(0f);
            return values;
        }

        private static float Steps(float d, float step) => step > 0f && Finite(step) ? Math.Abs(d) / step : 0f;

        private static float Out(float min, float max)
        {
            var size = max - min;
            if (!Finite(size) || size <= 1e-5f) return 0f;
            return Math.Max(Clamp01(-min / size), Clamp01((max - 1f) / size));
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
