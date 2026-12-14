// Decides villager intents without any network, so Showcase mode and a dropped connection
// still give a living village. Deterministic for a given world, day, hour and seed, so it is testable
// and the demo plays the same way every take.
//
// This is what a judge reads in the offline build, so every line is written in the villager's own voice:
// first-person thoughts, several phrasings per situation picked by a seeded RNG, coloured by the villager's
// temper (from their personality) and the world's tone (from its biome), and kept true to how the world
// lives (WorldBehaviour: night towns sleep by day, silent festivals stay silent). Moods and actions only
// ever come from VillageVocabulary, the same closed sets the relay enforces.
using System;
using System.Collections.Generic;
using V = Worldsmith.Core.VillageVocabulary;

namespace Worldsmith.Core
{
    public sealed class OfflineVillageBrain
    {
        private readonly int _seed;

        public OfflineVillageBrain(int seed = 7)
        {
            _seed = seed;
        }

        /// <summary>
        /// Activity that fits the time of day and any event that is running. When <paramref name="recent"/>
        /// holds something the giant or the village just did, one villager reacts to the newest of it in
        /// words, so the offline village visibly notices the player.
        /// </summary>
        public TickResponse Decide(VillageSimulation sim, WorldEvent activeEvent = null, IList<string> recent = null)
        {
            var response = new TickResponse();
            var behaviour = sim.Behaviour;
            var reacting = React(sim, behaviour, recent, out var reaction);
            for (int i = 0; i < sim.Villagers.Count; i++)
            {
                if (i == reacting) { response.intents.Add(reaction); continue; }
                var rng = new Random(Hash(_seed, sim.Day, (int)(sim.Hour * 4f), i));
                var who = new Who(sim, behaviour, sim.Villagers[i], rng);
                response.intents.Add(DecideOne(who, sim.Hour, activeEvent));
            }
            if (WorldBehaviour.IsSilent(activeEvent))
                foreach (var intent in response.intents) intent.say = null;
            if (activeEvent != null)
                response.chronicle = activeEvent.description;
            return response;
        }

        /// <summary>Everything a line needs about the villager it is written for.</summary>
        private sealed class Who
        {
            public readonly VillagerState State;
            public readonly WorldSpec World;
            public readonly WorldBehaviour B;
            public readonly WorldTone Tone;
            public readonly Random Rng;
            public readonly Temper Temper;
            public readonly string Goal;
            public readonly List<VillagerPlan> Others = new List<VillagerPlan>();

            public Who(VillageSimulation sim, WorldBehaviour b, VillagerState state, Random rng)
            {
                State = state;
                World = sim.World;
                B = b;
                Tone = b.Tone;
                Rng = rng;
                Temper = VillageText.TemperOf(state.Plan.personality);
                Goal = VillageText.GoalFragment(state.Plan.goal);
                foreach (var p in World.villagers) if (p != null && p.id != state.Plan.id) Others.Add(p);
            }

            public string Id => State.Plan.id;
            public string Pick(params string[] options) => options[Rng.Next(options.Length)];
            public bool Chance(int oneIn) => Rng.Next(oneIn) == 0;
            public VillagerPlan Friend() => Others.Count > 0 ? Others[Rng.Next(Others.Count)] : null;
            public string FriendName() => Friend()?.name ?? "my neighbour";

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
        }

        private static VillagerIntent DecideOne(Who w, float hour, WorldEvent ev)
        {
            if (ev != null)
            {
                var happening = DuringEvent(w, ev);
                if (happening != null) return happening;
            }

            switch (w.B.PhaseAt(hour))
            {
                case DayPhase.Asleep: return Sleep(w);
                case DayPhase.Social: return Unwind(w, hour);
                default: return Work(w);
            }
        }

