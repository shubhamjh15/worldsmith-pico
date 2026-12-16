// Decides when and where the village grows out of the book into the room. Pure and deterministic:
// the same room and the same days always give the same expansions, which keeps the demo repeatable.
using System;
using System.Collections.Generic;

namespace Worldsmith.Core.Room
{
    public sealed class Expansion
    {
        public string FromId { get; }
        public string ToId { get; }
        public SurfaceKind ToKind { get; }
        public LinkKind Link { get; }
        public string OutpostName { get; }
        public int StartDay { get; }
        public int DoneDay { get; }

        public Expansion(string fromId, string toId, SurfaceKind toKind, LinkKind link, string outpostName, int startDay, int doneDay)
        {
            FromId = fromId; ToId = toId; ToKind = toKind; Link = link;
            OutpostName = outpostName; StartDay = startDay; DoneDay = doneDay;
        }

        public bool IsDone(int day) => day >= DoneDay;
    }

    /// <summary>What changed on one call to <see cref="ExpansionPlanner.Update"/>.</summary>
    public readonly struct ExpansionUpdate
    {
        public readonly Expansion Started;
        public readonly Expansion Completed;
        public ExpansionUpdate(Expansion started, Expansion completed) { Started = started; Completed = completed; }
        public bool Any => Started != null || Completed != null;
    }

    public sealed class ExpansionPlanner
    {
        /// <summary>The first expedition sets out on this day, so the player sees the island settle first.</summary>
        public const int FirstExpeditionDay = 2;
        /// <summary>Days of rest between one outpost being founded and the next expedition.</summary>
        public const int DaysBetween = 1;
        /// <summary>Days it takes to fold a bridge, plait a rope or lash a ladder.</summary>
        public const int BuildDays = 1;

        public RoomMap Room { get; }
        public IReadOnlyList<Expansion> Expansions => _expansions;
        public IReadOnlyCollection<string> Claimed => _claimed;
        public Expansion InProgress { get; private set; }
        public bool IsComplete => InProgress == null && !Room.TryNextFrontier(_claimed, out _, out _, out _);

        private readonly List<Expansion> _expansions = new List<Expansion>();
        private readonly HashSet<string> _claimed = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<SurfaceKind, int> _namesUsed = new Dictionary<SurfaceKind, int>();
        private int _nextExpeditionDay = FirstExpeditionDay;

        public ExpansionPlanner(RoomMap room)
        {
            Room = room ?? throw new ArgumentNullException(nameof(room));
            _claimed.Add(room.Home.Id);
        }

        public bool IsClaimed(string surfaceId) => _claimed.Contains(surfaceId);

        /// <summary>
        /// Call whenever the simulated day changes (or more often; it is idempotent for a given day).
        /// Finishes the expedition in progress when its build days are over, then starts the next one
        /// when the village is rested. Days may jump forward (time scrubbing): each call handles at most
        /// one completion and one start, and later calls catch up.
        /// </summary>
        public ExpansionUpdate Update(int day)
        {
            Expansion completed = null, started = null;
            if (InProgress != null && InProgress.IsDone(day))
            {
                completed = InProgress;
                _claimed.Add(completed.ToId);
                InProgress = null;
                _nextExpeditionDay = completed.DoneDay + DaysBetween;
            }
            if (InProgress == null && day >= _nextExpeditionDay && Room.TryNextFrontier(_claimed, out var from, out var to, out var link))
            {
                // Start on the scheduled day, not the scrubbed-to day, so a big time jump still shows
                // each outpost being built in order.
                var startDay = Math.Max(_nextExpeditionDay, completed?.DoneDay ?? 0);
                started = new Expansion(from.Id, to.Id, to.Kind, link, NameFor(to.Kind), startDay, startDay + BuildDays);
                _expansions.Add(started);
                InProgress = started;
            }
            return new ExpansionUpdate(started, completed);
        }

        /// <summary>A chronicle line for an expedition setting out.</summary>
        public static string StartedLine(Expansion e, int day) =>
            $"Day {day}. The village began a {Noun(e.Link)} {Direction(e.Link)} {Destination(e.ToKind)}.";

        /// <summary>A chronicle line for a new outpost.</summary>
        public static string FoundedLine(Expansion e, int day) =>
            $"Day {day}. The {Noun(e.Link)} held. They named the new ground {e.OutpostName}.";

        /// <summary>Reads a StartedLine back: the crossing's noun ("bridge", "rope", "ladder"). False for any other line.</summary>
        public static bool TryReadStarted(string line, out string noun)
        {
            noun = null;
            const string began = "The village began a ";
            var at = line?.IndexOf(began, StringComparison.Ordinal) ?? -1;
            if (at < 0) return false;
            noun = NounAt(line, at + began.Length);
            return noun != null;
        }

        /// <summary>Reads a FoundedLine back: the crossing's noun and the new ground's name. False for any other line.</summary>
        public static bool TryReadFounded(string line, out string noun, out string ground)
        {
            noun = ground = null;
            const string named = "named the new ground ";
            var at = line?.IndexOf(named, StringComparison.Ordinal) ?? -1;
            var held = line?.IndexOf(" held.", StringComparison.Ordinal) ?? -1;
            if (at < 0 || held < 0 || held > at) return false;
            var the = line.LastIndexOf("The ", held, StringComparison.Ordinal);
            noun = the >= 0 ? NounAt(line, the + 4) : null;
            ground = line.Substring(at + named.Length).Trim().TrimEnd('.').Trim();
            if (ground.Length == 0) ground = null;
            return noun != null && ground != null;
        }

        private static string NounAt(string line, int start)
        {
            foreach (var link in new[] { LinkKind.Bridge, LinkKind.Rope, LinkKind.Ladder })
            {
                var noun = Noun(link);
                if (string.CompareOrdinal(line, start, noun, 0, noun.Length) == 0) return noun;
            }
            return null;
        }

        private string NameFor(SurfaceKind kind)
        {
            _namesUsed.TryGetValue(kind, out var n);
            _namesUsed[kind] = n + 1;
            var names = Names(kind);
            var name = names[n % names.Length];
            return n < names.Length ? name : $"{name} {Roman(n / names.Length + 1)}";
        }

        private static string[] Names(SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Floor: return new[] { "the Lowlands", "the Deep Plain" };
                case SurfaceKind.Table: return new[] { "Far Table", "the Second Plateau" };
                case SurfaceKind.Seat: return new[] { "Cushion Hills", "the Soft Steppe" };
                case SurfaceKind.Shelf: return new[] { "the High Shelf", "the Cliff Ledge" };
                default: return new[] { "the Outlands", "the Strange Shore" };
            }
        }

        private static string Noun(LinkKind link) =>
            link == LinkKind.Bridge ? "bridge" : link == LinkKind.Ladder ? "ladder" : "rope";

        private static string Direction(LinkKind link) =>
            link == LinkKind.Bridge ? "across to" : link == LinkKind.Ladder ? "up to" : "down to";

        private static string Destination(SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Floor: return "the floor of the world";
                case SurfaceKind.Table: return "the next table";
                case SurfaceKind.Seat: return "the soft hills";
                case SurfaceKind.Shelf: return "the high ledge";
                default: return "the unknown";
            }
        }

        private static string Roman(int n) => n == 2 ? "II" : n == 3 ? "III" : n == 4 ? "IV" : n.ToString();
    }
}
