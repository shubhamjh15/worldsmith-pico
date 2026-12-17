// Decides villager intents without any network, so Showcase mode and a dropped connection
// still give a living village. Deterministic for a given world, simulation state and seed, so it is
// testable and the demo plays the same way every take.
//
// This is what a judge reads in the offline build, so it is written to read like a storybook:
// - every villager picks WHERE they are going first and then thinks about that actual place, so a
//   thought never names somewhere they are not;
// - a whisper becomes an Agenda in the simulation and is acted on here: a mischief visit with words
//   said and answered, help that sends them back to their goal, wonder that sends them to the landmark;
// - goals grow toward completion and are celebrated, the giant's rain lands on a named place and can
//   break a drought, sun after rain makes a rainbow, gifts are found by whoever is nearest;
// - every situation has a dozen or more lines (OfflineVillageBrain.Lines.cs), coloured by the villager's
//   temper and the world's tone, and a villager does not reuse a line it used in its last turns
//   (VillagerState.RecentLines).
// Moods and actions only ever come from VillageVocabulary, the same closed sets the relay enforces.
using System;
using System.Collections.Generic;
using Worldsmith.Core.Interaction;
using V = Worldsmith.Core.VillageVocabulary;

namespace Worldsmith.Core
{
    public sealed partial class OfflineVillageBrain
    {
        /// <summary>Longest thought and spoken line the offline village writes (the relay allows 160 and 60).</summary>
        public const int MaxThought = 120;
        public const int MaxSay = 60;
        /// <summary>A villager never reuses one of its last this-many lines while another is available.</summary>
        public const int AvoidRecent = 6;

        private readonly int _seed;

        public OfflineVillageBrain(int seed = 7)
        {
            _seed = seed;
        }

        /// <summary>
        /// Activity that fits the time of day, any event that is running, and what the simulation says is
        /// pending (whispers, answers owed, goals reached, gifts). When <paramref name="recent"/> holds something
        /// the giant or the village just did, one villager reacts to the newest of it in words.
        /// </summary>
        public TickResponse Decide(VillageSimulation sim, WorldEvent activeEvent = null, IList<string> recent = null)
        {
            var response = new TickResponse();
            if (activeEvent != null && sim.IsResolved(activeEvent)) activeEvent = null; // the giant already ended it
            var reacting = React(sim, recent, out var reaction);
            var asker = WonderAsker(sim, activeEvent, reacting, reaction);
            for (int i = 0; i < sim.Villagers.Count; i++)
            {
                if (i == reacting) { response.intents.Add(reaction); continue; }
                var who = new Who(sim, sim.Villagers[i], new Random(Hash(_seed, sim.Day, (int)(sim.Hour * 4f), i)));
                response.intents.Add(DecideOne(who, activeEvent, asker));
            }
            if (WorldBehaviour.IsSilent(activeEvent))
                foreach (var intent in response.intents) intent.say = null;
            if (activeEvent != null)
                response.chronicle = activeEvent.description;
            return response;
        }

        // ---------- Who a line is for ----------

        /// <summary>Everything a line needs about the villager it is written for.</summary>
        private sealed class Who
        {
            public readonly VillageSimulation Sim;
            public readonly VillagerState State;
            public readonly WorldSpec World;
            public readonly WorldBehaviour B;
            public readonly WorldTone Tone;
            public readonly Random Rng;
            public readonly Temper Temper;
            public readonly List<VillagerPlan> Others = new List<VillagerPlan>();

            public Who(VillageSimulation sim, VillagerState state, Random rng)
            {
                Sim = sim;
                State = state;
                World = sim.World;
                B = sim.Behaviour;
                Tone = B.Tone;
                Rng = rng;
                Temper = VillageText.TemperOf(state.Plan.personality);
                foreach (var p in World.villagers) if (p != null && p.id != state.Plan.id) Others.Add(p);
            }

            public string Id => State.Plan.id;
            public string Name => State.Plan.name;
            /// <summary>The current goal, ready to sit inside a sentence: "forge a bell loud enough to warn the whole cove".</summary>
            public string Goal => VillageText.GoalFragment(State.Goal ?? State.Plan.goal);
            public StructurePlan GoalPlan => World.FindStructure(State.GoalPlace);
            /// <summary>The goal's place mid-sentence: "the Obsidian Smithy".</summary>
            public string Gp => VillageText.Place(GoalPlan, "home");
            public string GpCap => VillageText.Capital(Gp);
            public string Prop => VillagePlaces.Prop(State.Plan);
            public string PropCap => VillageText.Capital(Prop);
            public string Ground => Tone.Ground;
            public string Waking => B.Waking;
            public StructurePlan Near => VillagePlaces.Nearest(World, State.Cell);
            public string Landmark => VillageText.Place(World.FindStructure(VillagePlaces.Landmark(World)));
            public float Progress => State.Progress;

            /// <summary>"this morning", "this afternoon", "this evening", "tonight", "past midnight".</summary>
            public string Part
            {
                get
                {
                    var h = Sim.Hour;
                    if (B.Nocturnal) return h >= 0f && h < 5f ? "past midnight" : "tonight";
                    return h < 12f ? "this morning" : h < 17f ? "this afternoon" : "this evening";
                }
            }

            public string Pick(params string[] options) => options[Rng.Next(options.Length)];
            public bool Chance(int oneIn) => Rng.Next(oneIn) == 0;
            private VillagerPlan _friend;
            /// <summary>One other villager, the same one for the whole of this turn's line.</summary>
            public VillagerPlan Friend => _friend ?? (_friend = Others.Count > 0 ? Others[Rng.Next(Others.Count)] : null);
            public string FriendName => Friend?.name ?? "my neighbour";

            /// <summary>One line per temper, in Temper order: Steady, Bold, Gentle, Wry, Dreamy.</summary>
            public string ByTemper(string steady, string bold, string gentle, string wry, string dreamy)
            {
                switch (Temper)
                {
                    case Temper.Bold: return bold;
                    case Temper.Gentle: return gentle;
                    case Temper.Wry: return wry;
                    case Temper.Dreamy: return dreamy;
                    default: return steady;
                }
            }

            /// <summary>Two spoken lines per temper, one picked: (steady, steady, bold, bold, ...).</summary>
            public string SayByTemper(params string[] pairs)
            {
                var t = (int)Temper * 2;
                if (pairs.Length < 10) return pairs[Math.Min(pairs.Length - 1, (int)Temper)];
                var pick = pairs[t + Rng.Next(2)];
                var other = pairs[t + (pick == pairs[t] ? 1 : 0)];
                return Fresh(pick, other, Sim.LastSaid, State.Say);
            }
        }

        // ---------- One villager's turn ----------

        private static VillagerIntent DecideOne(Who w, WorldEvent ev, VillagerState wonderAsker)
        {
            var s = w.State;
            var sim = w.Sim;
            var storm = ev != null && (ev.kind == "storm" || ev.kind == "eruption");
            if (storm) return Shelter(w, ev);
            if (s.CompletedTurn == sim.Turn && s.CompletedGoal != null) return Celebrate(w);
            if (s.AnswerTo != null && sim.Turn >= s.AnswerTurn) return AnswerVisit(w);
            if (s.Agenda != null) return FollowAgenda(w);
            var gift = sim.Gift;
            if (gift != null && gift.FinderId == s.Plan.id)
            {
                if (gift.FoundTurn == sim.Turn) return ShowGift(w);
                if (gift.FoundTurn < 0 && gift.Turn < sim.Turn) return SeekGift(w);
            }
            var phase = w.B.PhaseAt(sim.Hour);
            if (sim.DroughtBrokenTurn == sim.Turn && phase != DayPhase.Asleep) return DroughtOver(w, null);
            // A friend's "What do you think it means?" is answered on the next turn even at dusk or in the dark (the
            // question never hangs over the film's night), and while awake for a while after that.
            var answer = AnswerMeaning(w, phase);
            if (answer != null) return answer;
            // The giant's rainbow always raises the question: one villager (WonderAsker) asks a friend what it means.
            if (s == wonderAsker)
            {
                var ask = AskAfterWonder(w);
                if (ask != null) return ask;
            }
            if (ev != null)
            {
                var happening = DuringEvent(w, ev);
                if (happening != null) return happening;
            }
            switch (phase)
            {
                case DayPhase.Asleep: return Sleep(w);
                case DayPhase.Social: return Unwind(w);
                default: return Work(w);
            }
        }