        private static VillagerIntent DuringEvent(Who w, WorldEvent ev)
        {
            var world = w.World;
            var friend = w.FriendName();
            var at = EventPlace(world, ev);
            switch (ev.kind)
            {
                case "festival":
                {
                    var place = at ?? Gathering(world);
                    if (WorldBehaviour.IsSilent(ev))
                    {
                        return Intent(w, V.Celebrate, place, w.Pick(V.Calm, V.Joyful), w.Pick(
                            $"No one speaks {w.B.Now}, so I am listening to {w.Tone.Sound} instead.",
                            "I am holding my words like a held note. They will keep until it ends.",
                            $"It is hard to stay quiet when I want to tell {friend} everything.",
                            "Not a word. My hands and my face will have to do the talking."), null);
                    }
                    return Intent(w, V.Celebrate, place, V.Joyful, w.Pick(
                        "I have waited all year for this, and I am not wasting a minute of it.",
                        $"Everyone is out at {VillageText.Place(world.FindStructure(place))}. Even {friend} came.",
                        $"One {w.B.Waking} off from trying to {w.Goal}. Just one.",
                        $"If I dance badly enough, maybe {friend} will join in."),
                        w.Chance(2) ? w.ByTemper($"A good {w.B.Waking} for it.", "Come on, everyone, dance!", "Isn't it lovely?", "Mind my feet, please.", "It feels like a dream.") : null);
                }
                case "storm":
                case "eruption":
                {
                    var threat = ev.kind == "eruption" ? "the mountain" : "the storm";
                    var home = VillageText.Capital(HomePlace(w));
                    return Intent(w, V.Flee, w.State.Plan.home, w.ByTemper(V.Worried, V.Worried, V.Afraid, V.Worried, V.Afraid), w.Pick(
                        $"Not out here, not with {threat} like this. Home.",
                        $"{home} has stood through worse. It has to stand through this.",
                        $"I can feel {threat} in my teeth. Inside, now.",
                        $"If {friend} isn't indoors yet, I will drag them in myself."),
                        w.Chance(2) ? w.ByTemper("Shutters down. Inside.", "Everyone inside, now!", "Please, get inside!", "Lovely weather. Inside!", "Can you hear it coming?") : null);
                }
                case "drought":
                {
                    var wellId = Find(world, "well") ?? at ?? Gathering(world);
                    var well = VillageText.Capital(VillageText.Place(world.FindStructure(wellId), "the well"));
                    return Intent(w, V.Gather, wellId, V.Worried, w.Pick(
                        "I am counting every drop, and the count keeps getting smaller.",
                        $"{well} is lower than it was {w.B.Prev}. Everyone has noticed.",
                        $"Nobody says it out loud, but everyone is watching {VillageText.Place(world.FindStructure(wellId), "the well")}.",
                        "Thirst makes every task take twice as long."),
                        w.Chance(3) ? w.ByTemper("Small cups, everyone.", "Take only what you need!", "Is there enough for us?", "Thirsty work, this.", "Maybe the rain will come.") : null);
                }
                case "visitor":
                {
                    var place = Find(world, "market") ?? Find(world, "dock") ?? at ?? Gathering(world);
                    return Intent(w, V.Trade, place, V.Curious, w.Pick(
                        "A stranger! I want to know what they carried all this way.",
                        "Strangers bring stories. I will trade for a good one.",
                        $"Maybe the stranger knows how to {w.Goal}.",
                        $"{VillageText.Capital(friend)} is already at the front of the crowd. Of course."),
                        w.Chance(2) ? w.ByTemper("Welcome. Come and rest.", "Welcome! What have you brought?", "Hello... where are you from?", "Lost, are we?", "Did you come from very far?") : null);
                }
                case "discovery":
                {
                    var place = at ?? Gathering(world);
                    return Intent(w, V.Walk, place, V.Curious, w.Pick(
                        "Something new has been found, and I want to see it with my own eyes.",
                        $"Everyone is heading to {VillageText.Place(world.FindStructure(place))}. So am I.",
                        $"If it is real, maybe it will help me {w.Goal}.",
                        $"{VillageText.Capital(friend)} saw it first. I will never hear the end of it."),
                        w.Chance(3) ? w.ByTemper("Careful, let me look.", "Let me see!", "What is it?", "Probably just a rock.", "I knew something was there.") : null);
                }
            }
            return null;
        }

