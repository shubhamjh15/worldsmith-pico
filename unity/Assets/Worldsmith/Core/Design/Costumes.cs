// Every villager is the same paper cut-out, so a role gets a silhouette of its own from a hat, an apron or a
// tool, readable at arm's length before any words are. The role is free text from the world (a model may
// write "echo trader" or "keeper of chimes"), so it is matched by keywords; a role nothing matches still
// gets a steady silhouette of its own from a hash of its words, never a random one.
using System;

namespace Worldsmith.Core.Design
{
    public enum Costume
    {
        /// <summary>A sou'wester and a fishing rod.</summary>
        Fisher,
        /// <summary>A dark apron and a hammer.</summary>
        Smith,
        /// <summary>A wide straw hat and a basket on the arm.</summary>
        Farmer,
        /// <summary>A peaked cap and a spyglass.</summary>
        Lookout,
        /// <summary>A lantern held up on a pole.</summary>
        Lantern,
        /// <summary>A tall pointed hat.</summary>
        StarHat,
        /// <summary>A pack on the back with a bundle on top.</summary>
        Trader,
        /// <summary>Round goggles over the eyes.</summary>
        Goggles,
        /// <summary>A hand bell.</summary>
        Bell,
        /// <summary>A tall puffed cook's hat.</summary>
        Baker,
        /// <summary>A shepherd's crook.</summary>
        Crook,
        /// <summary>A plank on the shoulder and a flat cap.</summary>
        Builder,
        /// <summary>A satchel on a strap across the body.</summary>
        Satchel,
        /// <summary>A long scarf blowing out to one side.</summary>
        Scarf,
    }

    public static class Costumes
    {
        // Checked in order: the first keyword found in the role wins, so specific words come first.
        private static readonly (string word, Costume costume)[] Keywords =
        {
            ("fish", Costume.Fisher), ("sailor", Costume.Fisher), ("boat", Costume.Fisher), ("diver", Costume.Fisher),
            ("smith", Costume.Smith), ("forge", Costume.Smith), ("tinker", Costume.Smith), ("potter", Costume.Smith), ("kiln", Costume.Smith),
            ("lantern", Costume.Lantern), ("lamp", Costume.Lantern), ("candle", Costume.Lantern), ("light", Costume.Lantern),
            ("star", Costume.StarHat), ("astronom", Costume.StarHat), ("priest", Costume.StarHat), ("mystic", Costume.StarHat),
            ("wizard", Costume.StarHat), ("seer", Costume.StarHat), ("oracle", Costume.StarHat),
            ("lookout", Costume.Lookout), ("watch", Costume.Lookout), ("guard", Costume.Lookout), ("scout", Costume.Lookout), ("captain", Costume.Lookout),
            ("lens", Costume.Goggles), ("glass", Costume.Goggles), ("inventor", Costume.Goggles), ("alchem", Costume.Goggles), ("scholar", Costume.Goggles),
            ("chime", Costume.Bell), ("bell", Costume.Bell), ("music", Costume.Bell), ("singer", Costume.Bell), ("bard", Costume.Bell), ("crier", Costume.Bell),
            ("trader", Costume.Trader), ("merchant", Costume.Trader), ("peddler", Costume.Trader), ("courier", Costume.Trader), ("porter", Costume.Trader),
            ("bake", Costume.Baker), ("cook", Costume.Baker), ("chef", Costume.Baker), ("brew", Costume.Baker),
            ("farm", Costume.Farmer), ("grove", Costume.Farmer), ("garden", Costume.Farmer), ("harvest", Costume.Farmer), ("fig", Costume.Farmer), ("orchard", Costume.Farmer),
            ("shepherd", Costume.Crook), ("herd", Costume.Crook), ("goat", Costume.Crook), ("keeper", Costume.Crook),
            ("build", Costume.Builder), ("carpent", Costume.Builder), ("mason", Costume.Builder), ("wood", Costume.Builder), ("roof", Costume.Builder),
            ("heal", Costume.Satchel), ("herb", Costume.Satchel), ("doctor", Costume.Satchel), ("messenger", Costume.Satchel), ("map", Costume.Satchel),
        };

        // For roles no keyword knows: the silhouettes that say least about a trade.
        private static readonly Costume[] Fallback = { Costume.Scarf, Costume.Satchel, Costume.Trader, Costume.Builder, Costume.Lookout };

        /// <summary>The silhouette for a role. Null, empty and unknown roles still get a steady one.</summary>
        public static Costume For(string role)
        {
            var r = (role ?? "").Trim().ToLowerInvariant();
            for (var i = 0; i < Keywords.Length; i++)
                if (r.IndexOf(Keywords[i].word, StringComparison.Ordinal) >= 0) return Keywords[i].costume;
            return Fallback[StableHash(r) % Fallback.Length];
        }

        /// <summary>A small hash that is the same on every run and platform (string.GetHashCode is not).</summary>
        private static int StableHash(string s)
        {
            unchecked
            {
                var h = 2166136261u;
                for (var i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; }
                return (int)(h & 0x7FFFFFFF);
            }
        }
    }
}
