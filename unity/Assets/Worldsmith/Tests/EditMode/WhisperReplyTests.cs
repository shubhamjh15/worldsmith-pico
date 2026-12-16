using System.Collections.Generic;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Tests
{
    public class WhisperReplyTests
    {
        private static WorldSpec World() => new WorldSpec
        {
            title = "Ember Cove",
            biome = "volcanic",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "watch", kind = "tower", name = "Ember Watch", cell = new Cell(8, 8) },
                new StructurePlan { id = "home", kind = "house", name = "Salt Cottage", cell = new Cell(4, 4) },
                new StructurePlan { id = "forge", kind = "smithy", name = "The Obsidian Smithy", cell = new Cell(12, 4) },
            },
            villagers = new List<VillagerPlan>
            {
                new VillagerPlan { id = "m", name = "Mara", home = "home", goal = "Forge a bell loud enough to warn the whole cove", personality = "dry humour, teases everyone" },
                new VillagerPlan { id = "i", name = "Ilsa", home = "home", goal = "Map the lava tubes", personality = "quiet and shy" },
                new VillagerPlan { id = "t", name = "Tam", home = "home", goal = "Catch the silver eel", personality = "loud, restless, can't sit still" },
            },
        };

        private static VillagerPlan V(WorldSpec w, string id) => w.villagers.Find(v => v.id == id);

        [Test]
        public void AWhisperAboutANeighbourIsAnsweredWithTheirName()
        {
            var w = World();
            var line = WhisperReply.For("Ilsa talks about you when you leave.", V(w, "m"), w.villagers, w, 0);
            StringAssert.Contains("Ilsa", line);
            StringAssert.Contains("say about me", line);
            Assert.LessOrEqual(line.Length, WhisperReply.MaxLength);
            StringAssert.Contains("is Ilsa hiding", WhisperReply.For("Ilsa is hiding something. Ask about it.", V(w, "t"), w.villagers, w, 1));
        }

        [Test]
        public void AWhisperAboutAPlaceIsAnsweredWithThePlace()
        {
            var w = World();
            var line = WhisperReply.For("Something sleeps under the Ember Watch.", V(w, "i"), w.villagers, w, 0);
            StringAssert.StartsWith("Something under the Ember Watch?", line);
            StringAssert.Contains("Ember Watch", WhisperReply.For("Climb the Ember Watch at dusk. Look across the bay.", V(w, "t"), w.villagers, w, 1));
        }

        [Test]
        public void OtherWordsAreEchoedFromTheVillagersSide()
        {
            var w = World();
            StringAssert.StartsWith("Rest first?", WhisperReply.For("Rest first. Your hands will know the way.", V(w, "m"), w.villagers, w, 0));
            StringAssert.StartsWith("The giant chose me?", WhisperReply.For("Tell everyone the giant chose you.", V(w, "m"), w.villagers, w, 0));
            Assert.AreEqual("The answer is in the oldest thing I own", WhisperReply.Echo("The answer is in the oldest thing you own."));
            Assert.AreEqual("Use my nets, not my doubts", WhisperReply.Echo("Use your nets, not your doubts."));
            // A long first sentence is cut to its first few words, never ending on a dangling "a" or "the".
            Assert.AreEqual("I will forge a bell", WhisperReply.Echo("You will forge a bell loud enough to warn the whole cove. Begin now."));
            Assert.AreEqual("I am ready", WhisperReply.Flip("You are ready"));
            Assert.AreEqual("Nobody talks about me when I leave", WhisperReply.Flip("Nobody talks about you when you leave"));
        }

        [Test]
        public void EachVillagerAnswersInTheirOwnVoiceAndTheSameWayEveryTake()
        {
            var w = World();
            const string words = "Look up tonight. One star is new.";
            var wry = WhisperReply.For(words, V(w, "m"), w.villagers, w, 0);
            var gentle = WhisperReply.For(words, V(w, "i"), w.villagers, w, 0);
            var bold = WhisperReply.For(words, V(w, "t"), w.villagers, w, 0);
            Assert.AreNotEqual(wry, gentle);
            Assert.AreNotEqual(gentle, bold);
            Assert.AreEqual(wry, WhisperReply.For(words, V(w, "m"), w.villagers, w, 0), "deterministic");
            foreach (var line in new[] { wry, gentle, bold })
            {
                StringAssert.StartsWith("A new star?", line);
                StringAssert.DoesNotContain("Now the sky talks", line);
            }
        }

        [Test]
        public void EveryShowcaseCardGetsAnAnswerThatQuotesIt()
        {
            var worlds = ShowcaseWorlds.Load();
            if (worlds.Count == 0) Assert.Ignore("Showcase worlds not found");
            foreach (var world in worlds.Values)
            {
                foreach (var v in world.villagers)
                {
                    for (var day = 1; day <= 3; day++)
                    {
                        foreach (var card in WhisperCards.For(v, world.villagers, day, world))
                        {
                            for (var pick = 0; pick < 2; pick++)
                            {
                                var line = WhisperReply.For(card, v, world.villagers, world, pick);
                                Assert.IsFalse(string.IsNullOrWhiteSpace(line), card);
                                Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
                                Assert.IsTrue(SharesAWord(card, line), $"\"{line}\" doesn't answer \"{card}\"");
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void TheWhisperedVillagerAnswersTheWhisperOutLoud()
        {
            var w = World();
            var sim = new VillageSimulation(w);
            const string whisper = "A voice from the sky whispered to Mara: \"Ilsa talks about you when you leave.\"";
            sim.RecordPlayerAction(whisper);
            var r = new OfflineVillageBrain().Decide(sim, null, new List<string> { "Player: " + whisper });
            var mara = r.intents.Find(i => i.villagerId == "m");
            Assert.IsNotNull(mara.say, "the whispered villager says something");
            StringAssert.Contains("Ilsa", mara.say);
        }

        [Test]
        public void TheRainbowIsCalledOutBehindAPlaceNotOverThere()
        {
            var w = World();
            var watch = w.structures[0];
            foreach (Temper t in System.Enum.GetValues(typeof(Temper)))
            {
                for (var pick = 0; pick < 2; pick++)
                {
                    var line = OfflineVillageBrain.RainbowCall(t, watch, pick);
                    StringAssert.Contains("Ember Watch", line);
                    StringAssert.Contains("rainbow", line.ToLowerInvariant());
                    StringAssert.DoesNotContain("Over there", line);
                    Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay);
                    var bay = OfflineVillageBrain.RainbowCall(t, null, pick);
                    StringAssert.Contains("bay", bay);
                    StringAssert.Contains("rainbow", bay.ToLowerInvariant());
                    Assert.LessOrEqual(bay.Length, OfflineVillageBrain.MaxSay);
                }
            }
            Assert.AreNotEqual(OfflineVillageBrain.RainbowCall(Temper.Wry, watch, 0), OfflineVillageBrain.RainbowCall(Temper.Gentle, watch, 0));
        }

        private static readonly string[] Small = { "the", "a", "an", "to", "of", "and", "you", "your", "is", "in", "at", "it", "i", "me", "my", "now", "be" };

        /// <summary>True if the reply repeats a word of three or more letters from the whisper (a name, a place, a thing).</summary>
        private static bool SharesAWord(string whisper, string reply)
        {
            var said = reply.ToLowerInvariant();
            foreach (var raw in whisper.Split(' ', '.', ',', '!', '?', '\''))
            {
                var word = raw.Trim().ToLowerInvariant();
                if (word.Length < 3 || System.Array.IndexOf(Small, word) >= 0) continue;
                if (said.Contains(word)) return true;
            }
            return false;
        }

        [Test]
        public void AWhisperAboutTheGroundFindsTheIslandPlaceItMeans()
        {
            var w = World();
            w.structures.Add(new StructurePlan { id = "terraces", kind = "farm", name = "Ash Terraces", cell = new Cell(10, 10) });
            Assert.AreEqual("terraces", WhisperReply.PlaceIn(w, "The ash remembers your footsteps.")?.id);
            Assert.AreEqual("watch", WhisperReply.PlaceIn(w, "Something sleeps under the Ember Watch.")?.id);
            Assert.IsNull(WhisperReply.PlaceIn(w, "Rest first. Your hands will know the way."));
            foreach (var id in new[] { "m", "i", "t" })
                for (var pick = 0; pick < 2; pick++)
                {
                    var line = WhisperReply.For("The ash remembers your footsteps.", V(w, id), w.villagers, w, pick);
                    StringAssert.StartsWith("The Ash Terraces remember me?", line);
                    Assert.LessOrEqual(line.Length, WhisperReply.MaxLength, line);
                }
        }

        [Test]
        public void NoReplyIsFillerThatCouldFollowAnything()
        {
            var worlds = ShowcaseWorlds.Load();
            if (worlds.Count == 0) Assert.Ignore("Showcase worlds not found");
            var filler = new[] { "says a cloud", "the sky has opinions", "now the sky talks" };
            foreach (var world in worlds.Values)
                foreach (var v in world.villagers)
                    for (var day = 1; day <= 3; day++)
                        foreach (var card in WhisperCards.For(v, world.villagers, day, world))
                            for (var pick = 0; pick < 2; pick++)
                            {
                                var line = WhisperReply.For(card, v, world.villagers, world, pick);
                                Assert.AreEqual(line, WhisperReply.For(card, v, world.villagers, world, pick), "deterministic");
                                foreach (var f in filler) StringAssert.DoesNotContain(f, line.ToLowerInvariant(), card);
                                // The answer is the villager's own, not the whisper said back word for word.
                                Assert.AreNotEqual(card.TrimEnd('.', '!'), line.TrimEnd('?', '.', '!'), card);
                            }
        }

        [Test]
        public void EachTemperAnswersTheSameWhisperDifferently()
        {
            var w = World();
            w.villagers.Add(new VillagerPlan { id = "s", name = "Sol", home = "home", goal = "Mend the nets", personality = "steady and patient" });
            w.villagers.Add(new VillagerPlan { id = "d", name = "Dov", home = "home", goal = "Name every star", personality = "dreamy, full of wonder" });
            const string words = "Rest first. Your hands will know the way.";
            var lines = new HashSet<string>();
            foreach (var v in w.villagers) lines.Add(WhisperReply.For(words, v, w.villagers, w, 0));
            Assert.AreEqual(w.villagers.Count, lines.Count, string.Join(" | ", lines) + " / " + string.Join(",", w.villagers.ConvertAll(v => VillageText.TemperOf(v.personality).ToString())));
        }
    }
}
