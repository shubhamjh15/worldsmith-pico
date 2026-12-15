using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core.Design;

namespace Worldsmith.World
{
    /// <summary>
    /// The rainbow that sun after rain leaves over the island: six strips of matte card in a half circle, red outside
    /// to violet inside (RainbowArc.Bands), standing with their feet in the island top. The strips ink in one after
    /// another from the outside, each sweeping from one foot over the top to the other, hold while the villagers
    /// point at it, then fade. It is cut short, fading in a moment (RainbowArc.CutSeconds), as soon as dusk comes or
    /// the village's time is pulled forward past it (Sky, fed every frame by WeatherView). Like the rain cloud it is a
    /// paper prop: its face turns (about the vertical only, and slowly) toward the viewer, so it always reads as an arc and never as an edge.
    /// Each strip is one small mesh (a curved card with a thickness) whose vertices are moved while it sweeps in;
    /// nothing is allocated per frame once it is built.
    /// </summary>
    public sealed class RainbowView : MonoBehaviour
    {
        private const int Segments = 40;
        private const float Thickness = 0.0016f;
        // Each strip is this share of the outer radius wide, with a hair of a gap to the next, like cut strips laid side by side.
        private const float BandShare = 0.062f;
        private const float GapShare = 0.008f;
        private const float TurnDegreesPerSecond = 60f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private sealed class Strip
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public float Inner, Outer, Z;
            public float Drawn = -1f;
            public Color Colour;
        }

        private readonly List<Strip> _strips = new List<Strip>();
        private MaterialPropertyBlock _block;
        private float _started = -1f;
        private float _cutAt = -1f;            // seconds after the start when it was cut short, or -1
        private float _night;                  // how dark the island is now (Daylight's Night)
        private float _clock = float.NaN;      // the village clock now, hours (NaN: no village)
        private float _clockAtStart = float.NaN;
        private float _hoursPerSecond;         // the village's usual pace
        private float _opacityApplied = -1f;
        private bool _seeThrough;
        private Vector3 _up = Vector3.up;

        /// <summary>True from the moment it starts inking in until it has faded away.</summary>
        public bool Showing => _started >= 0f && !RainbowArc.Over(Time.time - _started, _cutAt);

        /// <summary>
        /// The sky it stands in: how dark the island is (Daylight's Night), the village clock in hours (NaN with no
        /// village) and the village's usual pace in hours a second. Dusk, or the clock running past the rainbow's life,
        /// cuts it short.
        /// </summary>
        public void Sky(float night, float villageClock, float hoursPerSecond)
        {
            _night = night;
            _clock = villageClock;
            _hoursPerSecond = hoursPerSecond;
        }

        /// <summary>The middle of the arc's feet, on the island top (world space).</summary>
        public Vector3 Foot => transform.position;

        /// <summary>The top of the arc (world space).</summary>
        public Vector3 Crown => transform.position + _up * OuterRadius;

        public float OuterRadius { get; private set; }

        /// <summary>
        /// Starts a rainbow standing at foot (the middle between its feet, on the island top), with the given outer
        /// radius, upright along up. A rainbow already showing starts over in the new place.
        /// </summary>
        public bool Show(Vector3 foot, Vector3 up, float outerRadius)
        {
            var paper = FolioMaterials.Paper;
            if (paper == null || outerRadius <= 0.01f) return false;
            _up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            if (_strips.Count == 0 || Mathf.Abs(outerRadius - OuterRadius) > 1e-4f) Build(outerRadius);
            transform.position = foot;
            transform.rotation = Facing(true);
            _started = Time.time;
            _cutAt = -1f;
            _clockAtStart = _clock;
            _opacityApplied = -1f;
            SetSeeThrough(false);
            foreach (var s in _strips) { s.Drawn = -1f; Sweep(s, 0f); }
            gameObject.SetActive(true);
            Apply(0f);
            return true;
        }