        private static VillagerIntent Work(Who w)
        {
            var world = w.World;
            var s = w.State;
            var goalPlace = s.GoalPlace;
            var rolePlace = VillagePlaces.RolePlace(world, s.Plan);
            if (rolePlace == goalPlace) rolePlace = null;
            var roll = w.Rng.Next(100);

            // A drought pulls everyone to the water now and then until the giant breaks it.
            if (w.Sim.Drought != null && roll < 25)
            {
                var well = VillagePlaces.Find(world, "well") ?? VillagePlaces.Gathering(world);
                return Intent(w, V.Gather, well, V.Worried, Choose(w, DroughtLines(w, world.FindStructure(well))), null);
            }

            if (goalPlace != null && (roll < 62 || (rolePlace == null && roll < 82)))
            {
                var place = world.FindStructure(goalPlace);
                if (w.Chance(7)) return Intent(w, V.Walk, goalPlace, WorkMood(w), Choose(w, WalkLines(w, place)), null);
                return Intent(w, WorkAction(w, place), goalPlace, WorkMood(w), Choose(w, GoalWorkLines(w)), null);
            }
            if (rolePlace != null && roll < 84)
            {
                var place = world.FindStructure(rolePlace);
                return Intent(w, ActionAt(place), rolePlace, WorkMood(w), Choose(w, RoleWorkLines(w, place)), null);
            }

            var errand = Errand(w);
            if (errand == null) return Intent(w, V.Rest, s.Plan.home, V.Calm, Choose(w, RestLines(w, world.FindStructure(s.Plan.home))), null);
            var action = w.Chance(3) ? V.Walk : ActionAt(errand);
            var lines = action == V.Walk ? WalkLines(w, errand) : ErrandLines(w, errand);
            return Intent(w, action, errand.id, WorkMood(w), Choose(w, lines), null);
        }

        /// <summary>Somewhere else worth an errand: not their goal's place, and not a house unless a neighbour lives there.</summary>
        private static StructurePlan Errand(Who w)
        {
            var options = new List<StructurePlan>();
            foreach (var st in w.World.structures)
            {
                if (st.id == w.State.GoalPlace || st.id == w.State.Plan.home) continue;
                if (st.kind == "house" && !w.World.villagers.Exists(v => v.home == st.id)) continue;
                options.Add(st);
            }
            return options.Count == 0 ? null : options[w.Rng.Next(options.Count)];
        }

        private static string WorkMood(Who w)
        {
            var moods = new List<string>();
            switch (w.Temper)
            {
                case Temper.Bold: moods.AddRange(new[] { V.Proud, V.Joyful, V.Calm }); break;
                case Temper.Gentle: moods.AddRange(new[] { V.Calm, V.Calm, V.Curious }); break;
                case Temper.Dreamy: moods.AddRange(new[] { V.Curious, V.Calm, V.Joyful }); break;
                default: moods.AddRange(new[] { V.Calm, V.Proud, V.Calm }); break;
            }
            if ((w.State.Goal ?? "").IndexOf("before", StringComparison.OrdinalIgnoreCase) >= 0 && w.Progress < 0.5f) moods.Add(V.Worried);
            if (w.Progress >= 0.75f) moods.Add(V.Proud);
            if (w.Sim.Drought != null) moods.Add(V.Worried);
            return moods[w.Rng.Next(moods.Count)];
        }

        /// <summary>What working at a place looks like for this villager: a lantern maker builds even in the square.</summary>
        private static string WorkAction(Who w, StructurePlan place)
        {
            switch (VillagePlaces.RoleKind(w.State.Plan))
            {
                case "workshop": return V.Build;
                case "farm":
                case "dock":
                case "well": return V.Gather;
                case "market": return V.Trade;
                case "temple": return V.Pray;
            }
            return ActionAt(place);
        }

        private static VillagerIntent Sleep(Who w) =>
            Intent(w, V.Rest, w.State.Plan.home, V.Calm, Choose(w, SleepLines(w)), null);

        private static VillagerIntent Unwind(Who w)
        {
            var friend = w.Friend;
            if (friend != null && w.Rng.Next(5) < 3)
            {
                var say = w.Chance(2) ? TalkSay(w, friend) : null;
                return Intent(w, V.Talk, friend.id, w.Pick(V.Calm, V.Joyful), Choose(w, TalkLines(w, friend)), say);
            }
            var gather = w.World.FindStructure(VillagePlaces.Gathering(w.World));
            return Intent(w, V.Rest, gather?.id, V.Calm, Choose(w, RestLines(w, gather)), null);
        }

        private static VillagerIntent Shelter(Who w, WorldEvent ev)
        {
            var mood = w.ByTemper(V.Worried, V.Worried, V.Afraid, V.Worried, V.Afraid);
            var say = w.Chance(2) ? w.SayByTemper("Shutters down. Inside.", "Everyone in, now.", "Everyone inside, now!", "Move, move, inside!",
                "Please, get inside!", "Hurry, please!", "Lovely weather. Inside!", "Bracing. Inside!", "Can you hear it coming?", "It's talking. Listen!") : null;
            return Intent(w, V.Flee, w.State.Plan.home, mood, Choose(w, ShelterLines(w, ev)), say);
        }

        private static VillagerIntent DuringEvent(Who w, WorldEvent ev)
        {
            var world = w.World;
            var at = EventPlace(world, ev);
            switch (ev.kind)
            {
                case "festival":
                {
                    var place = world.FindStructure(at ?? VillagePlaces.Gathering(world));
                    if (WorldBehaviour.IsSilent(ev))
                        return Intent(w, V.Celebrate, place?.id, w.Pick(V.Calm, V.Joyful), Choose(w, SilentFestivalLines(w, place)), null);
                    // With a crossing just laid or new ground just reached, that is what the feast talks about (round 10's
                    // film said "Isn't it lovely?" on the new bridge at dawn).
                    var crossing = CrossingCalls(w.Sim);
                    string say = null;
                    if (w.Chance(2))
                        say = w.SayByTemper(crossing ?? new[] { $"A good {w.Waking} for it.", "Save some for later.", "Come on, everyone, dance!", "Louder! Again!",
                            "Isn't it lovely?", "Come and sit with us.", "Mind my feet, please.", "Who taught you to dance?", "It feels like a dream.", "Look at all the lights!" });
                    return Intent(w, V.Celebrate, place?.id, V.Joyful, Choose(w, FestivalLines(w, place)), say);
                }
                case "drought":
                {
                    var well = world.FindStructure(VillagePlaces.Find(world, "well") ?? at ?? VillagePlaces.Gathering(world));
                    var say = w.Chance(3) ? w.ByTemper("Small cups, everyone.", "Take only what you need!", "Is there enough for us?", "Thirsty work, this.", "Maybe the giant will send rain.") : null;
                    return Intent(w, V.Gather, well?.id, V.Worried, Choose(w, DroughtLines(w, well)), say);
                }
                case "visitor":
                {
                    var place = world.FindStructure(VillagePlaces.Find(world, "market") ?? VillagePlaces.Find(world, "dock") ?? at ?? VillagePlaces.Gathering(world));
                    var say = w.Chance(2) ? w.ByTemper("Welcome. Come and rest.", "Welcome! What have you brought?", "Hello... where are you from?", "Lost, are we?", "Did you come from very far?") : null;
                    return Intent(w, V.Trade, place?.id, V.Curious, Choose(w, VisitorLines(w, place)), say);
                }
                case "discovery":
                {
                    var place = world.FindStructure(at ?? VillagePlaces.Gathering(world));
                    var say = w.Chance(3) ? w.ByTemper("Careful, let me look.", "Let me see!", "What is it?", "Probably just a rock.", "I knew something was there.") : null;
                    return Intent(w, V.Walk, place?.id, V.Curious, Choose(w, DiscoveryLines(w, place)), say);
                }
            }
            return null;
        }

