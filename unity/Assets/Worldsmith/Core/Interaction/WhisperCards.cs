// Without a keyboard in the headset, a whisper is picked from three cards that float over the villager.
// Each card is a giant's whisper in the second person, short enough to read at a glance (at most
// MaxLength characters), and the three always offer three different intents: help (nudge them toward
// their goal), mischief (stir things up with a neighbour) and wonder (send them to see something strange).
// Cards are built from that villager's own goal, temper, tools and neighbours and the island's landmark,
// so every whisper is something the village can act on (VillageSimulation turns the picked card into an
// Agenda). The same villager always offers the same cards on a given day, and no two villagers offer the
// same card on the same day.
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
        /// places and borrow its tone ("the sand remembers your footsteps"). Cards already offered by villagers
        /// listed before this one in <paramref name="everyone"/> are not offered again the same day.
        /// </summary>
        public static List<string> For(VillagerPlan villager, IReadOnlyList<VillagerPlan> everyone, int day, WorldSpec world)
        {
            if (villager == null) throw new ArgumentNullException(nameof(villager));
            var used = new HashSet<string>();
            if (everyone != null)
            {
                foreach (var other in everyone)
                {
                    if (other == null || string.IsNullOrWhiteSpace(other.id)) continue;
                    if (other.id == villager.id) break;
                    Build(other, everyone, day, world, used);
                }
            }
            return Build(villager, everyone, day, world, used);
        }

        /// <summary>Which of the three intents a card from For() at <paramref name="index"/> carries.</summary>
        public static WhisperIntent IntentAt(int index) => (WhisperIntent)Math.Max(0, Math.Min(2, index));

        /// <summary>
        /// The intent of a whisper: the intent of the card it matches (offered today or the day either side,
        /// since a card may be picked just after midnight), or a guess from its words.
        /// </summary>
        public static WhisperIntent IntentOf(VillagerPlan villager, IReadOnlyList<VillagerPlan> everyone, int day, WorldSpec world, string text)
        {
            var words = (text ?? "").Trim().Trim('"').Trim();
            if (villager != null)
            {
                foreach (var d in new[] { day, day - 1, day + 1 })
                {
                    if (d < 0) continue;
                    var cards = For(villager, everyone, d, world);
                    for (var i = 0; i < cards.Count; i++)
                        if (string.Equals(cards[i], words, StringComparison.OrdinalIgnoreCase)) return IntentAt(i);
                }
            }
            return Guess(words);
        }

        private static readonly string[] MischiefWords =
        {
            "hiding", "hide", "secret", "move ", "swap", "steal", "trick", "prank", "tease", "beat ", "challenge",
            "chose you", "prefers you", "talks about", "behind your back", "mistakes", "jealous", "dreamed of their",
        };
        private static readonly string[] WonderWords =
        {
            "climb", "look up", "look out", "look across", "listen", "sleeps", "dig", "star", "remembers", "glow",
            "under ", "nobody has ever", "knows your name", "touch", "lean over", "sit alone", "strange",
        };

        /// <summary>A whisper typed in free words: mischief, wonder or (by default) help.</summary>
        public static WhisperIntent Guess(string text)
        {
            var lower = (text ?? "").ToLowerInvariant();
            foreach (var w in MischiefWords) if (lower.Contains(w)) return WhisperIntent.Mischief;
            foreach (var w in WonderWords) if (lower.Contains(w)) return WhisperIntent.Wonder;
            return WhisperIntent.Help;
        }

        private static List<string> Build(VillagerPlan villager, IReadOnlyList<VillagerPlan> everyone, int day, WorldSpec world, HashSet<string> used)
        {
            var others = new List<VillagerPlan>();
            if (everyone != null)
                foreach (var v in everyone) if (v != null && v.id != villager.id && !string.IsNullOrWhiteSpace(v.name)) others.Add(v);

            var rng = new Random(Hash(villager.id, day));
            var friend = others.Count > 0 ? others[rng.Next(others.Count)].name.Trim() : null;
            var goal = string.IsNullOrWhiteSpace(villager.goal) ? null : VillageText.GoalFragment(villager.goal);
            var behaviour = WorldBehaviour.For(world);
            var tone = behaviour.Tone;
            var now = behaviour.Now;
            var temper = VillageText.TemperOf(villager.personality);
            var workplace = world != null ? world.FindStructure(VillagePlaces.GoalPlace(world, villager)) : null;
            var landmarkPlan = world != null ? world.FindStructure(VillagePlaces.Landmark(world)) : null;
            if (landmarkPlan != null && landmarkPlan.id == villager.home) landmarkPlan = world.structures.Find(s => s.id != villager.home && s.kind != "house");
            var landmark = landmarkPlan != null ? VillageText.Place(landmarkPlan, null) : null;
            var hour = behaviour.Nocturnal ? "at midnight" : "at dusk";

            var help = new List<string>
            {
                "Rest first. Your hands will know the way.",
                $"Start before {(behaviour.Nocturnal ? "dusk" : "dawn")}. You will finish in time.",
                "The answer is in the oldest thing you own.",
                $"Use {VillagePlaces.Prop(villager)}, not your doubts.",
            };
            switch (temper)
            {
                case Temper.Bold: help.Add($"Slow down {now}. The best part needs patience."); break;
                case Temper.Gentle: help.Add("Ask out loud for what you need. Someone will hear."); break;
                case Temper.Wry: help.Add("Stop joking about it and finish it."); break;
                case Temper.Dreamy: help.Add("Stop wondering how. Start with the first piece."); break;
                default: help.Add($"Skip the careful part {now}. Trust your hands."); break;
            }
            if (goal != null)
            {
                help.Add($"You will {goal}. Begin now.");
                help.Add($"{VillageText.Capital(now)} you take the first step to {goal}.");
            }
            if (workplace != null && workplace.id != villager.home)
                help.Add($"{VillageText.Capital(VillageText.Place(workplace))} is waiting for you. Go now.");
            if (friend != null)
            {
                if (goal != null) help.Add($"{friend} can help you {goal}.");
                help.Add($"Ask {friend}. Together it is easy.");
                help.Add($"Share your supper with {friend} {now}.");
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
                mischief.Add($"Beat {friend} at something {now}.");
                switch (temper)
                {
                    case Temper.Bold: mischief.Add($"Challenge {friend} in front of everyone."); break;
                    case Temper.Gentle: mischief.Add($"Ask {friend} the question you never ask. It is a secret."); break;
                    case Temper.Wry: mischief.Add($"Tell {friend} the giant prefers you."); break;
                    case Temper.Dreamy: mischief.Add($"Tell {friend} you dreamed of their secret."); break;
                    default: mischief.Add($"Count {friend}'s mistakes. Out loud."); break;
                }
            }

            var wonder = new List<string>
            {
                "Build something nobody has ever seen.",
                $"The {tone.Ground} remembers your footsteps.",
                $"Listen to {tone.Sound}. Your name is in there.",
                $"Look up {now}. One star is new.",
            };
            if (landmark != null)
            {
                wonder.Add($"{Approach(landmarkPlan)} {landmark} {hour}. Look {tone.Far}.");
                wonder.Add($"Something sleeps under {landmark}.");
                wonder.Add($"Dig where the shadow of {landmark} ends.");
                if (temper == Temper.Dreamy || temper == Temper.Gentle) wonder.Add($"{VillageText.Capital(landmark)} knows your name. Go and ask it.");
            }

            return new List<string>
            {
                Choose(rng, help, used, "Rest first. Your hands will know the way.", "Work slowly. It will come out right."),
                Choose(rng, mischief, used, "Hide one thing that everyone needs.", "Say something surprising at supper."),
                Choose(rng, wonder, used, "Build something nobody has ever seen.", "Look up. Something up there is new."),
            };
        }

        /// <summary>How the whisper sends them to a landmark: "Climb the Ember Watch", "Touch the Star Stone".</summary>
        private static string Approach(StructurePlan s)
        {
            switch (s?.kind)
            {
                case "tower": return "Climb";
                case "monument": return "Touch";
                case "temple": return "Sit alone in";
                case "well": return "Lean over";
                case "bridge": return "Stand on";
                default: return "Go alone to";
            }
        }

        /// <summary>One card that fits MaxLength and nobody else has today, picked with the seeded RNG.</summary>
        private static string Choose(Random rng, List<string> options, HashSet<string> used, params string[] fallbacks)
        {
            var fits = options.FindAll(o => o.Length <= MaxLength && !used.Contains(o));
            string pick;
            if (fits.Count > 0) pick = fits[rng.Next(fits.Count)];
            else
            {
                pick = fallbacks[0];
                foreach (var f in fallbacks) if (!used.Contains(f)) { pick = f; break; }
            }
            used.Add(pick);
            return pick;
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
