// The real room as the villagers see it: flat surfaces they could live on (your table, the floor,
// a sofa seat, a shelf) and whether a paper-sized people could cross from one to another.
// Engine-free: the Unity side fills it from PICO scene anchors (semantic label + box), or uses
// VirtualFallback() when the room has not been captured, so the demo never depends on a scan.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Room
{
    public enum SurfaceKind { Table, Floor, Seat, Shelf, Other }

    public enum LinkKind { None, Bridge, Rope, Ladder }

    /// <summary>Metres, room space, y up. The Unity side converts from its own Vector3.</summary>
    public readonly struct Vec3 : IEquatable<Vec3>
    {
        public readonly float x, y, z;
        public Vec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public bool Equals(Vec3 o) => x == o.x && y == o.y && z == o.z;
        public override bool Equals(object obj) => obj is Vec3 v && Equals(v);
        public override int GetHashCode() => (x.GetHashCode() * 397 ^ y.GetHashCode()) * 397 ^ z.GetHashCode();
        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    /// <summary>
    /// The walkable top of a real object, as an axis-aligned rectangle in room space.
    /// <see cref="Center"/> is the centre of the top face; <see cref="Top"/> is its height.
    /// </summary>
    public sealed class RoomSurface
    {
        public string Id { get; }
        public SurfaceKind Kind { get; }
        public Vec3 Center { get; }
        public float HalfX { get; }
        public float HalfZ { get; }
        public float Top => Center.y;

        public RoomSurface(string id, SurfaceKind kind, Vec3 center, float halfX, float halfZ)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A surface needs an id.", nameof(id));
            Id = id;
            Kind = kind;
            Center = center;
            HalfX = Math.Max(0f, halfX);
            HalfZ = Math.Max(0f, halfZ);
        }

        /// <summary>Horizontal distance between the two rectangles' edges; 0 when they overlap from above.</summary>
        public float GapTo(RoomSurface o)
        {
            var dx = Math.Max(0f, Math.Abs(Center.x - o.Center.x) - (HalfX + o.HalfX));
            var dz = Math.Max(0f, Math.Abs(Center.z - o.Center.z) - (HalfZ + o.HalfZ));
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Big enough to found an outpost on (a paper house needs about 8 cm square).</summary>
        public bool IsHabitable => HalfX >= 0.04f && HalfZ >= 0.04f;

        /// <summary>Maps a PICO semantic label name ("Table", "Sofa", "Floor"...) to a kind.</summary>
        public static SurfaceKind KindFromLabel(string label)
        {
            switch ((label ?? "").Trim().ToLowerInvariant())
            {
                case "table": case "desk": return SurfaceKind.Table;
                case "floor": return SurfaceKind.Floor;
                case "sofa": case "chair": case "bed": case "seat": return SurfaceKind.Seat;
                case "shelf": case "cabinet": case "storage": return SurfaceKind.Shelf;
                default: return SurfaceKind.Other;
            }
        }
    }

    public static class Links
    {
        /// <summary>Same level if the tops differ by less than this (a book's thickness, roughly).</summary>
        public const float LevelTolerance = 0.08f;
        /// <summary>Longest paper bridge the village can fold.</summary>
        public const float MaxBridgeGap = 0.6f;
        /// <summary>A rope or ladder has to start within this reach of the far edge.</summary>
        public const float MaxEdgeReach = 0.35f;
        /// <summary>Longest rope down (table top to floor is about 0.75 m).</summary>
        public const float MaxRopeDrop = 1.2f;
        /// <summary>Tallest ladder up.</summary>
        public const float MaxLadderClimb = 0.6f;

        public static LinkKind Between(RoomSurface from, RoomSurface to)
        {
            if (from == null || to == null || ReferenceEquals(from, to)) return LinkKind.None;
            var gap = from.GapTo(to);
            var rise = to.Top - from.Top;
            if (Math.Abs(rise) <= LevelTolerance) return gap <= MaxBridgeGap ? LinkKind.Bridge : LinkKind.None;
            if (gap > MaxEdgeReach) return LinkKind.None;
            if (rise < 0f) return -rise <= MaxRopeDrop ? LinkKind.Rope : LinkKind.None;
            return rise <= MaxLadderClimb ? LinkKind.Ladder : LinkKind.None;
        }

        /// <summary>How hard the crossing is; the village always takes the easiest frontier first.</summary>
        public static float Cost(RoomSurface from, RoomSurface to) => from.GapTo(to) + Math.Abs(to.Top - from.Top);
    }

    public sealed class RoomMap
    {
        public IReadOnlyList<RoomSurface> Surfaces => _surfaces;
        public RoomSurface Home { get; }
        /// <summary>True when the surfaces came from a real room capture, false for the virtual fallback.</summary>
        public bool IsRealRoom { get; }

        private readonly List<RoomSurface> _surfaces = new List<RoomSurface>();

        public RoomMap(IEnumerable<RoomSurface> surfaces, string homeId, bool isRealRoom)
        {
            if (surfaces == null) throw new ArgumentNullException(nameof(surfaces));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in surfaces)
            {
                if (s == null || !seen.Add(s.Id)) continue; // ignore duplicates from repeated captures
                _surfaces.Add(s);
            }
            Home = Find(homeId) ?? throw new ArgumentException($"Home surface '{homeId}' is not in the room.", nameof(homeId));
            IsRealRoom = isRealRoom;
        }

        public RoomSurface Find(string id) => _surfaces.Find(s => s.Id == id);

        /// <summary>
        /// The easiest crossing from land the village holds to a habitable surface it does not.
        /// Deterministic: ties break on surface id, so a replayed demo grows the same way.
        /// </summary>
        public bool TryNextFrontier(ISet<string> claimed, out RoomSurface from, out RoomSurface to, out LinkKind link)
        {
            from = null; to = null; link = LinkKind.None;
            if (claimed == null) return false;
            var best = float.MaxValue;
            foreach (var a in _surfaces)
            {
                if (!claimed.Contains(a.Id)) continue;
                foreach (var b in _surfaces)
                {
                    if (claimed.Contains(b.Id) || !b.IsHabitable) continue;
                    var kind = Links.Between(a, b);
                    if (kind == LinkKind.None) continue;
                    var cost = Links.Cost(a, b);
                    var better = cost < best - 1e-4f
                                 || (Math.Abs(cost - best) <= 1e-4f && string.CompareOrdinal(Key(a, b), Key(from, to)) < 0);
                    if (!better) continue;
                    best = cost; from = a; to = b; link = kind;
                }
            }
            return to != null;
        }

        private static string Key(RoomSurface a, RoomSurface b) => a == null ? "￿" : a.Id + ">" + b.Id;

        /// <summary>Ids of the surfaces <see cref="VirtualFallback"/> invents, so views know to draw them.</summary>
        public const string FoldEast = "fold-east", FoldWest = "fold-west";

        /// <summary>
        /// For when there is no room scan (emulator without scene data, or no room setup on the headset).
        /// Built around the book so nothing floats in the wrong place: the patch of table the book lies on,
        /// two paper tables the village raises beside the book once it sets out for them (drawn as paper, since they are
        /// not real furniture), and the real floor, whose height is known from floor-level tracking. The room's walls and
        /// ceiling round them, for a view that has no real room to show (the film), are laid out by <see cref="PaperRoom"/>.
        /// </summary>
        /// <param name="bookTop">Centre of the open book's page, in room space (y = height above the floor).</param>
        public static RoomMap VirtualFallback(Vec3 bookTop)
        {
            var surfaces = new[]
            {
                new RoomSurface("table", SurfaceKind.Table, bookTop, 0.35f, 0.25f),
                new RoomSurface(FoldEast, SurfaceKind.Table, new Vec3(bookTop.x + 0.5f, bookTop.y, bookTop.z), 0.08f, 0.08f),
                new RoomSurface(FoldWest, SurfaceKind.Other, new Vec3(bookTop.x - 0.48f, bookTop.y - 0.25f, bookTop.z + 0.05f), 0.08f, 0.08f),
                new RoomSurface("floor", SurfaceKind.Floor, new Vec3(bookTop.x, 0f, bookTop.z), 2.5f, 2.5f),
            };
            return new RoomMap(surfaces, "table", isRealRoom: false);
        }

        /// <summary>The fallback for a book at the usual spot: 0.8 m up, 0.75 m in front of the player.</summary>
        public static RoomMap VirtualFallback() => VirtualFallback(new Vec3(0f, 0.8f, 0.75f));
    }
}
