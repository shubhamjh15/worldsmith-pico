// What a villager says back, out loud, the moment the giant's whisper lands: an answer to the words they heard,
// not a stock "I heard you". The line takes hold of the whisper by the part a listener would repeat: the neighbour
// it names ("Ilsa? What does Ilsa say about me?"), the place it names ("Something under the Ember Watch?"), or
// else its first few words turned round to the villager's side ("Tell everyone the giant chose me?"), then answers
// in the villager's own temper. Short enough for a speech slip (OfflineVillageBrain.MaxSay), and deterministic for
// the same words, villager and pick, so the demo says the same thing every take. Engine-free and tested.
using System;
using System.Collections.Generic;
using System.Text;

namespace Worldsmith.Core.Interaction
{
    public static class WhisperReply
    {
        /// <summary>Longest reply, the same as the offline village's spoken lines.</summary>
        public const int MaxLength = 60;
        /// <summary>A whisper's opening words are echoed whole up to this length; longer, they are cut to a few words.</summary>
        private const int EchoWhole = 40;
        private const int EchoWords = 5;

        /// <summary>
        /// The spoken reply of <paramref name="self"/> to the whispered <paramref name="words"/>. <paramref name="everyone"/>
        /// (the world's villagers) and <paramref name="world"/> let it find a neighbour or a place the words name; either
        /// may be null. <paramref name="pick"/> chooses between the temper's two ways of answering. Never null or empty.
        /// </summary>
        public static string For(string words, VillagerPlan self, IReadOnlyList<VillagerPlan> everyone, WorldSpec world, int pick)
        {
            var temper = VillageText.TemperOf(self?.personality);
            var w = (words ?? "").Trim().Trim('"').Trim();
            if (w.Length == 0) return Unheard(temper);
            var second = (pick & 1) == 1;

            var named = NamedNeighbour(w, self, everyone);
            if (named != null)
                return Fit(PersonHook(w, named), PersonCloser(temper, named, second), PersonCloser(temper, named, !second));

            var place = world != null ? VillagePlaces.Named(world, w) : null;
            if (place != null)
            {
                var p = VillageText.Place(place);
                return Fit(PlaceHook(w, p), PlaceCloser(temper, second), PlaceCloser(temper, !second));
            }

            var echo = Echo(w);
            if (echo.Length == 0) return Unheard(temper);
            return Fit(echo + "?", WordsCloser(temper, second), WordsCloser(temper, !second));
        }

        /// <summary>
        /// The whisper as the villager would repeat it: its first sentence, "you" and "your" turned to "I", "me" and
        /// "my", cut to a few words when it runs long, with no closing stop ("Rest first", "The giant chose me").
        /// </summary>
        public static string Echo(string words)
        {
            var w = (words ?? "").Trim().Trim('"').Trim();
            var end = w.IndexOfAny(new[] { '.', '!', '?', ';', '…' });
            var clause = (end >= 0 ? w.Substring(0, end) : w).Trim().TrimEnd(',', ':', ' ');
            clause = Flip(clause);
            if (clause.Length > EchoWhole)
            {
                var parts = clause.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var n = Math.Min(EchoWords, parts.Length);
                while (n > 1 && Array.IndexOf(Trailing, parts[n - 1].ToLowerInvariant().TrimEnd(',')) >= 0) n--;
                clause = string.Join(" ", parts, 0, n).TrimEnd(',');
            }
            return VillageText.Capital(clause);
        }

        // Words a cut echo should not end on ("I will forge a" reads broken; "I will forge" doesn't).
        private static readonly string[] Trailing =
        {
            "a", "an", "the", "to", "of", "for", "in", "on", "at", "by", "with", "and", "or", "but", "my", "your", "their",
            "is", "are", "was", "be", "that", "which", "so", "not", "it", "its", "into", "from", "loud", "enough",
        };

        // After these, "you" is the one acted on ("chose you", "about you"): it becomes "me", not "I".
        private static readonly string[] Takers =
        {
            "about", "to", "for", "with", "at", "behind", "beside", "chose", "prefers", "tell", "tells", "ask", "asks",
            "beat", "give", "gives", "show", "shows", "see", "sees", "hear", "hears", "watch", "watches", "waiting",
            "remembers", "knows", "help", "helps", "love", "loves", "like", "likes", "need", "needs", "from", "than",
        };

        /// <summary>Turns the giant's "you" round to the villager's own "I", "me" and "my".</summary>
        public static string Flip(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            var parts = text.Split(' ');
            var sb = new StringBuilder(text.Length + 8);
            var previous = "";
            string previousSwap = null;
            for (var i = 0; i < parts.Length; i++)
            {
                var token = parts[i];
                var start = 0;
                while (start < token.Length && !char.IsLetter(token[start])) start++;
                var stop = token.Length;
                while (stop > start && !char.IsLetter(token[stop - 1]) && token[stop - 1] != '\'') stop--;
                var core = token.Substring(start, stop - start);
                var lower = core.ToLowerInvariant().Replace('’', '\'');
                string swap = null;
                switch (lower)
                {
                    case "you": swap = Array.IndexOf(Takers, previous) >= 0 ? "me" : "I"; break;
                    case "your": swap = "my"; break;
                    case "yours": swap = "mine"; break;
                    case "yourself": swap = "myself"; break;
                    case "you're": swap = "I'm"; break;
                    case "you'll": swap = "I'll"; break;
                    case "you've": swap = "I've"; break;
                    case "you'd": swap = "I'd"; break;
                    case "are": if (previousSwap == "I") swap = "am"; break;
                }
                if (swap != null)
                {
                    if (core.Length > 0 && char.IsUpper(core[0])) swap = VillageText.Capital(swap);
                    token = token.Substring(0, start) + swap + token.Substring(stop);
                }
                if (i > 0) sb.Append(' ');
                sb.Append(token);
                previous = lower;
                previousSwap = swap;
            }
            return sb.ToString();
        }

