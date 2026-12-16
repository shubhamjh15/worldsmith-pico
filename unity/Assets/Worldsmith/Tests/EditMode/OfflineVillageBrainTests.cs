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
        public void AQuestionAskedAtDuskIsAnsweredInTheDark()
        {
            // Round 12's film: Ada asked Bo what the giant's rain meant at dusk, and Bo went to bed: the question hung.
            var sim = new VillageSimulation(World());
            sim.RecordPlayerAction("The giant's lowered hand brought rain to the Farm.");
            sim.Advance(13.5f); // 21:30, the village asleep
            var ask = new TickResponse();
            ask.intents.Add(new VillagerIntent { villagerId = "a", action = VillageVocabulary.Talk, target = "b", mood = "curious", say = OfflineVillageBrain.AskWhatItMeans("Bo") });
            ask.intents.Add(new VillagerIntent { villagerId = "b", action = "rest", mood = "calm" });
            sim.ApplyTick(ask);
            var bo = sim.Find("b");
            Assert.AreEqual("a", bo.MeaningAskedBy, "the question is left with Bo");
            var r = new OfflineVillageBrain().Decide(sim);
            var answer = r.intents.Find(i => i.villagerId == "b");
            Assert.AreEqual(VillageVocabulary.Talk, answer.action, "answered, though it is dark");
            Assert.AreEqual("a", answer.target);
            StringAssert.Contains("Why else send rain", answer.say);
            sim.ApplyTick(r);
            Assert.IsNull(bo.MeaningAskedBy, "answered, so no longer waiting");
        }

        [Test]
        public void AQuestionLeftWithABusyVillagerIsAnsweredLater()
        {
            var sim = new VillageSimulation(World());
            sim.RecordPlayerAction("The giant's lowered hand brought rain to the Farm.");
            var ask = new TickResponse();
            ask.intents.Add(new VillagerIntent { villagerId = "a", action = VillageVocabulary.Talk, target = "b", mood = "curious", say = OfflineVillageBrain.AskWhatItMeans("Bo") });
            ask.intents.Add(new VillagerIntent { villagerId = "b", action = "build", target = "farm", mood = "calm" });
            sim.ApplyTick(ask);
            // Next turn Bo is busy (a turn of something else); Ada says something else too.
            var busy = new TickResponse();
            busy.intents.Add(new VillagerIntent { villagerId = "a", action = "rest", mood = "calm", say = "Long day." });
            busy.intents.Add(new VillagerIntent { villagerId = "b", action = "build", target = "farm", mood = "calm" });
            sim.ApplyTick(busy);
            Assert.AreEqual("a", sim.Find("b").MeaningAskedBy, "still waiting");
            var r = new OfflineVillageBrain().Decide(sim);
            var answer = r.intents.Find(i => i.villagerId == "b");
            Assert.AreEqual("a", answer.target, "the question left with Bo is answered, though Ada said something since");
            StringAssert.Contains("Why else send rain", answer.say);
        }

        [Test]
        public void ALineNamesEachVillagerOnce()
        {
            Assert.AreEqual("What does Ilsa say about me? Typical.", OfflineVillageBrain.NameOnce("Ilsa? What does Ilsa say about me? Typical Ilsa.", "Ilsa"));
            Assert.AreEqual("What is Ilsa hiding? I'll ask them.", OfflineVillageBrain.NameOnce("Ilsa? What is Ilsa hiding? I'll ask Ilsa.", "Ilsa"));
            Assert.AreEqual("Ask Ilsa? Here I come!", OfflineVillageBrain.NameOnce("Ask Ilsa? Here I come, Ilsa!", "Ilsa"));
            Assert.AreEqual("Supper with Ilsa? If they want to.", OfflineVillageBrain.NameOnce("Supper with Ilsa? If Ilsa wants to.", "Ilsa"));
            Assert.AreEqual("Move Ilsa's tools? They'll be so confused.", OfflineVillageBrain.NameOnce("Move Ilsa's tools? Ilsa will be so confused.", "Ilsa"));
            Assert.AreEqual("Maybe Ilsa is just shy.", OfflineVillageBrain.NameOnce("Ilsa? Maybe Ilsa is just shy.", "Ilsa"));
            // Once is left alone, and so is a name inside another word.
            Assert.AreEqual("Ilsa? I'll ask.", OfflineVillageBrain.NameOnce("Ilsa? I'll ask.", "Ilsa"));
            Assert.AreEqual("Ilsabel and Ilsa.", OfflineVillageBrain.NameOnce("Ilsabel and Ilsa.", "Ilsa"));
            Assert.AreEqual("Bo, Ada! Ada? Bo.", OfflineVillageBrain.NameOnce("Bo, Ada! Ada? Bo.", new string[0]));
            Assert.IsNull(OfflineVillageBrain.NameOnce(null, "Ilsa"));
            // Never a gendered word.
            foreach (var line in new[] { "Ilsa? What is Ilsa hiding? Typical Ilsa.", "Count Ilsa's mistakes? Ilsa has time.", "Ilsa? Ilsa and me!" })
            {
                var once = OfflineVillageBrain.NameOnce(line, "Ilsa");
                foreach (var g in new[] { " he ", " she ", " him ", " her ", " his ", "He ", "She " }) StringAssert.DoesNotContain(g, " " + once + " ");
                Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(once, "Ilsa").Count, once);
            }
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
            StringAssert.Contains("Why else", bo.say);
            StringAssert.Contains("rain", bo.say);
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
                for (var pick = 0; pick < 2; pick++)
                {
                    var line = OfflineVillageBrain.Meaning(sim, t, pick);
                    StringAssert.Contains("Why else", line);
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
            // The dune's lantern maker: the square is lit, not a "whole" (which made "My whole! Everyone, come look!").
            Assert.AreEqual("square", OfflineVillageBrain.MadeThing("Light the whole square before the caravan comes"));
            Assert.AreEqual("chimes", OfflineVillageBrain.MadeThing("Mend all the chimes"));
            Assert.AreEqual("Look what I made! My lantern!", OfflineVillageBrain.CelebrateCall(Temper.Dreamy, "Carve a lantern"));
            // Round 11: under the giant's rainbow, "It happened! It really happened!" said nothing of what had.
            Assert.AreEqual("It happened! The giant parted the clouds!",
                            OfflineVillageBrain.CelebrateCall(Temper.Dreamy, "Be the first to read the mountain's moods", skyJustParted: true));
            Assert.AreEqual("Look what I made! My lantern!", OfflineVillageBrain.CelebrateCall(Temper.Dreamy, "Carve a lantern", skyJustParted: true));
            StringAssert.DoesNotContain("giant", OfflineVillageBrain.CelebrateCall(Temper.Dreamy, "Be the first to read the mountain's moods"));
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