        private static VillagerIntent Sleep(Who w)
        {
            var thought = w.B.Nocturnal
                ? w.Pick(
                    $"Sleeping through the glare. The {w.B.Waking} is when we live.",
                    $"Asleep. In my dreams I get to {w.Goal}, and it is easy.",
                    $"{VillageText.Capital(w.B.Next)}, I will {w.Goal}. For now, sleep.",
                    "Fast asleep with the shutters closed against the sun.")
                : w.Pick(
                    $"Asleep. In my dreams I get to {w.Goal}, and it is easy.",
                    $"{VillageText.Capital(w.B.Next)}, I will {w.Goal}. For now, sleep.",
                    "Fast asleep. Somewhere in the dream, the work is already done.",
                    $"Asleep while {w.Tone.Dark}.");
            return Intent(w, V.Rest, w.State.Plan.home, V.Calm, thought, null);
        }

        private static VillagerIntent Unwind(Who w, float hour)
        {
            var friend = w.Friend();
            if (friend != null && w.Rng.Next(5) < 3)
            {
                var f = friend.name;
                var theirGoal = VillageText.GoalFragment(friend.goal, "get some rest");
                return Intent(w, V.Talk, friend.id, w.Pick(V.Calm, V.Joyful), w.Pick(
                        $"I want to ask {f} how the {w.B.Waking} went.",
                        $"{f} looks tired. Maybe I can help them {theirGoal}.",
                        $"Time to swap stories with {f}.",
                        $"{f} will have opinions about how I should {w.Goal}. Let's hear them."),
                    w.Chance(2) ? w.ByTemper($"How did it go, {f}?", $"{f}! Sit, tell me everything.", $"Long {w.B.Waking}, {f}?", $"Still standing, {f}?", $"Did you see the sky, {f}?") : null);
            }

            var predawn = w.B.Nocturnal && hour < 12f;
            var thought = predawn
                ? w.Pick(
                    "The sky is paling. Soon the town will close its eyes.",
                    $"One last look before sleep, while {w.Tone.Dark}.",
                    $"The {w.B.Waking} is nearly spent. Soon I will {w.Goal}.")
                : w.Pick(
                    $"Sitting a while to watch {w.Tone.Dusk}.",
                    $"The work can wait. I want to see {w.Tone.Dusk}.",
                    $"Listening to {w.Tone.Sound} and thinking about how to {w.Goal}.");
            return Intent(w, V.Rest, Gathering(w.World), V.Calm, thought, null);
        }

        private static VillagerIntent Work(Who w)
        {
            var world = w.World;
            var workplace = Workplace(world, w.State.Plan);
            string target;
            if (workplace != null && w.Rng.Next(10) < 7) target = workplace;
            else
            {
                var workKinds = new[] { "workshop", "farm", "dock", "market", "tower", "temple" };
                target = Find(world, workKinds[w.Rng.Next(workKinds.Length)]) ?? workplace ?? Gathering(world);
            }
            var structure = world.FindStructure(target);
            var place = VillageText.Place(structure);
            var action = w.Chance(4) ? V.Walk : ActionAt(structure);

            var moods = new List<string>();
            switch (w.Temper)
            {
                case Temper.Bold: moods.AddRange(new[] { V.Proud, V.Joyful, V.Calm }); break;
                case Temper.Gentle: moods.AddRange(new[] { V.Calm, V.Calm, V.Curious }); break;
                case Temper.Dreamy: moods.AddRange(new[] { V.Curious, V.Calm, V.Joyful }); break;
                default: moods.AddRange(new[] { V.Calm, V.Proud, V.Calm }); break;
            }
            var goal = w.State.Plan.goal ?? "";
            if (goal.IndexOf("before", StringComparison.OrdinalIgnoreCase) >= 0) moods.Add(V.Worried);
            var mood = moods[w.Rng.Next(moods.Count)];

            var options = new List<string>
            {
                $"If I can {w.Goal}, nobody here will ever forget it.",
                $"{VillageText.GoalSentence(goal)} That is the whole plan, and I am sticking to it.",
                w.ByTemper(
                    $"One task, then the next. That is how you {w.Goal}.",
                    $"Faster, faster. I will {w.Goal}, and they will all see it.",
                    $"Quietly, carefully. I can {w.Goal} if I don't rush it.",
                    $"They said I couldn't {w.Goal}. They also said the {w.Tone.Ground} was soft.",
                    $"I wonder what it will feel like to finally {w.Goal}."),
            };
            // Lines that name the place only when the goal doesn't already, so nothing is said twice.
            if (structure != null && goal.IndexOf(structure.name ?? "", StringComparison.OrdinalIgnoreCase) < 0 &&
                goal.IndexOf(place, StringComparison.OrdinalIgnoreCase) < 0)
            {
                options.Add($"Back to {place}. Somebody has to {w.Goal}, and it is going to be me.");
                options.Add($"Every {w.B.Waking} at {place} gets me a little closer. I will {w.Goal}.");
            }
            else options.Add($"Head down, hands busy. Every {w.B.Waking} like this counts.");
            var whisper = LastWhisper(w.State);
            if (whisper != null && w.Chance(3))
                options = new List<string> { $"The giant told me, \"{whisper}\" I keep turning it over." };
            var thought = options[w.Rng.Next(options.Count)];

            // Working hours stay quiet, so a speech bubble always means something happened.
            return Intent(w, action, target, mood, thought, null);
        }

