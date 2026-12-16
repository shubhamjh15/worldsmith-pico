// Which villager the player is looking at, when several stand near the line of sight. Ranked by angle from the
// gaze's axis, not by distance along it: a villager crossing close in front of the eye, a little off the line, must
// not win over the one the eye is on (round 6 gave the "!" to a passer-by at the lens's edge). Angles don't change
// with distance, so the same rule holds at arm's length and at a close camera.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Room;

namespace Worldsmith.Core.Interaction
{
    /// <summary>
    /// Picks the villager under the gaze. Each villager is a short upright segment (feet to the top of the head) with a
    /// body radius; its angle from the gaze is measured to the nearest point of its body (0 when the line of sight
    /// passes through it), and to its middle. Only villagers within <see cref="RadiusDegrees"/> of the line count. The
    /// one with the lowest score (edge angle plus half its middle's angle, so of two the line passes through, the one
    /// it passes nearer the middle of wins) is picked. The villager picked last frame is held unless another is
    /// <see cref="HoldDegrees"/> better, and keeps counting until <see cref="HoldDegrees"/> past the radius, so the pick
    /// doesn't flicker between two neighbours as the eye trembles.
    /// </summary>
    public static class GazePick
    {
        /// <summary>How far off the line of sight (to the nearest point of the body) a villager can be and still be looked at.</summary>
        public const float RadiusDegrees = 2.5f;

        /// <summary>The lead the villager already looked at keeps over a newcomer, and how far past the radius they stay picked.</summary>
        public const float HoldDegrees = 1f;

        /// <summary>The share of the angle to a villager's middle added to the angle to their nearest point.</summary>
        public const float CentreWeight = 0.5f;

        /// <summary>One villager as seen from the eye.</summary>
        public readonly struct Candidate
        {
            public readonly string Id;
            /// <summary>Metres along the line of sight to the point of the body nearest it.</summary>
            public readonly float Along;
            /// <summary>Degrees from the line of sight to the nearest point of the body (0 when the line passes through it).</summary>
            public readonly float EdgeDegrees;
            /// <summary>Degrees from the line of sight to the middle of the body.</summary>
            public readonly float CentreDegrees;
            /// <summary>The point on the body's axis nearest the line of sight: where the look lands.</summary>
            public readonly Vec3 Point;

            public Candidate(string id, float along, float edgeDegrees, float centreDegrees, Vec3 point)
            {
                Id = id;
                Along = along;
                EdgeDegrees = edgeDegrees;
                CentreDegrees = centreDegrees;
                Point = point;
            }

            /// <summary>Lower is nearer the line of sight.</summary>
            public float Score => EdgeDegrees + CentreWeight * CentreDegrees;
        }

        /// <summary>
        /// Measures a villager standing from <paramref name="feet"/> to <paramref name="head"/> with body radius
        /// <paramref name="radius"/>, seen from <paramref name="eye"/> looking along <paramref name="direction"/> (need not
        /// be unit length). False when the villager is wholly behind the eye or the direction is zero.
        /// </summary>
        public static bool Measure(string id, Vec3 eye, Vec3 direction, Vec3 feet, Vec3 head, float radius, out Candidate candidate)
        {
            candidate = default;
            var len = Length(direction);
            if (!(len > 1e-9f)) return false;
            var d = Scale(direction, 1f / len);
            var axis = Sub(head, feet);
            var r = Sub(eye, feet);
            var e = Dot(axis, axis);
            var b = Dot(d, axis);
            var c = Dot(d, r);
            var f = Dot(axis, r);

            // The nearest points of the line of sight (eye + s d, s >= 0) and the body's axis (feet + t axis, t in 0..1).
            float s, t;
            if (e < 1e-12f) { t = 0f; s = Math.Max(0f, -c); }
            else
            {
                var denom = e - b * b; // |d| = 1
                s = denom > 1e-12f ? Math.Max(0f, (b * f - c * e) / denom) : Math.Max(0f, -c);
                t = (b * s + f) / e;
                if (t < 0f) { t = 0f; s = Math.Max(0f, -c); }
                else if (t > 1f) { t = 1f; s = Math.Max(0f, b - c); }
            }
            if (s < 1e-5f) return false; // the body is beside or behind the eye: not something it looks at

            var onBody = Add(feet, Scale(axis, t));
            var onRay = Add(eye, Scale(d, s));
            var off = Length(Sub(onBody, onRay));
            var edge = Degrees(Math.Max(0f, off - Math.Max(0f, radius)), s);

            var middle = Scale(Add(feet, head), 0.5f);
            var toMiddle = Sub(middle, eye);
            var alongMiddle = Dot(toMiddle, d);
            var centre = alongMiddle > 1e-6f ? Degrees(Length(Sub(toMiddle, Scale(d, alongMiddle))), alongMiddle) : 180f;
            candidate = new Candidate(id, s, edge, centre, onBody);
            return true;
        }

