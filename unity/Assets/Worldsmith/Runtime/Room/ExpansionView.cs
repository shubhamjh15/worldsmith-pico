using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Worldsmith.Core.Design;
using Worldsmith.Core.Room;
using Worldsmith.Net;

namespace Worldsmith.World
{
    /// <summary>
    /// Draws the village leaving the book: the paper bridge, rope or ladder being made (it grows with
    /// the build, with a tiny porter walking it), then the outpost it leads to, with houses that unfold
    /// and a vermilion pennant naming the new ground. Fallback plateaus are drawn as folded paper
    /// columns, because they are not real furniture. Everything is paper, so it matches the island.
    /// Pieces share PaperMeshes.Box and one tinted paper material (no colliders), are built a few per frame
    /// on a small time budget so a long ladder never hitches the headset, and only pieces large enough to
    /// show in the shadow map cast shadows.
    /// </summary>
    public sealed class ExpansionView : MonoBehaviour
    {
        public RoomSense room;
        public Material paperMaterial;
        [Tooltip("The island the village lives on; crossings from the home table set off from its shore.")]
        public IslandBuilder island;
        [Tooltip("Seconds a crossing takes to finish drawing once the build starts.")]
        public float buildSeconds = 6f;

        private readonly Dictionary<Expansion, Crossing> _crossings = new Dictionary<Expansion, Crossing>();
        // The crossings still moving (span being drawn, porter walking, outpost unfolding). Update touches
        // only these, and switches itself off when there are none, so a settled village costs nothing per frame.
        private readonly List<Crossing> _moving = new List<Crossing>();
        private readonly List<GameObject> _plateaus = new List<GameObject>();
        // Pieces still to be made, oldest first; Update makes them on a per-frame time budget.
        private readonly Queue<System.Action> _pending = new Queue<System.Action>();

        // Construction stops for the frame after this many seconds.
        private const float FrameBudget = 0.0015f;
        // A piece casts shadows only if at least two of its sides reach this size (metres).
        private const float ShadowMinSize = 0.01f;

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private sealed class Crossing
        {
            public Transform Root;
            public Transform Span;        // scaled 0..1 along its length as it is built
            public Transform Porter;
            public Vector3 A, B;          // world-space ends
            public float Started;
            public Transform Outpost;
            public float Founded = -1f;
            public bool Moving;
        }

        private void Awake() => enabled = false; // nothing to animate until the first crossing

        private void Wake(Crossing c)
        {
            if (!c.Moving) { c.Moving = true; _moving.Add(c); }
            enabled = true;
        }

        /// <summary>Show the paper plateaus a fallback room invents, so the village has somewhere to go.</summary>
        public void ShowRoom(RoomMap map)
        {
            foreach (var p in _plateaus) if (p != null) Destroy(p);
            _plateaus.Clear();
            if (map == null || map.IsRealRoom) return;
            foreach (var id in new[] { RoomMap.FoldEast, RoomMap.FoldWest })
            {
                var s = map.Find(id);
                if (s != null) _plateaus.Add(MakePlateau(s));
            }
        }

        public void Begin(Expansion e)
        {
            if (e == null || _crossings.ContainsKey(e) || room?.Map == null) return;
            var from = room.Map.Find(e.FromId);
            var to = room.Map.Find(e.ToId);
            if (from == null || to == null) return;

            EdgePoints(from, to, out var a, out var b);
            var c = new Crossing { Root = new GameObject($"Crossing {e.FromId}>{e.ToId}").transform, A = a, B = b, Started = Time.time };
            c.Root.SetParent(transform, false);
            c.Span = MakeSpan(e.Link, a, b, c.Root);
            c.Span.localScale = new Vector3(1f, 1f, 0.0001f);
            c.Porter = MakePorter(c.Root);
            _crossings[e] = c;
            Wake(c);
        }

