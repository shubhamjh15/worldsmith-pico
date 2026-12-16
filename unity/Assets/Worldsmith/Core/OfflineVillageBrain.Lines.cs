// The offline village's lines, one pool per situation. Each pool has a dozen or more ways to say the
// same kind of thing, built from the villager's own goal, place, tools, neighbours and temper and from the
// world's tone, so two villagers in the same moment rarely sound alike and one villager does not repeat
// itself. A line longer than MaxThought is left out of its pool rather than cut short, so every line that is
// shown reads whole. Keys ("work.goal.mid.3") are stable per villager, which is what VillagerState.RecentLines
// remembers.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core
{
    public sealed partial class OfflineVillageBrain
    {
        private sealed class Pool
        {
            public readonly List<KeyValuePair<string, string>> Lines = new List<KeyValuePair<string, string>>();
            private readonly string _root;
            private string _prefix;
            private int _n;

            public Pool(string root) { _root = root; _prefix = root; }

            /// <summary>Starts a group of lines with its own keys, so optional groups never shift each other.</summary>
            public Pool Sub(string name)
            {
                _prefix = _root + "." + name;
                _n = 0;
                return this;
            }

            public Pool Add(string text)
            {
                var key = _prefix + "." + _n++;
                if (!string.IsNullOrWhiteSpace(text) && text.Length <= MaxThought) Lines.Add(new KeyValuePair<string, string>(key, text));
                return this;
            }

            public Pool If(bool condition, string text)
            {
                if (condition) return Add(text);
                _n++;
                return this;
            }

            public static implicit operator List<KeyValuePair<string, string>>(Pool p) => p.Lines;
        }

        private static string Cap(string s) => VillageText.Capital(s);
        private static string P(StructurePlan s, string fallback = "the square") => VillageText.Place(s, fallback);

        // ---------- Working ----------

        private static Pool GoalWorkLines(Who w)
        {
            var p = new Pool("work.goal");
            string gp = w.Gp, Gp = w.GpCap, goal = w.Goal, f = w.FriendName;
            if (w.Progress < 0.34f)
            {
                p.Sub("early")
                 .Add($"Barely begun at {gp}. The first part always looks easiest from outside.")
                 .Add($"Laid everything out at {gp}. Now comes the part where it goes wrong.")
                 .Add($"Started again at {gp}, smaller this time. Small, I can finish.")
                 .Add($"Nobody is watching me at {gp} yet. Good. Early mistakes are cheap.")
                 .Add($"I will {goal}. {Cap(w.Part)} that means sweeping {gp} and thinking hard.")
                 .Add($"{w.PropCap} and I are still getting to know each other. It is winning.")
                 .Add($"Measured it all twice at {gp}. It came out different both times.")
                 .Add($"{Cap(w.Ground)} in everything at {gp}. I keep going anyway.")
                 .Add($"Day one of a long road. I will {goal}, one small piece at a time.");
                if (w.State.GoalsDone > 0)
                {
                    p.Sub("after")
                     .Add($"A smaller job now: {goal}. After the last one, it feels like a holiday.")
                     .Add($"Back at {gp} with a new plan. Nobody needs to know how tired I am.")
                     .Add($"New plan: {goal}. The old one is finished and I'm still grinning.");
                }
            }
            else if (w.Progress < 0.75f)
            {
                p.Sub("mid")
                 .Add($"Halfway, maybe. The work at {gp} is starting to look like I meant it.")
                 .Add($"More done than not. I can almost see how to {goal}.")
                 .Add($"The work at {gp} has a rhythm now. I hum it without noticing.")
                 .Add($"{w.PropCap} and I understand each other now. We argue less.")
                 .Add($"Stopped to look at what I've done at {gp}. Then stopped looking and kept going.")
                 .Add($"Some {w.Waking}s it goes backwards. Not this one. This one went.")
                 .Add($"If {f} asks, it's going fine. It is, mostly.")
                 .Add($"Every {w.Waking} at {gp} buys a little more. I'm rich in small pieces.")
                 .Add($"Past the middle now. The middle is where people give up. Not me.");
            }
            else
            {
                p.Sub("late")
                 .Add($"So close at {gp} I keep checking it twice, then a third time.")
                 .Add($"One more push and I will {goal}. Hands, don't fail me now.")
                 .Add($"Nearly there. I can't remember what {gp} looked like before I started.")
                 .Add("Almost done, and suddenly I don't want it to end.")
                 .Add($"{f} keeps finding reasons to walk past {gp}. They can tell it's nearly finished.")
                 .Add("The last part is the smallest and the slowest. I'm being patient. Mostly.")
                 .Add($"Nearly done at {gp}. I've already planned where everyone will stand to see it.")
                 .Add($"A few more {w.Waking}s. I can smell the finish from here.");
            }

            p.Sub("temper");
            switch (w.Temper)
            {
                case Temper.Bold:
                    p.Add($"Faster. I will {goal}, and the whole island will hear about it.")
                     .Add($"Sang the whole time at {gp}. Loudly. The work liked it.")
                     .Add($"Gave half my lunch away at {gp}. Worked twice as hard to make up for it.");
                    break;
                case Temper.Gentle:
                    p.Add($"Quietly, carefully. Work like this at {gp} hates to be rushed.")
                     .Add($"Nobody saw how hard the work at {gp} was {w.Part}. That's fine. I saw.")
                     .Add($"I talk to {w.Prop} when nobody's at {gp}. It helps. Don't tell anyone.");
                    break;
                case Temper.Wry:
                    p.Add($"They said I couldn't {goal}. They also said the {w.Ground} was soft.")
                     .Add($"{Gp}: where my plans go to be humbled.")
                     .Add($"Made a mistake at {gp} so good I might call it a design.");
                    break;
                case Temper.Dreamy:
                    p.Add($"I wonder what it will feel like, the day I finally {goal}.")
                     .Add($"Lost an hour at {gp} watching the light move. Worth it.")
                     .Add($"Does {gp} know what I'm making in it? I think it might.");
                    break;
                default:
                    p.Add($"One task, then the next. That is how you {goal}.")
                     .Add($"Wrote down what to do at {gp} {w.Part}. Doing it in order.")
                     .Add($"Counted twice, cut once. {Gp} rewards patience.");
                    break;
            }
            p.Sub("night")
             .If(w.B.Nocturnal, $"Working by lantern light at {gp}. The night is long and kind.")
             .If(w.B.Nocturnal, $"The heat is gone and the work at {gp} is easy again.")
             .If(w.B.Nocturnal && w.Sim.Hour < 5f, $"Past midnight at {gp}. My best work happens while the stars watch.");
            p.Sub("drought")
             .If(w.Sim.Drought != null, $"Thirsty work at {gp} with the well this low. Small sips. Keep going.")
             .If(w.Sim.Drought != null, $"Even at {gp} all anyone talks about is water.");
            AddEchoes(p, w);
            return p;
        }

        private static Pool RoleWorkLines(Who w, StructurePlan place)
        {
            string rp = P(place), Rp = Cap(rp), gp = w.Gp;
            return new Pool("work.role")
                .Add($"Out at {rp} first. Whatever I bring back goes to {gp}.")
                .Add($"{Rp} {w.Part}. It's not {gp}, but {gp} doesn't run on wishes.")
                .Add($"Every hour at {rp} is an hour I'll spend at {gp} later.")
                .Add($"Working {rp}, thinking about {gp}. My hands are here; my head isn't.")
                .Add($"{Rp} is where the work starts. {Cap(gp)} is where it ends up.")
                .Add($"Busy at {rp}. If I want to {w.Goal}, this is the dull half of it.")
                .Add($"{Rp} again, {w.Prop} again. It's the steady part of the plan.")
                .Add($"Took the long shift at {rp}. {Cap(gp)} will be fed for days.")
                .Add($"{w.FriendName} waved at me at {rp}. I waved back with {w.Prop}.")
                .Add($"At {rp} with {w.Tone.Sound} for company. Good for thinking.");
        }

        private static Pool ErrandLines(Who w, StructurePlan place)
        {
            string ep = P(place), Ep = Cap(ep), gp = w.Gp;
            var owner = w.World.villagers.Find(v => v.home == place.id && v.id != w.Id)?.name;
            var p = new Pool("errand")
                .Add($"Over at {ep} to borrow what I forgot. I always forget something.")
                .Add($"Errand to {ep}. Everyone's news ends up there, so I'll hear it.")
                .Add($"Stopped by {ep} on the way. I'll be back at {gp} before anyone misses me.")
                .Add($"{Ep}, for an hour. A change of place helps when the work gets stuck.");
            p.Sub(place.kind ?? "other");
            switch (place.kind)
            {
                case "well":
                    p.Add($"Water from {ep} for the work. It tastes of {w.Ground}, but it's water.")
                     .Add($"Filling jars at {ep}. Someone always has news here.");
                    break;
                case "market":
                    p.Add($"Haggling at {ep} for something I need at {gp}.")
                     .Add($"Wandering {ep} for supplies. Mostly I'm looking.");
                    break;
                case "farm":
                    p.Add($"Helping at {ep} for an hour. Hands are hands.")
                     .Add($"Pulling weeds at {ep}. Somebody has to, and today it's me.");
                    break;
                case "dock":
                    p.Add($"Down at {ep}, asking the water what the weather's doing.")
                     .Add($"Coiling ropes at {ep}. Nobody asked; it just needed doing.");
                    break;
                case "tower":
                    p.Add($"Up {ep} for a look. From up there, {gp} looks small and doable.")
                     .Add($"Climbed {ep} to see the whole island at once. It fits in one look.");
                    break;
                case "temple":
                    p.Add($"A quiet minute at {ep}. Then back to it.")
                     .Add($"Left something small at {ep}. For luck, for the giant, for whoever.");
                    break;
                case "workshop":
                    p.Add($"Borrowing a tool from {ep}. I'll bring it back. Probably.")
                     .Add($"Watching how they work at {ep}. Stealing ideas, politely.");
                    break;
                case "monument":
                    p.Add($"Touched {ep} on the way past, for luck. Everyone does.")
                     .Add($"Read a line off {ep} again. It means something different every time.");
                    break;
                case "bridge":
                    p.Add($"Crossing {ep} again. It hums a little under my feet.")
                     .Add($"Stood in the middle of {ep} and listened. It was humming my name. Probably.");
                    break;
                case "house":
                    p.If(owner != null, $"Knocking at {ep} to see if {owner} needs anything.")
                     .If(owner != null, $"Dropping something off at {ep}. {owner} will pretend not to be pleased.");
                    break;
            }
            return p;
        }

        private static Pool WalkLines(Who w, StructurePlan to)
        {
            string tp = P(to), f = w.FriendName;
            return new Pool("walk")
                .Add($"On my way to {tp}, taking the long way round.")
                .Add($"Walking to {tp}. My feet know the path better than I do.")
                .Add($"Off to {tp}, {w.Ground} underfoot and {w.Tone.Sound} in my ears.")
                .Add($"Heading for {tp}, rehearsing what I'll say if anyone asks how it's going.")
                .Add($"Walking to {tp} and counting my steps. I lose count every time.")
                .Add($"Halfway to {tp} I remembered why I was going. Good.")
                .Add($"Crossing the island to {tp}. It's smaller than it feels.")
                .If(w.Landmark != tp, $"To {tp}, past {w.Landmark}. I always look up at it.")
                .Add($"Walking to {tp}. Waved at {f}. {f} pretended not to see.")
                .Add($"On the path to {tp}. {Cap(w.Tone.Air)}.")
                .Add($"Going to {tp} at a pace that says I'm busy. I am, a little.")
                .Add($"Walking to {tp} {w.Part}. The light is doing something nice to the {w.Ground}.");
        }

        private static Pool DroughtLines(Who w, StructurePlan wellPlan)
        {
            string well = P(wellPlan, "the well"), Well = Cap(well);
            return new Pool("drought")
                .Add("I'm counting every drop, and the count keeps getting smaller.")
                .Add($"{Well} is lower than it was {w.B.Prev}. Everyone has noticed.")
                .Add($"Nobody says it out loud, but everyone is watching {well}.")
                .Add("Thirst makes every task take twice as long.")
                .Add($"Lowered the bucket into {well} and heard it scrape the bottom.")
                .Add($"Rationing at {well}: one cup for me, one for the work at {w.Gp}.")
                .Add($"If the giant can make rain, now would be a good {w.Waking} for it.")
                .Add("I keep looking at the sky. It keeps looking back, empty.")
                .Add($"Even the {w.Ground} looks thirsty.")
                .Add($"The queue at {well} is quiet. Nobody wants to take the last of it.")
                .Add($"Licked my lips at {well} and tasted {w.Ground}. That's the drought for you.")
                .Add("Somewhere above us is a hand that could end this. I wish it would.");
        }

        // ---------- Evenings and nights ----------

        private static Pool RestLines(Who w, StructurePlan at)
        {
            string g = P(at), f = w.FriendName;
            var tone = w.Tone;
            var p = new Pool("rest");
            var predawn = w.B.Nocturnal && w.Sim.Hour < 12f;
            var dusk = w.B.Nocturnal && w.Sim.Hour >= 12f;
            if (predawn)
            {
                p.Sub("dawn")
                 .Add("The sky is paling. Soon the town will close its eyes.")
                 .Add($"One last look while {tone.Dark}.")
                 .Add($"The night is nearly spent. Next night I will {w.Goal}.")
                 .Add($"Putting out lanterns at {g}, one for each thing I finished.")
                 .Add("Dawn is coming. Time to go in before it finds me.")
                 .Add($"Yawning at {g}. The {w.Ground} is already warming.");
            }
            else if (dusk)
            {
                p.Sub("waking")
                 .Add($"Waking with the dark. The {w.Ground} is cooling under my feet.")
                 .Add($"The sun is finally down. {Cap(tone.Air)}, and I'm awake.")
                 .Add($"First lanterns going up around {g}. The town is opening its eyes.")
                 .Add("Stretching off the day's sleep. Night is for the living.");
            }
            p.Sub("any")
             .Add($"Sitting a while to watch {tone.Dusk}.")
             .Add($"The work can wait. I want to see {tone.Dusk}.")
             .Add($"Listening to {tone.Sound} and thinking about how to {w.Goal}.")
             .Add($"Sitting by {g} with nothing in my hands. It feels strange and good.")
             .Add("Watching the others come in. Everyone walks differently when they're tired.")
             .Add($"By {g}, letting the {w.Waking} settle. {Cap(tone.Air)}.")
             .Add($"Counting what I did at {w.Gp}. More than I thought.")
             .Add($"Stretching my back at {g}. {w.PropCap} left a blister. Worth it.")
             .Add($"Watching {f} pretend not to be tired.")
             .Add($"The {w.Waking} is folding itself up. I'm sitting by {g} to watch it go.")
             .Add($"Nothing to do but sit at {g} and listen to {tone.Sound}.")
             .Add($"Feet up by {g}. Tomorrow I'll {w.Goal}. Or try, at least.");
            AddEchoes(p, w);
            return p;
        }

        private static Pool TalkLines(Who w, VillagerPlan friend)
        {
            var f = friend.name;
            var theirGoal = VillageText.GoalFragment(w.Sim.Find(friend.id)?.Goal ?? friend.goal, "get some rest");
            var theirPlace = P(w.World.FindStructure(w.Sim.Find(friend.id)?.GoalPlace ?? friend.home), "the square");
            w.State.Bonds.TryGetValue(friend.id, out var bond);
            return new Pool("talk")
                .Add($"I want to ask {f} how the {w.Waking} went.")
                .Add($"{f} looks tired. Maybe I can help them {theirGoal}.")
                .Add($"Time to swap stories with {f}.")
                .Add($"{f} will have opinions about how I should {w.Goal}. Let's hear them.")
                .Add($"Sitting with {f}. We don't need to say much.")
                .Add($"{f} has news from {theirPlace}. I can tell by the walk.")
                .Add($"Telling {f} about my {w.Waking} at {w.Gp}. Leaving out the bad parts.")
                .Add($"{f} always knows when I'm stuck. Tonight I'm not. I think.")
                .Add($"Comparing blisters with {f}. {f} wins, as usual.")
                .Add($"Asking {f} what they'd do about {w.Gp}. I won't do it, but I'll listen.")
                .Add($"{f} and I argue about the weather every evening. It's tradition.")
                .Add($"Walking over to {f}. Some days you need someone else's voice.")
                .Sub("bond")
                .If(bond >= 2, $"{f} and I have talked every {w.Waking} lately. I've started saving things to tell them.")
                .If(bond >= 1, $"Back to {f}. After what the giant stirred up, we have things to say.");
        }

        /// <summary>
        /// What a villager says on turning to a friend: about the friend's own work (TalkAbout) when their role, goal or
        /// workplace is known, and a plain greeting only when none is. A dreamy villager still asks what the giant's
        /// newest deed means (a rainbow's question is kept for the night: WonderWaits). Round 10's film ended on "Are you all right, Kesh?", said to the grove keeper who counts
        /// water in sips.
        /// </summary>
        private static string TalkSay(Who w, VillagerPlan friend)
        {
            var f = friend.name;
            var lines = new[]
            {
                $"How did it go, {f}?", $"Sit down, {f}. You've earned it.",
                $"{f}! Sit, tell me everything.", $"{f}! You'll never guess my day.",
                $"Long {w.Waking}, {f}?", $"Are you all right, {f}?",
                $"Still standing, {f}?", $"Your day can't beat mine, {f}.",
                $"Did you see the sky, {f}?",
                NewestDeed(w.Sim, out _) == null ? $"Did you dream last night, {f}?"
                    : WonderWaits(w.Sim) ? $"Did you see the rainbow, {f}?" : AskWhatItMeans(f),
            };
            var t = (int)w.Temper * 2;
            var asks = w.Temper == Temper.Dreamy && NewestDeed(w.Sim, out _) != null;
            for (var pick = 0; pick < 2; pick++)
            {
                if (asks && pick == 1) continue; // the question about the giant's deed stays
                var about = TalkAbout(w.Sim, w.Temper, friend, pick);
                if (about != null) lines[t + pick] = about;
            }
            return w.SayByTemper(lines);
        }

        /// <summary>
        /// A line said to <paramref name="friend"/> about their own work, in the speaker's temper: their role ("No rest
        /// for a grove keeper, eh, Kesh?"), their goal ("Tobin! How's the bell coming?") or the place it
        /// is done ("How goes it at the Date Grove, Kesh?"). In a drought, someone whose work is water hears about the
        /// well. Two lines per temper (pick 0 and 1); when one can't be written within MaxSay and MaxSayWords the other,
        /// or a plainer one, is given; null
        /// when the friend has no role, goal or workplace to talk about.
        /// </summary>
        public static string TalkAbout(VillageSimulation sim, Temper temper, VillagerPlan friend, int pick)
        {
            if (sim == null || friend == null || string.IsNullOrWhiteSpace(friend.name)) return null;
            var f = friend.name;
            var state = sim.Find(friend.id);
            var goalText = VillageText.Clean(state?.Goal ?? friend.goal);
            var goal = goalText.Length > 0 ? VillageText.GoalFragment(goalText) : null;
            // The thing being made or mended ("bell" for "Forge a bell loud enough..."), asked after as a thing; not for a
            // goal that only works on a place ("Light the whole square").
            var g0 = goal?.ToLowerInvariant();
            var thing = g0 != null && (AfterVerb(g0, MakingVerbs) != null || AfterVerb(g0, MendingVerbs) != null) ? MadeThing(goalText) : null;
            // "Mend the nets": the nets are; "Grind a lens": the lens is.
            var many = thing != null && thing.EndsWith("s", StringComparison.Ordinal) && !thing.EndsWith("ss", StringComparison.Ordinal)
                       && !System.Text.RegularExpressions.Regex.IsMatch(g0, $@"\ban? ([a-z'-]+ )?{System.Text.RegularExpressions.Regex.Escape(thing)}\b");
            var roleText = VillageText.Clean(friend.role).ToLowerInvariant();
            var role = roleText.Length > 0 ? roleText : null;
            var a = role == null ? null : ("aeiou".IndexOf(role[0]) >= 0 ? "an " : "a ") + role;
            // Where the work is done: the goal's place, else the role's; never a house ("Did Dune House behave today?").
            var at = sim.World.FindStructure(state?.GoalPlace ?? VillagePlaces.GoalPlace(sim.World, friend, goalText));
            if (at == null || at.kind == "house") at = sim.World.FindStructure(VillagePlaces.RolePlace(sim.World, friend));
            if (at != null && at.kind == "house") at = null;
            var p = at != null ? VillageText.Place(at, null) : null;

            string first, second;
            var work = ((role ?? "") + " " + goalText).ToLowerInvariant();
            if (sim.Drought != null && (work.Contains("water") || work.Contains("well") || VillagePlaces.RoleKind(friend) == "well"))
            {
                first = $"{f}, the well's a hand lower.";
                second = $"Every drop counts now, {f}.";
            }
            else
            {
                switch (temper)
                {
                    case Temper.Bold:
                        first = role != null ? $"{f}! Best {role} on the island!" : null;
                        second = thing != null ? (many ? $"{f}! How are the {thing} coming?" : $"{f}! How's the {thing} coming?") : goal != null ? $"{f}! You'll {goal} yet!" : null;
                        break;
                    case Temper.Gentle:
                        first = a != null ? $"Long day for {a}, {f}?" : null;
                        second = p != null ? $"Rest, {f}. {VillageText.Capital(p)} will keep." : null;
                        break;
                    case Temper.Wry:
                        first = a != null ? $"No rest for {a}, eh, {f}?" : null;
                        second = p != null ? $"Did {p} behave today, {f}?" : null;
                        break;
                    case Temper.Dreamy:
                        first = a != null ? $"What's it like, being {a}, {f}?" : null;
                        second = p != null ? $"Do you dream about {p}, {f}?" : null;
                        break;
                    default:
                        first = p != null ? $"How goes it at {p}, {f}?" : null;
                        second = thing != null ? (many ? $"Are the {thing} done yet, {f}?" : $"Is the {thing} done yet, {f}?") : goal != null ? $"{f}, still set to {goal}?" : null;
                        break;
                }
            }
            // Plainer lines on the same work, for when a long name or goal leaves a temper's own line too long.
            var back = p != null ? $"Back from {p}, {f}?" : null;
            var busy = a != null ? $"Busy day for {a}, {f}?" : null;
            string zero = null;
            foreach (var line in new[] { first, second, back, busy }) if (Sayable(line)) { zero = line; break; }
            if ((pick & 1) == 0) return zero;
            // The second line differs from the first wherever there is another to say.
            foreach (var line in new[] { second, first, busy, back }) if (Sayable(line) && line != zero) return line;
            return zero;
        }

        // Goals that work on a thing already there, which can still be asked after: "Are the nets done yet?".
        private static readonly string[] MendingVerbs = { "mend", "fix", "repair", "grind" };

        /// <summary>Most words a spoken line built from a villager's role or goal may have: a slip reads at a glance.</summary>
        public const int MaxSayWords = 8;

        private static bool Sayable(string line) =>
            line != null && line.Length <= MaxSay && line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length <= MaxSayWords;

        private static Pool SleepLines(Who w)
        {
            string gp = w.Gp, f = w.FriendName, goal = w.Goal;
            var p = new Pool("sleep")
                .Add($"Asleep. In the dream, the work at {gp} is finished and nobody is surprised.")
                .Add("Asleep, and the giant's hand is in the dream again, cupped over the roof like a lid.")
                .Add($"Asleep. {f} is in the dream, asking to borrow {w.Prop}. The answer is still no.")
                .Add($"Sleeping hard. {Cap(w.B.Next)} I {goal}.")
                .Add($"Asleep with {w.Tone.Sound} for a lullaby.")
                .Add("Out like a lamp. One boot still on.")
                .Add($"Talking in my sleep about {gp}. Nobody is awake to hear it.")
                .Add("Dreaming the whole island is a page and someone huge is reading it.")
                .Add($"Asleep. In the dream I can {goal} with my eyes closed. Which they are.")
                .Add($"Asleep while {w.Tone.Dark}.")
                .Add($"Snoring, probably. {f} will tell me in the morning.")
                .Add($"Asleep, and dreaming of {w.Ground}, which is the most boring dream there is.")
                .If(w.Progress >= 0.5f, $"Asleep, but my hands keep working on {gp} without me.")
                .If(w.State.GoalsDone > 0, "Sleeping like someone who finished something. Best sleep there is.");
            p.Sub("night")
             .If(w.B.Nocturnal, "Sleeping through the glare with a cloth over my eyes.")
             .If(w.B.Nocturnal, "Asleep. The sun can have the day; it's welcome to it.")
             .If(w.B.Nocturnal, $"Shutters shut against the heat. The night is when we live.")
             .If(w.B.Nocturnal, $"Asleep in the hot hours, dreaming of cool {w.Ground}.");
            var whisper = LastWhisper(w.State);
            p.Sub("echo")
             .If(whisper != null, $"Asleep, and the giant's words follow me in: \"{whisper}\"")
             .If(w.Sim.RainPlace != null && w.Sim.RainTurn >= w.Sim.Turn - 4, $"Asleep to the sound of rain still dripping off {P(w.Sim.RainPlace)}.");
            return p;
        }

        // ---------- Events ----------

        private static Pool ShelterLines(Who w, WorldEvent ev)
        {
            var threat = ev.kind == "eruption" ? "the mountain" : "the storm";
            var home = VillageText.Place(w.World.FindStructure(w.State.Plan.home), "home");
            string f = w.FriendName, gp = w.Gp;
            return new Pool("shelter")
                .Add($"Not out here, not with {threat} like this. Home.")
                .Add($"{Cap(home)} has stood through worse. It has to stand through this.")
                .Add($"I can feel {threat} in my teeth. Inside, now.")
                .Add($"If {f} isn't indoors yet, I'll drag them in myself.")
                .Add($"Left {w.Prop} at {gp}. It'll have to fend for itself.")
                .Add($"Shutters down, door barred, {threat} rattling everything.")
                .Add($"Running for {home}. Don't look back, don't look back.")
                .Add($"Whatever I was doing at {gp} can wait until {threat} has had its say.")
                .Add($"{Cap(threat)} doesn't care how close I am to finishing. Inside.")
                .Add($"Home, with a cloth over my mouth and {threat} at the door.")
                .If(ev.kind == "eruption", $"{Cap(w.Ground)} on everything. The mountain is clearing its throat.")
                .If(ev.kind == "storm", "The wind is trying every door on the island, one by one.");
        }

        private static Pool FestivalLines(Who w, StructurePlan place)
        {
            string fp = P(place), f = w.FriendName;
            return new Pool("festival")
                .Add("I've waited all year for this, and I'm not wasting a minute of it.")
                .Add($"Everyone is out at {fp}. Even {f} came.")
                .Add($"One {w.Waking} off from trying to {w.Goal}. Just one.")
                .Add($"If I dance badly enough, maybe {f} will join in.")
                .Add($"Eating more than my share at {fp}. It's allowed {w.B.Now}.")
                .Add($"The whole island at {fp}, all talking at once. I love it.")
                .Add($"Someone started a song at {fp} and nobody knows the second verse.")
                .Add("Wearing my good clothes. They itch. Worth it.")
                .Add($"{f} is telling the old story again. It gets bigger every year.")
                .Add($"Clapping until my hands sting at {fp}.")
                .Add($"For once nobody at {fp} is talking about work.")
                .Add($"I'll remember this {w.Waking} at {fp} when the work gets hard.");
        }

        private static Pool SilentFestivalLines(Who w, StructurePlan place)
        {
            string fp = P(place), f = w.FriendName;
            return new Pool("hush")
                .Add($"No one speaks {w.B.Now}, so I'm listening to {w.Tone.Sound} instead.")
                .Add("Holding my words like a held note. They'll keep until it ends.")
                .Add($"It's hard to stay quiet when I want to tell {f} everything.")
                .Add("Not a word. My hands and my face will have to do the talking.")
                .Add($"Bowed to {f} instead of saying hello. {f} bowed back, deeper. Show-off.")
                .Add($"Pressed my palm to {fp}. That counts as a word, I think.")
                .Add($"Drew {w.Gp} in the air with one finger so {f} would know how it's going.")
                .Add("Someone dropped a cup and the whole crowd flinched. Then we all smiled.")
                .Add($"Passed {f} a sweet without a word. That's how you say thank you {w.B.Now}.")
                .Add("Mouthed a joke at the children. They're shaking with silent laughter.")
                .Add($"So quiet at {fp} I can hear everyone breathing.")
                .Add("Silence is louder than I expected. Every footstep is an announcement.")
                .Add($"Wrote a word on {f}'s palm with my fingertip. {f} guessed wrong.");
        }

        private static Pool VisitorLines(Who w, StructurePlan place)
        {
            string at = P(place), f = w.FriendName;
            return new Pool("visitor")
                .Add("A stranger! I want to know what they carried all this way.")
                .Add("Strangers bring stories. I'll trade for a good one.")
                .Add($"Maybe the stranger knows how to {w.Goal}.")
                .Add($"{f} is already at the front of the crowd at {at}. Of course.")
                .Add("The stranger's boots are covered in dust from somewhere else.")
                .Add($"Going to bring the stranger to see {w.Gp}. Showing off, a bit.")
                .Add("The stranger laughs at our jokes in all the wrong places. I like them.")
                .Add("I want to ask the stranger everything, and also nothing, in case it's rude.")
                .Add($"Somebody new at {at}. Even the air feels different.")
                .Add($"Traded a story for a story at {at}. Mine was better.");
        }

        private static Pool DiscoveryLines(Who w, StructurePlan place)
        {
            string at = P(place), f = w.FriendName;
            return new Pool("found")
                .Add("Something new has been found, and I want to see it with my own eyes.")
                .Add($"Everyone is heading to {at}. So am I.")
                .Add($"If it's real, maybe it will help me {w.Goal}.")
                .Add($"{f} saw it first. I'll never hear the end of it.")
                .Add($"Elbowing through the crowd at {at}. I'm small, I'm quick, I'm nearly there.")
                .Add("Something new on an island where nothing is new. I need to see it.")
                .Add($"Everyone has a theory about what's at {at}. Mine is the best one.")
                .Add($"Left {w.Gp} mid-task to go and see. It had better be worth it.");
        }

        // ---------- Whispers ----------

        private static Pool HeardVisitLines(Who w, string q, string o, string flavour)
        {
            var p = new Pool("heard.visit");
            if (flavour == "share")
                return p.Add($"The giant whispered \"{q}\" I'm going to find {o}.")
                        .Add($"\"{q}\" said the sky. All right. {o}, then.")
                        .Add($"A whisper from above: \"{q}\" I've been too proud to ask {o}. Not now.");
            return p.Add($"The giant whispered \"{q}\" Off to find {o}.")
                    .Add($"\"{q}\" said the sky. Well. {o}, here I come.")
                    .Add($"A voice from above: \"{q}\" I'm going to {o} right now.")
                    .Add($"\"{q}\" The giant wouldn't say it if it weren't true. Where's {o}?");
        }

        private static Pool VisitLines(Who w, string o, string flavour)
        {
            var other = w.Sim.Find(w.State.Agenda?.Target);
            var near = P(other != null ? VillagePlaces.Nearest(w.World, other.Cell) : null, "the square");
            var p = new Pool("visit." + flavour);
            switch (flavour)
            {
                case "prank":
                    return p.Add($"Moved {o}'s things, just a little. Now to stand nearby looking innocent.")
                            .Add($"{o}'s tools are somewhere else now. The giant made me do it.")
                            .Add($"Done. {o} will be looking for those for an hour.");
                case "boast":
                    return p.Add($"Told {o} the giant picked me. Watching it sink in.")
                            .Add($"Said it to {o} in front of everyone. No going back now.")
                            .Add($"Walked right up to {o} at {near} and said it. The giant is on my side.");
                case "suspect":
                    return p.Add($"{o} talks about me when I leave. The giant said so. I'm saying so too.")
                            .Add($"Found {o} at {near}. Time to clear the air, whatever's in it.")
                            .Add($"I'm going to ask {o} straight out what they say about me.");
                case "share":
                    return p.Add($"Asked {o} for help. The giant was right; it was easy to ask.")
                            .Add($"Sat down with {o}, like the giant said. Everything tastes better shared.")
                            .Add($"Found {o} at {near}. Two pairs of hands, one job.");
                default:
                    return p.Add($"{o} is hiding something. The giant said so, and I'm asking.")
                            .Add($"Cornered {o} by {near}. Out with it.")
                            .Add($"I'll ask {o} straight out. No hints, no hinting.");
            }
        }

        private static string VisitSay(Who w, string o, string flavour)
        {
            switch (flavour)
            {
                case "prank": return w.ByTemper($"Lose something, {o}?", $"Looking for something, {o}? Ha!", $"Sorry, {o}. The giant said to.", $"Checked under the roof, {o}?", $"Things move on their own, {o}.");
                case "boast": return w.ByTemper($"The giant chose me, {o}.", $"Beat that, {o}! The giant's with me!", $"I think the giant likes me, {o}.", $"Sorry, {o}. The giant has favourites.", $"The giant whispered to me, {o}. Me.");
                case "suspect": return w.ByTemper($"I hear you talk about me, {o}.", $"Say it to my face, {o}!", $"{o}, have I upset you?", $"Talking about me again, {o}?", $"{o}, what do you say when I'm gone?");
                case "share": return w.ByTemper($"Help me with it, {o}?", $"{o}! Come and help, you'll love it!", $"Would you help me, {o}?", $"I need you, {o}. Don't make it weird.", $"The sky says we work together, {o}.");
                default: return w.ByTemper($"What are you hiding, {o}?", $"Out with it, {o}! What's the secret?", $"{o}... is there something you're not saying?", $"So, {o}. Anything to confess?", $"{o}, the sky says you have a secret.");
            }
        }

        private static Pool VisitAftermathLines(Who w, string o) =>
            new Pool("visited")
                .Add($"Said it to {o}. Now I wait.")
                .Add($"{o} hasn't answered yet. The silence is almost an answer.")
                .Add("Did what the giant asked. My heart is still going like a drum.")
                .Add($"I can feel {o} thinking from here.");

        private static Pool AnswerLines(Who w, string o, string flavour)
        {
            var p = new Pool("answer." + flavour);
            switch (flavour)
            {
                case "prank":
                    return p.Add($"Who moved my things? {o}, standing there whistling. Of course.")
                            .Add($"My tools walked off on their own, and {o} is trying very hard not to laugh.");
                case "boast":
                    return p.Add($"{o} says the giant chose them. We'll see about that.")
                            .Add($"{o} is crowing about the giant. Somebody has to answer.");
                case "suspect":
                    return p.Add($"{o} thinks I talk behind their back. I only said nice things. Mostly.")
                            .Add($"{o} looked hurt. I'd better say it plainly.");
                case "share":
                    return p.Add($"{o} asked for my help. I'm glad they finally did.")
                            .Add($"{o} wants a hand with it. I've been waiting to be asked.");
                default:
                    return p.Add($"{o} wants to know my secret. Fine. It's a small one.")
                            .Add($"{o} asked what I'm hiding. Nobody has asked me straight before.");
            }
        }

        private static string AnswerSay(Who w, string o, string flavour)
        {
            switch (flavour)
            {
                case "prank": return w.ByTemper($"Put them back, {o}.", $"{o}! You menace!", "Oh. That's where they went.", $"Very funny, {o}. Very funny.", "Did the giant move them?");
                case "boast": return w.ByTemper("We'll see who it chose.", "Chose you? I'll show you!", "I'm happy for you, really.", "It chose you to be loud.", "Maybe it chose all of us.");
                case "suspect": return w.ByTemper("Only good things, I promise.", "Never! Well. Once.", "I'd never. Not about you.", "Only about your cooking.", "I said you were brave.");
                case "share": return w.ByTemper("Of course. Show me where.", "Yes! Lead the way!", "I'd like that very much.", "Fine, but I get the good stool.", "Together, then. Like the giant said.");
                default: return w.ByTemper("Only a recipe. Nothing more.", $"A surprise, {o}! You'll see!", "It's... a present. For you.", "If I told you, it wouldn't be hidden.", "A dream I had. About the giant.");
            }
        }

        private static Pool HeardHelpLines(Who w, string q)
        {
            var gp = w.Gp;
            return new Pool("heard.help")
                .Add($"The giant whispered \"{q}\" Straight back to {gp}, then.")
                .Add($"\"{q}\" said a voice the size of the sky. My hands already know what to do.")
                .Add($"A whisper from above: \"{q}\" I'm going to {gp}, and I'm going now.")
                .Add($"\"{q}\" Somebody up there believes in me. Back to work.");
        }

        private static Pool HelpLines(Who w, string q)
        {
            var gp = w.Gp;
            return new Pool("help")
                .Add($"The giant's words in my ears, and the work at {gp} goes twice as fast.")
                .Add($"I don't know what the giant saw in me, but {gp} is flying along.")
                .Add($"Since the whisper, {w.Prop} feels lighter. I'm not imagining it.")
                .Add($"Nobody has ever worked {gp} this fast. Not even me.")
                .Add($"\"{q}\" I hum it like a tune while I work.")
                .Add($"The giant believes I can {w.Goal}. Funny how much that helps.");
        }

        private static Pool HeardWonderLines(Who w, string q, StructurePlan place)
        {
            var lm = P(place, "the edge of the island");
            return new Pool("heard.wonder")
                .Add($"The giant whispered \"{q}\" I'm going to {lm}. Now, before I lose my nerve.")
                .Add($"\"{q}\" It came from the sky. {Cap(lm)} it is.")
                .Add($"A voice from above said \"{q}\" Nobody else heard it. I'm going to {lm}.")
                .Add($"\"{q}\" I've walked past {lm} every day of my life. Not today.");
        }

        private static Pool WonderLines(Who w, StructurePlan place, Sight sight)
        {
            var lm = P(place, "the edge of the island");
            var seen = string.IsNullOrEmpty(sight.Seen) ? "I saw something. I don't have the words yet." : sight.Seen;
            return new Pool("wonder")
                .Add(seen)
                .Add($"Back from {lm}. {seen}")
                .Add($"I went to {lm} because the giant said to. {seen}");
        }

        // ---------- Goals and gifts ----------

        private static Pool CelebrateLines(Who w)
        {
            var done = VillageText.GoalFragment(w.State.CompletedGoal);
            string gp = w.Gp, f = w.FriendName;
            return new Pool("done")
                .Add($"Done. I managed to {done}. I keep touching it to make sure.")
                .Add($"It's finished. {Cap(gp)} will never look the same to me.")
                .Add($"I said I would {done}, and I did. Somebody write it down.")
                .Add($"All those {w.Waking}s at {gp}, and now it's done. My hands don't know what to do.")
                .Add($"Finished! {f} came running. Everyone came running.")
                .Add($"I managed to {done}. Next: {w.Goal}. But not {w.B.Now}.")
                .Add($"It's done, and the people who said it couldn't be are all at {gp}, staring.");
        }

        private static Pool SeekGiftLines(Who w, StructurePlan near)
        {
            var p = P(near, "the square");
            return new Pool("seek")
                .Add($"Something fell from the giant's fingers near {p}. I'm going to look.")
                .Add($"The giant left something by {p}. I saw it glint.")
                .Add($"A gift from above, near {p}. I want to see it before anyone else does.")
                .Add($"The giant's fingers touched down by {p}. Something is lying there.")
                .Add($"I was nearest when the giant reached down by {p}. It's mine to find. Probably.")
                .Add($"Something by {p} that wasn't there a moment ago. Going, going.");
        }

        private static Pool GiftLines(Who w, StructurePlan near, string thing)
        {
            var p = P(near, "the square");
            thing = string.IsNullOrEmpty(thing) ? "something from the giant" : thing;
            return new Pool("gift")
                .Add($"The giant left {thing}. I can't stop turning it over.")
                .Add($"By {p} I found {thing}. I'm going to need a shelf.")
                .Add($"{Cap(thing)}. From the giant. For me, I think. Possibly for everyone.")
                .Add($"Grinning like a fool by {p}, holding {thing}.")
                .Add($"It's {thing}. Everyone wants to touch it. I'm letting them. Mostly.")
                .Add($"{Cap(thing)}. I'll use it to {w.Goal}, if it lets me.");
        }

        // ---------- The giant's deeds ----------

        private static Pool StareLines(Who w, StructurePlan near)
        {
            var np = P(near, "the square");
            var p = new Pool("stare")
                .Add("The giant's eye is on me. I don't dare move.")
                .Add($"The giant is looking right at me. I'll stand very still by {np} until it passes.")
                .Add("The giant is watching me. Maybe it likes what I do.")
                .Add("The giant's shadow, big as a cloud, and it's looking at me. Look busy.")
                .Add($"The giant stared at me so long I forgot what I came to {np} for.")
                .Add("Being looked at by the giant is like being looked at by everyone you ever let down.")
                .Add("The giant's eye found me. I straightened my collar. Why did I do that?")
                .Add($"The giant is still looking. I'll show it how we do things at {np}.")
                .Add("Does the giant watch everyone like this, or only me? I'll ask the others. Later.")
                .Add("The giant went quiet and looked at me. I counted to twenty.")
                .Add($"The giant looked, and I lost whatever I was doing at {np}.")
                .Add("The giant's eye is warm, like standing too near a hearth.");
            p.Sub("temper")
             .Add(w.ByTemper("Watched by the giant or not, the work is the same work.", "Let the giant look. I'm worth looking at.",
                 "I wish the giant would look at someone else. Anyone else.", $"Have I got {w.Ground} on my nose? The giant seems to think so.",
                 "I wonder what I look like to the giant. Small, probably. Busy."));
            return p;
        }

        private static string RainClause(StructurePlan s)
        {
            var at = P(s, "the village");
            switch (s?.kind)
            {
                case "farm": return $"Every row at {at} is shining.";
                case "well": return $"{Cap(at)} will rise a finger by morning.";
                case "workshop": return $"The roof of {at} hisses where the stones are hot.";
                case "dock": return "Rain on the sea, as if the sea needed more.";
                case "house": return $"The roof of {at} leaks in the same three places.";
                case "market": return $"Everyone at {at} crammed under one awning, laughing.";
                case "tower": return $"The bell rope at {at} swells and goes stiff.";
                case "temple": return $"Every chime at {at} rang with the first drops.";
                case "monument": return $"{Cap(at)} darkened, and every carved line showed.";
                case "bridge": return $"{Cap(at)} sings under the drops.";
                default: return "Everything is running with water.";
            }
        }

        private static Pool RainLines(Who w, StructurePlan place)
        {
            var p = P(place, "the whole village");
            var clause = RainClause(place);
            return new Pool("rain")
                .Add($"The giant's hand went dark over {p} and it rained. {clause}")
                .Add($"Rain on {p}, from a hand bigger than the sky. {clause}")
                .Add($"Ran to {p} to see the rain for myself. {clause}")
                .Add($"The giant chose {p} for its rain. I wonder why there.")
                .Add($"Rain! Only over {p}, as if someone aimed it.")
                .Add($"Standing in the giant's rain at {p} with my mouth open, like a child.")
                .Add($"It's raining on {p} and nowhere else. The {w.Ground} beside it is bone dry.")
                .Add($"I smelled the rain before it fell on {p}. {clause}")
                .Add($"Whoever asked the giant for rain on {p}, thank you.")
                .Add($"Drops as big as thimbles on {p}. The giant does nothing small.")
                .Add($"Got soaked at {p} on purpose. Best wash I've had all season.")
                .Add($"Catching the giant's rain at {p} in every pot I own.");
        }

        private static Pool DroughtOverLines(Who w, StructurePlan place)
        {
            var p = P(place, "the village");
            return new Pool("rained")
                .Add($"Rain on {p}, and the drought is over. I want to remember exactly how this smells.")
                .Add($"The giant broke the drought over {p}. We'll be telling this one for years.")
                .Add("Rain. Real rain. I counted every drop for days, and now I've lost count.")
                .Add($"The well will fill. {w.FriendName} is crying and pretending it's the rain.")
                .Add("The dry days are over. Someone up there was listening.")
                .Add($"Standing in the rain at {p} until I'm soaked through. I've earned it.")
                .Add($"Every pot, every cup, every hat on the island is out catching the giant's rain.")
                .Add($"The {w.Ground} is dark with rain for the first time in days. It smells like relief.");
        }

        private static Pool SunLines(Who w, StructurePlan place)
        {
            var p = P(place, "the village");
            return new Pool("sun")
                .Add($"The clouds opened over {p} like curtains. That was the giant.")
                .Add($"Warm light on {p}. Somebody up there is kind.")
                .Add($"The giant's palm opened and the sun came out over {p}. Everyone stopped to look.")
                .Add($"Sun on {p}. My shadow came back. I missed it.")
                .Add($"The giant pushed the clouds aside over {p}. They went without arguing.")
                .Add($"Light on {p} so bright I can see my own hands properly for once.")
                .Add($"Turned my face up at {p}. The giant's sun is warmer, I swear.")
                .Add($"Sunlight poured over {p}. Even the {w.Ground} looks pleased.")
                .Add($"The giant made a hole in the sky above {p}. The light fell through it.")
                .Add($"Standing in the giant's sunlight at {p} until my back is warm.")
                .Add($"Sun at {p}. {w.FriendName} came out to see it too.")
                .Add($"The clouds parted over {p}, exactly there. The giant has good aim.");
        }

        private static Pool RainbowLines(Who w, StructurePlan place)
        {
            var p = P(place, "the village");
            return new Pool("rainbow")
                .Add($"A rainbow over {p}! Rain and sun, both from the giant, and this is what they make.")
                .Add($"There's a rainbow standing over {p}. I'm afraid to blink.")
                .Add($"Rainbow over {p}. One end is in the {w.Ground}. I'm going to look for it.")
                .Add($"Rain, then sun, and now a rainbow over {p}. The giant is showing off.");
        }

        /// <summary>
        /// Thoughts under a rainbow whose tenet has just been written: the rainbow first, and the shrine rising for it
        /// on the island (IslandBuilder raises one for every tenet) as the village sees it.
        /// </summary>
        private static Pool RainbowShrineLines(Who w, StructurePlan place)
        {
            var p = P(place, "the village");
            return new Pool("rainbow.shrine")
                .Add($"A rainbow over {p}, and a shrine rising for it. The giant's hand did both.")
                .Add($"Rain, then sun, then a rainbow over {p}. We raised a shrine so nobody forgets.")
                .Add($"The rainbow stands over {p}, and a shrine is going up beneath it. Look at it shine.")
                .Add($"I'll tell the children: a rainbow over {p}, and the shrine went up under it.");
        }

        /// <summary>
        /// Thoughts as a villager turns to <paramref name="f"/> to ask what the giant's rainbow meant (AskAfterWonder):
        /// the rainbow is the reason, in a few tempers of wondering.
        /// </summary>
        private static Pool WonderAskLines(Who w, string f, StructurePlan place)
        {
            var p = P(place, "the village");
            return new Pool("wonder.ask")
                .Add($"Rain, then sun, then a rainbow over {p}. The giant meant something by it. I have to ask {f}.")
                .Add($"I can't stop looking where the rainbow stood over {p}. {f} will know what it means.")
                .Add($"A rainbow, from the giant's own hands. {f} always has a theory. I want to hear it.")
                .Add($"Nobody has said what the rainbow was for. I'll ask {f} before the day is out.")
                .Add($"The giant made a rainbow over {p}. Was it a gift, or a sign? Asking {f}.")
                .Add("The rainbow is still in my eyes. Someone has to say what it meant.");
        }

        // ---------- Remembering ----------

        /// <summary>Lines that look back on what this villager remembers best: answers, gifts, sights, goals, the giant.</summary>
        private static void AddEchoes(Pool p, Who w)
        {
            p.Sub("echo");
            string answered = null, answerer = null, gift = null, sight = null, done = null, rain = null, watched = null, told = null, toldWho = null;
            foreach (var m in w.State.Memory)
            {
                var body = MemoryBody(m);
                var at = body.IndexOf(" answered me: \"", StringComparison.Ordinal);
                if (at > 0) { answerer = body.Substring(0, at); answered = Between(body, '"'); continue; }
                if (body.StartsWith("answered ", StringComparison.Ordinal))
                {
                    var colon = body.IndexOf(':');
                    if (colon > 9) { toldWho = body.Substring(9, colon - 9); told = Between(body, '"'); }
                    continue;
                }
                if (body.StartsWith("found the giant's gift by ", StringComparison.Ordinal)) { gift = body.Substring(body.IndexOf(": ", StringComparison.Ordinal) + 2).TrimEnd('.'); continue; }
                if (body.StartsWith("managed to ", StringComparison.Ordinal)) { done = body.Substring(11).TrimEnd('.'); continue; }
                if (body.StartsWith("the giant's rain fell on ", StringComparison.Ordinal)) { rain = body.Substring(25).TrimEnd('.'); continue; }
                if (body.StartsWith("the giant watched me by ", StringComparison.Ordinal)) { watched = body.Substring(24).Replace(" for a long time.", ""); continue; }
                foreach (var verb in new[] { "climbed ", "put both hands on ", "sat alone in ", "leaned far over ", "stood in the middle of ", "walked to the very end of ", "went alone to " })
                    if (body.StartsWith(verb, StringComparison.Ordinal)) { var dot = body.IndexOf(". ", StringComparison.Ordinal); sight = dot > 0 ? body.Substring(verb.Length, dot - verb.Length) : null; }
            }
            p.If(answered != null, $"Still turning over what {answerer} said: \"{answered}\"")
             .If(told != null, $"I told {toldWho} \"{told}\" and I meant it. Mostly.")
             .If(gift != null, $"Everywhere I go, I carry {gift}. The giant's, and now mine.")
             .If(sight != null, $"Nobody believes what I saw at {sight}. I don't need them to.")
             .If(done != null, $"Every time I pass {w.Gp} I remember the day I managed to {done}.")
             .If(rain != null, $"{Cap(rain ?? "")} still smells of the giant's rain.")
             .If(watched != null, $"The giant watched me by {watched}. I stand a little straighter there now.");
            var whisper = LastWhisper(w.State);
            p.If(whisper != null && w.State.Agenda == null, $"The giant told me \"{whisper}\" I keep turning it over.");
        }

        /// <summary>"Day 3: worked at the smithy." becomes "worked at the smithy.".</summary>
        private static string MemoryBody(string memory)
        {
            var colon = memory.IndexOf(": ", StringComparison.Ordinal);
            return colon > 0 && memory.StartsWith("Day ", StringComparison.Ordinal) ? memory.Substring(colon + 2) : memory;
        }

        private static string Between(string s, char quote)
        {
            var open = s.IndexOf(quote);
            var close = open >= 0 ? s.IndexOf(quote, open + 1) : -1;
            return close > open + 1 ? VillageText.Clip(s.Substring(open + 1, close - open - 1), 50) : null;
        }

        /// <summary>The words of the newest whisper this villager remembers, ready to quote, or null.</summary>
        private static string LastWhisper(VillagerState v)
        {
            for (var i = v.Memory.Count - 1; i >= 0; i--)
            {
                var line = v.Memory[i];
                if (line.IndexOf(VillageSimulation.WhisperMarker, StringComparison.Ordinal) >= 0) return QuoteOf(Quoted(line));
            }
            return null;
        }
    }
}
