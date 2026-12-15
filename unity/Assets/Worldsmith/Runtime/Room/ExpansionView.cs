using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Worldsmith.Core.Design;
using Worldsmith.Core.Room;
using Worldsmith.Net;

namespace Worldsmith.World
{
    /// <summary>
    /// Draws the village leaving the book. A bridge is a paper rope bridge: posts at both ends, two rope
    /// handrails and planks hung on a sagging curve (Core RopeBridge), laid one plank at a time from the
    /// island's shore while a paper-doll porter walks the curve carrying the next one out. A rope or ladder grows along its length.
    /// The far end is a real surface on a scanned room. In a room the headset could not scan, the village
    /// raises its own paper table there (legs down to the floor and a soft contact shadow), and only when an
    /// expedition sets out for it, so nothing hangs in the air beside the book before then. When the
    /// crossing is done an outpost unfolds at its far end: a tent, a hut, crates, a vermilion flag and a
    /// paper sign with the new ground's name.
    /// Pieces share a few paper meshes and one tinted paper material (no colliders), are built a few per frame
    /// on a small time budget so a long bridge never hitches the headset, and only pieces large enough to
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
        [Tooltip("Seconds the village's paper table takes to rise from the floor before the bridge starts.")]
        public float tableSeconds = 1.4f;

        private readonly Dictionary<Expansion, Crossing> _crossings = new Dictionary<Expansion, Crossing>();
        // The crossings still moving (table rising, planks going in, porter walking, outpost unfolding). Update
        // touches only these, and switches itself off when there are none, so a settled village costs nothing.
        private readonly List<Crossing> _moving = new List<Crossing>();
        // Pieces still to be made, oldest first; Update makes them on a per-frame time budget.
        private readonly Queue<System.Action> _pending = new Queue<System.Action>();
        private Crossing _latest, _founded;

        // Construction stops for the frame after this many seconds.
        private const float FrameBudget = 0.0015f;
        // A piece casts shadows only if at least two of its sides reach this size (metres).
        private const float ShadowMinSize = 0.01f;
        // The rope bridge: deck width, plank thickness, post height above the deck and rope thickness (metres).
        private const float DeckWidth = 0.036f, PlankThick = 0.0026f, PostHeight = 0.032f, RopeThick = 0.0018f;
        // The handrails and posts stand this far out from the deck's middle: just past the plank ends, one each side.
        private const float RailOut = DeckWidth * 0.5f + 0.004f;
        // A plank pops in over this share of the build; it is lowered this far (metres) on its strings as it does.
        private const float PlankPop = 0.07f, PlankLower = 0.005f;
        // The fallback paper table's top is this much larger than the surface it stands for (room for the outpost).
        private const float TableOversize = 1.25f;
        // The porter: a paper doll the size of a villager (metres per figure unit; the doll is about 2.4 units tall),
        // one-way walks a second along the bridge, and leg swings a second.
        private const float PorterFigure = 0.0125f, PorterLegsPerSecond = 0.62f, PorterSteps = 3.2f;
        private static readonly Color PorterTunic = new Color(0.80f, 0.55f, 0.26f);

        private static MaterialPropertyBlock _block;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>
        /// A piece that appears when the build reaches <see cref="At"/>. A plank (Axis -1) grows to its full size while it
        /// is lowered a few millimetres into place; a post or a rope (Axis 1 or 2) is drawn out along that local axis
        /// from <see cref="From"/> (a post's foot, a rope's tied end), so nothing hangs in the air while it appears.
        /// </summary>
        private struct Bit
        {
            public Transform T;
            public Vector3 Scale, Position, From;
            public int Axis;
            public float At;
        }

        private sealed class Crossing
        {
            public Transform Root;
            public LinkKind Kind;
            public Transform Span;        // rope and ladder: scaled 0..1 along its length as it is built
            public Transform Deck;        // bridge: the pivot at the near end, z along the span, y up
            public readonly List<Bit> Bits = new List<Bit>();
            public int Shown;             // bits already at full size, from the front of the list
            public float Length, Rise, Sag;
            public Transform Porter;
            public Transform PorterLoad, PorterLegL, PorterLegR;
            public Vector3 A, B;          // world-space ends
            public float Started;
            public float Built;
            public Transform Table;       // the paper table raised for a fallback surface, or null
            public Transform TableShadow;
            public float TableBorn = -1f;
            public Transform Outpost;
            public float Founded = -1f;
            public Vector3 OutpostAt;
            public bool Moving;

            /// <summary>The world point on the deck (or the straight span) at t, 0 at the near end, 1 at the far.</summary>
            public Vector3 PointAt(float t)
            {
                if (Deck == null) return Vector3.Lerp(A, B, t);
                return Deck.TransformPoint(new Vector3(0f, Rise * t + RopeBridge.Drop(t, Sag), Length * t));
            }
        }

        private void Awake() => enabled = false; // nothing to animate until the first crossing

        private void Wake(Crossing c)
        {
            if (!c.Moving) { c.Moving = true; _moving.Add(c); }
            enabled = true;
        }

