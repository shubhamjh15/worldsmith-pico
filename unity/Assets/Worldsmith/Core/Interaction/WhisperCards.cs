// Without a keyboard in the headset, a whisper is picked from three cards that float over the villager.
// Each card is a giant's whisper in the second person, short enough to read at a glance (at most
// MaxLength characters), and the three always offer three different intents: help (nudge them toward
// their goal), mischief (stir things up with a neighbour) and wonder (hint at something strange).
// Cards are built from that villager's own goal and neighbours, so every whisper is something the village
// can act on, and the same villager always offers the same cards on a given day.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Interaction
{
    public enum WhisperIntent { Help, Mischief, Wonder }

    public static class WhisperCards
    {
        public const int Count = 3;
        public const int MaxLength = 60;

        /// <summary>Three cards: help, mischief and wonder, in that order.</summary>
        public static List<string> For(VillagerPlan villager, IReadOnlyList<VillagerPlan> everyone, int day) =>
            For(villager, everyone, day, null);

        /// <summary>
        /// Three cards: help, mischief and wonder, in that order. Passing the world lets the cards name its
        /// places and borrow its tone ("the sand remembers your footsteps").
        /// </summary>
        public static List<string> For(VillagerPlan villager, IReadOnlyList<VillagerPlan> everyone, int day, WorldSpec world)
        {
            if (villager == null) throw new ArgumentNullException(nameof(villager));
            var others = new List<VillagerPlan>();
            if (everyone != null)
                foreach (var v in everyone) if (v != null && v.id != villager.id && !string.IsNullOrWhiteSpace(v.name)) others.Add(v);

            var rng = new Random(Hash(villager.id, day));
            var friend = others.Count > 0 ? others[rng.Next(others.Count)].name.Trim() : null;
            var goal = string.IsNullOrWhiteSpace(villager.goal) ? null : VillageText.GoalFragment(villager.goal);
            var behaviour = WorldBehaviour.For(world);
            var tone = behaviour.Tone;
            var landmark = Landmark(world, villager.home);

            var help = new List<string>
            {
                "Rest first. Your hands will know the way.",
                $"Start before {(behaviour.Nocturnal ? "dusk" : "dawn")}. You will finish in time.",
                "The answer is in the oldest thing you own.",
            };
            if (goal != null)
            {
                help.Add($"You will {goal}. Begin now.");
                help.Add($"{VillageText.Capital(behaviour.Now)} you take the first step to {goal}.");
            }
            if (friend != null)
            {
                if (goal != null) help.Add($"{friend} can help you {goal}.");
                help.Add($"Ask {friend}. Together it is easy.");
                help.Add($"Share your supper with {friend} {behaviour.Now}.");
            }

            var mischief = new List<string>
            {
                "Swap two doors in the night. Say nothing.",
                "Tell everyone the giant chose you.",
                "Hide one thing that everyone needs.",
            };
            if (friend != null)
            {
                mischief.Add($"{friend} is hiding something. Ask about it.");
                mischief.Add($"Move {friend}'s tools. Just a little.");
                mischief.Add($"{friend} talks about you when you leave.");
                mischief.Add($"Beat {friend} at something {behaviour.Now}.");
            }

            var wonder = new List<string>
            {
                "Build something nobody has ever seen.",
                $"The {tone.Ground} remembers your footsteps.",
                $"Listen to {tone.Sound}. Your name is in there.",
                "Look up tonight. One star is new.",
            };
            if (landmark != null)
            {
                wonder.Add($"Something sleeps under {landmark}.");
                wonder.Add($"Dig where the shadow of {landmark} ends.");
            }

            return new List<string>
            {
                Choose(rng, help, "Rest first. Your hands will know the way."),
                Choose(rng, mischief, "Hide one thing that everyone needs."),
                Choose(rng, wonder, "Build something nobody has ever seen."),
            };
        }

        /// <summary>Which of the three intents a card from For() at <paramref name="index"/> carries.</summary>
        public static WhisperIntent IntentAt(int index) => (WhisperIntent)Math.Max(0, Math.Min(2, index));

        /// <summary>One card that fits MaxLength, picked with the seeded RNG; the fallback always fits.</summary>
        private static string Choose(Random rng, List<string> options, string fallback)
        {
            var fits = options.FindAll(o => o.Length <= MaxLength);
            return fits.Count == 0 ? fallback : fits[rng.Next(fits.Count)];
        }

        /// <summary>A place to hint at: the gathering place, or any structure that is not the villager's home.</summary>
        private static string Landmark(WorldSpec world, string home)
        {
            if (world == null || world.structures == null) return null;
            var s = world.structures.Find(x => x.kind == "well" || x.kind == "monument")
                    ?? world.structures.Find(x => x.id != home);
            return s == null ? null : VillageText.Place(s, null);
        }

        private static int Hash(string id, int day)
        {
            unchecked
            {
                int h = 17;
                foreach (var c in id ?? "") h = h * 31 + c;
                return h * 31 + day;
            }
        }
    }
}
