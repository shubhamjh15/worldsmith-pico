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

        /// <summary>Steps across the frame a window's centre is tried at by TryHold.</summary>
        private const int HoldSteps = 2000;

        /// <summary>
        /// The centre of a window <paramref name="share"/> of the frame wide, inside the frame, that holds
        /// <paramref name="must"/> whole (with <paramref name="margin"/> to spare where it can), keeps at least
        /// <paramref name="least"/> of every span in <paramref name="held"/> (the island's span in each frame of a shot), and
        /// cuts none of <paramref name="others"/> in half: each is kept whole or left out whole. Of those places, the one
        /// nearest the middle of all of <paramref name="held"/> (a crop centred on the island). False when held is empty or
        /// no window does all of it. A book wide whose page words and island can't share a window is cropped round the
        /// island this way, the page's prose let go whole.
        /// </summary>
        public static bool TryHold(Span must, IReadOnlyList<Span> held, float least, float share, float margin,
                                   IReadOnlyList<Span> others, out float centre)
        {
            centre = 0.5f;
            if (held == null || held.Count == 0 || share <= 0f) return false;
            var all = Span.None;
            foreach (var h in held) all = all.With(h.InFrame());
            if (all.Empty) return false;
            var half = Math.Min(share, 1f) * 0.5f;
            var target = all.Middle;
            var keep = must.InFrame();
            // First with the margin round what must be kept, then without it (the frame's own edge is margin enough).
            for (var pass = 0; pass < 2; pass++)
            {
                var m = pass == 0 ? margin : 0f;
                var found = false;
                var best = 0f;
                for (var i = 0; i <= HoldSteps; i++)
                {
                    var c = share >= 1f ? 0.5f : half + (1f - 2f * half) * i / HoldSteps;
                    if (!Holds(c, half, keep, m, held, least, others)) continue;
                    if (!found || Math.Abs(c - target) < Math.Abs(best - target))
                    {
                        best = c;
                        found = true;
                    }
                    if (share >= 1f) break;
                }
                // The middle itself, clamped into the frame, where the grid stepped over it.
                var exact = Clamp(target, half, 1f - half);
                if (Holds(exact, half, keep, m, held, least, others) && (!found || Math.Abs(exact - target) <= Math.Abs(best - target)))
                {
                    best = exact;
                    found = true;
                }
                if (found)
                {
                    centre = best;
                    return true;
                }
            }
            return false;
        }

        private static bool Holds(float c, float half, Span keep, float margin, IReadOnlyList<Span> held, float least, IReadOnlyList<Span> others)
        {
            if (!keep.Empty)
            {
                // Whole, the margin wanted only where the frame has room for it.
                if (c - half > Math.Max(0f, keep.Min - margin) + Hair) return false;
                if (c + half < Math.Min(1f, keep.Max + margin) - Hair) return false;
            }
            foreach (var h in held)
                if (Kept(h, c, half) < least - Hair) return false;
            return Cuts(c, half, others) == 0;
        }

        /// <summary>
        /// Whether a window centred at <paramref name="c"/>, <paramref name="half"/> of the frame wide either side, holds
        /// <paramref name="what"/> (its part in the frame) whole: a shot's declared subject (the chronicle's day entries, the
        /// end's name) must be, or the crop has let it go. Nothing to hold is held.
        /// </summary>
        public static bool Whole(Span what, float c, float half)
        {
            var s = what.InFrame();
            if (s.Empty || s.Width <= Hair) return true;
            return c - half <= s.Min + Hair && c + half >= s.Max - Hair;
        }

        /// <summary>
        /// A window <paramref name="share"/> of the frame wide that follows <paramref name="keep"/> frame by frame (a subject
        /// the camera carries across the frame, as the end's draw back carries the name from the middle to the left): its
        /// centre for each frame in <paramref name="centres"/>, holding that frame's keep with <paramref name="margin"/> and
        /// cutting none of that frame's <paramref name="others"/> in half. A frame with nothing to keep holds the window
        /// where the frame before left it (frames before the first kept one, where that one puts it). False when any
        /// frame's keep can't be held so, or no frame has anything to keep.
        /// </summary>
        public static bool TryFollow(IReadOnlyList<Span> keep, IReadOnlyList<IReadOnlyList<Span>> others, float share, float margin,
                                     float[] centres)
        {
            if (keep == null || centres == null || centres.Length < keep.Count || share <= 0f) return false;
            var first = -1;
            for (var i = 0; i < keep.Count; i++)
            {
                var k = keep[i].InFrame();
                if (k.Empty || k.Width <= Hair)
                {
                    centres[i] = float.NaN;
                    continue;
                }
                var o = others != null && i < others.Count ? others[i] : null;
                if (!TryCentre(k, share, margin, o, out var c) || Cuts(c, Math.Min(share, 1f) * 0.5f, o) > 0) return false;
                centres[i] = c;
                if (first < 0) first = i;
            }
            if (first < 0) return false;
            var last = centres[first];
            for (var i = 0; i < keep.Count; i++)
            {
                if (float.IsNaN(centres[i])) centres[i] = last;
                else last = centres[i];
            }
            return true;
        }

        /// <summary>
        /// How tall something <paramref name="tall"/> of the 16:9 frame's height stands in the 9:16 vertical cut, as a share
        /// of its height, when its shot is cropped to a window <paramref name="share"/> of the frame's width (the frame
        /// <paramref name="aspect"/> wide to its height): the window is scaled to the vertical's width, so a 9:16 window
        /// keeps it as tall as in the film, a square one 9/16 of that and the whole frame letterboxed 81/256 of it.
        /// </summary>
        public static float TallInVertical(float tall, float share, float aspect)
        {
            if (share <= 0f || aspect <= 0f) return 0f;
            var window = Math.Max(share, 9f / 16f / aspect); // no window is narrower than 9:16: it fills the height
            return tall * (9f / 16f) / (Math.Min(window, 1f) * aspect);
        }

        /// <summary>One drawn letter of a text: the character, the line it is set on, and its span across the frame.</summary>
        public readonly struct Glyph
        {
            public readonly char Char;
            public readonly int Line;
            public readonly Span Span;

            public Glyph(char c, int line, Span span)
            {
                Char = c;
                Line = line;
                Span = span;
            }
        }

        /// <summary>
        /// The words of a text across the frame, added to <paramref name="into"/>: each run of glyphs, in order, on one line
        /// with no space between them, as one span. A crop may let a page's prose go a word at a time (every word whole or
        /// left out whole) where its whole block would be cut: round 25's living wide letterboxed because no crop round the
        /// island could leave the sentence above it out whole. Glyphs with no width (spaces) end a word and are not one.
        /// </summary>
        public static void Words(IReadOnlyList<Glyph> glyphs, List<Span> into)
        {
            if (glyphs == null || into == null) return;
            var word = Span.None;
            var line = int.MinValue;
            foreach (var g in glyphs)
            {
                var blank = char.IsWhiteSpace(g.Char) || g.Span.Empty;
                if (blank || g.Line != line)
                {
                    if (!word.Empty) into.Add(word);
                    word = Span.None;
                }
                line = g.Line;
                if (!blank) word = word.With(g.Span);
            }
            if (!word.Empty) into.Add(word);
        }

        /// <summary>
        /// How many of <paramref name="things"/> (buildings, figures: each its whole span across the frame, which may run
        /// past the frame's edge) a window centred at <paramref name="c"/> shows only part of: some of it inside the window
        /// and the frame, and some of it past the window's edge or the frame's. A thing the film's own frame cuts is shown
        /// cut by any window that reaches it at that edge, and whole by none.
        /// </summary>
        public static int ShownCut(float c, float half, IReadOnlyList<Span> things)
        {
            if (things == null) return 0;
            var w0 = Math.Max(0f, c - half);
            var w1 = Math.Min(1f, c + half);
            var n = 0;
            foreach (var t in things)
            {
                if (t.Empty || t.Width <= Hair) continue;
                var seen = Math.Min(w1, t.Max) - Math.Max(w0, t.Min);
                if (seen <= Hair) continue;
                if (t.Min < w0 - Hair || t.Max > w1 + Hair) n++;
            }
            return n;
        }

        /// <summary>
        /// A better place for a crop already chosen at <paramref name="centre"/>, <paramref name="share"/> of the frame wide:
        /// of the windows that still hold <paramref name="keep"/> (with <paramref name="margin"/> where the frame has room),
        /// keep at least <paramref name="least"/> of each of <paramref name="held"/> (none: null) and cut none of
        /// <paramref name="others"/>, the one that shows the fewest of <paramref name="things"/> cut (ShownCut), and of those
        /// the nearest the chosen centre. True, with it in <paramref name="better"/>, only when it shows fewer cut than the
        /// chosen place does (round 30's bridge crop cut the island's houses at its edge).
        /// </summary>
        public static bool Nudge(float centre, float share, Span keep, float margin, IReadOnlyList<Span> held, float least,
                                 IReadOnlyList<Span> others, IReadOnlyList<Span> things, out float better)
        {
            better = centre;
            if (things == null || things.Count == 0 || share <= 0f || share >= 1f) return false;
            var half = share * 0.5f;
            var now = ShownCut(centre, half, things);
            if (now == 0) return false;
            var need = keep.InFrame();
            var none = (IReadOnlyList<Span>)Array.Empty<Span>();
            var found = false;
            var bestCuts = now;
            for (var i = 0; i <= HoldSteps; i++)
            {
                var c = half + (1f - 2f * half) * i / HoldSteps;
                if (!Holds(c, half, need, margin, held ?? none, least, others)) continue;
                var cuts = ShownCut(c, half, things);
                if (cuts < bestCuts || (found && cuts == bestCuts && Math.Abs(c - centre) < Math.Abs(better - centre)))
                {
                    better = c;
                    bestCuts = cuts;
                    found = true;
                }
            }
            return found && bestCuts < now;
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
