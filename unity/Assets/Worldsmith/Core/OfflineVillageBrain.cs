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

        /// <summary>Activity that fits the time of day and any event that is running.</summary>
        public TickResponse Decide(VillageSimulation sim, WorldEvent activeEvent = null)
        {
            var response = new TickResponse();
            var world = sim.World;
            for (int i = 0; i < sim.Villagers.Count; i++)
            {
                var v = sim.Villagers[i];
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