        /// <summary>
        /// The room is known. Nothing is drawn yet: a surface the village invents in an unscanned room gets its
        /// paper table only when an expedition sets out for it (see <see cref="Begin"/>).
        /// </summary>
        public void ShowRoom(RoomMap map) { }

        public void Begin(Expansion e)
        {
            if (e == null || _crossings.ContainsKey(e) || room?.Map == null) return;
            var from = room.Map.Find(e.FromId);
            var to = room.Map.Find(e.ToId);
            if (from == null || to == null) return;

            EdgePoints(from, to, out var a, out var b);
            var c = new Crossing { Root = new GameObject($"Crossing {e.FromId}>{e.ToId}").transform, A = a, B = b, Started = Time.time, Kind = e.Link };
            c.Root.SetParent(transform, false);
            if (NeedsTable(to))
            {
                MakeTable(c, to);
                c.TableBorn = Time.time;
                c.Started = Time.time + tableSeconds; // the planks go out once there is something to reach
            }
            if (e.Link == LinkKind.Bridge) MakeBridge(c);
            else
            {
                c.Span = MakeSpan(e.Link, a, b, c.Root);
                c.Span.localScale = new Vector3(1f, 1f, 0.0001f);
            }
            c.Porter = MakePorter(c, c.Root);
            c.OutpostAt = b;
            _crossings[e] = c;
            _latest = c;
            Wake(c);
        }

        public void Found(Expansion e)
        {
            if (e == null) return;
            if (!_crossings.TryGetValue(e, out var c)) { Begin(e); if (!_crossings.TryGetValue(e, out c)) return; }
            // Finish the table and the span if time jumped.
            c.Started = Mathf.Min(c.Started, Time.time - buildSeconds);
            if (c.TableBorn >= 0f) c.TableBorn = Mathf.Min(c.TableBorn, Time.time - tableSeconds);
            if (c.Outpost == null)
            {
                c.Outpost = MakeOutpost(e, c, c.Root);
                c.Founded = Time.time;
            }
            if (c.Porter != null) c.Porter.gameObject.SetActive(false);
            _founded = c;
            Wake(c);
        }

        public void Clear()
        {
            _pending.Clear();
            foreach (var c in _crossings.Values) if (c.Root != null) Destroy(c.Root.gameObject);
            _crossings.Clear();
            _moving.Clear();
            _latest = _founded = null;
            enabled = false;
        }

        /// <summary>
        /// The crossing most recently begun or founded: its two ends, the point the build has reached and how
        /// much of it is built (0..1). For a camera that follows the build. False when there is none.
        /// </summary>
        public bool TryLatest(out Vector3 from, out Vector3 to, out Vector3 front, out float built)
        {
            var c = _latest;
            if (c == null || c.Root == null) { from = to = front = Vector3.zero; built = 0f; return false; }
            from = c.A;
            to = c.B;
            built = c.Built;
            front = c.PointAt(built);
            return true;
        }

        /// <summary>Where the latest outpost stands, and the way it faces (from the crossing into the new ground).</summary>
        public bool TryOutpost(out Vector3 at, out Vector3 facing)
        {
            var c = _founded;
            if (c == null || c.Outpost == null) { at = facing = Vector3.zero; return false; }
            at = c.Outpost.position;
            facing = c.Outpost.forward;
            return true;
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
            var rising = false;
            if (c.Table != null && c.TableBorn >= 0f)
            {
                var u = Mathf.Clamp01((Time.time - c.TableBorn) / Mathf.Max(0.01f, tableSeconds));
                var k = Mathf.Max(0.0001f, CubicBezier.EaseOut.Evaluate(u));
                c.Table.localScale = new Vector3(1f, k, 1f);
                if (c.TableShadow != null) c.TableShadow.localScale = new Vector3(k, 1f, k);
                rising = u < 1f;
            }

            var progress = Mathf.Clamp01((Time.time - c.Started) / Mathf.Max(0.01f, buildSeconds));
            if (c.Deck != null)
            {
                // Plank by plank at a steady pace: a build that eased out would lay the far planks in a rush.
                c.Built = progress;
                AnimateBits(c);
            }
            else
            {
                c.Built = CubicBezier.EaseOut.Evaluate(progress);
                if (c.Span != null) c.Span.localScale = new Vector3(1f, 1f, Mathf.Max(0.0001f, c.Built));
            }

            var walking = c.Porter != null && c.Porter.gameObject.activeSelf && progress > 0f;
            if (c.Porter != null && c.Porter.gameObject.activeSelf) WalkPorter(c, progress);

            var unfolding = false;
            if (c.Outpost != null && c.Founded >= 0f)
            {
                var u = Mathf.Clamp01((Time.time - c.Founded) / 0.9f);
                c.Outpost.localScale = Vector3.one * Mathf.Max(0.0001f, CubicBezier.EaseOut.Evaluate(u));
                unfolding = u < 1f;
            }
            return rising || progress < 1f || walking || unfolding || _pending.Count > 0 && c.Shown < c.Bits.Count;
        }

