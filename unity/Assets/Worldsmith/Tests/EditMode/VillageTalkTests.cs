using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    /// <summary>Small talk drawn from the villager spoken to: their role, their goal and where they work.</summary>
    public class VillageTalkTests
    {
        private static WorldSpec Dune()
        {
            var worlds = ShowcaseWorlds.Load();
            if (!worlds.TryGetValue("dune-lanterns.json", out var dune)) Assert.Ignore("Showcase folder not found from the test directory.");
            return dune;
        }

        [Test]
        public void AGreetingToTheGroveKeeperIsAboutTheGroveKeepersWork()
        {
            // Round 10's film ended on "Are you all right, Kesh?", said to "the grove keeper who counts water in sips".
            var sim = new VillageSimulation(Dune());
            var kesh = sim.World.villagers.Find(v => v.id == "kesh");
            Assert.AreEqual("Long day for a grove keeper, Kesh?", OfflineVillageBrain.TalkAbout(sim, Temper.Gentle, kesh, 0));
            Assert.AreEqual("Rest, Kesh. The Date Grove will keep.", OfflineVillageBrain.TalkAbout(sim, Temper.Gentle, kesh, 1));
            // "Kesh! You'll save water for the dry week yet!" is nine words, too many for a slip: a plainer line instead,
            // not the same one again.
            Assert.AreEqual("Kesh! Best grove keeper on the island!", OfflineVillageBrain.TalkAbout(sim, Temper.Bold, kesh, 0));
            Assert.AreEqual("Busy day for a grove keeper, Kesh?", OfflineVillageBrain.TalkAbout(sim, Temper.Bold, kesh, 1));
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                for (var pick = 0; pick < 2; pick++)
                {
                    var line = OfflineVillageBrain.TalkAbout(sim, t, kesh, pick);
                    Assert.IsNotNull(line, $"{t} {pick}");
                    StringAssert.Contains("Kesh", line);
                    Assert.IsTrue(line.Contains("grove keeper") || line.Contains("Date Grove") || line.Contains("save water"), line);
                    Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
                    Assert.LessOrEqual(line.Split(' ').Length, OfflineVillageBrain.MaxSayWords, line);
                    Assert.AreEqual(line, OfflineVillageBrain.TalkAbout(sim, t, kesh, pick), "the same every take");
                }
        }

        [Test]
        public void InTheDroughtTheGroveKeeperHearsAboutTheWell()
        {
            var sim = new VillageSimulation(Dune());
            var kesh = sim.World.villagers.Find(v => v.id == "kesh");
            var nadi = sim.World.villagers.Find(v => v.id == "nadi");
            while (sim.Drought == null && sim.Day < 3) sim.Advance(1f);
            Assert.IsNotNull(sim.Drought, "the dune's day-2 drought has begun");
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                Assert.AreEqual("Kesh, the well's a hand lower.", OfflineVillageBrain.TalkAbout(sim, t, kesh, 0));
            // The lantern maker's work isn't water: the drought doesn't change what Nadi hears.
            StringAssert.DoesNotContain("well", OfflineVillageBrain.TalkAbout(sim, Temper.Gentle, nadi, 0));
        }

        [Test]
        public void EveryShowcaseVillagerHasWorkToBeAskedAbout()
        {
            var worlds = ShowcaseWorlds.Load();
            if (worlds.Count == 0) Assert.Ignore("Showcase folder not found from the test directory.");
            foreach (var pair in worlds)
            {
                var sim = new VillageSimulation(pair.Value);
                foreach (var v in sim.World.villagers)
                    foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                        for (var pick = 0; pick < 2; pick++)
                        {
                            var line = OfflineVillageBrain.TalkAbout(sim, t, v, pick);
                            Assert.IsNotNull(line, $"{pair.Key}: {v.id} {t} {pick}");
                            StringAssert.Contains(v.name, line);
                            Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
                            Assert.LessOrEqual(line.Split(' ').Length, OfflineVillageBrain.MaxSayWords, line);
                            foreach (var g in new[] { " he ", " she ", " him ", " her ", " his " }) StringAssert.DoesNotContain(g, " " + line + " ");
                        }
            }
        }

        [Test]
        public void AMakerIsAskedAboutTheThingTheyAreMaking()
        {
            var world = new WorldSpec
            {
                structures = new List<StructurePlan>
                {
                    new StructurePlan { id = "home", kind = "house", name = "Home", cell = new Cell(4, 4) },
                    new StructurePlan { id = "forge", kind = "workshop", name = "Obsidian Smithy", cell = new Cell(9, 4) },
                },
                villagers = new List<VillagerPlan>
                {
                    new VillagerPlan { id = "a", name = "Ada", home = "home" },
                    new VillagerPlan { id = "t", name = "Tobin", role = "smith", home = "home", goal = "Forge a bell loud enough to warn the whole cove" },
                },
            };
            var sim = new VillageSimulation(world);
            var tobin = world.villagers[1];
            Assert.AreEqual("Tobin! How's the bell coming?", OfflineVillageBrain.TalkAbout(sim, Temper.Bold, tobin, 1));
            Assert.AreEqual("Is the bell done yet, Tobin?", OfflineVillageBrain.TalkAbout(sim, Temper.Steady, tobin, 1));
            Assert.AreEqual("How goes it at the Obsidian Smithy, Tobin?", OfflineVillageBrain.TalkAbout(sim, Temper.Steady, tobin, 0));
            Assert.AreEqual("No rest for a smith, eh, Tobin?", OfflineVillageBrain.TalkAbout(sim, Temper.Wry, tobin, 0));
            world.villagers[1].goal = "Mend the nets before the storm";
            Assert.AreEqual("Are the nets done yet, Tobin?", OfflineVillageBrain.TalkAbout(new VillageSimulation(world), Temper.Steady, tobin, 1));
            world.villagers[1].goal = "Grind a lens that can see sound";
            Assert.AreEqual("Tobin! How's the lens coming?", OfflineVillageBrain.TalkAbout(new VillageSimulation(world), Temper.Bold, tobin, 1));
        }

        [Test]
        public void SomeoneWithNoRoleOrGoalGetsAPlainGreeting()
        {
            var world = new WorldSpec
            {
                structures = new List<StructurePlan> { new StructurePlan { id = "home", kind = "house", name = "Home", cell = new Cell(4, 4) } },
                villagers = new List<VillagerPlan>
                {
                    new VillagerPlan { id = "a", name = "Ada", home = "home" },
                    new VillagerPlan { id = "b", name = "Bo", home = "home" },
                },
            };
            var sim = new VillageSimulation(world);
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                Assert.IsNull(OfflineVillageBrain.TalkAbout(sim, t, world.villagers[1], 0), "nothing known: the stock greeting stays");
            Assert.IsNull(OfflineVillageBrain.TalkAbout(sim, Temper.Steady, null, 0));
        }

        [Test]
        public void TheDuneEveningTalkNeverFallsBackOnStockLines()
        {
            // A whole dune day and night of turns: every word said to a villager by name is about that villager's work
            // or the giant, never "Are you all right, Kesh?".
            var sim = new VillageSimulation(Dune());
            var brain = new OfflineVillageBrain(3);
            var stock = new[] { "Are you all right", "How did it go", "Still standing", "Long night", "Long day," };
            var said = new List<string>();
            for (var turn = 0; turn < 96; turn++)
            {
                var r = brain.Decide(sim);
                foreach (var i in r.intents)
                    if (i.action == VillageVocabulary.Talk && i.say != null && sim.World.villagers.Any(v => v.id == i.target)) said.Add(i.say);
                sim.ApplyTick(r);
                sim.Advance(0.5f);
            }
            Assert.IsNotEmpty(said, "they talk to each other");
            foreach (var line in said)
                foreach (var s in stock) StringAssert.DoesNotStartWith(s, line);
        }
    }
}
