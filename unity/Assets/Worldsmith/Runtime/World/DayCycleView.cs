using UnityEngine;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// The island's day: swings the sun along its arc from the village clock, warms it at dawn and
    /// dusk, cools it to moonlight at night, and tells the paper shader how dark it is so lanterns in
    /// the houses glow through their walls. Only the island's light changes, never the real room: the shader is also
    /// told where the page is, and night darkens and blues only what stands above it (the island on its struts, the
    /// villagers, the rain cloud). The atlas, the cards lying on it and the table under it stay paper in the room,
    /// a little dimmer and cooler, so the warm windows read against a dark island, not through a blue filter. The
    /// sunset's gold is kept off the page the same way (the shader is told how warm the sun is), so dusk shows on the
    /// island and the book stays near-neutral paper.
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
        private static readonly int NightPlaneId = Shader.PropertyToID("_WorldsmithNightPlane");
        private static readonly int DuskId = Shader.PropertyToID("_WorldsmithDusk");
        private static readonly Color Midday = new Color(1f, 0.98f, 0.94f);
        private static readonly Color Golden = new Color(1f, 0.70f, 0.42f);
        // Moonlight is a deep ink-blue, not grey, so lit windows read warm against it.
        private static readonly Color Moon = new Color(0.42f, 0.55f, 1f);

        /// <summary>
        /// Holds the island's light at a fixed hour (null gives it back to the village clock), without touching the
        /// simulation: a film or a demo can keep the light at late morning while the village lives on, and the sun
        /// never sets on a shot that is about rain or sunshine.
        /// </summary>
        public void OverrideHour(float? hour) => HourOverride = hour;

        /// <summary>The hour the light is showing now: the override, or the village clock.</summary>
        public float Hour => HourOverride ?? (director != null && director.Simulation != null ? director.Simulation.Hour : 15f);

        private static DayCycleView _current;

        /// <summary>
        /// The hour the island's light is showing (the newest enabled day cycle's Hour), or <paramref name="clock"/> when
        /// none is running: what the book's footer reads, so "Night 1" turns with the night grade, override or not.
        /// </summary>
        public static float ShownHour(float clock) => _current != null && _current.isActiveAndEnabled ? _current.Hour : clock;

        private void OnEnable() => _current = this;

        private void Update()
        {
            // Before a world exists (the open book), keep a soft afternoon light.
            var d = Daylight.At(Hour);

            Shader.SetGlobalFloat(NightId, d.Night);
            Shader.SetGlobalFloat(DuskId, d.Warmth);
            Shader.SetGlobalVector(NightPlaneId, PagePlane());
            if (weather != null)
            {
                var sim = director != null ? director.Simulation : null;
                weather.SetSky(d.Night, sim != null ? sim.Clock : float.NaN, director != null ? director.hoursPerSecond : 0f);
            }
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

        /// <summary>
        /// The page under the island as a plane (xyz its up, w the offset) for the paper shader, which gives the night
        /// only to what stands above it. The island's own transform sits on the page (it lifts a child, not itself).
        /// All zero without an island: then the shader darkens everything, as it did before it knew the page.
        /// </summary>
        private Vector4 PagePlane()
        {
            var island = director != null ? director.island : null;
            if (island == null) return Vector4.zero;
            var t = island.transform;
            var up = t.up;
            return new Vector4(up.x, up.y, up.z, -Vector3.Dot(up, t.position));
        }

        private void OnDisable()
        {
            if (_current == this) _current = null;
            Shader.SetGlobalFloat(NightId, 0f);
            Shader.SetGlobalFloat(DuskId, 0f);
            Shader.SetGlobalVector(NightPlaneId, Vector4.zero);
        }
    }
}