        public void Found(Expansion e)
        {
            if (e == null) return;
            if (!_crossings.TryGetValue(e, out var c)) { Begin(e); if (!_crossings.TryGetValue(e, out c)) return; }
            c.Started = Mathf.Min(c.Started, Time.time - buildSeconds); // finish the span if time jumped
            if (c.Outpost == null)
            {
                c.Outpost = MakeOutpost(e, c.B, c.Root);
                c.Founded = Time.time;
            }
            if (c.Porter != null) c.Porter.gameObject.SetActive(false);
            Wake(c);
        }

        public void Clear()
        {
            _pending.Clear();
            foreach (var c in _crossings.Values) if (c.Root != null) Destroy(c.Root.gameObject);
            _crossings.Clear();
            _moving.Clear();
            enabled = false;
            ShowRoom(null);
        }

        private void Update()
        {
            var frameStart = Time.realtimeSinceStartup;
            while (_pending.Count > 0)
            {
                _pending.Dequeue()();
                if (Time.realtimeSinceStartup - frameStart > FrameBudget) break;
            }
            for (var i = _moving.Count - 1; i >= 0; i--)
            {
                var c = _moving[i];
                if (c.Root == null || !Animate(c)) { c.Moving = false; _moving.RemoveAt(i); }
            }
            if (_moving.Count == 0 && _pending.Count == 0) enabled = false;
        }

