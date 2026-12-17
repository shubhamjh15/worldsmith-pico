using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    /// <summary>A villager's line is held on screen long enough to read (ReadingTime) before a cut may take it away.</summary>
    public class ReadingTimeTests
    {
        private const string RestKesh = "Rest, Kesh. The Date Grove will keep.";

        [Test]
        public void RoundTwelvesLastLineNeedsAboutTwoAndAThirdSeconds()
        {
            // Round 12 cut it after 0.9 s.
            Assert.AreEqual(7, ReadingTime.Words(RestKesh));
            Assert.AreEqual(2.31f, ReadingTime.Seconds(RestKesh), 1e-4);
            Assert.AreEqual(70, ReadingTime.Frames(RestKesh, 30));
            Assert.Greater(ReadingTime.Seconds(RestKesh), 0.9f);
        }

        [Test]
        public void AShortLineStillNeedsTheLeastTime()
        {
            Assert.AreEqual(ReadingTime.Least, ReadingTime.Seconds("Yes."), 1e-6);
            Assert.AreEqual(ReadingTime.Least, ReadingTime.Seconds("Is it lovely?"), 1e-6);
            Assert.AreEqual(45, ReadingTime.Frames("Yes.", 30));
        }

        [Test]
        public void ALongLineNeedsAThirdOfASecondAWord()
        {
            const string line = "Listen. Rain on the roofs, and the well is full again at last.";
            Assert.AreEqual(13, ReadingTime.Words(line));
            Assert.AreEqual(13 * ReadingTime.PerWord, ReadingTime.Seconds(line), 1e-4);
        }

        [Test]
        public void TagsDashesAndSpacesAreNotWords()
        {
            Assert.AreEqual(3, ReadingTime.Words("<i>Talking</i> about  me"));
            Assert.AreEqual(2, ReadingTime.Words("Well \u2014 maybe\u2026"));
            Assert.AreEqual(1, ReadingTime.Words("<color=#123>\u2026Kesh?</color>"));
            Assert.AreEqual(2, ReadingTime.Words("Date-Grove's  keeper"));
        }

        [Test]
        public void NoWordsNeedNoTime()
        {
            Assert.AreEqual(0, ReadingTime.Words(null));
            Assert.AreEqual(0, ReadingTime.Words(""));
            Assert.AreEqual(0, ReadingTime.Words("  \u2014  "));
            Assert.AreEqual(0f, ReadingTime.Seconds("   "));
            Assert.AreEqual(0, ReadingTime.Frames("<b></b>", 30));
        }
    }
}
