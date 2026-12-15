using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core.Design;

namespace Worldsmith.Tests
{
    public class InteractionDesignTests
    {
        [Test]
        public void WhisperColoursStayApartForEveryColourVision()
        {
            // 20 is a plainly visible difference; the old green and red ribbons fell to about 13 for deuteranopes.
            Assert.Greater(SafeColours.WorstDifference(SafeColours.Whisper), 20f);
        }

        [Test]
        public void RibbonColoursStayApartForEveryColourVision()
        {
            Assert.Greater(SafeColours.WorstDifference(SafeColours.Ribbons), 20f);
        }

        [Test]
        public void TheOldRedAndGreenRibbonsWereTheProblem()
        {
            // Folio's accent against its "ok" green, the pair the Chronicle ribbon used to make.
            Assert.Less(SafeColours.WorstDifference("#E0472B", "#4F7A4A"), 15f);
        }

        [Test]
        public void SimulationLeavesGreyAlone()
        {
            var grey = SafeColours.Parse("#808080");
            foreach (var v in new[] { ColourVision.Protanopia, ColourVision.Deuteranopia, ColourVision.Tritanopia })
                Assert.Less(SafeColours.DeltaE(grey, SafeColours.Simulate(grey, v)), 1.5f, v.ToString());
        }

        [Test]
        public void ParseRejectsWhatIsNotAColour()
        {
            Assert.Throws<System.FormatException>(() => SafeColours.Parse("blue"));
            Assert.Throws<System.FormatException>(() => SafeColours.Parse(null));
        }

        [TestCase("fisher", Costume.Fisher)]
        [TestCase("smith", Costume.Smith)]
        [TestCase("farmer", Costume.Farmer)]
        [TestCase("grove keeper", Costume.Farmer)]
        [TestCase("lookout", Costume.Lookout)]
        [TestCase("lantern maker", Costume.Lantern)]
        [TestCase("star reader", Costume.StarHat)]
        [TestCase("echo trader", Costume.Trader)]
        [TestCase("lens grinder", Costume.Goggles)]
        [TestCase("keeper of chimes", Costume.Bell)]
        [TestCase("Village Baker", Costume.Baker)]
        public void ShowcaseRolesGetTheirTradesSilhouette(string role, Costume expected)
        {
            Assert.AreEqual(expected, Costumes.For(role));
        }

        [Test]
        public void EveryShowcaseVillageHasDistinctSilhouettes()
        {
            var villages = new[]
            {
                new[] { "fisher", "smith", "farmer", "lookout" },
                new[] { "echo trader", "lens grinder", "keeper of chimes" },
                new[] { "lantern maker", "grove keeper", "star reader" },
            };
            foreach (var roles in villages)
            {
                var seen = new HashSet<Costume>();
                foreach (var r in roles) Assert.IsTrue(seen.Add(Costumes.For(r)), $"{r} looks like a neighbour");
            }
        }

        [Test]
        public void UnknownRolesGetASteadySilhouette()
        {
            Assert.AreEqual(Costumes.For("cloud whisperer"), Costumes.For("cloud whisperer"));
            Assert.AreEqual(Costumes.For(null), Costumes.For(""));
            Assert.DoesNotThrow(() => Costumes.For("   "));
        }
    }
}
