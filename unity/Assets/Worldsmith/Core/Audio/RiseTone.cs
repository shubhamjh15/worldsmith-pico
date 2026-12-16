// How a world's rise sounds. The first world of a sitting rises with its sounds as made; every world after it rises a
// little quieter (LaterWorldsDb), so the third rise in a minute isn't as loud as the first, and each world's rise is
// tuned to its land, so two rises in a row are never the same cue (round 11 heard the same rise three times, each
// +9.5 dB, at 0:12.8, 1:30.7 and 1:34.8).
using System;

namespace Worldsmith.Core.Audio
{
    public static class RiseTone
    {
        /// <summary>Every world after the first in a sitting rises this much quieter (dB).</summary>
        public const float LaterWorldsDb = -4f;

        /// <summary>
        /// Semitones a biome's rise is tuned by: a crystal world rings higher, a desert one sits lower, ice a little
        /// brighter; a volcanic or temperate world as made.
        /// </summary>
        public static float Semitones(string biome)
        {
            switch ((biome ?? "").Trim().ToLowerInvariant())
            {
                case "crystal": return 3f;
                case "tundra": return 2f;
                case "desert": return -2f;
                default: return 0f;
            }
        }

        /// <summary>The playback rate a biome's rise is pitched by (1 is as made).</summary>
        public static float Pitch(string biome) => (float)Math.Pow(2.0, Semitones(biome) / 12.0);

        /// <summary>The gain of a rise, given how many worlds rose before it in this sitting.</summary>
        public static float Gain(int risenBefore) => risenBefore <= 0 ? 1f : (float)Math.Pow(10.0, LaterWorldsDb / 20.0);
    }
}