        /// <summary>
        /// What the village calls out about its newest crossing off the book, two lines per temper in Temper order: about
        /// the bridge, rope or ladder while it is new, and about the ground it reached once that is named ("To Far Table,
        /// everyone!"). Null unless a crossing began or a ground was named today or yesterday (VillageSimulation.Crossing).
        /// </summary>
        public static string[] CrossingCalls(VillageSimulation sim)
        {
            if (sim?.Crossing == null) return null;
            var n = sim.Crossing;
            var over = n == "ladder" ? "up" : n == "rope" ? "down" : "across";
            var g = sim.NewGround;
            if (g != null && sim.Day - sim.NewGroundDay <= 1)
            {
                var gc = VillageText.Capital(g);
                return Fit(new[]
                {
                    $"{gc} is ours now.", $"The {n} held. Good.",
                    $"To {g}, everyone!", $"First feast on {g}!",
                    WellLine(gc), $"{gc} feels like home already.",
                    $"{gc}. Bigger than it looked.", $"We'll want a longer {n} next.",
                    $"Can you see the book from {g}?", $"Is {g} in the story now?",
                }, n, over);
            }
            if (sim.CrossingDay < 0 || sim.Day - sim.CrossingDay > 1) return null;
            return Fit(new[]
            {
                $"Steady on the {n}, everyone.", $"One step at a time on the {n}.",
                $"Who's first {over} the {n}?", $"Off the book we go!",
                $"Careful on the {n}, please.", $"Look how far the {n} reaches.",
                $"A {n} off the book. What next?", $"Don't look down from the {n}.",
                $"Where does the {n} end, I wonder?", "There's more world past the edge!",
            }, n, over);
        }

        /// <summary>
        /// What a villager standing at the new ground's outpost says about it: "Far Table needs a well, I think." (the line
        /// CrossingCalls gives the feast), whatever day it is, as long as the ground has a name. A name too long for a slip
        /// gives the same short line about the crossing that CrossingCalls puts in its place. Null before any ground is named.
        /// </summary>
        public static string OutpostCall(VillageSimulation sim) => OutpostCall(sim, sim?.NewGround);

        /// <summary>
        /// The same line about the outpost named <paramref name="ground"/>: the name on the outpost's own sign, which outlives
        /// the sim's NewGround (round 13's film: a later crossing begun cleared it, and "Far Table" stood silent under its sign).
        /// Null when the name is empty.
        /// </summary>
        public static string OutpostCall(VillageSimulation sim, string ground)
        {
            var g = ground?.Trim();
            if (string.IsNullOrWhiteSpace(g)) return null;
            var n = string.IsNullOrWhiteSpace(sim?.Crossing) ? "bridge" : sim.Crossing;
            var over = n == "ladder" ? "up" : n == "rope" ? "down" : "across";
            // Swapped as it is in CrossingCalls, where it stands fifth (an even place).
            return FitOne(WellLine(VillageText.Capital(g)), 4, n, over);
        }

        private static string WellLine(string ground) => $"{ground} needs a well, I think.";

        /// <summary>Swaps a line a long ground name makes too long for a short one about the crossing itself.</summary>
        private static string[] Fit(string[] lines, string n, string over)
        {
            for (var i = 0; i < lines.Length; i++) lines[i] = FitOne(lines[i], i, n, over);
            return lines;
        }

        private static string FitOne(string line, int place, string n, string over) =>
            line.Length > MaxSay || line.Split(' ').Length > MaxSayWords
                ? (place & 1) == 0 ? $"The {n} held!" : $"Who's next {over} the {n}?"
                : line;

        // ---------- Whispers, answers, goals and gifts ----------

        private static VillagerIntent FollowAgenda(Who w)
        {
            var a = w.State.Agenda;
            var q = QuoteOf(a.Words);
            if (a.TargetIsVillager)
            {
                var other = w.Sim.Find(a.Target);
                var o = other?.Plan.name ?? "them";
                if (a.Stage == AgendaStage.Aftermath)
                    return Intent(w, V.Rest, null, w.Pick(V.Curious, V.Calm), Choose(w, VisitAftermathLines(w, o)), null);
                if (a.Turns == 0)
                {
                    var say = HeardSay(w, a.Words);
                    return Intent(w, V.Walk, a.Target, a.Flavour == "share" ? V.Joyful : V.Curious, Choose(w, HeardVisitLines(w, q, o, a.Flavour)), say);
                }
                var mood = a.Flavour == "share" ? V.Joyful : a.Flavour == "suspect" ? V.Angry : a.Flavour == "boast" ? V.Proud : V.Curious;
                return Intent(w, V.Talk, a.Target, mood, Choose(w, VisitLines(w, o, a.Flavour)), VisitSay(w, o, a.Flavour));
            }
            var place = w.World.FindStructure(a.Target);
            if (a.Intent == WhisperIntent.Help)
            {
                if (a.Turns == 0)
                    return Intent(w, WorkAction(w, place), a.Target, V.Joyful, Choose(w, HeardHelpLines(w, q)), HeardSay(w, a.Words));
                return Intent(w, WorkAction(w, place), a.Target, w.Pick(V.Proud, V.Joyful), Choose(w, HelpLines(w, q)), null);
            }
            if (a.Stage == AgendaStage.Aftermath)
            {
                var sayW = w.ByTemper("I saw it. I know what I saw.", "Everyone! You have to see this!", "I saw something... up there.", "Nobody will believe me. Fine.", "It was real. It was real!");
                return Intent(w, V.Rest, a.Target, w.Pick(V.Joyful, V.Curious), Choose(w, WonderLines(w, place, a.Sight)), sayW);
            }
            return Intent(w, V.Walk, a.Target, V.Curious, Choose(w, HeardWonderLines(w, q, place)), a.Turns == 0 ? HeardSay(w, a.Words) : null);
        }

        /// <summary>
        /// What a villager says out loud when the giant's whisper lands: an answer to those words, in their own temper
        /// (WhisperReply), never a stock "I heard you" that could follow any whisper.
        /// </summary>
        private static string HeardSay(Who w, string words) =>
            WhisperReply.For(words, w.State.Plan, w.World.villagers, w.World, w.Rng.Next(2));

