using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// A small burst of paper flecks: a few tinted card triangles thrown out from a point, tumbling, slowing
    /// and shrinking away over half a second. For a whisper card landing in a villager and a gift set down.
    /// A handful of bursts are pooled and reused, so a burst allocates nothing once the pool exists.
    /// </summary>
    public sealed class PaperPuff : MonoBehaviour
    {
        public const float Seconds = 0.5f;
        private const int Flecks = 7;
        private const int PoolSize = 4;

        private static readonly PaperPuff[] Pool = new PaperPuff[PoolSize];
        private static int _next;
        private static Mesh _fleck;
        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly Transform[] _pieces = new Transform[Flecks];
        private readonly Renderer[] _renderers = new Renderer[Flecks];
        private readonly Vector3[] _velocity = new Vector3[Flecks];
        private readonly Vector3[] _spin = new Vector3[Flecks];
        private float _age = -1f;
        private float _size;
        private Vector3 _up;

        /// <summary>
        /// Throws a puff of paper flecks out from a point. <paramref name="size"/> is a fleck's width in metres;
        /// they fly about six times that far. The flecks are paper with a few in <paramref name="colour"/>.
        /// </summary>
        public static void At(Vector3 point, Vector3 up, Color colour, float size = 0.004f)
        {
            var puff = Pool[_next];
            if (puff == null)
            {
                puff = new GameObject("Paper puff").AddComponent<PaperPuff>();
                puff.Build();
                Pool[_next] = puff;
            }
            _next = (_next + 1) % PoolSize;
            puff.Play(point, up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up, colour, size);
        }

        private void Build()
        {
            for (var i = 0; i < Flecks; i++)
            {
                var go = new GameObject("Fleck");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Fleck;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = FolioMaterials.Paper;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _pieces[i] = go.transform;
                _renderers[i] = r;
            }
            gameObject.SetActive(false);
        }

        private void Play(Vector3 point, Vector3 up, Color colour, float size)
        {
            transform.position = point;
            _up = up;
            _size = size;
            _age = 0f;
            if (_block == null) _block = new MaterialPropertyBlock();
            var side = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var fore = Vector3.Cross(side, up);
            for (var i = 0; i < Flecks; i++)
            {
                var a = (i + Random.value * 0.6f) * Mathf.PI * 2f / Flecks;
                var outward = side * Mathf.Cos(a) + fore * Mathf.Sin(a);
                // Out and a little up, as if the paper burst open; each fleck gets its own speed and tumble.
                _velocity[i] = (outward * Random.Range(0.8f, 1.2f) + up * Random.Range(0.4f, 0.9f)) * size * 14f;
                _spin[i] = new Vector3(Random.Range(-720f, 720f), Random.Range(-720f, 720f), Random.Range(-720f, 720f));
                _pieces[i].localPosition = Vector3.zero;
                _pieces[i].localRotation = Random.rotation;
                _pieces[i].localScale = Vector3.one * size;
                _block.Clear();
                _block.SetColor(BaseColorId, i % 3 == 0 ? colour : Color.Lerp(FolioPalette.Paper, colour, 0.15f));
                _renderers[i].SetPropertyBlock(_block);
            }
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (_age < 0f) return;
            var dt = Mathf.Min(Time.deltaTime, 0.05f);
            _age += dt;
            if (_age >= Seconds) { _age = -1f; gameObject.SetActive(false); return; }
            var k = _age / Seconds;
            var drag = Mathf.Exp(-6f * dt);
            for (var i = 0; i < Flecks; i++)
            {
                _velocity[i] = _velocity[i] * drag - _up * (0.25f * dt); // slows quickly and settles a little
                var p = _pieces[i];
                p.localPosition += _velocity[i] * dt;
                p.localRotation *= Quaternion.Euler(_spin[i] * dt);
                p.localScale = Vector3.one * (_size * (1f - k * k));
            }
        }

        /// <summary>A small flat triangle of card, 1 unit across.</summary>
        private static Mesh Fleck => _fleck != null ? _fleck : (_fleck = PaperMeshes.Extrude(new[]
            { new Vector2(-0.5f, -0.4f), new Vector2(0.5f, -0.4f), new Vector2(0f, 0.5f) }, 0.12f));
    }
}
