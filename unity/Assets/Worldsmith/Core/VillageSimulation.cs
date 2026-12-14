// The headless heart of Worldsmith. Unity views read from this; the AI only ever proposes
// intents, and this class decides what is physically possible (paths, targets, time).
using System;
using System.Collections.Generic;
using Worldsmith.Core.Room;

namespace Worldsmith.Core
{
    public sealed class VillagerState
    {
        public VillagerPlan Plan;
        public Cell Cell;
        public string Action = "rest";
        public string Mood = "calm";
        public string Thought = "";
        public string Say;
        public readonly Queue<Cell> Path = new Queue<Cell>();
        public readonly List<string> Memory = new List<string>();
        public bool IsMoving => Path.Count > 0;
    }

    public sealed class VillageSimulation
    {
        public const int MaxMemories = 6;
        public const int MaxRecentEvents = 10;
        public const float HoursPerStep = 0.25f;
        /// <summary>How many recent story lines (RecentHistory) travel with each village turn.</summary>
        public const int MaxHistory = 6;
        /// <summary>Marks a whisper in a villager's memory: "Day 2: the giant whispered: \"Forgive Pell.\"".</summary>
        public const string WhisperMarker = "the giant whispered: ";

        public WorldSpec World { get; }
        /// <summary>How this world lives (night town or day town, silent events), read once from its text.</summary>
        public WorldBehaviour Behaviour { get; }
        public int Day { get; private set; } = 1;
        public float Hour { get; private set; } = 8f;
        public IReadOnlyList<VillagerState> Villagers => _villagers;
        public IReadOnlyList<string> Chronicle => _chronicle;

        /// <summary>
        /// The village's beliefs about the giant. When set, TickRequestJson sends Faith.Summary() as the
        /// optional "faith" field, so the live village mind talks about the giant the way its history says.
        /// </summary>
        public Faith Faith { get; set; }

        public event Action<WorldEvent> ScheduledEventStarted;
        public event Action<VillagerState> VillagerSpoke;

        private readonly List<VillagerState> _villagers = new List<VillagerState>();
        private readonly List<string> _recent = new List<string>();
        private readonly List<string> _chronicle = new List<string>();
        private readonly GridPathfinder _paths = new GridPathfinder();
        private readonly HashSet<WorldEvent> _firedEvents = new HashSet<WorldEvent>();
        private readonly List<string> _history = new List<string>();
        private float _stepAccumulator;

        public VillageSimulation(WorldSpec world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            Behaviour = WorldBehaviour.For(world);
            Hour = Behaviour.StartHour; // a night town opens its eyes at sundown, not at breakfast
            foreach (var s in world.structures) _paths.SetBlocked(s.cell, true);
            foreach (var plan in world.villagers)
            {
                var home = world.FindStructure(plan.home);
                var start = home != null ? FreeNeighbour(home.cell) : new Cell(WorldLimits.Grid / 2, WorldLimits.Grid / 2);
                _villagers.Add(new VillagerState { Plan = plan, Cell = start });
            }
        }

        public VillagerState Find(string id) => _villagers.Find(v => v.Plan.id == id);

        /// <summary>Advance simulated time. One step moves each walking villager one cell.</summary>
        public void Advance(float hours)
        {
            if (hours <= 0f) return;
            _stepAccumulator += hours;
            while (_stepAccumulator >= HoursPerStep)
            {
                _stepAccumulator -= HoursPerStep;
                Step();
            }
        }

        private void Step()
        {
            Hour += HoursPerStep;
            if (Hour >= 24f)
            {
                Hour -= 24f;
                Day += 1;
            }
            foreach (var e in World.events)
            {
                if (e.day <= Day && !_firedEvents.Contains(e))
                {
                    _firedEvents.Add(e);
                    Remember($"Day {Day}: {e.description}");
                    AddHistory(e.description);
                    ScheduledEventStarted?.Invoke(e);
                }
            }
            foreach (var v in _villagers)
            {
                if (v.Path.Count > 0) v.Cell = v.Path.Dequeue();
            }
        }

        /// <summary>Something the player did with their hands, e.g. "The giant made it rain over the farm".</summary>
        public void RecordPlayerAction(string description)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            Remember($"Player: {description.Trim()}");
            AddHistory(description);
            // A whisper as GestureRouter.DescribeWhisper words it ("... whispered to Mira: \"...\"") is also
            // kept by the villager who heard it, so it survives in their memory beyond this one turn.
            if (TryReadWhisper(description, out var id, out var words)) RecordWhisper(id, words);
        }

