using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// Rain and sunlight called down by the player's hand. Procedural particles over the island so it
    /// works with no art; assign a particle material for the final look.
    /// </summary>
    public sealed class WeatherView : MonoBehaviour
    {
        public IslandBuilder island;
        public Material particleMaterial;
        public Light sun;
        public float seconds = 6f;

        private ParticleSystem _rain;
        private float _sunUntil;
        private float _baseIntensity = 1f;

        private void Start()
        {
            if (sun != null) _baseIntensity = sun.intensity;
            _rain = MakeRain();
        }

        public void Rain(Vector3 worldPoint)
        {
            if (_rain == null) return;
            _rain.transform.position = worldPoint + Vector3.up * 0.35f;
            var main = _rain.main;
            main.duration = seconds;
            _rain.Play();
        }

        public void Sun() => _sunUntil = Time.time + seconds;

        /// <summary>The time of day's sun strength; the player's sunshine brightens it from here.</summary>
        public void SetDaylight(float intensity) => _baseIntensity = Mathf.Max(0f, intensity);

        private void Update()
        {
            if (sun == null) return;
            var target = Time.time < _sunUntil ? _baseIntensity * 1.6f : _baseIntensity;
            sun.intensity = Mathf.Lerp(sun.intensity, target, 1f - Mathf.Exp(-3f * Time.deltaTime));
        }

        private ParticleSystem MakeRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.6f;
            main.startSpeed = 0.6f;
            main.startSize = 0.004f;
            main.startColor = new Color(0.55f, 0.62f, 0.75f, 0.8f);
            main.gravityModifier = 0.4f;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 400f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 2f;
            shape.radius = island != null ? island.islandSize * 0.25f : 0.15f;
            shape.rotation = new Vector3(90f, 0f, 0f); // cone points down
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 6f;
            if (particleMaterial != null) r.sharedMaterial = particleMaterial;
            return ps;
        }
    }
}