        /// <summary>
        /// What a villager calls out when the giant's rain and sun make a rainbow. The rainbow stands out on the sea
        /// behind the village (RainbowFeet), so the line places it behind a building the viewer can see in front of it
        /// (or over the bay), in the speaker's own temper, rather than a stock "Over there!" that points nowhere.
        /// </summary>
        public static string RainbowCall(Temper temper, StructurePlan place, int pick)
        {
            var second = (pick & 1) == 1;
            var p = place != null ? VillageText.Place(place, null) : null;
            string line;
            if (p == null)
            {
                switch (temper)
                {
                    case Temper.Bold: line = second ? "Everyone, look! Rainbow over the bay!" : "Rainbow! Right over the bay!"; break;
                    case Temper.Gentle: line = second ? "A rainbow! Out over the bay." : "Rainbow over the bay. So pretty."; break;
                    case Temper.Wry: line = second ? "Now a rainbow, over the bay. Fancy." : "A rainbow over the bay. Naturally."; break;
                    case Temper.Dreamy: line = second ? "The rainbow came down in the bay!" : "A rainbow over the bay. Make a wish!"; break;
                    default: line = second ? "Look, a rainbow. Out over the bay." : "Rainbow over the bay."; break;
                }
                return line;
            }
            switch (temper)
            {
                case Temper.Bold: line = second ? $"Everyone, look! Rainbow over {p}!" : $"Rainbow! Right over {p}!"; break;
                case Temper.Gentle: line = second ? $"A rainbow! Over {p}." : $"Rainbow over {p}. So pretty."; break;
                case Temper.Wry: line = second ? $"Now a rainbow, over {p}. Fancy." : $"A rainbow behind {p}. Naturally."; break;
                case Temper.Dreamy: line = second ? $"The rainbow touched down by {p}!" : $"A rainbow over {p}. Make a wish!"; break;
                default: line = second ? $"Look, a rainbow. Behind {p}." : $"Rainbow over {p}."; break;
            }
            return line.Length <= MaxSay ? line : RainbowCall(temper, null, pick);
        }

        /// <summary>
        /// The rainbow call, but never opening with the same word as <paramref name="lastSaid"/> (the line the village
        /// heard just before) when the other call for this temper opens differently.
        /// </summary>
        public static string RainbowCall(Temper temper, StructurePlan place, int pick, string lastSaid) =>
            Fresh(RainbowCall(temper, place, pick), RainbowCall(temper, place, pick + 1), lastSaid, null);

        /// <summary>
        /// True when a tenet was written for the rainbow the giant raised this turn or the one before (its sun made one
        /// over the rain): the village is still looking at it, so it talks about the rainbow, not the writing.
        /// </summary>
        public static bool RainbowJustRaised(VillageSimulation sim, string tenet) =>
            sim != null && sim.RainbowTurn >= 0 && sim.Turn - sim.RainbowTurn <= 1 && sim.Turn >= sim.RainbowTurn
            && !string.IsNullOrEmpty(tenet) && tenet.IndexOf("rainbow", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// What a villager says under the giant's rainbow when its tenet is written: the rainbow call when nobody has
        /// called it out yet, else a second look at it in the speaker's own temper (never the call the village just
        /// heard, never opening like it).
        /// </summary>
        private static string RainbowSay(Who w, StructurePlan place)
        {
            if (!SpokeOfRainbow(w.Sim.LastSaid) && !SpokeOfRainbow(w.State.Say))
                return RainbowCall(w.Temper, place, w.Rng.Next(2), w.Sim.LastSaid);
            return w.SayByTemper(RainbowAgain);
        }

        private static bool SpokeOfRainbow(string said) =>
            !string.IsNullOrEmpty(said) && said.IndexOf("rainbow", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>A second look at the giant's rainbow, once it has been called out: two lines per temper, in Temper order.</summary>
        public static readonly string[] RainbowAgain =
        {
            "It's still there. Mark this day.", "Rain and sun, and now this. Remember it.",
            "Nobody forget this rainbow! Ever!", "The giant made that! For us!",
            "Don't blink. It might go.", "It stayed. The rainbow stayed.",
            "Fine. That is a good rainbow.", "Still showing off up there, giant?",
            "Every colour there is. Every one.", "Make a wish before it fades!",
        };

        /// <summary>What a villager calls out when the giant's hand brings rain: two lines per temper, in Temper order.</summary>
        public static readonly string[] RainCalls =
        {
            "Rain, from the sky's hand!", "Rain on us. Thank you.",
            "The giant brought rain!", "Get the pots out, it's rain!",
            "Feel that? Rain.", "Listen. Rain on the roofs.",
            "Rain. Lovely. My hair.", "Wet again. Thank you, sky.",
            "Rain from a hand! Did you see?", "Rain tastes different today.",
        };

        /// <summary>The first word of a line, lower case, without its punctuation: "oh" for "Oh... rain.".</summary>
        public static string Opener(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return "";
            var s = line.TrimStart();
            var end = 0;
            while (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] == '\'')) end++;
            return s.Substring(0, end).ToLowerInvariant();
        }

        /// <summary><paramref name="pick"/>, unless it opens like a line just said and <paramref name="other"/> does not.</summary>
        private static string Fresh(string pick, string other, string lastSaid, string ownLast)
        {
            if (other == null || other == pick) return pick;
            bool Stale(string line) => line == ownLast || (lastSaid != null && Opener(line) == Opener(lastSaid));
            return Stale(pick) && !Stale(other) ? other : pick;
        }

        /// <summary>The question a dreamy villager puts to a friend after one of the giant's deeds.</summary>
        public static string AskWhatItMeans(string name) => $"What do you think it means, {name}?";

        /// <summary>
        /// The giant's newest deed the village saw, as words that name it ("the giant's rain broke the drought"), with the
        /// place it happened (or null for the whole village); null when the giant has done nothing yet. A rainbow, a
        /// broken drought and a gift outrank plain rain or sun in the same turn.
        /// </summary>
        public static string NewestDeed(VillageSimulation sim, out StructurePlan place)
        {
            place = null;
            if (sim == null) return null;
            var turn = -1;
            string deed = null;
            StructurePlan at = null;
            void Take(int when, string what, StructurePlan where)
            {
                if (when < 0 || when < turn) return; // in the same turn, the later (rarer) deed wins
                turn = when;
                deed = what;
                at = where;
            }
            Take(sim.RainTurn, "rain", sim.RainPlace);
            Take(sim.SunTurn, "sun", sim.SunPlace);
            if (sim.Gift != null) Take(sim.Gift.Turn, "gift", sim.World.FindStructure(sim.Gift.PlaceId));
            Take(sim.DroughtBrokenTurn, "drought", sim.RainPlace);
            Take(sim.RainbowTurn, "rainbow", sim.RainbowPlace);
            place = at;
            return deed;
        }

        /// <summary>
        /// What a villager answers when asked "What do you think it means?": the thought first, in their temper, then a
        /// short question that names the giant's deed it is about (NewestDeed): "It cares, I think. Why else a rainbow?".
        /// At most MaxSay long; null when there is no deed to name. Round 10's judges read the old answer, which opened
        /// by retelling the deed ("The giant's rain and sun made a rainbow."), as the one literal sentence of the night.
        /// </summary>
        public static string Meaning(VillageSimulation sim, Temper temper, int pick)
        {
            var deed = NewestDeed(sim, out var where);
            if (deed == null) return null;
            var second = (pick & 1) == 1;
            string thought;
            switch (temper)
            {
                case Temper.Bold: thought = second ? "It's on our side." : "It wants us to thrive."; break;
                case Temper.Gentle: thought = second ? "It's kind to us." : "It cares, I think."; break;
                case Temper.Wry: thought = second ? "It likes an audience." : "It's showing off."; break;
                case Temper.Dreamy: thought = second ? "It's answering us." : "It's listening."; break;
                default: thought = second ? "It's watching us." : "It listens."; break;
            }
            // With the place when it fits; without it when a long name would make the line too long.
            var line = $"{thought} {WhyElse(deed, where != null ? VillageText.Place(where, null) : null)}";
            return line.Length <= MaxSay ? line : $"{thought} {WhyElse(deed, null)}";
        }

        /// <summary>The deed as the answer's closing question. A rainbow needs no place: there is only ever the one.</summary>
        private static string WhyElse(string deed, string p)
        {
            switch (deed)
            {
                case "rainbow": return "Why else a rainbow?";
                case "drought": return "Why else end the drought?";
                case "gift": return p != null ? $"Why else leave a gift by {p}?" : "Why else leave us a gift?";
                case "sun": return p != null ? $"Why else part the clouds over {p}?" : "Why else part the clouds?";
                default: return p != null ? $"Why else send rain to {p}?" : "Why else send us rain?";
            }
        }