        /// <summary>Moves one crossing on; returns false once it has nothing left to animate.</summary>
        private bool Animate(Crossing c)
        {
            var progress = Mathf.Clamp01((Time.time - c.Started) / Mathf.Max(0.01f, buildSeconds));
            var built = CubicBezier.EaseOut.Evaluate(progress);
            if (c.Span != null) c.Span.localScale = new Vector3(1f, 1f, Mathf.Max(0.0001f, built));
            var walking = c.Porter != null && c.Porter.gameObject.activeSelf;
            if (walking)
            {
                // Walks out to the end of what is built and back, carrying the next fold.
                var along = Mathf.PingPong(Time.time * 0.35f, 1f) * built;
                c.Porter.position = Vector3.Lerp(c.A, c.B, along) + Vector3.up * 0.012f;
                var dir = c.B - c.A; dir.y = 0f;
                if (dir.sqrMagnitude > 1e-6f) c.Porter.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
            var unfolding = false;
            if (c.Outpost != null && c.Founded >= 0f)
            {
                var u = Mathf.Clamp01((Time.time - c.Founded) / 0.9f);
                c.Outpost.localScale = Vector3.one * Mathf.Max(0.0001f, CubicBezier.EaseOut.Evaluate(u));
                unfolding = u < 1f;
            }
            return progress < 1f || walking || unfolding;
        }

        /// <summary>Where the crossing leaves the near edge of one surface and lands on the other.</summary>
        private void EdgePoints(RoomSurface from, RoomSurface to, out Vector3 a, out Vector3 b)
        {
            var fc = new Vector2(from.Center.x, from.Center.z);
            var tc = new Vector2(to.Center.x, to.Center.z);
            // The point on each rectangle closest to the other's centre.
            var fa = new Vector2(Mathf.Clamp(tc.x, fc.x - from.HalfX, fc.x + from.HalfX), Mathf.Clamp(tc.y, fc.y - from.HalfZ, fc.y + from.HalfZ));
            var tb = new Vector2(Mathf.Clamp(fa.x, tc.x - to.HalfX, tc.x + to.HalfX), Mathf.Clamp(fa.y, tc.y - to.HalfZ, tc.y + to.HalfZ));
            if (to.Kind == SurfaceKind.Floor) tb = fa + (fa - fc).normalized * 0.06f; // land just beyond the table edge
            a = room.ToWorld(new Vec3(fa.x, from.Top, fa.y));
            b = room.ToWorld(new Vec3(tb.x, to.Top, tb.y));
            if (from == room.Map.Home) a = Shore(b, a);
        }

        /// <summary>
        /// Where a crossing leaves the island: the edge of its top nearest the far end. The village lives on
        /// the island, not on the bare table round it, so a bridge that started at the table's far edge would
        /// read as someone else's; this one runs from their own ground, over the table, to the new one.
        /// </summary>
        private Vector3 Shore(Vector3 towards, Vector3 otherwise)
        {
            if (island == null || !island.isActiveAndEnabled) return otherwise;
            var t = island.transform;
            var local = t.InverseTransformPoint(towards);
            var half = island.islandSize * 0.44f; // inside the wobbly coast, so the span sits on paper
            var flat = new Vector2(local.x, local.z);
            if (flat.sqrMagnitude < 1e-6f) return otherwise;
            // The point where the line from the centre to the far end leaves the island's square.
            var edge = flat * (half / Mathf.Max(Mathf.Abs(flat.x), Mathf.Abs(flat.y)));
            if (edge.sqrMagnitude >= flat.sqrMagnitude) return otherwise; // the far end is on the island itself
            return t.TransformPoint(new Vector3(edge.x, island.TopY, edge.y));
        }

        private Transform MakeSpan(LinkKind link, Vector3 a, Vector3 b, Transform parent)
        {
            // A pivot at the start, pointing at the end, so scaling z grows the span from a towards b.
            var pivot = new GameObject("Span").transform;
            pivot.SetParent(parent, false);
            pivot.position = a;
            var d = b - a;
            pivot.rotation = Quaternion.LookRotation(d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward,
                                                    Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up);
            var len = d.magnitude;
            // The span grows from its pivot (scaled along z), so pieces made a frame or two late still
            // appear in place; the long members come first, the rungs and pennants follow.
            switch (link)
            {
                case LinkKind.Bridge:
                    Later(pivot, new Vector3(0.035f, 0.002f, len), new Vector3(0f, 0f, len * 0.5f), FolioPalette.Paper);
                    Later(pivot, new Vector3(0.002f, 0.012f, len), new Vector3(-0.018f, 0.006f, len * 0.5f), FolioPalette.PaperShade);
                    Later(pivot, new Vector3(0.002f, 0.012f, len), new Vector3(0.018f, 0.006f, len * 0.5f), FolioPalette.PaperShade);
                    break;
                case LinkKind.Ladder:
                    Later(pivot, new Vector3(0.002f, 0.002f, len), new Vector3(-0.012f, 0f, len * 0.5f), FolioPalette.Ink);
                    Later(pivot, new Vector3(0.002f, 0.002f, len), new Vector3(0.012f, 0f, len * 0.5f), FolioPalette.Ink);
                    for (var z = 0.03f; z < len; z += 0.04f)
                        Later(pivot, new Vector3(0.026f, 0.0015f, 0.002f), new Vector3(0f, 0f, z), FolioPalette.PaperShade);
                    break;
                default: // rope: a twisted paper cord with folded pennants every few centimetres
                    Later(pivot, new Vector3(0.003f, 0.003f, len), new Vector3(0f, 0f, len * 0.5f), FolioPalette.InkDim);
                    for (var z = 0.08f; z < len; z += 0.12f)
                        Later(pivot, new Vector3(0.014f, 0.0008f, 0.01f), new Vector3(0.008f, 0f, z), FolioPalette.Accent);
                    break;
            }
            return pivot;
        }

        private Transform MakeOutpost(Expansion e, Vector3 landing, Transform parent)
        {
            var root = new GameObject($"Outpost {e.OutpostName}").transform;
            root.SetParent(parent, false);
            root.position = landing;
            root.localScale = Vector3.one * 0.0001f;

            // Three paper houses in a loose arc, leader first. The outpost unfolds from a point over most
            // of a second, so its pieces are made over the first few frames of that without being missed.
            var idLength = e.ToId != null ? e.ToId.Length : 0;
            for (var i = 0; i < 3; i++)
            {
                var angle = (i - 1) * 40f * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(angle) * 0.045f, 0f, Mathf.Cos(angle) * 0.045f + 0.03f);
                var h = 0.022f + 0.008f * ((i + idLength) % 3);
                Later(root, new Vector3(0.024f, h, 0.024f), pos + Vector3.up * h * 0.5f, FolioPalette.Paper);
                Later(root, new Vector3(0.018f, 0.018f, 0.025f), pos + Vector3.up * h, FolioPalette.PaperShade, Quaternion.Euler(0f, 0f, 45f));
            }

            // The pennant: an ink pole and a vermilion flag, the one accent in the outpost.
            Later(root, new Vector3(0.0015f, 0.07f, 0.0015f), new Vector3(0f, 0.035f, -0.01f), FolioPalette.Ink);
            Later(root, new Vector3(0.028f, 0.016f, 0.001f), new Vector3(0.014f, 0.062f, -0.01f), FolioPalette.Accent);

            var label = new GameObject("Name").AddComponent<TextMeshPro>();
            label.transform.SetParent(root, false);
            label.transform.localPosition = new Vector3(0f, 0.09f, -0.01f);
            label.text = ModelText.Safe(e.OutpostName);
            label.fontSize = 0.12f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = FolioPalette.Ink;
            label.rectTransform.sizeDelta = new Vector2(0.3f, 0.04f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.Voice();
            label.FitInside(0.5f); // one line that shrinks to fit, never cut
            label.gameObject.AddComponent<FaceCamera>();
            return root;
        }

        private GameObject MakePlateau(RoomSurface s)
        {
            var go = new GameObject($"Paper plateau {s.Id}");
            go.transform.SetParent(transform, false);
            var top = room.ToWorld(s.Center);
            var floor = room.ToWorld(new Vec3(s.Center.x, 0f, s.Center.z));
            var height = Mathf.Max(0.02f, top.y - floor.y);
            go.transform.position = floor;
            // A folded paper column: a pleated stand with a flat cap the village can live on.
            Piece(go.transform, new Vector3(s.HalfX * 1.2f, height, s.HalfZ * 1.2f), new Vector3(0f, height * 0.5f, 0f), FolioPalette.PaperShade,
                  Quaternion.Euler(0f, 45f, 0f), null);
            Piece(go.transform, new Vector3(s.HalfX * 2f, 0.004f, s.HalfZ * 2f), new Vector3(0f, height, 0f), FolioPalette.Paper, Quaternion.identity, null);
            return go;
        }

        private Transform MakePorter(Transform parent)
        {
            var p = Piece(parent, new Vector3(0.008f, 0.02f, 0.002f), Vector3.zero, FolioPalette.Ink, Quaternion.identity, false);
            p.name = "Porter";
            var load = Piece(p, new Vector3(1.6f, 0.5f, 3f), new Vector3(0f, 0.7f, 0f), FolioPalette.Paper, Quaternion.identity, false);
            load.name = "Fold";
            return p;
        }

        /// <summary>Queues a piece to be made on a later frame (skipped if its parent is gone by then).</summary>
        private void Later(Transform parent, Vector3 size, Vector3 localPos, Color colour, Quaternion? rotation = null)
        {
            var rot = rotation ?? Quaternion.identity;
            _pending.Enqueue(() => { if (parent != null) Piece(parent, size, localPos, colour, rot, null); });
            enabled = true; // Update makes it
        }

        /// <summary>
        /// A drawn paper box on the shared mesh, tinted, with no collider. shadows: null decides by size
        /// (sub-centimetre strips and rungs cast nothing; they are below a shadow texel).
        /// </summary>
        private Transform Piece(Transform parent, Vector3 size, Vector3 localPos, Color colour, Quaternion rotation, bool? shadows)
        {
            var go = new GameObject("Paper");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rotation;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var r = go.AddComponent<MeshRenderer>();
            var m = paperMaterial != null ? paperMaterial : FolioMaterials.Paper;
            if (m != null) r.sharedMaterial = m;
            var cast = shadows ?? CastsShadow(size);
            if (!cast) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(_block);
            return go.transform;
        }

        private static bool CastsShadow(Vector3 size)
        {
            var big = 0;
            if (Mathf.Abs(size.x) >= ShadowMinSize) big++;
            if (Mathf.Abs(size.y) >= ShadowMinSize) big++;
            if (Mathf.Abs(size.z) >= ShadowMinSize) big++;
            return big >= 2;
        }
    }

    /// <summary>Keeps a label turned to the viewer, upright.</summary>
    public sealed class FaceCamera : MonoBehaviour
    {
        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var away = transform.position - cam.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }
    }
}
