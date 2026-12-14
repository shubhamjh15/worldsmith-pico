using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    public class VillageSimulationTests
    {
        private static WorldSpec SampleWorld() => new WorldSpec
        {
            title = "Emberhook Bay",
            biome = "volcanic",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "forge", kind = "workshop", name = "Old Forge", cell = new Cell(4, 5) },
                new StructurePlan { id = "dock", kind = "dock", name = "Ash Pier", cell = new Cell(12, 3) },
            },
            villagers = new List<VillagerPlan>
            {
                new VillagerPlan { id = "mira", name = "Mira", home = "forge" },
                new VillagerPlan { id = "tobi", name = "Tobi", home = "dock" },
            },
            events = new List<WorldEvent> { new WorldEvent { day = 2, kind = "festival", description = "Lantern night." } },
        };

        [Test]
        public void VillageEventsReachTheNextTurnLabelledAsTheVillages()
        {
            var sim = new VillageSimulation(SampleWorld());
            sim.RecordVillageEvent("  They founded the Lowlands. ");
            sim.RecordVillageEvent(" ");
            CollectionAssert.AreEqual(new[] { "Village: They founded the Lowlands." }, sim.DrainRecentEvents());
        }

        [Test]
        public void VillagersStartBesideTheirHome()
        {
            var sim = new VillageSimulation(SampleWorld());
            Assert.AreEqual(1, sim.Find("mira").Cell.Manhattan(new Cell(4, 5)));
        }

        [Test]
        public void WalkIntentReachesTargetStructure()
        {
            var sim = new VillageSimulation(SampleWorld());
            sim.ApplyTick(new TickResponse
            {
                intents = new List<VillagerIntent> { new VillagerIntent { villagerId = "mira", action = "walk", target = "dock", mood = "curious", thought = "Fish?" } },
            });
            Assert.IsTrue(sim.Find("mira").IsMoving);
            sim.Advance(24f);
            Assert.AreEqual(new Cell(12, 3), sim.Find("mira").Cell);
        }

        [Test]
        public void PathfinderRoutesAroundBlockedCells()
        {
            var p = new GridPathfinder();
            for (int y = 0; y < 15; y++) p.SetBlocked(new Cell(5, y), true);
            var path = p.FindPath(new Cell(0, 0), new Cell(10, 0));
            Assert.IsNotEmpty(path);
            Assert.AreEqual(new Cell(10, 0), path[path.Count - 1]);
            foreach (var c in path) Assert.IsFalse(p.IsBlocked(c) && !c.Equals(new Cell(10, 0)));
        }

        [Test]
        public void ScheduledEventFiresOnceOnItsDay()
        {
            var sim = new VillageSimulation(SampleWorld());
            int fired = 0;
            sim.ScheduledEventStarted += _ => fired++;
            sim.Advance(48f);
            Assert.AreEqual(1, fired);
            Assert.That(sim.DrainRecentEvents(), Has.Some.Contains("Lantern night."));
        }

        [Test]
        public void MemoryIsBounded()
        {
            var sim = new VillageSimulation(SampleWorld());
            for (int i = 0; i < 20; i++)
            {
                var target = i % 2 == 0 ? "forge" : "dock";
                sim.ApplyTick(new TickResponse { intents = new List<VillagerIntent> { new VillagerIntent { villagerId = "tobi", action = "rest", target = target } } });
            }
            // Routine days fold into one line each, so twenty turns of the same two things are two memories.
            var memory = sim.Find("tobi").Memory;
            Assert.LessOrEqual(memory.Count, VillageSimulation.MaxMemories);
            CollectionAssert.AreEqual(new[] { "Day 1: rested by the Old Forge (x10).", "Day 1: rested at home (x10)." }, memory);
        }

        [Test]
        public void UnknownTargetsAndVillagersAreIgnored()
        {
            var sim = new VillageSimulation(SampleWorld());
            Assert.DoesNotThrow(() => sim.ApplyTick(new TickResponse
            {
                intents = new List<VillagerIntent>
                {
                    new VillagerIntent { villagerId = "ghost", action = "walk", target = "dock" },
                    new VillagerIntent { villagerId = "tobi", action = "walk", target = "nowhere" },
                },
            }));
            Assert.IsFalse(sim.Find("tobi").IsMoving);
        }

        [Test]
        public void PlayerActionsReachTheNextTurn()
        {
            var sim = new VillageSimulation(SampleWorld());
            sim.RecordPlayerAction("The giant made it rain over the forge");
            var recent = sim.DrainRecentEvents();
            Assert.AreEqual(1, recent.Count);
            Assert.IsEmpty(sim.DrainRecentEvents());
        }
    }
}