        /// <summary>How many turns a question left with a villager (MeaningAskedBy) waits for them while they are awake.</summary>
        public const int MeaningWaitTurns = 8;

        /// <summary>
        /// Another villager who asked this one "What do you think it means?", if any: this one turns to them and answers
        /// with the giant's deed (Meaning), so the question never hangs unanswered. A question asked last turn is
        /// answered whatever the hour (asked at dusk, answered before bed); one left waiting while this villager was busy
        /// is answered within MeaningWaitTurns, while awake.
        /// </summary>
        private static VillagerIntent AnswerMeaning(Who w, DayPhase phase)
        {
            var s = w.State;
            VillagerState asker = null;
            if (s.MeaningAskedBy != null)
            {
                var since = w.Sim.Turn - s.MeaningAskedTurn;
                // A question about the giant's rainbow is talked over after dark (the night the film shows), unless it
                // has waited as long as a question may: then it is answered by day rather than left hanging.
                var wonder = AboutWonder(w.Sim, s);
                if (since >= 1 && wonder && !Dark(w.Sim.Hour) && since < MeaningWaitTurns) return null;
                if (since >= 1 && (since == 1 || ((phase != DayPhase.Asleep || wonder) && since <= MeaningWaitTurns)))
                    asker = w.Sim.Find(s.MeaningAskedBy);
            }
            if (asker == s || (asker == null && s.MeaningAskedBy == null))
            {
                asker = null;
                var question = AskWhatItMeans(s.Plan.name);
                foreach (var other in w.Sim.Villagers)
                    if (other != s && other.Say == question) { asker = other; break; }
            }
            if (asker == null) return null;
            var say = Meaning(w.Sim, w.Temper, w.Rng.Next(2));
            if (say == null) return null;
            return Intent(w, V.Talk, asker.Plan.id, w.Pick(V.Calm, V.Curious), Choose(w, TalkLines(w, asker.Plan)), say);
        }

        /// <summary>True once the island's sun is down: the book's footer reads "Night N" (Daylight.Footer).</summary>
        public static bool Dark(float hour) =>
            Worldsmith.Core.Design.Daylight.At(hour).Night > Worldsmith.Core.Design.Daylight.FooterNightAbove;

        /// <summary>
        /// True when the question left with <paramref name="s"/> was asked about the giant's rainbow: asked on or after
        /// the rainbow's turn, with the rainbow still the newest thing the giant did.
        /// </summary>
        private static bool AboutWonder(VillageSimulation sim, VillagerState s) =>
            sim.RainbowTurn >= 0 && s.MeaningAskedTurn >= sim.RainbowTurn && NewestDeed(sim, out _) == "rainbow";

        /// <summary>Turns after the giant's rainbow in which the village still asks what it meant, if nobody has yet.</summary>
        public const int AskAfterWonderTurns = 8;

        /// <summary>
        /// True while the question the giant's rainbow raises is kept for the night: the rainbow is the newest deed, nobody
        /// has asked yet, it is still light, and the question may wait another turn (AskAfterWonderTurns). The question and
        /// its answer are then said together after dark, where its answer was already kept (AnswerMeaning): round 11's
        /// film asked it under the rainbow, where the next cut took it down, and answered it 18 s later in the night.
        /// </summary>
        public static bool WonderWaits(VillageSimulation sim) =>
            sim != null && sim.RainbowTurn >= 0 && sim.Turn > sim.RainbowTurn && sim.Turn - sim.RainbowTurn < AskAfterWonderTurns
            && sim.LastMeaningQuestionTurn < sim.RainbowTurn && !Dark(sim.Hour) && NewestDeed(sim, out _) == "rainbow";

        /// <summary>
        /// The villager who asks what the giant's rainbow means this turn, or null. The question is certain, not a
        /// chance of a Talk turn: on the first waking turn after dark (WonderWaits), once the village has stopped calling
        /// the rainbow out, the dreamiest villager free to talk asks the one they have most to do with, once per rainbow;
        /// by day only if the night is still to come on the last turn the question may wait (AskAfterWonderTurns).
        /// Never the villager reacting to news this turn, nor one busy with a goal, a whisper, a gift or an answer owed.
        /// </summary>
        private VillagerState WonderAsker(VillageSimulation sim, WorldEvent ev, int reacting, VillagerIntent reaction)
        {
            if (sim.RainbowTurn < 0 || sim.Turn <= sim.RainbowTurn || sim.Turn - sim.RainbowTurn > AskAfterWonderTurns) return null;
            if (sim.LastMeaningQuestionTurn >= sim.RainbowTurn) return null; // asked already
            if (NewestDeed(sim, out _) != "rainbow") return null;            // a newer deed is the news now
            if (WonderWaits(sim)) return null;                               // talked over after dark
            if (ev != null && (ev.kind == "storm" || ev.kind == "eruption" || WorldBehaviour.IsSilent(ev))) return null;
            if (sim.DroughtBrokenTurn == sim.Turn) return null;
            if (sim.Behaviour.PhaseAt(sim.Hour) == DayPhase.Asleep) return null;
            // The turn after the rainbow, while someone is still calling it out (its tenet), the question waits a turn:
            // one voice at a time over the wonder.
            if (reacting >= 0 && reaction?.say != null && sim.Turn - sim.RainbowTurn <= 1) return null;
            VillagerState best = null;
            var bestRank = int.MaxValue;
            var bestTie = int.MaxValue;
            for (var i = 0; i < sim.Villagers.Count; i++)
            {
                if (i == reacting) continue;
                var s = sim.Villagers[i];
                if (BusyThisTurn(sim, s)) continue;
                var friend = sim.MostRelated(s);
                if (friend == null || AskWhatItMeans(friend.Plan.name).Length > MaxSay) continue;
                var rank = WonderRank(VillageText.TemperOf(s.Plan.personality));
                var tie = Hash(_seed, sim.RainbowTurn, i, 61) & int.MaxValue;
                if (rank < bestRank || (rank == bestRank && tie < bestTie))
                {
                    best = s;
                    bestRank = rank;
                    bestTie = tie;
                }
            }
            return best;
        }

        /// <summary>Who wonders aloud first: the dreamy, then the gentle, the steady, the wry and last the bold.</summary>
        private static int WonderRank(Temper t)
        {
            switch (t)
            {
                case Temper.Dreamy: return 0;
                case Temper.Gentle: return 1;
                case Temper.Wry: return 3;
                case Temper.Bold: return 4;
                default: return 2;
            }
        }

        /// <summary>True when DecideOne would give this villager something else to do before any question.</summary>
        private static bool BusyThisTurn(VillageSimulation sim, VillagerState s)
        {
            if (s.CompletedTurn == sim.Turn && s.CompletedGoal != null) return true;
            if (s.AnswerTo != null && sim.Turn >= s.AnswerTurn) return true;
            if (s.Agenda != null) return true;
            if (s.MeaningAskedBy != null && sim.Turn - s.MeaningAskedTurn <= MeaningWaitTurns) return true; // an answer owed
            var gift = sim.Gift;
            if (gift != null && gift.FinderId == s.Plan.id && (gift.FoundTurn == sim.Turn || (gift.FoundTurn < 0 && gift.Turn < sim.Turn))) return true;
            return false;
        }

        /// <summary>
        /// The villager WonderAsker chose turns to the one they have most to do with and asks what the giant's rainbow
        /// means, in the exact words the simulation listens for (AskWhatItMeans), so the question is left with them.
        /// </summary>
        private static VillagerIntent AskAfterWonder(Who w)
        {
            var friend = w.Sim.MostRelated(w.State);
            if (friend == null) return null;
            var name = friend.Plan.name;
            return Intent(w, V.Talk, friend.Plan.id, V.Curious, Choose(w, WonderAskLines(w, name, w.Sim.RainbowPlace)), AskWhatItMeans(name));
        }

