// The island's own day: the sun's arc, brightness and warmth for any hour, and how dark it is
// (which lights the paper lanterns). Only the island's light changes; the real room stays as it is.
using System;

namespace Worldsmith.Core.Design
{
    public readonly struct DaylightState
    {
        /// <summary>Degrees above the horizon (negative at night).</summary>
        public readonly float Elevation;
        /// <summary>Degrees around the island, -90 at sunrise (east) to +90 at sunset (west).</summary>
        public readonly float Azimuth;
        /// <summary>Light strength 0..1; never fully dark (moonlight).</summary>
        public readonly float Intensity;
        /// <summary>0 = white midday light, 1 = deep sunrise or sunset gold.</summary>
        public readonly float Warmth;
        /// <summary>0 = day, 1 = full night: lanterns glow through the paper.</summary>
        public readonly float Night;

        public DaylightState(float elevation, float azimuth, float intensity, float warmth, float night)
        {
            Elevation = elevation; Azimuth = azimuth; Intensity = intensity; Warmth = warmth; Night = night;
        }
    }

    public static class Daylight
    {
        public const float Sunrise = 6f;
        public const float Sunset = 18f;
        public const float NoonElevation = 65f;
        public const float Moonlight = 0.15f;

        public static DaylightState At(float hour)
        {
            var h = ((hour % 24f) + 24f) % 24f;
            var phase = (h - Sunrise) / (Sunset - Sunrise);              // 0 at sunrise, 1 at sunset, outside at night
            var elevation = NoonElevation * (float)Math.Sin(Math.PI * phase);
            // East to west through the day; at night the moon starts its own east-to-west arc.
            var azimuth = -90f + 180f * (phase >= 0f && phase <= 1f ? phase : Wrap01(phase));
            var light = Smooth(-5f, 12f, elevation);
            var intensity = Moonlight + (1f - Moonlight) * light;
            // Lanterns start glowing while the sun is still just above the horizon, as real ones do.
            var night = 1f - Smooth(-10f, 10f, elevation);
            var warmth = elevation > -6f ? 1f - Smooth(4f, 30f, elevation) : 0f;
            return new DaylightState(elevation, azimuth, intensity, warmth, night);
        }

        /// <summary>From this hour the book's footer calls the village's time night ...</summary>
        public const float NightFrom = Sunset + 1f;
        /// <summary>... until this hour of the morning.</summary>
        public const float NightUntil = Sunrise - 1f;

        /// <summary>
        /// The book's footer for a village day and hour: "Day 3" by day, "Night 3" from an hour after sunset until an
        /// hour before sunrise, so stretching the day into the evening shows in the footer as well as in the sky. ""
        /// for no day (0 or less); "Day 3" for an hour that isn't a number.
        /// </summary>
        public static string Footer(int day, float hour)
        {
            if (day <= 0) return "";
            if (float.IsNaN(hour) || float.IsInfinity(hour)) return $"Day {day}";
            var h = ((hour % 24f) + 24f) % 24f;
            return h >= NightFrom || h < NightUntil ? $"Night {day}" : $"Day {day}";
        }

        private static float Wrap01(float x) => x - (float)Math.Floor(x);

        private static float Smooth(float edge0, float edge1, float x)
        {
            var t = Math.Max(0f, Math.Min(1f, (x - edge0) / (edge1 - edge0)));
            return t * t * (3f - 2f * t);
        }
    }
}
