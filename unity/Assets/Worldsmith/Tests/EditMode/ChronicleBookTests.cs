using System.Linq;
using NUnit.Framework;
using Worldsmith.Core.Chronicle;

namespace Worldsmith.Tests
{
    public class ChronicleBookTests
    {
        [Test]
        public void WrapNeverExceedsTheLineWidth()
        {
            var lines = ChronicleBook.Wrap("The miller argued with the baker about the rain that ruined the harvest", 16);
            Assert.That(lines.All(l => l.Length <= 16));
            Assert.AreEqual("The miller argued with the baker about the rain that ruined the harvest", string.Join(" ", lines));
        }

        [Test]
        public void AnEntryNeverEndsOnOneWordAlone()
        {
            // Greedy wrapping would leave "seven" alone on the last line.
            CollectionAssert.AreEqual(new[] { "one two three", "four five", "six seven" }, ChronicleBook.Wrap("one two three four five six seven", 14));
            // Not when the line before would be left with one word itself, or the pair wouldn't fit.
            CollectionAssert.AreEqual(new[] { "alpha beta", "gamma" }, ChronicleBook.Wrap("alpha beta gamma", 10));
            CollectionAssert.AreEqual(new[] { "aa bb cc", "dddddddd" }, ChronicleBook.Wrap("aa bb cc dddddddd", 8));
            CollectionAssert.AreEqual(new[] { "The bridge held.", "They named the new", "ground Far Table." },
                                      ChronicleBook.Wrap("The bridge held. They named the new ground Far Table.", 20));
        }

        [Test]
        public void VeryLongWordsAreSplit()
        {
            var lines = ChronicleBook.Wrap("aaaaaaaaaaaaaaaaaaaa b", 8);
            CollectionAssert.AreEqual(new[] { "aaaaaaaa", "aaaaaaaa", "aaaa b" }, lines);
        }

        [Test]
        public void SimulationDayPrefixIsStrippedAndRepeatsIgnored()
        {
            var b = new ChronicleBook();
            Assert.IsTrue(b.Add(2, "Day 2. The well ran dry."));
            Assert.IsFalse(b.Add(2, "The well ran dry."), "same line twice in a day");
            Assert.IsFalse(b.Add(2, "   "));
            Assert.AreEqual("The well ran dry.", b.Entries[0].Text);
        }

        [Test]
        public void PagesRespectTheLineBudgetAndKeepHeadingsWithText()
        {
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 5);
            for (int day = 1; day <= 6; day++)
            {
                b.Add(day, $"On day {day} the villagers built something new by the river.");
                b.Add(day, "A giant made it rain.", byPlayer: true);
            }
            var pages = b.Paginate();
            Assert.Greater(pages.Count, 3);
            foreach (var p in pages)
            {
                Assert.LessOrEqual(p.Lines.Count, 5);
                foreach (var h in p.Headings) Assert.Less(h, p.Lines.Count - 1, "heading never ends a page");
            }
            var all = pages.SelectMany(p => p.Lines).ToList();
            Assert.AreEqual(6, all.Where(l => l.StartsWith("Day ")).Distinct().Count());
        }

        [Test]
        public void EveryPageOpensWithItsDayAndEntriesStayWhole()
        {
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 9);
            for (int day = 1; day <= 5; day++)
            {
                b.Add(day, $"On day {day} the mountain coughed and the village swept ash over the terraces.");
                b.Add(day, "A giant made it rain over the farm.", byPlayer: true);
                b.Add(day, "They sang.");
            }
            var pages = b.Paginate();
            var entries = b.Entries.Select(e => ChronicleBook.Wrap(e.Text, 20)).ToList();
            foreach (var p in pages)
            {
                Assert.LessOrEqual(p.Lines.Count, 9);
                Assert.AreEqual(0, p.Headings.FirstOrDefault(), "a page opens with its day");
                Assert.IsTrue(p.Lines[0].StartsWith("Day "));
            }
            // Every entry's lines sit together, in order, on one page.
            foreach (var lines in entries)
            {
                var joined = string.Join("\n", lines);
                Assert.IsTrue(pages.Any(p => string.Join("\n", p.Lines).Contains(joined)), "split entry: " + lines[0]);
            }
        }

        [Test]
        public void AnEntryLongerThanAPageNeverLeavesOneLineAlone()
        {
            var b = new ChronicleBook(charsPerLine: 10, linesPerPage: 5);
            b.Add(1, "one two three four five six seven eight nine ten eleven twelve thirteen fourteen");
            var pages = b.Paginate();
            Assert.Greater(pages.Count, 1);
            foreach (var p in pages)
            {
                Assert.LessOrEqual(p.Lines.Count, 5);
                Assert.IsTrue(p.Lines[0].StartsWith("Day "));
                Assert.Greater(p.Lines.Count, 2, "no page holds a heading and a single line");
            }
        }

        [Test]
        public void PlayerLinesAreMarkedForTheAccentInk()
        {
            var b = new ChronicleBook();
            b.Add(1, "Rain from the sky.", byPlayer: true);
            var page = b.Paginate()[0];
            Assert.AreEqual(new[] { 1 }, page.AccentLines.ToArray());
            Assert.AreEqual(new[] { 0 }, page.Headings.ToArray());
        }

        [Test]
        public void AddedEventFiresForLiveInking()
        {
            var b = new ChronicleBook();
            ChronicleEntry got = null;
            b.Added += e => got = e;
            b.Add(3, "A visitor came.");
            Assert.AreEqual(3, got.Day);
        }

        [Test]
        public void EntriesAndDaysAreSetApartByGapsThatFitTheBudget()
        {
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 10);
            b.Add(2, "The first catch of the season is shared at the Warm Well.");
            b.Add(3, "The bridge held.");
            b.Add(3, "They named the new ground Far Table.");
            var pages = b.Paginate();
            foreach (var p in pages)
            {
                Assert.LessOrEqual(p.Used, 10, "gaps are paid for out of the line budget");
                Assert.IsFalse(p.GapsBefore.Contains(0), "a page never opens with a gap");
                foreach (var h in p.Headings)
                    if (h > 0) Assert.Contains(h, p.GapsBefore, "a day heading after other text has space above it");
                foreach (var start in p.EntryStarts)
                {
                    var afterHeading = p.Headings.Contains(start - 1);
                    if (!afterHeading) Assert.Contains(start, p.GapsBefore, "two entries never touch");
                    else Assert.IsFalse(p.GapsBefore.Contains(start), "an entry sits right under its heading");
                }
            }
            var page = pages[pages.Count - 1];
            var day3 = page.Lines.IndexOf("Day 3");
            Assert.Greater(day3, 0, "both days share the last page");
            Assert.Contains(day3, page.GapsBefore, "Day 2's text and Day 3's heading never touch");
            Assert.AreEqual(3, pages.Sum(p => p.EntryStarts.Count), "every entry starts once");
        }

        [Test]
        public void GapsNeverSplitAnEntryThatFitsAPage()
        {
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 6);
            for (var day = 1; day <= 4; day++)
            {
                b.Add(day, "The well ran dry and the village carried water up from the shore.");
                b.Add(day, "They sang.");
            }
            var pages = b.Paginate();
            foreach (var p in pages) Assert.LessOrEqual(p.Used, 6);
            foreach (var e in b.Entries)
            {
                var joined = string.Join("\n", ChronicleBook.Wrap(e.Text, 20));
                Assert.IsTrue(pages.Any(p => string.Join("\n", p.Lines).Contains(joined)), "split entry: " + e.Text);
            }
        }
    }
}
