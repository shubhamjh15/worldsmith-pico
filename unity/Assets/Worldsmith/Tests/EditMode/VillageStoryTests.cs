// The village as a story: whispers that become errands, goals that finish, rain that lands somewhere real,
// gifts somebody finds, and lines that do not repeat. All plain C#, so these run in Unity and under dotnet.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Worldsmith.Core;
using Worldsmith.Core.Interaction;
using Worldsmith.Core.Net;
using Worldsmith.Core.Room;

namespace Worldsmith.Tests
{
    public class VillageStoryTests
    {
        private static WorldSpec World(params WorldEvent[] events) => new WorldSpec
        {
            title = "Story Isle",
            biome = "meadow",
            structures = new List<StructurePlan>
            {
                new StructurePlan { id = "well", kind = "well", name = "Old Well", cell = new Cell(8, 8) },
                new StructurePlan { id = "farm", kind = "farm", name = "Pumpkin Farm", cell = new Cell(12, 4) },
                new StructurePlan { id = "tower", kind = "tower", name = "Lookout", cell = new Cell(3, 12) },
                new StructurePlan { id = "ada-house", kind = "house", name = "Ada's House", cell = new Cell(10, 3) },
                new StructurePlan { id = "bo-house", kind = "house", name = "Bo's House", cell = new Cell(6, 7) },
                new StructurePlan { id = "cy-house", kind = "house", name = "Cy's House", cell = new Cell(4, 11) },
            },
            villagers = new List<VillagerPlan>
            {
                new VillagerPlan { id = "a", name = "Ada", role = "farmer", home = "ada-house", personality = "bold and loud", goal = "Grow the biggest pumpkin on the Pumpkin Farm" },
                new VillagerPlan { id = "b", name = "Bo", role = "well keeper", home = "bo-house", personality = "gentle and patient", goal = "Keep the Old Well full" },
                new VillagerPlan { id = "c", name = "Cy", role = "lookout", home = "cy-house", personality = "dreamy", goal = "Watch the sea from the Lookout" },
            },
            events = new List<WorldEvent>(events),
        };

        private static void Tick(VillageSimulation sim, OfflineVillageBrain brain, List<TickResponse> log = null)
        {
            var r = brain.Decide(sim, null, sim.DrainRecentEvents());
            log?.Add(r);
            sim.ApplyTick(r);
            sim.Advance(3f);
        }

        private static VillagerIntent Of(TickResponse r, string id) => r.intents.Find(i => i.villagerId == id);

        // ---------- Whispers become agendas ----------

        [Test]
        public void AMischiefWhisperSendsTheVillagerToConfrontSomeoneWhoAnswersBack()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            sim.RecordPlayerAction("A voice from the sky whispered to Ada: \"Move Bo's tools. Just a little.\"");
            var ada = sim.Find("a");
            Assert.IsNotNull(ada.Agenda);
            Assert.AreEqual(WhisperIntent.Mischief, ada.Agenda.Intent);
            Assert.AreEqual("b", ada.Agenda.Target);
            Assert.IsTrue(ada.Agenda.TargetIsVillager);

            var log = new List<TickResponse>();
            for (var t = 0; t < 4; t++) Tick(sim, brain, log);

            Assert.AreEqual("b", Of(log[0], "a").target, "Ada sets off for Bo straight away");
            Assert.IsTrue(log.Any(r => Of(r, "a").target == "b" && Of(r, "a").say != null), "Ada says something to Bo");
            Assert.IsTrue(log.Any(r => Of(r, "b").target == "a" && Of(r, "b").say != null), "Bo answers Ada aloud");
            Assert.IsTrue(ada.Memory.Any(m => m.Contains("Bo") && m.Contains("giant")), string.Join(" | ", ada.Memory));
            Assert.IsTrue(sim.Find("b").Memory.Any(m => m.Contains("Ada")), string.Join(" | ", sim.Find("b").Memory));
        }

