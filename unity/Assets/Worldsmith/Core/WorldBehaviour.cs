// How a particular world lives, read from its own words, so the villagers never contradict the world
// they were written into: a town "that only wakes at night" sleeps by day, a festival where "nobody speaks
// until dawn" is kept in silence. Explicit JSON fields (WorldSpec.nocturnal, WorldEvent.silent) win; otherwise
// simple keyword rules over the world's text decide, so live AI worlds get the same treatment.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core
{
    public enum DayPhase { Asleep, Working, Social }

    /// <summary>A few words of the world's own texture, used to colour villager lines.</summary>
    public sealed class WorldTone
    {
        public string Ground;   // what is underfoot: "sand", "ash"
        public string Sound;    // what you hear when you stop: "the wind over the dunes"
        public string Dusk;     // how the light leaves, as a thing to watch: "the violet light on the dunes"
        public string Dark;     // what the dark is like: "the stars are thick over the dunes"
        public string Far;      // where you look from somewhere high: "across the dunes"
        public string Air;      // what the air is like when you stop: "the air tastes of sulphur and salt"

        public static WorldTone For(string biome)
        {
            switch ((biome ?? "").Trim().ToLowerInvariant())
            {
                case "desert": return new WorldTone { Ground = "sand", Sound = "the wind over the dunes", Dusk = "the violet light on the dunes", Dark = "the stars are thick over the dunes", Far = "across the dunes", Air = "the air smells of hot stone and dates" };
                case "volcanic": return new WorldTone { Ground = "ash", Sound = "the mountain grumbling", Dusk = "the red glow on the mountain", Dark = "the mountain is the only light", Far = "out to sea", Air = "the air tastes of salt and struck matches" };
                case "tundra": return new WorldTone { Ground = "snow", Sound = "the ice creaking", Dusk = "the snow turning blue", Dark = "the cold makes the stars ring", Far = "across the ice", Air = "the air bites the inside of your nose" };
                case "jungle": return new WorldTone { Ground = "moss", Sound = "the frogs starting up", Dusk = "the birds settling in the canopy", Dark = "the fireflies are out", Far = "over the canopy", Air = "the air is thick enough to drink" };
                case "archipelago": return new WorldTone { Ground = "shingle", Sound = "the gulls arguing", Dusk = "the silver on the tide", Dark = "the sea is breathing slowly", Far = "out past the reef", Air = "the air is all salt and gull" };
                case "crystal": return new WorldTone { Ground = "glass", Sound = "the chimes", Dusk = "the crystals humming as the light goes", Dark = "every shard holds a little starlight", Far = "into the glass", Air = "the air rings faintly, like a struck glass" };
                default: return new WorldTone { Ground = "grass", Sound = "the bees", Dusk = "the gold on the meadow", Dark = "the crickets have the night", Far = "over the hills", Air = "the air smells of cut grass" };
            }
        }
    }

    public sealed class WorldBehaviour
    {
        /// <summary>Lives by night: asleep through the day, awake from dusk to dawn.</summary>
        public bool Nocturnal { get; private set; }
        public WorldTone Tone { get; private set; }

        /// <summary>The hour a new simulation starts at: morning for day towns, sundown for night towns.</summary>
        public float StartHour => Nocturnal ? 18f : 8f;

        /// <summary>"day" or "night": the stretch the village is awake for.</summary>
        public string Waking => Nocturnal ? "night" : "day";
        /// <summary>"today" or "tonight".</summary>
        public string Now => Nocturnal ? "tonight" : "today";
        /// <summary>"tomorrow" or "tomorrow night".</summary>
        public string Next => Nocturnal ? "tomorrow night" : "tomorrow";
        /// <summary>"yesterday" or "last night".</summary>
        public string Prev => Nocturnal ? "last night" : "yesterday";

        private static readonly string[] NocturnalPhrases =
        {
            "nocturnal", "wakes at night", "wake at night", "awake at night", "awake all night", "comes alive at night",
            "come alive at night", "lives by night", "live by night", "sleeps by day", "sleep by day", "sleeps through the day",
            "sleep through the day", "sleeps all day", "sleep all day", "only at night", "wakes at dusk", "wakes at sundown",
        };
        private static readonly string[] DarkWords = { "night", "sundown", "sunset", "dusk", "nightfall", "moonrise", "after dark" };
        private static readonly string[] WakingWords = { "wake", "opens its eyes", "open their eyes", "comes alive", "come alive", "stirs" };
        private static readonly string[] SilentPhrases =
        {
            "nobody speaks", "no one speaks", "no-one speaks", "nobody talks", "no one talks", "nobody says a word",
            "in silence", "silent", "silence", "without a word", "not a word", "without speaking", "speak no", "hushed",
        };

        public static WorldBehaviour For(WorldSpec world)
        {
            var b = new WorldBehaviour { Tone = WorldTone.For(world?.biome) };
            if (world == null) return b;
            b.Nocturnal = world.nocturnal || ReadsNocturnal(world.title) || ReadsNocturnal(world.seed) || ReadsNocturnal(world.openingLine);
            return b;
        }

        /// <summary>True when nobody should speak aloud while <paramref name="ev"/> runs.</summary>
        public static bool IsSilent(WorldEvent ev)
        {
            if (ev == null) return false;
            if (ev.silent) return true;
            return ContainsAny((ev.description ?? "").ToLowerInvariant(), SilentPhrases);
        }

        public DayPhase PhaseAt(float hour)
        {
            hour = ((hour % 24f) + 24f) % 24f;
            if (Nocturnal)
            {
                if (hour >= 6f && hour < 17f) return DayPhase.Asleep;
                if (hour >= 17f && hour < 20f) return DayPhase.Social;   // waking at dusk
                if (hour >= 4f && hour < 6f) return DayPhase.Social;     // winding down before dawn
                return DayPhase.Working;
            }
            if (hour < 6f || hour >= 21f) return DayPhase.Asleep;
            if (hour >= 18f) return DayPhase.Social;
            return DayPhase.Working;
        }

        /// <summary>True for phrases like "only wakes at night", or a sentence pairing night with waking.</summary>
        public static bool ReadsNocturnal(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var lower = text.ToLowerInvariant();
            if (ContainsAny(lower, NocturnalPhrases)) return true;
            foreach (var sentence in lower.Split(new[] { '.', '!', '?', ';' }, StringSplitOptions.RemoveEmptyEntries))
                if (ContainsAny(sentence, DarkWords) && ContainsAny(sentence, WakingWords)) return true;
            return false;
        }

        private static bool ContainsAny(string text, IEnumerable<string> words)
        {
            foreach (var w in words) if (text.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }
}
