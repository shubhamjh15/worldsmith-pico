// Where to look for words the world hides: points on the words themselves, line by line, not a grid over their box.
// The film's text check (DemoCapture) draws a sight line from the camera to each point and counts the ones something
// solid stands in front of. Round 11's 5 by 3 grid over a slip's whole text box put its middle row between the two
// lines of a two-line slip and its other rows near the box's rim, so the terrain sat over "re" of "really" for two
// seconds while one point in fifteen was hidden, under the share it allowed. Here every word is sampled at its own
// line's mid-height (halfway between the line's ascender and descender), at its first, middle and last letters, and
// each line also at five points across its own width; and any hidden point counts. Engine-free and tested.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Design
{
    public static class TextCover
    {
        /// <summary>The most sample points on the words that may be hidden: none, on any line.</summary>
        public const int HiddenMost = 0;

        /// <summary>Where each line is also sampled across its own width (from its first letter to its last), as shares.</summary>
        public static readonly float[] Across = { 0.08f, 0.29f, 0.5f, 0.71f, 0.92f };

        /// <summary>Whether words with this many sample points hidden count as hidden behind the world.</summary>
        public static bool TooHidden(int hiddenPoints) => hiddenPoints > HiddenMost;

        /// <summary>One line of laid-out text, in the text's own units: its descender (<see cref="Bottom"/>) and ascender (<see cref="Top"/>).</summary>
        public readonly struct Line
        {
            public readonly float Bottom, Top;
            public Line(float bottom, float top) { Bottom = Math.Min(bottom, top); Top = Math.Max(bottom, top); }
            /// <summary>Halfway between the ascender and the descender: where the line's letters are.</summary>
            public float Mid => (Bottom + Top) * 0.5f;
            public bool Valid => Finite(Bottom) && Finite(Top) && Top > Bottom;
        }

        /// <summary>One laid-out letter: across from <see cref="X0"/> to <see cref="X1"/>, on line <see cref="LineIndex"/>; <see cref="Blank"/> for a space.</summary>
        public readonly struct Glyph
        {
            public readonly float X0, X1;
            public readonly int LineIndex;
            public readonly bool Blank;
            public Glyph(float x0, float x1, int line, bool blank)
            {
                X0 = Math.Min(x0, x1); X1 = Math.Max(x0, x1); LineIndex = line; Blank = blank;
            }
        }

        /// <summary>One word on a line: across from <see cref="X0"/> to <see cref="X1"/>, <see cref="Letters"/> letters long.</summary>
        public readonly struct Word
        {
            public readonly float X0, X1;
            public readonly int Letters, LineIndex;
            public Word(float x0, float x1, int letters, int line)
            {
                X0 = Math.Min(x0, x1); X1 = Math.Max(x0, x1); Letters = Math.Max(1, letters); LineIndex = line;
            }
        }

        /// <summary>A point to test, in the text's own units, and the line it lies on.</summary>
        public readonly struct Point
        {
            public readonly float X, Y;
            public readonly int LineIndex;
            public Point(float x, float y, int line) { X = x; Y = y; LineIndex = line; }
            public override string ToString() => $"({X:F4}, {Y:F4}) on line {LineIndex}";
        }

        /// <summary>
        /// The words in a run of letters: each unbroken run of letters (not blanks) on one line, in order. A letter that
        /// isn't a number, or is on a line below 0, is left out.
        /// </summary>
        public static void Words(IReadOnlyList<Glyph> glyphs, List<Word> into)
        {
            into.Clear();
            if (glyphs == null) return;
            var open = false;
            float x0 = 0f, x1 = 0f;
            int letters = 0, line = -1;
            for (var i = 0; i < glyphs.Count; i++)
            {
                var g = glyphs[i];
                var usable = !g.Blank && g.LineIndex >= 0 && Finite(g.X0) && Finite(g.X1);
                if (open && (!usable || g.LineIndex != line))
                {
                    into.Add(new Word(x0, x1, letters, line));
                    open = false;
                }
                if (!usable) continue;
                if (!open) { open = true; x0 = g.X0; x1 = g.X1; letters = 0; line = g.LineIndex; }
                x0 = Math.Min(x0, g.X0);
                x1 = Math.Max(x1, g.X1);
                letters++;
            }
            if (open) into.Add(new Word(x0, x1, letters, line));
        }

        /// <summary>
        /// The points to test on the words: for every word, at its line's mid-height, the middles of its first, middle and
        /// last letters (as if its letters were of one width); and for every line with words, the <see cref="Across"/>
        /// points from its first letter to its last. A word on a line that isn't in <paramref name="lines"/> is left out.
        /// </summary>
        public static void Points(IReadOnlyList<Line> lines, IReadOnlyList<Word> words, List<Point> into)
        {
            into.Clear();
            if (lines == null || words == null) return;
            for (var l = 0; l < lines.Count; l++)
            {
                if (!lines[l].Valid) continue;
                var y = lines[l].Mid;
                float left = float.MaxValue, right = float.MinValue;
                for (var w = 0; w < words.Count; w++)
                {
                    var word = words[w];
                    if (word.LineIndex != l || !Finite(word.X0) || !Finite(word.X1)) continue;
                    left = Math.Min(left, word.X0);
                    right = Math.Max(right, word.X1);
                    var n = word.Letters;
                    var width = word.X1 - word.X0;
                    var last = -1;
                    for (var s = 0; s < 3; s++)
                    {
                        var k = s == 0 ? 0 : s == 1 ? (n - 1) / 2 : n - 1;
                        if (k == last) continue;
                        into.Add(new Point(word.X0 + width * (k + 0.5f) / n, y, l));
                        last = k;
                    }
                }
                if (right < left) continue;
                foreach (var u in Across) into.Add(new Point(left + (right - left) * u, y, l));
            }
        }

        /// <summary>
        /// Points for words whose letters can't be read (a text not laid out yet): its box, <paramref name="lines"/>
        /// lines of it, each sampled at its middle at the <see cref="Across"/> points.
        /// </summary>
        public static void BoxPoints(float x0, float y0, float x1, float y1, int lines, List<Point> into)
        {
            into.Clear();
            if (!Finite(x0) || !Finite(y0) || !Finite(x1) || !Finite(y1)) return;
            var n = Math.Max(1, lines);
            float bottom = Math.Min(y0, y1), top = Math.Max(y0, y1), left = Math.Min(x0, x1), right = Math.Max(x0, x1);
            for (var l = 0; l < n; l++)
            {
                // Line 0 is the top line, as a text lays its lines out.
                var y = top - (top - bottom) * (l + 0.5f) / n;
                foreach (var u in Across) into.Add(new Point(left + (right - left) * u, y, l));
            }
        }

        /// <summary>What a look at the points found: how many were seen at all, how many hidden, and on how many lines.</summary>
        public readonly struct Tally
        {
            public readonly int Seen, Hidden, LinesHidden, Lines;
            public Tally(int seen, int hidden, int linesHidden, int lines) { Seen = seen; Hidden = hidden; LinesHidden = linesHidden; Lines = lines; }
            /// <summary>The share of the points seen that were hidden (0 when none were seen).</summary>
            public float Share => Seen > 0 ? Hidden / (float)Seen : 0f;
            public bool TooHidden => TextCover.TooHidden(Hidden);
        }

        /// <summary>
        /// Looks at every point (in line order, as <see cref="Points"/> gives them): <paramref name="look"/> gives null for a point off screen (not counted), true for one the
        /// world hides, false for one in plain sight.
        /// </summary>
        public static Tally Count(IReadOnlyList<Point> points, Func<Point, bool?> look)
        {
            if (points == null || look == null) return default;
            int seen = 0, hidden = 0, lines = 0, linesHidden = 0;
            var lastLine = int.MinValue;
            var lineHidden = false;
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (p.LineIndex != lastLine)
                {
                    if (lineHidden) linesHidden++;
                    lineHidden = false;
                    lastLine = p.LineIndex;
                    lines++;
                }
                var r = look(p);
                if (!r.HasValue) continue;
                seen++;
                if (!r.Value) continue;
                hidden++;
                lineHidden = true;
            }
            if (lineHidden) linesHidden++;
            return new Tally(seen, hidden, linesHidden, lines);
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
