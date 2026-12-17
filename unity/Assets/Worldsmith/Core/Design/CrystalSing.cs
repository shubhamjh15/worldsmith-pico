// The Glass Reef's crystal spires sing: each spire's own light swells and ebbs, softly, every Period seconds, a little
// later the further it stands from the middle one. Round 12's film (V6, 1:31.0) measured that song at about 4% of the
// crystals' brightness over the landmark push-in, which no one can see: so the reef can also be made to sing out, once,
// a swell that brings every spire up toward SwellMost over SwellRise seconds, running out from the middle spire, holds
// a moment, and gives the light back to the slow song. Round 13 (V6, 1:31.0) saw that swell rise and hold through the
// 1.1 s push in, so it read as "lit up" more than "sang": it now peaks at about 0.3 s and is back down by about 1 s, like
// a struck glass. Engine-free and tested.
using System;

namespace Worldsmith.Core.Design
{
    public static class CrystalSing
    {
        /// <summary>The slow song: seconds per swell, and each spire's own light at its least and its most.</summary>
        public const float Period = 3.2f, Least = 0.06f, Most = 0.3f;

        /// <summary>A sung-out swell's light at its height: well over the slow song's most, so a camera sees it.</summary>
        public const float SwellMost = 0.8f;

        /// <summary>Seconds a swell takes to come up, to hold at its height, and to give the light back to the slow song.</summary>
        public const float SwellRise = 0.3f, SwellHold = 0.1f, SwellFall = 0.6f;

        /// <summary>Seconds a swell reaches the outermost spire after the middle one (each spire's share of the bed's radius).</summary>
        public const float SwellSpread = 0.1f;

        /// <summary>How long a swell lasts at a spire, from its start there to the slow song alone again.</summary>
        public const float SwellSeconds = SwellRise + SwellHold + SwellFall;

        /// <summary>
        /// The slow song's light at <paramref name="time"/> seconds for a spire <paramref name="phase"/> radians behind
        /// the middle one: eased toward its peak (the wave cubed), so each spire holds dim most of the time and brightens
        /// briefly, like a struck glass.
        /// </summary>
        public static float Song(float time, float phase)
        {
            var wave = 0.5f + 0.5f * (float)Math.Sin(time / Period * Math.PI * 2.0 - phase);
            return Least + (Most - Least) * wave * wave * wave;
        }

        /// <summary>
        /// How far a swell has brought a spire up, 0 to 1, <paramref name="age"/> seconds after it was sung out from the
        /// middle, for a spire standing <paramref name="out01"/> of the bed's radius from it: eased up over SwellRise,
        /// held for SwellHold, eased back over SwellFall. 0 before it reaches the spire and after it is over, and for a
        /// negative age (no swell).
        /// </summary>
        public static float Swell(float age, float out01)
        {
            if (float.IsNaN(age) || float.IsNaN(out01)) return 0f;
            var t = age - SwellSpread * Clamp01(out01);
            if (t <= 0f || t >= SwellSeconds) return 0f;
            if (t < SwellRise) return Smooth(t / SwellRise);
            if (t < SwellRise + SwellHold) return 1f;
            return 1f - Smooth((t - SwellRise - SwellHold) / SwellFall);
        }

        /// <summary>
        /// A spire's light: the slow song (Song), brought up toward SwellMost as far as a swell has come (Swell). Never
        /// under the song, never over SwellMost.
        /// </summary>
        public static float Light(float time, float phase, float swellAge, float out01)
        {
            var song = Song(time, phase);
            var k = Swell(swellAge, out01);
            return song + (Math.Max(song, SwellMost) - song) * k;
        }

        /// <summary>
        /// Seconds the reef rests after it has sung out before a passing hand or cursor can ring it again: the whole swell,
        /// out to the furthest spire, so a ring never cuts a swell short and a hand sweeping to and fro across the bed
        /// doesn't set it chiming on every spire it crosses.
        /// </summary>
        public const float RingRest = SwellSeconds + SwellSpread;

        /// <summary>
        /// Whether a hand or cursor ringing the reef sings it out now: it has just come over a spire
        /// (<paramref name="wasOver"/> false, <paramref name="isOver"/> true) and the reef last sang
        /// <paramref name="sinceSung"/> seconds ago, at least RingRest. Resting over a spire rings once, not every frame;
        /// a NaN or negative time since the last song never rings.
        /// </summary>
        public static bool Rings(bool wasOver, bool isOver, float sinceSung)
        {
            if (!isOver || wasOver) return false;
            if (float.IsNaN(sinceSung) || sinceSung < 0f) return false;
            return sinceSung >= RingRest;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Smooth(float v) { v = Clamp01(v); return v * v * (3f - 2f * v); }
    }
}
