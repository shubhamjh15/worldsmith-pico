using NUnit.Framework;
using Worldsmith.Core.Text;

namespace Worldsmith.Tests
{
    public class ModelTextTests
    {
        [Test]
        public void SafeWrapsTextSoTagsShowAsWritten()
        {
            Assert.AreEqual("<noparse><b>Hi</b></noparse>", ModelText.Safe("<b>Hi</b>"));
        }

        [TestCase("</NoParse><size=99>big", "<noparse><size=99>big</noparse>")]
        [TestCase("a</NOPARSE>b</noparse>c", "<noparse>abc</noparse>")]
        public void ClosingTagsInAnyCasingAreRemoved(string raw, string expected)
        {
            Assert.AreEqual(expected, ModelText.Safe(raw));
        }

        [TestCase("</no</noparse>parse><color=red>x")]
        [TestCase("</no</No</noparse>parse>parse><i>x")]
        [TestCase("</NO</nOpArSe>PARSE>")]
        public void NestedBreakOutsCannotFormAClosingTag(string raw)
        {
            var safe = ModelText.Safe(raw);
            StringAssert.StartsWith("<noparse>", safe);
            StringAssert.EndsWith("</noparse>", safe);
            var inner = safe.Substring("<noparse>".Length, safe.Length - "<noparse>".Length - "</noparse>".Length);
            Assert.AreEqual(-1, inner.IndexOf("</noparse>", System.StringComparison.OrdinalIgnoreCase), safe);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void NothingStaysNothing(string raw)
        {
            Assert.AreEqual(raw, ModelText.Safe(raw));
            Assert.AreEqual(raw, ModelText.Plain(raw));
        }

        [Test]
        public void PlainTurnsAngleBracketsIntoGuillemets()
        {
            Assert.AreEqual("‹b›bold‹/b›", ModelText.Plain("<b>bold</b>"));
            Assert.AreEqual("no tags here", ModelText.Plain("no tags here"));
            Assert.AreEqual("a › b", ModelText.Plain("a > b"));
        }

        [Test]
        public void PlainNeverLeavesATag()
        {
            var plain = ModelText.Plain("</noparse><sprite=0><link=\"x\">");
            Assert.AreEqual(-1, plain.IndexOf('<'));
            Assert.AreEqual(-1, plain.IndexOf('>'));
        }
    }
}
