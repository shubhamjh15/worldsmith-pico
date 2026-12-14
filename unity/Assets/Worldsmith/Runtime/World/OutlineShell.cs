using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// An optional vermilion outline around a paper piece: for each drawn part under this object, a copy of
    /// its mesh scaled up a little that shows only its back faces, so a thin cut line rims the piece from
    /// every side. Nothing is built until SetOutline(true) is first called; after that the shells are only
    /// switched on and off. Structures and villagers carry one; whoever shows hover calls SetOutline.
    /// Text and parts smaller than a few millimetres (windows, slits) get no shell.
    /// </summary>
    public sealed class OutlineShell : MonoBehaviour
    {
        /// <summary>Vermilion, the one accent colour.</summary>
        public static readonly Color Vermilion = new Color(0xD9 / 255f, 0x45 / 255f, 0x2B / 255f, 1f);

        [Tooltip("How much larger than its part each shell is.")]
        public float scale = 1.08f;
        [Tooltip("Parts whose second-largest side is below this (metres) get no shell: windows, threads, slits.")]
        public float minSize = 0.004f;

        public bool IsOn { get; private set; }

        private readonly List<GameObject> _shells = new List<GameObject>();
        private bool _built;

        private static readonly List<MeshFilter> Filters = new List<MeshFilter>();
        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public void SetOutline(bool on)
        {
            if (on == IsOn && (_built || !on)) return;
            IsOn = on;
            if (on && !_built) Build();
            for (var i = 0; i < _shells.Count; i++)
                if (_shells[i] != null && _shells[i].activeSelf != on) _shells[i].SetActive(on);
        }

        private void Build()
        {
            _built = true;
            var material = FolioMaterials.BackFaces;
            if (material == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            GetComponentsInChildren(true, Filters);
            for (var i = 0; i < Filters.Count; i++)
            {
                var f = Filters[i];
                if (f == null || f.sharedMesh == null) continue;
                var go = f.gameObject;
                if (go.name == ShellName) continue;
                if (f.GetComponentInParent<TMP_Text>(true) != null) continue; // text and the slips behind it
                // A shell belongs to the nearest outline above it, so nested pieces aren't rimmed twice.
                if (f.GetComponentInParent<OutlineShell>(true) != this) continue;
                var source = go.GetComponent<MeshRenderer>();
                if (source == null) continue;
                if (SecondLargest(Vector3.Scale(f.sharedMesh.bounds.size, go.transform.lossyScale)) < minSize) continue;

                var shell = new GameObject(ShellName);
                shell.transform.SetParent(go.transform, false);
                // Scale about the mesh's own centre, so pieces pivoted at their base still get an even rim.
                var centre = f.sharedMesh.bounds.center;
                shell.transform.localPosition = centre - centre * scale;
                shell.transform.localScale = Vector3.one * scale;
                shell.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                var r = shell.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _block.Clear();
                _block.SetColor(BaseColorId, Vermilion);
                r.SetPropertyBlock(_block);
                shell.SetActive(IsOn);
                _shells.Add(shell);
            }
            Filters.Clear();
        }

        private const string ShellName = "Outline shell";

        private static float SecondLargest(Vector3 v)
        {
            float a = Mathf.Abs(v.x), b = Mathf.Abs(v.y), c = Mathf.Abs(v.z);
            if (a < b) { var t = a; a = b; b = t; }
            if (b < c) b = c;
            return Mathf.Min(a, b);
        }

        private void OnDestroy()
        {
            // The shells are children of the parts and go with them; only the list is ours.
            _shells.Clear();
        }
    }
}
