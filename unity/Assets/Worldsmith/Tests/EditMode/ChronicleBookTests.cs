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

        [Test]
        public void TheLastPageHoldsTheNewestEntriesAndTheGiantsDeedInRed()
        {
            var b = new ChronicleBook();
            for (var day = 1; day <= 3; day++)
                for (var i = 0; i < 4; i++)
                    b.Add(day, $"Entry {day}.{i}: the village went about its business near the well and the pier.");
            b.Add(3, "Day 3. It is written: the giant's open palm parted the clouds over the Ash Terraces and raised a rainbow.");
            var pages = b.Paginate();
            var last = pages[pages.Count - 1];
            var text = string.Join(" ", last.Lines);
            StringAssert.Contains("It is written", text);
            StringAssert.Contains("Entry 3.3", text);
            StringAssert.Contains("Entry 3.2", text);
            Assert.IsTrue(last.AccentLines.Count > 0, "the giant's deed is inked in red");
            foreach (var at in last.AccentLines)
                Assert.IsTrue("It is written: the giant's open palm parted the clouds over the Ash Terraces and raised a rainbow.".Contains(last.Lines[at].Trim()), last.Lines[at]);
            Assert.LessOrEqual(last.Used, b.LinesPerPage);
            // Nothing lost: every entry is on some page.
            var all = string.Join(" ", pages.SelectMany(p => p.Lines));
            for (var day = 1; day <= 3; day++) StringAssert.Contains($"Entry {day}.0", all);
        }


        [Test]
        public void TheChronicleOpensOnTheNewestThreeEntriesWithTheGiantsDeed()
        {
            // The book's own page size: 20 characters a line, 9 lines a page.
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 9);
            b.Add(1, "The village woke under the sleeping volcano.");
            b.Add(2, "Clouds parted over the Ash Terraces.", byPlayer: true);
            b.Add(3, "Day 3. It is written: the giant's open palm parted the clouds over the Ash Terraces.");
            b.Add(3, "Tobin and Pell set out to build a bridge.");
            b.Add(3, "The bridge held. They named the new ground Far Table.");
            var plain = b.Paginate();
            var pages = b.Paginate(3);
            var last = pages[pages.Count - 1];
            var text = string.Join(" ", last.Lines);
            StringAssert.Contains("It is written", text);
            StringAssert.Contains("set out to", text);
            StringAssert.Contains("Far Table", text);
            Assert.IsTrue(last.AccentLines.Count > 0, "the giant's deed is in the red ink");
            Assert.LessOrEqual(last.Used, (int)(b.LinesPerPage * ChronicleBook.LastPageStretch));
            // Only the day heading names the day: the tenet's own "Day 3." is not printed again under it.
            Assert.AreEqual(1, last.Lines.Count(l => l.Contains("Day 3")));
            // Every other page keeps to the budget, and nothing is lost.
            for (var i = 0; i < pages.Count - 1; i++) Assert.LessOrEqual(pages[i].Used, b.LinesPerPage);
            var all = string.Join(" ", pages.SelectMany(p => p.Lines));
            StringAssert.Contains("sleeping", all);
            StringAssert.Contains("Clouds parted", all);
            // Without asking for the newest three, the book keeps its strict page budget.
            foreach (var p in plain) Assert.LessOrEqual(p.Used, b.LinesPerPage);
        }

        [Test]
        public void TheFilmsLastPageHoldsTheTenetAndTheTwoNewestEntries()
        {
            // Round 12's film: the chronicle opened on the tenet and one entry; the bridge went to the page before.
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 9);
            b.Add(1, "The village woke under the sleeping volcano.");
            b.Add(1, "Day 1. It is written: the giant's open palm parted the clouds over the Ash Terraces.");
            b.Add(2, "The first catch of the season is shared at the Warm Well.");
            b.Add(3, "The bridge held. They named the new ground Far Table.");
            var pages = b.Paginate(3);
            var last = pages[pages.Count - 1];
            var text = string.Join(" ", last.Lines);
            foreach (var bit in new[] { "It is written", "first catch", "Far Table" }) StringAssert.Contains(bit, text);
            Assert.LessOrEqual(last.Used, (int)(b.LinesPerPage * ChronicleBook.LastPageStretch));
            Assert.That(ChronicleBook.LastPageScale * ChronicleBook.LastPageStretch, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void TheNewestTenetIsOnThePageTheChronicleOpensOnEvenWhenOlder()
        {
            var b = new ChronicleBook(charsPerLine: 20, linesPerPage: 9);
            b.Add(1, "Day 1. It is written: the giant's open palm parted the clouds over the Ash Terraces.");
            b.Add(2, "The first catch of the season is shared at the Warm Well.");
            b.Add(3, "Tobin and Pell set out to build a bridge.");
            b.Add(4, "The village began a bridge across to the next table.");
            b.Add(5, "The bridge held. They named the new ground Far Table.");
            b.Add(5, "Ilsa sang at the well until the lamps were lit.");
            b.Add(5, "Mara mended nets by the dock all evening.");
            var pages = b.Paginate(3);
            var last = pages[pages.Count - 1];
            var text = string.Join(" ", last.Lines);
            StringAssert.Contains("It is written", text);
            StringAssert.Contains("mended nets", text, "the newest entry stays");
            Assert.IsTrue(last.AccentLines.Count > 0, "the tenet is in the red ink");
            Assert.LessOrEqual(last.Used, (int)(b.LinesPerPage * ChronicleBook.LastPageStretch));
            // Under its own day heading, before the newer days.
            Assert.AreEqual(0, last.Headings[0]);
            StringAssert.Contains("Day 1", last.Lines[0]);
            // Nothing is lost or written twice, and the other pages keep their budget.
            var all = string.Join(" ", pages.SelectMany(p => p.Lines));
            foreach (var bit in new[] { "first catch", "set out to", "began a", "Far Table", "Ilsa sang", "mended nets" })
                StringAssert.Contains(bit, all);
            Assert.AreEqual(1, pages.Sum(p => p.Lines.Count(l => l.Contains("It is"))));
            for (var i = 0; i < pages.Count - 1; i++) Assert.LessOrEqual(pages[i].Used, b.LinesPerPage);
            // Laid out plainly, it stays where it was written.
            var plain = b.Paginate();
            StringAssert.DoesNotContain("It is written", string.Join(" ", plain[plain.Count - 1].Lines));
        }

        [Test]
        public void ATenetIsInkedInRed()
        {
            var b = new ChronicleBook();
            b.Add(2, "Day 2. It is written: the giant's lowered hand brings rain.");
            b.Add(2, "Mara went fishing.");
            Assert.IsTrue(b.Entries[0].ByPlayer);
            Assert.IsFalse(b.Entries[1].ByPlayer);
            Assert.IsTrue(ChronicleBook.IsTenet("It is written: x"));
            Assert.IsFalse(ChronicleBook.IsTenet(null));
        }

        [Test]
        public void TheGiantsDeedAFewEntriesBackIsBroughtOntoTheLastPage()
        {
            var b = new ChronicleBook(charsPerLine: 30, linesPerPage: 9);
            b.Add(1, "The village woke.");
            b.Add(1, "Rain fell on the farm.", byPlayer: true);
            b.Add(1, "Ada ran out with a pot.");
            b.Add(1, "Bo laughed at the rain.");
            b.Add(1, "Cy counted the drops.");
            b.Add(1, "The well filled up.");
            var last = b.Paginate(3)[b.Paginate(3).Count - 1];
            var text = string.Join(" ", last.Lines);
            StringAssert.Contains("Rain fell", text);
            StringAssert.Contains("well filled", text);
            Assert.IsTrue(last.AccentLines.Count > 0);
            StringAssert.DoesNotContain("village woke", text);
        }
    }
}
