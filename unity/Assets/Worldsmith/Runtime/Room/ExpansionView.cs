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
    /// island's shore while a porter walks the curve carrying the next one out. A rope or ladder grows along its length.
    /// The far end is a real surface on a scanned room. In a room the headset could not scan, the village
    /// raises its own paper table there (legs down to the floor and a soft contact shadow), and only when an
    /// expedition sets out for it, so nothing hangs in the air beside the book before then; a warm grey paper floor
    /// unrolls under the book's desk and the table with it, with a contact shadow under each, so neither hovers over
    /// a void. When the crossing is done an outpost unfolds at its far end: a tent, a hut, a crate and a paper sign
    /// with the new ground's name. The porter and two settlers are paper dolls cut like the villagers, at a villager's
    /// size and turned three-quarter on to the viewer as the villagers are (DollFacing): once the bridge is laid the
    /// settlers cross it, one carrying the vermilion flag, which it plants by the bridge head, and one a crate, which
    /// it stacks on the crate there, and the porter sets its last plank down beside the tent.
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

        /// <summary>A plank of a bridge has just gone down, at this world point (FolioAudio knocks it).</summary>
        public static event System.Action<Vector3> PlankLaid;
        /// <summary>The settlers' flag has just been planted at an outpost, at this world point (FolioAudio snaps it, and the settlers cheer).</summary>
        public static event System.Action<Vector3> FlagRaised;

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
        // Each plank goes down up to this many seconds early or late (RopeBridge.LaidAt keeps them in order).
        private const float KnockJitterSeconds = 0.06f;
        // The fallback paper table's top is this much larger than the surface it stands for (room for the outpost).
        private const float TableOversize = 1.25f;
        // The paper table's ink line (metres, round every piece and along its folds, about the island buildings' line at
        // the distance it is filmed), its skirt's depth, card and vermilion band, the pleats' spacing, and the folded
        // tabs its legs stand on.
        private const float TableInk = 0.0007f, Skirt = 0.026f, SkirtCard = 0.0016f, SkirtBand = 0.0045f, PleatEvery = 0.04f;
        private const float FootTab = 0.026f, FootCard = 0.0015f;
        private static readonly int InkMarksId = Shader.PropertyToID("_InkMarks");
        // The porter's one-way walks a second along the bridge while it is being laid.
        private const float PorterLegsPerSecond = 0.62f;
        private static readonly Color PorterTunic = new Color(0.80f, 0.55f, 0.26f);
        // The two settlers' tunics: a blue flag bearer and a green crate carrier.
        private static readonly Color FlagTunic = new Color(0.30f, 0.48f, 0.66f), CrateTunic = new Color(0.42f, 0.58f, 0.33f);
        // A doll's size when there is no island to match it to (metres per figure unit: a villager's).
        private const float DollFallbackSize = 0.0144f;
        // The longest the settlers take to cross (seconds), the gap between the two setting off, and the doll's
        // quickest and slowest walk (metres a second).
        private const float SettlerCrossing = 1.8f, SettlerGap = 0.45f, DollFastest = 0.22f, DollSlowest = 0.05f;
        // Where the dolls go on the far side, in the outpost's frame (x to the right, z into the new ground, from the
        // bridge head): through a point just off the bridge, between its far posts, to a spot of their own, clear of the
        // crate, the tent and the hut.
        // Each spot is at least 2 cm from the bridge's far posts and the sign's stake, so no post stands across a doll.
        private static readonly Vector3[] FlagWay = { new Vector3(0.004f, 0f, 0.013f), new Vector3(0.03f, 0f, 0.026f) };
        private static readonly Vector3[] CrateWay = { new Vector3(-0.004f, 0f, 0.012f), new Vector3(-0.019f, 0f, 0.026f) };
        // Where the flag bearer plants the flag: at its outer side (away from the bridge), never in front of it.
        private static readonly Vector3 FlagAt = new Vector3(0.042f, 0f, 0.03f);
        private static readonly Vector3[] PorterWay = { new Vector3(0.01f, 0f, 0.014f), new Vector3(0.012f, 0f, 0.052f) };
        // The crate already at the outpost (its foot, in the outpost's frame) and its size, and the size of the one carried over.
        private static readonly Vector3 CrateAt = new Vector3(-0.006f, 0f, 0.03f);
        // Where the porter lays its last plank, beside its spot (the plank's middle, in the outpost's frame).
        private static readonly Vector3 PlankDownAt = new Vector3(0.002f, 0f, 0.054f);
        private const float CrateSize = 0.012f, CarriedCrate = 0.009f;
        // The flag the settler carries: pole height and the pennant's size (metres).
        private const float FlagPole = 0.06f;
        private static readonly Vector2 Pennant = new Vector2(0.024f, 0.015f);
        // The paper floor in an unscanned room: its margin round the desk and the tables, its thickness, and its colour
        // (a warm grey a little under half of white). It gives off a light of its own (FloorLight, the paper shader's
        // self light), so it reads at about a third of white even in the desk's shadow, where it rendered near black,
        // and fades into the room through a few see-through bands (FloorFade) instead of stopping at a hard edge.
        private const float FloorMargin = 1.2f, FloorThick = 0.002f, FloorLight = 0.75f;
        private static readonly Color FloorPaper = new Color(0.46f, 0.41f, 0.37f);
        private const int FloorFadeBands = 4;
        private const float FloorFadeStep = 0.6f, FloorFadeAlpha = 0.35f;
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private Transform _floor;
        private float _floorBorn = -1f;
        private bool _floorGrowing;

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
            public bool Knock;   // a plank: it knocks (PlankLaid) as it goes down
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
            public Walker Porter;
            public float PorterAlong;     // where the porter is on the deck (0..1) while the bridge is laid
            public bool PorterFreed;      // the bridge is done: the porter has left the shuttle for the outpost
            public List<Walker> Settlers; // the flag bearer and the crate carrier, once the bridge is laid
            public Transform Flag, Crate, SetDown;
            public float FlagPlanted = -1f, CrateStacked = -1f, PlankDown = -1f;
            public Vector3 FlagFrom, FlagTo, CrateFrom;
            public Quaternion CrateTurn;
            public Vector3 A, B;          // world-space ends
            public float Started;
            public float Built;
            public Transform Table;       // the paper table raised for a fallback surface, or null
            public Transform TableShadow;
            public float TableBorn = -1f;
            public Transform Outpost;
            public string OutpostName;    // the name on the outpost's sign
            public float Founded = -1f;
            public Vector3 OutpostAt;
            public Quaternion OutpostRot = Quaternion.identity; // the outpost's frame: z from the crossing into the new ground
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
            c.Porter = MakePorter(c);
            c.OutpostAt = b;
            c.OutpostRot = OutpostFacing(c, to);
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
                c.OutpostName = e.OutpostName;
                c.Founded = Time.time;
            }
            if (_floorBorn >= 0f) _floorBorn = Mathf.Min(_floorBorn, Time.time - tableSeconds);
            FreePorter(c);
            _founded = c;
            Wake(c);
        }

        /// <summary>
        /// A new page turns: what stands of the expansion (its crossings, tables, outposts and the paper floor) is let go of
        /// at once, as Clear does, but fades out over <paramref name="seconds"/> (FadeAway) with the old world going over on
        /// the leaf, rather than blinking off as the turn begins (round 14, V5: the bridge popped out at 1:29.1). Nothing in
        /// it is built on or animated again; Clear afterwards finds nothing left.
        /// </summary>
        public void FadeOff(float seconds)
        {
            if (_crossings.Count == 0 && _floor == null) return;
            var leaving = new GameObject("Expansion (fading away)").transform;
            leaving.SetParent(transform, false);
            foreach (var c in _crossings.Values) if (c.Root != null) c.Root.SetParent(leaving, true);
            _crossings.Clear();
            if (_floor != null) _floor.SetParent(leaving, true);
            _floor = null;
            Clear();
            leaving.gameObject.AddComponent<FadeAway>().Begin(seconds);
        }

        public void Clear()
        {
            _pending.Clear();
            foreach (var c in _crossings.Values) if (c.Root != null) Destroy(c.Root.gameObject);
            _crossings.Clear();
            if (_floor != null) Destroy(_floor.gameObject);
            _floor = null;
            _floorBorn = -1f;
            _floorGrowing = false;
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

        /// <summary>
        /// How far the latest crossing's paper table has risen, 0..1 as drawn (the eased height); 1 when it has no table or
        /// there is no crossing. For a camera that should cut in only once the table stands.
        /// </summary>
        public float LatestTableRisen
        {
            get
            {
                var c = _latest;
                if (c == null || c.Root == null || c.Table == null || c.TableBorn < 0f) return 1f;
                var u = Mathf.Clamp01((Time.time - c.TableBorn) / Mathf.Max(0.01f, tableSeconds));
                return CubicBezier.EaseOut.Evaluate(u);
            }
        }

        /// <summary>Seconds since the latest crossing's paper table began to rise; 0 with none.</summary>
        public float LatestTableAge
        {
            get
            {
                var c = _latest;
                return c == null || c.Root == null || c.TableBorn < 0f ? 0f : Mathf.Max(0f, Time.time - c.TableBorn);
            }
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

        /// <summary>
        /// Where the settlers' flag stands at the latest outpost once planted (FlagJob), whether or not it has been planted
        /// yet: its foot, its pole's height and how far its pennant reaches out from the pole. A recording that frames a
        /// line at the outpost before the flag is planted keeps the line clear of it (round 21's film: the pennant was
        /// planted over a villager's words mid-shot). False with no outpost.
        /// </summary>
        public bool TryOutpostFlag(out Vector3 foot, out float pole, out float pennantDown, out float reach)
        {
            var c = _founded;
            if (c == null || c.Outpost == null || c.Flag == null) { foot = default; pole = pennantDown = reach = 0f; return false; }
            foot = c.FlagPlanted >= 0f ? c.FlagTo : OutpostPoint(c, FlagAt);
            pole = FlagPole;
            pennantDown = Pennant.y;
            reach = Pennant.x;
            return true;
        }

        /// <summary>The name on the latest outpost's sign (what TryOutpost stands at), or null when there is none.</summary>
        public string OutpostName => _founded != null && _founded.Outpost != null ? _founded.OutpostName : null;

        /// <summary>The latest outpost's sign (its stake's board and name, turned to the viewer), or null when there is none.</summary>
        public Transform OutpostSign => _founded != null && _founded.Outpost != null ? _founded.Outpost.Find("Sign") : null;

        private void Update()
        {
            var frameStart = Time.realtimeSinceStartup;
            while (_pending.Count > 0)
            {
                _pending.Dequeue()();
                if (Time.realtimeSinceStartup - frameStart > FrameBudget) break;
            }
            if (_floor != null && _floorGrowing)
            {
                // The floor unrolls from under the desk with the first table, a little quicker than the table rises.
                var u = Mathf.Clamp01((Time.time - _floorBorn) / Mathf.Max(0.01f, tableSeconds * 0.7f));
                var k = Mathf.Max(0.0001f, CubicBezier.EaseOut.Evaluate(u));
                _floor.localScale = new Vector3(k, 1f, k);
                _floorGrowing = u < 1f;
            }
            for (var i = _moving.Count - 1; i >= 0; i--)
            {
                var c = _moving[i];
                if (c.Root == null || !Animate(c)) { c.Moving = false; _moving.RemoveAt(i); }
            }
            if (_moving.Count == 0 && _pending.Count == 0 && !_floorGrowing) enabled = false;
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

            // The dolls keep turning to the viewer as they walk round, so a crossing with dolls on it keeps moving.
            var walking = MoveDolls(c, progress, Time.deltaTime);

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
                if (s > 0f && bit.Knock)
                {
                    // Once, as it starts down; a plank made late (the build ran ahead of the time budget) goes in quietly.
                    bit.Knock = false;
                    c.Bits[i] = bit;
                    if (c.Built - bit.At < PlankPop * 2f) PlankLaid?.Invoke(bit.T.position);
                }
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
        /// A paper-craft stand under a fallback surface, drawn as the island's buildings are (fold lines in the paper and an
        /// ink line round each piece, see <see cref="Inked"/>), so it reads as part of the paper world and not as a white
        /// block on legs: a card top a little larger than the surface, its edges folded down into a pleated skirt with a
        /// vermilion band along its foot (the shrine's colours), four legs each a strip of card folded lengthways into an
        /// L, standing on folded tabs glued to the floor, a stretcher round them low down, and a contact shadow on the floor.
        /// About sixty small pieces on two shared materials (instanced), built at once and raised from the floor in
        /// <see cref="Animate"/>.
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

            MakeFloor();
            var t = new GameObject($"Paper table {s.Id}").transform;
            t.SetParent(c.Root, false);
            t.SetPositionAndRotation(floor, rot);
            t.localScale = new Vector3(1f, 0.0001f, 1f);
            c.Table = t;

            var sx = s.HalfX * 2f * TableOversize;
            var sz = s.HalfZ * 2f * TableOversize;
            const float topThick = 0.01f;
            var none = Quaternion.identity;
            // The top: a sheet of card with its edges inked.
            Inked(Piece(t, new Vector3(sx, topThick, sz), new Vector3(0f, height - topThick * 0.5f, 0f), FolioPalette.Paper, none, true), TableInk);

            // The skirt: the top's card folded down on every side, just inside its edge, with a vermilion band along its
            // foot and pleats inked on its face every PleatEvery, so the top reads as a folded lid of card.
            var fy = height - topThick - Skirt * 0.5f;
            for (var side = 0; side < 4; side++)
            {
                var alongX = side < 2;
                var sign = (side & 1) == 0 ? -1f : 1f;
                var length = alongX ? sx : sz - 2f * SkirtCard;
                var outward = alongX ? new Vector3(0f, 0f, sign) : new Vector3(sign, 0f, 0f);
                var across = alongX ? Vector3.right : Vector3.forward;
                var middle = outward * ((alongX ? sz : sx) * 0.5f - SkirtCard * 0.5f);
                var size = alongX ? new Vector3(length, Skirt, SkirtCard) : new Vector3(SkirtCard, Skirt, length);
                Inked(Piece(t, size, middle + Vector3.up * fy, FolioPalette.PaperShade, none, false), TableInk);
                var bandSize = alongX ? new Vector3(length + 0.0004f, SkirtBand, SkirtCard + 0.0008f) : new Vector3(SkirtCard + 0.0008f, SkirtBand, length + 0.0004f);
                Piece(t, bandSize, middle + Vector3.up * (height - topThick - Skirt + SkirtBand * 0.5f), FolioPalette.Accent, none, false);
                // The pleats: short ink folds standing on the band, on the skirt's outer face.
                var pleats = Mathf.Max(1, Mathf.FloorToInt(length / PleatEvery));
                var pleatHigh = Skirt - SkirtBand - 0.003f;
                var pleatSize = alongX ? new Vector3(TableInk, pleatHigh, 0.0003f) : new Vector3(0.0003f, pleatHigh, TableInk);
                for (var k = 1; k < pleats; k++)
                {
                    var along = (k / (float)pleats - 0.5f) * length;
                    var at = middle + outward * (SkirtCard * 0.5f + 0.00015f) + across * along;
                    Piece(t, pleatSize, at + Vector3.up * (height - topThick - pleatHigh * 0.5f - 0.0015f), FolioPalette.Ink, none, false);
                }
            }

            // Four legs, each a strip of card folded lengthways into an L (both faces inked, so the fold reads as a
            // crease), standing on a folded tab glued to the floor.
            var legH = height - topThick;
            const float legW = 0.018f, card = 0.0025f, legInset = 0.016f;
            for (var i = 0; i < 4; i++)
            {
                var gx = (i & 1) == 0 ? -1f : 1f;
                var gz = (i & 2) == 0 ? -1f : 1f;
                var corner = new Vector3(gx * (sx * 0.5f - legInset), legH * 0.5f, gz * (sz * 0.5f - legInset));
                Inked(Piece(t, new Vector3(legW, legH, card), corner + new Vector3(-gx * legW * 0.5f, 0f, 0f), FolioPalette.Paper, none, true), TableInk);
                Inked(Piece(t, new Vector3(card, legH, legW), corner + new Vector3(0f, 0f, -gz * legW * 0.5f), FolioPalette.PaperShade, none, true), TableInk);
                var foot = new Vector3(corner.x - gx * FootTab * 0.3f, FloorThick + 0.0002f + FootCard * 0.5f, corner.z - gz * FootTab * 0.3f);
                Inked(Piece(t, new Vector3(FootTab, FootCard, FootTab), foot, FolioPalette.PaperShade, none, false), TableInk);
            }
            // A stretcher round the legs low down, so the four read as one piece of furniture.
            var sy = legH * 0.16f;
            for (var side = 0; side < 4; side++)
            {
                var alongX = side < 2;
                var sign = (side & 1) == 0 ? -1f : 1f;
                var size = alongX ? new Vector3(sx - 2f * legInset, 0.008f, card) : new Vector3(card, 0.008f, sz - 2f * legInset);
                var at = alongX ? new Vector3(0f, sy, sign * (sz * 0.5f - legInset)) : new Vector3(sign * (sx * 0.5f - legInset), sy, 0f);
                Inked(Piece(t, size, at, FolioPalette.PaperShade, none, false), TableInk);
            }

            // The contact shadow: soft see-through ink on the floor, darkest under the feet.
            var material = FolioMaterials.SeeThrough;
            if (material == null) return;
            var shadow = new GameObject("Contact shadow").transform;
            shadow.SetParent(c.Root, false);
            // On the paper floor, if there is one (it is FloorThick deep).
            shadow.SetPositionAndRotation(floor + Vector3.up * (_floor != null ? FloorThick + 0.0006f : 0.0008f), rot);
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

        /// <summary>
        /// The paper floor of an unscanned room: a sheet of warm grey card on the floor under the book's desk and the
        /// tables the village raises beside it, fading into the room at its edges, and a soft contact shadow under the desk, so the
        /// furniture stands on something instead of hovering over a black void. Made once, with the first table, and
        /// unrolled from the middle in <see cref="Update"/>. A scanned room has its own floor and gets none.
        /// </summary>
        private void MakeFloor()
        {
            if (_floor != null || room?.Map == null || room.Map.IsRealRoom) return;
            var map = room.Map;
            var home = map.Home;
            float x0 = home.Center.x - home.HalfX, x1 = home.Center.x + home.HalfX;
            float z0 = home.Center.z - home.HalfZ, z1 = home.Center.z + home.HalfZ;
            foreach (var s in map.Surfaces)
            {
                if (s.Id != RoomMap.FoldEast && s.Id != RoomMap.FoldWest) continue;
                x0 = Mathf.Min(x0, s.Center.x - s.HalfX * TableOversize);
                x1 = Mathf.Max(x1, s.Center.x + s.HalfX * TableOversize);
                z0 = Mathf.Min(z0, s.Center.z - s.HalfZ * TableOversize);
                z1 = Mathf.Max(z1, s.Center.z + s.HalfZ * TableOversize);
            }
            x0 -= FloorMargin; x1 += FloorMargin; z0 -= FloorMargin; z1 += FloorMargin;
            var cx = (x0 + x1) * 0.5f;
            var cz = (z0 + z1) * 0.5f;
            var centre = room.ToWorld(new Vec3(cx, 0f, cz));
            var forward = room.ToWorld(new Vec3(cx, 0f, cz + 1f)) - centre;
            forward.y = 0f;
            var rot = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward.normalized, Vector3.up) : Quaternion.identity;

            _floor = new GameObject("Paper floor").transform;
            _floor.SetParent(transform, false);
            _floor.SetPositionAndRotation(centre, rot);
            _floor.localScale = new Vector3(0.0001f, 1f, 0.0001f);
            _floorBorn = Time.time;
            _floorGrowing = true;
            var none = Quaternion.identity;
            var w = x1 - x0;
            var d = z1 - z0;
            // The sheet takes the room's shadows (the table's legs, the dolls) but casts none of its own, and lights
            // itself enough that it never sinks to black under the desk.
            var sheet = Piece(_floor, new Vector3(w, FloorThick, d), new Vector3(0f, FloorThick * 0.5f + 0.0002f, 0f), FloorPaper, none, false);
            SelfLit(sheet.GetComponent<Renderer>(), FloorLight);

            var material = FolioMaterials.SeeThrough;
            if (material == null) return;
            // Beyond the sheet the floor fades into the room: wider and wider see-through bands of the same paper, so
            // their stacked opacity falls off outward and no edge shows in a wide shot.
            for (var i = 1; i <= FloorFadeBands; i++)
            {
                var grow = 2f * FloorFadeStep * i;
                var band = new GameObject("Floor fade");
                band.transform.SetParent(_floor, false);
                band.transform.localPosition = new Vector3(0f, FloorThick * 0.5f, 0f);
                band.transform.localScale = new Vector3(w + grow, 0.0001f, d + grow);
                band.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
                var br = band.AddComponent<MeshRenderer>();
                br.sharedMaterial = material;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                br.receiveShadows = false;
                var fade = FloorPaper;
                fade.a = FloorFadeAlpha;
                Tint(br, fade);
                SelfLit(br, FloorLight);
            }

            // The desk's contact shadow: soft see-through ink on the sheet under the desk, deepest under its middle and
            // reaching a little past its edges, where it shows.
            var under = Quaternion.Inverse(rot) * (room.ToWorld(new Vec3(home.Center.x, 0f, home.Center.z)) - centre);
            under.y = FloorThick + 0.0006f;
            const int layers = 4;
            for (var i = 0; i < layers; i++)
            {
                var k = Mathf.Lerp(1.22f, 0.96f, i / (float)(layers - 1));
                var size = new Vector3(home.HalfX * 2f * k / 1.06f, 0.0001f, home.HalfZ * 2f * k / 1.06f);
                Shade(_floor, PaperMeshes.Plinth, size, under + new Vector3(0f, i * 0.0002f, 0f), 0.09f, material);
            }
        }

        /// <summary>Paper that gives off a light of its own (the paper shader's _Emission) and is lit as the room, not the island.</summary>
        private static void SelfLit(Renderer r, float emission)
        {
            if (r == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetFloat(EmissionId, emission);
            r.SetPropertyBlock(_block);
            FolioMaterials.LitAsRoom(r);
        }

        /// <summary>
        /// Inks a box piece as IslandBuilder.InkBox inks the island's buildings: its folds drawn in the paper
        /// (Paper.shader's _InkMarks.y, 1 for PaperMeshes.Box), and an ink line round its silhouette, a back-face copy
        /// <paramref name="line"/> metres larger on every side, named like a hover shell so the hover outline skips it.
        /// </summary>
        private static void Inked(Transform piece, float line)
        {
            var mf = piece != null ? piece.GetComponent<MeshFilter>() : null;
            var r = piece != null ? piece.GetComponent<Renderer>() : null;
            if (mf == null || r == null || mf.sharedMesh != PaperMeshes.Box) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetVector(InkMarksId, new Vector4(0f, 1f, 1f, 0f)); // folds only: no hachures, drawn whole
            r.SetPropertyBlock(_block);

            var material = FolioMaterials.BackFaces;
            var size = piece.localScale;
            if (material == null || size.x <= 1e-5f || size.y <= 1e-5f || size.z <= 1e-5f) return;
            var shell = new GameObject(PaperDoll.OutlineShellName);
            shell.transform.SetParent(piece, false);
            shell.transform.localScale = new Vector3(1f + 2f * line / size.x, 1f + 2f * line / size.y, 1f + 2f * line / size.z);
            shell.AddComponent<MeshFilter>().sharedMesh = PaperMeshes.Box;
            var sr = shell.AddComponent<MeshRenderer>();
            sr.sharedMaterial = material;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            Tint(sr, FolioPalette.Ink);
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
            // The planks go down a little unevenly, as hands lay them (and so their knocks never tick like a clock).
            var jitter = KnockJitterSeconds / Mathf.Max(0.01f, buildSeconds);

            // Near posts first, far posts last: the far ones are planted with the last plank, as the handrails reach them.
            var lastPlankAt = RopeBridge.LaidAt(n - 1, n, lastAt, jitter, seed);
            for (var side = -1; side <= 1; side += 2)
            {
                Post(c, new Vector3(side * RailOut, 0f, -0.005f), 0f);
                Post(c, new Vector3(side * RailOut, c.Rise, c.Length + 0.007f), lastPlankAt);
            }

            var railSag = c.Sag * RopeBridge.RailSagShare;
            for (var i = 0; i < n; i++)
            {
                var t = RopeBridge.PlankAt(i, n);
                var at = RopeBridge.LaidAt(i, n, lastAt, jitter, seed);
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
                LaterBit(c, deck, plank, centre, tone, rot, at, true, null, -1, knock: true);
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
                              Vector3? from, int axis, bool knock = false)
        {
            _pending.Enqueue(() =>
            {
                if (parent == null) return;
                var t = Piece(parent, size, localPos, colour, rotation, shadows);
                c.Bits.Add(new Bit { T = t, Scale = size, Position = localPos, From = from ?? localPos, Axis = axis, At = at, Knock = knock });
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
        /// The outpost at the crossing's far end, facing from the crossing into the new ground (the flag comes over with a
        /// settler): a tent and a hut with a lit window a little way in, a crate, and a paper sign on
        /// a stake with the place's name. It unfolds from a point over most of a second, so its pieces are made
        /// over the first few frames of that without being missed.
        /// </summary>
        private Transform MakeOutpost(Expansion e, Crossing c, Transform parent)
        {
            var root = new GameObject($"Outpost {e.OutpostName}").transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(c.OutpostAt, c.OutpostRot);
            root.localScale = Vector3.one * 0.0001f;
            var none = Quaternion.identity;

            // The vermilion flag, the one accent here, is carried over and planted by a settler (MoveDolls).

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

            // A crate brought over with the planks; a settler stacks a second on it (MoveDolls).
            Later(root, Vector3.one * CrateSize, CrateAt + Vector3.up * (CrateSize * 0.5f), FolioPalette.PaperShade, Quaternion.Euler(0f, 18f, 0f));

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

        // ------------------------------------------------------------------ the porter and the settlers

        /// <summary>
        /// A paper doll on the crossing: the porter, or one of the two settlers who follow the finished bridge to the
        /// outpost. Cut from the villagers' own doll (PaperDoll) at a villager's size, and turned the way they are
        /// (DollFacing): three-quarter on to the viewer, never edge-on, flipping rather than turning through its edge.
        /// </summary>
        private sealed class Walker
        {
            public Transform Root, Body, Load, Hand;
            public PaperDoll.Parts Parts;
            public float Size;              // metres per figure unit
            public bool Back, Placed;
            public float Flip = DollFacing.FlipSeconds, FlipTo;
            public float Phase, Stride;
            public int Carry;               // the arms: 0 swinging, 1 a load on the right shoulder, 2 a pole in the right hand, 3 a box in both, 4 waving
            public readonly List<Vector3> Path = new List<Vector3>();
            public int Next;
            public float Speed, Start = float.MaxValue, Arrived = -1f;
        }

        /// <summary>A doll's size: a villager's, from the island it came from (metres per figure unit).</summary>
        private float DollSize()
        {
            if (island == null) return DollFallbackSize;
            var k = island.transform.lossyScale.x;
            return island.CellSize * 0.45f * VillagerView.FigureScale * (k > 1e-4f ? k : 1f);
        }

        /// <summary>A paper doll standing at its root, facing +z, hidden (scaled to nothing) until it sets off.</summary>
        private Walker MakeDoll(Transform parent, string name, Color tunic, Color skin, Costume? costume)
        {
            var w = new Walker { Size = DollSize() };
            w.Root = new GameObject(name).transform;
            w.Root.SetParent(parent, false);
            w.Body = new GameObject("Body").transform;
            w.Body.SetParent(w.Root, false);
            var s = w.Size;
            w.Body.localPosition = new Vector3(0f, s, 0f);
            w.Body.localScale = new Vector3(s, s, s * PaperDoll.Depth);
            var paper = paperMaterial != null ? paperMaterial : FolioMaterials.Paper;
            w.Parts = PaperDoll.Build(w.Body, paper, tunic, skin);
            if (costume.HasValue)
            {
                VillagerCostume.Dress(w.Body, costume.Value, paper, tunic);
                PaperDoll.InkCostume(w.Body);
            }
            w.Hand = w.Parts.ArmR != null ? w.Parts.ArmR.Find("Hang/End") : null;
            w.Root.localScale = Vector3.one * 0.0001f;
            return w;
        }

        /// <summary>
        /// The porter: a villager-sized doll in an ochre tunic with a plank on its right shoulder, steadied by its raised
        /// right hand. It shuttles along the deck while the bridge is laid (<see cref="Shuttle"/>).
        /// </summary>
        private Walker MakePorter(Crossing c)
        {
            var w = MakeDoll(c.Root, "Porter", PorterTunic, PaperDoll.SkinFor("porter"), null);
            var paper = paperMaterial != null ? paperMaterial : FolioMaterials.Paper;
            var load = PaperDoll.Piece(w.Body, "Plank", PaperMeshes.Box, new Vector3(0.48f, 0.4f, 0f), new Vector3(0.34f, 0.14f, 1.7f),
                                       Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.5f), paper);
            PaperDoll.InkRim(load);
            w.Load = load;
            w.Carry = 1;
            return w;
        }

        /// <summary>
        /// The two settlers, once the bridge is laid: a flag bearer in blue with a scarf and a crate carrier in green with
        /// a satchel. They set off from the island's shore a moment apart, cross the deck and walk to their spots by the
        /// bridge head; the flag and the crate are pieces of the crossing that follow their hands.
        /// </summary>
        private void MakeSettlers(Crossing c)
        {
            c.Settlers = new List<Walker>(2);
            var speed = DollSpeed(c);
            var flat = c.B - c.A;
            flat.y = 0f;
            var start = c.A - (flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward) * 0.02f;
            for (var i = 0; i < 2; i++)
            {
                var w = i == 0
                    ? MakeDoll(c.Root, "Settler with the flag", FlagTunic, PaperDoll.SkinFor("settler flag"), Costume.Scarf)
                    : MakeDoll(c.Root, "Settler with a crate", CrateTunic, PaperDoll.SkinFor("settler crate"), Costume.Satchel);
                w.Root.position = start;
                w.Path.Add(start);
                for (var t = 0.05f; t < 1f; t += 0.05f) w.Path.Add(c.PointAt(t));
                w.Path.Add(c.PointAt(1f));
                foreach (var p in i == 0 ? FlagWay : CrateWay) w.Path.Add(OutpostPoint(c, p));
                w.Speed = speed;
                w.Start = Time.time + i * SettlerGap;
                w.Carry = i == 0 ? 2 : 3;
                c.Settlers.Add(w);
            }

            var none = Quaternion.identity;
            // The flag: an ink pole with its foot at the root and a vermilion pennant at its top, off to the right.
            c.Flag = new GameObject("Flag").transform;
            c.Flag.SetParent(c.Root, false);
            Piece(c.Flag, new Vector3(0.0018f, FlagPole, 0.0018f), new Vector3(0f, FlagPole * 0.5f, 0f), FolioPalette.Ink, none, false);
            Piece(c.Flag, new Vector3(Pennant.x, Pennant.y, 0.0012f), new Vector3(Pennant.x * 0.5f + 0.0009f, FlagPole - Pennant.y * 0.5f, 0f), FolioPalette.Accent, none, true);
            c.Flag.gameObject.SetActive(false);
            c.Crate = Piece(c.Root, Vector3.one * CarriedCrate, Vector3.zero, FolioPalette.PaperShade, none, false);
            c.Crate.name = "Crate";
            c.Crate.gameObject.SetActive(false);
        }

        /// <summary>How fast a doll walks over: the whole crossing in at most <see cref="SettlerCrossing"/> seconds.</summary>
        private static float DollSpeed(Crossing c) =>
            Mathf.Clamp(Vector3.Distance(c.A, c.B) / SettlerCrossing, DollSlowest, DollFastest);

        /// <summary>A point in the outpost's frame (from the bridge head, z into the new ground) in world space.</summary>
        private static Vector3 OutpostPoint(Crossing c, Vector3 local) => c.OutpostAt + c.OutpostRot * local;

        /// <summary>The way the outpost faces: from the crossing toward the middle of the new ground.</summary>
        private Quaternion OutpostFacing(Crossing c, RoomSurface to)
        {
            var into = c.B - c.A;
            if (to != null && to.Kind != SurfaceKind.Floor)
            {
                var centre = room.ToWorld(to.Center) - c.B;
                if (new Vector2(centre.x, centre.z).sqrMagnitude > 0.0004f) into = centre;
            }
            into.y = 0f;
            return Quaternion.LookRotation(into.sqrMagnitude > 1e-6f ? into.normalized : Vector3.forward, Vector3.up);
        }

        /// <summary>
        /// The bridge is done: the porter leaves the shuttle and walks the rest of the deck to its spot by the tent,
        /// where it sets its plank down.
        /// </summary>
        private static void FreePorter(Crossing c)
        {
            var w = c.Porter;
            if (w == null || c.PorterFreed || w.Root == null) return;
            c.PorterFreed = true;
            var from = Mathf.Clamp01(c.PorterAlong);
            w.Root.position = c.PointAt(from);
            w.Path.Clear();
            w.Next = 0;
            for (var t = from + 0.05f; t < 1f; t += 0.05f) w.Path.Add(c.PointAt(t));
            w.Path.Add(c.PointAt(1f));
            foreach (var p in PorterWay) w.Path.Add(OutpostPoint(c, p));
            w.Speed = DollSpeed(c);
            w.Start = Time.time;
            w.Arrived = -1f;
            w.Root.localScale = Vector3.one;
            w.Carry = w.Load != null && w.Load.gameObject.activeSelf ? 1 : 0;
        }

        /// <summary>
        /// Moves the porter and the settlers on a frame. Returns true while there are dolls to keep turned to the viewer.
        /// </summary>
        private bool MoveDolls(Crossing c, float progress, float dt)
        {
            var any = false;
            var w = c.Porter;
            if (w != null && w.Root != null)
            {
                any = true;
                if (!c.PorterFreed) Shuttle(c, w, progress, dt);
                else
                {
                    var moved = Step(w);
                    if (w.Arrived >= 0f && c.PlankDown < 0f) SetPlankDown(c, w);
                    // It sets the plank down, waves a moment, and then stands at ease.
                    if (c.PlankDown >= 0f) w.Carry = Time.time - c.PlankDown < 2.2f ? 4 : 0;
                    Face(w, moved, w.Arrived >= 0f, dt);
                    Pose(w, moved.magnitude, dt);
                }
            }

            if (c.Settlers == null && (c.Built >= 1f && progress >= 1f || c.Founded >= 0f) && c.Root != null) MakeSettlers(c);
            if (c.Settlers == null) return any;
            for (var i = 0; i < c.Settlers.Count; i++)
            {
                var s = c.Settlers[i];
                if (s.Root == null) continue;
                any = true;
                if (Time.time < s.Start) { s.Root.localScale = Vector3.one * 0.0001f; continue; }
                // Each unfolds from nothing at the shore over a quarter of a second, like every paper piece here.
                var grow = Mathf.Clamp01((Time.time - s.Start) / 0.25f);
                s.Root.localScale = Vector3.one * Mathf.Max(0.0001f, CubicBezier.EaseOut.Evaluate(grow));
                var moved = Step(s);
                var look = moved;
                var toViewer = s.Arrived >= 0f;
                if (i == 0) FlagJob(c, s);
                else if (!CrateJob(c, s))
                {
                    // Busy with the crate: turned (three-quarter on, as ever) toward the crate it stacks on.
                    look = OutpostPoint(c, CrateAt) - s.Root.position;
                    toViewer = false;
                }
                Face(s, look, toViewer, dt);
                Pose(s, moved.magnitude, dt);
                Hold(c, s, i, grow >= 1f);
            }
            return any;
        }

        /// <summary>
        /// The porter while the bridge is laid: out along the built deck with a plank on its shoulder and back for the
        /// next without one (RopeBridge.PorterAt), hidden until the build starts.
        /// </summary>
        private static void Shuttle(Crossing c, Walker w, float progress, float dt)
        {
            if (progress <= 0f)
            {
                w.Root.localScale = Vector3.one * 0.0001f; // waits for the table
                return;
            }
            w.Root.localScale = Vector3.one;
            // Its clock starts with the build: out with the first plank as soon as there is a shore to leave from.
            var along = RopeBridge.PorterAt(Time.time - c.Started, c.Built, PorterLegsPerSecond, out var outbound);
            c.PorterAlong = along;
            var here = c.PointAt(along);
            var moved = w.Placed ? here - w.Root.position : Vector3.zero;
            w.Root.position = here;
            // Faces the way it is going, even while it turns at an end.
            var look = c.PointAt(Mathf.Min(1f, along + 0.02f)) - c.PointAt(Mathf.Max(0f, along - 0.02f));
            if (!outbound) look = -look;
            if (w.Load != null && w.Load.gameObject.activeSelf != outbound) w.Load.gameObject.SetActive(outbound);
            w.Carry = outbound ? 1 : 0;
            Face(w, look, false, dt);
            Pose(w, Mathf.Min(moved.magnitude, 0.02f), dt);
        }

        /// <summary>Walks a doll along its path at its speed; returns how far it went this frame (world).</summary>
        private static Vector3 Step(Walker w)
        {
            if (w.Arrived >= 0f || Time.time < w.Start) return Vector3.zero;
            var start = w.Root.position;
            var pos = start;
            var left = w.Speed * Time.deltaTime;
            while (left > 0f && w.Next < w.Path.Count)
            {
                var d = w.Path[w.Next] - pos;
                var len = d.magnitude;
                if (len <= left)
                {
                    pos = w.Path[w.Next];
                    left -= len;
                    w.Next++;
                    continue;
                }
                pos += d * (left / len);
                left = 0f;
            }
            w.Root.position = pos;
            if (w.Next >= w.Path.Count) w.Arrived = Time.time;
            return pos - start;
        }

        /// <summary>
        /// Turns a doll as the villagers turn (VillagerView.Face, in world space): toward the viewer once it stands at
        /// its spot; walking, three-quarter on to them and turned toward where it goes (or its back three-quarter on,
        /// walking away); never edge-on, with a quick flip where a turn would pass its edge.
        /// </summary>
        private static void Face(Walker w, Vector3 walk, bool toViewer, float dt)
        {
            if (w.Flip < DollFacing.FlipSeconds)
            {
                var was = w.Flip;
                w.Flip += dt;
                if (!DollFacing.FlipTurned(was) && DollFacing.FlipTurned(w.Flip)) w.Root.rotation = Quaternion.Euler(0f, w.FlipTo, 0f);
                FlipWidth(w);
                return;
            }
            walk.y = 0f;
            var cam = Camera.main;
            if (cam == null)
            {
                if (walk.sqrMagnitude > 1e-12f) w.Root.rotation = Quaternion.LookRotation(walk.normalized, Vector3.up);
                return;
            }
            var toCam = cam.transform.position - w.Root.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude < 1e-8f) return;
            var camYaw = Mathf.Atan2(toCam.x, toCam.z) * Mathf.Rad2Deg;
            float goal;
            if (toViewer)
            {
                goal = 0f;
                w.Back = false;
            }
            else if (walk.sqrMagnitude > 1e-12f) goal = DollFacing.Toward(Mathf.Atan2(walk.x, walk.z) * Mathf.Rad2Deg - camYaw, ref w.Back);
            else goal = DollFacing.Settle(DollFacing.Wrap(w.Root.eulerAngles.y - camYaw), ref w.Back);
            if (!w.Placed)
            {
                // Its first frame: straight to the way it should face, not a turn from wherever it was made.
                w.Placed = true;
                w.Root.rotation = Quaternion.Euler(0f, camYaw + goal, 0f);
                return;
            }
            var current = DollFacing.Wrap(w.Root.eulerAngles.y - camYaw);
            if (DollFacing.NeedsFlip(current, goal))
            {
                w.Flip = 0f;
                w.FlipTo = camYaw + goal;
                FlipWidth(w);
                return;
            }
            var to = Quaternion.Euler(0f, camYaw + goal, 0f);
            if (Quaternion.Angle(w.Root.rotation, to) > 0.05f) w.Root.rotation = Quaternion.Slerp(w.Root.rotation, to, 1f - Mathf.Exp(-10f * dt));
        }

        /// <summary>The doll's width through a flip: whole, down to a sliver half-way, and whole again.</summary>
        private static void FlipWidth(Walker w)
        {
            var s = w.Size;
            w.Body.localScale = new Vector3(s * Mathf.Max(0.02f, DollFacing.FlipWidth(w.Flip)), s, s * PaperDoll.Depth);
        }

        /// <summary>Steps the legs with the ground covered and sets the arms for what the doll carries.</summary>
        private static void Pose(Walker w, float moved, float dt)
        {
            if (w.Flip >= DollFacing.FlipSeconds) FlipWidth(w);
            var stepping = moved > 1e-6f;
            w.Stride = Mathf.MoveTowards(w.Stride, stepping ? 1f : 0f, dt * 6f);
            // About a third of a figure unit a step, and never more than four strides a second, however fast it goes.
            if (stepping) w.Phase += Mathf.Min(moved / (0.33f * w.Size) * Mathf.PI, dt * Mathf.PI * 8f);
            var p = w.Parts;
            var armL = w.Carry == 3 ? null : p.ArmL;
            var armR = w.Carry == 0 ? p.ArmR : null;
            PaperDoll.Walk(armL, armR, p.LegL, p.LegR, w.Phase, w.Stride);
            switch (w.Carry)
            {
                case 1: // the right hand up on the plank on its shoulder
                    if (p.ArmR != null) p.ArmR.localRotation = Quaternion.Euler(0f, 0f, 140f);
                    break;
                case 2: // the flag's pole held out in front
                    if (p.ArmR != null) p.ArmR.localRotation = Quaternion.Euler(-45f, 0f, 10f);
                    break;
                case 3: // a crate held in both hands, in front
                    if (p.ArmL != null) p.ArmL.localRotation = Quaternion.Euler(-75f, 0f, -6f);
                    if (p.ArmR != null) p.ArmR.localRotation = Quaternion.Euler(-75f, 0f, 6f);
                    break;
                case 4: // a wave to the viewer
                    if (p.ArmR != null) p.ArmR.localRotation = Quaternion.Euler(0f, 0f, 150f + 18f * Mathf.Sin(Time.time * 9f));
                    break;
            }
        }

        /// <summary>
        /// The flag bearer's job: once it stands at its spot and the outpost is founded it plants the flag, pushing the
        /// pole into the ground, then waves to the viewer a moment.
        /// </summary>
        private static void FlagJob(Crossing c, Walker w)
        {
            if (c.FlagPlanted < 0f)
            {
                if (w.Arrived < 0f || c.Founded < 0f || c.Flag == null) return;
                if (Time.time < Mathf.Max(w.Arrived, c.Founded) + 0.2f) return;
                c.FlagPlanted = Time.time;
                c.FlagFrom = c.Flag.position;
                c.FlagTo = OutpostPoint(c, FlagAt);
                FlagRaised?.Invoke(c.FlagTo + Vector3.up * (FlagPole * 0.8f));
            }
            var since = Time.time - c.FlagPlanted;
            w.Carry = since < 0.35f ? 2 : since < 2.8f ? 4 : 0;
        }

        /// <summary>
        /// The crate carrier's job: once it stands at its spot and the outpost's crate is there, it turns to it and lifts
        /// its own crate onto it. Returns whether the doll may turn to the viewer (not while it is busy with the crate).
        /// </summary>
        private static bool CrateJob(Crossing c, Walker w)
        {
            if (w.Arrived < 0f || c.Crate == null) return true;
            if (c.CrateStacked < 0f)
            {
                // The outpost unfolds over most of a second: the crate goes on once the one under it is standing.
                if (c.Founded < 0f || Time.time < Mathf.Max(w.Arrived, c.Founded + 0.9f) + 0.1f) return false;
                c.CrateStacked = Time.time;
                c.CrateFrom = c.Crate.position;
                c.CrateTurn = c.Crate.rotation;
            }
            if (Time.time - c.CrateStacked < 0.6f) return false;
            w.Carry = 0;
            return true;
        }

        /// <summary>Puts the flag and the crate where the hands that hold them are, or where they were set down.</summary>
        private static void Hold(Crossing c, Walker w, int index, bool grown)
        {
            var up = Vector3.up;
            if (index == 0 && c.Flag != null)
            {
                if (!grown && c.FlagPlanted < 0f) return;
                if (!c.Flag.gameObject.activeSelf) c.Flag.gameObject.SetActive(true);
                if (c.FlagPlanted < 0f)
                {
                    // Gripped near its foot, the foot a little off the ground, the pennant out to the doll's right.
                    var hand = w.Hand != null ? w.Hand.position : w.Root.position + up * w.Size;
                    c.Flag.position = hand - up * 0.008f;
                    c.Flag.rotation = Quaternion.Euler(0f, w.Root.eulerAngles.y, 0f);
                }
                else
                {
                    // Swung out to the doll's outer side and pushed into the ground there, and left there.
                    var k = CubicBezier.EaseOut.Evaluate(Mathf.Clamp01((Time.time - c.FlagPlanted) / 0.35f));
                    var ground = w.Root.position.y - 0.004f;
                    var from = c.FlagFrom;
                    var to = c.FlagTo;
                    c.Flag.position = new Vector3(Mathf.Lerp(from.x, to.x, k), Mathf.Lerp(from.y, ground, k), Mathf.Lerp(from.z, to.z, k));
                }
            }
            if (index == 1 && c.Crate != null)
            {
                if (!grown && c.CrateStacked < 0f) return;
                if (!c.Crate.gameObject.activeSelf) c.Crate.gameObject.SetActive(true);
                if (c.CrateStacked < 0f)
                {
                    // Held in both hands in front of the tunic, at the hands' height.
                    var s = w.Size;
                    c.Crate.position = w.Root.position + w.Root.rotation * new Vector3(0f, s * 0.9f, s * 0.57f + CarriedCrate * 0.5f);
                    c.Crate.rotation = w.Root.rotation;
                }
                else
                {
                    // Lifted in a little arc onto the crate that was there, turned a little to it.
                    var u = Mathf.Clamp01((Time.time - c.CrateStacked) / 0.45f);
                    var k = CubicBezier.EaseOut.Evaluate(u);
                    var to = OutpostPoint(c, CrateAt) + up * (CrateSize + CarriedCrate * 0.5f);
                    c.Crate.position = Vector3.Lerp(c.CrateFrom, to, k) + up * (Mathf.Sin(u * Mathf.PI) * 0.006f);
                    c.Crate.rotation = Quaternion.Slerp(c.CrateTurn, c.OutpostRot * Quaternion.Euler(0f, 31f, 0f), k);
                }
            }
        }

        /// <summary>The porter, at its spot, lays the plank from its shoulder on the ground beside it, along the way in.</summary>
        private void SetPlankDown(Crossing c, Walker w)
        {
            c.PlankDown = Time.time;
            if (w.Load == null || !w.Load.gameObject.activeSelf) return;
            var size = Vector3.Scale(w.Load.localScale, new Vector3(w.Size, w.Size, w.Size * PaperDoll.Depth));
            w.Load.gameObject.SetActive(false);
            var tone = Color.Lerp(FolioPalette.Paper, FolioPalette.PaperShade, 0.5f);
            var plank = Piece(c.Root, size, Vector3.zero, tone, Quaternion.identity, false);
            plank.name = "Plank set down";
            plank.SetPositionAndRotation(OutpostPoint(c, PlankDownAt) + Vector3.up * (size.y * 0.5f), c.OutpostRot * Quaternion.Euler(0f, 6f, 0f));
            // An ink line under it, as under the planks of the bridge.
            var line = Piece(c.Root, new Vector3(size.x + 0.0016f, 0.0012f, size.z + 0.0016f), Vector3.zero, FolioPalette.Ink, Quaternion.identity, false);
            line.SetPositionAndRotation(OutpostPoint(c, PlankDownAt) + Vector3.up * 0.0004f, plank.rotation);
            c.SetDown = plank;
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

    /// <summary>
    /// Fades everything under it out over a few tenths of a second, then destroys it: its paper switched to the see-through
    /// paper (FolioMaterials.SeeThrough) with its own tint, the tint's opacity eased to nothing; its words faded with it; ink
    /// outline shells (back faces, which a see-through copy would draw as a dark box) and anything else that can't fade go
    /// at once. Used for the expansion as a new page turns (ExpansionView.FadeOff).
    /// </summary>
    public sealed class FadeAway : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private readonly System.Collections.Generic.List<(Renderer r, Color c)> _paper = new System.Collections.Generic.List<(Renderer, Color)>();
        private readonly System.Collections.Generic.List<(TMP_Text t, float a)> _words = new System.Collections.Generic.List<(TMP_Text, float)>();
        private MaterialPropertyBlock _block;
        private float _from, _seconds;

        public void Begin(float seconds)
        {
            _from = Time.time;
            _seconds = Mathf.Max(0.01f, seconds);
            _block = new MaterialPropertyBlock();
            var see = FolioMaterials.SeeThrough;
            foreach (var t in GetComponentsInChildren<TMP_Text>()) if (t != null) _words.Add((t, t.alpha));
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.GetComponent<TMP_Text>() != null) continue;
                if (see == null || r.name == PaperDoll.OutlineShellName || r is ParticleSystemRenderer || r is LineRenderer || r.sharedMaterials.Length != 1)
                {
                    r.enabled = false;
                    continue;
                }
                r.GetPropertyBlock(_block);
                var c = _block.HasColor(BaseColorId) ? _block.GetColor(BaseColorId)
                      : r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorId) ? r.sharedMaterial.GetColor(BaseColorId) : Color.white;
                if (r.sharedMaterial != see && r.sharedMaterial != null && r.sharedMaterial.renderQueue < (int)UnityEngine.Rendering.RenderQueue.Transparent)
                    r.sharedMaterial = see;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _paper.Add((r, c));
            }
            Apply(1f);
        }

        private void Apply(float k)
        {
            foreach (var (r, c) in _paper)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                var faded = c;
                faded.a = c.a * k;
                _block.SetColor(BaseColorId, faded);
                r.SetPropertyBlock(_block);
            }
            foreach (var (t, a) in _words) if (t != null) t.alpha = a * k;
        }

        private void Update()
        {
            var u = Mathf.Clamp01((Time.time - _from) / _seconds);
            Apply(1f - u * u * (3f - 2f * u));
            if (u >= 1f) Destroy(gameObject);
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
