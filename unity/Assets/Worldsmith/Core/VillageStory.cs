// Where villagers belong and what the village writes down when something real happens: a whisper
// acted on, a goal reached, a drought broken, a gift found. Shared by the simulation (which decides
// that a thing happened, whatever mind proposed the intents) and the offline brain (which writes the
// villagers' own lines about it), so the chronicle and the thoughts always name the same place.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core
{
    /// <summary>Finding the right structure for a villager, a goal, a deed or a cell.</summary>
    public static class VillagePlaces
    {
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

        public static string Find(WorldSpec world, string kind) => world?.structures?.Find(x => x.kind == kind)?.id;

        /// <summary>Where the village gathers: the well, the market, or the first structure.</summary>
        public static string Gathering(WorldSpec world) =>
            Find(world, "well") ?? Find(world, "market") ?? (world != null && world.structures.Count > 0 ? world.structures[0].id : null);

        /// <summary>
        /// The island's most special structure: one with its own hero model first, then a monument, tower,
        /// temple or bridge, then the gathering place.
        /// </summary>
        public static string Landmark(WorldSpec world)
        {
            if (world == null) return null;
            var hero = world.structures.Find(s => !string.IsNullOrWhiteSpace(s.heroPrompt));
            if (hero != null) return hero.id;
            foreach (var kind in new[] { "monument", "tower", "temple", "bridge" })
            {
                var id = Find(world, kind);
                if (id != null) return id;
            }
            return Gathering(world);
        }

        /// <summary>The structure that best fits the villager's role and goal, never someone else's house.</summary>
        public static string GoalPlace(WorldSpec world, VillagerPlan plan, string goal = null) =>
            Best(world, plan, (plan?.role ?? "") + " " + (goal ?? plan?.goal ?? ""));

        /// <summary>Where the villager's trade is done, from the role alone (a fisher's pier, a smith's smithy).</summary>
        public static string RolePlace(WorldSpec world, VillagerPlan plan) => Best(world, plan, plan?.role ?? "");

        /// <summary>The kind of workplace the villager's role points to ("workshop" for a smith), or null.</summary>
        public static string RoleKind(VillagerPlan plan)
        {
            var role = (plan?.role ?? "").ToLowerInvariant();
            foreach (var rk in RoleKinds) if (role.Contains(rk[0])) return rk[1];
            return null;
        }

        private static string Best(WorldSpec world, VillagerPlan plan, string raw)
        {
            if (world == null || plan == null) return null;
            var text = raw.ToLowerInvariant();
            var words = new List<string>();
            foreach (var part in text.Split(new[] { ' ', ',', '.', '\'', '-' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = part.EndsWith("s", StringComparison.Ordinal) && part.Length > 4 ? part.Substring(0, part.Length - 1) : part;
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

        /// <summary>The structure nearest to a cell (ties go to the earlier one in the world's list).</summary>
        public static StructurePlan Nearest(WorldSpec world, Cell cell)
        {
            if (world == null) return null;
            StructurePlan best = null;
            var bestDistance = int.MaxValue;
            foreach (var s in world.structures)
            {
                var d = s.cell.Manhattan(cell);
                if (d < bestDistance) { best = s; bestDistance = d; }
            }
            return best;
        }

        /// <summary>A structure whose name appears in <paramref name="text"/> ("rain poured over Salt Cottage"), or null.</summary>
        public static StructurePlan Named(WorldSpec world, string text)
        {
            if (world == null || string.IsNullOrWhiteSpace(text)) return null;
            var lower = text.ToLowerInvariant();
            StructurePlan best = null;
            var bestLength = 0;
            foreach (var s in world.structures)
            {
                var name = (s.name ?? "").Trim().ToLowerInvariant();
                if (name.StartsWith("the ", StringComparison.Ordinal)) name = name.Substring(4);
                if (name.Length >= 3 && lower.Contains(name) && name.Length > bestLength) { best = s; bestLength = name.Length; }
            }
            return best;
        }

        /// <summary>The tool or thing a villager's hands are on all day: "the anvil", "the nets".</summary>
        public static string Prop(VillagerPlan plan)
        {
            var text = ((plan?.role ?? "") + " " + (plan?.goal ?? "")).ToLowerInvariant();
            if (text.Contains("lantern")) return "the lantern paper";
            if (text.Contains("smith") || text.Contains("forge")) return "the anvil";
            if (text.Contains("lens") || text.Contains("grind")) return "the grinding wheel";
            if (text.Contains("chime") || text.Contains("bell")) return "the tuning fork";
            if (text.Contains("star") || text.Contains("carv") || text.Contains("map")) return "the chisel";
            if (text.Contains("fish") || text.Contains("net")) return "the nets";
            if (text.Contains("echo") || text.Contains("trade") || text.Contains("merchant")) return "the scales";
            if (text.Contains("lookout") || text.Contains("watch") || text.Contains("mountain")) return "the spyglass";
            if (text.Contains("fig") || text.Contains("farm") || text.Contains("grove") || text.Contains("soil")) return "the roots";
            if (text.Contains("water")) return "the water jars";
            if (text.Contains("priest") || text.Contains("pray")) return "the candles";
            return "my tools";
        }
    }

    /// <summary>A first-person and a third-person telling of the same sight, so thought and chronicle agree.</summary>
    public struct Sight
    {
        /// <summary>"swore the sea glowed", for "Ilsa climbed the Ember Watch and swore the sea glowed."</summary>
        public string Told;
        /// <summary>"The sea was glowing. Nobody believes me yet.", for the villager's own thought.</summary>
        public string Seen;
    }

    /// <summary>The lines the village writes into its chronicle and memories when something real happens.</summary>
    public static class VillageStory
    {
        public const string DroughtBroken = "The rain broke the drought. They will remember who sent it.";

        /// <summary>How one gets to know a landmark: climbing a tower, touching a stone.</summary>
        public static string Visit(StructurePlan s)
        {
            var place = VillageText.Place(s);
            switch (s?.kind)
            {
                case "tower": return $"climbed {place}";
                case "monument": return $"put both hands on {place}";
                case "temple": return $"sat alone in {place}";
                case "well": return $"leaned far over {place}";
                case "bridge": return $"stood in the middle of {place}";
                case "dock": return $"walked to the very end of {place}";
                case "market": return $"walked {place} after the stalls had gone";
                default: return $"went alone to {place}";
            }
        }

        private static readonly Dictionary<string, Sight[]> Sights = new Dictionary<string, Sight[]>
        {
            ["volcanic"] = new[]
            {
                new Sight { Told = "swore the sea glowed", Seen = "The sea was glowing from underneath. I saw it, and I will keep saying so." },
                new Sight { Told = "saw the mountain breathe out gold", Seen = "The mountain breathed out gold, once, slow. Like it was asleep and dreaming." },
                new Sight { Told = "counted lights on the water where no boat was", Seen = "Seven lights on the water and not one boat. I counted twice." },
            },
            ["desert"] = new[]
            {
                new Sight { Told = "swore a lantern was burning far out in the empty sand", Seen = "A lantern, out in the empty sand where nobody lives. It blinked when I did." },
                new Sight { Told = "saw the dunes had moved a step closer", Seen = "The dunes moved a step closer while I watched. Nobody ever believes that part." },
                new Sight { Told = "heard the stars ticking like a cooling kiln", Seen = "Up there the stars tick as they cool, like the kiln at dawn. I heard it." },
            },
            ["crystal"] = new[]
            {
                new Sight { Told = "heard a note no chime on the reef has ever played", Seen = "A note no chime here has ever played. It came from inside the glass." },
                new Sight { Told = "swore the reef sang their name back", Seen = "I said my name to the reef and it sang it back, a little out of tune." },
                new Sight { Told = "saw a light moving inside the crystal, slow as a fish", Seen = "Something was moving inside the crystal, slow as a fish. It knew I was there." },
            },
            ["tundra"] = new[]
            {
                new Sight { Told = "saw green fire hanging over the ice", Seen = "Green fire, hanging over the ice like washing on a line. I couldn't breathe." },
                new Sight { Told = "heard the ice say something in a long low voice", Seen = "The ice spoke. One long low word. I don't know which word." },
            },
            ["jungle"] = new[]
            {
                new Sight { Told = "heard the whole canopy go silent at once", Seen = "Every bird stopped at the same moment, as if someone had asked them to." },
                new Sight { Told = "saw a flower open that only opens for the moon", Seen = "A flower opened as I watched. It only does that for the moon, they say." },
            },
            ["archipelago"] = new[]
            {
                new Sight { Told = "saw an island that is on no map", Seen = "An island out there, on no map at all. It was gone when I blinked." },
                new Sight { Told = "watched the tide go out and keep going", Seen = "The tide went out and kept going. Then it remembered and came back." },
            },
            ["meadow"] = new[]
            {
                new Sight { Told = "saw the hills breathing in their sleep", Seen = "The hills breathe when they sleep. Slowly. You have to be very still to see it." },
                new Sight { Told = "counted one star too many", Seen = "One star too many tonight. I counted three times." },
            },
        };

        /// <summary>A sight for a discovery at a landmark, chosen by <paramref name="pick"/>.</summary>
        public static Sight SightFor(string biome, int pick)
        {
            if (!Sights.TryGetValue((biome ?? "").Trim().ToLowerInvariant(), out var list)) list = Sights["meadow"];
            return list[(int)((uint)pick % (uint)list.Length)];
        }

        /// <summary>"Ilsa climbed the Ember Watch and swore the sea glowed."</summary>
        public static string DiscoveryLine(string name, StructurePlan landmark, Sight sight) =>
            $"{name} {Visit(landmark)} and {sight.Told}.";

        /// <summary>The chronicle line for a goal reached, in one of a few shapes.</summary>
        public static string GoalDoneLine(string name, string goal, StructurePlan place, int days, int pick)
        {
            var g = VillageText.GoalFragment(goal, "finish what they started");
            var at = place != null ? VillageText.Place(place) : "the village";
            switch ((int)((uint)pick % 3u))
            {
                case 0: return $"After {Days(days)} at {at}, {name} finally managed to {g}.";
                case 1: return $"{name} set out to {g}, and did. {VillageText.Capital(at)} was witness.";
                default: return $"It is done: {name} managed to {g}. The whole village came to see.";
            }
        }

        private static string Days(int n) => n <= 1 ? "a single day" : $"{n} days";

        /// <summary>A smaller goal to take up once a big one is done, from where the work happened and the villager's temper.</summary>
        public static string NextGoal(VillagerPlan plan, StructurePlan place, string friend, Temper temper, int done)
        {
            var kind = place?.kind ?? VillagePlaces.RoleKind(plan) ?? "house";
            var at = place != null ? VillageText.Place(place) : "home";
            friend = string.IsNullOrWhiteSpace(friend) ? "a neighbour" : friend;
            var options = new List<string>();
            switch (kind)
            {
                case "workshop": options.AddRange(new[] { $"Teach {friend} the trick of it", $"Mend every tool in {at}", "Make a small one just for the giant" }); break;
                case "farm": options.AddRange(new[] { "Save the best seeds for next year", $"Grow enough to share with {friend}", "Plant one row for the giant" }); break;
                case "dock": options.AddRange(new[] { "Mend the nets before the next tide", $"Take {friend} out on the water", "Name the boat at last" }); break;
                case "market": options.AddRange(new[] { "Trade it on for something stranger", $"Find {friend} a bargain", "Keep a stall for the giant's gifts" }); break;
                case "tower": options.AddRange(new[] { $"Teach {friend} to read the signs", "Keep the watch all season", "Ring the bell at every change" }); break;
                case "temple": options.AddRange(new[] { "Write down every prayer said this season", $"Teach {friend} the old song", "Leave a light for the giant" }); break;
                case "well": options.AddRange(new[] { "Keep the well clean through the dry days", $"Carry water for {friend}", "Find where the water comes from" }); break;
                case "monument": options.AddRange(new[] { "Carve the giant's hand into the stone", $"Show {friend} how to read it", "Find a stone for next year" }); break;
                default: options.AddRange(new[] { $"Help {friend} with whatever is next", $"Fix what is broken in {at}", "Rest one whole day, on purpose" }); break;
            }
            if (temper == Temper.Bold) options.Add("Do it all again twice as big");
            if (temper == Temper.Dreamy) options.Add("Find out why it worked");
            if (temper == Temper.Wry) options.Add("Tell nobody how close it came to failing");
            return options[(int)((uint)(done * 7 + (plan?.id?.Length ?? 0)) % (uint)options.Count)];
        }

        /// <summary>What the giant left, as found by someone who knows their own trade.</summary>
        public static string GiftThing(VillagerPlan finder, string biome, int pick)
        {
            switch (VillagePlaces.Prop(finder))
            {
                case "the anvil": return "a hammer that weighs nothing at all";
                case "the lantern paper": return "a paper lantern already lit, with no flame inside";
                case "the grinding wheel": return "a lens no bigger than a tear";
                case "the tuning fork": return "a chime that rings when nobody touches it";
                case "the chisel": return "a chisel of something like starlight";
                case "the nets": return "a fish folded out of silver paper";
                case "the scales": return "a coin with nobody's face on it";
                case "the spyglass": return "a spyglass that shows tomorrow's weather";
                case "the roots": return "a seed as big as a fist and warm to hold";
                case "the water jars": return "a cup that is never quite empty";
            }
            var any = new[] { "a folded paper bird that will not stay still", "a thimble the size of a bucket", "a key to no door on the island" };
            return any[(int)((uint)pick % (uint)any.Length)];
        }

        /// <summary>"Tobin found the giant's gift by the Warm Well: a hammer that weighs nothing at all."</summary>
        public static string GiftFoundLine(string name, StructurePlan near, string thing) =>
            $"{name} found the giant's gift by {VillageText.Place(near, "the square")}: {thing}.";

        /// <summary>"Sun through the giant's rain: a rainbow stood over the Ash Terraces."</summary>
        public static string RainbowLine(StructurePlan over) =>
            $"Sun through the giant's rain: a rainbow stood over {VillageText.Place(over, "the village")}.";
    }
}
