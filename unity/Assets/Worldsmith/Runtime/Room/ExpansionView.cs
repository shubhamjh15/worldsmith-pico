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
    /// </summary>
    public sealed class ExpansionView : MonoBehaviour
    {
        public RoomSense room;
        public Material paperMaterial;
        [Tooltip("Seconds a crossing takes to finish drawing once the build starts.")]
        public float buildSeconds = 6f;

        private readonly Dictionary<Expansion, Crossing> _crossings = new Dictionary<Expansion, Crossing>();
        // The crossings still moving (span being drawn, porter walking, outpost unfolding). Update touches
        // only these, and switches itself off when there are none, so a settled village costs nothing per frame.
        private readonly List<Crossing> _moving = new List<Crossing>();
        private readonly List<GameObject> _plateaus = new List<GameObject>();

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
            foreach (var c in _crossings.Values) if (c.Root != null) Destroy(c.Root.gameObject);
            _crossings.Clear();
            _moving.Clear();
            enabled = false;
            ShowRoom(null);
        }

        private void Update()
        {
            for (var i = _moving.Count - 1; i >= 0; i--)
            {
                var c = _moving[i];
                if (c.Root == null || !Animate(c)) { c.Moving = false; _moving.RemoveAt(i); }
            }
            if (_moving.Count == 0) enabled = false;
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
            switch (link)
            {
                case LinkKind.Bridge:
                    Piece(pivot, new Vector3(0.035f, 0.002f, len), new Vector3(0f, 0f, len * 0.5f), FolioPalette.Paper);
                    Piece(pivot, new Vector3(0.002f, 0.012f, len), new Vector3(-0.018f, 0.006f, len * 0.5f), FolioPalette.PaperShade);
                    Piece(pivot, new Vector3(0.002f, 0.012f, len), new Vector3(0.018f, 0.006f, len * 0.5f), FolioPalette.PaperShade);
                    break;
                case LinkKind.Ladder:
                    Piece(pivot, new Vector3(0.002f, 0.002f, len), new Vector3(-0.012f, 0f, len * 0.5f), FolioPalette.Ink);
                    Piece(pivot, new Vector3(0.002f, 0.002f, len), new Vector3(0.012f, 0f, len * 0.5f), FolioPalette.Ink);
                    for (var z = 0.03f; z < len; z += 0.04f)
                        Piece(pivot, new Vector3(0.026f, 0.0015f, 0.002f), new Vector3(0f, 0f, z), FolioPalette.PaperShade);
                    break;
                default: // rope: a twisted paper cord with folded pennants every few centimetres
                    Piece(pivot, new Vector3(0.003f, 0.003f, len), new Vector3(0f, 0f, len * 0.5f), FolioPalette.InkDim);
                    for (var z = 0.08f; z < len; z += 0.12f)
                        Piece(pivot, new Vector3(0.014f, 0.0008f, 0.01f), new Vector3(0.008f, 0f, z), FolioPalette.Accent);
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

            // Three paper houses in a loose arc, leader first.
            for (var i = 0; i < 3; i++)
            {
                var angle = (i - 1) * 40f * Mathf.Deg2Rad;
                var pos = new Vector3(Mathf.Sin(angle) * 0.045f, 0f, Mathf.Cos(angle) * 0.045f + 0.03f);
                var h = 0.022f + 0.008f * ((i + e.ToId.Length) % 3);
                Piece(root, new Vector3(0.024f, h, 0.024f), pos + Vector3.up * h * 0.5f, FolioPalette.Paper);
                var roof = Piece(root, new Vector3(0.018f, 0.018f, 0.025f), pos + Vector3.up * h, FolioPalette.PaperShade);
                roof.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }

            // The pennant: an ink pole and a vermilion flag, the one accent in the outpost.
            Piece(root, new Vector3(0.0015f, 0.07f, 0.0015f), new Vector3(0f, 0.035f, -0.01f), FolioPalette.Ink);
            Piece(root, new Vector3(0.028f, 0.016f, 0.001f), new Vector3(0.014f, 0.062f, -0.01f), FolioPalette.Accent);

            var label = new GameObject("Name").AddComponent<TextMeshPro>();
            label.transform.SetParent(root, false);
            label.transform.localPosition = new Vector3(0f, 0.09f, -0.01f);
            label.text = ModelText.Safe(e.OutpostName);
            label.fontSize = 0.12f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = FolioPalette.Ink;
            label.rectTransform.sizeDelta = new Vector2(0.3f, 0.04f);
            label.Voice();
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
            Piece(go.transform, new Vector3(s.HalfX * 1.2f, height, s.HalfZ * 1.2f), new Vector3(0f, height * 0.5f, 0f), FolioPalette.PaperShade)
                .localRotation = Quaternion.Euler(0f, 45f, 0f);
            Piece(go.transform, new Vector3(s.HalfX * 2f, 0.004f, s.HalfZ * 2f), new Vector3(0f, height, 0f), FolioPalette.Paper);
            return go;
        }

        private Transform MakePorter(Transform parent)
        {
            var p = Piece(parent, new Vector3(0.008f, 0.02f, 0.002f), Vector3.zero, FolioPalette.Ink);
            p.name = "Porter";
            var load = Piece(p, new Vector3(1.6f, 0.5f, 3f), new Vector3(0f, 0.7f, 0f), FolioPalette.Paper);
            load.name = "Fold";
            return p;
        }

        private Transform Piece(Transform parent, Vector3 size, Vector3 localPos, Color colour)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (paperMaterial != null) r.sharedMaterial = paperMaterial;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", colour);
            r.SetPropertyBlock(block);
            return go.transform;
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
