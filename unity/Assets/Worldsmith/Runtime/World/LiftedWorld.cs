using System.Collections.Generic;
using UnityEngine;

namespace Worldsmith.World
{
    /// <summary>
    /// A world lifted off the page whole (IslandBuilder.LiftOff, WorldDirector.LiftOffPage), held still so a new page's
    /// leaf can carry it over (BookView.TurnToNewPage). Round 12's film (V5, 1:28.4 and 1:32.8) cleared the old world in
    /// one frame and then turned a blank leaf: "the world blinked off, then a sheet flapped". Nothing in a lifted world
    /// moves, answers a pinch or stops a sight line: its behaviours are switched off (its words stay drawn), its colliders
    /// with them, and its smoke and fireflies are put out. It owns the coastline meshes the cleared page no longer keeps,
    /// and destroys them when it goes.
    /// </summary>
    public sealed class LiftedWorld : MonoBehaviour
    {
        private readonly List<Mesh> _meshes = new List<Mesh>();

        /// <summary>Holds this world still: see the class summary. Call once everything it carries is under it.</summary>
        public void Still(IEnumerable<Mesh> owned)
        {
            if (owned != null) _meshes.AddRange(owned);
            foreach (var b in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (b == null || b == this) continue;
                // TextMeshPro and its sub-meshes draw the words (a shrine's tenet, a sign): they stay on.
                var ns = b.GetType().Namespace;
                if (ns != null && ns.StartsWith("TMPro")) continue;
                b.enabled = false;
            }
            foreach (var c in GetComponentsInChildren<Collider>(true)) if (c != null) c.enabled = false;
            foreach (var ps in GetComponentsInChildren<ParticleSystem>(true))
                if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void OnDestroy()
        {
            foreach (var m in _meshes) if (m != null) Destroy(m);
            _meshes.Clear();
        }
    }
}
