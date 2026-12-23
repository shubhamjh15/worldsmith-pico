using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// Rain and sunlight called down by the player's hand. Rain comes from a small cut-paper cloud that
    /// swells in over the hand's point: a dense shower of pale rain-blue streaks, thick enough to read at table
    /// scale against both the paper and a dark room, each emitted only where it has something of the
    /// island's to land on (a roof, the landmark's slopes, the top sheet, a coast ledge, the sea sheet), living just
    /// long enough to reach it, and leaving a small ring that spreads and fades exactly where it lands. Nothing falls through the
    /// floating island onto the page below, and nothing falls past the sea's edge. Sun soon after rain stands a
    /// paper rainbow over the island (ShowRainbow, RainbowView).
    /// Procedural, so it works with no art; without an assigned particle material it uses the Folio particle
    /// material (or, failing that, URP's unlit particles, or the paper in its see-through mode).
    /// Mobile-minded: two small particle systems, no collision queries (the landing height is known when a drop is
    /// made), a fixed ring buffer of pending splashes, a handful of shared cloud discs, no allocation per frame.
    /// Rain ends with its cloud: once the cloud has folded away and the last drop could have landed, every streak and
    /// ring still about is cleared (and at once if the island moves under a shower, or this is switched off), and the
    /// particles simulate even off screen, so nothing is ever left hanging in the air after a shower.
    /// </summary>
    public sealed class WeatherView : MonoBehaviour
    {
        public IslandBuilder island;
        public Material particleMaterial;
        public Light sun;
        // Eight seconds: long enough to watch the villagers put up their umbrellas and stand under them (round 22's
        // six-second shower stopped as the film cut to them, and every umbrella folded on the cut).
        public float seconds = 8f;
        [Tooltip("Metres above the hand's point where the rain starts.")]
        public float rainHeight = 0.2f;

        private const float FallSpeed = 0.55f;
        private const float DropsPerSecond = 520f;
        private const int ShowerTries = 12;
        // This shower's drops, and how many of their spots were drawn in from past the coast (logged as it dries).
        private int _dropsMade, _dropsDrawnIn, _islandMovedDries;
        private const int MaxPending = 512;
        // The shower's radius as a share of the island's width: about the cloud's own width.
        private const float ShowerShare = 0.22f;
        private const float CloudSeconds = 0.6f;
        // A light rain blue: pale against the dark of a room or a table, still blue against the cream paper.
        private static readonly Color Streak = new Color(0.56f, 0.70f, 0.90f, 0.92f);
        private static readonly Color StreakOver = new Color(0.62f, 0.75f, 0.93f, 0.9f); // with an assigned material
        private static readonly Color Splash = new Color(0.42f, 0.57f, 0.82f, 0.85f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private ParticleSystem _rain, _splash;
        private Vector3 _rainAt;
        private float _rainUntil = -1f;
        private float _dropDebt;
        // Splashes waiting for their drop to land: when, and where (world space); unordered.
        private readonly float[] _landAt = new float[MaxPending];
        private readonly Vector3[] _landPos = new Vector3[MaxPending];
        private int _pendingCount;
        private ParticleSystem.EmitParams _dropParams, _ringParams;
        private Transform _cloud;
        private float _cloudShown, _cloudApplied = -1f;
        private float _sunUntil;
        private float _baseIntensity = 1f;
        private RainbowView _rainbow;
        private float _night, _villageClock = float.NaN, _villagePace;
        private static Material _fallback;
        private bool _wet;          // streaks or rings may still be about
        private Vector3 _islandAt;  // where the island stood when the shower began
        // The longest a drop can fall (MakeRain clamps a fall to 1.2 s) and a ring's life, after the cloud has gone.
        private const float DrySeconds = 1.2f + 0.4f;

        private void Start()
        {
            if (sun != null) _baseIntensity = sun.intensity;
            _rain = MakeRain();
            _cloud = MakeCloud();
        }

        public void Rain(Vector3 worldPoint)
        {
            if (_rain == null) return;
            if (island != null)
            {
                // The shower is centred over the top sheet, its whole disc inside the coast where the island allows
                // (OnTop): a spot at the coast would rain half its drops over the sea.
                var t = island.transform;
                var local = t.InverseTransformPoint(worldPoint);
                var wasX = local.x;
                var wasZ = local.z;
                if (island.OnTop(ref local, island.islandSize * ShowerShare))
                {
                    worldPoint = t.TransformPoint(local);
                    Debug.Log($"[Weather] Rain asked for at ({wasX / island.islandSize:F2}, {wasZ / island.islandSize:F2}) of the island's width " +
                              $"from its centre; the shower is centred at ({local.x / island.islandSize:F2}, {local.z / island.islandSize:F2}).");
                }
            }
            _rainAt = worldPoint + Vector3.up * rainHeight;
            _rain.transform.position = _rainAt;
            if (_cloud != null) _cloud.position = worldPoint + Vector3.up * (rainHeight + 0.012f);
            _rainUntil = Time.time + Mathf.Max(0.1f, seconds);
            if (island != null) _islandAt = island.transform.position;
            _wet = true;
            if (!_rain.isPlaying) _rain.Play();
        }

        /// <summary>
        /// Raised when a shower is cleared at once (ClearRain), so its sound can stop with the streaks: FolioAudio
        /// fades the rain out over PaperSynth.RainCut instead of letting it ring on into the next shot.
        /// </summary>
        public static event System.Action RainCleared;

        /// <summary>Ends any shower now, clears every streak and ring still falling or spreading, and stops its sound.</summary>
        public void ClearRain()
        {
            _rainUntil = -1f;
            Dry();
            RainCleared?.Invoke();
        }

        private void Dry()
        {
            if (_dropsMade > 0 || _dropsDrawnIn > 0)
                Debug.Log($"[Weather] Shower dried: {_dropsMade} drops made, {_dropsDrawnIn} spots drawn in from past the coast, " +
                          $"{_islandMovedDries} times dried early because the island moved.");
            _dropsMade = _dropsDrawnIn = _islandMovedDries = 0;
            if (_rain != null) _rain.Clear(true); // the rings are its child
            else if (_splash != null) _splash.Clear(true);
            _pendingCount = 0;
            _dropDebt = 0f;
            _wet = false;
        }

        private void OnDisable()
        {
            if (Current == this) Current = null;
            _rainUntil = -1f;
            _cloudShown = 0f;
            _cloudApplied = -1f;
            if (_cloud != null) _cloud.gameObject.SetActive(false);
            Dry();
        }

        /// <summary>True while the cloud is raining.</summary>
        public bool Raining => Time.time < _rainUntil;

        /// <summary>The newest enabled weather, for villagers asking whether a shower is falling on them.</summary>
        public static WeatherView Current { get; private set; }

        /// <summary>
        /// Whether a shower is falling on (or just beside) a world point: raining, and the point within the shower's
        /// disc and a little past it, across the ground (height ignored). Villagers put up umbrellas there.
        /// </summary>
        public bool Shelters(Vector3 world)
        {
            if (!Raining) return false;
            var radius = (island != null ? island.islandSize * ShowerShare : 0.07f) * 1.3f;
            var d = world - _rainAt;
            d.y = 0f;
            return d.sqrMagnitude <= radius * radius;
        }

        private void OnEnable() => Current = this;

        public void Sun() => _sunUntil = Time.time + seconds;

        /// <summary>The rainbow while it is up, or null.</summary>
        public RainbowView Rainbow => _rainbow != null && _rainbow.Showing ? _rainbow : null;

        /// <summary>
        /// Stands a paper rainbow (RainbowView) behind the island as the viewer sees it, its feet on the sea round the
        /// island, arching over the bay with the village in front of it (over, where the rain fell, is used only by an
        /// island with no shape yet). False if there is no island or no paper to make it from: then there is no
        /// rainbow, and nobody should say there is.
        /// </summary>
        public bool ShowRainbow(Vector3 over)
        {
            if (island == null) return false;
            // A rainbow is a daylight thing: none at dusk or after, so nobody calls out one that can't be there.
            if (!Worldsmith.Core.Design.RainbowArc.SkyAllows(_night)) return false;
            if (_rainbow == null)
            {
                var go = new GameObject("Rainbow");
                go.transform.SetParent(transform, false);
                _rainbow = go.AddComponent<RainbowView>();
            }
            _rainbow.Sky(_night, _villageClock, _villagePace);
            // Behind the village from the viewer, its feet on the sea round the island (RainbowFeet).
            if (_rainbow.Show(island)) return true;
            // An island with no shape yet: over its middle, a little toward where the rain fell, feet in the top sheet.
            var t = island.transform;
            var up = t.up;
            var size = island.islandSize * t.lossyScale.x;
            var top = t.position + up * (island.TopY * t.lossyScale.y);
            var toward = Vector3.ProjectOnPlane(over - top, up);
            var foot = top + Vector3.ClampMagnitude(toward, size * 0.1f) - up * 0.003f;
            if (_rainbow.Show(foot, up, size * Worldsmith.Core.Design.RainbowFeet.Radius)) return true;
            _rainbow.gameObject.SetActive(false);
            return false;
        }

        /// <summary>The time of day's sun strength; the player's sunshine brightens it from here.</summary>
        public void SetDaylight(float intensity) => _baseIntensity = Mathf.Max(0f, intensity);

        /// <summary>
        /// The sky a rainbow stands in, every frame from the day cycle: how dark the island is (Daylight's Night), the
        /// village clock in hours (NaN with no village) and the village's usual pace in hours a second. A rainbow is
        /// cut short at dusk, or when the village's time is pulled forward past it.
        /// </summary>
        public void SetSky(float night, float villageClock, float hoursPerSecond)
        {
            _night = night;
            _villageClock = villageClock;
            _villagePace = hoursPerSecond;
            if (_rainbow != null) _rainbow.Sky(night, villageClock, hoursPerSecond);
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, Worldsmith.Core.Design.Motion.MaxDeltaTime);
            if (sun != null)
            {
                var target = Time.time < _sunUntil ? _baseIntensity * 1.6f : _baseIntensity;
                sun.intensity = Mathf.Lerp(sun.intensity, target, 1f - Mathf.Exp(-3f * dt));
            }

            var raining = Raining;
            if (raining) EmitDrops(dt);
            Splashes();
            if (_wet)
            {
                // Drops and rings are in world space: if the island is moved under them they would hang where it was.
                if (island != null && (island.transform.position - _islandAt).sqrMagnitude > 0.005f * 0.005f)
                {
                    _islandAt = island.transform.position;
                    var moved = _islandMovedDries + 1;
                    Dry();
                    _islandMovedDries = moved;
                    _wet = raining;
                }
                // The shower is over once its cloud has folded away and the last drop and ring are done.
                else if (!raining && Time.time > _rainUntil + CloudSeconds + DrySeconds) Dry();
            }

            // The cloud swells in while it rains and folds away after.
            if (_cloud == null) return;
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
            main.loop = true;
            main.playOnAwake = false;
            main.startSpeed = FallSpeed;
            main.gravityModifier = 0f;
            // Each drop is given its own lifetime when it is made: exactly long enough to reach what it lands on.
            main.startLifetime = Mathf.Clamp(rainHeight / FallSpeed, 0.2f, 1.2f);
            // 2.4 to 3.4 mm wide streaks, each about 1.6 cm long (Stretch: length = size * lengthScale).
            main.startSize = new ParticleSystem.MinMaxCurve(0.0024f, 0.0034f);
            var material = particleMaterial != null ? particleMaterial : FolioMaterials.ParticleDots;
            main.startColor = particleMaterial != null ? StreakOver : Streak;
            if (material == null)
            {
                material = Fallback();
                main.startColor = Color.white; // the made fallback carries the rain colour itself
            }
            main.maxParticles = 900;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; // never frozen mid-fall off screen
            // Drops are emitted by hand (EmitDrops), only over the island.
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            _splash = MakeSplash(go.transform);
            _dropParams = new ParticleSystem.EmitParams { velocity = Vector3.down * FallSpeed };
            _ringParams = new ParticleSystem.EmitParams();

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 5.5f;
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
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = 0.38f;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.004f, 0.0058f);
            main.startSizeY = 0.0002f;
            main.startSizeZ = new ParticleSystem.MinMaxCurve(0.004f, 0.0058f);
            main.startColor = Splash;
            main.maxParticles = 420;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.enabled = false; // rings are emitted where each drop lands (Splashes)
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
            ps.Play();
            return ps;
        }

        /// <summary>
        /// Makes this frame's drops: each starts at a random point under the cloud, but only over the island's land
        /// (never the sea sheet, whose drops fell past the island's side), and lives exactly as long as its fall, a hair into the paper it hits; its splash
        /// ring is queued for the moment it lands. Without an island, drops just fall a cloud's height and fade.
        /// </summary>
        private void EmitDrops(float dt)
        {
            _dropDebt = Mathf.Min(_dropDebt + DropsPerSecond * dt, 48f);
            var radius = island != null ? island.islandSize * ShowerShare : 0.07f;
            var space = island != null ? island.transform : null;
            while (_dropDebt >= 1f)
            {
                _dropDebt -= 1f;
                // Tries for a spot over the island's top; a drop that finds none is simply not made. Twelve, not three: the
                // shower's disc often hangs half over the coast, and with drops kept to the top sheet (OverLand) three tries
                // left round 21's rain at one to four drops in the air (frames 1200 to 1335), which read as no rain at all.
                for (var attempt = 0; attempt < ShowerTries; attempt++)
                {
                    var disc = Random.insideUnitCircle * radius;
                    var start = _rainAt + new Vector3(disc.x, Random.Range(-0.004f, 0.004f), disc.y);
                    float fall;
                    var land = start;
                    if (space != null)
                    {
                        var local = space.InverseTransformPoint(start);
                        // A spot past the top sheet's coast is drawn in onto it (OnTop), not thrown away: round 22's
                        // film, with spots off the land simply refused, showed the cloud raining nothing at all.
                        if (!island.OverLand(local))
                        {
                            _dropsDrawnIn++;
                            if (!island.OnTop(ref local)) continue;
                            start = space.TransformPoint(local);
                        }
                        if (!island.SurfaceAt(local, out var surface)) continue;
                        var landLocal = new Vector3(local.x, surface, local.z);
                        land = space.TransformPoint(landLocal);
                        fall = start.y - land.y;
                        if (fall <= 0.002f) break; // the cloud is lower than the roof: no drop
                    }
                    else fall = rainHeight;
                    _dropParams.position = start;
                    // Ends 1 mm into the paper: the opaque sheet hides that last millimetre, never the page below.
                    _dropParams.startLifetime = (fall + 0.001f) / FallSpeed;
                    _rain.Emit(_dropParams, 1);
                    _dropsMade++;
                    if (space != null) QueueSplash(Time.time + fall / FallSpeed, land);
                    break;
                }
            }
        }

        private void QueueSplash(float when, Vector3 where)
        {
            if (_splash == null || _pendingCount == MaxPending) return; // a full queue only skips a ring
            _landAt[_pendingCount] = when;
            _landPos[_pendingCount] = where;
            _pendingCount++;
        }

        /// <summary>Rings for every drop that has landed since the last frame, lying flat just above what it hit.</summary>
        private void Splashes()
        {
            var now = Time.time;
            for (var i = _pendingCount - 1; i >= 0; i--)
            {
                if (_landAt[i] > now) continue;
                _ringParams.position = _landPos[i] + Vector3.up * 0.0004f;
                _splash.Emit(_ringParams, 1);
                // Unordered: the last pending splash takes this one's place.
                _pendingCount--;
                _landAt[i] = _landAt[_pendingCount];
                _landPos[i] = _landPos[_pendingCount];
            }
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
            // The rain stays in the Transparent queue: the speech slips are drawn after it (FolioMaterials.WordsQueue), so a
            // drop falling in front of a slip is covered by the paper rather than drawn across its words (round 12's film
            // striped "Listen. Rain on the roofs." for 4 s). The film's text check holds the two to that order (RainOver).
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
