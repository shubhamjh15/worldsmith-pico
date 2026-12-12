// Without a keyboard in the headset, a whisper is picked from three cards that float over the villager.
// The cards are built from that villager's own goal and neighbours, so every whisper is something the
// AI can act on in an interesting way, and the same villager always offers the same cards on a given day.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Interaction
{
    public static class WhisperCards
    {
        public const int Count = 3;

        public static List<string> For(VillagerPlan villager, IReadOnlyList<VillagerPlan> everyone, int day)
        {
            if (villager == null) throw new ArgumentNullException(nameof(villager));
            var others = new List<VillagerPlan>();
            if (everyone != null)
                foreach (var v in everyone) if (v != null && v.id != villager.id) others.Add(v);

            var rng = new Random(Hash(villager.id, day));
            var friend = others.Count > 0 ? others[rng.Next(others.Count)].name : "a stranger";
            var goal = string.IsNullOrWhiteSpace(villager.goal) ? "what you want most" : Lower(villager.goal.Trim().TrimEnd('.'));

            var pool = new List<string>
            {
                $"You can {goal} today if {friend} helps you.",
                $"{friend} has been hiding something from you.",
                "A storm is coming. Get everyone ready.",
                "Throw a feast tonight. Everyone deserves it.",
                "There is something buried under the well.",
                $"Forgive {friend}.",
                "Build something nobody has seen before.",
            };
            // Fisher-Yates with the seeded RNG, then take the first three. The goal card always stays.
            var cards = new List<string> { pool[0] };
            pool.RemoveAt(0);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                var t = pool[i]; pool[i] = pool[j]; pool[j] = t;
            }
            for (int i = 0; cards.Count < Count && i < pool.Count; i++) cards.Add(pool[i]);
            return cards;
        }

        private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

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
