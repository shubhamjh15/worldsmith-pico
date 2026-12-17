// Whether rain is drawn over a speech slip's words. Round 12's film striped "Talking about me again, Ilsa?" with drops for
// 0.2 s and "Listen. Rain on the roofs." for 4 s, and the film's text check passed both: it draws sight lines to the words
// and tests solid paper, and a drop is a particle with no mesh or collider to test. A drop is drawn over the words only
// when two things hold. It is drawn after the slip (Order: the opaque queues before the see-through ones, then sorting
// layer, order in layer and queue; nearer last among equals), since a slip drawn after the rain covers every drop behind
// or in front of it. And it stands between the eye and the words, its streak crossing a word as the eye sees it on the
// slip's own plane (Over). Engine-free and tested; DemoCapture feeds it the live particles and the slip's laid-out words.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    public static class RainOver
    {
        /// <summary>The last render queue drawn with the opaque things; every queue above it is drawn after, see-through.</summary>
        public const int OpaqueLast = 2500;

        /// <summary>
        /// Where a renderer stands in the order things are drawn: its material's render <see cref="Queue"/>, its sorting
        /// layer's place (<see cref="Layer"/>, the layer's value, not its id) and its order in that layer.
        /// </summary>
        public readonly struct Order
        {
            public readonly int Queue, Layer, InLayer;
            public Order(int queue, int layer, int inLayer) { Queue = queue; Layer = layer; InLayer = inLayer; }
            /// <summary>True for a queue drawn with the see-through things, after every opaque one.</summary>
            public bool SeeThrough => Queue > OpaqueLast;
            public override string ToString() => $"queue {Queue}, layer {Layer}, order {InLayer}";
        }

        /// <summary>
        /// Below 0 when <paramref name="a"/> is drawn before <paramref name="b"/>, above 0 after, 0 when nothing but their
        /// distance from the eye decides (see-through things are drawn far to near, so then the nearer is drawn last). As
        /// the render pipeline sorts: the opaque queues first, then by sorting layer, order in layer and queue.
        /// </summary>
        public static int Compare(Order a, Order b)
        {
            if (a.SeeThrough != b.SeeThrough) return a.SeeThrough ? 1 : -1;
            if (a.Layer != b.Layer) return a.Layer.CompareTo(b.Layer);
            if (a.InLayer != b.InLayer) return a.InLayer.CompareTo(b.InLayer);
            return a.Queue.CompareTo(b.Queue);
        }

        /// <summary>
        /// Whether a drop in front of a slip is drawn over it: drawn after the slip, or level with it (then the drop, being
        /// nearer, is drawn last). Round 12's rain (the see-through queue) was drawn after the slips' opaque paper.
        /// </summary>
        public static bool DrawnOver(Order drop, Order slip) => Compare(drop, slip) >= 0;

        /// <summary>A point in the slip's own space: across (<see cref="X"/>), up (<see cref="Y"/>) and out of its plane (<see cref="Z"/>).</summary>
        public readonly struct Point3
        {
            public readonly float X, Y, Z;
            public Point3(float x, float y, float z) { X = x; Y = y; Z = z; }
            public override string ToString() => $"({X:F4}, {Y:F4}, {Z:F4})";
        }

        /// <summary>How far in front of the plane (as a share of the eye's distance from it) a drop must stand to count.</summary>
        public const float InFrontLeast = 1e-4f;

        /// <summary>
        /// The part of a streak from <paramref name="a"/> to <paramref name="b"/> that stands between the eye and the plane
        /// z = <paramref name="plane"/>, as the eye sees it on that plane: from (<paramref name="ax"/>, <paramref name="ay"/>)
        /// to (<paramref name="bx"/>, <paramref name="by"/>). <paramref name="scale"/> is how much larger than the drop
        /// itself that part looks on the plane (at least 1), for its width. False when none of it is between the eye and the
        /// plane (behind the plane, behind the eye) or anything isn't a number.
        /// </summary>
        public static bool Shadow(Point3 eye, Point3 a, Point3 b, float plane, out float ax, out float ay, out float bx, out float by, out float scale)
        {
            ax = ay = bx = by = 0f;
            scale = 1f;
            if (!Finite(eye) || !Finite(a) || !Finite(b) || !Finite(plane)) return false;
            var side = eye.Z - plane;
            if (Math.Abs(side) < 1e-9f) return false;
            var s = side > 0f ? 1f : -1f;
            var far = Math.Abs(side);
            // How far each end stands out in front of the plane, toward the eye: between 0 (on it) and far (at the eye).
            var da = (a.Z - plane) * s;
            var db = (b.Z - plane) * s;
            float lo = far * InFrontLeast, hi = far * (1f - InFrontLeast);
            float t0 = 0f, t1 = 1f;
            if (!ClipAbove(da, db, lo, ref t0, ref t1)) return false;
            if (!ClipAbove(-da, -db, -hi, ref t0, ref t1)) return false;
            var pa = Lerp(a, b, t0);
            var pb = Lerp(a, b, t1);
            if (!Onto(eye, pa, plane, out ax, out ay, out var ka)) return false;
            if (!Onto(eye, pb, plane, out bx, out by, out var kb)) return false;
            scale = Math.Max(1f, Math.Max(ka, kb));
            return true;
        }

        /// <summary>
        /// The first word (its index in <paramref name="words"/>) that the segment from (<paramref name="ax"/>,
        /// <paramref name="ay"/>) to (<paramref name="bx"/>, <paramref name="by"/>), <paramref name="pad"/> wide either side,
        /// crosses: a word's box runs across its letters and up its line, descender to ascender. -1 when it crosses none.
        /// </summary>
        public static int Crossed(float ax, float ay, float bx, float by, float pad, IReadOnlyList<TextCover.Line> lines, IReadOnlyList<TextCover.Word> words)
        {
            if (lines == null || words == null) return -1;
            if (!Finite(ax) || !Finite(ay) || !Finite(bx) || !Finite(by)) return -1;
            pad = Finite(pad) ? Math.Max(0f, pad) : 0f;
            for (var w = 0; w < words.Count; w++)
            {
                var word = words[w];
                if (word.LineIndex < 0 || word.LineIndex >= lines.Count) continue;
                var line = lines[word.LineIndex];
                if (!line.Valid || !Finite(word.X0) || !Finite(word.X1)) continue;
                if (SegmentMeetsBox(ax, ay, bx, by, word.X0 - pad, line.Bottom - pad, word.X1 + pad, line.Top + pad)) return w;
            }
            return -1;
        }

        /// <summary>
        /// The word a streak from <paramref name="a"/> to <paramref name="b"/> (<paramref name="halfWidth"/> wide either side of
        /// its middle, in the slip's units) is seen across from <paramref name="eye"/>, where the part of it in front of the
        /// slip's plane z = <paramref name="plane"/> falls on the words; -1 when it falls on none, or stands behind the plane.
        /// </summary>
        public static int Over(Point3 eye, Point3 a, Point3 b, float halfWidth, float plane, IReadOnlyList<TextCover.Line> lines,
                               IReadOnlyList<TextCover.Word> words)
        {
            if (!Shadow(eye, a, b, plane, out var ax, out var ay, out var bx, out var by, out var scale)) return -1;
            var pad = Finite(halfWidth) ? Math.Max(0f, halfWidth) * scale : 0f;
            return Crossed(ax, ay, bx, by, pad, lines, words);
        }

        // Narrows [t0, t1] (along a to b) to where the value running from va to vb stays above least; false when nowhere.
        private static bool ClipAbove(float va, float vb, float least, ref float t0, ref float t1)
        {
            var above0 = va > least;
            var above1 = vb > least;
            if (above0 && above1) return t0 <= t1;
            if (!above0 && !above1) return false;
            var t = (least - va) / (vb - va);
            if (above0) t1 = Math.Min(t1, t); else t0 = Math.Max(t0, t);
            return t0 <= t1;
        }

        // Where the line from the eye through p meets the plane, and how many times further than p that is.
        private static bool Onto(Point3 eye, Point3 p, float plane, out float x, out float y, out float k)
        {
            x = y = 0f;
            k = 1f;
            var dz = p.Z - eye.Z;
            if (Math.Abs(dz) < 1e-12f) return false;
            k = (plane - eye.Z) / dz;
            if (!(k > 0f) || !Finite(k)) return false;
            x = eye.X + (p.X - eye.X) * k;
            y = eye.Y + (p.Y - eye.Y) * k;
            return Finite(x) && Finite(y);
        }

        // Liang-Barsky: whether the segment from (ax, ay) to (bx, by) meets the box from (x0, y0) to (x1, y1).
        private static bool SegmentMeetsBox(float ax, float ay, float bx, float by, float x0, float y0, float x1, float y1)
        {
            float t0 = 0f, t1 = 1f;
            var dx = bx - ax;
            var dy = by - ay;
            return Clip(-dx, ax - x0, ref t0, ref t1) && Clip(dx, x1 - ax, ref t0, ref t1)
                && Clip(-dy, ay - y0, ref t0, ref t1) && Clip(dy, y1 - ay, ref t0, ref t1);
        }

        private static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (Math.Abs(p) < 1e-12f) return q >= 0f;
            var r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        private static Point3 Lerp(Point3 a, Point3 b, float t) =>
            new Point3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        private static bool Finite(Point3 p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z);
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
