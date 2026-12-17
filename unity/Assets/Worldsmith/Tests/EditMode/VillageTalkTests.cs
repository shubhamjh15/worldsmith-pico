using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Room;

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
        public void TheExpansionsChronicleLinesReadBack()
        {
            var bridge = new Expansion("home", "t1", SurfaceKind.Table, LinkKind.Bridge, "Far Table", 2, 3);
            Assert.IsTrue(ExpansionPlanner.TryReadStarted(ExpansionPlanner.StartedLine(bridge, 2), out var noun));
            Assert.AreEqual("bridge", noun);
            Assert.IsTrue(ExpansionPlanner.TryReadFounded(ExpansionPlanner.FoundedLine(bridge, 3), out noun, out var ground));
            Assert.AreEqual("bridge", noun);
            Assert.AreEqual("Far Table", ground);
            var rope = new Expansion("stool", "floor", SurfaceKind.Floor, LinkKind.Rope, "the Lowlands", 6, 7);
            Assert.IsTrue(ExpansionPlanner.TryReadFounded(ExpansionPlanner.FoundedLine(rope, 7), out noun, out ground));
            Assert.AreEqual("rope", noun);
            Assert.AreEqual("the Lowlands", ground);
            Assert.IsFalse(ExpansionPlanner.TryReadStarted(ExpansionPlanner.FoundedLine(rope, 7), out _));
            Assert.IsFalse(ExpansionPlanner.TryReadFounded(ExpansionPlanner.StartedLine(rope, 6), out _, out _));
            Assert.IsFalse(ExpansionPlanner.TryReadStarted(null, out _));
            Assert.IsFalse(ExpansionPlanner.TryReadFounded("Day 2. The first catch is shared.", out _, out _));
        }

        private static WorldSpec Feast() => new WorldSpec
        {
            title = "Feast Isle",
            biome = "meadow",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "well", kind = "well", name = "Warm Well", cell = new Cell(8, 8) },
                new StructurePlan { id = "home", kind = "house", name = "Home", cell = new Cell(4, 4) },
            },
            villagers = new List<VillagerPlan>
            {
                new VillagerPlan { id = "a", name = "Ada", home = "home", personality = "Quiet and shy." },
                new VillagerPlan { id = "b", name = "Bo", home = "home", personality = "Booms every word, loud and fast." },
                new VillagerPlan { id = "c", name = "Cy", home = "home", personality = "Dreams aloud and asks questions." },
                new VillagerPlan { id = "d", name = "Di", home = "home", personality = "A dry joke for everything." },
                new VillagerPlan { id = "e", name = "Ed", home = "home", personality = "Patient and steady." },
            },
        };

        [Test]
        public void TheFeastOnTheDayOfACrossingTalksAboutTheCrossing()
        {
            // Round 10's film: dawn on the new bridge, and the only words were "Isn't it lovely?".
            var feast = new WorldEvent { day = 1, kind = "festival", description = "The first catch is shared at the Warm Well." };
            var bridge = new Expansion("home", "t1", SurfaceKind.Table, LinkKind.Bridge, "Far Table", 1, 2);
            foreach (var founded in new[] { false, true })
            {
                var sim = new VillageSimulation(Feast());
                Assert.IsNull(OfflineVillageBrain.CrossingCalls(sim), "no crossing yet");
                sim.RecordVillageEvent(ExpansionPlanner.StartedLine(bridge, 1));
                if (founded) sim.RecordVillageEvent(ExpansionPlanner.FoundedLine(bridge, 1));
                Assert.AreEqual("bridge", sim.Crossing);
                Assert.AreEqual(founded ? "Far Table" : null, sim.NewGround);
                var calls = OfflineVillageBrain.CrossingCalls(sim);
                Assert.AreEqual(10, calls.Length);
                foreach (var line in calls)
                {
                    Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
                    Assert.LessOrEqual(line.Split(' ').Length, OfflineVillageBrain.MaxSayWords, line);
                }
                if (founded) Assert.IsTrue(calls.Count(l => l.Contains("Far Table")) >= 5, string.Join(" | ", calls));
                else Assert.IsTrue(calls.Count(l => l.Contains("bridge")) >= 7, string.Join(" | ", calls));
                Assert.IsFalse(calls.Any(l => l.Contains("ladder") || l.Contains("rope")), string.Join(" | ", calls));
                if (founded)
                {
                    // Round 11: "Careful on the bridge, please." on the bridge, then "Mind the bridge to Far Table, please." from
                    // the same temper at the outpost. A temper's line about the new ground is a new thought, not its bridge
                    // line again: the two share fewer than three words.
                    var unnamed = new VillageSimulation(Feast());
                    unnamed.RecordVillageEvent(ExpansionPlanner.StartedLine(bridge, 1));
                    var crossing = OfflineVillageBrain.CrossingCalls(unnamed);
                    string[] Words(string l) => l.ToLowerInvariant().Split(new[] { ' ', ',', '.', '!', '?' }, StringSplitOptions.RemoveEmptyEntries);
                    for (var i = 0; i < calls.Length; i++)
                        Assert.Less(Words(calls[i]).Intersect(Words(crossing[i])).Count(), 3, $"\"{crossing[i]}\" then \"{calls[i]}\"");
                }

                var said = new List<string>();
                for (var seed = 1; seed <= 6; seed++)
                {
                    var r = new OfflineVillageBrain(seed).Decide(sim, feast);
                    said.AddRange(r.intents.Where(i => i.say != null && i.action == VillageVocabulary.Celebrate).Select(i => i.say));
                }
                Assert.IsNotEmpty(said, "the feast is talked about");
                foreach (var line in said) CollectionAssert.Contains(calls, line, "about the crossing, not \"Isn't it lovely?\"");
            }
        }

        [Test]
        public void AVillagerAtTheOutpostSaysTheNewGroundNeedsAWell()
        {
            // Round 22's judges: "Far Table needs a well, I think." was in the brain, but no line was said in the outpost shot.
            var sim = new VillageSimulation(Feast());
            Assert.IsNull(OfflineVillageBrain.OutpostCall(sim), "no ground named yet");
            var bridge = new Expansion("home", "t1", SurfaceKind.Table, LinkKind.Bridge, "Far Table", 1, 2);
            sim.RecordVillageEvent(ExpansionPlanner.StartedLine(bridge, 1));
            Assert.IsNull(OfflineVillageBrain.OutpostCall(sim), "the bridge is still being laid");
            sim.RecordVillageEvent(ExpansionPlanner.FoundedLine(bridge, 1));
            Assert.AreEqual("Far Table needs a well, I think.", OfflineVillageBrain.OutpostCall(sim));
            CollectionAssert.Contains(OfflineVillageBrain.CrossingCalls(sim), OfflineVillageBrain.OutpostCall(sim), "the feast's own line");
            // Days later, when the feast has stopped calling it out, the outpost still has its line.
            while (sim.Day < 5) sim.Advance(1f);
            Assert.IsNull(OfflineVillageBrain.CrossingCalls(sim));
            Assert.AreEqual("Far Table needs a well, I think.", OfflineVillageBrain.OutpostCall(sim));
            var line = OfflineVillageBrain.OutpostCall(sim);
            Assert.LessOrEqual(line.Split(' ').Length, OfflineVillageBrain.MaxSayWords, line);
        }

        [Test]
        public void TheOutpostSaysItsLineByTheNameOnItsSignWhenTheSimHasMovedOn()
        {
            // Round 13's film: a second crossing begun cleared NewGround, so "Far Table" stood silent under its own sign.
            var sim = new VillageSimulation(Feast());
            var bridge = new Expansion("home", "t1", SurfaceKind.Table, LinkKind.Bridge, "Far Table", 1, 2);
            sim.RecordVillageEvent(ExpansionPlanner.StartedLine(bridge, 1));
            sim.RecordVillageEvent(ExpansionPlanner.FoundedLine(bridge, 1));
            var rope = new Expansion("t1", "t2", SurfaceKind.Table, LinkKind.Rope, "Low Shelf", 2, 3);
            sim.RecordVillageEvent(ExpansionPlanner.StartedLine(rope, 2));
            Assert.IsNull(sim.NewGround, "the next crossing is still being laid");
            Assert.IsNull(OfflineVillageBrain.OutpostCall(sim));
            Assert.AreEqual("Far Table needs a well, I think.", OfflineVillageBrain.OutpostCall(sim, "Far Table"));
            Assert.AreEqual("Far Table needs a well, I think.", OfflineVillageBrain.OutpostCall(null, " Far Table "), "no sim: the bridge's line");
            Assert.IsNull(OfflineVillageBrain.OutpostCall(sim, " "));
            Assert.IsNull(OfflineVillageBrain.OutpostCall(sim, null));
            // The sign's name wins over the sim's, so the line names the ground on screen.
            sim.RecordVillageEvent(ExpansionPlanner.FoundedLine(rope, 3));
            Assert.AreEqual("Far Table needs a well, I think.", OfflineVillageBrain.OutpostCall(sim, "Far Table"));
        }

        [Test]
        public void ALongGroundNameGivesTheOutpostTheFeastsShortLine()
        {
            var sim = new VillageSimulation(Feast());
            sim.RecordVillageEvent("Day 3. The rope held. They named the new ground the Very Long Plain Beyond The Giant's Chair.");
            var line = OfflineVillageBrain.OutpostCall(sim);
            Assert.IsNotNull(line);
            Assert.LessOrEqual(line.Split(' ').Length, OfflineVillageBrain.MaxSayWords, line);
            Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
            Assert.AreEqual(OfflineVillageBrain.CrossingCalls(sim)[4], line, "swapped as the feast's is");
        }

        [Test]
        public void ACrossingIsOldNewsAfterADay()
        {
            var sim = new VillageSimulation(Feast());
            var rope = new Expansion("home", "floor", SurfaceKind.Floor, LinkKind.Rope, "the Lowlands", 1, 2);
            sim.RecordVillageEvent(ExpansionPlanner.StartedLine(rope, 1));
            StringAssert.Contains("Who's first down the rope?", string.Join(" | ", OfflineVillageBrain.CrossingCalls(sim)));
            while (sim.Day < 3) sim.Advance(1f);
            Assert.IsNull(OfflineVillageBrain.CrossingCalls(sim), "two days on, the feast has other things to talk about");
            sim.RecordVillageEvent(ExpansionPlanner.FoundedLine(rope, 3));
            StringAssert.Contains("To the Lowlands, everyone!", string.Join(" | ", OfflineVillageBrain.CrossingCalls(sim)));
            // A name too long for a slip leaves a short line about the crossing in its place.
            sim.RecordVillageEvent("Day 3. The rope held. They named the new ground the Very Long Plain Beyond The Giant's Chair.");
            foreach (var line in OfflineVillageBrain.CrossingCalls(sim))
                Assert.LessOrEqual(line.Split(' ').Length, OfflineVillageBrain.MaxSayWords, line);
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