        /// <summary>Pops in the bridge's pieces the build has reached: each drops a little into place as it grows.</summary>
        private void AnimateBits(Crossing c)
        {
            var allDone = true;
            for (var i = c.Shown; i < c.Bits.Count; i++)
            {
                var bit = c.Bits[i];
                if (bit.T == null) continue;
                var s = PlankPop <= 0f ? (c.Built >= bit.At ? 1f : 0f) : Mathf.Clamp01((c.Built - bit.At) / PlankPop);
                var k = CubicBezier.EaseOut.Evaluate(s);
                if (s <= 0f) bit.T.localScale = Vector3.one * 0.0001f;
                else if (bit.Axis < 0)
                {
                    bit.T.localScale = bit.Scale * Mathf.Max(0.0001f, k);
                    bit.T.localPosition = bit.Position + Vector3.up * (PlankLower * (1f - k));
                }
                else
                {
                    var scale = bit.Scale;
                    scale[bit.Axis] = Mathf.Max(0.0001f, scale[bit.Axis] * k);
                    bit.T.localScale = scale;
                    bit.T.localPosition = bit.From + (bit.Position - bit.From) * k;
                }
                if (s < 1f) allDone = false;
                else if (allDone) c.Shown = i + 1;
            }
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
            else
            {
                // Land on the far top's very edge (the paper table's drawn edge, which is wider than the surface it
                // stands for), a hair in: the deck meets the top there, its sag hangs in the open over the drop, and
                // the far posts (planted just past the deck's end) stand on the top. Landing further in would sink the
                // last planks into the table.
                if (NeedsTable(to))
                {
                    var hx = to.HalfX * TableOversize;
                    var hz = to.HalfZ * TableOversize;
                    tb = new Vector2(Mathf.Clamp(fa.x, tc.x - hx, tc.x + hx), Mathf.Clamp(fa.y, tc.y - hz, tc.y + hz));
                }
                var inward = tc - tb;
                if (inward.sqrMagnitude > 1e-6f) tb += inward.normalized * Mathf.Min(0.001f, inward.magnitude);
            }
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

        // ------------------------------------------------------------------ the paper table

        /// <summary>A surface the village invented in an unscanned room: it needs a table under it to stand on.</summary>
        private bool NeedsTable(RoomSurface to)
        {
            if (room?.Map == null || room.Map.IsRealRoom || to == null) return false;
            if (to.Kind == SurfaceKind.Floor || to == room.Map.Home) return false;
            return to.Id == RoomMap.FoldEast || to.Id == RoomMap.FoldWest;
        }

        /// <summary>
        /// A folded paper table under a fallback surface: a top a little larger than the surface, an apron, four
        /// legs folded into an L down to the floor with a low stretcher, ink lines along its edges, and a
        /// contact shadow on the floor, so it reads as furniture standing in the room, not a plate in the air.
        /// Built at once (a dozen pieces) and raised from the floor in <see cref="Animate"/>.
        /// </summary>
        private void MakeTable(Crossing c, RoomSurface s)
        {
            var top = room.ToWorld(s.Center);
            var floor = room.ToWorld(new Vec3(s.Center.x, 0f, s.Center.z));
            var height = Mathf.Max(0.05f, top.y - floor.y);
            var right = room.ToWorld(new Vec3(s.Center.x + 1f, 0f, s.Center.z)) - floor;
            var forward = room.ToWorld(new Vec3(s.Center.x, 0f, s.Center.z + 1f)) - floor;
            right.y = 0f; forward.y = 0f;
            var rot = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward.normalized, Vector3.up) : Quaternion.identity;
            if (forward.sqrMagnitude <= 1e-6f && right.sqrMagnitude > 1e-6f) rot = Quaternion.LookRotation(Vector3.Cross(right.normalized, Vector3.up), Vector3.up);

            var t = new GameObject($"Paper table {s.Id}").transform;
            t.SetParent(c.Root, false);
            t.SetPositionAndRotation(floor, rot);
            t.localScale = new Vector3(1f, 0.0001f, 1f);
            c.Table = t;

            var sx = s.HalfX * 2f * TableOversize;
            var sz = s.HalfZ * 2f * TableOversize;
            const float topThick = 0.01f;
            var none = Quaternion.identity;
            // The top, with an ink line under its edge, and an apron just below it.
            Piece(t, new Vector3(sx, topThick, sz), new Vector3(0f, height - topThick * 0.5f, 0f), FolioPalette.Paper, none, true);
            Piece(t, new Vector3(sx + 0.003f, 0.0035f, sz + 0.003f), new Vector3(0f, height - topThick - 0.0012f, 0f), FolioPalette.Ink, none, false);
            const float apron = 0.026f, inset = 0.012f;
            var ay = height - topThick - apron * 0.5f;
            Piece(t, new Vector3(sx - 2f * inset, apron, 0.002f), new Vector3(0f, ay, -(sz * 0.5f - inset)), FolioPalette.PaperShade, none, false);
            Piece(t, new Vector3(sx - 2f * inset, apron, 0.002f), new Vector3(0f, ay, sz * 0.5f - inset), FolioPalette.PaperShade, none, false);
            Piece(t, new Vector3(0.002f, apron, sz - 2f * inset), new Vector3(-(sx * 0.5f - inset), ay, 0f), FolioPalette.PaperShade, none, false);
            Piece(t, new Vector3(0.002f, apron, sz - 2f * inset), new Vector3(sx * 0.5f - inset, ay, 0f), FolioPalette.PaperShade, none, false);

            // Four legs, each a strip of card folded lengthways into an L, its fold inked.
            var legH = height - topThick;
            const float legW = 0.018f, card = 0.0025f, legInset = 0.016f;
            for (var i = 0; i < 4; i++)
            {
                var gx = (i & 1) == 0 ? -1f : 1f;
                var gz = (i & 2) == 0 ? -1f : 1f;
                var corner = new Vector3(gx * (sx * 0.5f - legInset), legH * 0.5f, gz * (sz * 0.5f - legInset));
                Piece(t, new Vector3(legW, legH, card), corner + new Vector3(-gx * legW * 0.5f, 0f, 0f), FolioPalette.Paper, none, true);
                Piece(t, new Vector3(card, legH, legW), corner + new Vector3(0f, 0f, -gz * legW * 0.5f), FolioPalette.PaperShade, none, true);
                Piece(t, new Vector3(card * 1.3f, legH, card * 1.3f), corner, FolioPalette.Ink, none, false);
            }
            // A low stretcher between the legs, so the four read as one piece of furniture.
            var sy = legH * 0.16f;
            Piece(t, new Vector3(sx - 2f * legInset, 0.008f, card), new Vector3(0f, sy, -(sz * 0.5f - legInset)), FolioPalette.PaperShade, none, false);
            Piece(t, new Vector3(sx - 2f * legInset, 0.008f, card), new Vector3(0f, sy, sz * 0.5f - legInset), FolioPalette.PaperShade, none, false);

            // The contact shadow: soft see-through ink on the floor, darkest under the feet.
            var material = FolioMaterials.SeeThrough;
            if (material == null) return;
            var shadow = new GameObject("Contact shadow").transform;
            shadow.SetParent(c.Root, false);
            shadow.SetPositionAndRotation(floor + Vector3.up * 0.0008f, rot);
            shadow.localScale = new Vector3(0.0001f, 1f, 0.0001f);
            c.TableShadow = shadow;
            const int layers = 4;
            for (var i = 0; i < layers; i++)
            {
                var k = Mathf.Lerp(1.25f, 0.9f, i / (float)(layers - 1));
                Shade(shadow, PaperMeshes.Plinth, new Vector3(sx * k / 1.06f, 0.0001f, sz * k / 1.06f), new Vector3(0f, i * 0.0002f, 0f), 0.07f, material);
            }
            for (var i = 0; i < 4; i++)
            {
                var gx = (i & 1) == 0 ? -1f : 1f;
                var gz = (i & 2) == 0 ? -1f : 1f;
                var foot = new Vector3(gx * (sx * 0.5f - legInset), 0.001f, gz * (sz * 0.5f - legInset));
                Shade(shadow, PaperMeshes.Blot, new Vector3(0.05f, 0.0001f, 0.05f), foot, 0.12f, material);
                Shade(shadow, PaperMeshes.Blot, new Vector3(0.026f, 0.0001f, 0.026f), foot + Vector3.up * 0.0002f, 0.2f, material);
            }
        }