        /// <summary>
        /// Keeps a whisper in the whispered villager's memory as "Day N: the giant whispered: \"...\"".
        /// RecordPlayerAction already does this for GestureRouter.DescribeWhisper lines; calling both for the
        /// same whisper on the same day records it once. Returns false for an unknown villager or empty text.
        /// </summary>
        public bool RecordWhisper(string villagerId, string text)
        {
            var v = Find(villagerId);
            var words = (text ?? "").Trim().Trim('"').Trim();
            if (v == null || words.Length == 0) return false;
            if (words.Length > 120) words = words.Substring(0, 120);
            var line = $"Day {Day}: {WhisperMarker}\"{words}\"";
            if (!v.Memory.Contains(line)) AddMemory(v, line);
            return true;
        }

        /// <summary>Something the village itself did, e.g. founding an outpost; told to the village mind.</summary>
        public void RecordVillageEvent(string description)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            Remember($"Village: {description.Trim()}");
            AddHistory(description);
        }

        public void ApplyTick(TickResponse response)
        {
            if (response == null) return;
            foreach (var intent in response.intents)
            {
                var v = Find(intent.villagerId);
                if (v == null) continue;
                v.Action = string.IsNullOrEmpty(intent.action) ? "rest" : intent.action;
                v.Mood = string.IsNullOrEmpty(intent.mood) ? "calm" : intent.mood;
                v.Thought = intent.thought ?? "";
                v.Say = string.IsNullOrWhiteSpace(intent.say) ? null : intent.say;

                v.Path.Clear();
                if (TryResolveTarget(intent.target, out var goal))
                {
                    foreach (var c in _paths.FindPath(v.Cell, goal)) v.Path.Enqueue(c);
                }

                var line = MemoryLine(v, intent.target, Day);
                if (v.Memory.Count == 0 || v.Memory[v.Memory.Count - 1] != line) AddMemory(v, line);
                if (v.Say != null) VillagerSpoke?.Invoke(v);
            }
            if (!string.IsNullOrWhiteSpace(response.chronicle))
            {
                _chronicle.Add($"Day {Day}. {response.chronicle.Trim()}");
                if (_chronicle.Count > 60) _chronicle.RemoveRange(0, _chronicle.Count - 60);
                AddHistory(response.chronicle);
            }
        }

        /// <summary>Data the relay needs for the next village turn.</summary>
        public Dictionary<string, List<string>> Memories()
        {
            var d = new Dictionary<string, List<string>>();
            foreach (var v in _villagers) d[v.Plan.id] = new List<string>(v.Memory);
            return d;
        }

        /// <summary>
        /// The newest story lines, oldest first, at most <paramref name="max"/> (and MaxHistory): chronicle sentences,
        /// scheduled events, the village's own deeds and the giant's. Sent to the relay as the optional "recent" field.
        /// </summary>
        public List<string> RecentHistory(int max = MaxHistory)
        {
            max = Math.Max(0, Math.Min(max, _history.Count));
            return _history.GetRange(_history.Count - max, max);
        }

        /// <summary>
        /// One natural memory line for what a villager just did, e.g. "Day 3: walked to the Obsidian Smithy, proud of the work.".
        /// </summary>
        public string MemoryLine(VillagerState v, string target, int day)
        {
            string place = null, person = null;
            var home = false;
            if (!string.IsNullOrEmpty(target))
            {
                if (target == v.Plan.home) home = true;
                else if (Cell.TryParseTarget(target, out _)) place = "a quiet spot";
                else if (World.FindStructure(target) is StructurePlan s) place = VillageText.Place(s);
                else if (Find(target) is VillagerState other) person = other.Plan.name;
            }
            // A smith who lives over the smithy works "at the Obsidian Smithy", but still runs "home".
            var homePlan = home ? World.FindStructure(v.Plan.home) : null;
            var where = home ? (homePlan != null && homePlan.kind != "house" ? VillageText.Place(homePlan) : "home") : place;
            string deed;
            switch (v.Action)
            {
                case VillageVocabulary.Walk: deed = home ? "walked home" : where != null ? $"walked to {where}" : person != null ? $"walked over to {person}" : "went for a walk"; break;
                case VillageVocabulary.Build: deed = where != null ? $"worked at {where}" : "worked on something new"; break;
                case VillageVocabulary.Gather: deed = where != null ? $"gathered what I could at {where}" : "gathered what I could"; break;
                case VillageVocabulary.Talk: deed = person != null ? $"talked with {person}" : where != null ? $"talked with the others at {where}" : "talked with the others"; break;
                case VillageVocabulary.Rest: deed = home ? "rested at home" : where != null ? $"rested by {where}" : "stood still a while"; break;
                case VillageVocabulary.Celebrate: deed = where != null ? $"celebrated at {where}" : "celebrated with everyone"; break;
                case VillageVocabulary.Flee: deed = home ? "ran home" : where != null ? $"ran for {where}" : "ran for cover"; break;
                case VillageVocabulary.Pray: deed = where != null ? $"prayed at {where}" : "prayed"; break;
                case VillageVocabulary.Trade: deed = where != null ? $"traded at {where}" : person != null ? $"traded with {person}" : "traded"; break;
                default: deed = where != null ? $"{v.Action} at {where}" : v.Action; break;
            }
            string feeling;
            switch (v.Mood)
            {
                case VillageVocabulary.Calm: feeling = null; break;
                case VillageVocabulary.Joyful: feeling = "happy"; break;
                case VillageVocabulary.Proud: feeling = "proud of the work"; break;
                case VillageVocabulary.Afraid: feeling = "frightened"; break;
                default: feeling = v.Mood; break;
            }
            var line = $"Day {day}: {deed}{(string.IsNullOrEmpty(feeling) ? "" : ", " + feeling)}.";
            if (v.Say != null) line += $" Said \"{v.Say.Trim()}\"";
            return VillageText.Clip(line, 140);
        }

        public List<string> DrainRecentEvents()
        {
            var copy = new List<string>(_recent);
            _recent.Clear();
            return copy;
        }

        public bool TryResolveTarget(string target, out Cell cell)
        {
            cell = default;
            if (string.IsNullOrEmpty(target)) return false;
            if (Cell.TryParseTarget(target, out cell)) return true;
            var s = World.FindStructure(target);
            if (s != null) { cell = s.cell; return true; }
            var other = Find(target);
            if (other != null) { cell = FreeNeighbour(other.Cell); return true; }
            return false;
        }

        private void Remember(string line)
        {
            _recent.Add(line);
            if (_recent.Count > MaxRecentEvents) _recent.RemoveAt(0);
        }

        /// <summary>Adds a memory, keeping at most MaxMemories. The newest whisper is the last thing forgotten.</summary>
        private static void AddMemory(VillagerState v, string line)
        {
            v.Memory.Add(line);
            while (v.Memory.Count > MaxMemories)
            {
                var keep = v.Memory.FindLastIndex(m => m.IndexOf(WhisperMarker, StringComparison.Ordinal) >= 0);
                v.Memory.RemoveAt(keep == 0 ? 1 : 0);
            }
        }

        /// <summary>Keeps a bounded, de-duplicated list of story lines, each starting "Day N. ".</summary>
        private void AddHistory(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var t = text.Trim();
            var line = t.StartsWith("Day ", StringComparison.Ordinal) ? t : $"Day {Day}. {t}";
            foreach (var h in _history) if (h == line || h.EndsWith(" " + t, StringComparison.Ordinal)) return;
            _history.Add(line);
            if (_history.Count > MaxHistory) _history.RemoveAt(0);
        }

        /// <summary>Reads "... whispered to Mira: \"Forgive Pell.\"" into a villager id and the words.</summary>
        private bool TryReadWhisper(string description, out string villagerId, out string words)
        {
            villagerId = null;
            words = null;
            const string marker = "whispered to ";
            var at = description.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0) return false;
            var rest = description.Substring(at + marker.Length);
            foreach (var v in _villagers)
            {
                var name = v.Plan.name;
                if (string.IsNullOrEmpty(name) || !rest.StartsWith(name + ":", StringComparison.Ordinal)) continue;
                villagerId = v.Plan.id;
                words = rest.Substring(name.Length + 1).Trim();
                return words.Trim('"').Trim().Length > 0;
            }
            return false;
        }

        private Cell FreeNeighbour(Cell c)
        {
            var options = new[] { new Cell(c.x, c.y - 1), new Cell(c.x + 1, c.y), new Cell(c.x, c.y + 1), new Cell(c.x - 1, c.y) };
            foreach (var o in options)
            {
                if (!_paths.IsBlocked(o)) return o;
            }
            return c;
        }
    }
}
