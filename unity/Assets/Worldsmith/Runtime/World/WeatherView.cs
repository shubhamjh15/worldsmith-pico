using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// Rain and sunlight called down by the player's hand. Procedural particles over the island so it
    /// works with no art. Without an assigned particle material it makes its own: URP's unlit particle
    /// shader set up as a soft transparent wash, or, if that shader isn't in the build, the Folio paper
    /// material in its see-through mode, tinted rain blue.
    /// </summary>
    public sealed class WeatherView : MonoBehaviour
    {
        public IslandBuilder island;
        public Material particleMaterial;
        public Light sun;
        public float seconds = 6f;
        [Tooltip("Metres above the hand's point where the rain starts.")]
        public float rainHeight = 0.2f;

        private ParticleSystem _rain;
        private float _sunUntil;
        private float _baseIntensity = 1f;
        private static Material _fallback;

        private void Start()
        {
            if (sun != null) _baseIntensity = sun.intensity;
            _rain = MakeRain();
        }

        public void Rain(Vector3 worldPoint)
        {
            if (_rain == null) return;
            _rain.transform.position = worldPoint + Vector3.up * rainHeight;
            // The duration can only change while the system is stopped; drops already falling keep falling.
            _rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var main = _rain.main;
            if (Mathf.Abs(main.duration - seconds) > 1e-3f) main.duration = Mathf.Max(0.1f, seconds);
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
            main.duration = Mathf.Max(0.1f, seconds);
            const float speed = 0.35f, gravity = 0.15f;
            main.startSpeed = speed;
            main.gravityModifier = gravity;
            // Drops live just long enough to reach the island: rainHeight = v t + g t^2 / 2.
            var g = Mathf.Abs(Physics.gravity.y) * gravity;
            var life = g > 1e-4f ? (-speed + Mathf.Sqrt(speed * speed + 2f * g * rainHeight)) / g : rainHeight / speed;
            main.startLifetime = Mathf.Clamp(life, 0.15f, 1f);
            main.startSize = 0.0025f;
            // An assigned material takes its tint from the particles; the made one carries the rain colour itself.
            main.startColor = particleMaterial != null ? FolioPalette.Rain : Color.white;
            main.maxParticles = 500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 320f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 2f;
            shape.radius = island != null ? island.islandSize * 0.25f : 0.08f;
            shape.rotation = new Vector3(90f, 0f, 0f); // cone points down
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 5f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var material = particleMaterial != null ? particleMaterial : Fallback();
            if (material != null) r.sharedMaterial = material;
            return ps;
        }

        /// <summary>A transparent rain material made in code, shared by every WeatherView.</summary>
        private static Material Fallback()
        {
            if (_fallback != null) return _fallback;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null)
            {
                var m = new Material(shader) { name = "Folio Rain" };
                if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // transparent
                if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);     // alpha blend
                SetTransparent(m);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", FolioPalette.Rain);
                _fallback = m;
                return _fallback;
            }

            // The URP particle shader was stripped from this build: use the paper shader, which has a
            // see-through mode for exactly this, tinted rain blue (its alpha is the tint's alpha).
            var paper = FolioMaterials.Paper;
            if (paper == null) return null;
            var p = new Material(paper) { name = "Folio Rain (paper)", enableInstancing = false };
            if (p.HasProperty("_BaseColor")) p.SetColor("_BaseColor", FolioPalette.Rain);
            if (p.HasProperty("_FibreStrength")) p.SetFloat("_FibreStrength", 0f);
            if (p.HasProperty("_EdgeDarken")) p.SetFloat("_EdgeDarken", 0f);
            SetTransparent(p);
            _fallback = p;
            return _fallback;
        }

        private static void SetTransparent(Material m)
        {
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
