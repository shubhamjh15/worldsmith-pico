using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Net;

namespace Worldsmith.Tests
{
    public class TickRequestJsonTests
    {
        [Test]
        public void QuoteEscapesControlCharactersAndQuotes()
        {
            Assert.AreEqual("\"a\\\"b\\\\c\\nd\\u0001\"", TickRequestJson.Quote("a\"b\\c\nd\u0001"));
            Assert.AreEqual("\"\"", TickRequestJson.Quote(null));
        }

        [Test]
        public void BuildIncludesEveryVillagerMemoryKey()
        {
            var world = new WorldSpec
            {
                title = "Test \"Isle\"",
                biome = "meadow",
                structures = new List<StructurePlan> { new StructurePlan { id = "well", kind = "well", name = "Well", cell = new Cell(8, 8) } },
                villagers = new List<VillagerPlan>
                {
                    new VillagerPlan { id = "a", name = "A", home = "well" },
                    new VillagerPlan { id = "b", name = "B", home = "well" },
                },
            };
            var sim = new VillageSimulation(world);
            var json = TickRequestJson.Build(sim, new List<string> { "It rained." });

            StringAssert.StartsWith("{\"world\":{\"title\":\"Test \\\"Isle\\\"\"", json);
            StringAssert.Contains("\"recentEvents\":[\"It rained.\"]", json);
            StringAssert.Contains("\"memories\":{\"a\":[", json);
            StringAssert.Contains("\"b\":[", json);
            StringAssert.Contains("\"cell\":{\"x\":8,\"y\":8}", json);
            StringAssert.EndsWith("}}", json);
        }
    }
}
