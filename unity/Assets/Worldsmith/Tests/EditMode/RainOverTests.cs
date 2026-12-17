using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>
    /// Rain in front of a slip's words is drawn over them only when it is drawn after the slip (RainOver.Order), and a drop
    /// counts only where its streak, seen from the eye, crosses a word (RainOver.Over). The film's text check uses both, so
    /// round 12's striped "Listen. Rain on the roofs." fails it; and a whole slip may not jump in one frame (SlipMotion).
    /// </summary>
    public class RainOverTests
    {
        private const float Letter = 0.01f;

        /// <summary>Lays out lines of text left-aligned, a letter <see cref="Letter"/> wide, line 0 on top, 0.02 high.</summary>
        private static (List<TextCover.Line> lines, List<TextCover.Word> words) Layout(params string[] text)
        {
            var lines = new List<TextCover.Line>();
            var glyphs = new List<TextCover.Glyph>();
            for (var l = 0; l < text.Length; l++)
            {
                var top = (text.Length - l) * 0.02f;
                lines.Add(new TextCover.Line(top - 0.02f, top));
                for (var i = 0; i < text[l].Length; i++)
                    glyphs.Add(new TextCover.Glyph(i * Letter, (i + 1) * Letter, l, text[l][i] == ' '));
            }
            var words = new List<TextCover.Word>();
            TextCover.Words(glyphs, words);
            return (lines, words);
        }

        private static RainOver.Point3 P(float x, float y, float z) => new RainOver.Point3(x, y, z);

        // The eye a metre in front of the slip's plane (z = 0), level with its words.
        private static readonly RainOver.Point3 Eye = P(0.05f, 0.02f, -1f);

        [Test]
        public void Round12sRainWasDrawnAfterTheSlipsAndNowItIsDrawnUnderThem()
        {
            var rain = new RainOver.Order(3000, 0, 0);
            // Round 12: the slip's paper was opaque (queue 2000) and its words in the see-through queue with the rain.
            Assert.IsTrue(RainOver.DrawnOver(rain, new RainOver.Order(2000, 0, 0)), "opaque paper is drawn before any rain");
            Assert.IsTrue(RainOver.DrawnOver(rain, new RainOver.Order(3000, 0, 0)), "level with the words: the nearer drop is drawn last");
            // Now: the paper and the words after every see-through thing, by queue and by order in layer.
            Assert.IsFalse(RainOver.DrawnOver(rain, new RainOver.Order(3100, 0, 100)), "the slip's paper is drawn after the rain");
            Assert.IsFalse(RainOver.DrawnOver(rain, new RainOver.Order(3101, 0, 101)), "and so are its words");
            Assert.IsFalse(RainOver.DrawnOver(rain, new RainOver.Order(3100, 0, 0)), "a later queue alone is enough");
            Assert.IsFalse(RainOver.DrawnOver(rain, new RainOver.Order(3000, 0, 1)), "so is a later order in the layer");
            // The order in the layer outranks the queue, and the layer outranks both; the opaque queues come first of all.
            Assert.IsTrue(RainOver.DrawnOver(new RainOver.Order(3000, 0, 5), new RainOver.Order(3100, 0, 0)));
            Assert.IsTrue(RainOver.DrawnOver(new RainOver.Order(3000, 1, 0), new RainOver.Order(3100, 0, 100)));
            Assert.IsFalse(RainOver.DrawnOver(new RainOver.Order(2450, 5, 500), new RainOver.Order(2501, 0, 0)));
            Assert.Less(RainOver.Compare(new RainOver.Order(2000, 0, 0), new RainOver.Order(3000, 0, 0)), 0);
            Assert.AreEqual(0, RainOver.Compare(rain, rain));
        }

        [Test]
        public void ADropFallingInFrontOfAWordCrossesIt()
        {
            // "Listen. Rain on the roofs.": drops across "Listen" (x 0 to 0.07, the top line from 0.02 to 0.04).
            var (lines, words) = Layout("Listen. Rain", "on the roofs.");
            // A streak 1.6 cm long falling half way between the eye and the words, in front of "Listen".
            var word = RainOver.Over(Eye, P(0.04f, 0.04f, -0.5f), P(0.04f, 0.024f, -0.5f), 0.0015f, 0f, lines, words);
            Assert.AreEqual(0, word, "seen across \"Listen\"");
            // The same streak just behind the plane is hidden by the slip, whatever is drawn first.
            Assert.AreEqual(-1, RainOver.Over(Eye, P(0.04f, 0.04f, 0.05f), P(0.04f, 0.024f, 0.05f), 0.0015f, 0f, lines, words));
            // And one beside the words falls on bare air.
            Assert.AreEqual(-1, RainOver.Over(Eye, P(0.3f, 0.04f, -0.5f), P(0.3f, 0.024f, -0.5f), 0.0015f, 0f, lines, words));
        }

        [Test]
        public void ADropIsSeenLargerOnThePlaneTheNearerTheEyeItFalls()
        {
            var (lines, words) = Layout("Rain");
            // Near the eye, a short streak beside the word is seen spread across it (from the eye, x 0.05 + 0.25 * 0.01 ...).
            Assert.IsTrue(RainOver.Shadow(Eye, P(0.05f, 0.022f, -0.75f), P(0.05f, 0.018f, -0.75f), 0f, out var ax, out var ay, out var bx, out var by, out var scale));
            Assert.AreEqual(4f, scale, 1e-3f, "a quarter of the way from the eye to the words: four times as large");
            Assert.AreEqual(0.05f, ax, 1e-4f);
            Assert.AreEqual(0.028f, ay, 1e-4f);
            Assert.AreEqual(0.012f, by, 1e-4f);
            Assert.AreEqual(0.05f, bx, 1e-4f);
            // A hair-thin streak between two lines crosses neither; widened by its width it touches both.
            var (two, twoWords) = Layout("Rain on", "the roofs");
            Assert.AreEqual(-1, RainOver.Crossed(0f, 0.0201f, 0.06f, 0.0201f, 0f, two, new List<TextCover.Word>()), "no words, nothing crossed");
            var gapLines = new List<TextCover.Line> { new TextCover.Line(0.024f, 0.04f), new TextCover.Line(0f, 0.016f) };
            Assert.AreEqual(-1, RainOver.Crossed(0f, 0.02f, 0.06f, 0.02f, 0.001f, gapLines, twoWords), "in the gap between the lines");
            Assert.GreaterOrEqual(RainOver.Crossed(0f, 0.02f, 0.06f, 0.02f, 0.005f, gapLines, twoWords), 0, "a wide drop reaches a line");
        }

        [Test]
        public void OnlyThePartOfAStreakInFrontOfTheSlipCounts()
        {
            var (lines, words) = Layout("Rain");
            // A streak that runs from behind the plane to in front of it, its front part beside the word, its back part on it:
            // only the front part is seen in front.
            Assert.AreEqual(-1, RainOver.Over(Eye, P(0.2f, 0.01f, -0.02f), P(0.02f, 0.01f, 0.1f), 0.001f, 0f, lines, words));
            // Its front part across the word: counted.
            Assert.AreEqual(0, RainOver.Over(Eye, P(0.02f, 0.01f, -0.02f), P(0.2f, 0.01f, 0.1f), 0.001f, 0f, lines, words));
            // Behind the eye: not drawn at all.
            Assert.AreEqual(-1, RainOver.Over(Eye, P(0.02f, 0.01f, -1.5f), P(0.02f, 0.03f, -1.5f), 0.001f, 0f, lines, words));
            // Nothing that isn't a number counts.
            Assert.AreEqual(-1, RainOver.Over(Eye, P(float.NaN, 0f, -0.5f), P(0.02f, 0.03f, -0.5f), 0.001f, 0f, lines, words));
            Assert.AreEqual(-1, RainOver.Over(Eye, P(0.02f, 0.01f, -0.5f), P(0.02f, 0.03f, -0.5f), 0.001f, 0f, null, words));
        }

        [Test]
        public void AWholeSlipThatJumpsFortyPercentAcrossTheFrameFailsTheFilm()
        {
            // Round 12's faith answer: from above the volcano to the middle of the frame in one frame (1:09.2).
            var jump = SlipMotion.Step(0.22f, 0.7f, 0.62f, 0.68f, 16f / 9f);
            Assert.AreEqual(0.4f, jump, 0.01f);
            Assert.IsTrue(SlipMotion.Jumps(jump));
            // A slip that follows its speaker a few pixels a frame is steady.
            Assert.IsFalse(SlipMotion.Jumps(SlipMotion.Step(0.5f, 0.5f, 0.505f, 0.503f, 16f / 9f)));
            // Up the frame counts for less of the width in a wide frame: 3% of the height is 1.7% of the width.
            Assert.AreEqual(0.03f * 9f / 16f, SlipMotion.Step(0.5f, 0.5f, 0.5f, 0.53f, 16f / 9f), 1e-5f);
            Assert.IsFalse(SlipMotion.Jumps(SlipMotion.MostShare), "exactly the most is allowed");
            Assert.AreEqual(0f, SlipMotion.Step(float.NaN, 0f, 0f, 0f, 1f));
            Assert.AreEqual(0f, SlipMotion.Step(0f, 0f, 1f, 0f, 0f));
        }
    }
}
