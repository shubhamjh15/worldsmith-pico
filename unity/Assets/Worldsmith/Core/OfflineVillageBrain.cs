// Decides villager intents without any network, so Showcase mode and a dropped connection
// still give a living village. Deterministic for a given world, day, hour and seed, so it is testable
// and the demo plays the same way every take.
using System;
using System.Collections.Generic;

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
            var world = sim.World;
            var reacting = React(sim, recent, out var reaction);
            for (int i = 0; i < sim.Villagers.Count; i++)
            {
                var v = sim.Villagers[i];
                if (i == reacting) { response.intents.Add(reaction); continue; }
                var rng = new Random(Hash(_seed, sim.Day, (int)(sim.Hour * 4f), i));
                response.intents.Add(DecideOne(world, v, sim.Hour, activeEvent, rng));
            }
            if (activeEvent != null)
                response.chronicle = activeEvent.description;
            return response;
        }

        private static VillagerIntent DecideOne(WorldSpec world, VillagerState v, float hour, WorldEvent ev, Random rng)
        {
            var name = v.Plan.name;
            if (ev != null)
            {
                switch (ev.kind)
                {
                    case "festival":
                        return Intent(v, "celebrate", Gathering(world), "joyful", $"{name} has waited all year for this.", "Come, dance!");
                    case "storm":
                    case "eruption":
                        return Intent(v, "flee", v.Plan.home, "afraid", $"{name} wants walls around them right now.", "Get inside!");
                    case "drought":
                        return Intent(v, "gather", Find(world, "well") ?? Gathering(world), "worried", $"{name} is counting every drop.", null);
                    case "visitor":
                        return Intent(v, "trade", Find(world, "market") ?? Find(world, "dock") ?? Gathering(world), "curious", $"{name} wonders what the stranger brought.", "Who are you?");
                    case "discovery":
                        return Intent(v, "walk", Gathering(world), "curious", $"{name} heard something new was found.", null);
                }
            }

            if (hour < 6f || hour >= 21f)
                return Intent(v, "rest", v.Plan.home, "calm", $"{name} is asleep and dreaming about: {v.Plan.goal}", null);

            if (hour >= 18f)
            {
                var talkTo = world.villagers.Count > 1 ? world.villagers[rng.Next(world.villagers.Count)] : null;
                if (talkTo != null && talkTo.id != v.Plan.id)
                    return Intent(v, "talk", talkTo.id, "calm", $"{name} wants to hear how {talkTo.name}'s day went.", "Long day?");
                return Intent(v, "rest", Gathering(world), "calm", $"{name} is watching the light go.", null);
            }

            // Working hours: head somewhere that serves the villager's goal.
            var workKinds = new[] { "workshop", "farm", "dock", "market", "tower", "temple" };
            var target = Find(world, workKinds[rng.Next(workKinds.Length)]) ?? Gathering(world);
            var action = rng.Next(3) == 0 ? "build" : "gather";
            return Intent(v, action, target, rng.Next(4) == 0 ? "proud" : "calm", $"{name} is working toward: {v.Plan.goal}", null);
        }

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

                if (line.StartsWith("Player:", StringComparison.Ordinal))
                {
                    var watched = LookedAt(sim, line);
                    if (watched >= 0)
                    {
                        var w = sim.Villagers[watched];
                        intent = Intent(w, "rest", null, "awed", $"{w.Plan.name} felt the giant's eye and froze.", "The giant sees me!");
                        return watched;
                    }
                    var v = sim.Villagers[pick];
                    if (lower.Contains("rain"))
                        intent = Intent(v, "gather", Find(world, "farm") ?? Gathering(world), "amazed", $"{v.Plan.name} saw rain fall from the giant's hand.", "Rain, from the sky's hand!");
                    else if (lower.Contains("sun") || lower.Contains("light"))
                        intent = Intent(v, "celebrate", Gathering(world), "joyful", $"{v.Plan.name} watched the clouds part.", "The clouds opened for us!");
                    else if (lower.Contains("gift"))
                        intent = Intent(v, "walk", Gathering(world), "curious", $"{v.Plan.name} wants to see what the giant left.", "A gift! Who is it for?");
                    else
                        intent = Intent(v, "talk", Gathering(world), "curious", $"{v.Plan.name} is thinking about what the giant did.", "Did you see that?");
                    return pick;
                }

                if (line.StartsWith("Village:", StringComparison.Ordinal))
                {
                    var v = sim.Villagers[pick];
                    var written = line.IndexOf("It is written:", StringComparison.Ordinal);
                    if (written >= 0)
                    {
                        var tenet = line.Substring(written + "It is written:".Length).Trim();
                        intent = Intent(v, "rest", Gathering(world), "reverent", $"{v.Plan.name} repeats the new teaching: {tenet}", "It is written.");
                        return pick;
                    }
                    var named = line.IndexOf("named the new ground ", StringComparison.Ordinal);
                    if (named >= 0)
                    {
                        var place = line.Substring(named + "named the new ground ".Length).TrimEnd('.', ' ');
                        intent = Intent(v, "celebrate", Gathering(world), "proud", $"{v.Plan.name} cannot believe they reached {place}.", $"We made it to {place}!");
                        return pick;
                    }
                    if (line.Contains("began a"))
                    {
                        intent = Intent(v, "build", Gathering(world), "determined", $"{v.Plan.name} is hauling paper for the crossing.", "Hold it steady!");
                        return pick;
                    }
                }
            }
            return -1;
        }

        /// <summary>The villager named in "The giant looked at Mira...", or -1.</summary>
        private static int LookedAt(VillageSimulation sim, string line)
        {
            const string marker = "looked at ";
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

        private static VillagerIntent Intent(VillagerState v, string action, string target, string mood, string thought, string say) =>
            new VillagerIntent { villagerId = v.Plan.id, action = action, target = target, mood = mood, thought = thought, say = say };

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
