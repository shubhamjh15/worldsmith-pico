using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// Makes the island look like the sentence: the landmark IslandShape chose (a terraced paper volcano that puffs
    /// cut-paper smoke and, when the world schedules an eruption, smokes hard and drops ash; a snow-capped peak;
    /// crystal spires; layered dunes; a green hill; islets), the sheet around the island (a paper sea with ripple
    /// rings and bobbing paper boats, a sand sea with wind lines, an ice sea with floes), warm pools of lantern light
    /// on the ground at night and a few fireflies. Same paper as everything else, built from the world's own seed.
    /// The landmark is drawn as well as cut: its slopes carry ink hachures (Paper.shader's _InkMarks.x), strokes running down
    /// each tier like the hill shading on an old map, darker on the side away from the light.
    /// Mobile-minded: shared meshes where it can (puffs, boats, floes), one material for the paper, a handful of
    /// MaterialPropertyBlock writes a frame, small particle systems, no allocation once built.
    /// Lives on a child of the island's root, so it rises with the island and goes when the island is cleared.
    /// </summary>
    public sealed class BiomeDressing : MonoBehaviour
    {
        private const int PuffCount = 12;

        /// <summary>
        /// The layer the smoke puffs' sight colliders are on. A speech slip's sight lines (VillagerView, every layer) stop
        /// at a puff, so a slip steps clear of the smoke the way it steps clear of a roof or the volcano: round 11 filmed
        /// "Talking about me again, Ilsa?" with two puffs over "Ta" for 0.7 s, because nothing a slip looked for stood
        /// there. The app's pinch, palm and gaze rays are told to skip this layer (WorldsmithApp): smoke is no wall to
        /// them, and a pinch through it still finds what is behind.
        /// </summary>
        public const int SmokeLayer = 29;
        private const string SmokeSightName = "Smoke sight";
        private const float RevealStagger = 0.07f;
        private const float RevealPiece = 0.45f;
        private const float RippleSeconds = 3f;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int NightId = Shader.PropertyToID("_WorldsmithNight");
        private static readonly int InkMarksId = Shader.PropertyToID("_InkMarks");

        // How strongly the hachures ink each kind of landmark: the cones and the crater most (now sparse, dashed strokes,
        // bold enough to read as a map's ink at film size), the soft hills and dunes and the crystals' facets lightly, so
        // they shade rather than stripe.
        private const float ConeHatch = 0.8f, HillHatch = 0.42f, SoftHatch = 0.3f;

        private IslandBuilder _island;
        private IslandShape _shape;
        private float[] _rock;
        private WorldSpec _world;
        private WorldDirector _director;
        private Material _paper;
        private float _size;
        private readonly List<Mesh> _owned = new List<Mesh>();

        // The landmark, piece by piece, in the order it rises.
        private readonly List<Transform> _rise = new List<Transform>();
        private readonly List<Vector3> _riseScale = new List<Vector3>();
        private float _revealed = -1f;
        private bool _live;

        // Volcano smoke and ash.
        private bool _volcano;
        private Vector3 _crater;
        private readonly Transform[] _puff = new Transform[PuffCount];
        private readonly Renderer[] _puffRenderer = new Renderer[PuffCount];
        private readonly float[] _puffAge = new float[PuffCount];
        private readonly float[] _puffLife = new float[PuffCount];
        private readonly float[] _puffSize = new float[PuffCount];
        private readonly float[] _puffRise = new float[PuffCount];
        private readonly Vector3[] _puffFrom = new Vector3[PuffCount];
        private float _nextPuff;
        private ParticleSystem _ash;
        private float _ashRate = -1f;
        private Renderer _lava;

        // Crystal spires that sing: a slow swell of their own light that runs out from the middle spire, so the glass
        // world does something of its own (round 11: the extra worlds read as the kit in new colours).
        private readonly List<Renderer> _shards = new List<Renderer>();
        private readonly List<float> _shardPhase = new List<float>();
        private readonly List<float> _shardOut = new List<float>(); // how far out from the middle spire, a share of the bed's radius
        // The slow song's own numbers are CrystalSing's. When the reef was last sung out (SingOut), or below zero.
        private float _sungAt = -100f;

        // The sheet around the island.
        private readonly List<Transform> _seaPieces = new List<Transform>();
        private readonly Transform[] _ripple = new Transform[3];
        private readonly Renderer[] _rippleRenderer = new Renderer[3];
        private float _rippleReach = 0.085f;
        private readonly List<Transform> _boats = new List<Transform>();
        private readonly List<float> _boatAngle = new List<float>();
        private float _seaShown = -1f;

        // Night.
        private readonly List<Renderer> _pools = new List<Renderer>();
        private float _poolNight = -1f;
        private ParticleSystem _flies;
        private float _fliesRate = -1f;

        /// <summary>Builds everything hidden; SetSea and Reveal bring it in during the creation moment.</summary>
        public IEnumerator Build(WorldSpec world, IslandBuilder island, IslandShape shape, Material paper, IList<Color> wash, float frameBudget)
        {
            _world = world;
            _island = island;
            _shape = shape;
            _rock = shape.LayerRing(0);
            _paper = paper;
            _size = island.islandSize;
            _director = island.GetComponent<WorldDirector>();
            var rng = new System.Random(IslandDressing.StableHash((world?.seed ?? world?.title ?? "worldsmith") + "/landmark"));
            var frameStart = Time.realtimeSinceStartup;

            BuildShore(shape, wash, rng);
            if (Time.realtimeSinceStartup - frameStart > frameBudget) { yield return null; if (this == null) yield break; frameStart = Time.realtimeSinceStartup; }

            var centre = new Vector3(shape.LandmarkX * _size, IslandBuilder.SurfaceY, shape.LandmarkZ * _size);
            var radius = shape.LandmarkRadius * _size;
            switch (shape.Landmark)
            {
                case Landmark.Volcano: BuildVolcano(centre, radius, rng); break;
                case Landmark.Peak: BuildPeak(centre, radius, rng); break;
                case Landmark.Crystals: BuildCrystals(centre, radius, wash, rng); break;
                case Landmark.Dunes: BuildDunes(centre, radius, rng); break;
                case Landmark.Islets: BuildHill(centre, radius * 0.8f, rng); BuildIslets(shape, rng); break;
                case Landmark.Hill: BuildHill(centre, radius, rng); break;
            }
            if (Time.realtimeSinceStartup - frameStart > frameBudget) { yield return null; if (this == null) yield break; }

            BuildFireflies();
            foreach (var t in _rise) t.gameObject.SetActive(false);
            SetSea(0f);
        }

        /// <summary>0..1: the boats, ripples and floes come with the sea sheet as it folds up.</summary>
        public void SetSea(float k)
        {
            var shown = k > 0.6f ? 1f : 0f;
            if (Mathf.Approximately(shown, _seaShown)) return;
            _seaShown = shown;
            foreach (var t in _seaPieces) if (t != null) t.gameObject.SetActive(shown > 0f);
        }

        /// <summary>Seconds since the landmark started to rise: each tier, spire or dune pops up a beat after the last.</summary>
        public void Reveal(float seconds)
        {
            if (Mathf.Approximately(seconds, _revealed)) return;
            _revealed = seconds;
            for (var i = 0; i < _rise.Count; i++)
            {
                var t = _rise[i];
                if (t == null) continue;
                var x = Mathf.Clamp01((seconds - i * RevealStagger) / RevealPiece);
                t.gameObject.SetActive(x > 0f);
                if (x <= 0f) continue;
                var s = _riseScale[i];
                var spread = Mathf.Lerp(0.55f, 1f, 1f - (1f - x) * (1f - x) * (1f - x));
                t.localScale = new Vector3(s.x * spread, s.y * Mathf.Max(0.0001f, Back(x)), s.z * spread);
            }
            _live = seconds >= RevealDuration;
        }

        /// <summary>How long the whole landmark takes to rise.</summary>
        public float RevealDuration => RevealPiece + RevealStagger * Mathf.Max(0, _rise.Count - 1);

        // A pool of lantern light is a stack of see-through discs, each smaller than the one under it, whose opacities
        // add up to a soft falloff (GlowPool): bright at the lantern, gone at the rim, never a flat patch of tan.
        private const int PoolLayers = 6;
        private const float PoolPeak = 0.62f;
        private const float PoolLayerGap = 0.00012f;
        private static readonly float[] PoolDiameters = new float[PoolLayers];
        private static readonly float[] PoolAlphas = new float[PoolLayers];
        private readonly List<float> _poolAlpha = new List<float>();

        /// <summary>A warm pool of lantern light on the ground around a lit building, shown only at night.</summary>
        public void AddLightPool(Vector3 local, float diameter)
        {
            var material = FolioMaterials.SeeThrough;
            if (material == null) return;
            GlowPool.Layers(PoolLayers, PoolPeak, PoolDiameters, PoolAlphas);
            var holder = new GameObject("Light pool").transform;
            holder.SetParent(transform, false);
            holder.localPosition = local + Vector3.up * 0.0005f;
            for (var i = 0; i < PoolLayers; i++)
            {
                var layer = Piece("Light", PaperMeshes.Blot, holder, material, new Color(FolioPalette.Glow.r, FolioPalette.Glow.g, FolioPalette.Glow.b, 0f), false);
                var d = diameter * PoolDiameters[i];
                // Each smaller disc a hair above the one under it, turned a little so the blots' wobbles don't line up.
                layer.localPosition = Vector3.up * (PoolLayerGap * i);
                layer.localRotation = Quaternion.Euler(0f, 47f * i, 0f);
                layer.localScale = new Vector3(d, 0.0002f, d);
                var r = layer.GetComponent<Renderer>();
                r.receiveShadows = false;
                SetGlow(r, 1.2f);
                layer.gameObject.SetActive(false);
                _pools.Add(r);
                _poolAlpha.Add(PoolAlphas[i]);
            }
            _poolNight = -1f;
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, Worldsmith.Core.Design.Motion.MaxDeltaTime);
            var time = Time.time;
            AnimateSea(time);
            if (_volcano && _live) AnimateSmoke(dt, time);
            if (_shards.Count > 0 && _live) Sing(time);
            Night();
        }

        // ---- the sheet around the island ----------------------------------------------------------

        private void BuildShore(IslandShape shape, IList<Color> wash, System.Random rng)
        {
            var seaY = IslandBuilder.SeaY;
            var rock = shape.LayerRing(0);
            var material = FolioMaterials.SeeThrough;
            if (shape.Shore == Shore.Sea && material != null)
            {
                // Foam lines that leave the coast and fade, one after another. They never spread past the sea's own
                // edge, where they would hang in the air beside the island as loose white loops.
                var mesh = Own(PaperMeshes.SheetOutline(rock, 0.972f, -0.5f, 0.5f));
                var room = float.MaxValue;
                for (var i = 0; i < rock.Length && i < shape.Sea.Length; i++)
                    if (rock[i] > 1e-4f) room = Mathf.Min(room, shape.Sea[i] / rock[i]);
                _rippleReach = Mathf.Clamp(room - 1f - 0.012f, 0f, 0.085f);
                for (var i = 0; i < _ripple.Length; i++)
                {
                    var t = Piece("Ripple", mesh, transform, material, new Color(1f, 1f, 1f, 0f), false);
                    t.localPosition = new Vector3(0f, seaY + 0.0003f + i * 0.00005f, 0f);
                    t.localScale = new Vector3(_size, 0.0002f, _size);
                    _ripple[i] = t;
                    _rippleRenderer[i] = t.GetComponent<Renderer>();
                    _seaPieces.Add(t);
                }
            }
            else if (shape.Shore == Shore.Sand && material != null)
            {
                // Wind lines drawn in the sand around the island; they stay still.
                var line = Color.Lerp(FolioPalette.Glow, FolioPalette.Ink, 0.35f);
                line.a = 0.4f;
                var mesh = Own(PaperMeshes.SheetOutline(rock, 0.985f, -0.5f, 0.5f));
                for (var i = 0; i < 3; i++)
                {
                    var t = Piece("Wind line", mesh, transform, material, line, false);
                    t.localPosition = new Vector3(0f, seaY + 0.0003f, 0f);
                    var k = 1.035f + i * 0.03f;
                    t.localScale = new Vector3(_size * k, 0.0002f, _size * k);
                    _seaPieces.Add(t);
                }
            }
            else if (shape.Shore == Shore.Ice)
            {
                // Floes: flat white paper scraps on the cold sea.
                for (var i = 0; i < 8; i++)
                {
                    var a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    var r = Mathf.Lerp(IslandShape.RadiusAt(rock, a), IslandShape.RadiusAt(shape.Sea, a), 0.55f) * _size;
                    var t = Piece("Floe", PaperMeshes.Stone, transform, _paper, Color.Lerp(FolioPalette.Paper, Color.white, 0.5f), false);
                    var size = Mathf.Lerp(0.006f, 0.011f, (float)rng.NextDouble());
                    t.localPosition = new Vector3(Mathf.Cos(a) * r, seaY, Mathf.Sin(a) * r);
                    t.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 60f, 0f);
                    t.localScale = new Vector3(size, 0.0012f, size * 0.8f);
                    _seaPieces.Add(t);
                }
            }

            // Paper boats off the dock (or spread around the island), hulls in the world's washes.
            for (var i = 0; i < shape.Boats; i++)
            {
                float a;
                if (!float.IsNaN(shape.Harbour)) a = shape.Harbour + (i == 0 ? 0f : (i % 2 == 1 ? 1f : -1f) * (0.32f + 0.3f * ((i - 1) / 2)));
                else a = (i + (float)rng.NextDouble() * 0.5f) * Mathf.PI * 2f / shape.Boats;
                var hull = Color.Lerp(FolioPalette.Paper, wash[i % wash.Count], 0.4f);
                var t = Piece("Boat", PaperMeshes.Boat, transform, _paper, hull, false);
                t.localScale = Vector3.one * 0.022f;
                _boats.Add(t);
                _boatAngle.Add(a);
                _seaPieces.Add(t);
            }
        }

        private void AnimateSea(float time)
        {
            if (_seaShown <= 0f) return;
            if (_rippleRenderer[0] != null)
            {
                for (var i = 0; i < _ripple.Length; i++)
                {
                    var phase = Mathf.Repeat(time / RippleSeconds + i / (float)_ripple.Length, 1f);
                    var k = 1f + _rippleReach * (1f - (1f - phase) * (1f - phase));
                    _ripple[i].localScale = new Vector3(_size * k, 0.0002f, _size * k);
                    var alpha = 0.6f * (1f - phase) * Mathf.Clamp01(phase / 0.12f);
                    Tint(_rippleRenderer[i], new Color(1f, 1f, 1f, alpha));
                }
            }
            for (var i = 0; i < _boats.Count; i++)
            {
                var t = _boats[i];
                if (t == null) continue;
                var a = _boatAngle[i] + 0.06f * Mathf.Sin(time * 0.09f + i * 2.1f);
                var r = Mathf.Lerp(IslandShape.RadiusAt(_rock, a), IslandShape.RadiusAt(_shape.Sea, a), 0.5f) * _size;
                var bob = 0.0011f * Mathf.Sin(time * 1.6f + i * 1.3f);
                t.localPosition = new Vector3(Mathf.Cos(a) * r, IslandBuilder.SeaY - 0.0012f + bob, Mathf.Sin(a) * r);
                var yaw = -(a * Mathf.Rad2Deg + 90f);
                t.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(4f * Mathf.Sin(time * 1.3f + i), 0f, 3f * Mathf.Sin(time * 0.9f + i * 0.7f));
            }
        }

        // ---- landmarks ----------------------------------------------------------------------------

        private void BuildVolcano(Vector3 centre, float radius, System.Random rng)
        {
            // A tapered paper cone of ragged contour terraces, green at the foot, through ochre scree, to ash grey and a
            // dark notched crater lip with lava glowing inside. Its silhouette reads as a volcano from every side.
            var colours = new[]
            {
                Color.Lerp(FolioPalette.Ok, FolioPalette.PaperShade, 0.3f),
                Color.Lerp(Color.Lerp(FolioPalette.Ok, FolioPalette.Glow, 0.3f), FolioPalette.Ink, 0.12f),
                Color.Lerp(FolioPalette.Glow, FolioPalette.Ink, 0.32f),
                Color.Lerp(FolioPalette.PaperShade, FolioPalette.InkDim, 0.45f),
                Color.Lerp(FolioPalette.InkDim, FolioPalette.PaperShade, 0.25f),
                Color.Lerp(FolioPalette.InkDim, FolioPalette.Ink, 0.3f),
            };
            var rimColour = Color.Lerp(FolioPalette.Ink, FolioPalette.InkDim, 0.35f);
            TaperedCone("Volcano", centre, radius, VolcanoHeight, colours, VolcanoCurve, VolcanoTop, rng, out var floorY, out var crown, out var mouth);

            // The rim: a ring of card round the crater, notched in three places where lava has spilled over.
            var segments = mouth.Length;
            var outerBottom = new Vector2[segments];
            var outerTop = new Vector2[segments];
            var innerTop = new Vector2[segments];
            var innerBottom = new Vector2[segments];
            var height = new float[segments];
            var rimHeight = VolcanoHeight / 7f;
            float n1 = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                var m = mouth[i];
                outerBottom[i] = m * 0.97f;
                outerTop[i] = m * 0.86f;
                innerTop[i] = m * 0.58f;
                innerBottom[i] = m * 0.42f;
                // Three soft notches and a little ragged cut along the whole lip.
                var notch = 0f;
                for (var k = 0; k < 3; k++)
                {
                    var d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, (n1 + k * 2.2f) * Mathf.Rad2Deg) / 24f;
                    notch = Mathf.Max(notch, Mathf.Exp(-d * d));
                }
                height[i] = rimHeight * (1f - 0.45f * notch + 0.12f * ((float)rng.NextDouble() - 0.5f));
            }
            var rim = Piece("Crater rim", Own(PaperMeshes.CraterRim(outerBottom, outerTop, innerTop, innerBottom, height, 0f, Vector2.zero)),
                            transform, _paper, rimColour, true);
            rim.localPosition = crown + Vector3.up * floorY;
            SetHatch(rim.GetComponent<Renderer>(), ConeHatch);
            Rise(rim);

            // Lava on the crater floor: it lights itself, day and night, and throbs with the eruption.
            var lavaSize = 0f;
            for (var i = 0; i < segments; i++) lavaSize += innerBottom[i].magnitude;
            lavaSize = 2f * lavaSize / segments * 0.96f;
            var lava = Piece("Lava", PaperMeshes.Blot, transform, _paper, Color.Lerp(FolioPalette.Accent, FolioPalette.Glow, 0.3f), false);
            lava.localPosition = crown + Vector3.up * (floorY + 0.0004f);
            lava.localScale = new Vector3(lavaSize, 0.0006f, lavaSize);
            _lava = lava.GetComponent<Renderer>();
            SetGlow(_lava, 1.6f);
            SetEmission(_lava, 0.7f);
            Rise(lava);

            _volcano = true;
            _crater = crown + Vector3.up * (floorY + rimHeight + 0.003f);
            for (var i = 0; i < PuffCount; i++)
            {
                var p = Piece("Smoke", PaperMeshes.Blot, transform, _paper, FolioPalette.Paper, false);
                // Its outline as a collider on a child in SmokeLayer, carried, turned and scaled with the puff, and gone
                // with it when it folds away.
                var sight = new GameObject(SmokeSightName) { layer = SmokeLayer };
                sight.transform.SetParent(p, false);
                var mc = sight.AddComponent<MeshCollider>();
                mc.convex = true;
                mc.sharedMesh = PaperMeshes.Blot;
                p.gameObject.SetActive(false);
                _puff[i] = p;
                _puffRenderer[i] = p.GetComponent<Renderer>();
                _puffAge[i] = -1f;
            }
            _ash = MakeAsh();
        }

        /// <summary>The volcano's height above the island's top sheet, to the crater floor (the lip stands a seventh higher).</summary>
        public const float VolcanoHeight = 0.07f;
        // The cone's profile: how concave it is, and the crater mouth as a fraction of the foot's radius.
        private const float VolcanoCurve = 1.6f, VolcanoTop = 0.27f;
        private const float PeakHeight = 0.075f, PeakCurve = 1.25f, PeakTop = 0.07f;

        /// <summary>
        /// About how high the landmark's slopes stand above the island's top sheet at a point (island-local metres), for
        /// rain to land on: the volcano's and the peak's cones (to the crater floor), 0 elsewhere. Ignores the small
        /// lean of the crown and the ragged cut.
        /// </summary>
        public static float LandmarkHeightAt(IslandShape shape, float islandSize, float x, float z)
        {
            if (shape == null) return 0f;
            float h, curve, top;
            switch (shape.Landmark)
            {
                case Landmark.Volcano: h = VolcanoHeight; curve = VolcanoCurve; top = VolcanoTop; break;
                case Landmark.Peak: h = PeakHeight; curve = PeakCurve; top = PeakTop; break;
                default: return 0f;
            }
            var radius = shape.LandmarkRadius * islandSize;
            if (radius <= 1e-5f) return 0f;
            var dx = x - shape.LandmarkX * islandSize;
            var dz = z - shape.LandmarkZ * islandSize;
            var r = Mathf.Sqrt(dx * dx + dz * dz) / radius;
            if (r >= 1f) return 0f;
            if (r <= top) return h;
            // Invert the profile r = top + (1 - top) * (1 - u)^curve for u, the height fraction.
            var u = 1f - Mathf.Pow((r - top) / (1f - top), 1f / curve);
            return h * Mathf.Clamp01(u);
        }

        private void BuildPeak(Vector3 centre, float radius, System.Random rng)
        {
            var rockA = Color.Lerp(FolioPalette.InkDim, FolioPalette.Night, 0.35f);
            var rockB = Color.Lerp(FolioPalette.InkDim, FolioPalette.PaperShade, 0.3f);
            var snow = Color.Lerp(FolioPalette.Paper, Color.white, 0.6f);
            var colours = new[] { Color.Lerp(FolioPalette.Ok, FolioPalette.InkDim, 0.5f), rockA, rockB, rockA, snow, snow };
            TaperedCone("Peak", centre, radius, PeakHeight, colours, PeakCurve, PeakTop, rng, out _, out _, out _);
        }

        private void BuildHill(Vector3 centre, float radius, System.Random rng)
        {
            var colours = new[]
            {
                Color.Lerp(FolioPalette.Ok, FolioPalette.PaperShade, 0.45f),
                Color.Lerp(FolioPalette.Ok, FolioPalette.Paper, 0.25f),
                Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.15f),
            };
            var top = Terraces("Hill", centre, radius, new[] { 1f, 0.7f, 0.42f }, 0.008f, colours, rng, out var crown);
            // A small grove on the crown.
            for (var i = 0; i < 3; i++)
            {
                var a = i * 2.1f + (float)rng.NextDouble();
                var off = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.18f;
                var h = Mathf.Lerp(0.02f, 0.03f, (float)rng.NextDouble());
                var tree = Piece("Pine", PaperMeshes.Pine, transform, _paper, Color.Lerp(FolioPalette.Ok, FolioPalette.Ink, 0.2f + 0.1f * i), false);
                tree.localPosition = crown + off + Vector3.up * top;
                tree.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                tree.localScale = new Vector3(h * 0.72f, h, h * 0.72f);
                Rise(tree);
            }
        }

        private void BuildCrystals(Vector3 centre, float radius, IList<Color> wash, System.Random rng)
        {
            Terraces("Crystal bed", centre, radius, new[] { 1f }, 0.004f, new[] { Color.Lerp(FolioPalette.Night, FolioPalette.InkDim, 0.45f) }, rng, out _, SoftHatch);
            var hues = new[] { new Color(0.56f, 0.80f, 0.86f), new Color(0.74f, 0.70f, 0.93f), new Color(0.86f, 0.94f, 0.97f) };
            var count = 7;
            for (var i = 0; i < count; i++)
            {
                // The tallest in the middle, smaller ones leaning out around it.
                var a = (float)rng.NextDouble() * Mathf.PI * 2f;
                var d = i == 0 ? 0f : Mathf.Lerp(0.25f, 0.65f, (float)rng.NextDouble()) * radius;
                var off = new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                var h = i == 0 ? 0.08f : Mathf.Lerp(0.028f, 0.06f, (float)rng.NextDouble()) * (1f - 0.4f * d / Mathf.Max(radius, 1e-4f));
                var w = h * Mathf.Lerp(0.17f, 0.24f, (float)rng.NextDouble());
                var colour = Color.Lerp(hues[i % hues.Length], wash[i % wash.Count], 0.12f);
                var spire = Piece("Spire", PaperMeshes.Spire, transform, _paper, colour, true);
                spire.localPosition = centre + off + Vector3.up * 0.003f;
                var lean = i == 0 ? 0f : Mathf.Lerp(6f, 16f, (float)rng.NextDouble());
                spire.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a))) * Quaternion.Euler(lean, (float)rng.NextDouble() * 60f, 0f);
                spire.localScale = new Vector3(w, h, w);
                // Crystals hold a little light after dark; their shaded facets are hatched lightly.
                SetGlow(spire.GetComponent<Renderer>(), 0.45f);
                SetHatch(spire.GetComponent<Renderer>(), SoftHatch);
                Rise(spire);
                // Each sings a beat after the one nearer the middle, so the swell runs outward across the bed.
                _shards.Add(spire.GetComponent<Renderer>());
                _shardPhase.Add(d / Mathf.Max(radius, 1e-4f) * 1.6f + i * 0.35f);
                _shardOut.Add(d / Mathf.Max(radius, 1e-4f));
            }
        }

        private void BuildDunes(Vector3 centre, float radius, System.Random rng)
        {
            var wind = (float)rng.NextDouble() * Mathf.PI;
            var across = new Vector3(-Mathf.Sin(wind), 0f, Mathf.Cos(wind));
            var sand = new[]
            {
                Color.Lerp(FolioPalette.Glow, FolioPalette.PaperShade, 0.5f),
                Color.Lerp(FolioPalette.Glow, FolioPalette.Paper, 0.45f),
                Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.25f),
            };
            for (var d = 0; d < 3; d++)
            {
                var size = radius * (d == 0 ? 0.62f : 0.46f);
                var at = centre + across * ((d - 1) * radius * 0.55f) + new Vector3(Mathf.Cos(wind), 0f, Mathf.Sin(wind)) * (((float)rng.NextDouble() - 0.5f) * radius * 0.4f);
                var ring = new float[48];
                for (var i = 0; i < ring.Length; i++)
                {
                    var a = i * Mathf.PI * 2f / ring.Length - wind;
                    // A long dune with a crescent bite on its lee side.
                    var e = 1f / Mathf.Sqrt(Mathf.Pow(Mathf.Cos(a), 2f) + Mathf.Pow(Mathf.Sin(a) / 0.42f, 2f));
                    ring[i] = e * (1f - 0.12f * Mathf.Max(0f, Mathf.Sin(a)) + 0.04f * Mathf.Sin(5f * a + d));
                }
                for (var k = 0; k < 3; k++)
                {
                    var mesh = Own(PaperMeshes.Sheet(ring, 0f, 0f, size * (1f - k * 0.3f), 0f, 0.0045f));
                    var sheet = Piece("Dune", mesh, transform, _paper, sand[k], true);
                    sheet.localPosition = at + Vector3.up * (k * 0.0045f) - across * (k * size * 0.05f);
                    SetHatch(sheet.GetComponent<Renderer>(), SoftHatch);
                    Rise(sheet);
                }
            }
        }

        private void BuildIslets(IslandShape shape, System.Random rng)
        {
            var rock = shape.LayerRing(0);
            for (var i = 0; i < 3; i++)
            {
                var a = (i + 0.5f + (float)rng.NextDouble() * 0.4f) * Mathf.PI * 2f / 3f + (float.IsNaN(shape.Harbour) ? 0f : shape.Harbour + 0.8f);
                var r = Mathf.Lerp(IslandShape.RadiusAt(rock, a), IslandShape.RadiusAt(shape.Sea, a), 0.6f) * _size;
                var at = new Vector3(Mathf.Cos(a) * r, IslandBuilder.SeaY, Mathf.Sin(a) * r);
                var size = Mathf.Lerp(0.006f, 0.009f, (float)rng.NextDouble());
                var baseRock = Piece("Islet", PaperMeshes.Stone, transform, _paper, Color.Lerp(FolioPalette.InkDim, FolioPalette.PaperShade, 0.3f), false);
                baseRock.localPosition = at;
                baseRock.localScale = new Vector3(size, 0.004f, size * 0.85f);
                _seaPieces.Add(baseRock);
                var green = Piece("Islet top", PaperMeshes.Stone, transform, _paper, Color.Lerp(FolioPalette.Ok, FolioPalette.Paper, 0.3f), false);
                green.localPosition = at + Vector3.up * 0.004f;
                green.localScale = new Vector3(size * 0.7f, 0.002f, size * 0.6f);
                _seaPieces.Add(green);
            }
        }

        /// <summary>
        /// Stacked paper sheets, each a smaller wobbly ring leaning a little one way, like a contour model.
        /// Returns the height of the top sheet above the base, and in <paramref name="crown"/> the top sheet's centre.
        /// </summary>
        private float Terraces(string name, Vector3 centre, float radius, float[] fractions, float tierHeight, Color[] colours, System.Random rng, out Vector3 crown,
                               float hatch = HillHatch)
        {
            float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f, p3 = (float)rng.NextDouble() * 6.28f;
            var ring = new float[48];
            for (var i = 0; i < ring.Length; i++)
            {
                var a = i * Mathf.PI * 2f / ring.Length;
                ring[i] = 1f + 0.09f * Mathf.Sin(3f * a + p1) + 0.06f * Mathf.Sin(5f * a + p2) + 0.03f * Mathf.Sin(8f * a + p3);
            }
            var leanAngle = (float)rng.NextDouble() * Mathf.PI * 2f;
            var lean = new Vector3(Mathf.Cos(leanAngle), 0f, Mathf.Sin(leanAngle)) * radius * 0.05f;
            crown = centre;
            for (var k = 0; k < fractions.Length; k++)
            {
                var drift = lean * k;
                var mesh = Own(PaperMeshes.Sheet(ring, drift.x, drift.z, radius * fractions[k], 0f, tierHeight));
                var tier = Piece(name, mesh, transform, _paper, colours[Mathf.Min(k, colours.Length - 1)], true);
                tier.localPosition = centre + Vector3.up * (k * tierHeight);
                SetHatch(tier.GetComponent<Renderer>(), hatch);
                Rise(tier);
                crown = centre + drift;
            }
            return fractions.Length * tierHeight;
        }

        /// <summary>
        /// A cone of tapered, ragged contour terraces (one per colour): each tier's walls slope inward, its top is a little
        /// wider than the next tier's foot so a narrow ledge shows, and every tier has its own hand-cut outline, so the
        /// cone never reads as stacked drums. The profile is concave (gentle at the foot, steep near the top), like a real
        /// strato-volcano. Gives back the cone's height (<paramref name="topY"/>), the crown's centre at the cone's foot
        /// height (the top drifts a little to one side) and the top ring relative to the crown (<paramref name="mouth"/>).
        /// </summary>
        private void TaperedCone(string name, Vector3 centre, float radius, float height, Color[] colours, float curve, float topFraction,
                                      System.Random rng, out float topY, out Vector3 crown, out Vector2[] mouth)
        {
            const int segments = 40;
            var tiers = colours.Length;
            float p1 = (float)rng.NextDouble() * 6.28f, p2 = (float)rng.NextDouble() * 6.28f;
            var shapeRing = new float[segments];
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                // Nearly round overall, with a gentle lobe or two: never the rounded square of a soft box.
                shapeRing[i] = 1f + 0.05f * Mathf.Sin(2f * a + p1) + 0.04f * Mathf.Sin(3f * a + p2);
            }
            var leanAngle = (float)rng.NextDouble() * Mathf.PI * 2f;
            var lean = new Vector2(Mathf.Cos(leanAngle), Mathf.Sin(leanAngle)) * radius * 0.08f;
            var tierHeight = height / tiers;
            float ProfileAt(float u) => radius * (topFraction + (1f - topFraction) * Mathf.Pow(Mathf.Clamp01(1f - u), curve));

            var bottom = new Vector2[segments];
            var top = new Vector2[segments];
            mouth = new Vector2[segments];
            crown = centre;
            for (var k = 0; k < tiers; k++)
            {
                float u0 = k / (float)tiers, u1 = (k + 1) / (float)tiers;
                var rb = ProfileAt(u0) * (k == 0 ? 1f : 0.93f);
                var rt = ProfileAt(u1);
                // The drift of each tier's foot and top, relative to the tier's own origin (its foot's drift).
                var footDrift = lean * u0;
                var topDrift = lean * u1 - footDrift;
                // A ragged cut of its own for every tier: a few quick waves and a nick here and there.
                float q1 = (float)rng.NextDouble() * 6.28f, q2 = (float)rng.NextDouble() * 6.28f;
                for (var i = 0; i < segments; i++)
                {
                    var a = i * Mathf.PI * 2f / segments;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var ragged = shapeRing[i] * (1f + 0.035f * Mathf.Sin(7f * a + q1) + 0.025f * Mathf.Sin(11f * a + q2)
                                                 + 0.03f * ((float)rng.NextDouble() - 0.5f));
                    bottom[i] = dir * (rb * ragged);
                    top[i] = topDrift + dir * (rt * ragged);
                }
                var mesh = Own(PaperMeshes.Frustum(bottom, top, 0f, tierHeight, Vector2.zero, topDrift));
                var tier = Piece(name, mesh, transform, _paper, colours[k], true);
                tier.localPosition = centre + new Vector3(footDrift.x, k * tierHeight, footDrift.y);
                SetHatch(tier.GetComponent<Renderer>(), ConeHatch);
                Rise(tier);
                if (k == tiers - 1)
                {
                    crown = centre + new Vector3(lean.x, 0f, lean.y);
                    for (var i = 0; i < segments; i++) mouth[i] = top[i] - topDrift;
                }
            }
            topY = height;
        }

        // ---- smoke and ash ------------------------------------------------------------------------

        private float Eruption()
        {
            var clock = _director != null && _director.Simulation != null ? _director.Simulation.Clock : 32f;
            return IslandShape.Eruption(_world, clock);
        }

        // A puff's life (seconds), size (metres across) and rise (metres a second), calm and erupting, and how far each is
        // spread at random above that (size and the rest); where it starts round the crater's middle; how it drifts
        // downwind, sways and comes toward the front as it rises; and how much it swells over its life.
        private const float PuffLifeCalm = 3.2f, PuffLifeErupting = 4.6f, PuffSizeCalm = 0.011f, PuffSizeErupting = 0.03f;
        private const float PuffRiseCalm = 0.011f, PuffRiseErupting = 0.032f, PuffSpread = 1.15f, PuffSizeSpread = 1.2f;
        private const float PuffJitter = 0.002f, PuffDrift = 0.004f, PuffSway = 0.0015f, PuffToward = 0.0015f, PuffSwell = 0.6f;

        /// <summary>
        /// The room the volcano's smoke can take over the next puffs' lives, as a box in this transform's space: from the
        /// crater up as high as the tallest puff can rise, downwind as far as it can drift, and half the widest puff
        /// round all of that (a puff turns to face the eye, so it is as wide every way). False with no volcano, or before
        /// it smokes. Round 12's film hung the faith answer over the volcano where a puff was not yet, and 0.8 s into the
        /// read the slip leapt 40% of the frame to get out of the puff's way: a slip looks at where the smoke will be
        /// (VillagerView), not only where it is, when it picks its side.
        /// </summary>
        public bool PlumeBox(out Bounds box)
        {
            box = default;
            if (!_volcano || !_live) return false;
            var e = Mathf.Clamp01(Eruption());
            var life = Mathf.Lerp(PuffLifeCalm, PuffLifeErupting, e) * PuffSpread;
            var rise = Mathf.Lerp(PuffRiseCalm, PuffRiseErupting, e) * PuffSpread * life;
            var half = Mathf.Lerp(PuffSizeCalm, PuffSizeErupting, e) * PuffSizeSpread * (1f + PuffSwell) * 0.54f; // the blot's wobble
            var min = _crater + new Vector3(-PuffJitter - PuffSway - half, -half, -PuffJitter - half);
            var max = _crater + new Vector3(PuffJitter + PuffSway + PuffDrift * life + half, rise + half, PuffJitter + PuffToward * life + half);
            box = new Bounds((min + max) * 0.5f, max - min);
            return true;
        }

        private void AnimateSmoke(float dt, float time)
        {
            var e = Eruption();
            // A sleeping volcano breathes a thin white thread; an erupting one pours dark smoke.
            _nextPuff -= dt;
            if (_nextPuff <= 0f)
            {
                _nextPuff = Mathf.Lerp(1.5f, 0.28f, e);
                for (var i = 0; i < PuffCount; i++)
                {
                    if (_puffAge[i] >= 0f) continue;
                    _puffAge[i] = 0f;
                    _puffLife[i] = Mathf.Lerp(PuffLifeCalm, PuffLifeErupting, e) * Random.Range(0.85f, PuffSpread);
                    _puffSize[i] = Mathf.Lerp(PuffSizeCalm, PuffSizeErupting, e) * Random.Range(0.8f, PuffSizeSpread);
                    _puffRise[i] = Mathf.Lerp(PuffRiseCalm, PuffRiseErupting, e) * Random.Range(0.85f, PuffSpread);
                    _puffFrom[i] = _crater + new Vector3(Random.Range(-PuffJitter, PuffJitter), 0f, Random.Range(-PuffJitter, PuffJitter));
                    var dark = Color.Lerp(FolioPalette.InkDim, FolioPalette.Ink, 0.35f);
                    Tint(_puffRenderer[i], Color.Lerp(FolioPalette.Paper, dark, Mathf.Clamp01(e * 0.85f + Random.Range(-0.08f, 0.08f))));
                    _puff[i].gameObject.SetActive(true);
                    break;
                }
            }

            var cam = Camera.main;
            for (var i = 0; i < PuffCount; i++)
            {
                if (_puffAge[i] < 0f) continue;
                _puffAge[i] += dt;
                var u = _puffAge[i] / _puffLife[i];
                if (u >= 1f)
                {
                    _puffAge[i] = -1f;
                    _puff[i].gameObject.SetActive(false);
                    continue;
                }
                var t = _puff[i];
                var age = _puffAge[i];
                // Rises, drifts downwind, swells quickly, then shrinks away (paper can't fade, it folds).
                t.localPosition = _puffFrom[i] + new Vector3(PuffDrift * age + PuffSway * Mathf.Sin(age * 2f + i), _puffRise[i] * age, PuffToward * age);
                var grow = 1f - (1f - Mathf.Clamp01(u * 3f)) * (1f - Mathf.Clamp01(u * 3f));
                var shrink = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, u));
                var size = _puffSize[i] * (0.35f + 0.65f * grow) * shrink * (1f + PuffSwell * u);
                t.localScale = new Vector3(size, 0.0012f, size);
                if (cam != null)
                {
                    var toCam = cam.transform.position - t.position;
                    if (toCam.sqrMagnitude > 1e-6f) t.rotation = Quaternion.FromToRotation(Vector3.up, toCam);
                }
            }

            if (_ash != null)
            {
                var rate = e > 0.3f ? 70f * (e - 0.3f) / 0.7f : 0f;
                if (Mathf.Abs(rate - _ashRate) > 0.5f)
                {
                    _ashRate = rate;
                    var emission = _ash.emission;
                    emission.rateOverTime = rate;
                    if (rate > 0f && !_ash.isPlaying) _ash.Play();
                }
            }
            if (_lava != null)
            {
                // The lava brightens with the eruption, a slow throb.
                var throb = Mathf.Sin(time * (2f + 4f * e));
                SetGlow(_lava, 1.2f + 1.3f * e + 0.25f * throb);
                SetEmission(_lava, 0.55f + 0.9f * e + 0.15f * throb);
            }
        }

        /// <summary>Ash: small dark paper scraps drifting down over the whole island, landing on its top sheet.</summary>
        private ParticleSystem MakeAsh()
        {
            var material = FolioMaterials.ParticleScraps;
            if (material == null) return null;
            var go = new GameObject("Ash");
            go.transform.SetParent(transform, false);
            const float height = 0.13f, fall = 0.045f;
            go.transform.localPosition = new Vector3(0f, IslandBuilder.SurfaceY + height, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startLifetime = height / fall;
            main.startSize = 0.0022f;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(FolioPalette.Ink, FolioPalette.InkDim, 0.3f), Color.Lerp(FolioPalette.InkDim, FolioPalette.PaperShade, 0.3f));
            main.maxParticles = 160;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(_size * 0.85f, 0.001f, _size * 0.85f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0.002f, 0.009f);
            velocity.y = new ParticleSystem.MinMaxCurve(-fall * 1.05f, -fall * 0.95f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.003f, 0.003f);
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.separateAxes = true;
            rotation.x = new ParticleSystem.MinMaxCurve(-3f, 3f);
            rotation.y = new ParticleSystem.MinMaxCurve(-3f, 3f);
            rotation.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = PaperMeshes.Confetti;
            r.alignment = ParticleSystemRenderSpace.Local;
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        // ---- night --------------------------------------------------------------------------------

        private void BuildFireflies()
        {
            var material = FolioMaterials.ParticleLights;
            if (material == null) return;
            var go = new GameObject("Fireflies");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, IslandBuilder.SurfaceY + 0.03f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSpeed = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.0025f, 0.004f);
            main.startColor = new Color(FolioPalette.Glow.r, FolioPalette.Glow.g * 1.05f, FolioPalette.Glow.b * 0.8f, 1f);
            main.maxParticles = 30;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(_size * 0.8f, 0.04f, _size * 0.8f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.012f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.2f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.25f, 0.4f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0.2f, 0.8f), new GradientAlphaKey(0f, 1f) });
            colour.color = gradient;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _flies = ps;
        }

        private void Night()
        {
            var night = Shader.GetGlobalFloat(NightId);
            if (Mathf.Abs(night - _poolNight) > 0.01f)
            {
                _poolNight = night;
                var on = night > 0.02f;
                var c = FolioPalette.Glow;
                for (var i = 0; i < _pools.Count; i++)
                {
                    var pool = _pools[i];
                    if (pool == null) continue;
                    if (pool.gameObject.activeSelf != on) pool.gameObject.SetActive(on);
                    // Each layer's share of the falloff, all of it at full night: warm at the lantern, gone at the rim.
                    c.a = (i < _poolAlpha.Count ? _poolAlpha[i] : 0f) * night;
                    if (on) Tint(pool, c);
                }
            }
            if (_flies != null && _live)
            {
                var rate = night > 0.35f ? 9f * night : 0f;
                if (Mathf.Abs(rate - _fliesRate) > 0.25f)
                {
                    _fliesRate = rate;
                    var emission = _flies.emission;
                    emission.rateOverTime = rate;
                    if (rate > 0f && !_flies.isPlaying) _flies.Play();
                }
            }
        }

        // ---- helpers ------------------------------------------------------------------------------

        private void Rise(Transform t)
        {
            _rise.Add(t);
            _riseScale.Add(t.localScale);
        }

        private Mesh Own(Mesh mesh)
        {
            _owned.Add(mesh);
            return mesh;
        }

        private void OnDestroy()
        {
            foreach (var m in _owned) if (m != null) Destroy(m);
            _owned.Clear();
        }

        private static float Back(float x)
        {
            const float overshoot = 2.16f;
            x = Mathf.Clamp01(x);
            var u = x - 1f;
            return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
        }

        private static Transform Piece(string name, Mesh mesh, Transform parent, Material material, Color colour, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Tint(r, colour);
            return go.transform;
        }

        private static void Tint(Renderer r, Color c)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
        }

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");

        /// <summary>
        /// The crystals sing: each spire's own light (by day and night alike) swells and ebbs, softly, every
        /// CrystalSing.Period seconds, a little later the further it stands from the middle one; and for a few seconds after
        /// SingOut, the whole bed swells up toward CrystalSing.SwellMost, running out from the middle spire.
        /// </summary>
        private void Sing(float time)
        {
            for (var i = 0; i < _shards.Count; i++)
            {
                var r = _shards[i];
                if (r == null) continue;
                var out01 = i < _shardOut.Count ? _shardOut[i] : 0f;
                SetEmission(r, CrystalSing.Light(time, _shardPhase[i], time - _sungAt, out01));
            }
        }

        /// <summary>Whether this island has crystals that sing (the Glass Reef's spires).</summary>
        public bool Sings => _shards.Count > 0;

        /// <summary>
        /// The reef sings out once: every spire's light swells to CrystalSing.SwellMost over CrystalSing.SwellRise seconds,
        /// from the middle spire outward, holds, and gives back to the slow song. Round 12's film (V6, 1:31.0) couldn't see
        /// the slow song at all (the spires' brightness moved about 4% over the push in); the film sings it out at the push
        /// in's first frame, under a glass chime (FolioAudio.Glass). False, and nothing sings, on an island without crystals.
        /// </summary>
        public bool SingOut()
        {
            if (_shards.Count == 0) return false;
            _sungAt = Time.time;
            return true;
        }

        /// <summary>The middle spire's foot, in world space, where the song starts; the bed's own place without one.</summary>
        public Vector3 SongAt => _shards.Count > 0 && _shards[0] != null ? _shards[0].transform.position : transform.position;

        private static void SetEmission(Renderer r, float emission)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(EmissionId, emission);
            r.SetPropertyBlock(_block);
        }

        /// <summary>Ink hachures down a landmark piece's slopes (Paper.shader's _InkMarks.x), round its own vertical axis.</summary>
        private static void SetHatch(Renderer r, float hatch)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetVector(InkMarksId, new Vector4(hatch, 0f, 1f, 0f)); // hachures only: no folds, drawn whole
            r.SetPropertyBlock(_block);
        }

        private static void SetGlow(Renderer r, float glow)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(GlowId, glow);
            r.SetPropertyBlock(_block);
        }
    }
}
