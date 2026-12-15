using System.Collections.Generic;
using UnityEngine;
using Worldsmith.Core;
using CoreMotion = Worldsmith.Core.Design.Motion;
using CoreSpring = Worldsmith.Core.Design.Spring;

namespace Worldsmith.World
{
    /// <summary>
    /// What the player leaves when they hold a pinch on the ground: a small folded paper parcel tied with a
    /// ribbon, dropped onto the cell with a little bounce. It stays a while for the villagers to find, then
    /// folds itself away. Only a few are kept at once; the oldest goes first.
    /// </summary>
    public sealed class GiftParcel : MonoBehaviour
    {
        /// <summary>Seconds a parcel stays before it folds away.</summary>
        public const float StaySeconds = 30f;
        /// <summary>Parcels kept at once.</summary>
        public const int MaxParcels = 4;

        private static readonly List<GiftParcel> Live = new List<GiftParcel>();
        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private CoreSpring _pop;
        private float _age;
        private float _drop;
        private bool _leaving;
        private Vector3 _home;
        private float _size;

        /// <summary>Drops a parcel on a cell of the island. Returns the world point it lands on.</summary>
        public static Vector3 Drop(IslandBuilder island, Cell cell, Color ribbon)
        {
            var go = new GameObject("Gift");
            go.transform.SetParent(island.transform, false);
            var home = island.CellToLocal(cell) + Vector3.up * island.TopY;
            go.transform.localPosition = home;
            go.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var parcel = go.AddComponent<GiftParcel>();
            parcel._home = home;
            parcel._size = island.CellSize * 0.7f;
            parcel._pop = new CoreSpring(0f, 1f, CoreSpring.Paper);
            parcel._drop = Comfort.Enabled ? 0f : 1f;
            parcel.Build(island.paperMaterial != null ? island.paperMaterial : FolioMaterials.Paper, ribbon);

            Live.Add(parcel);
            while (Live.Count > MaxParcels)
            {
                var oldest = Live[0];
                Live.RemoveAt(0);
                if (oldest != null) oldest._leaving = true;
            }
            return go.transform.position;
        }

        private void Build(Material material, Color ribbon)
        {
            // In units of the parcel: a box a little wider than tall, a ribbon each way and a bow on top.
            Part("Box", PaperMeshes.Box, new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector3(1f, 0.8f, 0.9f), material, FolioPalette.Paper);
            Part("Ribbon", PaperMeshes.Box, new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector3(0.18f, 0.82f, 0.92f), material, ribbon);
            Part("Ribbon across", PaperMeshes.Box, new Vector3(0f, 0.4f, 0f), Quaternion.identity, new Vector3(1.02f, 0.82f, 0.16f), material, ribbon);
            Part("Bow L", PaperMeshes.Box, new Vector3(-0.14f, 0.86f, 0f), Quaternion.Euler(0f, 0f, 35f), new Vector3(0.3f, 0.12f, 0.16f), material, ribbon);
            Part("Bow R", PaperMeshes.Box, new Vector3(0.14f, 0.86f, 0f), Quaternion.Euler(0f, 0f, -35f), new Vector3(0.3f, 0.12f, 0.16f), material, ribbon);
            transform.localScale = Vector3.zero;
        }

        private void Part(string name, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Material material, Color colour)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(_block);
        }

        private void Update()
        {
            var dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            _age += dt;
            if (_age >= StaySeconds) _leaving = true;
            _pop.Target = _leaving ? 0f : 1f;
            _pop.Step(dt);
            // Falls the last two centimetres, then sits.
            _drop = Mathf.Max(0f, _drop - dt * 4f);
            transform.localPosition = _home + Vector3.up * (0.02f * _drop * _drop);
            var k = Mathf.Max(0f, _pop.Value) * _size;
            transform.localScale = new Vector3(k, k, k);
            if (_leaving && _pop.Value < 0.02f) Destroy(gameObject);
        }

        private void OnDestroy() => Live.Remove(this);
    }
}
