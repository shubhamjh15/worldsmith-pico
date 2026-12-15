using UnityEngine;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// The island's day: swings the sun along its arc from the village clock, warms it at dawn and
    /// dusk, cools it to moonlight at night, and tells the paper shader how dark it is so lanterns in
    /// the houses glow through their walls. Only the island's light changes, never the real room.
    /// </summary>
    public sealed class DayCycleView : MonoBehaviour
    {
        public WorldDirector director;
        public Light sun;
        public WeatherView weather;
        [Tooltip("Sun strength at noon.")]
        public float noonIntensity = 1.1f;

        /// <summary>
        /// When set, the light shows this hour instead of the village clock, which keeps running underneath.
        /// Null (the default) follows the clock. The filmed demo uses it to keep its day shots in daylight.
        /// </summary>
        public float? HourOverride { get; set; }

        private static readonly int NightId = Shader.PropertyToID("_WorldsmithNight");
        private static readonly Color Midday = new Color(1f, 0.98f, 0.94f);
        private static readonly Color Golden = new Color(1f, 0.70f, 0.42f);
        // Moonlight is a deep ink-blue, not grey, so lit windows read warm against it.
        private static readonly Color Moon = new Color(0.42f, 0.55f, 1f);

        private void Update()
        {
            // Before a world exists (the open book), keep a soft afternoon light.
            var hour = HourOverride ?? (director != null && director.Simulation != null ? director.Simulation.Hour : 15f);
            var d = Daylight.At(hour);

            Shader.SetGlobalFloat(NightId, d.Night);
            if (sun == null) return;

            // Below the horizon the light becomes the moon, kept high enough to light the island.
            var elevation = d.Elevation > 8f ? d.Elevation : Mathf.Lerp(8f, 35f, d.Night);
            sun.transform.rotation = Quaternion.Euler(elevation, d.Azimuth, 0f);

            var day = Color.Lerp(Midday, Golden, d.Warmth);
            sun.color = Color.Lerp(day, Moon, d.Night);
            var strength = noonIntensity * d.Intensity;
            if (weather != null) weather.SetDaylight(strength);
            else sun.intensity = strength;
        }

        private void OnDisable() => Shader.SetGlobalFloat(NightId, 0f);
    }
}
