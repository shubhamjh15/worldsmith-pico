using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// Rain and sunlight called down by the player's hand. Rain comes from a small cut-paper cloud that
    /// swells in over the hand's point: thin ink-blue streaks that stop on the island's top sheet (a
    /// collision plane that rides with the island as it lifts) and leave a small ink ring where each lands.
    /// Procedural, so it works with no art; without an assigned particle material it uses the Folio particle
    /// material (or, failing that, URP's unlit particles, or the paper in its see-through mode).
    /// Mobile-minded: two small particle systems, plane collision only, a handful of shared cloud discs.
    /// </summary>
    public sealed class WeatherView : MonoBehaviour
    {
        public IslandBuilder island;
        public Material particleMaterial;
        public Light sun;
        public float seconds = 6f;
        [Tooltip("Metres above the hand's point where the rain starts.")]
        public float rainHeight = 0.2f;

        private const float FallSpeed = 0.55f;
        private const float CloudSeconds = 0.6f;
        private static readonly Color Streak = new Color(0.17f, 0.25f, 0.46f, 0.75f);
        private static readonly Color Splash = new Color(0.17f, 0.25f, 0.46f, 0.55f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private ParticleSystem _rain, _splash;
        private Transform _floor;
        private Transform _cloud;
        private float _cloudShown, _cloudApplied = -1f;
        private float _sunUntil;
        private float _baseIntensity = 1f;
        private static Material _fallback;

        private void Start()
        {
            if (sun != null) _baseIntensity = sun.intensity;
            _rain = MakeRain();
            _cloud = MakeCloud();
        }

        public void Rain(Vector3 worldPoint)
        {
            if (_rain == null) return;
            _rain.transform.position = worldPoint + Vector3.up * rainHeight;
            if (_cloud != null) _cloud.position = worldPoint + Vector3.up * (rainHeight + 0.012f);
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
            var dt = Mathf.Min(Time.deltaTime, Worldsmith.Core.Design.Motion.MaxDeltaTime);
            if (sun != null)
            {
                var target = Time.time < _sunUntil ? _baseIntensity * 1.6f : _baseIntensity;
                sun.intensity = Mathf.Lerp(sun.intensity, target, 1f - Mathf.Exp(-3f * dt));
            }

            // The drops stop on the island's top sheet, wherever the island has risen to.
            if (_floor != null && island != null)
            {
                var y = island.TopY + 0.0004f;
                if (Mathf.Abs(_floor.localPosition.y - y) > 1e-5f) _floor.localPosition = new Vector3(0f, y, 0f);
            }

            // The cloud swells in while it rains and folds away after.
            if (_cloud == null) return;
            var raining = _rain != null && _rain.isEmitting;
            _cloudShown = Mathf.MoveTowards(_cloudShown, raining ? 1f : 0f, dt / CloudSeconds);
            if (Mathf.Abs(_cloudShown - _cloudApplied) < 1e-4f && _cloudShown <= 0f) return;
            _cloudApplied = _cloudShown;
            var show = _cloudShown > 0f;
            if (_cloud.gameObject.activeSelf != show) _cloud.gameObject.SetActive(show);
            if (!show) return;
            var x = _cloudShown;
            var u = x - 1f;
            var back = 1f + 2.4f * u * u * u + 1.4f * u * u; // a little overshoot as it puffs up
            _cloud.localScale = new Vector3(Mathf.Lerp(0.5f, 1f, x), Mathf.Max(0.001f, back), 1f);
            // Its cut-out face turns to the viewer (about the vertical only), like a paper prop.
            var cam = Camera.main;
            if (cam != null)
            {
                var to = cam.transform.position - _cloud.position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-6f) _cloud.rotation = Quaternion.LookRotation(-to.normalized, Vector3.up);
            }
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
            main.startSpeed = FallSpeed;
            main.gravityModifier = 0f;
            // Long enough to reach the page; the collision plane ends them on the island first.
            main.startLifetime = Mathf.Clamp((rainHeight + 0.06f) / FallSpeed, 0.2f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.0014f, 0.0022f);
            var material = particleMaterial != null ? particleMaterial : FolioMaterials.ParticleDots;
            main.startColor = particleMaterial != null ? FolioPalette.Rain : Streak;
            if (material == null)
            {
                material = Fallback();
                main.startColor = Color.white; // the made fallback carries the rain colour itself
            }
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 220f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 1.5f;
            shape.radius = island != null ? island.islandSize * 0.2f : 0.065f;
            shape.rotation = new Vector3(90f, 0f, 0f); // cone points down

            // Streaks end on the island's top sheet, and each one leaves a ring.
            if (island != null)
            {
                _floor = new GameObject("Rain floor").transform;
                _floor.SetParent(island.transform, false);
                _floor.localPosition = new Vector3(0f, island.TopY, 0f);
                var collision = ps.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.Planes;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.SetPlane(0, _floor);
                collision.bounce = 0f;
                collision.dampen = 1f;
                collision.lifetimeLoss = 1f;
                collision.radiusScale = 0.01f;
                collision.sendCollisionMessages = false;
                _splash = MakeSplash(go.transform);
                if (_splash != null)
                {
                    var sub = ps.subEmitters;
                    sub.enabled = true;
                    sub.AddSubEmitter(_splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);
                }
            }

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 7f;
            r.velocityScale = 0f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (material != null) r.sharedMaterial = material;
            return ps;
        }

        /// <summary>A small ink ring that spreads and fades where a streak lands.</summary>
        private static ParticleSystem MakeSplash(Transform parent)
        {
            var material = FolioMaterials.ParticleScraps;
            if (material == null) return null;
            var go = new GameObject("Rain rings");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.1f;
            main.startLifetime = 0.3f;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.0025f, 0.0038f);
            main.startSizeY = 0.0002f;
            main.startSizeZ = new ParticleSystem.MinMaxCurve(0.0025f, 0.0038f);
            main.startColor = Splash;
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = true;
            var grow = new AnimationCurve(new Keyframe(0f, 0.6f, 0f, 5f), new Keyframe(1f, 2.4f, 0.6f, 0f));
            size.x = new ParticleSystem.MinMaxCurve(1f, grow);
            size.y = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
            size.z = new ParticleSystem.MinMaxCurve(1f, grow);
            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = PaperMeshes.Ring;
            r.alignment = ParticleSystemRenderSpace.World; // lie flat on the sheet
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        /// <summary>A cut-paper rain cloud: a few overlapping paper discs standing up, blue-grey, on a flat base.</summary>
        private Transform MakeCloud()
        {
            var paper = FolioMaterials.Paper;
            if (paper == null) return null;
            var cloud = new GameObject("Rain cloud").transform;
            cloud.SetParent(transform, false);
            var block = new MaterialPropertyBlock();
            var light = Color.Lerp(FolioPalette.Paper, FolioPalette.Rain, 0.45f); light.a = 1f;
            var dark = Color.Lerp(FolioPalette.PaperShade, FolioPalette.Rain, 0.6f); dark.a = 1f;
            // (x, y, diameter): a lumpy top over a flat bottom, the back row a shade darker.
            var puffs = new[]
            {
                new Vector3(-0.03f, 0.008f, 0.034f), new Vector3(0.028f, 0.007f, 0.036f), new Vector3(0f, 0.016f, 0.044f),
                new Vector3(-0.046f, 0.001f, 0.024f), new Vector3(0.05f, 0.002f, 0.022f), new Vector3(0.012f, 0.004f, 0.05f),
            };
            for (var i = 0; i < puffs.Length; i++)
            {
                var p = puffs[i];
                var go = new GameObject("Cloud puff");
                go.transform.SetParent(cloud, false);
                go.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Blot;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = paper;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // Standing up (the Blot lies in XZ), each a hair in front of the one behind.
                go.transform.localPosition = new Vector3(p.x, p.y, (i < 3 ? 0.002f : -0.002f) - i * 0.0006f);
                go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                go.transform.localScale = new Vector3(p.z, 0.0015f, p.z * 0.92f);
                block.Clear();
                block.SetColor(BaseColorId, i < 3 ? dark : light);
                r.SetPropertyBlock(block);
            }
            // A flat bottom edge, cut straight like paper.
            var baseGo = new GameObject("Cloud base");
            baseGo.transform.SetParent(cloud, false);
            baseGo.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var br = baseGo.AddComponent<MeshRenderer>();
            br.sharedMaterial = paper;
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            baseGo.transform.localPosition = new Vector3(0f, -0.004f, -0.004f);
            baseGo.transform.localScale = new Vector3(0.1f, 0.012f, 0.0015f);
            block.Clear();
            block.SetColor(BaseColorId, light);
            br.SetPropertyBlock(block);
            cloud.gameObject.SetActive(false);
            return cloud;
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
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Streak);
                _fallback = m;
                return _fallback;
            }

            // The URP particle shader was stripped from this build: use the paper shader, which has a
            // see-through mode for exactly this, tinted rain blue (its alpha is the tint's alpha).
            var paper = FolioMaterials.Paper;
            if (paper == null) return null;
            var p = new Material(paper) { name = "Folio Rain (paper)", enableInstancing = false };
            if (p.HasProperty("_BaseColor")) p.SetColor("_BaseColor", Streak);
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