        // ---------- What the reply takes hold of ----------

        /// <summary>Another villager named in the words (a whole name, "Ilsa" or "Ilsa's"), or null.</summary>
        private static string NamedNeighbour(string words, VillagerPlan self, IReadOnlyList<VillagerPlan> everyone)
        {
            if (everyone == null) return null;
            foreach (var o in everyone)
            {
                if (o == null || string.IsNullOrWhiteSpace(o.name)) continue;
                if (self != null && o.id == self.id) continue;
                var name = o.name.Trim();
                var at = words.IndexOf(name, StringComparison.Ordinal);
                while (at >= 0)
                {
                    var end = at + name.Length;
                    var before = at == 0 || !char.IsLetter(words[at - 1]);
                    var after = end >= words.Length || !char.IsLetter(words[end]);
                    if (before && after) return name;
                    at = words.IndexOf(name, end, StringComparison.Ordinal);
                }
            }
            return null;
        }

        private static bool Has(string lower, params string[] any)
        {
            foreach (var a in any) if (lower.Contains(a)) return true;
            return false;
        }

        /// <summary>The question a whisper about a neighbour puts in the villager's head.</summary>
        private static string PersonHook(string words, string n)
        {
            var lower = words.ToLowerInvariant();
            if (Has(lower, "hiding", "secret")) return $"{n}? What is {n} hiding?";
            if (Has(lower, "talks about", "behind", "laugh")) return $"{n}? What does {n} say about me?";
            if (Has(lower, "tools", "move ")) return $"Move {n}'s tools?";
            if (Has(lower, "beat ", "challenge")) return $"Beat {n}?";
            if (Has(lower, "prefers", "chose")) return $"Me, over {n}?";
            if (Has(lower, "mistakes")) return $"Count {n}'s mistakes?";
            if (Has(lower, "supper")) return $"Supper with {n}?";
            if (Has(lower, "help", "ask", "together")) return $"Ask {n}?";
            return $"{n}?";
        }

        /// <summary>The question a whisper about a place puts in the villager's head.</summary>
        private static string PlaceHook(string words, string p)
        {
            var lower = words.ToLowerInvariant();
            var cap = VillageText.Capital(p);
            if (Has(lower, "sleeps under", "under ")) return $"Something under {p}?";
            if (Has(lower, "dig")) return $"Dig by {p}?";
            if (Has(lower, "knows your name")) return $"{cap} knows my name?";
            if (Has(lower, "waiting")) return $"{cap} is waiting for me?";
            if (Has(lower, "climb")) return $"Climb {p}?";
            if (Has(lower, "touch")) return $"Touch {p}?";
            if (Has(lower, "sit alone")) return $"Alone, in {p}?";
            if (Has(lower, "lean over")) return $"Lean over {p}?";
            if (Has(lower, "stand on")) return $"Stand on {p}?";
            return $"{cap}?";
        }

        // ---------- How each temper answers ----------

        private static string PersonCloser(Temper t, string n, bool second)
        {
            switch (t)
            {
                case Temper.Bold: return second ? $"Here I come, {n}!" : "Ha! Leave it to me.";
                case Temper.Gentle: return second ? $"I'll ask {n}, gently." : "Oh dear.";
                case Temper.Wry: return second ? $"Typical {n}." : "Of course.";
                case Temper.Dreamy: return second ? $"The sky knows {n} too?" : "The sky told me so.";
                default: return second ? $"I'll ask {n} myself." : "We'll see.";
            }
        }

        private static string PlaceCloser(Temper t, bool second)
        {
            switch (t)
            {
                case Temper.Bold: return second ? "I'm already going!" : "Race you there!";
                case Temper.Gentle: return second ? "I'll go quietly." : "If you say so...";
                case Temper.Wry: return second ? "In these shoes?" : "Sure. Why not.";
                case Temper.Dreamy: return second ? "I dreamed of that." : "I knew it!";
                default: return second ? "Then I'll go." : "I'll go at once.";
            }
        }

        private static string WordsCloser(Temper t, bool second)
        {
            switch (t)
            {
                case Temper.Bold: return second ? "Right away!" : "Ha! Watch me.";
                case Temper.Gentle: return second ? "I'll try. I will." : "Oh... all right.";
                case Temper.Wry: return second ? "The sky has opinions." : "Says a cloud.";
                case Temper.Dreamy: return second ? "I knew it." : "The sky told me so.";
                default: return second ? "Then I will." : "Very well, giant.";
            }
        }

        /// <summary>When there are no words to answer (a whisper too faint to quote).</summary>
        private static string Unheard(Temper t)
        {
            switch (t)
            {
                case Temper.Bold: return "Say it again, giant! Louder!";
                case Temper.Gentle: return "Was that... for me?";
                case Temper.Wry: return "Speak up, sky. I'm busy.";
                case Temper.Dreamy: return "The sky spoke to me!";
                default: return "I heard you, giant.";
            }
        }

        /// <summary>
        /// The hook and a closer, the first that fits <see cref="MaxLength"/>: the chosen closer, the other one, or the
        /// hook alone (cut if it must be).
        /// </summary>
        private static string Fit(string hook, string closer, string other)
        {
            var a = hook + " " + closer;
            if (a.Length <= MaxLength) return a;
            var b = hook + " " + other;
            if (b.Length <= MaxLength) return b;
            return hook.Length <= MaxLength ? hook : VillageText.Clip(hook, MaxLength);
        }
    }
}