        /// <summary>
        /// A spoken line with each villager's name in it at most once: a reply like "Ilsa? What does Ilsa say about me?
        /// Typical Ilsa." reads "What does Ilsa say about me? Typical." Later mentions become "them" or "they" (with the
        /// verb that follows put right), a name called out at the end of a sentence goes, and an opening "Ilsa?" goes
        /// when the name follows. Never a gendered word; the line is otherwise left as it was.
        /// </summary>
        public static string NameOnce(string line, IEnumerable<string> names)
        {
            if (string.IsNullOrEmpty(line) || names == null) return line;
            foreach (var name in names) line = NameOnce(line, name);
            return line;
        }

        /// <inheritdoc cref="NameOnce(string, IEnumerable{string})"/>
        public static string NameOnce(string line, string name)
        {
            if (string.IsNullOrEmpty(line) || string.IsNullOrWhiteSpace(name)) return line;
            var word = new System.Text.RegularExpressions.Regex($@"(?<![\p{{L}}\p{{N}}]){System.Text.RegularExpressions.Regex.Escape(name.Trim())}(?![\p{{L}}\p{{N}}])");
            if (word.Matches(line).Count <= 1) return line;
            // "Ilsa? What does Ilsa ...": the opening call goes.
            var open = word.Match(line);
            if (open.Index == 0 && line.Length > open.Length + 2 && line[open.Length] == '?' && line[open.Length + 1] == ' ')
            {
                var rest = line.Substring(open.Length + 2).TrimStart();
                line = rest.Length > 0 ? char.ToUpperInvariant(rest[0]) + rest.Substring(1) : rest;
            }
            for (var guard = 0; guard < 8; guard++)
            {
                var all = word.Matches(line);
                if (all.Count <= 1) break;
                var m = all[all.Count - 1];
                var before = line.Substring(0, m.Index);
                var after = line.Substring(m.Index + m.Length);
                // "Here I come, Ilsa!": a name called at the end of a sentence goes.
                if (before.EndsWith(", ", StringComparison.Ordinal) && after.Length > 0 && ".!?".IndexOf(after[0]) >= 0)
                {
                    line = before.Substring(0, before.Length - 2) + after;
                    continue;
                }
                // "Typical Ilsa." reads "Typical."; "Poor Ilsa." reads "Poor thing."
                if (before.EndsWith("Typical ", StringComparison.Ordinal) && after.StartsWith(".", StringComparison.Ordinal)) { line = before.TrimEnd() + after; continue; }
                if (before.EndsWith("Poor ", StringComparison.Ordinal) && after.StartsWith(".", StringComparison.Ordinal)) { line = before + "thing" + after; continue; }
                var start = before.TrimEnd().Length == 0 || ".!?".IndexOf(before.TrimEnd()[before.TrimEnd().Length - 1]) >= 0;
                if (after.StartsWith("'s", StringComparison.Ordinal)) { line = before + (start ? "Their" : "their") + after.Substring(2); continue; }
                foreach (var verb in TheyVerbs)
                {
                    if (!after.StartsWith(verb.Key, StringComparison.Ordinal)) continue;
                    line = before + (start ? "They" : "they") + verb.Value + after.Substring(verb.Key.Length);
                    goto next;
                }
                line = before + (start ? "Them" : "them") + after;
            next:;
            }
            return line;
        }

        // A name followed by its verb, and what "they" takes instead.
        private static readonly KeyValuePair<string, string>[] TheyVerbs =
        {
            new KeyValuePair<string, string>(" is ", "'re "), new KeyValuePair<string, string>(" has ", " have "),
            new KeyValuePair<string, string>(" wants", " want"), new KeyValuePair<string, string>(" brings", " bring"),
            new KeyValuePair<string, string>(" cooks", " cook"), new KeyValuePair<string, string>(" doesn't", " don't"),
            new KeyValuePair<string, string>(" will ", "'ll "), new KeyValuePair<string, string>(" had ", " had "),
            new KeyValuePair<string, string>(" says", " say"), new KeyValuePair<string, string>(" knows", " know"),
            new KeyValuePair<string, string>(" was ", " were "), new KeyValuePair<string, string>(" does ", " do "),
        };

        private static VillagerIntent AnswerVisit(Who w)
        {
            var asker = w.Sim.Find(w.State.AnswerTo);
            if (asker == null) return Work(w);
            var flavour = w.State.AnswerFlavour ?? "ask";
            var mood = flavour == "prank" || flavour == "suspect" ? w.Pick(V.Angry, V.Curious) : flavour == "boast" ? V.Proud : V.Joyful;
            return Intent(w, V.Talk, asker.Plan.id, mood, Choose(w, AnswerLines(w, asker.Plan.name, flavour)), AnswerSay(w, asker.Plan.name, flavour));
        }

        private static VillagerIntent Celebrate(Who w)
        {
            var sun = w.Sim.SunTurn;
            var say = CelebrateCall(w.Temper, w.State.CompletedGoal, sun >= 0 && w.Sim.Turn >= sun && w.Sim.Turn - sun <= 1);
            return Intent(w, V.Celebrate, w.State.GoalPlace, w.Pick(V.Joyful, V.Proud), Choose(w, CelebrateLines(w)), say);
        }

        /// <summary>
        /// What a villager says on finishing a goal. A goal to make something ("Forge a bell loud enough...") gets a line
        /// that names the thing made ("Look what I made! My bell!"), so the words always have something to point at;
        /// "Look what I made!" is never said bare, and never for a goal that made nothing (reading the mountain's moods).
        /// A goal that made nothing, reached just as the giant parted the clouds (<paramref name="skyJustParted"/>), is
        /// cheered with the giant's deed by the dreamy: round 11's rainbow line "It happened! It really happened!" left the
        /// film asking what had.
        /// </summary>
        public static string CelebrateCall(Temper temper, string goal, bool skyJustParted = false)
        {
            var thing = MadeThing(goal);
            if (thing != null)
            {
                switch (temper)
                {
                    case Temper.Bold: return $"My {thing}! Everyone, come look!";
                    case Temper.Gentle: return $"My {thing}... finished, at last.";
                    case Temper.Wry: return $"Told you. The {thing}, done.";
                    case Temper.Dreamy: return TrueMaking(goal) ? $"Look what I made! My {thing}!" : $"Look! My {thing}! It's done!";
                    default: return $"Done: the {thing}. Come and see.";
                }
            }
            switch (temper)
            {
                case Temper.Bold: return "I did it! I really did it!";
                case Temper.Gentle: return "I did it... I really did.";
                case Temper.Wry: return "Told you. Well, I told me.";
                case Temper.Dreamy: return skyJustParted ? "It happened! The giant parted the clouds!" : "It happened! It really happened!";
                default: return "It's done. At last.";
            }
        }

        // Goals that leave a thing behind to be seen; the first group makes it new, the second works on what was there.
        private static readonly string[] MakingVerbs =
        {
            "build", "forge", "make", "carve", "finish carving", "weave", "sew", "craft", "raise", "paint", "bake", "brew",
            "cast", "sculpt", "knit", "put up", "set up",
        };
        private static readonly string[] WorkingVerbs = { "mend", "fix", "repair", "plant", "dig", "light", "hang", "grind" };

        // Words that can follow a making verb but are not the thing made.
        private static readonly string[] NotThings =
        {
            "a", "an", "the", "my", "our", "his", "her", "their", "new", "big", "small", "little", "great", "proper", "first",
            "to", "for", "with", "of", "in", "on", "at", "up", "out", "and", "it", "them", "something", "every", "each", "some",
            "whole", "all", "entire", // "Light the whole square": the square, not "My whole!"
        };

