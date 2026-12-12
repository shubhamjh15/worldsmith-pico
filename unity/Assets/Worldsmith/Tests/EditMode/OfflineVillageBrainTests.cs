using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    public class OfflineVillageBrainTests
    {
        private static WorldSpec World() => new WorldSpec
        {
            title = "Offline Isle",
            biome = "meadow",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "well", kind = "well", name = "Well", cell = new Cell(8, 8) },
                new StructurePlan { id = "home", kind = "house", name = "Home", cell = new Cell(4, 4) },
                new StructurePlan { id = "farm", kind = "farm", name = "Farm", cell = new Cell(12, 4) },
            },
            villagers = new List<VillagerPlan>
            {
                new VillagerPlan { id = "a", name = "Ada", home = "home", goal = "Grow pumpkins" },
                new VillagerPlan { id = "b", name = "Bo", home = "home", goal = "Fix the roof" },
            },
        };

        [Test]
        public void EveryVillagerGetsOneIntent()
        {
            var sim = new VillageSimulation(World());
            var r = new OfflineVillageBrain().Decide(sim);
            Assert.AreEqual(2, r.intents.Count);
            Assert.AreEqual("a", r.intents[0].villagerId);
            Assert.AreEqual("b", r.intents[1].villagerId);
        }

        [Test]
        public void SameStateGivesSameDecisions()
        {
            var sim = new VillageSimulation(World());
            var first = new OfflineVillageBrain(3).Decide(sim);
            var second = new OfflineVillageBrain(3).Decide(sim);
            for (int i = 0; i < first.intents.Count; i++)
            {
                Assert.AreEqual(first.intents[i].action, second.intents[i].action);
                Assert.AreEqual(first.intents[i].target, second.intents[i].target);
            }
        }

        [Test]
        public void StormsSendEveryoneHome()
        {
            var sim = new VillageSimulation(World());
            var storm = new WorldEvent { day = 1, kind = "storm", description = "Thunder." };
            var r = new OfflineVillageBrain().Decide(sim, storm);
            foreach (var intent in r.intents)
            {
                Assert.AreEqual("flee", intent.action);
                Assert.AreEqual("home", intent.target);
            }
            Assert.AreEqual("Thunder.", r.chronicle);
        }

        [Test]
        public void DecisionsApplyWithoutErrors()
        {
            var sim = new VillageSimulation(World());
            sim.ApplyTick(new OfflineVillageBrain().Decide(sim));
            sim.Advance(2f);
            Assert.AreEqual(2, sim.Villagers.Count);
        }
    }
}