        private void Update()
        {
            if (_started < 0f) return;
            var t = Time.time - _started;
            if (_cutAt < 0f)
            {
                var hours = float.IsNaN(_clock) || float.IsNaN(_clockAtStart) ? 0f : _clock - _clockAtStart;
                if (RainbowArc.ShouldCut(_night, hours, _hoursPerSecond)) _cutAt = t;
            }
            if (RainbowArc.Over(t, _cutAt))
            {
                _started = -1f;
                gameObject.SetActive(false);
                return;
            }
            transform.rotation = Facing(false);
            Apply(t);
        }

        private void Apply(float t)
        {
            for (var i = 0; i < _strips.Count; i++) Sweep(_strips[i], RainbowArc.Drawn(i, t));
            var opacity = RainbowArc.Opacity(t, _cutAt);
            if (Mathf.Abs(opacity - _opacityApplied) < 0.004f) return;
            _opacityApplied = opacity;
            // Opaque card while it stands (it casts its shadow on the island); see-through paper only to fade.
            if (opacity < 0.999f) SetSeeThrough(true);
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var s in _strips)
            {
                var c = s.Colour;
                c.a = opacity;
                s.Renderer.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, c);
                s.Renderer.SetPropertyBlock(_block);
            }
        }

        /// <summary>Its face toward the viewer, turning about the vertical only; at once, or at a slow paper-prop pace.</summary>
        private Quaternion Facing(bool now)
        {
            var cam = Camera.main;
            if (cam == null) return transform.rotation;
            var to = Vector3.ProjectOnPlane(cam.transform.position - transform.position, _up);
            if (to.sqrMagnitude < 1e-6f) return transform.rotation;
            var goal = Quaternion.LookRotation(-to.normalized, _up);
            return now ? goal : Quaternion.RotateTowards(transform.rotation, goal, TurnDegreesPerSecond * Time.deltaTime);
        }

        private void SetSeeThrough(bool on)
        {
            if (_seeThrough == on && _strips.Count > 0 && _strips[0].Renderer.sharedMaterial != null) return;
            var material = on ? FolioMaterials.SeeThrough : FolioMaterials.Paper;
            if (material == null) return;
            _seeThrough = on;
            foreach (var s in _strips)
            {
                s.Renderer.sharedMaterial = material;
                s.Renderer.shadowCastingMode = on ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        private void Build(float outerRadius)
        {
            foreach (var s in _strips) { if (s.Mesh != null) Destroy(s.Mesh); if (s.Renderer != null) Destroy(s.Renderer.gameObject); }
            _strips.Clear();
            OuterRadius = outerRadius;
            var bands = RainbowArc.Bands;
            var band = outerRadius * BandShare;
            var gap = outerRadius * GapShare;
            for (var i = 0; i < bands.Length; i++)
            {
                var outer = outerRadius - i * (band + gap);
                var go = new GameObject($"Rainbow strip {i + 1}");
                go.transform.SetParent(transform, false);
                var mesh = new Mesh { name = go.name };
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = FolioMaterials.Paper;
                r.receiveShadows = true;
                var strip = new Strip
                {
                    Mesh = mesh, Renderer = r, Outer = outer, Inner = outer - band,
                    // Alternate strips sit a hair forward and back, so they read as separate cards laid edge to edge.
                    Z = (i % 2 == 0 ? 1f : -1f) * Thickness * 0.35f,
                    Colour = FolioPalette.Hex(bands[i], FolioPalette.Paper),
                };
                strip.Vertices = new Vector3[8 * (Segments + 1) + 8];
                strip.Normals = new Vector3[strip.Vertices.Length];
                Sweep(strip, 1f);
                mesh.SetVertices(strip.Vertices);
                mesh.SetNormals(strip.Normals);
                mesh.SetTriangles(Triangles(strip.Vertices, strip.Normals), 0);
                mesh.RecalculateBounds();
                _strips.Add(strip);
            }
        }

        /// <summary>
        /// Places a strip's vertices for a sweep of drawn (0 to 1) of its half circle, from the left foot over the top.
        /// Per segment: front inner and outer, back inner and outer, outer edge front and back, inner edge front and
        /// back; then the two end caps.
        /// </summary>
        private static void Sweep(Strip s, float drawn)
        {
            if (Mathf.Abs(drawn - s.Drawn) < 1e-4f) return;
            s.Drawn = drawn;
            var v = s.Vertices;
            var n = s.Normals;
            var hz = Thickness * 0.5f;
            // A hair of every strip is always there, so a strip just starting is a sliver, never a zero-area mesh.
            var sweep = Mathf.PI * Mathf.Max(0.002f, drawn);
            for (var k = 0; k <= Segments; k++)
            {
                var a = Mathf.PI - sweep * k / Segments;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                var inner = dir * s.Inner;
                var outer = dir * s.Outer;
                var b = k * 8;
                v[b + 0] = inner + new Vector3(0f, 0f, s.Z - hz); n[b + 0] = Vector3.back;
                v[b + 1] = outer + new Vector3(0f, 0f, s.Z - hz); n[b + 1] = Vector3.back;
                v[b + 2] = inner + new Vector3(0f, 0f, s.Z + hz); n[b + 2] = Vector3.forward;
                v[b + 3] = outer + new Vector3(0f, 0f, s.Z + hz); n[b + 3] = Vector3.forward;
                v[b + 4] = outer + new Vector3(0f, 0f, s.Z - hz); n[b + 4] = dir;
                v[b + 5] = outer + new Vector3(0f, 0f, s.Z + hz); n[b + 5] = dir;
                v[b + 6] = inner + new Vector3(0f, 0f, s.Z - hz); n[b + 6] = -dir;
                v[b + 7] = inner + new Vector3(0f, 0f, s.Z + hz); n[b + 7] = -dir;
            }
            // End caps: the cut ends of the strip, facing along it.
            var c = 8 * (Segments + 1);
            for (var e = 0; e < 2; e++)
            {
                var k = e == 0 ? 0 : Segments;
                var a = Mathf.PI - sweep * k / Segments;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                // The sweep runs toward (sin a, -cos a): the first cap faces back against it, the last along it.
                var along = e == 0 ? new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f) : new Vector3(Mathf.Sin(a), -Mathf.Cos(a), 0f);
                var o = c + e * 4;
                v[o + 0] = dir * s.Inner + new Vector3(0f, 0f, s.Z - hz);
                v[o + 1] = dir * s.Outer + new Vector3(0f, 0f, s.Z - hz);
                v[o + 2] = dir * s.Outer + new Vector3(0f, 0f, s.Z + hz);
                v[o + 3] = dir * s.Inner + new Vector3(0f, 0f, s.Z + hz);
                for (var j = 0; j < 4; j++) n[o + j] = along;
            }
            if (s.Mesh != null && s.Mesh.vertexCount == v.Length)
            {
                s.Mesh.SetVertices(v);
                s.Mesh.SetNormals(n);
                s.Mesh.RecalculateBounds();
            }
        }

        /// <summary>The strip's triangles, each wound so its front faces along the normal its vertices carry.</summary>
        private static int[] Triangles(Vector3[] v, Vector3[] n)
        {
            var t = new List<int>();
            for (var k = 0; k < Segments; k++)
            {
                var a = k * 8;
                var b = (k + 1) * 8;
                Quad(t, v, n, a + 0, a + 1, b + 1, b + 0); // back face
                Quad(t, v, n, a + 2, a + 3, b + 3, b + 2); // front face
                Quad(t, v, n, a + 4, a + 5, b + 5, b + 4); // outer edge
                Quad(t, v, n, a + 6, a + 7, b + 7, b + 6); // inner edge
            }
            var c = 8 * (Segments + 1);
            Quad(t, v, n, c + 0, c + 1, c + 2, c + 3);
            Quad(t, v, n, c + 4, c + 5, c + 6, c + 7);
            return t.ToArray();
        }

        private static void Quad(List<int> t, Vector3[] v, Vector3[] n, int a, int b, int c, int d)
        {
            // Unity's front faces: Cross(b - a, c - a) points out of the front.
            var flip = Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), n[a]) < 0f;
            if (flip) { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
            else { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
        }

        private void OnDestroy()
        {
            foreach (var s in _strips) if (s.Mesh != null) Destroy(s.Mesh);
        }
    }
}
