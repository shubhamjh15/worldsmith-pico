// The headless heart of Worldsmith. Unity views read from this; the AI only ever proposes
// intents, and this class decides what is physically possible (paths, targets, time).
using System;
using System.Collections.Generic;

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

        public WorldSpec World { get; }
        public int Day { get; private set; } = 1;
        public float Hour { get; private set; } = 8f;
        public IReadOnlyList<VillagerState> Villagers => _villagers;
        public IReadOnlyList<string> Chronicle => _chronicle;

        public event Action<WorldEvent> ScheduledEventStarted;
        public event Action<VillagerState> VillagerSpoke;

        private readonly List<VillagerState> _villagers = new List<VillagerState>();
        private readonly List<string> _recent = new List<string>();
        private readonly List<string> _chronicle = new List<string>();
        private readonly GridPathfinder _paths = new GridPathfinder();
        private readonly HashSet<WorldEvent> _firedEvents = new HashSet<WorldEvent>();
        private float _stepAccumulator;

        public VillageSimulation(WorldSpec world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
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
        }

        /// <summary>Something the village itself did, e.g. founding an outpost; told to the village mind.</summary>
        public void RecordVillageEvent(string description)
        {
            if (string.IsNullOrWhiteSpace(description)) return;
            Remember($"Village: {description.Trim()}");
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

                AddMemory(v, $"Day {Day}: {v.Action}{(string.IsNullOrEmpty(intent.target) ? "" : " " + intent.target)} feeling {v.Mood}");
                if (v.Say != null) VillagerSpoke?.Invoke(v);
            }
            if (!string.IsNullOrWhiteSpace(response.chronicle))
            {
                _chronicle.Add($"Day {Day}. {response.chronicle.Trim()}");
            }
        }

        /// <summary>Data the relay needs for the next village turn.</summary>
        public Dictionary<string, List<string>> Memories()
        {
            var d = new Dictionary<string, List<string>>();
            foreach (var v in _villagers) d[v.Plan.id] = new List<string>(v.Memory);
            return d;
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

        private static void AddMemory(VillagerState v, string line)
        {
            v.Memory.Add(line);
            if (v.Memory.Count > MaxMemories) v.Memory.RemoveAt(0);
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
