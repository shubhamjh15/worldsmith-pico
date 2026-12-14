// Small text helpers shared by the offline brain, whisper cards and villager memory, so every line the
// village writes treats goals, names and places the same way ("forge a bell", not "Forge a bell" mid-sentence).
using System;
using System.Collections.Generic;

namespace Worldsmith.Core
{
    /// <summary>The broad way a villager carries themselves, read from their personality text.</summary>
    public enum Temper { Steady, Bold, Gentle, Wry, Dreamy }

    public static class VillageText
    {
        private static readonly string[] BoldWords = { "loud", "boom", "bright", "impatient", "fast", "restless", "can't sit still", "brash", "bold", "fierce", "charm", "laugh", "generous", "shout" };
        private static readonly string[] GentleWords = { "quiet", "shy", "soft", "careful", "gentle", "kind", "whisper", "says little", "timid", "trail off" };
        private static readonly string[] WryWords = { "dry", "joke", "wry", "humour", "humor", "sarcas", "vain", "tease", "grumbl" };
        private static readonly string[] DreamyWords = { "dream", "question", "wonder", "curious", "star", "superstit", "moods", "honest" };
        private static readonly string[] SteadyWords = { "solemn", "stubborn", "precise", "patient", "slow", "measures", "steady", "counts" };

        public static Temper TemperOf(string personality)
        {
            if (string.IsNullOrWhiteSpace(personality)) return Temper.Steady;
            var p = personality.ToLowerInvariant();
            var best = Temper.Steady;
            var bestScore = Score(p, SteadyWords);
            Consider(Temper.Bold, Score(p, BoldWords), ref best, ref bestScore);
            Consider(Temper.Gentle, Score(p, GentleWords), ref best, ref bestScore);
            Consider(Temper.Wry, Score(p, WryWords), ref best, ref bestScore);
            Consider(Temper.Dreamy, Score(p, DreamyWords), ref best, ref bestScore);
            return best;
        }

        /// <summary>"Forge a bell." becomes "forge a bell", ready to sit inside a sentence.</summary>
        public static string GoalFragment(string goal, string fallback = "keep the village going")
        {
            var g = Clean(goal);
            if (g.Length == 0) return fallback;
            // Lower the first letter of an ordinary first word, but leave "I", acronyms and names alone.
            var firstSpace = g.IndexOf(' ');
            var first = firstSpace < 0 ? g : g.Substring(0, firstSpace);
            var looksLikeName = first.Length > 1 && char.IsUpper(first[1]);
            if (first != "I" && !looksLikeName && char.IsUpper(g[0])) g = char.ToLowerInvariant(g[0]) + g.Substring(1);
            return g;
        }

        /// <summary>The goal as a sentence of its own: "Forge a bell."</summary>
        public static string GoalSentence(string goal, string fallback = "Keep the village going.")
        {
            var g = Clean(goal);
            if (g.Length == 0) return fallback;
            return char.ToUpperInvariant(g[0]) + g.Substring(1) + ".";
        }

        private static readonly string[] NoArticleEndings = { "square", "street", "lane", "road", "hill", "island", "isle", "cove", "bay", "row" };

        /// <summary>
        /// A structure's name for the middle of a sentence, with "the" where English wants one:
        /// "The Star Stone" and "Long Pier" become "the Star Stone" and "the Long Pier"; "Caravan Square" and
        /// "Net-Mender's House" stay as they are.
        /// </summary>
        public static string Place(StructurePlan s, string fallback = "the square")
        {
            var name = s == null ? null : Clean(s.name);
            if (string.IsNullOrEmpty(name)) return fallback;
            if (name.StartsWith("The ", StringComparison.Ordinal)) return "the " + name.Substring(4);
            if (name.StartsWith("the ", StringComparison.Ordinal) || name.IndexOf("'s ", StringComparison.Ordinal) >= 0) return name;
            var lastSpace = name.LastIndexOf(' ');
            var last = (lastSpace < 0 ? name : name.Substring(lastSpace + 1)).ToLowerInvariant();
            if (lastSpace > 0 && Array.IndexOf(NoArticleEndings, last) >= 0) return name;
            return "the " + name;
        }

        /// <summary>Upper-cases the first letter, for a place or phrase that opens a sentence.</summary>
        public static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        public static string Pick(Random rng, IList<string> options) => options[rng.Next(options.Count)];

        /// <summary>Trims whitespace and trailing full stops.</summary>
        public static string Clean(string s) => (s ?? "").Trim().TrimEnd('.', ' ', '!');

        /// <summary>Cuts to <paramref name="max"/> characters on a word boundary, with an ellipsis.</summary>
        public static string Clip(string s, int max)
        {
            if (s == null || s.Length <= max) return s;
            var cut = s.LastIndexOf(' ', Math.Max(0, max - 1));
            if (cut < max / 2) cut = max - 1;
            return s.Substring(0, cut).TrimEnd(',', ';', ' ') + "…";
        }

        private static int Score(string text, string[] words)
        {
            var n = 0;
            foreach (var w in words) if (text.IndexOf(w, StringComparison.Ordinal) >= 0) n++;
            return n;
        }

        private static void Consider(Temper t, int score, ref Temper best, ref int bestScore)
        {
            if (score > bestScore) { best = t; bestScore = score; }
        }
    }
}