        private static void Shade(Transform parent, Mesh mesh, Vector3 scale, Vector3 localPos, float alpha, Material material)
        {
            var go = new GameObject("Shadow layer");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var colour = FolioPalette.Ink;
            colour.a = alpha;
            Tint(r, colour);
        }

        // ------------------------------------------------------------------ the rope bridge

        /// <summary>
        /// A paper rope bridge from A to B: two posts at each end, one each side of the deck, planks hung on a catenary
        /// (each turned to the curve, a little askew, with an ink line under it), one rope handrail each side on its own
        /// shallower curve, from the left posts to the left posts and the right to the right, and a string from each
        /// rail down to the end of every plank on its side. Every piece is a <see cref="Bit"/> that appears when the
        /// build reaches it, so the bridge goes out plank by plank with its ropes. The near posts stand just behind
        /// the shore, the far ones just past the deck's end, on the far top.
        /// </summary>
        private void MakeBridge(Crossing c)
        {
            var d = c.B - c.A;
            var flat = new Vector3(d.x, 0f, d.z);
            var deck = new GameObject("Rope bridge").transform;
            deck.SetParent(c.Root, false);
            deck.SetPositionAndRotation(c.A, Quaternion.LookRotation(flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward, Vector3.up));
            c.Deck = deck;
            c.Length = flat.magnitude;
            c.Rise = d.y;
            var span = Mathf.Max(0.01f, Mathf.Sqrt(c.Length * c.Length + c.Rise * c.Rise));
            c.Sag = RopeBridge.Sag(span);
            var n = RopeBridge.Planks(span);
            var pitch = c.Length / n;
            var seed = ((int)(c.A.x * 1000f) * 73856093 ^ (int)(c.B.z * 1000f) * 19349663) & 0x3fffffff;
            var lastAt = 1f - PlankPop;

            // Near posts first, far posts last: the far ones are planted with the last plank, as the handrails reach them.
            var lastPlankAt = (n - 1) / (float)n * lastAt;
            for (var side = -1; side <= 1; side += 2)
            {
                Post(c, new Vector3(side * RailOut, 0f, -0.005f), 0f);
                Post(c, new Vector3(side * RailOut, c.Rise, c.Length + 0.007f), lastPlankAt);
            }

            var railSag = c.Sag * RopeBridge.RailSagShare;
            for (var i = 0; i < n; i++)
            {
                var t = RopeBridge.PlankAt(i, n);
                var at = i / (float)n * lastAt;
                var y = c.Rise * t + RopeBridge.Drop(t, c.Sag);
                var slope = c.Length > 1e-4f ? (c.Rise + RopeBridge.Slope(t, c.Sag)) / c.Length : 0f;
                var pitchDeg = -Mathf.Atan(slope) * Mathf.Rad2Deg;
                var h = Hash(seed + i * 31);
                var yaw = (h - 0.5f) * 9f;
                var roll = (Hash(seed + i * 17 + 5) - 0.5f) * 5f;
                var rot = Quaternion.Euler(pitchDeg, yaw, roll);
                var length = DeckWidth * (0.94f + 0.12f * Hash(seed + i * 7 + 3));
                var plank = new Vector3(length, PlankThick, pitch * 0.74f);
                var tone = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.35f + 0.5f * h);
                var centre = new Vector3((Hash(seed + i * 13) - 0.5f) * 0.003f, y - PlankThick * 0.5f, t * c.Length);
                LaterBit(c, deck, plank, centre, tone, rot, at, true, null, -1);
                // An ink line under each plank, a hair larger, so the planks are drawn, not just lit.
                LaterBit(c, deck, new Vector3(length + 0.0016f, 0.0012f, plank.z + 0.0016f), centre + rot * new Vector3(0f, -PlankThick * 0.5f - 0.0004f, 0f),
                         FolioPalette.Ink, rot, at, false, null, -1);

                // The handrail ropes: one segment per plank on each side, hung from the posts on that side, and a
                // string let down from the rail to the end of the plank on that side.
                for (var side = -1; side <= 1; side += 2)
                {
                    var x = side * RailOut;
                    var t0 = i / (float)n;
                    var t1 = (i + 1) / (float)n;
                    var p0 = new Vector3(x, PostHeight + c.Rise * t0 + RopeBridge.Drop(t0, railSag), t0 * c.Length);
                    var p1 = new Vector3(x, PostHeight + c.Rise * t1 + RopeBridge.Drop(t1, railSag), t1 * c.Length);
                    Rope(c, deck, p0, p1, RopeThick, FolioPalette.InkDim, at);
                    var railAt = new Vector3(x, PostHeight + c.Rise * t + RopeBridge.Drop(t, railSag), t * c.Length);
                    var plankEnd = new Vector3(side * length * 0.5f, y, t * c.Length);
                    Rope(c, deck, railAt, plankEnd, RopeThick * 0.6f, FolioPalette.InkDim, at);
                }
                // The lower ropes the planks are tied to, along both edges of the deck.
                for (var side = -1; side <= 1; side += 2)
                {
                    var t0 = i / (float)n;
                    var t1 = (i + 1) / (float)n;
                    var x = side * length * 0.5f;
                    var p0 = new Vector3(x, c.Rise * t0 + RopeBridge.Drop(t0, c.Sag) - PlankThick * 0.5f, t0 * c.Length);
                    var p1 = new Vector3(x, c.Rise * t1 + RopeBridge.Drop(t1, c.Sag) - PlankThick * 0.5f, t1 * c.Length);
                    Rope(c, deck, p0, p1, RopeThick * 0.8f, FolioPalette.Ink, at);
                }
            }
        }

        /// <summary>A paper post with an ink cap and a knot of rope at its top.</summary>
        private void Post(Crossing c, Vector3 foot, float at)
        {
            var h = PostHeight + 0.006f;
            // Sunk 3 mm into what it stands on, and grown up from there, so it never floats while it is planted.
            var root = foot - Vector3.up * 0.003f;
            LaterBit(c, c.Deck, new Vector3(0.0045f, h, 0.0045f), root + Vector3.up * (h * 0.5f), FolioPalette.PaperShade, Quaternion.identity, at, false, root, 1);
            var cap = root + Vector3.up * (h - 0.002f);
            // The cap rides up on the post's top as it grows.
            LaterBit(c, c.Deck, new Vector3(0.0058f, 0.004f, 0.0058f), cap, FolioPalette.Ink, Quaternion.identity, at, false, root, 1);
        }

        /// <summary>A straight length of rope between two deck-space points.</summary>
        private void Rope(Crossing c, Transform deck, Vector3 p0, Vector3 p1, float thick, Color colour, float at)
        {
            var d = p1 - p0;
            var len = d.magnitude;
            if (len < 1e-5f) return;
            var rot = Quaternion.LookRotation(d / len, Mathf.Abs(d.y) > len * 0.95f ? Vector3.forward : Vector3.up);
            // Drawn out from p0 along its own z, so a rope pays out from where it is tied rather than floating in.
            LaterBit(c, deck, new Vector3(thick, thick, len + thick * 0.6f), (p0 + p1) * 0.5f, colour, rot, at, false, p0, 2);
        }

        /// <summary>
        /// Queues a bridge piece; once made it is registered to appear when the build reaches <paramref name="at"/>:
        /// grown and lowered into place (axis -1), or drawn out from <paramref name="from"/> along its local axis 1 or 2.
        /// </summary>
        private void LaterBit(Crossing c, Transform parent, Vector3 size, Vector3 localPos, Color colour, Quaternion rotation, float at, bool? shadows,
                              Vector3? from, int axis)
        {
            _pending.Enqueue(() =>
            {
                if (parent == null) return;
                var t = Piece(parent, size, localPos, colour, rotation, shadows);
                c.Bits.Add(new Bit { T = t, Scale = size, Position = localPos, From = from ?? localPos, Axis = axis, At = at });
                // Sorted by when they appear, so AnimateBits can skip the finished front of the list.
                var i = c.Bits.Count - 1;
                while (i > 0 && c.Bits[i - 1].At > at) { var tmp = c.Bits[i - 1]; c.Bits[i - 1] = c.Bits[i]; c.Bits[i] = tmp; i--; }
                if (i < c.Shown) c.Shown = i;
                if (c.Built < at || PlankPop > 0f && c.Built < at + PlankPop) t.localScale = Vector3.one * 0.0001f;
                if (!c.Moving) Wake(c);
            });
            enabled = true; // Update makes it
        }

        private static float Hash(int n)
        {
            unchecked
            {
                var h = (uint)n * 747796405u + 2891336453u;
                h = ((h >> (int)((h >> 28) + 4u)) ^ h) * 277803737u;
                h = (h >> 22) ^ h;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // ------------------------------------------------------------------ ropes and ladders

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

        // ------------------------------------------------------------------ the outpost

        /// <summary>
        /// The outpost at the crossing's far end, facing from the crossing into the new ground: a vermilion flag
        /// by the bridge head, a tent and a hut with a lit window a little way in, two crates, and a paper sign on
        /// a stake with the place's name. It unfolds from a point over most of a second, so its pieces are made
        /// over the first few frames of that without being missed.
        /// </summary>
        private Transform MakeOutpost(Expansion e, Crossing c, Transform parent)
        {
            var root = new GameObject($"Outpost {e.OutpostName}").transform;
            root.SetParent(parent, false);
            var into = c.B - c.A;
            var to = room?.Map?.Find(e.ToId);
            if (to != null && to.Kind != SurfaceKind.Floor)
            {
                var centre = room.ToWorld(to.Center) - c.B;
                if (new Vector2(centre.x, centre.z).sqrMagnitude > 0.0004f) into = centre;
            }
            into.y = 0f;
            root.SetPositionAndRotation(c.OutpostAt, Quaternion.LookRotation(into.sqrMagnitude > 1e-6f ? into.normalized : Vector3.forward, Vector3.up));
            root.localScale = Vector3.one * 0.0001f;
            var none = Quaternion.identity;

            // The flag by the bridge head: an ink pole and a vermilion pennant, the one accent here.
            Later(root, new Vector3(0.0018f, 0.078f, 0.0018f), new Vector3(0.03f, 0.039f, 0.012f), FolioPalette.Ink);
            Later(root, new Vector3(0.028f, 0.016f, 0.0012f), new Vector3(0.044f, 0.068f, 0.012f), FolioPalette.Accent, Quaternion.Euler(0f, -12f, 0f));

            // The tent: a folded gable of paper with an ink ridge and a dark doorway.
            var tent = Child(root, "Tent", new Vector3(-0.03f, 0f, 0.058f), Quaternion.Euler(0f, 24f, 0f));
            LaterMesh(tent, PaperMeshes.GableRoof, new Vector3(0.044f, 0.058f, 0.05f), Vector3.zero, FolioPalette.Paper, none);
            Later(tent, new Vector3(0.0016f, 0.0016f, 0.052f), new Vector3(0f, 0.6f * 0.058f, 0f), FolioPalette.Ink);
            Later(tent, new Vector3(0.01f, 0.016f, 0.0008f), new Vector3(0f, 0.008f, -0.0253f), FolioPalette.Ink);

            // The hut: card walls, a shaded roof, an ink door and a lit window.
            var hut = Child(root, "Hut", new Vector3(0.034f, 0f, 0.08f), Quaternion.Euler(0f, -16f, 0f));
            Later(hut, new Vector3(0.032f, 0.024f, 0.03f), new Vector3(0f, 0.012f, 0f), FolioPalette.Paper);
            LaterMesh(hut, PaperMeshes.GableRoof, new Vector3(0.04f, 0.032f, 0.036f), new Vector3(0f, 0.024f, 0f), FolioPalette.PaperShade, none);
            Later(hut, new Vector3(0.041f, 0.0015f, 0.037f), new Vector3(0f, 0.0238f, 0f), FolioPalette.Ink);
            Later(hut, new Vector3(0.008f, 0.014f, 0.0008f), new Vector3(-0.006f, 0.007f, -0.0153f), FolioPalette.Ink);
            Later(hut, new Vector3(0.006f, 0.006f, 0.0008f), new Vector3(0.008f, 0.014f, -0.0153f), FolioPalette.Glow);

            // Two crates carried over the bridge.
            Later(root, new Vector3(0.012f, 0.012f, 0.012f), new Vector3(-0.004f, 0.006f, 0.022f), FolioPalette.PaperShade, Quaternion.Euler(0f, 18f, 0f));
            Later(root, new Vector3(0.009f, 0.009f, 0.009f), new Vector3(0.008f, 0.0045f, 0.03f), FolioPalette.PaperShade, Quaternion.Euler(0f, -9f, 0f));

            // The sign: a stake and a paper slip with the place's name, turned to the viewer.
            Later(root, new Vector3(0.0016f, 0.052f, 0.0016f), new Vector3(-0.036f, 0.026f, 0.012f), FolioPalette.Ink);
            var sign = Child(root, "Sign", new Vector3(-0.036f, 0.062f, 0.012f), none);
            sign.gameObject.AddComponent<FaceCamera>();
            Later(sign, new Vector3(0.116f, 0.026f, 0.0015f), new Vector3(0f, 0f, 0.0012f), FolioPalette.Ink);
            Later(sign, new Vector3(0.112f, 0.022f, 0.002f), Vector3.zero, FolioPalette.Paper);

            var label = new GameObject("Name").AddComponent<TextMeshPro>();
            label.transform.SetParent(sign, false);
            label.transform.localPosition = new Vector3(0f, 0f, -0.0016f);
            label.text = ModelText.Safe(e.OutpostName);
            label.fontSize = 0.13f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = FolioPalette.Ink;
            label.rectTransform.sizeDelta = new Vector2(0.104f, 0.02f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.Voice();
            label.FitInside(0.5f); // one line that shrinks to fit, never cut
            return root;
        }

        private static Transform Child(Transform parent, string name, Vector3 localPos, Quaternion localRot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = localRot;
            return t;
        }

        /// <summary>
        /// The porter: a villager-sized paper doll (an ochre tunic, a round head with ink eyes, two legs that step, one
        /// arm swinging and one raised to the plank on its shoulder), every main piece rimmed in ink like the villagers.
        /// Its feet are at its root, facing +z; <see cref="WalkPorter"/> moves it along the deck.
        /// </summary>
        private Transform MakePorter(Crossing c, Transform parent)
        {
            var root = new GameObject("Porter").transform;
            root.SetParent(parent, false);
            var body = new GameObject("Body").transform;
            body.SetParent(root, false);
            var s = PorterFigure;
            // Figure units, as VillagerView: 2 tall from y = -1 (the feet) to 1, a little deeper than wide.
            body.localPosition = new Vector3(0f, s, 0f);
            body.localScale = new Vector3(s, s, s * 1.4f);
            var none = Quaternion.identity;
            var hose = Color.Lerp(FolioPalette.InkDim, PorterTunic, 0.2f);
            var skin = Color.Lerp(Color.Lerp(FolioPalette.Paper, FolioPalette.Glow, 0.15f), new Color(0.48f, 0.32f, 0.22f), 0.35f);
            c.PorterLegL = DollLimb(body, new Vector3(-0.15f, -0.56f, 0f), 0.4f, 0.17f, hose);
            c.PorterLegR = DollLimb(body, new Vector3(0.15f, -0.56f, 0f), 0.4f, 0.17f, hose);
            var tunic = Piece(body, Vector3.one, Vector3.zero, PorterTunic, none, true);
            tunic.GetComponent<MeshFilter>().sharedMesh = PaperMeshes.DollBody;
            InkRim(tunic);
            var head = Piece(body, Vector3.one, Vector3.zero, skin, none, true);
            head.GetComponent<MeshFilter>().sharedMesh = PaperMeshes.DollHead;
            InkRim(head);
            for (var side = -1; side <= 1; side += 2)
                Piece(head, new Vector3(0.065f, 0.075f, 0.02f), new Vector3(0.11f * side, 0.66f, 0.065f), FolioPalette.Ink, none, false);
            var sleeve = Color.Lerp(PorterTunic, FolioPalette.Ink, 0.18f);
            DollLimb(body, new Vector3(-0.33f, 0.19f, 0.13f), 0.6f, 0.13f, sleeve).localRotation = Quaternion.Euler(0f, 0f, -8f);
            // The right arm reaches up to steady the plank on the shoulder.
            DollLimb(body, new Vector3(0.33f, 0.19f, 0.13f), 0.6f, 0.13f, sleeve).localRotation = Quaternion.Euler(0f, 0f, 140f);
            // The plank it carries out, along the way it walks; it is set down at the far end and gone on the way back.
            var load = Piece(body, new Vector3(0.42f, 0.18f, 1.5f), new Vector3(0.52f, 0.62f, 0f), Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.5f), none, false);
            load.name = "Plank";
            InkRim(load);
            c.PorterLoad = load;
            root.localScale = Vector3.one * 0.0001f; // waits for the table
            return root;
        }

        /// <summary>A leg or an arm of the porter: a pivot with a strip of card hanging down from it, in figure units.</summary>
        private Transform DollLimb(Transform body, Vector3 pivot, float length, float width, Color colour)
        {
            var root = new GameObject("Limb").transform;
            root.SetParent(body, false);
            root.localPosition = pivot;
            var strip = Piece(root, new Vector3(width, length, 0.1f), new Vector3(0f, -length * 0.5f, 0f), colour, Quaternion.identity, false);
            InkRim(strip);
            return root;
        }

        /// <summary>An ink line round a piece: a slightly larger copy drawn with only its back faces, as the villagers have.</summary>
        private static void InkRim(Transform piece)
        {
            var mf = piece != null ? piece.GetComponent<MeshFilter>() : null;
            var material = FolioMaterials.BackFaces;
            if (mf == null || mf.sharedMesh == null || material == null) return;
            var bounds = mf.sharedMesh.bounds;
            var size = Vector3.Scale(bounds.size, piece.localScale);
            // About 0.06 figure units of line on every side, whatever the piece's size.
            var grow = new Vector3(1f + 0.12f / Mathf.Max(0.05f, size.x), 1f + 0.12f / Mathf.Max(0.05f, size.y), 1f + 0.12f / Mathf.Max(0.05f, size.z));
            var shell = new GameObject("Ink");
            shell.transform.SetParent(piece, false);
            shell.transform.localPosition = bounds.center - Vector3.Scale(bounds.center, grow);
            shell.transform.localScale = grow;
            shell.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = shell.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Tint(r, FolioPalette.Ink);
        }

        /// <summary>
        /// Walks the porter along the built deck (RopeBridge.PorterAt): out with a plank on the shoulder, facing the far
        /// end, and back for the next without one, feet on the planks, legs stepping. Hidden until the build starts.
        /// </summary>
        private static void WalkPorter(Crossing c, float progress)
        {
            if (progress <= 0f)
            {
                c.Porter.localScale = Vector3.one * 0.0001f; // waits for the table
                return;
            }
            c.Porter.localScale = Vector3.one;
            // Its clock starts with the build: out with the first plank as soon as there is a shore to leave from.
            var along = RopeBridge.PorterAt(Time.time - c.Started, c.Built, PorterLegsPerSecond, out var outbound);
            var here = c.PointAt(along);
            var dir = c.PointAt(Mathf.Min(1f, along + 0.02f)) - c.PointAt(Mathf.Max(0f, along - 0.02f));
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) { dir = c.B - c.A; dir.y = 0f; }
            if (!outbound) dir = -dir;
            c.Porter.position = here;
            if (dir.sqrMagnitude > 1e-8f) c.Porter.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (c.PorterLoad != null && c.PorterLoad.gameObject.activeSelf != outbound) c.PorterLoad.gameObject.SetActive(outbound);
            var swing = Mathf.Sin(Time.time * PorterSteps * Mathf.PI * 2f) * 24f;
            if (c.PorterLegL != null) c.PorterLegL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (c.PorterLegR != null) c.PorterLegR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        }

        // ------------------------------------------------------------------ pieces

        /// <summary>Queues a piece to be made on a later frame (skipped if its parent is gone by then).</summary>
        private void Later(Transform parent, Vector3 size, Vector3 localPos, Color colour, Quaternion? rotation = null)
        {
            var rot = rotation ?? Quaternion.identity;
            _pending.Enqueue(() => { if (parent != null) Piece(parent, size, localPos, colour, rot, null); });
            enabled = true; // Update makes it
        }

        private void LaterMesh(Transform parent, Mesh mesh, Vector3 size, Vector3 localPos, Color colour, Quaternion rotation)
        {
            _pending.Enqueue(() =>
            {
                if (parent == null) return;
                var t = Piece(parent, size, localPos, colour, rotation, null);
                t.GetComponent<MeshFilter>().sharedMesh = mesh;
            });
            enabled = true;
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
            Tint(r, colour);
            return go.transform;
        }

        private static void Tint(Renderer r, Color colour)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            _block.Clear();
            _block.SetColor(BaseColorId, colour);
            r.SetPropertyBlock(_block);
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