        /// <summary>
        /// The index of the villager looked at among <paramref name="candidates"/>, or -1 for none. <paramref name="current"/>
        /// is the id picked last frame (or null), which is held as described on the class.
        /// </summary>
        public static int Choose(IReadOnlyList<Candidate> candidates, string current,
                                 float radiusDegrees = RadiusDegrees, float holdDegrees = HoldDegrees)
        {
            if (candidates == null) return -1;
            var best = -1;
            var bestScore = float.MaxValue;
            var bestAlong = float.MaxValue;
            for (var i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (string.IsNullOrEmpty(c.Id)) continue;
                var held = current != null && c.Id == current;
                var hold = held ? Math.Max(0f, holdDegrees) : 0f;
                if (!(c.EdgeDegrees <= radiusDegrees + hold)) continue;
                var score = c.Score - hold;
                if (score < bestScore - 1e-4f || (Math.Abs(score - bestScore) <= 1e-4f && c.Along < bestAlong))
                {
                    best = i;
                    bestScore = score;
                    bestAlong = c.Along;
                }
            }
            return best;
        }

        /// <summary>
        /// The most candidates <see cref="ChooseVisible"/> tests for sight before it gives up: each test is a physics cast
        /// in the app, and past a handful the gaze is in a crowd where any pick is as good as none.
        /// </summary>
        public const int MaxSightTests = 4;

        /// <summary>
        /// As <see cref="Choose"/>, but only among villagers the eye can actually see: the pick is tested with
        /// <paramref name="hidden"/> (true when a wall, a roof or a hill stands between the eye and that candidate), and a
        /// hidden one is dropped and the choice made again among the rest, so the gaze never lands on a villager standing
        /// behind a house on the axis over a visible one a degree off it. At most <see cref="MaxSightTests"/> candidates
        /// are tested; after that nobody is picked. <paramref name="hidden"/> null tests nothing (the same as Choose).
        /// </summary>
        public static int ChooseVisible(IReadOnlyList<Candidate> candidates, string current, Func<int, bool> hidden,
                                        float radiusDegrees = RadiusDegrees, float holdDegrees = HoldDegrees)
        {
            if (candidates == null) return -1;
            if (hidden == null) return Choose(candidates, current, radiusDegrees, holdDegrees);
            List<Candidate> left = null;   // the candidates still in the running, once one has been dropped
            List<int> index = null;        // their indices in the list given
            for (var test = 0; test < MaxSightTests; test++)
            {
                var pick = left == null ? Choose(candidates, current, radiusDegrees, holdDegrees) : Choose(left, current, radiusDegrees, holdDegrees);
                if (pick < 0) return -1;
                var original = index == null ? pick : index[pick];
                if (!hidden(original)) return original;
                if (left == null)
                {
                    left = new List<Candidate>(candidates.Count);
                    index = new List<int>(candidates.Count);
                    for (var i = 0; i < candidates.Count; i++) { left.Add(candidates[i]); index.Add(i); }
                }
                left.RemoveAt(pick);
                index.RemoveAt(pick);
            }
            return -1;
        }

        private static float Degrees(float off, float along) => (float)(Math.Atan2(off, along) * (180.0 / Math.PI));
        private static Vec3 Add(Vec3 a, Vec3 b) => new Vec3(a.x + b.x, a.y + b.y, a.z + b.z);
        private static Vec3 Sub(Vec3 a, Vec3 b) => new Vec3(a.x - b.x, a.y - b.y, a.z - b.z);
        private static Vec3 Scale(Vec3 a, float k) => new Vec3(a.x * k, a.y * k, a.z * k);
        private static float Dot(Vec3 a, Vec3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        private static float Length(Vec3 a) => (float)Math.Sqrt(Dot(a, a));
    }
}