        /// <summary>
        /// Picks the newest recent line worth reacting to and the villager who reacts. Returns that
        /// villager's index, or -1 when nothing calls for a reaction.
        /// </summary>
        private int React(VillageSimulation sim, WorldBehaviour behaviour, IList<string> recent, out VillagerIntent intent)
        {
            intent = null;
            if (recent == null || sim.Villagers.Count == 0) return -1;
            var world = sim.World;
            for (var k = recent.Count - 1; k >= 0; k--)
            {
                var line = recent[k] ?? "";
                var lower = line.ToLowerInvariant();
                var pick = (int)((uint)Hash(_seed, sim.Day, line.Length, k) % (uint)sim.Villagers.Count);
                Who At(int index) => new Who(sim, behaviour, sim.Villagers[index], new Random(Hash(_seed, sim.Day, line.Length, k + 101)));

                if (line.StartsWith("Player:", StringComparison.Ordinal))
                {
                    var watched = Named(sim, line, "looked at ");
                    if (watched >= 0)
                    {
                        var w = At(watched);
                        intent = Intent(w, V.Rest, null, w.ByTemper(V.Curious, V.Proud, V.Afraid, V.Curious, V.Joyful), w.Pick(
                                "The giant's eye is on me. I don't dare move.",
                                "The giant is looking right at me. I will stand very still until it passes.",
                                "The giant is watching me. Maybe it likes what I do."),
                            w.ByTemper("Steady. The giant is watching.", "Like what you see, giant?", "The giant sees me...", $"Have I got {w.Tone.Ground} on my nose?", "The giant is looking at me!"));
                        return watched;
                    }

                    var whispered = Named(sim, line, "whispered to ");
                    if (whispered >= 0)
                    {
                        var w = At(whispered);
                        var words = Quoted(line) ?? "something only I could hear";
                        intent = Intent(w, V.Rest, null, w.ByTemper(V.Curious, V.Curious, V.Afraid, V.Curious, V.Joyful), w.Pick(
                                $"A voice from the sky said \"{words}\" What does it want from me?",
                                $"The giant whispered to me: \"{words}\" I can't stop thinking about it.",
                                $"Did I dream it? \"{words}\" No. The giant said it."),
                            w.ByTemper("I heard you, giant.", "Did everyone hear that?", "Who said that?", "Wonderful. Now the sky talks.", "The sky spoke to me!"));
                        return whispered;
                    }

                    var v = At(pick);
                    if (lower.Contains("rain"))
                    {
                        var farm = Find(world, "farm") ?? Gathering(world);
                        intent = Intent(v, V.Gather, farm, v.Pick(V.Joyful, V.Curious), v.Pick(
                                $"Rain from the giant's hand! The {v.Tone.Ground} drinks it up.",
                                $"The giant made it rain. {VillageText.Capital(VillageText.Place(world.FindStructure(farm)))} will be glad of it.",
                                "I saw the rain fall from a hand bigger than the sky."),
                            v.Pick("Rain, from the sky's hand!", "The giant brought rain!", "Feel that? Rain!"));
                    }
                    else if (lower.Contains("sun") || lower.Contains("light"))
                        intent = Intent(v, V.Celebrate, Gathering(world), V.Joyful, v.Pick(
                                "The clouds opened like curtains. That was the giant.",
                                $"Warm light on the {v.Tone.Ground}. Somebody up there is kind."),
                            v.Pick("The clouds opened for us!", "Sun! The giant's own sun!"));
                    else if (lower.Contains("gift"))
                        intent = Intent(v, V.Walk, Gathering(world), V.Curious, v.Pick(
                                "Something fell from the giant's fingers. I need to see it.",
                                "A gift from above. I wonder who it is meant for."),
                            v.Pick("A gift! Who is it for?", "Look what the giant left!"));
                    else
                        intent = Intent(v, V.Talk, Gathering(world), V.Curious, v.Pick(
                                "Something huge just happened, and nobody agrees what it meant.",
                                "The giant did something. I am going to find out what."),
                            v.Pick("Did you see that?", "What was that?"));
                    return pick;
                }

                if (line.StartsWith("Village:", StringComparison.Ordinal))
                {
                    var v = At(pick);
                    var written = line.IndexOf("It is written:", StringComparison.Ordinal);
                    if (written >= 0)
                    {
                        var tenet = line.Substring(written + "It is written:".Length).Trim();
                        intent = Intent(v, V.Pray, Find(world, "temple") ?? Gathering(world), V.Calm, v.Pick(
                                $"I keep repeating the new teaching: {tenet}",
                                $"It is written, so it is true: {tenet}",
                                $"Say it slowly, so the children learn it: {tenet}"),
                            v.Pick("It is written.", "So it is written.", "Now we know."));
                        return pick;
                    }
                    var named = line.IndexOf("named the new ground ", StringComparison.Ordinal);
                    if (named >= 0)
                    {
                        var place = line.Substring(named + "named the new ground ".Length).TrimEnd('.', ' ');
                        intent = Intent(v, V.Celebrate, Gathering(world), V.Proud, v.Pick(
                                $"I can't believe we reached {place}.",
                                $"Someone will sing about {place} one day, and I was there."),
                            VillageText.Clip(v.Pick($"We made it to {place}!", $"{VillageText.Capital(place)} is ours!"), 60));
                        return pick;
                    }
                    if (line.Contains("began a"))
                    {
                        intent = Intent(v, V.Build, Gathering(world), v.Pick(V.Proud, V.Worried), v.Pick(
                                "Hauling paper for the crossing. Don't look down.",
                                "The crossing has begun. Every hand on the rope."),
                            v.Pick("Hold it steady!", "Pull together!"));
                        return pick;
                    }
                }
            }
            return -1;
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

        /// <summary>The text between the first pair of double quotes, clipped for a thought, or null.</summary>
        private static string Quoted(string line)
        {
            var open = line.IndexOf('"');
            var close = open >= 0 ? line.IndexOf('"', open + 1) : -1;
            if (close <= open + 1) return null;
            var words = VillageText.Clip(line.Substring(open + 1, close - open - 1).Trim(), 70);
            if (words.Length == 0) return null;
            var last = words[words.Length - 1];
            return last == '.' || last == '!' || last == '?' || last == '…' ? words : words + ".";
        }

        /// <summary>The words of the newest whisper this villager remembers, or null.</summary>
        private static string LastWhisper(VillagerState v)
        {
            for (var i = v.Memory.Count - 1; i >= 0; i--)
            {
                var line = v.Memory[i];
                if (line.IndexOf(VillageSimulation.WhisperMarker, StringComparison.Ordinal) >= 0) return Quoted(line);
            }
            return null;
        }

        /// <summary>Longest thought and spoken line the relay accepts; offline lines keep to the same limits.</summary>
        public const int MaxThought = 160;
        public const int MaxSay = 60;

        private static VillagerIntent Intent(Who w, string action, string target, string mood, string thought, string say) =>
            new VillagerIntent
            {
                villagerId = w.Id, action = action, target = target, mood = mood,
                thought = VillageText.Clip(thought, MaxThought),
                say = VillageText.Clip(say, MaxSay),
            };

        private static string HomePlace(Who w)
        {
            var home = w.World.FindStructure(w.State.Plan.home);
            return home == null ? "home" : VillageText.Place(home);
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
                default: return V.Build;
            }
        }

