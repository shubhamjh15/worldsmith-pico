using UnityEngine;
using Worldsmith.Core;
using CoreMotion = Worldsmith.Core.Design.Motion;

namespace Worldsmith.World
{
    /// <summary>
    /// One villager on the island. Follows the simulation's cell with damped motion so steps read as a walk,
    /// bobs a little while moving, and exposes its thought for the pinch-to-read interaction.
    /// </summary>
    public sealed class VillagerView : MonoBehaviour
    {
        public VillagerState State { get; private set; }
        private IslandBuilder _island;
        private Transform _body;
        private float _bob;

        public static VillagerView Create(VillagerState state, IslandBuilder island, Color colour)
        {
            var root = new GameObject($"Villager {state.Plan.name}");
            root.transform.SetParent(island.transform, false);
            var view = root.AddComponent<VillagerView>();
            view.State = state;
            view._island = island;

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            float s = island.CellSize * 0.45f;
            body.transform.localScale = new Vector3(s, s, s);
            body.transform.localPosition = new Vector3(0f, s, 0f);
            var r = body.GetComponent<Renderer>();
            if (r != null)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", colour);
                block.SetColor("_Color", colour);
                r.SetPropertyBlock(block);
            }
            view._body = body.transform;
            root.transform.localPosition = island.CellToLocal(state.Cell);
            return view;
        }

        private void Update()
        {
            if (State == null || _island == null) return;
            float dt = Mathf.Min(Time.deltaTime, CoreMotion.MaxDeltaTime);
            var target = _island.CellToLocal(State.Cell);
            var p = transform.localPosition;
            p.x = CoreMotion.Damp(p.x, target.x, 8f, dt);
            p.z = CoreMotion.Damp(p.z, target.z, 8f, dt);
            transform.localPosition = p;

            var flat = new Vector3(target.x - p.x, 0f, target.z - p.z);
            bool moving = flat.sqrMagnitude > 1e-6f;
            if (moving) transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.LookRotation(flat), 1f - Mathf.Exp(-10f * dt));

            _bob = moving ? _bob + dt * 14f : 0f;
            if (_body != null)
            {
                float s = _island.CellSize * 0.45f;
                _body.localPosition = new Vector3(0f, s + Mathf.Abs(Mathf.Sin(_bob)) * s * 0.25f, 0f);
            }
        }
    }
}
