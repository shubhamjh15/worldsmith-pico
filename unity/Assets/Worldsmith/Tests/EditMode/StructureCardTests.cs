using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Tests
{
    public class StructureCardTests
    {
        private static VillagerPlan V(string name, string home) => new VillagerPlan { id = name.ToLowerInvariant(), name = name, home = home };

        [Test]
        public void NamesKindAndResidents()
        {
            var s = new StructurePlan { id = "salt-house", kind = "house", name = "Salt House" };
            var text = StructureCard.For(s, new[] { V("Tobin", "salt-house"), V("Mara", "net-house"), V("Pell", "salt-house") });
            Assert.AreEqual("Salt House. Home to Tobin and Pell.", text);
        }

        [Test]
        public void AddsKindWhenNameDoesNotSayIt()
        {
            var s = new StructurePlan { id = "smithy", kind = "Workshop", name = "Obsidian Smithy" };
            Assert.AreEqual("Obsidian Smithy, a workshop.", StructureCard.For(s, null));
        }

        [Test]
        public void ThreeResidentsReadNaturally()
        {
            var s = new StructurePlan { id = "h", kind = "house", name = "Long House" };
            var text = StructureCard.For(s, new[] { V("A", "h"), V("B", "h"), V("C", "h") });
            Assert.AreEqual("Long House. Home to A, B and C.", text);
        }

        [Test]
        public void FallsBackToIdAndHandlesNull()
        {
            Assert.IsNull(StructureCard.For(null, null));
            Assert.AreEqual("well.", StructureCard.For(new StructurePlan { id = "well", kind = "well" }, null));
        }
    }
}
