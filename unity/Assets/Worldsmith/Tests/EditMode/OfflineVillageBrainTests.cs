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

        private static VillagerIntent Speaker(TickResponse r) => r.intents.Find(i => i.say != null);

        [Test]
        public void TheVillagerYouStareAtSaysSo()
        {
            var sim = new VillageSimulation(World());
            var r = new OfflineVillageBrain().Decide(sim, null, new List<string> { "Player: The giant looked at Bo for a long time." });
            var bo = r.intents.Find(i => i.villagerId == "b");
            Assert.IsNotNull(bo.say, "the watched villager says something");
            StringAssert.Contains("giant", bo.thought);
            Assert.IsTrue(VillageVocabulary.IsMood(bo.mood), bo.mood);
            Assert.AreEqual(2, r.intents.Count, "still one intent per villager");
        }

        [Test]
        public void SomeoneCallsOutWhenTheGiantMakesRain()
        {
            var sim = new VillageSimulation(World());
            var r = new OfflineVillageBrain().Decide(sim, null, new List<string> { "Player: The giant made it rain over the farm." });
            var speaker = Speaker(r);
            Assert.IsNotNull(speaker);
            StringAssert.Contains("ain", speaker.say);
            Assert.AreEqual("farm", speaker.target);
        }

        [Test]
        public void ANewOutpostIsCelebratedByName()
        {
            var sim = new VillageSimulation(World());
            var r = new OfflineVillageBrain().Decide(sim, null, new List<string> { "Village: Day 3. The bridge held. They named the new ground Far Table." });
            StringAssert.Contains("Far Table", Speaker(r).say);
        }

        [Test]
        public void ANewTenetIsRepeated()
        {
            var sim = new VillageSimulation(World());
            var r = new OfflineVillageBrain().Decide(sim, null, new List<string> { "Village: Day 2. It is written: the giant's lowered hand brings rain." });
            var speaker = Speaker(r);
            Assert.IsNotNull(speaker);
            Assert.AreEqual("pray", speaker.action);
            StringAssert.Contains("the giant's lowered hand brings rain.", speaker.thought);
        }

        [Test]
        public void TheNewestNewsWinsAndQuietTurnsStayQuiet()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            var r = brain.Decide(sim, null, new List<string> { "Player: The giant made it rain over the farm.", "Village: Day 3. The rope held. They named the new ground the Lowlands." });
            StringAssert.Contains("Lowlands", Speaker(r).say);
            Assert.IsNull(Speaker(brain.Decide(sim, null, new List<string>())), "nothing new, nobody shouts");
        }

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

        [Test]
        public void AskedWhatItMeansAVillagerNamesTheGiantsDeed()
        {
            var sim = new VillageSimulation(World());
            Assert.IsNull(OfflineVillageBrain.NewestDeed(sim, out _), "nothing done yet: nothing to ask about");
            Assert.IsNull(OfflineVillageBrain.Meaning(sim, Temper.Dreamy, 0));
            sim.RecordPlayerAction("The giant's lowered hand brought rain to the Farm.");
            Assert.AreEqual("rain", OfflineVillageBrain.NewestDeed(sim, out var where));
            Assert.AreEqual("farm", where?.id);
            sim.Villagers[0].Say = OfflineVillageBrain.AskWhatItMeans("Bo");
            sim.Villagers[0].Action = VillageVocabulary.Talk;
            var r = new OfflineVillageBrain().Decide(sim);
            var bo = r.intents.Find(i => i.villagerId == "b");
            Assert.AreEqual(VillageVocabulary.Talk, bo.action);
            Assert.AreEqual("a", bo.target, "Bo turns to Ada, who asked");
            Assert.IsNotNull(bo.say);
            StringAssert.Contains("giant", bo.say);
            StringAssert.Contains("rain", bo.say);
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                for (var pick = 0; pick < 2; pick++)
                {
                    var line = OfflineVillageBrain.Meaning(sim, t, pick);
                    StringAssert.Contains("giant", line);
                    Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
                }
            // A rarer deed in the same turn is the one named.
            sim.RecordPlayerAction("The giant left a gift by the Well.");
            Assert.AreEqual("gift", OfflineVillageBrain.NewestDeed(sim, out _));
            var long_ = new VillageSimulation(World());
            long_.World.structures[2].name = "Very Long Terraces Of The Old Ash Mountain Folk";
            long_.RecordPlayerAction("The giant's lowered hand brought rain to the Very Long Terraces Of The Old Ash Mountain Folk.");
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                Assert.LessOrEqual(OfflineVillageBrain.Meaning(long_, t, 1).Length, OfflineVillageBrain.MaxSay);
        }

        [Test]
        public void TheVillageKeepsItsFaithInStepWithItsTurns()
        {
            var sim = new VillageSimulation(World());
            var f = new Worldsmith.Core.Room.Faith();
            sim.Faith = f;
            Assert.AreEqual(sim.Turn, f.Turn);
            sim.ApplyTick(new OfflineVillageBrain().Decide(sim));
            Assert.AreEqual(1, sim.Turn);
            Assert.AreEqual(sim.Turn, f.Turn);
        }

        [Test]
        public void RainAndRainbowCallsNeverOpenAlike()
        {
            var place = new StructurePlan { id = "farm", kind = "farm", name = "Ash Terraces" };
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
            {
                var rain = new[] { OfflineVillageBrain.RainCalls[(int)t * 2], OfflineVillageBrain.RainCalls[(int)t * 2 + 1] };
                foreach (var p in new[] { place, null })
                    for (var pick = 0; pick < 2; pick++)
                    {
                        var bow = OfflineVillageBrain.RainbowCall(t, p, pick);
                        Assert.LessOrEqual(bow.Length, OfflineVillageBrain.MaxSay, bow);
                        Assert.AreNotEqual("oh", OfflineVillageBrain.Opener(bow), bow);
                        foreach (var r in rain)
                        {
                            Assert.AreNotEqual("oh", OfflineVillageBrain.Opener(r), r);
                            Assert.AreNotEqual(OfflineVillageBrain.Opener(r), OfflineVillageBrain.Opener(bow), $"{t}: \"{r}\" then \"{bow}\"");
                        }
                        // After a line that opened like this call, the other call is taken.
                        var after = OfflineVillageBrain.RainbowCall(t, p, pick, bow);
                        Assert.AreNotEqual(OfflineVillageBrain.Opener(bow), OfflineVillageBrain.Opener(after), $"{t}: {bow} / {after}");
                    }
            }
            Assert.AreEqual("oh", OfflineVillageBrain.Opener("Oh... rain."));
        }

        [Test]
        public void OnlyAVillagerWhoMadeSomethingSaysLookWhatIMade()
        {
            Assert.IsTrue(OfflineVillageBrain.MadeSomething("Forge a bell loud enough to warn the whole cove"));
            Assert.IsTrue(OfflineVillageBrain.MadeSomething("Build a boat"));
            Assert.IsFalse(OfflineVillageBrain.MadeSomething("Be the first to read the mountain's moods"));
            Assert.IsFalse(OfflineVillageBrain.MadeSomething(null));
            Assert.AreEqual("bell", OfflineVillageBrain.MadeThing("Forge a bell loud enough to warn the whole cove"));
            Assert.AreEqual("nets", OfflineVillageBrain.MadeThing("Mend the nets before the storm"));
            Assert.IsNull(OfflineVillageBrain.MadeThing("Fill the smokehouse before the storm season"));
            Assert.AreEqual("Look what I made! My lantern!", OfflineVillageBrain.CelebrateCall(Temper.Dreamy, "Carve a lantern"));
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
            {
                // A finished making goal names what was made, so the line has something to point at.
                var made = OfflineVillageBrain.CelebrateCall(t, "Forge a bell loud enough to warn the whole cove");
                StringAssert.Contains("bell", made);
                Assert.LessOrEqual(made.Length, OfflineVillageBrain.MaxSay, made);
                StringAssert.DoesNotContain("Look! Look what I made!", made);
            }
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
            {
                var line = OfflineVillageBrain.CelebrateCall(t, "Be the first to read the mountain's moods");
                StringAssert.DoesNotContain("made", line);
                StringAssert.DoesNotContain("Come and see", line);
            }
        }
    }
}
