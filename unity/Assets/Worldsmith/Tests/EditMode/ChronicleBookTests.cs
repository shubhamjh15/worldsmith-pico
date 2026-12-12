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
            Assert.AreEqual(6, all.Count(l => l.StartsWith("Day ")));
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
    }
}
