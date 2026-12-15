using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// A flat ring of short ink dashes lying on whatever it is placed on, which fills clockwise dash by dash
    /// (SetFill 0..1) over a faint full ring: a progress ring with no shader of its own. One shared dash mesh,
    /// one renderer per dash; a dash is only switched on or off when the fill crosses it, so a ring held
    /// still costs nothing. 1 unit across; scale the transform to size it.
    /// </summary>
    public sealed class InkRing : MonoBehaviour
    {
        public const int Dashes = 24;

        private static Mesh _dash;
        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly GameObject[] _lit = new GameObject[Dashes];
        private Renderer _back;
        private int _shown = -1;
        private Color _colour;

        /// <summary>Makes a ring under the parent: lit dashes in <paramref name="colour"/>, the rest a faint wash of it.</summary>
        public static InkRing Create(Transform parent, string name, Color colour)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ring = go.AddComponent<InkRing>();
            ring.Build(colour);
            return ring;
        }

        private void Build(Color colour)
        {
            _colour = colour;
            var paper = FolioMaterials.Paper;
            var wash = FolioMaterials.SeeThrough;
            // The faint full ring underneath, so the empty part shows how far there is to go.
            var back = new GameObject("Ring track");
            back.transform.SetParent(transform, false);
            back.transform.localScale = new Vector3(1f, 0.5f, 1f);
            back.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Ring;
            _back = back.AddComponent<MeshRenderer>();
            _back.sharedMaterial = wash != null ? wash : paper;
            _back.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var faint = colour;
            faint.a = 0.28f;
            Tint(_back, wash != null ? faint : Color.Lerp(colour, FolioPalette.Paper, 0.7f));

            for (var i = 0; i < Dashes; i++)
            {
                var d = new GameObject("Dash");
                d.transform.SetParent(transform, false);
                // Clockwise seen from above, starting at the far side (12 o'clock from the player).
                d.transform.localRotation = Quaternion.Euler(0f, i * 360f / Dashes, 0f);
                d.transform.localPosition = new Vector3(0f, 0.6f, 0f); // a hair above the track
                d.AddComponent<MeshFilter>().sharedMesh = Dash;
                var r = d.AddComponent<MeshRenderer>();
                r.sharedMaterial = paper;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Tint(r, colour);
                d.SetActive(false);
                _lit[i] = d;
            }
        }

        /// <summary>How much of the ring is inked, 0..1.</summary>
        public void SetFill(float k)
        {
            var n = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(k) * Dashes + 0.001f), 0, Dashes);
            if (n == _shown) return;
            for (var i = 0; i < Dashes; i++)
            {
                var on = i < n;
                if (_lit[i] != null && _lit[i].activeSelf != on) _lit[i].SetActive(on);
            }
            _shown = n;
        }

        /// <summary>One dash: a flat sector of the ring (outer radius 0.5, inner 0.36) with a small gap, pointing along +z.</summary>
        private static Mesh Dash
        {
            get
            {
                if (_dash != null) return _dash;
                const int steps = 3;
                const float outer = 0.5f, inner = 0.36f, half = 180f / Dashes - 2.2f; // degrees either side, less the gap
                var v = new Vector3[(steps + 1) * 2];
                var n = new Vector3[v.Length];
                var t = new int[steps * 6];
                for (var i = 0; i <= steps; i++)
                {
                    var a = (-half + 2f * half * i / steps) * Mathf.Deg2Rad;
                    float s = Mathf.Sin(a), c = Mathf.Cos(a);
                    v[i * 2] = new Vector3(s * outer, 0f, c * outer);
                    v[i * 2 + 1] = new Vector3(s * inner, 0f, c * inner);
                    n[i * 2] = n[i * 2 + 1] = Vector3.up;
                }
                for (var i = 0; i < steps; i++)
                {
                    int o0 = i * 2, i0 = o0 + 1, o1 = o0 + 2, i1 = o0 + 3, k = i * 6;
                    // Clockwise seen from above, so the face points up.
                    t[k] = i0; t[k + 1] = o0; t[k + 2] = o1;
                    t[k + 3] = i0; t[k + 4] = o1; t[k + 5] = i1;
                }
                _dash = new Mesh { name = "Ink ring dash", vertices = v, normals = n, triangles = t };
                _dash.RecalculateBounds();
                return _dash;
            }
        }

        private static void Tint(Renderer r, Color c)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
        }
    }
}
