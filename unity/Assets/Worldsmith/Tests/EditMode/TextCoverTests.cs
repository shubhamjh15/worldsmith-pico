using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>
    /// The film's text check samples words on their own lines (TextCover), so a box over one word of a two-line slip is
    /// seen; and the slips' own sight lines cross every line of a slip.
    /// </summary>
    public class TextCoverTests
    {
        private const float Letter = 0.01f;

        /// <summary>Lays out lines of text left-aligned, a letter <see cref="Letter"/> wide, line 0 on top.</summary>
        private static (List<TextCover.Line> lines, List<TextCover.Word> words) Layout(float lineHeight, float leading, params string[] text)
        {
            var lines = new List<TextCover.Line>();
            var glyphs = new List<TextCover.Glyph>();
            for (var l = 0; l < text.Length; l++)
            {
                var top = (text.Length - l) * (lineHeight + leading);
                lines.Add(new TextCover.Line(top - lineHeight, top));
                for (var i = 0; i < text[l].Length; i++)
                    glyphs.Add(new TextCover.Glyph(i * Letter, (i + 1) * Letter, l, text[l][i] == ' '));
            }
            var words = new List<TextCover.Word>();
            TextCover.Words(glyphs, words);
            return (lines, words);
        }

        private static TextCover.Tally Under(List<TextCover.Point> points, float x0, float y0, float x1, float y1) =>
            TextCover.Count(points, p => p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1);

        [Test]
        public void ABoxOverTheBottomLeftWordOfATwoLineSlipCountsAsHidden()
        {
            // Round 11's film: the island's top tier over "re" of "really" on a two-line slip, for two seconds, passed.
            var (lines, words) = Layout(0.02f, 0f, "It happened! It", "really happened!");
            var points = new List<TextCover.Point>();
            TextCover.Points(lines, words, points);
            // The terrain rises over the bottom line's first word, "really" (x 0 to 0.06, the bottom line 0 to 0.02).
            var tally = Under(points, -0.01f, -0.01f, 0.06f, 0.014f);
            Assert.Greater(tally.Hidden, 0, "a point on \"really\" is hidden");
            Assert.IsTrue(tally.TooHidden);
            Assert.AreEqual(1, tally.LinesHidden, "on the bottom line only");
            Assert.AreEqual(2, tally.Lines);

            // The old 5 by 3 grid over the whole text box let it pass: its middle row ran between the lines, and two points
            // of fifteen on the bottom row were under the 15% it allowed.
            float[] u = { 0.08f, 0.29f, 0.5f, 0.71f, 0.92f }, v = { 0.15f, 0.5f, 0.85f };
            const float boxW = 0.15f, boxH = 0.04f;
            int hidden = 0, middle = 0;
            for (var i = 0; i < u.Length; i++)
                for (var j = 0; j < v.Length; j++)
                {
                    float x = boxW * u[i], y = boxH * v[j];
                    if (x > 0.06f || y > 0.014f) continue;
                    hidden++;
                    if (j == 1) middle++;
                }
            Assert.AreEqual(0, middle);
            Assert.LessOrEqual(hidden / 15f, 0.15f, "the hole the per-line points close");
        }

        [Test]
        public void SmokeOverTheFirstLettersOfALineCountsAsHidden()
        {
            // "Talking about me again, Ilsa?" with a puff over "Ta" (the first two letters).
            var (lines, words) = Layout(0.02f, 0f, "Talking about me again, Ilsa?");
            var points = new List<TextCover.Point>();
            TextCover.Points(lines, words, points);
            Assert.IsTrue(Under(points, -0.005f, 0f, 0.02f, 0.04f).TooHidden);
            // Nothing over the words: nothing hidden.
            var clear = Under(points, 1f, 1f, 2f, 2f);
            Assert.AreEqual(0, clear.Hidden);
            Assert.IsFalse(clear.TooHidden);
            Assert.AreEqual(points.Count, clear.Seen);
        }

        [Test]
        public void EveryPointLiesOnItsWordsLineAndNoneBetweenLines()
        {
            var (lines, words) = Layout(0.016f, 0.004f, "Rest, Kesh.", "The Date Grove", "will keep.");
            var points = new List<TextCover.Point>();
            TextCover.Points(lines, words, points);
            Assert.Greater(points.Count, 0);
            foreach (var p in points)
            {
                var line = lines[p.LineIndex];
                Assert.AreEqual(line.Mid, p.Y, 1e-6f, $"{p} is at its line's mid-height");
                Assert.Greater(p.Y, line.Bottom);
                Assert.Less(p.Y, line.Top);
            }
            // A thin box in the leading between two lines hides no word.
            var gap = lines[0].Bottom - 0.002f;
            Assert.AreEqual(0, Under(points, -1f, gap - 0.0015f, 1f, gap + 0.0015f).Hidden);
            // Every word has a point on it, the shortest too.
            foreach (var w in words)
            {
                var on = 0;
                foreach (var p in points) if (p.LineIndex == w.LineIndex && p.X >= w.X0 && p.X <= w.X1) on++;
                Assert.GreaterOrEqual(on, 1, $"a word at {w.X0:F3} on line {w.LineIndex}");
            }
        }

        [Test]
        public void WordsAreRunsOfLettersOnOneLine()
        {
            var glyphs = new List<TextCover.Glyph>
            {
                new TextCover.Glyph(0f, 1f, 0, false), new TextCover.Glyph(1f, 2f, 0, false), new TextCover.Glyph(2f, 3f, 0, true),
                new TextCover.Glyph(3f, 4f, 0, false), new TextCover.Glyph(0f, 1f, 1, false), new TextCover.Glyph(1f, 2f, 1, false),
                new TextCover.Glyph(float.NaN, 3f, 1, false), new TextCover.Glyph(3f, 4f, 1, false),
            };
            var words = new List<TextCover.Word>();
            TextCover.Words(glyphs, words);
            Assert.AreEqual(4, words.Count);
            Assert.AreEqual(2, words[0].Letters);
            Assert.AreEqual(0f, words[0].X0);
            Assert.AreEqual(2f, words[0].X1);
            Assert.AreEqual(1, words[1].Letters);
            Assert.AreEqual(1, words[2].LineIndex, "a new line starts a new word, without a space");
            Assert.AreEqual(2, words[2].Letters);
            Assert.AreEqual(1, words[3].Letters, "a letter that isn't a number breaks the word");
            TextCover.Words(null, words);
            Assert.AreEqual(0, words.Count);
        }

        [Test]
        public void ATextNotLaidOutIsSampledLineByLineOverItsBox()
        {
            var points = new List<TextCover.Point>();
            TextCover.BoxPoints(0f, 0f, 1f, 0.4f, 2, points);
            Assert.AreEqual(2 * TextCover.Across.Length, points.Count);
            Assert.AreEqual(0.3f, points[0].Y, 1e-6f, "line 0 is the top line");
            Assert.AreEqual(0.1f, points[points.Count - 1].Y, 1e-6f);
            TextCover.BoxPoints(float.NaN, 0f, 1f, 1f, 1, points);
            Assert.AreEqual(0, points.Count);
            Assert.AreEqual(0, TextCover.Count(null, p => true).Seen);
        }

        [Test]
        public void TheSlipsSightLinesCrossEveryLineOfASlip()
        {
            // A slip is its words plus a paper margin all round (VillagerView: 5.5 mm, at least 14 mm tall), and its own
            // sight lines (SlipSide.GridSteps rows up it) must cross each line's letters, not the leading or the margin,
            // whether it holds one, two or three lines, so a slip steps clear of what would hide one line of it.
            const float margin = 0.0055f, least = 0.014f;
            for (var n = 1; n <= 3; n++)
                for (var h = 0.012f; h <= 0.0221f; h += 0.0005f)
                {
                    var paper = System.Math.Max(least, n * h + 2f * margin);
                    var pad = (paper - n * h) * 0.5f;
                    for (var l = 0; l < n; l++)
                    {
                        // Shares of the paper's height, from its bottom.
                        var line = new TextCover.Line((pad + l * h) / paper, (pad + (l + 1) * h) / paper);
                        var from = line.Bottom + 0.2f * (line.Top - line.Bottom);
                        var to = line.Bottom + 0.8f * (line.Top - line.Bottom);
                        var crossed = false;
                        for (var j = 0; j < SlipSide.GridSteps; j++)
                        {
                            var y = SlipSide.GridAt(j, SlipSide.GridSteps);
                            if (y >= from && y <= to) crossed = true;
                        }
                        Assert.IsTrue(crossed, $"line {l} of {n}, {h * 1000f:F1} mm tall, has a sight line through its letters");
                    }
                }
        }
    }
}
