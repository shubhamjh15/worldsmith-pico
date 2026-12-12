using UnityEngine;
using Worldsmith.Core.Interaction;

namespace Worldsmith.Input
{
    /// <summary>
    /// Marks a collider as something the hands can act on. The island, buildings, villagers, the book
    /// and the quill each carry one, so the hand tracker only has to say what is under the fingertip.
    /// </summary>
    public sealed class HandTargetable : MonoBehaviour
    {
        public TargetKind kind = TargetKind.Ground;
        public string id;
        public string displayName;

        /// <summary>For the ground: converts a world point to a grid cell.</summary>
        public System.Func<Vector3, Worldsmith.Core.Cell> cellAt;

        public HandTarget ToTarget(Vector3 worldPoint)
        {
            var t = new HandTarget { Kind = kind, Id = id, Name = displayName };
            if (cellAt != null) t.Cell = cellAt(worldPoint);
            return t;
        }

        /// <summary>Finds the targetable on a hit collider or its parents.</summary>
        public static bool TryResolve(Collider c, Vector3 point, out HandTarget target)
        {
            target = HandTarget.Nothing;
            if (c == null) return false;
            var t = c.GetComponentInParent<HandTargetable>();
            if (t == null) return false;
            target = t.ToTarget(point);
            return true;
        }
    }
}