        private static readonly string[] StopWords =
        {
            "the", "that", "this", "with", "from", "into", "onto", "before", "after", "enough", "whole", "every",
            "their", "there", "them", "they", "keep", "make", "first", "until", "through", "year's", "what", "when",
        };

        /// <summary>Kinds of place a role or goal word points to, e.g. a smith works in a workshop.</summary>
        private static readonly string[][] RoleKinds =
        {
            new[] { "smith", "workshop" }, new[] { "forge", "workshop" }, new[] { "maker", "workshop" }, new[] { "grind", "workshop" },
            new[] { "builder", "workshop" }, new[] { "carpent", "workshop" }, new[] { "fish", "dock" }, new[] { "net", "dock" },
            new[] { "sail", "dock" }, new[] { "farm", "farm" }, new[] { "grow", "farm" }, new[] { "grove", "farm" },
            new[] { "harvest", "farm" }, new[] { "field", "farm" }, new[] { "lookout", "tower" }, new[] { "watch", "tower" },
            new[] { "trade", "market" }, new[] { "merchant", "market" }, new[] { "sell", "market" }, new[] { "buy", "market" },
            new[] { "priest", "temple" }, new[] { "keeper of", "temple" }, new[] { "pray", "temple" }, new[] { "water", "well" },
        };

