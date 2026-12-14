// The offline village is what a judge reads with no network, so these tests hold its writing to the rules:
// only words the relay allows, lines that never contradict the world, natural memories and whispers.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Net;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class VillageWritingTests
    {
        private static WorldSpec Synthetic(string title, string seed, string biome, string festival = "Everyone dances at the well.") => new WorldSpec
        {
            title = title,
            seed = seed,
            biome = biome,
            openingLine = "A new world stirs in your hands.",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "well", kind = "well", name = "The Old Well", cell = new Cell(8, 8) },
                new StructurePlan { id = "forge", kind = "workshop", name = "Ember Forge", cell = new Cell(4, 4) },
                new StructurePlan { id = "farm", kind = "farm", name = "Bean Rows", cell = new Cell(12, 4) },
                new StructurePlan { id = "house-a", kind = "house", name = "Ada's House", cell = new Cell(4, 11) },
                new StructurePlan { id = "house-b", kind = "house", name = "Bo's House", cell = new Cell(11, 11) },
                new StructurePlan { id = "temple", kind = "temple", name = "Quiet Shrine", cell = new Cell(8, 2) },
            },
            villagers = new List<VillagerPlan>
            {
                new VillagerPlan { id = "ada", name = "Ada", role = "smith", personality = "Loud and generous, laughs at everything.", goal = "Forge a bell loud enough to wake the hills", home = "house-a" },
                new VillagerPlan { id = "bo", name = "Bo", role = "farmer", personality = "Quiet and careful, says little.", goal = "Grow beans before the frost", home = "house-b" },
                new VillagerPlan { id = "cy", name = "Cy", role = "dreamer", personality = "Dry humour, a little vain.", goal = "Name every star", home = "house-b" },
            },
            events = new List<WorldEvent>
            {
                new WorldEvent { day = 2, kind = "festival", description = festival },
                new WorldEvent { day = 3, kind = "storm", description = "Thunder rolls in." },
                new WorldEvent { day = 4, kind = "drought", description = "The well runs low." },
                new WorldEvent { day = 5, kind = "visitor", description = "A stranger arrives." },
                new WorldEvent { day = 6, kind = "discovery", description = "A strange stone is found by the Old Well." },
                new WorldEvent { day = 7, kind = "eruption", description = "The hill spits fire." },
            },
        };

        /// <summary>The three Showcase worlds when they can be found, plus synthetic day and night worlds.</summary>
        private static List<WorldSpec> AllWorlds()
        {
            var worlds = new List<WorldSpec>(ShowcaseWorlds.Load().Values);
            worlds.Add(Synthetic("Day Isle", "A farming village", "meadow"));
            worlds.Add(Synthetic("Night Isle", "A town that only wakes at night", "desert", "The Night of Bells, when nobody speaks until dawn."));
            worlds.Add(Synthetic("Glass Isle", "Crystal islands", "crystal"));
            return worlds;
        }

        private static readonly string[] SampleRecent =
        {
            "Player: The giant made it rain over the farm.",
            "Player: The giant opened its palm and the sun came out.",
            "Player: The giant placed a gift by the well.",
            "Player: The giant pulled time forward.",
            "Village: Day 3. It is written: the giant's lowered hand brings rain.",
            "Village: Day 3. The rope held. They named the new ground Far Table.",
            "Village: Day 2. The village began a rope down to the floor of the world.",
        };

        private static void AdvanceTo(VillageSimulation sim, float hour)
        {
            var hours = ((hour - sim.Hour) % 24f + 24f) % 24f;
            sim.Advance(hours + 0.001f);
        }

        /// <summary>Every intent the brain gives over many turns, events and reactions in a world.</summary>
        private static List<VillagerIntent> Run(WorldSpec world, int days = 3)
        {
            var all = new List<VillagerIntent>();
            var sim = new VillageSimulation(world);
            var brain = new OfflineVillageBrain(11);
            var events = new List<WorldEvent> { null };
            events.AddRange(world.events);
            var turn = 0;
            for (var step = 0; step < days * 16; step++)
            {
                foreach (var ev in events)
                {
                    var recent = new List<string>();
                    if (turn % 3 == 0) recent.Add(SampleRecent[turn % SampleRecent.Length]);
                    if (turn % 7 == 0 && world.villagers.Count > 0) recent.Add($"Player: The giant looked at {world.villagers[turn % world.villagers.Count].name} for a long time.");
                    if (turn % 5 == 0 && world.villagers.Count > 0)
                        recent.Add("Player: " + GestureRouter.DescribeWhisper(new HandTarget { Kind = TargetKind.Villager, Id = world.villagers[0].id, Name = world.villagers[0].name }, "Forgive your neighbour."));
                    var r = brain.Decide(sim, ev, recent);
                    Assert.AreEqual(world.villagers.Count, r.intents.Count, "one intent per villager");
                    all.AddRange(r.intents);
                    sim.ApplyTick(r);
                    turn++;
                }
                sim.Advance(1.5f);
            }
            return all;
        }

        // ---------- Vocabulary ----------

        [Test]
        public void VocabularyMirrorsTheRelaySchemaExactly()
        {
            CollectionAssert.AreEqual(new[] { "walk", "build", "gather", "talk", "rest", "celebrate", "flee", "pray", "trade" }, VillageVocabulary.Actions);
            CollectionAssert.AreEqual(new[] { "joyful", "calm", "curious", "worried", "afraid", "angry", "proud" }, VillageVocabulary.Moods);

            var schema = ShowcaseWorlds.FindUp(Path.Combine("relay", "src", "schema.ts"));
            if (schema == null) return; // outside the repository: the literal lists above still hold the line
            var text = File.ReadAllText(schema);
            CollectionAssert.AreEqual(ReadTsArray(text, "ACTIONS"), VillageVocabulary.Actions, "ACTIONS in relay/src/schema.ts");
            CollectionAssert.AreEqual(ReadTsArray(text, "MOODS"), VillageVocabulary.Moods, "MOODS in relay/src/schema.ts");
        }

        private static List<string> ReadTsArray(string ts, string name)
        {
            var m = Regex.Match(ts, "export const " + name + @"\s*=\s*\[([^\]]*)\]");
            Assert.IsTrue(m.Success, name + " not found in schema.ts");
            var items = new List<string>();
            foreach (Match q in Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"")) items.Add(q.Groups[1].Value);
            return items;
        }

        [Test]
        public void TheOfflineBrainOnlyEmitsAllowedMoodsAndActions()
        {
            var worlds = AllWorlds();
            Assert.GreaterOrEqual(worlds.Count, 3);
            foreach (var world in worlds)
            {
                foreach (var intent in Run(world))
                {
                    Assert.IsTrue(VillageVocabulary.IsMood(intent.mood), $"{world.title}: mood \"{intent.mood}\" in \"{intent.thought}\"");
                    Assert.IsTrue(VillageVocabulary.IsAction(intent.action), $"{world.title}: action \"{intent.action}\"");
                }
            }
        }

        [Test]
        public void ThoughtsAndWordsReadLikeLinesNotLogs()
        {
            foreach (var world in AllWorlds())
            {
                foreach (var intent in Run(world, 2))
                {
                    var plan = world.FindVillager(intent.villagerId);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(intent.thought));
                    Assert.LessOrEqual(intent.thought.Length, 160, intent.thought);
                    StringAssert.DoesNotContain("working toward", intent.thought);
                    StringAssert.DoesNotContain("  ", intent.thought);
                    StringAssert.DoesNotContain(": " + plan.goal, intent.thought, "no goal pasted after a colon");
                    Assert.IsTrue(char.IsUpper(intent.thought[0]) || intent.thought[0] == '"', intent.thought);
                    // The raw goal (capital first letter) may only open a sentence, never sit inside one.
                    var at = intent.thought.IndexOf(plan.goal, StringComparison.Ordinal);
                    if (at > 0) Assert.AreEqual(". ", intent.thought.Substring(at - 2, 2), intent.thought);
                    if (intent.say == null) continue;
                    Assert.LessOrEqual(intent.say.Length, 60, intent.say);
                    Assert.LessOrEqual(intent.say.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length, 8, intent.say);
                }
            }
        }

        [Test]
        public void LinesVaryFromTurnToTurn()
        {
            var sim = new VillageSimulation(Synthetic("Day Isle", "A farming village", "meadow"));
            var brain = new OfflineVillageBrain();
            var thoughts = new HashSet<string>();
            for (var day = 0; day < 6; day++)
            {
                AdvanceTo(sim, 9f);
                thoughts.Add(brain.Decide(sim).intents[0].thought);
                AdvanceTo(sim, 14f);
                thoughts.Add(brain.Decide(sim).intents[0].thought);
            }
            Assert.GreaterOrEqual(thoughts.Count, 4, string.Join(" | ", thoughts));
        }

        [Test]
        public void GoalFragmentsAreLoweredOnlyWhereThatIsRight()
        {
            Assert.AreEqual("forge a bell", VillageText.GoalFragment("Forge a bell."));
            Assert.AreEqual("I will win", VillageText.GoalFragment("I will win"));
            Assert.AreEqual("NASA would be proud", VillageText.GoalFragment("NASA would be proud"));
            Assert.AreEqual("Forge a bell.", VillageText.GoalSentence("forge a bell"));
            Assert.AreEqual("the Star Stone", VillageText.Place(new StructurePlan { name = "The Star Stone" }));
            Assert.AreEqual("the Long Pier", VillageText.Place(new StructurePlan { name = "Long Pier" }));
            Assert.AreEqual("Caravan Square", VillageText.Place(new StructurePlan { name = "Caravan Square" }));
            Assert.AreEqual("Net-Mender's House", VillageText.Place(new StructurePlan { name = "Net-Mender's House" }));
            Assert.AreEqual(Temper.Bold, VillageText.TemperOf("Booms every word like a hammer on the anvil."));
            Assert.AreEqual(Temper.Gentle, VillageText.TemperOf("Quiet and shy."));
            Assert.AreEqual(Temper.Wry, VillageText.TemperOf("Patient, with a joke so dry you notice it later."));
        }

        // ---------- The world's own rules ----------

        [Test]
        public void NightTownsAreReadFromTheWorldsWords()
        {
            Assert.IsTrue(WorldBehaviour.ReadsNocturnal("A desert caravan town that only wakes at night"));
            Assert.IsTrue(WorldBehaviour.ReadsNocturnal("At sundown the sand cools, and the town opens its eyes."));
            Assert.IsFalse(WorldBehaviour.ReadsNocturnal("A fishing village built on the slopes of a sleeping volcano"));
            Assert.IsFalse(WorldBehaviour.ReadsNocturnal("Every stone here remembers the last thing said near it."));
            Assert.IsTrue(WorldBehaviour.For(new WorldSpec { seed = "plain", nocturnal = true }).Nocturnal, "explicit flag wins");
            Assert.IsFalse(WorldBehaviour.For(Synthetic("Day Isle", "A farming village", "meadow")).Nocturnal);
        }

        [Test]
        public void ANightTownSleepsByDayAndWorksByNight()
        {
            var sim = new VillageSimulation(Synthetic("Night Isle", "A town that only wakes at night", "desert"));
            Assert.AreEqual(18f, sim.Hour, "a night town opens at sundown");
            var brain = new OfflineVillageBrain();

            AdvanceTo(sim, 12f);
            foreach (var i in brain.Decide(sim).intents)
            {
                Assert.AreEqual("rest", i.action, "noon is bedtime");
                Assert.AreEqual(sim.World.FindVillager(i.villagerId).home, i.target);
                Assert.IsNull(i.say);
            }
            AdvanceTo(sim, 23f);
            foreach (var i in brain.Decide(sim).intents)
                Assert.AreNotEqual("rest", i.action, "midnight is for work: " + i.thought);
        }

        [Test]
        public void ADayTownSleepsAtNight()
        {
            var sim = new VillageSimulation(Synthetic("Day Isle", "A farming village", "meadow"));
            Assert.AreEqual(8f, sim.Hour);
            AdvanceTo(sim, 23f);
            foreach (var i in new OfflineVillageBrain().Decide(sim).intents) Assert.AreEqual("rest", i.action);
        }

        [Test]
        public void ASilentFestivalStaysSilentEvenWhenTheGiantActs()
        {
            var world = Synthetic("Night Isle", "Crystal", "crystal", "The Night of Bells, when nobody speaks until dawn.");
            var festival = world.events[0];
            Assert.IsTrue(WorldBehaviour.IsSilent(festival));
            Assert.IsTrue(WorldBehaviour.IsSilent(new WorldEvent { kind = "festival", description = "Dancing.", silent = true }), "explicit flag");
            var sim = new VillageSimulation(world);
            var brain = new OfflineVillageBrain();
            for (var t = 0; t < 12; t++)
            {
                var r = brain.Decide(sim, festival, new List<string> { "Player: The giant looked at Bo for a long time.", "Player: The giant made it rain over the farm." });
                var celebrating = 0;
                foreach (var i in r.intents)
                {
                    Assert.IsNull(i.say, "nobody speaks: " + i.villagerId);
                    if (i.action == "celebrate") celebrating++;
                }
                Assert.GreaterOrEqual(celebrating, r.intents.Count - 1, "everyone but the one reacting keeps the festival");
                sim.Advance(2f);
            }
        }

        [Test]
        public void AnOrdinaryFestivalIsLoud()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            Assert.IsFalse(WorldBehaviour.IsSilent(world.events[0]));
            var sim = new VillageSimulation(world);
            var brain = new OfflineVillageBrain();
            var spoken = 0;
            for (var t = 0; t < 8; t++) { foreach (var i in brain.Decide(sim, world.events[0]).intents) if (i.say != null) spoken++; sim.Advance(1f); }
            Assert.Greater(spoken, 0);
        }

        [Test]
        public void EveningTalkIsAlwaysWithSomeoneElse()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            var sim = new VillageSimulation(world);
            var brain = new OfflineVillageBrain();
            var talks = 0;
            for (var day = 0; day < 10; day++)
            {
                AdvanceTo(sim, 18.5f);
                for (var k = 0; k < 8; k++)
                {
                    foreach (var i in brain.Decide(sim).intents)
                    {
                        if (i.action != "talk") continue;
                        talks++;
                        Assert.AreNotEqual(i.villagerId, i.target, "nobody talks to themselves");
                        Assert.IsNotNull(world.FindVillager(i.target), "talk targets a villager");
                    }
                    sim.Advance(0.25f);
                }
            }
            Assert.Greater(talks, 0);

            var solo = Synthetic("Solo", "A farming village", "meadow");
            solo.villagers.RemoveRange(1, 2);
            var soloSim = new VillageSimulation(solo);
            AdvanceTo(soloSim, 19f);
            for (var k = 0; k < 8; k++, soloSim.Advance(0.25f))
                Assert.AreNotEqual("talk", brain.Decide(soloSim).intents[0].action);
        }

        // ---------- Whispers ----------

        [Test]
        public void WhisperCardsAreShortDistinctAndOfThreeIntents()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            foreach (var plan in world.villagers)
            {
                for (var day = 1; day <= 12; day++)
                {
                    var cards = WhisperCards.For(plan, world.villagers, day, world);
                    Assert.AreEqual(3, cards.Count);
                    CollectionAssert.AllItemsAreUnique(cards);
                    foreach (var card in cards)
                    {
                        Assert.LessOrEqual(card.Length, WhisperCards.MaxLength, card);
                        Assert.IsTrue(char.IsUpper(card[0]), card);
                        StringAssert.EndsWith(".", card);
                        StringAssert.DoesNotContain(plan.name + " ", card, "a whisper speaks to them, not about them");
                        StringAssert.DoesNotContain("a stranger", card);
                        StringAssert.DoesNotContain(plan.goal, card, "goals are lowered inside a whisper");
                    }
                    CollectionAssert.AreEqual(cards, WhisperCards.For(plan, world.villagers, day, world));
                }
            }
            Assert.AreEqual(WhisperIntent.Help, WhisperCards.IntentAt(0));
            Assert.AreEqual(WhisperIntent.Mischief, WhisperCards.IntentAt(1));
            Assert.AreEqual(WhisperIntent.Wonder, WhisperCards.IntentAt(2));

            var lone = WhisperCards.For(new VillagerPlan { id = "solo", name = "Solo" }, null, 3);
            Assert.AreEqual(3, lone.Count);
            CollectionAssert.AllItemsAreUnique(lone);
        }

        [Test]
        public void WhisperCardsChangeWithTheDay()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            var seen = new HashSet<string>();
            for (var day = 1; day <= 8; day++) seen.Add(string.Join("|", WhisperCards.For(world.villagers[0], world.villagers, day, world)));
            Assert.Greater(seen.Count, 1);
        }

        [Test]
        public void AWhisperIsRememberedByTheVillagerWhoHeardIt()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            var sim = new VillageSimulation(world);
            var said = GestureRouter.DescribeWhisper(new HandTarget { Kind = TargetKind.Villager, Id = "bo", Name = "Bo" }, "Forgive Ada.");
            sim.RecordPlayerAction(said);
            var bo = sim.Find("bo");
            CollectionAssert.Contains(bo.Memory, "Day 1: the giant whispered: \"Forgive Ada.\"");
            Assert.IsEmpty(sim.Find("ada").Memory);

            Assert.IsTrue(sim.RecordWhisper("bo", "Forgive Ada."), "calling both records it once");
            Assert.AreEqual(1, bo.Memory.Count);
            Assert.IsFalse(sim.RecordWhisper("nobody", "Hello."));
            Assert.IsFalse(sim.RecordWhisper("bo", "  "));

            // Bounded, but the newest whisper outlasts ordinary days.
            for (var i = 0; i < 20; i++)
            {
                sim.ApplyTick(new TickResponse { intents = new List<VillagerIntent> { new VillagerIntent { villagerId = "bo", action = "walk", target = i % 2 == 0 ? "well" : "farm", mood = "calm" } } });
                Assert.LessOrEqual(bo.Memory.Count, VillageSimulation.MaxMemories);
            }
            CollectionAssert.Contains(bo.Memory, "Day 1: the giant whispered: \"Forgive Ada.\"");
        }

        [Test]
        public void TheWhisperedVillagerReactsToTheWords()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            var sim = new VillageSimulation(world);
            var said = GestureRouter.DescribeWhisper(new HandTarget { Kind = TargetKind.Villager, Id = "cy", Name = "Cy" }, "Name the brightest star first.");
            var r = new OfflineVillageBrain().Decide(sim, null, new List<string> { "Player: " + said });
            var cy = r.intents.Find(i => i.villagerId == "cy");
            StringAssert.Contains("Name the brightest star first.", cy.thought);
            Assert.IsNotNull(cy.say);
        }

        // ---------- Memory ----------

        [Test]
        public void MemoriesReadLikeADiary()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            var sim = new VillageSimulation(world);
            sim.ApplyTick(new TickResponse
            {
                intents = new List<VillagerIntent>
                {
                    new VillagerIntent { villagerId = "ada", action = "walk", target = "forge", mood = "proud" },
                    new VillagerIntent { villagerId = "bo", action = "rest", target = "house-b", mood = "calm" },
                    new VillagerIntent { villagerId = "cy", action = "talk", target = "ada", mood = "joyful", say = "Long day?" },
                },
            });
            Assert.AreEqual("Day 1: walked to the Ember Forge, proud of the work.", sim.Find("ada").Memory[0]);
            Assert.AreEqual("Day 1: rested at home.", sim.Find("bo").Memory[0]);
            Assert.AreEqual("Day 1: talked with Ada, happy. Said \"Long day?\"", sim.Find("cy").Memory[0]);
            foreach (var v in sim.Villagers) StringAssert.DoesNotContain("feeling", v.Memory[0]);

            // The same thing twice in a row is remembered once.
            sim.ApplyTick(new TickResponse { intents = new List<VillagerIntent> { new VillagerIntent { villagerId = "bo", action = "rest", target = "house-b", mood = "calm" } } });
            Assert.AreEqual(1, sim.Find("bo").Memory.Count);
        }

        // ---------- What the relay hears ----------

        [Test]
        public void TheTickRequestCarriesFaithAndRecentChronicle()
        {
            var world = Synthetic("Day Isle", "A farming village", "meadow");
            var sim = new VillageSimulation(world);
            var plain = TickRequestJson.Build(sim, new List<string>());
            StringAssert.DoesNotContain("\"faith\"", plain);
            StringAssert.DoesNotContain("\"recent\"", plain);

            sim.Faith = new Faith();
            for (var i = 0; i < 3; i++) sim.Faith.Record(IntentKind.Sun, 1);
            for (var i = 1; i <= 8; i++) sim.ApplyTick(new TickResponse { chronicle = $"Thing {i} happened." });
            var json = TickRequestJson.Build(sim, new List<string>());
            StringAssert.Contains("\"faith\":\"The village is curious about the giant. They hold that: the giant's open palm", json);
            StringAssert.Contains("\"recent\":[\"Day 1. Thing 3 happened.\",", json);
            StringAssert.Contains("\"Day 1. Thing 8 happened.\"]", json);
            StringAssert.DoesNotContain("Thing 2 happened", json);
            Assert.AreEqual(6, sim.RecentHistory().Count);
            StringAssert.EndsWith("]}", json);

            var explicitFaith = TickRequestJson.Build(sim, null, "The village is wary of the giant.");
            StringAssert.Contains("\"faith\":\"The village is wary of the giant.\"", explicitFaith);

            var longFaith = TickRequestJson.Build(sim, null, new string('a', 500));
            var m = Regex.Match(longFaith, "\"faith\":\"(a*)…\"");
            Assert.IsTrue(m.Success);
            Assert.Less(m.Groups[1].Value.Length, TickRequestJson.MaxText);
        }

        [Test]
        public void RecentChronicleKeepsTheVillagesDeedsAndTheGiantsWithoutRepeats()
        {
            var sim = new VillageSimulation(Synthetic("Day Isle", "A farming village", "meadow"));
            sim.RecordVillageEvent("Day 1. It is written: the giant's open palm parts the clouds.");
            sim.RecordPlayerAction("The giant made it rain over the farm.");
            sim.ApplyTick(new TickResponse { chronicle = "The giant made it rain over the farm." });
            CollectionAssert.AreEqual(new[]
            {
                "Day 1. It is written: the giant's open palm parts the clouds.",
                "Day 1. The giant made it rain over the farm.",
            }, sim.RecentHistory());
        }

        // ---------- The Showcase data ----------

        [Test]
        public void ShowcaseWorldsHaveDistinctHomesRealPlacesAndRichPeople()
        {
            var worlds = ShowcaseWorlds.Load();
            if (worlds.Count == 0) Assert.Ignore("Showcase folder not found from the test directory.");
            Assert.AreEqual(3, worlds.Count);
            var placeNouns = new[] { "smokehouse", "kiln", "pier", "temple", "market", "tower", "grove", "square", "stone", "dock", "bridge", "smithy", "lighthouse", "mill" };
            foreach (var pair in worlds)
            {
                var w = pair.Value;
                var homes = new HashSet<string>();
                foreach (var v in w.villagers)
                {
                    Assert.IsNotNull(w.FindStructure(v.home), $"{pair.Key}: {v.id} lives somewhere real");
                    Assert.IsTrue(homes.Add(v.home), $"{pair.Key}: {v.id} shares a home");
                    Assert.GreaterOrEqual(v.personality.Length, 40, $"{pair.Key}: {v.id} personality is one vivid sentence");
                    Assert.LessOrEqual(v.personality.Length, 120);
                    StringAssert.EndsWith(".", v.personality);
                    var goal = v.goal.ToLowerInvariant();
                    foreach (var noun in placeNouns)
                    {
                        if (!Regex.IsMatch(goal, "\\b" + noun + "\\b")) continue;
                        Assert.IsTrue(w.structures.Exists(s => s.name.ToLowerInvariant().Contains(noun)), $"{pair.Key}: {v.id}'s goal names a {noun} that isn't on the island");
                    }
                }
            }
            Assert.IsTrue(new VillageSimulation(worlds["dune-lanterns.json"]).Behaviour.Nocturnal, "the dune town wakes at night");
            Assert.IsTrue(worlds["glass-reef.json"].events.Exists(e => e.kind == "festival" && WorldBehaviour.IsSilent(e)), "the Night of Held Notes is silent");
            Assert.IsFalse(new VillageSimulation(worlds["ember-cove.json"]).Behaviour.Nocturnal);
        }
    }
}