        [Test]
        public void AHelpWhisperDoublesProgressAtTheGoalPlace()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            var ada = sim.Find("a");
            Assert.AreEqual("farm", ada.GoalPlace, "the goal's own words pick the place");
            Assert.IsTrue(sim.RecordWhisper("a", "Your hands know the way. Trust them.", WhisperIntent.Help));
            Assert.AreEqual("farm", ada.Agenda.Target);

            var log = new List<TickResponse>();
            var steps = new List<float>();
            for (var t = 0; t < 3; t++)
            {
                var before = ada.Progress;
                Tick(sim, brain, log);
                steps.Add(ada.Progress - before);
            }
            Assert.IsTrue(log.All(r => Of(r, "a").target == "farm"), "Ada goes to the farm while the help lasts");
            Assert.IsTrue(steps.Any(s => Math.Abs(s - 2 * VillageSimulation.ProgressPerWork) < 1e-4f),
                "a helped day of work counts double: " + string.Join(", ", steps));
            Assert.IsTrue(log.Any(r => Of(r, "a").say != null), "Ada says so, out loud");
        }

        [Test]
        public void AWonderWhisperClimbsTheLandmarkAndWritesADiscovery()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            sim.RecordWhisper("c", "Look up tonight. One star is new.", WhisperIntent.Wonder);
            Assert.AreEqual("tower", sim.Find("c").Agenda.Target);
            for (var t = 0; t < 3; t++) Tick(sim, brain);
            Assert.IsTrue(sim.Chronicle.Any(c => c.Contains("Cy") && c.Contains("Lookout")), string.Join(" | ", sim.Chronicle));
            Assert.IsTrue(sim.Find("c").Memory.Any(m => m.Contains("Lookout")), string.Join(" | ", sim.Find("c").Memory));
        }

        [Test]
        public void AWhisperCardTellsTheSimulationItsIntent()
        {
            var world = World();
            for (var index = 0; index < 3; index++)
            {
                var sim = new VillageSimulation(world);
                var card = WhisperCards.For(world.villagers[0], world.villagers, sim.Day, world)[index];
                Assert.IsTrue(sim.RecordWhisper("a", card), card);
                Assert.AreEqual(WhisperCards.IntentAt(index), sim.Find("a").Agenda.Intent, card);
            }
        }

        // ---------- Goals finish ----------

        [Test]
        public void AFinishedGoalIsCelebratedChronicledAndReplaced()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            var completions = new List<GoalCompletion>();
            sim.GoalCompleted += completions.Add;
            var ada = sim.Find("a");
            var oldGoal = ada.Goal;
            ada.Progress = 0.9f;
            sim.RecordWhisper("a", "Your hands know the way. Trust them.", WhisperIntent.Help);

            var log = new List<TickResponse>();
            for (var t = 0; t < 3; t++) Tick(sim, brain, log);

            Assert.AreEqual(1, completions.Count);
            Assert.AreEqual("a", completions[0].VillagerId);
            Assert.AreEqual("farm", completions[0].StructureId);
            Assert.AreEqual(1, sim.GoalsCompleted.Count);
            Assert.AreEqual(1, ada.GoalsDone);
            Assert.AreNotEqual(oldGoal, ada.Goal, "a new, smaller goal");
            Assert.Less(ada.Progress, 0.5f);
            Assert.IsTrue(sim.Chronicle.Any(c => c.Contains("Ada")), string.Join(" | ", sim.Chronicle));
            Assert.IsTrue(log.Any(r => Of(r, "a").action == "celebrate" && Of(r, "a").say != null), "Ada celebrates aloud");
        }

        // ---------- The giant's weather and gifts ----------

        [Test]
        public void RainLandsOnThePlaceItNames()
        {
            var sim = new VillageSimulation(World());
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Lookout");
            Assert.AreEqual("tower", sim.RainPlace.id);
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over the village", new Cell(12, 5));
            Assert.AreEqual("farm", sim.RainPlace.id, "'the village' falls back to the structure nearest the hand");
        }

        [Test]
        public void RainBreaksADroughtAndTheVillageSaysWhoSentIt()
        {
            var drought = new WorldEvent { day = 1, kind = "drought", description = "No rain for weeks; the well is low." };
            var sim = new VillageSimulation(World(drought));
            var brain = new OfflineVillageBrain();
            sim.Advance(0.25f);
            Assert.AreSame(drought, sim.Drought);
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Old Well");
            Assert.IsNull(sim.Drought);
            Assert.IsTrue(sim.IsResolved(drought));
            var log = new List<TickResponse>();
            Tick(sim, brain, log);
            Assert.IsTrue(sim.Chronicle.Any(c => c.EndsWith(VillageStory.DroughtBroken, StringComparison.Ordinal)), string.Join(" | ", sim.Chronicle));
            Assert.IsTrue(log[0].intents.Any(i => i.thought.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        [Test]
        public void SunAfterRainMakesARainbow()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
            Tick(sim, brain);
            sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Assert.AreEqual("farm", sim.RainbowPlace?.id);
            Tick(sim, brain);
            Assert.IsTrue(sim.Chronicle.Any(c => c.Contains("rainbow") && c.Contains("Pumpkin Farm")), string.Join(" | ", sim.Chronicle));
        }

        [Test]
        public void ARainbowIsOnlyCalledOutWhenItIsDrawn()
        {
            // The view can't draw it: no rainbow, no chronicle line, and nobody shouts about one.
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            StructurePlan asked = null;
            sim.ShowRainbow = place => { asked = place; return false; };
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
            Tick(sim, brain);
            sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Assert.AreEqual("farm", asked?.id, "the view is asked to draw it over the rain");
            Assert.IsNull(sim.RainbowPlace);
            var log = new List<TickResponse>();
            Tick(sim, brain, log);
            Assert.IsFalse(sim.Chronicle.Any(c => c.Contains("rainbow")), string.Join(" | ", sim.Chronicle));
            Assert.IsFalse(log.SelectMany(r => r.intents).Any(i => (i.say ?? "").IndexOf("rainbow", StringComparison.OrdinalIgnoreCase) >= 0));

            // Drawn: the same sun makes one, and the village says so.
            var shown = new VillageSimulation(World());
            var drawn = 0;
            shown.ShowRainbow = place => { drawn++; return true; };
            shown.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
            Tick(shown, brain);
            shown.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Assert.AreEqual(1, drawn);
            Assert.AreEqual("farm", shown.RainbowPlace?.id);
            var said = new List<TickResponse>();
            Tick(shown, brain, said);
            Assert.IsTrue(shown.Chronicle.Any(c => c.Contains("rainbow")), string.Join(" | ", shown.Chronicle));
            Assert.IsTrue(said.SelectMany(r => r.intents).Any(i => (i.say ?? "").IndexOf("rainbow", StringComparison.OrdinalIgnoreCase) >= 0));
            // One rainbow per rain: more sun asks for no second one.
            shown.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Assert.AreEqual(1, drawn);
        }

        [Test]
        public void TheNearestVillagerFindsTheGiantsGift()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            var cy = sim.Find("c");
            sim.RecordPlayerAction("A giant hand left a gift in the village", new Cell(cy.Cell.x, cy.Cell.y));
            var gift = sim.Gift;
            Assert.AreEqual("c", gift.FinderId);
            var log = new List<TickResponse>();
            for (var t = 0; t < 2; t++) Tick(sim, brain, log);
            Assert.AreEqual(gift.Target, Of(log[0], "c").target, "Cy goes to where it fell");
            Assert.IsNotNull(gift.Thing, "and finds out what it is");
            Assert.IsTrue(cy.Memory.Any(m => m.Contains("gift")), string.Join(" | ", cy.Memory));
            Assert.IsTrue(sim.Chronicle.Any(c => c.Contains("Cy") && c.Contains("gift")), string.Join(" | ", sim.Chronicle));
        }

        [Test]
        public void ATenetNamesThePlaceAndTheDeed()
        {
            var sim = new VillageSimulation(World());
            var faith = new Faith();
            sim.Faith = faith;
            string tenet = null;
            for (var i = 0; i < Faith.TenetAfter; i++)
            {
                sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Lookout");
                tenet = faith.Record(IntentKind.Rain, sim.Day) ?? tenet;
            }
            Assert.IsNotNull(tenet);
            StringAssert.Contains("rain", tenet);
            StringAssert.Contains("Lookout", tenet);
        }

        // ---------- Lines ----------

        [Test]
        public void WorkThoughtsNameTheirOwnTarget()
        {
            var world = World();
            var sim = new VillageSimulation(world);
            var brain = new OfflineVillageBrain();
            var log = new List<TickResponse>();
            for (var t = 0; t < 24; t++) Tick(sim, brain, log);
            var checkedLines = 0;
            foreach (var i in log.SelectMany(r => r.intents))
            {
                if (i.action != "build" && i.action != "gather" && i.action != "trade" && i.action != "pray") continue;
                var target = world.FindStructure(i.target);
                if (target == null) continue;
                var named = world.structures.Where(s => i.thought.Contains(s.name)).ToList();
                if (named.Count != 1) continue;
                checkedLines++;
                Assert.AreEqual(target.id, named[0].id, $"{i.villagerId} works at {target.name} but thinks: {i.thought}");
            }
            Assert.Greater(checkedLines, 5, "enough work lines name a place to check");
        }

        [Test]
        public void ShowcaseVillagersRarelyRepeatThemselves()
        {
            var worlds = ShowcaseWorlds.Load();
            if (worlds.Count == 0) Assert.Ignore("Showcase folder not found");
            foreach (var pair in worlds)
            {
                var world = pair.Value;
                var sim = new VillageSimulation(world);
                var faith = new Faith();
                sim.Faith = faith;
                var brain = new OfflineVillageBrain();
                WorldEvent active = null;
                var activeLeft = 0;
                sim.ScheduledEventStarted += e => { active = e; activeLeft = 2; };
                var v = world.villagers;
                var thoughts = v.ToDictionary(x => x.id, x => new List<string>());

                for (var tick = 0; tick < 40; tick++)
                {
                    void Giant(string desc, IntentKind kind, Cell? at = null)
                    {
                        if (at.HasValue) sim.RecordPlayerAction(desc, at.Value); else sim.RecordPlayerAction(desc);
                        var t = faith.Record(kind, sim.Day);
                        if (t != null) sim.RecordVillageEvent(t);
                    }
                    string Whisper(int who, int card) =>
                        $"A voice from the sky whispered to {v[who].name}: \"{WhisperCards.For(v[who], v, sim.Day, world)[card]}\"";
                    var s = world.structures;
                    switch (tick)
                    {
                        case 2: Giant($"The giant looked at {v[1].name} for a long time.", IntentKind.Watch); break;
                        case 4: Giant($"A giant hand darkened the sky and rain poured over {s[3 % s.Count].name}", IntentKind.Rain); break;
                        case 5: Giant($"The clouds parted over {s[3 % s.Count].name} and warm light poured down from a giant hand", IntentKind.Sun); break;
                        case 7: Giant(Whisper(0, 0), IntentKind.Whisper); break;
                        case 11: Giant(Whisper(1, 1), IntentKind.Whisper); break;
                        case 15: Giant("A giant hand left a gift in the village", IntentKind.PlaceGift, new Cell(7, 9)); break;
                        case 18: Giant("A giant hand darkened the sky and rain poured over the village", IntentKind.Rain, new Cell(8, 7)); break;
                        case 21: Giant(Whisper(2 % v.Count, 2), IntentKind.Whisper); break;
                        case 26: Giant($"A giant hand darkened the sky and rain poured over {s[1].name}", IntentKind.Rain); break;
                        case 27: Giant($"The giant looked at {v[0].name} for a long time.", IntentKind.Watch); break;
                    }
                    var ev = activeLeft > 0 ? active : null;
                    var r = brain.Decide(sim, ev, sim.DrainRecentEvents());
                    foreach (var i in r.intents)
                    {
                        Assert.LessOrEqual(i.thought.Length, OfflineVillageBrain.MaxThought, i.thought);
                        if (i.say != null) Assert.LessOrEqual(i.say.Length, OfflineVillageBrain.MaxSay, i.say);
                        StringAssert.DoesNotContain("whole plan, and I am sticking to it", i.thought);
                        var mine = thoughts[i.villagerId];
                        for (var back = 1; back <= 6 && back <= mine.Count; back++)
                            Assert.AreNotEqual(mine[mine.Count - back], i.thought, $"{pair.Key}: {i.villagerId} repeats itself on tick {tick}");
                        mine.Add(i.thought);
                    }
                    sim.ApplyTick(r);
                    sim.Advance(3f);
                    if (activeLeft > 0) activeLeft--;
                }
                var all = thoughts.Values.SelectMany(x => x).ToList();
                var distinct = all.Distinct().Count() / (double)all.Count;
                Assert.GreaterOrEqual(distinct, 0.7, $"{pair.Key}: only {distinct:P0} of thoughts are distinct");
            }
        }

        // ---------- Memory ----------

        [Test]
        public void MemoryKeepsTheStoryAndFoldsTheRoutine()
        {
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            sim.RecordPlayerAction("A voice from the sky whispered to Bo: \"Look up tonight. One star is new.\"");
            for (var t = 0; t < 48; t++) Tick(sim, brain);
            foreach (var v in sim.Villagers)
            {
                Assert.LessOrEqual(v.Memory.Count, VillageSimulation.MaxMemories, v.Plan.name);
                Assert.AreEqual(v.Memory.Count, v.Memory.Distinct().Count(), "no line twice");
            }
            var bo = sim.Find("b");
            Assert.IsTrue(bo.Memory.Any(m => m.Contains(VillageSimulation.WhisperMarker)), "the whisper outlives the routine: " + string.Join(" | ", bo.Memory));
            Assert.IsTrue(sim.Villagers.Any(v => v.Memory.Any(m => m.Contains("(x"))), "routine days are folded, not repeated");
        }

        // ---------- Whisper cards ----------

        [Test]
        public void NoTwoVillagersGetTheSameCardOnTheSameDay()
        {
            var worlds = ShowcaseWorlds.Load();
            worlds["story"] = World();
            foreach (var world in worlds.Values)
            {
                for (var day = 1; day <= 6; day++)
                {
                    var seen = new HashSet<string>();
                    foreach (var v in world.villagers)
                    {
                        var cards = WhisperCards.For(v, world.villagers, day, world);
                        Assert.AreEqual(3, cards.Count);
                        foreach (var c in cards)
                        {
                            Assert.LessOrEqual(c.Length, 60, c);
                            Assert.IsTrue(seen.Add(c), $"{world.title} day {day}: '{c}' offered twice");
                        }
                        for (var i = 0; i < 3; i++)
                            Assert.AreEqual(WhisperCards.IntentAt(i), WhisperCards.IntentOf(v, world.villagers, day, world, cards[i]), cards[i]);
                    }
                }
            }
            Assert.AreEqual(WhisperIntent.Help, WhisperCards.IntentAt(0));
            Assert.AreEqual(WhisperIntent.Mischief, WhisperCards.IntentAt(1));
            Assert.AreEqual(WhisperIntent.Wonder, WhisperCards.IntentAt(2));
        }

        // ---------- What the relay hears ----------

        [Test]
        public void TheTickRequestCarriesAgendaAndProgress()
        {
            var sim = new VillageSimulation(World());
            sim.Find("a").Progress = 0.5f;
            sim.RecordWhisper("a", "Move Bo's tools. Just a little.", WhisperIntent.Mischief);
            var json = TickRequestJson.Build(sim, new List<string>());
            StringAssert.Contains("\"progress\":0.5", json);
            StringAssert.Contains("\"agenda\":", json);
            StringAssert.Contains("Bo (b)", json);
        }

        [Test]
        public void SunThatRaisesARainbowIsWrittenAtOnce()
        {
            // The film's order: rain over the farm, then the open palm. One of each is enough for a tenet (and a shrine).
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain();
            var faith = new Faith();
            sim.Faith = faith;
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
            Assert.IsNull(faith.Record(IntentKind.Rain, sim.Day));
            Tick(sim, brain);
            sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            var tenet = faith.Record(IntentKind.Sun, sim.Day);
            Assert.IsNotNull(tenet);
            StringAssert.Contains("rainbow", tenet);
            StringAssert.Contains("Pumpkin Farm", tenet);

            // Sun with no rain before it is no wonder.
            var plain = new VillageSimulation(World());
            var other = new Faith();
            plain.Faith = other;
            plain.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Assert.IsNull(other.Record(IntentKind.Sun, plain.Day));
        }

        [Test]
        public void TheRainbowsTenetIsMetWithTheRainbowNotTheWriting()
        {
            // Round 10's film: rain, then the open palm and a rainbow, whose tenet raised a shrine in the same breath; the
            // villager under the rainbow said "So it is written.", which answers nothing on screen. Now they talk about
            // the rainbow in their own voice, the thought notes the shrine, and no line is said twice.
            List<string> Said(int seed, bool sameTurn, out List<TickResponse> log)
            {
                var sim = new VillageSimulation(World());
                var faith = new Faith();
                sim.Faith = faith;
                var brain = new OfflineVillageBrain(seed);
                var said = new List<string>();
                sim.VillagerSpoke += v => said.Add(v.Say);
                log = new List<TickResponse>();
                sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
                faith.Record(IntentKind.Rain, sim.Day);
                Tick(sim, brain, log);
                sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
                var tenet = faith.Record(IntentKind.Sun, sim.Day);
                Assert.IsNotNull(tenet);
                if (!sameTurn) Tick(sim, brain, log); // the rainbow is called out first; the tenet comes a turn later
                sim.RecordVillageEvent(tenet);
                Tick(sim, brain, log);
                return said;
            }
            foreach (var sameTurn in new[] { true, false })
                for (var seed = 1; seed <= 12; seed++)
                {
                    var said = Said(seed, sameTurn, out var log);
                    var all = string.Join(" | ", said);
                    foreach (var l in said) StringAssert.DoesNotContain("written", l.ToLowerInvariant(), $"seed {seed}: {all}");
                    Assert.AreEqual(said.Count, said.Distinct().Count(), $"seed {seed}: a line said twice: {all}");
                    var last = log[log.Count - 1].intents.Find(i => i.say != null);
                    Assert.IsNotNull(last, $"seed {seed}: someone speaks under the rainbow");
                    Assert.IsTrue(last.say.ToLowerInvariant().Contains("rainbow") || OfflineVillageBrain.RainbowAgain.Contains(last.say),
                        $"seed {seed}: \"{last.say}\" is about the rainbow");
                    Assert.AreEqual(VillageVocabulary.Celebrate, last.action);
                    StringAssert.Contains("shrine", last.thought);
                    Assert.LessOrEqual(last.say.Length, OfflineVillageBrain.MaxSay);
                    for (var i = 1; i < said.Count; i++)
                        Assert.AreNotEqual(OfflineVillageBrain.Opener(said[i - 1]), OfflineVillageBrain.Opener(said[i]),
                            $"seed {seed}: \"{said[i - 1]}\" then \"{said[i]}\"");
                }
            // Any other tenet is still repeated as a teaching.
            var plain = new VillageSimulation(World());
            Assert.IsFalse(OfflineVillageBrain.RainbowJustRaised(plain, "the giant's open palm parted the clouds and raised a rainbow."),
                "no rainbow was raised in this village");
            Assert.IsFalse(OfflineVillageBrain.RainbowJustRaised(null, "a rainbow"));
            foreach (var line in OfflineVillageBrain.RainbowAgain) Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
        }

        [Test]
        public void TheGiantsRainbowIsAskedAboutAfterDarkAndAnsweredThatNight()
        {
            // Round 9's film: rain, sun and a rainbow, and then the village never wondered about it on screen, because
            // the question was only ever a chance line on a Talk turn. Now a rainbow always raises it: once the village
            // has called the rainbow out, the dreamiest villager free to talk asks what it means, and the one asked answers,
            // naming the giant's rainbow; it is asked once, not again every turn. Round 11's film asked it by day, under the
            // rainbow, and answered it 18 s later in the night: both are said after dark now, one turn apart.
            foreach (var tenetLater in new[] { true, false })
                for (var seed = 1; seed <= 12; seed++)
                {
                    var sim = new VillageSimulation(World());
                    var faith = new Faith();
                    sim.Faith = faith;
                    var brain = new OfflineVillageBrain(seed);
                    var log = new List<TickResponse>();
                    var hours = new List<float>();
                    void Turn()
                    {
                        hours.Add(sim.Hour);
                        Tick(sim, brain, log);
                    }
                    sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
                    faith.Record(IntentKind.Rain, sim.Day);
                    Turn();
                    sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
                    Assert.AreEqual("farm", sim.RainbowPlace?.id);
                    var tenet = faith.Record(IntentKind.Sun, sim.Day);
                    if (!tenetLater) sim.RecordVillageEvent(tenet);
                    var day = sim.Day;
                    Turn(); // the rainbow is called out
                    if (tenetLater) sim.RecordVillageEvent(tenet);
                    while (sim.Day == day && log.Count < 12) Turn(); // the rest of that day and its evening

                    var asks = new List<(int turn, VillagerIntent intent, string of)>();
                    for (var t = 0; t < log.Count; t++)
                        foreach (var i in log[t].intents)
                            foreach (var v in sim.World.villagers)
                                if (i.say == OfflineVillageBrain.AskWhatItMeans(v.name)) asks.Add((t, i, v.id));
                    var all = string.Join(" | ", log.SelectMany(r => r.intents).Where(i => i.say != null).Select(i => i.say));
                    Assert.AreEqual(1, asks.Count, $"seed {seed}: the question is asked once: {all}");
                    var (askTurn, ask, asked) = asks[0];
                    Assert.AreEqual("c", ask.villagerId, $"seed {seed}: Cy, the dreamy one, wonders aloud");
                    Assert.AreEqual(VillageVocabulary.Talk, ask.action);
                    Assert.AreEqual(asked, ask.target, "they turn to the one they ask");
                    Assert.IsTrue(OfflineVillageBrain.Dark(hours[askTurn]), $"seed {seed}: asked after dark, not at {hours[askTurn]:F1}");
                    // The turns between the rainbow's (log 1) and the question's are all by day: it is asked on the first dark one.
                    for (var t = 2; t < askTurn; t++)
                        Assert.IsFalse(OfflineVillageBrain.Dark(hours[t]), $"seed {seed}: kept past dark at {hours[t]:F1}, asked at {hours[askTurn]:F1}");

                    var answerTurn = -1;
                    VillagerIntent answer = null;
                    for (var t = askTurn + 1; t < log.Count && answer == null; t++)
                    {
                        answer = log[t].intents.Find(i => i.villagerId == asked && i.target == ask.villagerId && i.action == VillageVocabulary.Talk && i.say != null);
                        answerTurn = t;
                    }
                    Assert.IsNotNull(answer, $"seed {seed}: the question is answered that night: {all}");
                    Assert.IsTrue(OfflineVillageBrain.Dark(hours[answerTurn]), $"seed {seed}: answered after dark, not at {hours[answerTurn]:F1}");
                    Assert.AreEqual(askTurn + 1, answerTurn, $"seed {seed}: answered on the turn after the question");
                    StringAssert.Contains("Why else", answer.say);
                    StringAssert.Contains("rainbow", answer.say);
                    Assert.LessOrEqual(answer.say.Length, OfflineVillageBrain.MaxSay);
                    Assert.IsNull(sim.Find(asked).MeaningAskedBy, "answered, so no longer waiting");
                }
        }

        [Test]
        public void ARainbowQuestionStillWaitsForTheVillagerAskedIfTheNightNeverComes()
        {
            // A question about the rainbow waits for dark, but never longer than a question may wait: then it is answered.
            var sim = new VillageSimulation(World());
            var brain = new OfflineVillageBrain(5);
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
            Tick(sim, brain);
            sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Tick(sim, brain);
            Assert.IsFalse(OfflineVillageBrain.Dark(sim.Hour), "still day");
            var asked = sim.Find("b");
            var ask = new TickResponse();
            ask.intents.Add(new VillagerIntent { villagerId = "c", action = VillageVocabulary.Talk, target = "b", mood = "curious", say = OfflineVillageBrain.AskWhatItMeans("Bo") });
            sim.ApplyTick(ask);
            Assert.AreEqual("c", asked.MeaningAskedBy);
            Assert.AreEqual(sim.Turn - 1, sim.LastMeaningQuestionTurn);
            VillagerIntent answer = null;
            var waited = 0;
            for (; waited < OfflineVillageBrain.MeaningWaitTurns && answer == null; waited++)
            {
                var r = brain.Decide(sim);
                Assert.IsNull(r.intents.Find(i => i.say != null && i.say.StartsWith("What do you think it means")), "asked once only");
                var bo = Of(r, "b");
                if (bo.target == "c" && bo.say != null) answer = bo;
                sim.ApplyTick(r); // the clock stands still: the night never comes
            }
            Assert.IsNotNull(answer, "answered by day once the wait ran out");
            Assert.AreEqual(OfflineVillageBrain.MeaningWaitTurns, waited, "held by day until then");
            StringAssert.Contains("rainbow", answer.say);
        }

        [Test]
        public void TheFaithAnswerOpensOnTheThoughtNotOnTheDeed()
        {
            // Round 10's judges: "The giant's rain and sun made a rainbow. It cares, I think." retold what the film had just
            // shown. The thought comes first now, and the deed only as the question that backs it.
            var sim = new VillageSimulation(World());
            sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
            sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
            Assert.AreEqual("rainbow", OfflineVillageBrain.NewestDeed(sim, out _));
            Assert.AreEqual("It cares, I think. Why else a rainbow?", OfflineVillageBrain.Meaning(sim, Temper.Gentle, 0));
            foreach (Temper t in Enum.GetValues(typeof(Temper)))
                for (var pick = 0; pick < 2; pick++)
                {
                    var line = OfflineVillageBrain.Meaning(sim, t, pick);
                    StringAssert.EndsWith("Why else a rainbow?", line);
                    StringAssert.DoesNotStartWith("The giant", line);
                    Assert.LessOrEqual(line.Length, OfflineVillageBrain.MaxSay, line);
                }
        }

        [Test]
        public void TheRainLineAndTheRainbowLineNeverOpenAlike()
        {
            // The film's beat: rain over a place, then the open palm and a rainbow. The two calls follow each other on
            // screen, so they must not sound like one villager saying "Oh..." twice; and every take says the same.
            List<string> Said(int seed)
            {
                var world = World();
                var sim = new VillageSimulation(world);
                var brain = new OfflineVillageBrain(seed);
                var said = new List<string>();
                sim.VillagerSpoke += v => said.Add(v.Say);
                sim.RecordPlayerAction("A giant hand darkened the sky and rain poured over Pumpkin Farm");
                Tick(sim, brain);
                sim.RecordPlayerAction("The clouds parted over Pumpkin Farm and warm light poured down from a giant hand");
                Tick(sim, brain);
                return said;
            }
            for (var seed = 1; seed <= 12; seed++)
            {
                var said = Said(seed);
                CollectionAssert.AreEqual(said, Said(seed), "deterministic");
                Assert.IsTrue(said.Any(l => l.ToLowerInvariant().Contains("rainbow")), string.Join(" | ", said));
                Assert.IsTrue(said.Any(l => l.ToLowerInvariant().Contains("rain") && !l.ToLowerInvariant().Contains("rainbow")), string.Join(" | ", said));
                for (var i = 1; i < said.Count; i++)
                    Assert.AreNotEqual(OfflineVillageBrain.Opener(said[i - 1]), OfflineVillageBrain.Opener(said[i]),
                        $"seed {seed}: \"{said[i - 1]}\" then \"{said[i]}\"");
                foreach (var l in said) StringAssert.DoesNotStartWith("Oh...", l);
            }
        }
    }
}