        /// <summary>True when the goal ("Forge a bell loud enough...") was to make or mend a thing that now stands to be seen.</summary>
        public static bool MadeSomething(string goal) => MadeThing(goal) != null;

        /// <summary>The thing a making goal made, one word: "bell" for "Forge a bell loud enough to warn the whole cove". Null when the goal made nothing.</summary>
        public static string MadeThing(string goal)
        {
            if (string.IsNullOrWhiteSpace(goal)) return null;
            var g = VillageText.GoalFragment(goal).Trim().ToLowerInvariant();
            var rest = AfterVerb(g, MakingVerbs) ?? AfterVerb(g, WorkingVerbs);
            if (rest == null) return null;
            foreach (var raw in rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = raw.Trim('.', ',', ';', ':', '!', '?', '"', '\'');
                if (word.Length == 0 || Array.IndexOf(NotThings, word) >= 0) continue;
                if (word.EndsWith("'s", StringComparison.Ordinal)) continue; // "Tam's boat": the boat, not Tam
                foreach (var c in word) if (!char.IsLetter(c) && c != '-') return null;
                return word;
            }
            return null;
        }

        private static bool TrueMaking(string goal) =>
            goal != null && AfterVerb(VillageText.GoalFragment(goal).Trim().ToLowerInvariant(), MakingVerbs) != null;

        private static string AfterVerb(string g, string[] verbs)
        {
            foreach (var verb in verbs)
                if (g.StartsWith(verb + " ", StringComparison.Ordinal)) return g.Substring(verb.Length + 1);
            return null;
        }

        private static VillagerIntent SeekGift(Who w)
        {
            var g = w.Sim.Gift;
            var near = w.World.FindStructure(g.PlaceId);
            return Intent(w, V.Walk, g.Target, V.Curious, Choose(w, SeekGiftLines(w, near)),
                w.ByTemper("Wait, what is that?", "Mine! I saw it first!", "Is that... for us?", "Nobody touch it. Except me.", "A gift! Who is it for?"));
        }

        private static VillagerIntent ShowGift(Who w)
        {
            var g = w.Sim.Gift;
            var near = w.World.FindStructure(g.PlaceId);
            return Intent(w, V.Celebrate, g.PlaceId, V.Joyful, Choose(w, GiftLines(w, near, g.Thing)),
                w.ByTemper("Look what the giant left!", "Look! Look at this!", "Come and see. Gently.", "Don't touch. Well, gently.", "It's real! Come and see!"));
        }

        private static VillagerIntent DroughtOver(Who w, StructurePlan rainedOn)
        {
            var well = w.World.FindStructure(VillagePlaces.Find(w.World, "well") ?? VillagePlaces.Gathering(w.World));
            var place = rainedOn ?? w.Sim.RainPlace ?? well;
            var say = w.ByTemper("Rain! The dry week is over!", "RAIN! Everyone, out in the rain!", "It's raining... it's really raining.", "Rain. About time.", "The giant sent the rain!");
            return Intent(w, V.Celebrate, (place ?? well)?.id, V.Joyful, Choose(w, DroughtOverLines(w, place)), say);
        }

        // ---------- Reacting to the newest news ----------

        /// <summary>
        /// Picks the newest recent line worth reacting to and the villager who reacts. Returns that
        /// villager's index, or -1 when nothing calls for a reaction.
        /// </summary>
        private int React(VillageSimulation sim, IList<string> recent, out VillagerIntent intent)
        {
            intent = null;
            if (recent == null || sim.Villagers.Count == 0) return -1;
            var world = sim.World;
            for (var k = recent.Count - 1; k >= 0; k--)
            {
                var line = recent[k] ?? "";
                var lower = line.ToLowerInvariant();
                var pick = (int)((uint)Hash(_seed, sim.Day, line.Length, k) % (uint)sim.Villagers.Count);
                Who At(int index) => new Who(sim, sim.Villagers[index], new Random(Hash(_seed, sim.Day, line.Length, k + 101)));

                if (line.StartsWith("Player:", StringComparison.Ordinal))
                {
                    var watched = Named(sim, line, "looked at ");
                    if (watched >= 0)
                    {
                        var w = At(watched);
                        var near = w.Near;
                        intent = Intent(w, V.Rest, null, w.ByTemper(V.Curious, V.Proud, V.Afraid, V.Curious, V.Joyful), Choose(w, StareLines(w, near)),
                            w.SayByTemper("Steady. The giant is watching.", "We see you too, giant.", "Like what you see, giant?", "Over here, giant! Watch this!",
                                "The giant sees me...", "Oh. Hello, up there.", $"Have I got {w.Ground} on my nose?", "I charge for staring, giant.",
                                "The giant is looking at me!", "What do you see, giant?"));
                        return watched;
                    }

                    var whispered = Named(sim, line, "whispered to ");
                    if (whispered >= 0)
                    {
                        var w = At(whispered);
                        if (w.State.Agenda != null) { intent = FollowAgenda(w); return whispered; }
                        var heard = Quoted(line);
                        var words = QuoteOf(heard) ?? "something only I could hear.";
                        intent = Intent(w, V.Rest, null, V.Curious, Line("heard", $"The giant whispered to me: \"{words}\" I can't stop thinking about it."), HeardSay(w, heard));
                        return whispered;
                    }

                    if (lower.Contains("gift") && sim.Gift != null && sim.Gift.FoundTurn < 0)
                    {
                        var finder = IndexOf(sim, sim.Gift.FinderId);
                        if (finder >= 0) { intent = SeekGift(At(finder)); return finder; }
                    }

                    if (lower.Contains("rain") && !lower.Contains("rainbow"))
                    {
                        var place = sim.RainTurn == sim.Turn ? sim.RainPlace : null;
                        place = place ?? VillagePlaces.Named(world, line) ?? world.FindStructure(VillagePlaces.Find(world, "farm") ?? VillagePlaces.Gathering(world));
                        var who = place != null ? NearestIndex(sim, place.cell, pick) : pick;
                        var w = At(who);
                        if (sim.DroughtBrokenTurn == sim.Turn) { intent = DroughtOver(w, place); return who; }
                        intent = Intent(w, V.Gather, place?.id, w.Pick(V.Joyful, V.Curious), Choose(w, RainLines(w, place)),
                            w.SayByTemper(RainCalls));
                        return who;
                    }

                    if (lower.Contains("sun") || lower.Contains("clouds parted") || lower.Contains("light"))
                    {
                        var rainbow = sim.RainbowTurn == sim.Turn;
                        var place = rainbow ? sim.RainbowPlace : sim.SunTurn == sim.Turn ? sim.SunPlace : null;
                        place = place ?? VillagePlaces.Named(world, line) ?? world.FindStructure(VillagePlaces.Gathering(world));
                        var who = place != null ? NearestIndex(sim, place.cell, pick) : pick;
                        var w = At(who);
                        intent = rainbow
                            ? Intent(w, V.Celebrate, place?.id, V.Joyful, Choose(w, RainbowLines(w, place)), RainbowCall(w.Temper, place, w.Rng.Next(2), w.Sim.LastSaid))
                            : Intent(w, V.Celebrate, place?.id, V.Joyful, Choose(w, SunLines(w, place)), w.Pick("The clouds opened for us!", "Sun! The giant's own sun!", "Look up! Sun!", "It's warm! Feel it!", "The giant parted the sky!"));
                        return who;
                    }

                    var v = At(pick);
                    intent = Intent(v, V.Talk, VillagePlaces.Gathering(world), V.Curious, Choose(v, new List<KeyValuePair<string, string>>
                    {
                        Line("odd.0", "Something huge just happened, and nobody agrees what it meant."),
                        Line("odd.1", "The giant did something. I'm going to find out what."),
                        Line("odd.2", "The sky moved. Everyone is pretending it didn't."),
                    }), v.Pick("Did you see that?", "What was that?"));
                    return pick;
                }

                if (line.StartsWith("Village:", StringComparison.Ordinal))
                {
                    var v = At(pick);
                    var written = line.IndexOf("It is written:", StringComparison.Ordinal);
                    if (written >= 0)
                    {
                        var tenet = line.Substring(written + "It is written:".Length).Trim();
                        // A tenet written for the rainbow the village is looking at right now: whoever speaks reacts to
                        // the rainbow itself, in their own voice. Round 10's film had the villager under a fresh rainbow
                        // say "So it is written.", the line for a tenet, which on screen answers nothing.
                        if (RainbowJustRaised(sim, tenet))
                        {
                            var place = sim.RainbowPlace ?? world.FindStructure(VillagePlaces.Gathering(world));
                            var who = place != null ? NearestIndex(sim, place.cell, pick) : pick;
                            var w = At(who);
                            intent = Intent(w, V.Celebrate, place?.id, V.Joyful, Choose(w, RainbowShrineLines(w, place)), RainbowSay(w, place));
                            return who;
                        }
                        var temple = VillagePlaces.Find(world, "temple") ?? VillagePlaces.Find(world, "monument") ?? VillagePlaces.Gathering(world);
                        intent = Intent(v, V.Pray, temple, V.Calm, Choose(v, new List<KeyValuePair<string, string>>
                        {
                            Line("tenet.0", $"It is written: {tenet}"),
                            Line("tenet.1", $"Say it slowly, so the children learn it: {tenet}"),
                            Line("tenet.2", $"Now we know: {tenet}"),
                            Line("tenet.3", $"I keep repeating the new teaching: {tenet}"),
                        }), v.Pick("It is written.", "So it is written.", "Now we know."));
                        return pick;
                    }
                    var named = line.IndexOf("named the new ground ", StringComparison.Ordinal);
                    if (named >= 0)
                    {
                        var place = line.Substring(named + "named the new ground ".Length).TrimEnd('.', ' ');
                        intent = Intent(v, V.Celebrate, VillagePlaces.Gathering(world), V.Proud, Choose(v, new List<KeyValuePair<string, string>>
                        {
                            Line("ground.0", $"I can't believe we reached {place}."),
                            Line("ground.1", $"Someone will sing about {place} one day, and I was there."),
                            Line("ground.2", $"{VillageText.Capital(place)}. Ours. The world is bigger than the book."),
                        }), VillageText.Clip(v.Pick($"We made it to {place}!", $"{VillageText.Capital(place)} is ours!"), MaxSay));
                        return pick;
                    }
                    if (line.Contains("began a"))
                    {
                        intent = Intent(v, V.Build, VillagePlaces.Gathering(world), v.Pick(V.Proud, V.Worried), Choose(v, new List<KeyValuePair<string, string>>
                        {
                            Line("cross.0", "Hauling paper for the crossing. Don't look down."),
                            Line("cross.1", "The crossing has begun. Every hand on the rope."),
                            Line("cross.2", "Off the edge of the book and into the giant's world. Hold tight."),
                        }), v.Pick("Hold it steady!", "Pull together!"));
                        return pick;
                    }
                }
            }
            return -1;
        }