        /// <summary>The structure that best fits the villager's role and goal, never someone else's house.</summary>
        private static string Workplace(WorldSpec world, VillagerPlan plan)
        {
            var text = ((plan.role ?? "") + " " + (plan.goal ?? "")).ToLowerInvariant();
            var words = new List<string>();
            foreach (var raw in text.Split(new[] { ' ', ',', '.', '\'', '-' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = raw.EndsWith("s", StringComparison.Ordinal) && raw.Length > 4 ? raw.Substring(0, raw.Length - 1) : raw;
                if (word.Length >= 4 && Array.IndexOf(StopWords, word) < 0) words.Add(word);
            }

            string best = null;
            var bestScore = 0;
            foreach (var s in world.structures)
            {
                if (s.kind == "house" && s.id != plan.home) continue;
                var name = (s.name ?? "").ToLowerInvariant();
                var score = 0;
                foreach (var word in words) if (name.Contains(word)) score += 3;
                foreach (var rk in RoleKinds) if (s.kind == rk[1] && text.Contains(rk[0])) { score += 2; break; }
                if (score > bestScore) { best = s.id; bestScore = score; }
            }
            return best;
        }

        /// <summary>A structure the event's own words mention ("shared at the Warm Well"), or null.</summary>
        private static string EventPlace(WorldSpec world, WorldEvent ev)
        {
            var d = (ev.description ?? "").ToLowerInvariant();
            if (d.Length == 0) return null;
            foreach (var s in world.structures)
            {
                var name = (s.name ?? "").ToLowerInvariant();
                if (name.StartsWith("the ", StringComparison.Ordinal)) name = name.Substring(4);
                if (name.Length >= 4 && d.Contains(name)) return s.id;
            }
            return null;
        }

        private static string Find(WorldSpec world, string kind)
        {
            var s = world.structures.Find(x => x.kind == kind);
            return s?.id;
        }

        private static string Gathering(WorldSpec world) =>
            Find(world, "well") ?? Find(world, "market") ?? (world.structures.Count > 0 ? world.structures[0].id : null);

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