        private static int IndexOf(VillageSimulation sim, string id)
        {
            for (var i = 0; i < sim.Villagers.Count; i++) if (sim.Villagers[i].Plan.id == id) return i;
            return -1;
        }

        /// <summary>The villager standing nearest a cell, or <paramref name="fallback"/>.</summary>
        private static int NearestIndex(VillageSimulation sim, Cell cell, int fallback)
        {
            var best = fallback;
            var bestDistance = int.MaxValue;
            for (var i = 0; i < sim.Villagers.Count; i++)
            {
                var d = sim.Villagers[i].Cell.Manhattan(cell);
                if (d < bestDistance) { best = i; bestDistance = d; }
            }
            return best;
        }

        /// <summary>The villager named right after <paramref name="marker"/> ("looked at Mira..."), or -1.</summary>
        private static int Named(VillageSimulation sim, string line, string marker)
        {
            var at = line.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0) return -1;
            var rest = line.Substring(at + marker.Length);
            for (var i = 0; i < sim.Villagers.Count; i++)
            {
                var name = sim.Villagers[i].Plan.name;
                if (!string.IsNullOrEmpty(name) && rest.StartsWith(name, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        /// <summary>The text between the first pair of double quotes, or null.</summary>
        private static string Quoted(string line)
        {
            var open = line.IndexOf('"');
            var close = open >= 0 ? line.IndexOf('"', open + 1) : -1;
            if (close <= open + 1) return null;
            return line.Substring(open + 1, close - open - 1).Trim();
        }

        /// <summary>Whisper words ready to quote inside a thought: clipped, and ending in punctuation.</summary>
        private static string QuoteOf(string words)
        {
            if (string.IsNullOrWhiteSpace(words)) return null;
            var q = VillageText.Clip(words.Trim(), 60);
            var last = q[q.Length - 1];
            return last == '.' || last == '!' || last == '?' || last == '…' ? q : q + ".";
        }

        // ---------- Choosing a line ----------

        private static KeyValuePair<string, string> Line(string key, string text) => new KeyValuePair<string, string>(key, text);

        /// <summary>
        /// Picks a line the villager has not used lately: first one not among their recent lines at all, else the
        /// one used longest ago outside their last AvoidRecent turns.
        /// </summary>
        private static KeyValuePair<string, string> Choose(Who w, List<KeyValuePair<string, string>> lines)
        {
            if (lines == null || lines.Count == 0) return Line("none", "Taking a quiet moment.");
            var fits = lines.FindAll(l => l.Value.Length <= MaxThought);
            if (fits.Count > 0) lines = fits;
            var recent = w.State.RecentLines;
            var fresh = lines.FindAll(l => !recent.Contains(l.Key) && l.Value != w.State.Thought);
            if (fresh.Count > 0) return fresh[w.Rng.Next(fresh.Count)];
            var start = Math.Max(0, recent.Count - AvoidRecent);
            KeyValuePair<string, string>? best = null;
            var bestAt = int.MaxValue;
            foreach (var l in lines)
            {
                var at = recent.LastIndexOf(l.Key);
                if (at >= start || l.Value == w.State.Thought) continue;
                if (at < bestAt) { best = l; bestAt = at; }
            }
            return best ?? lines[w.Rng.Next(lines.Count)];
        }

        private static VillagerIntent Intent(Who w, string action, string target, string mood, KeyValuePair<string, string> line, string say) =>
            new VillagerIntent
            {
                villagerId = w.Id, action = action, target = target, mood = mood,
                thought = VillageText.Clip(line.Value, MaxThought),
                say = VillageText.Clip(NameOnce(say, Names(w.World)), MaxSay),
                template = line.Key,
            };

        private static IEnumerable<string> Names(WorldSpec world)
        {
            if (world?.villagers == null) yield break;
            foreach (var v in world.villagers) if (v != null && !string.IsNullOrWhiteSpace(v.name)) yield return v.name;
        }

        private static string ActionAt(StructurePlan s)
        {
            switch (s?.kind)
            {
                case "farm":
                case "well":
                case "dock": return V.Gather;
                case "market": return V.Trade;
                case "temple": return V.Pray;
                case "house":
                case "bridge": return V.Walk;
                default: return V.Build;
            }
        }

        /// <summary>A structure the event's own words mention ("shared at the Warm Well"), or null.</summary>
        private static string EventPlace(WorldSpec world, WorldEvent ev) => VillagePlaces.Named(world, ev.description)?.id;

        private static int Hash(int a, int b, int c, int d)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + a;
                h = h * 31 + b;
                h = h * 31 + c;
                h = h * 31 + d;
                return h;
            }
        }
    }
}
